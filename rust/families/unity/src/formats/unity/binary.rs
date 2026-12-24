// PORT-SOURCE: Families/GameX.Unity/Formats/Unity/Binary.cs
// PORT-SHA: 24fdb6296a66a48d
// PORT-STATUS: partial
//
// Ported: Binary_Unity Read / Write / ReadData, AssetsFile, AssetsTable, AssetType,
// ClassDatabaseFile, BundleFile, BundleTable, ResourcesFile, and GenericFile.
// Read still does not fill source.Files: C# builds the tables and returns.
// ReadData returns null, matching C#.
//
// Kept C# behaviour:
// - Type_0D reads the type tree from an empty MemoryStream, so a type tree that
//   is present throws.
// - TypeField_0D.GetString indexes GlobalTypeTreeStrings with the low byte of
//   the offset. From0D asks GetString for both Type and Name.
// - BundleFile FileVersion 3 returns: the signature test is an OR of two
//   StartsWith calls that cannot both be true.
// - ClassDatabaseFile decompresses into a side stream and then still reads
//   Classes from the original reader. Strings is never filled.
//
// Not ported:
// - DecompressLzma: Uncore's Rust Compression has no LZMA. Those branches
//   return "DecompressLzma isn't ported". C# DecompressLzma is implemented.
// - PackageHeader and DatabasePackage throw NotImplementedException in C#;
//   they return that error here.
// - C# Array.Resize leaves TypeTemplateField children null and From0D throws.
//   This port constructs each child before From0D.
// - TypeValue.Set casts a boxed ReadByte to bool, which throws in C#. Values
//   are stored from the bytes the reader returned.
// LZ4 block decode is in this file: Uncore's Rust Compression has no LZ4.

use std::fs::File;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom, Write};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use gamex_uncore::formats::compression::LZMAPropsSize;
use openx_poly::log::Log;
use openx_poly::prelude::BinaryReaderExt;
use openx_vfx::vfx::VfsRead;

struct VfsRef<'a> { inner: &'a mut dyn VfsRead }
impl Read for VfsRef<'_> { fn read(&mut self, buf: &mut [u8]) -> io::Result<usize> { self.inner.read(buf) } }
impl Seek for VfsRef<'_> { fn seek(&mut self, pos: SeekFrom) -> io::Result<u64> { self.inner.seek(pos) } }


fn bad(msg: &str) -> Error { Error::new(ErrorKind::InvalidData, msg) }
fn unimplemented(msg: &str) -> Error { Error::new(ErrorKind::Unsupported, msg) }

fn va<R: Read + Seek>(r: &mut R, length: usize) -> io::Result<String> { r.readVAString(length, 0, None) }
fn vaMax<R: Read + Seek>(r: &mut R) -> io::Result<String> { va(r, i32::MAX as usize) }

fn readBytesShort<R: Read + Seek>(r: &mut R, count: usize) -> io::Result<Vec<u8>> {
    let mut v = vec![0u8; count];
    let mut n = 0;
    while n < count {
        match r.read(&mut v[n..]) {
            Ok(0) => break,
            Ok(k) => n += k,
            Err(e) if e.kind() == ErrorKind::Interrupted => continue,
            Err(e) => return Err(e),
        }
    }
    v.truncate(n);
    Ok(v)
}

fn firstChar(s: &str) -> io::Result<char> {
    s.chars().next().ok_or_else(|| Error::new(ErrorKind::InvalidData, "IndexOutOfRangeException"))
}

fn startsWithIgnoreCase(s: &str, prefix: &str) -> bool {
    s.len() >= prefix.len() && s[..prefix.len()].eq_ignore_ascii_case(prefix)
}

fn eqIgnoreCase(a: &str, b: &str) -> bool { a.eq_ignore_ascii_case(b) }

fn lz4(src: &[u8], size: usize) -> io::Result<Vec<u8>> {
    if size == 0 { return Ok(Vec::new()); }
    let mut dst = vec![0u8; size];
    let mut ip = 0usize;
    let mut op = 0usize;
    while op < size {
        if ip >= src.len() { return Err(bad("Binary_Unity: lz4")); }
        let token = src[ip];
        ip += 1;
        let mut lit = (token >> 4) as usize;
        if lit == 15 {
            loop {
                if ip >= src.len() { return Err(bad("Binary_Unity: lz4")); }
                let s = src[ip] as usize;
                ip += 1;
                if lit > size || s > size - lit { return Err(bad("Binary_Unity: lz4")); }
                lit += s;
                if s != 255 { break; }
            }
        }
        if lit > size - op || ip + lit > src.len() { return Err(bad("Binary_Unity: lz4")); }
        dst[op..op + lit].copy_from_slice(&src[ip..ip + lit]);
        ip += lit;
        op += lit;
        if op == size { break; }
        if ip + 2 > src.len() { return Err(bad("Binary_Unity: lz4")); }
        let offset = u16::from_le_bytes([src[ip], src[ip + 1]]) as usize;
        ip += 2;
        if offset == 0 || offset > op { return Err(bad("Binary_Unity: lz4")); }
        let mut matchLen = (token & 0x0F) as usize;
        if matchLen == 15 {
            loop {
                if ip >= src.len() { return Err(bad("Binary_Unity: lz4")); }
                let s = src[ip] as usize;
                ip += 1;
                if matchLen > size || s > size - matchLen { return Err(bad("Binary_Unity: lz4")); }
                matchLen += s;
                if s != 255 { break; }
            }
        }
        matchLen += 4;
        if matchLen > size - op { return Err(bad("Binary_Unity: lz4")); }
        let mut m = op - offset;
        for _ in 0..matchLen {
            dst[op] = dst[m];
            op += 1;
            m += 1;
        }
    }
    Ok(dst)
}

fn decompressLz4<R: Read + Seek>(r: &mut R, length: i32, newLength: i32) -> io::Result<Vec<u8>> {
    if length < 0 || newLength < 0 { return Err(bad("Binary_Unity: lz4")); }
    let data = r.readBytes(length as usize)?;
    lz4(&data, newLength as usize)
}

fn decompressLzma<R: Read + Seek>(_r: &mut R, _length: i32, _newLength: i32) -> io::Result<Vec<u8>> {
    Err(unimplemented("DecompressLzma isn't ported"))
}

fn md5(data: &[u8]) -> [u8; 16] {
    fn f(x: u32, y: u32, z: u32) -> u32 { (x & y) | (!x & z) }
    fn g(x: u32, y: u32, z: u32) -> u32 { (x & z) | (y & !z) }
    fn h(x: u32, y: u32, z: u32) -> u32 { x ^ y ^ z }
    fn i(x: u32, y: u32, z: u32) -> u32 { y ^ (x | !z) }
    fn rot(x: u32, n: u32) -> u32 { x.rotate_left(n) }
    let mut msg = data.to_vec();
    let bitLen = (data.len() as u64).wrapping_mul(8);
    msg.push(0x80);
    while msg.len() % 64 != 56 { msg.push(0); }
    msg.extend_from_slice(&bitLen.to_le_bytes());
    let mut a0: u32 = 0x67452301;
    let mut b0: u32 = 0xefcdab89;
    let mut c0: u32 = 0x98badcfe;
    let mut d0: u32 = 0x10325476;
    let s: [u32; 64] = [
        7, 12, 17, 22, 7, 12, 17, 22, 7, 12, 17, 22, 7, 12, 17, 22,
        5, 9, 14, 20, 5, 9, 14, 20, 5, 9, 14, 20, 5, 9, 14, 20,
        4, 11, 16, 23, 4, 11, 16, 23, 4, 11, 16, 23, 4, 11, 16, 23,
        6, 10, 15, 21, 6, 10, 15, 21, 6, 10, 15, 21, 6, 10, 15, 21,
    ];
    let k: [u32; 64] = [
        0xd76aa478, 0xe8c7b756, 0x242070db, 0xc1bdceee, 0xf57c0faf, 0x4787c62a, 0xa8304613, 0xfd469501,
        0x698098d8, 0x8b44f7af, 0xffff5bb1, 0x895cd7be, 0x6b901122, 0xfd987193, 0xa679438e, 0x49b40821,
        0xf61e2562, 0xc040b340, 0x265e5a51, 0xe9b6c7aa, 0xd62f105d, 0x02441453, 0xd8a1e681, 0xe7d3fbc8,
        0x21e1cde6, 0xc33707d6, 0xf4d50d87, 0x455a14ed, 0xa9e3e905, 0xfcefa3f8, 0x676f02d9, 0x8d2a4c8a,
        0xfffa3942, 0x8771f681, 0x6d9d6122, 0xfde5380c, 0xa4beea44, 0x4bdecfa9, 0xf6bb4b60, 0xbebfbc70,
        0x289b7ec6, 0xeaa127fa, 0xd4ef3085, 0x04881d05, 0xd9d4d039, 0xe6db99e5, 0x1fa27cf8, 0xc4ac5665,
        0xf4292244, 0x432aff97, 0xab9423a7, 0xfc93a039, 0x655b59c3, 0x8f0ccc92, 0xffeff47d, 0x85845dd1,
        0x6fa87e4f, 0xfe2ce6e0, 0xa3014314, 0x4e0811a1, 0xf7537e82, 0xbd3af235, 0x2ad7d2bb, 0xeb86d391,
    ];
    for chunk in msg.chunks(64) {
        let mut m = [0u32; 16];
        for (i, w) in m.iter_mut().enumerate() {
            *w = u32::from_le_bytes(chunk[i * 4..i * 4 + 4].try_into().unwrap());
        }
        let (mut a, mut b, mut c, mut d) = (a0, b0, c0, d0);
        for n in 0..64 {
            let (f, g) = if n < 16 { (f(b, c, d), n) }
                else if n < 32 { (g(b, c, d), (5 * n + 1) % 16) }
                else if n < 48 { (h(b, c, d), (3 * n + 5) % 16) }
                else { (i(b, c, d), (7 * n) % 16) };
            let tmp = d;
            d = c;
            c = b;
            b = b.wrapping_add(rot(a.wrapping_add(f).wrapping_add(k[n]).wrapping_add(m[g]), s[n]));
            a = tmp;
        }
        a0 = a0.wrapping_add(a);
        b0 = b0.wrapping_add(b);
        c0 = c0.wrapping_add(c);
        d0 = d0.wrapping_add(d);
    }
    let mut out = [0u8; 16];
    out[0..4].copy_from_slice(&a0.to_le_bytes());
    out[4..8].copy_from_slice(&b0.to_le_bytes());
    out[8..12].copy_from_slice(&c0.to_le_bytes());
    out[12..16].copy_from_slice(&d0.to_le_bytes());
    out
}

fn writeZASCII(w: &mut dyn Write, value: &str) -> io::Result<()> {
    w.write_all(value.as_bytes())?;
    w.write_all(&[0])
}
fn writeE32(w: &mut dyn Write, v: u32) -> io::Result<()> { w.write_all(&v.to_be_bytes()) }
fn writeE64(w: &mut dyn Write, v: u64) -> io::Result<()> { w.write_all(&v.to_be_bytes()) }
fn writeByte(w: &mut dyn Write, v: u8) -> io::Result<()> { w.write_all(&[v]) }

// #region Binary_Unity

/// PakBinaryUnity
pub struct Binary_Unity {
    #[allow(dead_code)]
    key: Option<Vec<u8>>,
}

impl Binary_Unity {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Unity { key: None }));
        CURRENT.clone()
    }
}

// File : ASSETS
// #region File : ASSETS

#[derive(Clone, Default)]
struct FileInfo {
    index: u64,
    offsCurFile: i64,
    curFileSize: u32,
    curFileTypeOrIndex: u32,
    inheritedUnityClass: u16,
    scriptIndex: u16,
    unknown1: u8,
}

impl FileInfo {
    fn new<R: Read + Seek>(r: &mut R, version: u32, endian: bool) -> io::Result<Self> {
        if version >= 0x0E { r.align(4)?; }
        let index = if version >= 0x0E { r.readUInt64X(endian)? } else { r.readUInt32X(endian)? as u64 };
        let offsCurFile = if version >= 0x16 { r.readUInt64X(endian)? as i64 } else { r.readUInt32X(endian)? as i64 };
        let curFileSize = r.readUInt32X(endian)?;
        let curFileTypeOrIndex = r.readUInt32X(endian)?;
        let inheritedUnityClass = if version < 0x10 { r.readUInt16X(endian)? } else { 0 };
        if version < 0x0B { r.skip(2)?; }
        let scriptIndex = if version >= 0x0B && version <= 0x10 { r.readUInt16X(endian)? } else { 0xffff };
        let unknown1 = if version >= 0x0F && version <= 0x10 { r.readByte()? } else { 0 };
        Ok(Self { index, offsCurFile, curFileSize, curFileTypeOrIndex, inheritedUnityClass, scriptIndex, unknown1 })
    }

    fn getSizeCount(count: i32, version: u32) -> i32 {
        let sizePerFile = Self::getSize(version);
        if count == 0 { 0 }
        else if version < 0x0F || version > 0x10 { count * sizePerFile }
        else { ((sizePerFile + 3) & !3) * (count - 1) + sizePerFile }
    }

    fn getSize(version: u32) -> i32 {
        if version >= 0x16 { 24 }
        else if version >= 0x11 { 20 }
        else if version >= 0x10 { 23 }
        else if version >= 0x0F { 25 }
        else if version == 0x0E { 24 }
        else if version >= 0x0B { 20 }
        else { 20 }
    }
}

#[derive(Clone, Default)]
struct FileHeader {
    unknown00: u64,
    format: u32,
    metadataSize: i64,
    fileSize: i64,
    offsFirstFile: i64,
    bigEndian: bool,
    unknown: Vec<u8>,
}

impl FileHeader {
    fn new<R: Read + Seek>(r: &mut R) -> io::Result<Self> {
        let beginPosition = r.tell()? as i64;
        let dw00 = r.readUInt32E()?;
        let dw04 = r.readUInt32E()?;
        let format = r.readUInt32E()?;
        let dw0C = r.readUInt32E()?;
        if format >= 0x16 {
            let unknown00 = ((dw00 as u64) << 32) | dw04 as u64;
            let metadataSize = r.readUInt64E()? as i64;
            let fileSize = r.readUInt64E()? as i64;
            let offsFirstFile = r.readUInt64E()? as i64;
            let bigEndian = r.readByte()? == 1;
            let unknown = r.readBytes(3)?;
            r.skip(4)?;
            Ok(Self { unknown00, format, metadataSize, fileSize, offsFirstFile, bigEndian, unknown })
        } else {
            let metadataSize = dw00 as i64;
            let fileSize = dw04 as i64;
            let offsFirstFile = dw0C as i64;
            let (bigEndian, unknown) = if format < 9 && fileSize > metadataSize {
                let b = r.peek(SeekFrom::Start((beginPosition + fileSize - metadataSize) as u64), |r| r.readByte())?;
                (b == 1, vec![0u8; 3])
            } else {
                (r.readBoolean()?, r.readBytes(3)?)
            };
            Ok(Self { unknown00: 0, format, metadataSize, fileSize, offsFirstFile, bigEndian, unknown })
        }
    }
}

#[derive(Clone, Default)]
struct FileDependency {
    bufferedPath: Option<String>,
    guid: [u8; 16],
    type_: u32,
    assetPath: String,
}

impl FileDependency {
    fn new<R: Read + Seek>(r: &mut R, format: u32, endian: bool) -> io::Result<Self> {
        Ok(Self {
            bufferedPath: if format >= 6 { Some(va(r, 1000)?) } else { None },
            guid: if format >= 5 { r.readGuid()? } else { [0u8; 16] },
            type_: if format >= 5 { r.readUInt32X(endian)? } else { 0 },
            assetPath: va(r, 1000)?,
        })
    }
}

const GLOBAL_TYPE_TREE_STRINGS: &[u8] = b"AABB\x00AnimationClip\x00AnimationCurve\x00AnimationState\x00Array\x00Base\x00BitField\x00bitset\x00bool\x00char\x00ColorRGBA\x00Component\x00data\x00deque\x00double\x00dynamic_array\x00FastPropertyName\x00first\x00float\x00Font\x00GameObject\x00Generic Mono\x00GradientNEW\x00GUID\x00GUIStyle\x00int\x00list\x00long long\x00map\x00Matrix4x4f\x00MdFour\x00MonoBehaviour\x00MonoScript\x00m_ByteSize\x00m_Curve\x00m_EditorClassIdentifier\x00m_EditorHideFlags\x00m_Enabled\x00m_ExtensionPtr\x00m_GameObject\x00m_Index\x00m_IsArray\x00m_IsStatic\x00m_MetaFlag\x00m_Name\x00m_ObjectHideFlags\x00m_PrefabInternal\x00m_PrefabParentObject\x00m_Script\x00m_StaticEditorFlags\x00m_Type\x00m_Version\x00Object\x00pair\x00PPtr<Component>\x00PPtr<GameObject>\x00PPtr<Material>\x00PPtr<MonoBehaviour>\x00PPtr<MonoScript>\x00PPtr<Object>\x00PPtr<Prefab>\x00PPtr<Sprite>\x00PPtr<TextAsset>\x00PPtr<Texture>\x00PPtr<Texture2D>\x00PPtr<Transform>\x00Prefab\x00Quaternionf\x00Rectf\x00RectInt\x00RectOffset\x00second\x00set\x00short\x00size\x00SInt16\x00SInt32\x00SInt64\x00SInt8\x00staticvector\x00string\x00TextAsset\x00TextMesh\x00Texture\x00Texture2D\x00Transform\x00TypelessData\x00UInt16\x00UInt32\x00UInt64\x00UInt8\x00unsigned int\x00unsigned long long\x00unsigned short\x00vector\x00Vector2f\x00Vector3f\x00Vector4f\x00m_ScriptingClassIdentifier\x00Gradient\x00Type*\x00int2_storage\x00int3_storage\x00BoundsInt\x00m_CorrespondingSourceObject\x00m_PrefabInstance\x00m_PrefabAsset\x00FileSize\x00Hash128\x00\x00";

#[derive(Clone, Default)]
struct TypeField_0D {
    version: u16,
    depth: u8,
    isArray: u8,
    typeStringOffset: u32,
    nameStringOffset: u32,
    size: u32,
    index: u32,
    flags: u32,
    unknown1: Option<Vec<u8>>,
}

impl TypeField_0D {
    fn new<R: Read + Seek>(r: &mut R, format: u32, endian: bool) -> io::Result<Self> {
        let version = r.readUInt16X(endian)?;
        let depth = r.readByte()?;
        let isArrayTemp = r.readByte()?;
        let isArray = if format >= 0x13 { isArrayTemp } else if isArrayTemp != 0 { 1 } else { 0 };
        Ok(Self {
            version, depth, isArray,
            typeStringOffset: r.readUInt32X(endian)?,
            nameStringOffset: r.readUInt32X(endian)?,
            size: r.readUInt32X(endian)?,
            index: r.readUInt32X(endian)?,
            flags: r.readUInt32X(endian)?,
            unknown1: if format >= 0x12 { Some(r.readBytes(8)?) } else { None },
        })
    }

    fn getString(&self, strings: &[Option<String>]) -> Option<String> {
        if (self.typeStringOffset & 0x80000000) != 0 {
            if (self.typeStringOffset & 0x7FFFFFFF) < (GLOBAL_TYPE_TREE_STRINGS.len() as u32).saturating_sub(1) {
                let start = (self.typeStringOffset & 0x7FFFFFFF) as u8 as usize;
                let slice = &GLOBAL_TYPE_TREE_STRINGS[start..];
                let n = slice.iter().position(|&b| b == 0).unwrap_or(slice.len());
                return Some(slice[..n].iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect());
            }
            return None;
        } else if (self.typeStringOffset as usize) < strings.len().saturating_sub(1) {
            return strings[self.typeStringOffset as usize].clone();
        }
        None
    }
}

#[derive(Clone, Default)]
struct Type_0D {
    classId: i32,
    unknown16_1: u8,
    scriptIndex: u16,
    scriptIDHash: [u8; 16],
    typeHash: [u8; 16],
    typeFields: Vec<TypeField_0D>,
    strings: Vec<Option<String>>,
    deps: Option<Vec<u32>>,
    headers: Option<Vec<String>>,
}

impl Type_0D {
    fn new<R: Read + Seek>(hasTypeTree: bool, r: &mut R, version: u32, endian: bool, secondaryTypeTree: bool) -> io::Result<Self> {
        let classId = r.readInt32X(endian)?;
        let unknown16_1 = if version >= 16 { r.readByte()? } else { 0 };
        let scriptIndex = if version >= 17 { r.readUInt16X(endian)? } else { 0xffff };
        let scriptIDHash = if classId < 0 || classId == 0x72 || classId == 0x7C90B5B3 || (scriptIndex as i16) >= 0 { r.readGuid()? } else { [0u8; 16] };
        let typeHash = r.readGuid()?;
        if !hasTypeTree {
            return Ok(Self { classId, unknown16_1, scriptIndex, scriptIDHash, typeHash, ..Default::default() });
        }
        let dwVariableCount = r.readUInt32X(endian)? as i32;
        let dwStringTableLen = r.readUInt32X(endian)? as i32;
        let variableFieldsLen = dwVariableCount * (if version >= 0x12 { 32 } else { 24 });
        let typeTreeLen = variableFieldsLen + dwStringTableLen;
        let treeBuffer = r.readBytes(typeTreeLen as usize)?;
        let mut tr = Cursor::new(Vec::<u8>::new());
        let typeFields = tr.readFArray(|tr| TypeField_0D::new(tr, version, endian), dwVariableCount)?;
        let appendNullTerminator = typeTreeLen == 0 || treeBuffer[typeTreeLen as usize - 1] != 0;
        tr.seekTo(variableFieldsLen as i64)?;
        let mut stringTable: Vec<Option<String>> = tr.readVAStringList(i32::MAX, 0)?.into_iter().map(Some).collect();
        if appendNullTerminator { stringTable.push(None); }
        let mut deps = None;
        let mut headers = None;
        if version >= 0x15 {
            if !secondaryTypeTree { deps = Some(r.readL32PArray::<u32>("I", endian)?); }
            else { headers = Some(r.readVAStringList(i32::MAX, 0)?); }
        }
        Ok(Self { classId, unknown16_1, scriptIndex, scriptIDHash, typeHash, typeFields, strings: stringTable, deps, headers })
    }
}

#[derive(Clone, Default)]
struct TypeField_07 {
    type_: String,
    name: String,
    size: u32,
    index: u32,
    arrayFlag: u32,
    flags1: u32,
    flags2: u32,
    children: Vec<TypeField_07>,
}

impl TypeField_07 {
    fn new<R: Read + Seek>(hasTypeTree: bool, r: &mut R, version: u32, endian: bool) -> io::Result<Self> {
        let type_ = va(r, 256)?;
        let name = va(r, 256)?;
        let size = r.readUInt32X(endian)?;
        let mut index = 0u32;
        if version == 2 { r.skip(4)?; }
        else if version == 3 { index = u32::MAX; }
        else { index = r.readUInt32X(endian)?; }
        let arrayFlag = r.readUInt32X(endian)?;
        let flags1 = r.readUInt32X(endian)?;
        let flags2 = if version == 3 { u32::MAX } else { r.readUInt32X(endian)? };
        let children = if hasTypeTree { r.readL32FArray(|r| TypeField_07::new(true, r, version, endian), endian)? } else { Vec::new() };
        Ok(Self { type_, name, size, index, arrayFlag, flags1, flags2, children })
    }
}

#[derive(Clone, Default)]
struct Type_07 {
    classId: i32,
    base: TypeField_07,
}

impl Type_07 {
    fn new<R: Read + Seek>(hasTypeTree: bool, r: &mut R, version: u32, endian: bool) -> io::Result<Self> {
        Ok(Self { classId: r.readInt32X(endian)?, base: TypeField_07::new(hasTypeTree, r, version, endian)? })
    }
}

#[derive(Clone, Copy, Default)]
struct Preload {
    fileId: u32,
    pathId: u64,
}

impl Preload {
    fn new<R: Read + Seek>(r: &mut R, format: u32, endian: bool) -> io::Result<Self> {
        let fileId = r.readUInt32X(endian)?;
        if format >= 0x0E { r.align(4)?; }
        let pathId = if format >= 0x0E { r.readUInt64X(endian)? } else { r.readUInt32X(endian)? as u64 };
        Ok(Self { fileId, pathId })
    }
}

#[derive(Clone, Default)]
struct TypeTree {
    _fmt: u32,
    unityVersion: String,
    platform: u32,
    hasTypeTree: bool,
    fieldCount: i32,
    types_Unity5: Vec<Type_0D>,
    types_Unity4: Vec<Type_07>,
    dwUnknown: u32,
}

impl TypeTree {
    fn new<R: Read + Seek>(r: &mut R, version: u32, endian: bool) -> io::Result<Self> {
        let mut tree = Self { _fmt: version, hasTypeTree: true, ..Default::default() };
        if version > 6 {
            tree.unityVersion = va(r, 64)?;
            let c = firstChar(&tree.unityVersion)?;
            if c < '0' || c > '9' { tree.fieldCount = 0; return Ok(tree); }
            tree.platform = r.readUInt32X(endian)?;
        } else {
            tree.platform = 0;
            tree.unityVersion = if version == 6 { "Unsupported 2.6+".into() } else if version == 5 { "Unsupported 2.0+".into() } else { "Unsupported Unknown".into() };
            tree.fieldCount = 0;
            return Ok(tree);
        }
        if version >= 0x0D { tree.hasTypeTree = r.readBoolean()?; }
        tree.fieldCount = r.readUInt32X(endian)? as i32;
        if tree.fieldCount > 0 {
            if version < 0x0D { tree.types_Unity4 = r.readFArray(|r| Type_07::new(tree.hasTypeTree, r, version, endian), tree.fieldCount)?; }
            else { tree.types_Unity5 = r.readFArray(|r| Type_0D::new(tree.hasTypeTree, r, version, endian, false), tree.fieldCount)?; }
        }
        tree.dwUnknown = if version < 0x0E { r.readUInt32X(endian)? } else { 0 };
        Ok(tree)
    }
}

struct AssetsFile {
    success: bool,
    header: FileHeader,
    tree: TypeTree,
    assetTablePos: i64,
    assetCount: i32,
    preloads: Vec<Preload>,
    dependencies: Vec<FileDependency>,
    secondaryTypes: Vec<Type_0D>,
    unknown: String,
}

impl AssetsFile {
    fn new<R: Read + Seek>(r: &mut R) -> io::Result<Self> {
        let header = FileHeader::new(r)?;
        let format = header.format;
        let endian = header.bigEndian;
        if format == 0 || format > 0x40 { return Err(bad("Bad Header")); }
        if format < 9 { r.seekTo(header.fileSize - header.metadataSize + 1)?; }
        let tree = TypeTree::new(r, format, endian)?;
        let c = firstChar(&tree.unityVersion)?;
        if c < '0' || c > '9' { return Err(bad("Bad Version")); }
        let assetTablePos = r.tell()? as i64;
        let assetCount = r.readUInt32X(endian)? as i32;
        if format >= 0x0E && assetCount > 0 { r.align(4)?; }
        r.skip(FileInfo::getSizeCount(assetCount, format) as i64)?;
        let preloads = if format >= 0x0B { r.readL32FArray(|r| Preload::new(r, format, endian), endian)? } else { Vec::new() };
        let dependencies = r.readL32FArray(|r| FileDependency::new(r, format, endian), endian)?;
        let secondaryTypes = if format >= 0x14 { r.readL32FArray(|r| Type_0D::new(tree.hasTypeTree, r, format, endian, false), endian)? } else { Vec::new() };
        let unknown = vaMax(r)?;
        let mut file = Self { success: false, header, tree, assetTablePos, assetCount, preloads, dependencies, secondaryTypes, unknown };
        file.success = file.verify(r)?;
        Ok(file)
    }

    fn verify<R: Read + Seek>(&self, r: &mut R) -> io::Result<bool> {
        let format = self.header.format;
        let endian = self.header.bigEndian;
        let mut errorData: Option<String> = None;
        if format == 0 || format > 0x40 { errorData = Some("Invalid file format".into()); }
        else {
            let c = self.tree.unityVersion.chars().next().unwrap_or('\0');
            if c == '\0' || c < '0' || c > '9' { errorData = Some(format!("Invalid version string of {}", self.tree.unityVersion)); }
        }
        if let Some(errorData) = errorData {
            Log::info(&format!("ERROR: Invalid .assets file (error message : '{errorData}')!"));
            return Ok(false);
        }
        Log::info(&format!("INFO: The .assets file was built for Unity {}.", self.tree.unityVersion));
        if format > 0x16 || format < 0x08 { Log::info("WARNING: AssetsTools (for .assets versions 8-22) wasn't tested with this .assets' version, likely parsing or writing the file won't work properly!"); }
        r.seekTo(self.assetTablePos)?;
        let fileInfos = r.readL32FArray(|r| FileInfo::new(r, format, endian), endian)?;
        Log::info(&format!("INFO: The .assets file has {} assets (info list : {} bytes)", fileInfos.len(), FileInfo::getSize(format)));
        if !fileInfos.is_empty() {
            if self.header.metadataSize < 8 {
                Log::info("ERROR: Invalid .assets file (error message : 'Invalid metadata size')!");
                return Ok(false);
            }
            let lastFileInfo = &fileInfos[fileInfos.len() - 1];
            if (self.header.offsFirstFile + lastFileInfo.offsCurFile + lastFileInfo.curFileSize as i64 - 1) < self.header.metadataSize {
                Log::info("ERROR: Invalid .assets file (error message : 'Last asset begins before the header ends')!");
                return Ok(false);
            }
            let peek = r.peek(SeekFrom::Start((self.header.offsFirstFile + lastFileInfo.offsCurFile + lastFileInfo.curFileSize as i64 - 1) as u64), |r| readBytesShort(r, 1))?;
            if peek.len() != 1 {
                Log::info("ERROR: Invalid .assets file (error message : 'File data are cut off')!");
                return Ok(false);
            }
        }
        Log::info("SUCCESS: The .assets file seems to be ok!");
        Ok(true)
    }

    fn createTable<R: Read + Seek>(&self, r: &mut R) -> io::Result<AssetsTable> { AssetsTable::new(self, r) }
}

struct AssetsTable {
    #[allow(dead_code)]
    fileInfos: Vec<TableFileInfo>,
}

#[derive(Clone)]
struct TableFileInfo {
    base: FileInfo,
    curFileType: u32,
    absolutePos: i64,
}

impl TableFileInfo {
    fn new<R: Read + Seek>(file: &AssetsFile, r: &mut R, version: u32, endian: bool) -> io::Result<Self> {
        let mut base = FileInfo::new(r, version, endian)?;
        let tree = &file.tree;
        let curFileType;
        if version >= 0x10 {
            if base.curFileTypeOrIndex >= tree.fieldCount as u32 {
                curFileType = 0x80000000;
                base.inheritedUnityClass = 0xffff;
                base.scriptIndex = 0xffff;
            } else {
                let ty = &tree.types_Unity5[base.curFileTypeOrIndex as usize];
                let classId = ty.classId;
                if ty.scriptIndex != 0xffff {
                    curFileType = (-1 - ty.scriptIndex as i32) as u32;
                    base.inheritedUnityClass = classId as u16;
                    base.scriptIndex = ty.scriptIndex;
                } else {
                    curFileType = classId as u32;
                    base.inheritedUnityClass = classId as u16;
                    base.scriptIndex = 0xffff;
                }
            }
        } else { curFileType = base.curFileTypeOrIndex; }
        let absolutePos = file.header.offsFirstFile + base.offsCurFile;
        Ok(Self { base, curFileType, absolutePos })
    }

    fn readName<R: Read + Seek>(&self, r: &mut R, file: &AssetsFile) -> io::Result<Option<String>> {
        if !Self::hasName(self.curFileType) { return Ok(None); }
        let endian = file.header.bigEndian;
        r.seekTo(self.absolutePos)?;
        let nameSize = r.readUInt32X(endian)? as i32;
        if nameSize + 4 >= self.base.curFileSize as i32 || nameSize >= 4092 { return Ok(None); }
        if nameSize < 0 { return Ok(None); }
        let buf = readBytesShort(r, nameSize as usize)?;
        if buf.len() != nameSize as usize { return Ok(None); }
        for &b in &buf { if b < 0x20 { return Ok(None); } }
        Ok(Some(buf.iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect()))
    }

    fn hasName(type_: u32) -> bool {
        matches!(type_,
            21 | 27 | 28 | 43 | 48 | 49 | 62 | 72 | 74 | 83 | 84 | 86 | 89 | 90 | 91 | 93 | 109 | 115 | 117 | 121 | 128 | 134 | 142 | 150 | 152 | 156 | 158 | 171 | 184 | 185 | 186 | 187 | 188 | 194 | 200 | 207 | 213 | 221 | 226 | 228 | 237 | 238 | 240 | 258 | 271 | 272 | 273 | 290 | 319 | 329 | 363
            | 850595691 | 1480428607 | 687078895 | 825902497 | 2083778819 | 1953259897 | 2058629509)
    }
}

impl AssetsTable {
    fn new<R: Read + Seek>(file: &AssetsFile, r: &mut R) -> io::Result<Self> {
        let format = file.header.format;
        let endian = file.header.bigEndian;
        r.seekTo(file.assetTablePos)?;
        let fileInfos = r.readL32FArray(|r| TableFileInfo::new(file, r, format, endian), endian)?;
        Ok(Self { fileInfos })
    }
}

#[derive(Clone, Copy, PartialEq, Eq)]
enum ValueType {
    None, Bool, Int8, UInt8, Int16, UInt16, Int32, UInt32, Int64, UInt64, Float, Double, String, Array, ByteArray,
}

#[derive(Clone, Default)]
struct TypeArray { size: i32 }

#[derive(Clone)]
enum UValue {
    None,
    Array(TypeArray),
    ByteArray(Vec<u8>),
    Bool(bool),
    Int8(i8),
    UInt8(u8),
    Int16(i16),
    UInt16(u16),
    Int32(i32),
    UInt32(u32),
    Int64(i64),
    UInt64(u64),
    Float(f32),
    Double(f64),
    String(String),
}

#[derive(Clone)]
struct TypeValue {
    type_: ValueType,
    value: UValue,
}

impl TypeValue {
    const SizeOf: i32 = 8;

    fn new(type_: ValueType, value: UValue) -> Self { Self { type_, value } }

    fn asArray(&self) -> Option<&TypeArray> { if self.type_ == ValueType::Array { if let UValue::Array(a) = &self.value { Some(a) } else { None } } else { None } }
    fn asByteArray(&self) -> Option<&[u8]> { if self.type_ == ValueType::ByteArray { if let UValue::ByteArray(a) = &self.value { Some(a) } else { None } } else { None } }
    fn asString(&self) -> Option<&str> { if self.type_ == ValueType::String { if let UValue::String(s) = &self.value { Some(s) } else { None } } else { None } }

    fn asBool(&self) -> bool {
        match self.type_ {
            ValueType::Float | ValueType::Double | ValueType::String | ValueType::ByteArray | ValueType::Array => false,
            _ => match self.value { UValue::Bool(v) => v, UValue::UInt8(v) => v != 0, UValue::Int8(v) => v != 0, UValue::Int32(v) => v != 0, UValue::UInt32(v) => v != 0, _ => false },
        }
    }

    fn asInt(&self) -> i32 {
        match self.type_ {
            ValueType::Float => if let UValue::Float(v) = self.value { v as i32 } else { 0 },
            ValueType::Double => if let UValue::Double(v) = self.value { v as i32 } else { 0 },
            ValueType::String | ValueType::ByteArray | ValueType::Array => 0,
            ValueType::Int8 => if let UValue::Int8(v) = self.value { v as i32 } else { 0 },
            ValueType::Int16 => if let UValue::Int16(v) = self.value { v as i32 } else { 0 },
            ValueType::Int64 => if let UValue::Int64(v) = self.value { v as i32 } else { 0 },
            _ => match self.value { UValue::Int32(v) => v, UValue::UInt32(v) => v as i32, UValue::UInt8(v) => v as i32, UValue::Int8(v) => v as i32, _ => 0 },
        }
    }

    fn asUInt(&self) -> u32 {
        match self.type_ {
            ValueType::Float => if let UValue::Float(v) = self.value { v as u32 } else { 0 },
            ValueType::Double => if let UValue::Double(v) = self.value { v as u32 } else { 0 },
            ValueType::String | ValueType::ByteArray | ValueType::Array => 0,
            _ => match self.value { UValue::UInt32(v) => v, UValue::Int32(v) => v as u32, _ => 0 },
        }
    }

    fn asInt64(&self) -> i64 {
        match self.type_ {
            ValueType::Float => if let UValue::Float(v) = self.value { v as i64 } else { 0 },
            ValueType::Double => if let UValue::Double(v) = self.value { v as i64 } else { 0 },
            ValueType::String | ValueType::ByteArray | ValueType::Array => 0,
            ValueType::Int8 => if let UValue::Int8(v) = self.value { v as i64 } else { 0 },
            ValueType::Int16 => if let UValue::Int16(v) = self.value { v as i64 } else { 0 },
            ValueType::Int32 => if let UValue::Int32(v) = self.value { v as i64 } else { 0 },
            _ => match self.value { UValue::Int64(v) => v, UValue::UInt64(v) => v as i64, _ => 0 },
        }
    }

    fn asUInt64(&self) -> u64 {
        match self.type_ {
            ValueType::Float => if let UValue::Float(v) = self.value { v as u64 } else { 0 },
            ValueType::Double => if let UValue::Double(v) = self.value { v as u64 } else { 0 },
            ValueType::String | ValueType::ByteArray | ValueType::Array => 0,
            _ => match self.value { UValue::UInt64(v) => v, UValue::Int64(v) => v as u64, _ => 0 },
        }
    }

    fn asFloat(&self) -> f32 {
        match self.type_ {
            ValueType::Float => if let UValue::Float(v) = self.value { v } else { 0.0 },
            ValueType::Double => if let UValue::Double(v) = self.value { v as f32 } else { 0.0 },
            ValueType::String | ValueType::ByteArray | ValueType::Array => 0.0,
            ValueType::Int8 => if let UValue::Int8(v) = self.value { v as f32 } else { 0.0 },
            ValueType::Int16 => if let UValue::Int16(v) = self.value { v as f32 } else { 0.0 },
            ValueType::Int32 => if let UValue::Int32(v) = self.value { v as f32 } else { 0.0 },
            ValueType::Int64 => if let UValue::Int64(v) = self.value { v as f32 } else { 0.0 },
            _ => self.asUInt64() as f32,
        }
    }

    fn asDouble(&self) -> f64 {
        match self.type_ {
            ValueType::Float => if let UValue::Float(v) = self.value { v as f64 } else { 0.0 },
            ValueType::Double => if let UValue::Double(v) = self.value { v } else { 0.0 },
            ValueType::String | ValueType::ByteArray | ValueType::Array => 0.0,
            ValueType::Int8 => if let UValue::Int8(v) = self.value { v as f64 } else { 0.0 },
            ValueType::Int16 => if let UValue::Int16(v) = self.value { v as f64 } else { 0.0 },
            ValueType::Int32 => if let UValue::Int32(v) = self.value { v as f64 } else { 0.0 },
            ValueType::Int64 => if let UValue::Int64(v) = self.value { v as f64 } else { 0.0 },
            _ => self.asUInt64() as f64,
        }
    }
}

#[derive(Clone, Default)]
struct TypeTemplateField {
    name: String,
    type_: String,
    valueType: ValueType,
    isArray: bool,
    align: bool,
    hasValue: bool,
    children: Vec<TypeTemplateField>,
}

impl Default for ValueType { fn default() -> Self { ValueType::None } }

impl TypeTemplateField {
    fn recursiveMakeValues<R: Read + Seek>(template: &TypeTemplateField, r: &mut R, maxFilePos: i64, valueFields: &mut Vec<TypeValueField>, endian: bool) -> io::Result<()> {
        if template.isArray {
            if template.children.len() != 2 { Log::info("Debug.Assert"); }
            if template.children.get(0).map(|c| c.valueType == ValueType::Int32 || c.valueType == ValueType::UInt32).unwrap_or(false) { Log::info("Debug.Assert"); }
            let arrayLen = r.readUInt32X(endian)? as i32;
            if eqIgnoreCase(&template.type_, "TypelessData") {
                let curRawData = if arrayLen > 0 { r.readBytes(arrayLen as usize)? } else { Vec::new() };
                if (r.tell()? as i64) <= maxFilePos {
                    valueFields.push(TypeValueField::new(TypeValue::new(ValueType::ByteArray, UValue::ByteArray(curRawData)), template.clone(), 0, None));
                }
            } else {
                let curValue = TypeValue::new(ValueType::Array, UValue::Array(TypeArray { size: arrayLen }));
                let mut arrayItemList = vec![TypeValueField::empty(); arrayLen.max(0) as usize];
                valueFields.push(TypeValueField::new(curValue, template.clone(), arrayLen, Some(arrayItemList.clone())));
                if let Some(child) = template.children.get(1) {
                    for i in 0..arrayLen.max(0) as usize {
                        arrayItemList[i] = valueFields[valueFields.len() - 1].clone();
                        Self::recursiveMakeValues(child, r, maxFilePos, valueFields, endian)?;
                        if (r.tell()? as i64) > maxFilePos { break; }
                    }
                }
                if let Some(last) = valueFields.last_mut() { last.children = Some(arrayItemList); }
            }
            if template.align { r.align(4)?; }
        } else if template.valueType == ValueType::String {
            let mut stringLen = r.readUInt32X(endian)? as i32;
            if (r.tell()? as i64) + stringLen as i64 > maxFilePos { stringLen = (maxFilePos - r.tell()? as i64) as i32; }
            let bytes = if stringLen > 0 { r.readBytes(stringLen as usize)? } else { Vec::new() };
            let s: String = bytes.iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect();
            valueFields.push(TypeValueField::new(TypeValue::new(ValueType::String, UValue::String(s)), template.clone(), 0, None));
            if template.align || (!template.children.is_empty() && template.children[0].align) { r.align(4)?; }
        } else if template.children.is_empty() {
            let value = match template.valueType {
                ValueType::Bool => UValue::Bool(r.readByte()? != 0),
                ValueType::Int8 => UValue::Int8(r.readByte()? as i8),
                ValueType::UInt8 => UValue::UInt8(r.readByte()?),
                ValueType::Int16 => UValue::Int16(r.readUInt16X(endian)? as i16),
                ValueType::UInt16 => UValue::UInt16(r.readUInt16X(endian)?),
                ValueType::Int32 => UValue::Int32(r.readUInt32X(endian)? as i32),
                ValueType::UInt32 => UValue::UInt32(r.readUInt32X(endian)?),
                ValueType::Float => UValue::Float(r.readSingleX(endian)?),
                ValueType::Int64 => UValue::Int64(r.readUInt64X(endian)? as i64),
                ValueType::UInt64 => UValue::UInt64(r.readUInt64X(endian)?),
                ValueType::Double => UValue::Double(r.readDoubleX(endian)?),
                _ => UValue::None,
            };
            if template.align { r.align(4)?; }
            if (r.tell()? as i64) <= maxFilePos {
                valueFields.push(TypeValueField::new(TypeValue::new(template.valueType, value), template.clone(), 0, None));
            }
        }
        Ok(())
    }

    fn makeValue<R: Read + Seek>(&self, r: &mut R, fileLen: i64, endian: bool) -> io::Result<Vec<TypeValueField>> {
        let firstPosition = r.tell()? as i64;
        let mut valueFields = Vec::new();
        Self::recursiveMakeValues(self, r, firstPosition + fileLen, &mut valueFields, endian)?;
        Ok(valueFields)
    }

    fn from0D(&mut self, type_: &Type_0D, fieldIndex: u32) -> bool {
        if type_.typeFields.len() <= fieldIndex as usize { return false; }
        let typeField = &type_.typeFields[fieldIndex as usize];
        self.type_ = typeField.getString(&type_.strings).unwrap_or_default();
        self.name = typeField.getString(&type_.strings).unwrap_or_default();
        self.valueType = if !self.type_.is_empty() { Self::getValueTypeByTypeName(&self.type_) } else { ValueType::None };
        self.isArray = (typeField.isArray & 1) != 0;
        if self.isArray { self.valueType = ValueType::Array; }
        self.align = (typeField.flags & 0x4000) != 0;
        let mut newChildCount = 0;
        let mut directChildDepth = 0u8;
        for i in (fieldIndex as usize + 1)..type_.typeFields.len() {
            if type_.typeFields[i].depth <= typeField.depth { break; }
            if directChildDepth == 0 { directChildDepth = type_.typeFields[i].depth; newChildCount += 1; }
            else if type_.typeFields[i].depth == directChildDepth { newChildCount += 1; }
        }
        self.hasValue = newChildCount == 0;
        self.children = (0..newChildCount).map(|_| TypeTemplateField::default()).collect();
        let mut childIndex = 0;
        let mut ret = true;
        for i in (fieldIndex as usize + 1)..type_.typeFields.len() {
            if type_.typeFields[i].depth <= typeField.depth { break; }
            if type_.typeFields[i].depth == directChildDepth {
                if !self.children[childIndex].from0D(type_, i as u32) { ret = false; }
                childIndex += 1;
            }
        }
        ret
    }

    fn fromClassDatabase(&mut self, file: &ClassDatabaseFile, type_: &ClassDatabaseType, fieldIndex: i32) -> bool {
        if type_.fields.len() <= fieldIndex as usize { return false; }
        let typeField = &type_.fields[fieldIndex as usize];
        self.isArray = (typeField.isArray & 1) != 0;
        self.name = typeField.fieldName.getString(file);
        self.type_ = typeField.typeName.getString(file);
        self.valueType = if !self.type_.is_empty() { Self::getValueTypeByTypeName(&self.type_) } else { ValueType::None };
        self.align = (typeField.flags2 & 0x4000) != 0;
        let mut newChildCount = 0;
        let mut directChildDepth = 0u8;
        for i in (fieldIndex as usize + 1)..type_.fields.len() {
            if type_.fields[i].depth <= typeField.depth { break; }
            if directChildDepth == 0 { directChildDepth = type_.fields[i].depth; newChildCount += 1; }
            else if type_.fields[i].depth == directChildDepth { newChildCount += 1; }
        }
        self.hasValue = type_.fields.len() <= fieldIndex as usize + 1 || newChildCount == 0;
        self.children = (0..newChildCount).map(|_| TypeTemplateField::default()).collect();
        let mut childIndex = 0;
        let mut ret = true;
        for i in (fieldIndex as usize + 1)..type_.fields.len() {
            if type_.fields[i].depth <= typeField.depth { break; }
            if type_.fields[i].depth == directChildDepth {
                if !self.children[childIndex].fromClassDatabase(file, type_, i as i32) { ret = false; }
                childIndex += 1;
            }
        }
        ret
    }

    fn from07(&mut self, typeField: &TypeField_07) -> bool {
        self.isArray = typeField.arrayFlag != 0;
        self.align = (typeField.flags2 & 0x4000) != 0;
        self.name = typeField.name.clone();
        self.type_ = typeField.type_.clone();
        self.valueType = if !self.type_.is_empty() { Self::getValueTypeByTypeName(&self.type_) } else { ValueType::None };
        self.hasValue = typeField.children.is_empty();
        self.children = (0..typeField.children.len()).map(|_| TypeTemplateField::default()).collect();
        for i in 0..typeField.children.len() {
            if !self.children[i].from07(&typeField.children[i]) { return false; }
        }
        true
    }

    fn getValueTypeByTypeName(type_: &str) -> ValueType {
        if eqIgnoreCase(type_, "string") { ValueType::String }
        else if eqIgnoreCase(type_, "SInt8") || eqIgnoreCase(type_, "char") { ValueType::Int8 }
        else if eqIgnoreCase(type_, "UInt8") || eqIgnoreCase(type_, "unsigned char") { ValueType::UInt8 }
        else if eqIgnoreCase(type_, "SInt16") || eqIgnoreCase(type_, "short") { ValueType::Int16 }
        else if eqIgnoreCase(type_, "UInt16") || eqIgnoreCase(type_, "unsigned short") { ValueType::UInt16 }
        else if eqIgnoreCase(type_, "SInt32") || eqIgnoreCase(type_, "int") || eqIgnoreCase(type_, "Type*") { ValueType::Int32 }
        else if eqIgnoreCase(type_, "UInt32") || eqIgnoreCase(type_, "unsigned int") { ValueType::UInt32 }
        else if eqIgnoreCase(type_, "SInt64") || eqIgnoreCase(type_, "long") { ValueType::Int64 }
        else if eqIgnoreCase(type_, "UInt64") || eqIgnoreCase(type_, "FileSize") || eqIgnoreCase(type_, "unsigned long") { ValueType::UInt64 }
        else if eqIgnoreCase(type_, "float") { ValueType::Float }
        else if eqIgnoreCase(type_, "double") { ValueType::Double }
        else if eqIgnoreCase(type_, "bool") { ValueType::Bool }
        else { ValueType::None }
    }
}

#[derive(Clone)]
struct TypeValueField {
    templateField: Option<TypeTemplateField>,
    children: Option<Vec<TypeValueField>>,
    value: Option<TypeValue>,
}

impl TypeValueField {
    const SizeOf: i32 = 0;

    fn empty() -> Self { Self { templateField: None, children: None, value: None } }

    fn new(value: TypeValue, template: TypeTemplateField, _childrenCount: i32, children: Option<Vec<TypeValueField>>) -> Self {
        Self { templateField: Some(template), children, value: Some(value) }
    }

    fn getByName(&self, name: &str) -> TypeValueField {
        if let Some(children) = &self.children {
            for child in children {
                if let Some(t) = &child.templateField { if t.name == name { return child.clone(); } }
            }
        }
        Self::empty()
    }

    fn getByIndex(&self, index: usize) -> TypeValueField {
        match &self.children {
            Some(children) if !children.is_empty() && index < children.len() => children[index].clone(),
            _ => Self::empty(),
        }
    }

    fn write<W: Write + Seek>(&self, w: &mut W, endian: bool) -> io::Result<()> {
        let template = self.templateField.as_ref().ok_or_else(|| Error::new(ErrorKind::InvalidData, "NullReferenceException"))?;
        let mut doPadding = template.align;
        if template.children.is_empty() && self.value.as_ref().map(|v| v.type_ != ValueType::ByteArray).unwrap_or(false) {
            let value = self.value.as_ref().unwrap();
            match template.valueType {
                ValueType::Bool | ValueType::Int8 | ValueType::UInt8 => w.write_all(&[(value.asInt() & 0xff) as u8])?,
                ValueType::Int16 | ValueType::UInt16 => {
                    let swapped = ((value.asInt() as u32) & 0xffff) << 16;
                    let out = if endian { swapped } else { swapped.swap_bytes() };
                    w.write_all(&(out as u16).to_le_bytes())?;
                }
                ValueType::Int32 | ValueType::UInt32 => {
                    let v = value.asInt() as u32;
                    if endian { w.write_all(&v.to_be_bytes())?; } else { w.write_all(&v.to_le_bytes())?; }
                }
                ValueType::Int64 | ValueType::UInt64 => {
                    let v = value.asInt64() as u64;
                    if endian { w.write_all(&v.to_be_bytes())?; } else { w.write_all(&v.to_le_bytes())?; }
                }
                ValueType::Float => {
                    let v = value.asFloat();
                    if endian { w.write_all(&v.to_be_bytes())?; } else { w.write_all(&v.to_le_bytes())?; }
                }
                ValueType::Double => {
                    let v = value.asDouble();
                    if endian { w.write_all(&v.to_be_bytes())?; } else { w.write_all(&v.to_le_bytes())?; }
                }
                _ => {}
            }
        } else if self.value.as_ref().map(|v| v.type_ == ValueType::String).unwrap_or(false) {
            let strVal = self.value.as_ref().unwrap().asString().unwrap_or("").as_bytes().to_vec();
            w.write_all(&(strVal.len() as u32).to_be_bytes())?;
            w.write_all(&strVal)?;
            if template.children.len() == 1 && template.children[0].align { doPadding = true; }
        } else if self.value.as_ref().map(|v| v.type_ == ValueType::Array || v.type_ == ValueType::ByteArray).unwrap_or(false) {
            let value = self.value.as_ref().unwrap();
            if value.type_ == ValueType::ByteArray {
                let bytes = value.asByteArray().unwrap_or(&[]);
                let len = bytes.len() as i32;
                if endian { w.write_all(&len.to_be_bytes())?; } else { w.write_all(&len.to_le_bytes())?; }
                w.write_all(bytes)?;
            } else {
                let curArrLen = value.asArray().map(|a| a.size).unwrap_or(0);
                if endian { w.write_all(&curArrLen.to_be_bytes())?; } else { w.write_all(&curArrLen.to_le_bytes())?; }
                if let Some(children) = &self.children {
                    for i in 0..curArrLen.max(0) as usize { children[i].write(w, endian)?; }
                }
            }
            if template.children.len() == 1 && template.children[0].align { doPadding = true; }
        } else if let Some(children) = &self.children {
            if !children.is_empty() {
                for child in children { child.write(w, endian)?; }
            }
        }
        if doPadding {
            let _paddingLen = 3 - ((((w.seek(SeekFrom::Current(0))? & 3) as i32) - 1) & 3);
        }
        Ok(())
    }

    fn getByteSize(&self, mut filePos: i32) -> io::Result<i32> {
        let template = self.templateField.as_ref().ok_or_else(|| Error::new(ErrorKind::InvalidData, "NullReferenceException"))?;
        let mut doPadding = template.align;
        if template.children.is_empty() && self.value.is_some() {
            match template.valueType {
                ValueType::Bool | ValueType::Int8 | ValueType::UInt8 => filePos += 1,
                ValueType::Int16 | ValueType::UInt16 => filePos += 2,
                ValueType::Int32 | ValueType::UInt32 | ValueType::Float => filePos += 4,
                ValueType::Int64 | ValueType::UInt64 | ValueType::Double => filePos += 8,
                _ => {}
            }
        } else if template.valueType == ValueType::String && self.value.is_some() {
            filePos += 4 + self.value.as_ref().unwrap().asString().unwrap_or("").len() as i32;
            if !template.children.is_empty() && template.children[0].align { doPadding = true; }
        } else if template.isArray && self.value.is_some() {
            filePos += 4;
            if eqIgnoreCase(&template.type_, "TypelessData") {
                filePos += self.value.as_ref().unwrap().asByteArray().map(|b| b.len()).unwrap_or(0) as i32;
            } else if let (Some(arr), Some(children)) = (self.value.as_ref().unwrap().asArray(), &self.children) {
                for i in 0..arr.size.max(0) as usize { filePos = children[i].getByteSize(filePos)?; }
            }
        } else if let Some(children) = &self.children {
            if !children.is_empty() {
                for child in children { filePos = child.getByteSize(filePos)?; }
            }
        }
        if doPadding { filePos = (filePos + 3) & !3; }
        Ok(filePos)
    }
}

// #endregion

// File : CLASSDATABASE
// #region File : CLASSDATABASE

#[derive(Clone, Default)]
struct FileString {
    fromStringTable: bool,
    stringTableOffset: u32,
    string: Option<String>,
}

impl FileString {
    fn empty() -> Self { Self::default() }

    fn getString(&self, file: &ClassDatabaseFile) -> String {
        if !self.fromStringTable { return self.string.clone().unwrap_or_default(); }
        if self.stringTableOffset >= file.header.stringTableLen { return String::new(); }
        file.strings.as_ref().map(|s| s[self.stringTableOffset as usize].clone()).unwrap_or_default()
    }

    fn new<R: Read + Seek>(r: &mut R) -> io::Result<Self> {
        Ok(Self { fromStringTable: true, stringTableOffset: r.readUInt32()?, string: None })
    }
}

#[derive(Clone)]
struct ClassDatabaseTypeField {
    typeName: FileString,
    fieldName: FileString,
    depth: u8,
    isArray: u8,
    size: u32,
    version: u16,
    flags2: u32,
}

impl ClassDatabaseTypeField {
    fn new<R: Read + Seek>(r: &mut R, version: i32) -> io::Result<Self> {
        let typeName = FileString::new(r)?;
        let fieldName = FileString::new(r)?;
        let depth = r.readByte()?;
        let isArray = r.readByte()?;
        let size = r.readUInt32()?;
        let mut ver = 1u16;
        if version < 1 {
            let index = r.readUInt32()?;
            if (index & 0x80000000) != 0 { ver = r.readUInt16()?; }
        } else if version >= 3 { ver = r.readUInt16()?; }
        let flags2 = r.readUInt32()?;
        Ok(Self { typeName, fieldName, depth, isArray, size, version: ver, flags2 })
    }
}

struct ClassDatabaseType {
    classId: u32,
    baseClass: u32,
    name: FileString,
    assemblyFileName: FileString,
    fields: Vec<ClassDatabaseTypeField>,
}

impl ClassDatabaseType {
    fn new<R: Read + Seek>(r: &mut R, version: i32, flags: u8) -> io::Result<Self> {
        let classId = r.readUInt32()?;
        let baseClass = r.readUInt32()?;
        let name = FileString::new(r)?;
        let assemblyFileName = if (flags & 1) != 0 { FileString::new(r)? } else { FileString::empty() };
        let fieldCount = r.readUInt32()?;
        let mut fields = Vec::with_capacity(fieldCount as usize);
        for _ in 0..fieldCount { fields.push(ClassDatabaseTypeField::new(r, version)?); }
        Ok(Self { classId, baseClass, name, assemblyFileName, fields })
    }

    fn makeTypeHash(&self, file: &ClassDatabaseFile) -> [u8; 16] {
        let mut data = Vec::new();
        for field in &self.fields {
            data.extend_from_slice(field.typeName.getString(file).as_bytes());
            data.extend_from_slice(field.fieldName.getString(file).as_bytes());
            data.extend_from_slice(&field.size.to_le_bytes());
            data.extend_from_slice(&(field.isArray as u32).to_le_bytes());
            data.extend_from_slice(&(field.version as u32).to_le_bytes());
            data.extend_from_slice(&(field.flags2 & 0x4000).to_le_bytes());
        }
        md5(&data)
    }

    fn makeScriptId(scriptName: &str, scriptNamespace: &str, scriptAssembly: &str) -> [u8; 16] {
        let mut data = Vec::new();
        data.extend_from_slice(scriptName.as_bytes());
        data.extend_from_slice(scriptNamespace.as_bytes());
        data.extend_from_slice(scriptAssembly.as_bytes());
        md5(&data)
    }
}

#[derive(Clone, Default)]
struct ClassDatabaseFileHeader {
    header: u32,
    fileVersion: u8,
    flags: u8,
    compressionType: u8,
    compressedSize: u32,
    uncompressedSize: u32,
    unityVersions: Vec<String>,
    stringTableLen: u32,
    stringTablePos: u32,
}

impl ClassDatabaseFileHeader {
    fn new<R: Read + Seek>(r: &mut R) -> io::Result<Self> {
        const Header_CLDB: u32 = (b'c' as u32) << 24 | (b'l' as u32) << 16 | (b'd' as u32) << 8 | b'b' as u32;
        let header = r.readUInt32()?;
        if header != Header_CLDB { return Err(bad("Bad Header")); }
        let fileVersion = r.readByte()?;
        let flags = if fileVersion >= 4 { r.readByte()? } else { 0 };
        let (compressionType, compressedSize, uncompressedSize) = if fileVersion >= 2 {
            (r.readByte()?, r.readUInt32()?, r.readUInt32()?)
        } else { (0, 0, 0) };
        let unityVersions = if fileVersion == 0 {
            let skip = r.readByte()? as i64;
            r.skip(skip)?;
            Vec::new()
        } else {
            r.readL8FArray(|r| {
                let n = r.readByte()? as usize;
                let b = r.readBytes(n)?;
                Ok(b.iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect())
            })?
        };
        Ok(Self { header, fileVersion, flags, compressionType, compressedSize, uncompressedSize, unityVersions, stringTableLen: r.readUInt32()?, stringTablePos: r.readUInt32()? })
    }
}

#[derive(Clone, Default)]
struct FileRef {
    offset: u32,
    length: u32,
    name: String,
}

struct PackageHeader {
    magic: u32,
    fileVersion: u8,
    compressionType: u8,
    stringTableOffset: u32,
    stringTableLenUncompressed: u32,
    stringTableLenCompressed: u32,
    fileBlockSize: u32,
    fileCount: u32,
    files: Vec<FileRef>,
}

impl PackageHeader {
    fn new<R: Read + Seek>(_r: &mut R) -> io::Result<Self> { Err(unimplemented("NotImplementedException")) }
}

struct DatabasePackage {
    valid: bool,
    header: PackageHeader,
    files: Vec<ClassDatabaseFile>,
    strings: Vec<String>,
}

impl DatabasePackage {
    fn new<R: Read + Seek>(_r: &mut R) -> io::Result<Self> { Err(unimplemented("NotImplementedException")) }
}

struct ClassDatabaseFile {
    valid: bool,
    dontFreeStringTable: bool,
    header: ClassDatabaseFileHeader,
    classes: Vec<ClassDatabaseType>,
    strings: Option<Vec<String>>,
}

impl ClassDatabaseFile {
    fn new<R: Read + Seek>(r: &mut R) -> io::Result<Self> {
        let header = ClassDatabaseFileHeader::new(r)?;
        let _compressedFilePos = r.tell()?;
        let _postHeaderPos = r.tell()?;
        if header.compressionType != 0 && header.compressionType < 3 {
            let decoded = match header.compressionType {
                1 => decompressLz4(r, header.compressedSize as i32, header.uncompressedSize as i32),
                2 => decompressLzma(r, header.compressedSize as i32 - LZMAPropsSize, header.uncompressedSize as i32),
                _ => Ok(Vec::new()),
            };
            match decoded {
                Ok(ds) => { if ds.len() != header.uncompressedSize as usize { return Ok(Self { valid: false, dontFreeStringTable: false, header, classes: Vec::new(), strings: None }); } }
                Err(_) => { return Ok(Self { valid: false, dontFreeStringTable: false, header, classes: Vec::new(), strings: None }); }
            }
        }
        let version = header.fileVersion as i32;
        let flags = header.flags;
        let classes = r.readL32FArray(|r| ClassDatabaseType::new(r, version, flags), false)?;
        Ok(Self { valid: false, dontFreeStringTable: false, header, classes, strings: None })
    }
}

// #endregion

// File : BUNDLE
// #region File : BUNDLE

#[derive(Clone, Copy, Default)]
struct HeaderFlag(u32);
impl HeaderFlag {
    const Compressed: u32 = 0x3F;
    const HasDirectoryInfo: u32 = 0x40;
    const ListAtEnd: u32 = 0x80;
    const Unknown: u32 = 0x100;
    fn contains(self, bit: u32) -> bool { (self.0 & bit) != 0 }
}

#[derive(Clone, Default)]
struct BundleDirectory {
    offset: u64,
    decompressedSize: u64,
    flags: u32,
    name: String,
}

#[derive(Clone, Default)]
struct BundleBlock {
    decompressedSize: u32,
    compressedSize: u32,
    flags: u16,
}

struct BlockAndDirectory {
    checksumLow: u64,
    checksumHigh: u64,
    blocks: Vec<BundleBlock>,
    directories: Vec<BundleDirectory>,
}

impl BlockAndDirectory {
    fn new<R: Read + Seek>(r: &mut R) -> io::Result<Self> {
        Ok(Self {
            checksumLow: r.readUInt64()?,
            checksumHigh: r.readUInt64()?,
            blocks: r.readL32FArray(|r| Ok(BundleBlock { decompressedSize: r.readUInt32E()?, compressedSize: r.readUInt32E()?, flags: r.readUInt16E()? }), true)?,
            directories: r.readL32FArray(|r| Ok(BundleDirectory { offset: r.readUInt64E()?, decompressedSize: r.readUInt64E()?, flags: r.readUInt32E()?, name: va(r, 400)? }), true)?,
        })
    }
}

struct BundleFile {
    success: bool,
    signature: String,
    fileVersion: u32,
    minPlayerVersion: String,
    fileEngineVersion: String,
    fileSize: u64,
    blocks3: Vec<BundleBlock>,
    directories3: Vec<BundleDirectory>,
    blockAndDirectory6: Option<BlockAndDirectory>,
    minimumStreamedBytes: u32,
    dataOffs: u32,
    numberOfAssetsToDownload: u32,
    unknown2: u32,
    unknown3: u8,
    compressedSize: u32,
    decompressedSize: u32,
    flags: HeaderFlag,
}

impl BundleFile {
    fn getU6InfoOffset(&self) -> i64 {
        if self.flags.contains(HeaderFlag::ListAtEnd) { if self.fileSize == 0 { -1 } else { (self.fileSize - self.compressedSize as u64) as i64 } }
        else {
            let mut ret = self.minPlayerVersion.len() as i64 + self.fileEngineVersion.len() as i64 + 0x1A;
            ret += if self.flags.contains(HeaderFlag::Unknown) { 0x0A } else { self.signature.len() as i64 + 1 };
            if self.fileVersion >= 7 { ret = (ret + 15) & !15; }
            ret
        }
    }

    fn getU6DataOffset(&self) -> i64 {
        let mut ret = 0i64;
        if self.signature == "UnityArchive" { return self.compressedSize as i32 as i64; }
        else if self.signature == "UnityFS" || self.signature == "UnityWeb" {
            ret = self.minPlayerVersion.len() as i64 + self.fileEngineVersion.len() as i64 + 0x1A;
            ret += if self.flags.contains(HeaderFlag::Unknown) { 0x0A } else { self.signature.len() as i64 + 1 };
            if self.fileVersion >= 7 { ret = (ret + 15) & !15; }
        }
        if !self.flags.contains(HeaderFlag::ListAtEnd) { ret += self.compressedSize as i32 as i64; }
        ret
    }

    fn new<R: Read + Seek>(r: &mut R) -> io::Result<Self> {
        let mut file = Self {
            success: false, signature: va(r, 13)?, fileVersion: 0, minPlayerVersion: String::new(), fileEngineVersion: String::new(),
            fileSize: 0, blocks3: Vec::new(), directories3: Vec::new(), blockAndDirectory6: None,
            minimumStreamedBytes: 0, dataOffs: 0, numberOfAssetsToDownload: 0, unknown2: 0, unknown3: 0,
            compressedSize: 0, decompressedSize: 0, flags: HeaderFlag(0),
        };
        file.fileVersion = if file.signature == "UnityArchive" { 6 } else { r.readUInt32E()? };
        if file.fileVersion >= 6 {
            if file.fileVersion != 6 && file.fileVersion != 7 { Log::info("That file version is unknown!"); return Ok(file); }
        } else if file.fileVersion == 3 {
            if !startsWithIgnoreCase(&file.signature, "UnityRaw") || !startsWithIgnoreCase(&file.signature, "UnityWeb") { Log::info("AssetBundleHeader : Unknown file type!"); return Ok(file); }
        }
        file.minPlayerVersion = va(r, 24)?;
        file.fileEngineVersion = va(r, 64)?;
        let mut hasCompression = false;
        if file.fileVersion >= 6 {
            file.fileSize = r.readUInt64E()?;
            file.compressedSize = r.readUInt32E()?;
            file.decompressedSize = r.readUInt32E()?;
            file.flags = HeaderFlag(r.readUInt32E()?);
            if file.signature == "UnityArchive" { file.flags.0 |= HeaderFlag::HasDirectoryInfo; }
            else if file.signature == "UnityWeb" { file.signature = "UnityFS".into(); file.flags.0 |= HeaderFlag::Unknown; }
            else if file.signature == "UnityRaw" { file.flags.0 |= HeaderFlag::HasDirectoryInfo; }
            r.seekTo(file.getU6InfoOffset())?;
            let mut decoded: Option<Vec<u8>> = None;
            if file.flags.contains(HeaderFlag::Compressed) {
                let compressionType = (file.flags.0 & 0x3F) as u8;
                if compressionType < 4 {
                    hasCompression = true;
                    let result = (|| -> io::Result<(bool, Option<Vec<u8>>)> {
                        let mut decompressSuccess = false;
                        let mut ds = None;
                        match compressionType {
                            0 => { if file.compressedSize == file.decompressedSize { decompressSuccess = true; } }
                            1 => { ds = Some(decompressLzma(r, file.compressedSize as i32, file.decompressedSize as i32)?); decompressSuccess = true; }
                            2 | 3 => { ds = Some(decompressLz4(r, file.compressedSize as i32, file.decompressedSize as i32)?); decompressSuccess = true; }
                            _ => {}
                        }
                        Ok((decompressSuccess, ds))
                    })();
                    match result {
                        Ok((decompressSuccess, ds)) => {
                            let len = ds.as_ref().map(|d| d.len() as u64).unwrap_or_else(|| r.length().unwrap_or(0));
                            if !decompressSuccess || len != file.decompressedSize as u64 { return Ok(file); }
                            decoded = ds;
                        }
                        Err(e) => {
                            Log::info("AssetBundleFile.Read : Failed to decompress the directory!");
                            return Err(e);
                        }
                    }
                }
            }
            if hasCompression || !file.flags.contains(HeaderFlag::Compressed) {
                if let Some(bytes) = decoded {
                    let mut dr = Cursor::new(bytes);
                    file.blockAndDirectory6 = Some(BlockAndDirectory::new(&mut dr)?);
                } else {
                    file.blockAndDirectory6 = Some(BlockAndDirectory::new(r)?);
                }
            }
        } else if file.fileVersion == 3 {
            file.minimumStreamedBytes = r.readUInt32E()?;
            file.dataOffs = r.readUInt32E()?;
            file.numberOfAssetsToDownload = r.readUInt32E()?;
            file.blocks3 = r.readL32FArray(|r| Ok(BundleBlock { compressedSize: r.readUInt32E()?, decompressedSize: r.readUInt32E()?, flags: 0 }), true)?;
            if file.fileVersion >= 2 { file.fileSize = r.readUInt32E()? as u64; }
            if file.fileVersion >= 3 { file.unknown2 = r.readUInt32E()?; }
            file.unknown3 = r.readByte()?;
            if file.signature.starts_with("UnityRaw") {
                r.seekTo(file.dataOffs as i64)?;
                file.directories3 = r.readL32FArray(|r| Ok(BundleDirectory { name: va(r, 400)?, offset: r.readUInt32E()? as u64, decompressedSize: r.readUInt32E()? as u64, flags: 0 }), true)?;
            } else { return Ok(file); }
        } else { Log::info("AssetBundleFile.Read : Unknown file version!"); return Ok(file); }
        file.success = file.verify();
        Ok(file)
    }

    fn write<W: Write + Seek>(&mut self, w: &mut W) -> io::Result<()> {
        writeZASCII(w, &self.signature)?;
        writeE32(w, self.fileVersion)?;
        writeZASCII(w, &self.minPlayerVersion)?;
        writeZASCII(w, &self.fileEngineVersion)?;
        if self.fileVersion >= 6 {
            writeE64(w, self.fileSize)?;
            writeE32(w, self.compressedSize)?;
            writeE32(w, self.decompressedSize)?;
            writeE32(w, self.flags.0)?;
            if self.signature == "UnityWeb" || self.signature == "UnityRaw" { writeByte(w, 0)?; }
            if self.fileVersion >= 7 {
                let pos = w.seek(SeekFrom::Current(0))? as i64;
                let aligned = (pos + 15) & !15;
                if aligned > pos { w.write_all(&vec![0u8; (aligned - pos) as usize])?; }
            }
        } else if self.fileVersion == 3 {
            writeE32(w, self.dataOffs)?;
            writeE32(w, self.numberOfAssetsToDownload)?;
            writeE32(w, self.blocks3.len() as u32)?;
            for v in &self.blocks3 {
                writeE32(w, v.compressedSize)?;
                writeE32(w, v.decompressedSize)?;
            }
            if self.fileVersion >= 2 { writeE32(w, self.fileSize as u32)?; }
            if self.fileVersion >= 3 { writeE32(w, self.unknown2)?; }
            writeByte(w, self.unknown3)?;
        }
        Ok(())
    }

    fn verify(&self) -> bool {
        if self.fileVersion >= 6 {
            if self.blockAndDirectory6.is_none() {
                if self.flags.contains(HeaderFlag::Compressed) { return true; }
                Log::info("[ERROR] Unable to process the bundle directory.");
                return false;
            } else {
                if let Some(dir) = &self.blockAndDirectory6 {
                    for block in &dir.blocks { if (block.flags & 0x3F) != 0 { return true; } }
                }
                return true;
            }
        } else if self.fileVersion == 3 {
            if self.signature == "UnityWeb" { return true; }
            else if self.blocks3.is_empty() { Log::info("[ERROR] Unable to process the bundle directory."); return false; }
            return true;
        }
        Log::info("Open as bundle: [ERROR] Unknown bundle file version.");
        false
    }

    fn unpack(&mut self) -> io::Result<bool> {
        let mut w = File::create(r"C:\T_\temp")?;
        if self.fileVersion >= 6 {
            let compressionType = (self.flags.0 & 0x3F) as u8;
            if compressionType >= 4 { return Ok(false); }
            if self.flags.contains(HeaderFlag::Unknown) { self.signature = "UnityWeb".into(); }
            self.write(&mut w)?;
            if self.flags.contains(HeaderFlag::Unknown) { self.signature = "UnityFS".into(); }
            let curFilePos = self.getU6InfoOffset();
            let _curUpFilePos = curFilePos;
        } else if self.fileVersion == 3 {
            if self.signature != "UnityWeb" { return Ok(false); }
        }
        Ok(false)
    }

    fn createTable<R: Read + Seek>(&self, r: &mut R) -> BundleTable { BundleTable::new(self, r) }
}

struct BundleTable {
    #[allow(dead_code)]
    fileSignature: String,
}

impl BundleTable {
    fn new<R: Read + Seek>(file: &BundleFile, _r: &mut R) -> Self { Self { fileSignature: file.signature.clone() } }
}

// #endregion

// File : RESOURCES
// #region File : RESOURCES

struct ResourcesFile {
    success: bool,
}

impl ResourcesFile {
    fn new<R: Read + Seek>(_r: &mut R) -> Self { Self { success: false } }
}

// #endregion

// File : GENERIC
// #region File : GENERIC

struct GenericFile;

// #endregion

impl ArcBinary for Binary_Unity {
    fn read<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let mut r = VfsRef { inner: r };
            let bundleFile = BundleFile::new(&mut r)?;
            if bundleFile.success {
                return Ok(());
            }
            r.seekTo(0)?;
            let assetsFile = AssetsFile::new(&mut r)?;
            if assetsFile.success {
                let _table = assetsFile.createTable(&mut r)?;
                return Ok(());
            }
            r.seekTo(0)?;
            let resourcesFile = ResourcesFile::new(&mut r);
            if resourcesFile.success {
                return Ok(());
            }
            Ok(())
        })
    }

    fn write<'a>(&'a self, _source: &'a BinaryArchive, _w: Option<&'a mut dyn Write>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move { Ok(()) })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move { Ok(None) })
    }
}

// #endregion
