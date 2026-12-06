// PORT-SOURCE: Families/GameX.EA/Bioware/Formats/Binary.cs
// PORT-SHA: unstamped
// PORT-STATUS: partial
//
// Ported: Binary_Gff. Binary_Myp is formats/bioware+hero/binary.rs.
// Binary_Key is formats/bioware+infinity/binary.rs.
// Binary_Aurora lives in formats/bioware+aurora/binary.rs.
// Not ported: TOR.HashLookup and WAR.HashLookup. gamex-resource leaves both as
// stubs, so the lookup is an empty map and every row is named {hash:02X}.bin.
// No hash dictionary is invented.

use std::collections::HashMap;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::atomic::Ordering;
use std::sync::{Arc, LazyLock, Mutex};
use gamex::binary::{ArcBinary, Archive, BinaryArchive, Stream, Task};
use gamex::meta::{directoryName, FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};
use gamex_uncore::formats::compression::Compression;
use openx_vfx::vfx::VfsRead;

pub(crate) const KEY_MAGIC: u32 = 0x2059454B; // "KEY "
pub(crate) const KEY_VERSION: u32 = 0x20203156; // "V1  "
pub(crate) const BIFF_MAGIC: u32 = 0x46464942; // "BIFF"
pub(crate) const BIFF_VERSION: u32 = 0x20203156; // "V1  "
pub(crate) const BIFC_MAGIC: u32 = 0x43464942; // "BIFC"
const BIFC_VERSION: u32 = 0x302E3156; // "V1.0"

pub(crate) fn unknownHex(magic: u32) -> Error { Error::new(ErrorKind::InvalidData, format!("Unknown File Type {magic:08X}")) }
pub(crate) fn unknownDec(magic: u32) -> Error { Error::new(ErrorKind::InvalidData, format!("Unknown File Type {magic}")) }
pub(crate) fn bad(msg: &str) -> Error { Error::new(ErrorKind::InvalidData, msg) }

// #region Binary_Gff

type GffMap = Arc<Mutex<HashMap<String, GffValue>>>;

#[derive(Clone)]
enum GffValue {
    Byte(u8),
    Char(u16),
    Word(u16),
    Short(i16),
    DWord(u32),
    Int(i32),
    DWord64(u64),
    Int64(i64),
    Float(f32),
    Double(f64),
    Str(Option<String>),
    ResRef(Option<String>),
    Loc { dialogID: u32, values: Vec<(u32, Option<String>)> },
    Bytes(Vec<u8>),
    Struct(GffMap),
    List(Vec<GffMap>),
}

pub struct Binary_Gff {
    type_: u32,
    root: GffMap,
    index: HashMap<u32, GffMap>,
}

impl Binary_Gff {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let g = parseGff(r)?;
            Ok(Tag::Info(Arc::new(g) as Arc<dyn IHaveMetaInfo>))
        })
    }

    fn typeName(&self) -> String {
        match self.type_ {
            0x20474c44 => "DLG".into(),
            0x20424451 => "QDB".into(),
            0x20545351 => "QST".into(),
            n => n.to_string(),
        }
    }
}

impl IHaveMetaInfo for Binary_Gff {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![MetaInfo::new(Some("BinaryGFF".into()), Tag::None, vec![
            MetaInfo::new(Some(format!("Type: {}", self.typeName())), Tag::None, vec![], false),
        ], false)]
    }
}

fn parseGff(r: &mut (impl Read + Seek)) -> io::Result<Binary_Gff> {
    let type_ = readU32(r)?;
    let version = readU32(r)?;
    let structOffset = readU32(r)?;
    let structCount = readU32(r)?;
    let fieldOffset = readU32(r)?;
    let fieldCount = readU32(r)?;
    let labelOffset = readU32(r)?;
    let labelCount = readU32(r)?;
    let fieldDataOffset = readU32(r)?;
    _ = readU32(r)?;
    let fieldIndicesOffset = readU32(r)?;
    _ = readU32(r)?;
    let listIndicesOffset = readU32(r)?;
    _ = readU32(r)?;
    if version != 0x322e3356 && version != 0x332e3356 { return Err(bad("BAD MAGIC")); }

    seekTo(r, structOffset as u64)?;
    let mut structs: Vec<GffMap> = Vec::new();
    let mut counts = Vec::new();
    let mut dataOffs = Vec::new();
    let mut index = HashMap::new();
    for _ in 0..structCount {
        let id = readU32(r)?;
        let data = readU32(r)?;
        let count = readU32(r)?;
        let map = Arc::new(Mutex::new(HashMap::new()));
        if id != 0 {
            map.lock().unwrap_or_else(|p| p.into_inner()).insert("_".into(), GffValue::DWord(id));
            if index.contains_key(&id) { return Err(bad("An item with the same key has already been added.")); }
            index.insert(id, map.clone());
        }
        structs.push(map);
        counts.push(count);
        dataOffs.push(data);
    }

    seekTo(r, fieldOffset as u64)?;
    let mut fields = Vec::new();
    for _ in 0..fieldCount {
        let typ = readU32(r)?;
        let label = readU32(r)?;
        let data = readU32(r)?;
        let value = gffValue(r, typ, data, &structs, fieldDataOffset, listIndicesOffset)?;
        fields.push((label, value));
    }

    seekTo(r, labelOffset as u64)?;
    let mut labels = Vec::new();
    for _ in 0..labelCount { labels.push(fixedAString(&readExact(r, 16)?)); }

    for i in 0..structCount as usize {
        let count = counts[i];
        let data = dataOffs[i];
        if count == 1 {
            let (label, value) = fields.get(data as usize).cloned().ok_or_else(|| bad("IndexOutOfRangeException"))?;
            let name = labels.get(label as usize).cloned().ok_or_else(|| bad("IndexOutOfRangeException"))?;
            gffAdd(&structs[i], name, value)?;
            continue;
        }
        seekTo(r, fieldIndicesOffset.wrapping_add(data) as u64)?;
        let mut idxs = Vec::new();
        for _ in 0..count { idxs.push(readU32(r)?); }
        for idx in idxs {
            let (label, value) = fields.get(idx as usize).cloned().ok_or_else(|| bad("IndexOutOfRangeException"))?;
            let name = labels.get(label as usize).cloned().ok_or_else(|| bad("IndexOutOfRangeException"))?;
            gffAdd(&structs[i], name, value)?;
        }
    }
    if structs.is_empty() { return Err(bad("IndexOutOfRangeException")); }
    Ok(Binary_Gff { type_, root: structs[0].clone(), index })
}

fn gffAdd(map: &GffMap, name: String, value: GffValue) -> io::Result<()> {
    let mut guard = map.lock().unwrap_or_else(|p| p.into_inner());
    if guard.contains_key(&name) { return Err(bad("An item with the same key has already been added.")); }
    guard.insert(name, value);
    Ok(())
}

fn gffValue(r: &mut (impl Read + Seek + ?Sized), typ: u32, data: u32, structs: &[GffMap], fieldDataOffset: u32, listIndicesOffset: u32) -> io::Result<GffValue> {
    match typ {
        0 => return Ok(GffValue::Byte(data as u8)),
        1 => return Ok(GffValue::Char(data as u16)),
        2 => return Ok(GffValue::Word(data as u16)),
        3 => return Ok(GffValue::Short(data as i16)),
        4 => return Ok(GffValue::DWord(data)),
        5 => return Ok(GffValue::Int(data as i32)),
        8 => return Ok(GffValue::Float(f32::from_bits(data))),
        14 => {
            let s = structs.get(data as usize).cloned().ok_or_else(|| bad("IndexOutOfRangeException"))?;
            return Ok(GffValue::Struct(s));
        }
        15 => {
            seekTo(r, listIndicesOffset.wrapping_add(data) as u64)?;
            let n = readU32(r)?;
            let mut list = Vec::new();
            for _ in 0..n {
                let idx = readU32(r)? as usize;
                if idx >= structs.len() { return Err(bad("Exception")); }
                list.push(structs[idx].clone());
            }
            return Ok(GffValue::List(list));
        }
        _ => {}
    }
    seekTo(r, fieldDataOffset.wrapping_add(data) as u64)?;
    match typ {
        6 => Ok(GffValue::DWord64(readU64(r)?)),
        7 => Ok(GffValue::Int64(readI64(r)?)),
        9 => Ok(GffValue::Double(readF64(r)?)),
        10 => Ok(GffValue::Str(readL32UString(r)?)),
        11 => Ok(GffValue::ResRef(readL8UString(r)?)),
        12 => {
            skip(r, 4)?;
            let dialogID = readU32(r)?;
            let n = readU32(r)?;
            let mut values = Vec::new();
            for _ in 0..n { values.push((readU32(r)?, readL32UString(r)?)); }
            Ok(GffValue::Loc { dialogID, values })
        }
        13 => {
            let n = readU32(r)? as usize;
            Ok(GffValue::Bytes(readExact(r, n)?))
        }
        _ => Err(bad(&typ.to_string())),
    }
}

fn readL32UString(r: &mut (impl Read + Seek + ?Sized)) -> io::Result<Option<String>> {
    let n = readU32(r)? as usize;
    if n == 0 { return Ok(None); }
    Ok(Some(utf8Trim(&readExact(r, n)?)))
}

fn readL8UString(r: &mut (impl Read + ?Sized)) -> io::Result<Option<String>> {
    let mut b = [0u8; 1];
    r.read_exact(&mut b)?;
    let n = b[0] as usize;
    if n == 0 { return Ok(None); }
    Ok(Some(utf8Trim(&readExact(r, n)?)))
}

fn utf8Trim(b: &[u8]) -> String {
    let mut n = b.len();
    while n > 0 && b[n - 1] == 0 { n -= 1; }
    String::from_utf8_lossy(&b[..n]).into_owned()
}

// #endregion

pub(crate) fn readBifc(source: &BinaryArchive, r: &mut dyn VfsRead, files: &mut Vec<Arc<FileSource>>, rel: Option<&str>, tagPath: Option<&str>, map: Option<&HashMap<u32, (String, u16)>>, tiles: Option<&HashMap<u32, (String, u16)>>, setVersion: bool, aurora: bool) -> io::Result<()> {
    let inflated = inflateBifc(r)?;
    if setVersion {
        let mut tag = source.base.tag.lock().unwrap_or_else(|p| p.into_inner());
        if !matches!(*tag, Tag::Map(_)) { *tag = Tag::Bytes(inflated.clone()); }
    }
    let mut inner = Cursor::new(inflated);
    let magic = readU32(&mut inner)?;
    if magic != BIFF_MAGIC { return Err(if aurora { unknownHex(magic) } else { unknownDec(magic) }); }
    if aurora { crate::bioware::formats::aurora::binary::auroraReadBiff(source, &mut inner, files, rel, tagPath, map, setVersion) }
    else { crate::bioware::formats::infinity::binary::keyReadBiff(source, &mut inner, files, rel, tagPath, map, tiles, setVersion) }
}

pub(crate) fn readStored(source: &BinaryArchive, r: Option<&mut dyn VfsRead>, file: &Arc<FileSource>, aurora: bool) -> io::Result<Option<Stream>> {
    if let Tag::Str(path) = &file.tag {
        return Ok(Some(Box::new(Cursor::new(readPath(path, file.offset, file.fileSize, aurora)?)) as Stream));
    }
    let fromTag = {
        let tag = source.base.tag.lock().unwrap_or_else(|p| p.into_inner());
        if let Tag::Bytes(b) = &*tag { Some(sliceAt(b, file.offset, file.fileSize)) } else { None }
    };
    if let Some(bytes) = fromTag { return Ok(Some(Box::new(Cursor::new(bytes?)) as Stream)); }
    if source.magic.load(Ordering::Relaxed) == BIFC_MAGIC {
        let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
        seekTo(r, 0)?;
        let magic = readU32(r)?;
        if magic != BIFC_MAGIC { return Err(if aurora { unknownHex(magic) } else { unknownDec(magic) }); }
        let inflated = inflateBifc(r)?;
        return Ok(Some(Box::new(Cursor::new(sliceAt(&inflated, file.offset, file.fileSize)?)) as Stream));
    }
    let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
    if file.offset < 0 || file.fileSize < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
    seekTo(r, file.offset as u64)?;
    Ok(Some(Box::new(Cursor::new(readSome(r, file.fileSize as usize)?)) as Stream))
}

pub(crate) fn inflateBifc(r: &mut dyn VfsRead) -> io::Result<Vec<u8>> {
    let version = readU32(r)?;
    if version != BIFC_VERSION { return Err(bad("BAD MAGIC")); }
    let uncompressed = readU32(r)?;
    if uncompressed > i32::MAX as u32 { return Err(bad("zlib")); }
    let uncompressed = uncompressed as usize;
    let mut output = Vec::new();
    while output.len() < uncompressed {
        let declen = readU32(r)? as usize;
        let complen = readU32(r)?;
        if declen == 0 || complen == 0 || declen > i32::MAX as usize || complen > i32::MAX as u32 { return Err(bad("zlib")); }
        let chunk = r.decompressZlib(complen as i32, declen as i32, false)?;
        if chunk.len() < declen { return Err(bad("zlib")); }
        let room = uncompressed - output.len();
        let take = declen.min(room);
        output.extend_from_slice(&chunk[..take]);
    }
    Ok(output)
}

fn readPath(path: &str, offset: i64, size: i64, aurora: bool) -> io::Result<Vec<u8>> {
    let mut br = std::fs::File::open(path)?;
    let magic = readU32(&mut br)?;
    if magic == BIFC_MAGIC {
        let inflated = inflateBifc(&mut br)?;
        return sliceAt(&inflated, offset, size);
    }
    let _ = aurora;
    if offset < 0 || size < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
    seekTo(&mut br, offset as u64)?;
    readSome(&mut br, size as usize)
}

pub(crate) fn sliceAt(data: &[u8], offset: i64, size: i64) -> io::Result<Vec<u8>> {
    if offset < 0 || size < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
    let o = offset as usize;
    let n = size as usize;
    let end = o.checked_add(n).ok_or_else(|| Error::new(ErrorKind::InvalidInput, "OverflowException"))?;
    if end > data.len() { return Err(Error::new(ErrorKind::InvalidInput, "Offset and length were out of bounds.")); }
    Ok(data[o..end].to_vec())
}

pub(crate) fn readName(r: &mut dyn VfsRead, offset: u32, length: u16) -> io::Result<String> {
    if length == 0 { return Ok(String::new()); }
    seekTo(r, offset as u64)?;
    Ok(bifName(&readSome(r, length as usize)?))
}

fn bifName(b: &[u8]) -> String { ascii(b, true, false).replace('\\', "/") }
pub(crate) fn resRef(b: &[u8]) -> String { ascii(b, true, true) }
fn fixedAString(b: &[u8]) -> String { ascii(b, false, false) }

fn ascii(b: &[u8], stop: bool, trim: bool) -> String {
    let n = if stop {
        b.iter().position(|c| *c == 0).unwrap_or(b.len())
    }
    else {
        let mut n = b.len();
        while n > 0 && b[n - 1] == 0 { n -= 1; }
        n
    };
    let s: String = b[..n].iter().map(|c| if *c < 128 { *c as char } else { '?' }).collect();
    if trim { s.trim().to_string() } else { s }
}

pub(crate) fn bifPath(binPath: &str, name: &str) -> String {
    let full = fullPath(binPath, name);
    if std::path::Path::new(&full).is_file() { return full; }
    let dir = directoryName(binPath);
    let parent = directoryName(&dir);
    if parent.is_empty() { return full; }
    let folder = dir.rsplit(['\\', '/']).next().unwrap_or("");
    if folder.is_empty() { return full; }
    let slash = name.replace('\\', "/");
    let prefix = format!("{}/", folder.to_ascii_lowercase());
    if slash.to_ascii_lowercase().starts_with(&prefix) {
        let sep = std::path::MAIN_SEPARATOR;
        return fullPath(&format!("{parent}{sep}key"), name);
    }
    full
}

fn fullPath(binPath: &str, name: &str) -> String {
    let rel = name.replace('/', std::path::MAIN_SEPARATOR_STR).replace('\\', std::path::MAIN_SEPARATOR_STR);
    let dir = directoryName(binPath);
    let sep = std::path::MAIN_SEPARATOR;
    let joined = if dir.is_empty() { rel } else { format!("{dir}{sep}{rel}") };
    let path = std::path::PathBuf::from(&joined);
    let abs = if path.is_absolute() { path } else { std::env::current_dir().unwrap_or_default().join(path) };
    abs.to_string_lossy().into_owned()
}

pub(crate) fn readU32(r: &mut (impl Read + ?Sized)) -> io::Result<u32> { let mut b = [0u8; 4]; r.read_exact(&mut b)?; Ok(u32::from_le_bytes(b)) }
pub(crate) fn readU16(r: &mut (impl Read + ?Sized)) -> io::Result<u16> { let mut b = [0u8; 2]; r.read_exact(&mut b)?; Ok(u16::from_le_bytes(b)) }
pub(crate) fn readU64(r: &mut (impl Read + ?Sized)) -> io::Result<u64> { let mut b = [0u8; 8]; r.read_exact(&mut b)?; Ok(u64::from_le_bytes(b)) }
pub(crate) fn readI32(r: &mut (impl Read + ?Sized)) -> io::Result<i32> { let mut b = [0u8; 4]; r.read_exact(&mut b)?; Ok(i32::from_le_bytes(b)) }
pub(crate) fn readI64(r: &mut (impl Read + ?Sized)) -> io::Result<i64> { let mut b = [0u8; 8]; r.read_exact(&mut b)?; Ok(i64::from_le_bytes(b)) }
fn readF64(r: &mut (impl Read + ?Sized)) -> io::Result<f64> { let mut b = [0u8; 8]; r.read_exact(&mut b)?; Ok(f64::from_le_bytes(b)) }
pub(crate) fn readExact(r: &mut (impl Read + ?Sized), n: usize) -> io::Result<Vec<u8>> { let mut b = vec![0u8; n]; r.read_exact(&mut b)?; Ok(b) }
pub(crate) fn readSome(r: &mut (impl Read + ?Sized), n: usize) -> io::Result<Vec<u8>> {
    let mut b = vec![0u8; n];
    let mut filled = 0;
    while filled < n {
        let k = r.read(&mut b[filled..])?;
        if k == 0 { break; }
        filled += k;
    }
    b.truncate(filled);
    Ok(b)
}
pub(crate) fn seekTo(r: &mut (impl Seek + ?Sized), offset: u64) -> io::Result<()> { r.seek(SeekFrom::Start(offset))?; Ok(()) }
pub(crate) fn seekToI(r: &mut (impl Seek + ?Sized), offset: i64) -> io::Result<()> {
    if offset < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
    seekTo(r, offset as u64)
}
fn skip(r: &mut (impl Seek + ?Sized), n: i64) -> io::Result<()> { r.seek(SeekFrom::Current(n))?; Ok(()) }

#[cfg(test)]
mod keyTests {
    use super::*;
    use crate::bioware::formats::infinity::binary::Binary_Key;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::{createFileSystem, FamilyGame, SystemPath};
    use std::io::Cursor;

    fn emptyKey() -> Vec<u8> {
        let mut b = Vec::new();
        b.extend_from_slice(&KEY_MAGIC.to_le_bytes());
        b.extend_from_slice(&KEY_VERSION.to_le_bytes());
        b.extend_from_slice(&0u32.to_le_bytes());
        b.extend_from_slice(&0u32.to_le_bytes());
        b.extend_from_slice(&24u32.to_le_bytes());
        b.extend_from_slice(&24u32.to_le_bytes());
        b
    }

    #[test]
    fn emptyKeyListsNoFiles() {
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some("chitin.key"), Tag::None);
        let binary = Binary_Key::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut cursor = Cursor::new(emptyKey());
        getResult(binary.read(&arc, Some(&mut cursor), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        assert!(files.is_empty());
    }

    fn le32(n: u32) -> [u8; 4] { n.to_le_bytes() }

    #[test]
    fn tilesetRowIsNamedFromTheKey() {
        let dir = std::env::temp_dir().join("gamex-tis-key");
        std::fs::create_dir_all(&dir).unwrap();
        let mut bif = Vec::new();
        bif.extend_from_slice(&le32(BIFF_MAGIC));
        bif.extend_from_slice(&le32(BIFF_VERSION));
        bif.extend_from_slice(&le32(1));
        bif.extend_from_slice(&le32(1));
        bif.extend_from_slice(&le32(20));
        bif.extend_from_slice(&le32(0));
        bif.extend_from_slice(&le32(56));
        bif.extend_from_slice(&le32(4));
        bif.extend_from_slice(&1u16.to_le_bytes());
        bif.extend_from_slice(&0u16.to_le_bytes());
        bif.extend_from_slice(&le32(1 << 14));
        bif.extend_from_slice(&le32(60));
        bif.extend_from_slice(&le32(1));
        bif.extend_from_slice(&le32(12));
        bif.extend_from_slice(&0x03ebu16.to_le_bytes());
        bif.extend_from_slice(&0u16.to_le_bytes());
        bif.extend_from_slice(b"BMP!");
        bif.extend_from_slice(&le32(0));
        bif.extend_from_slice(&le32(0));
        bif.extend_from_slice(&le32(0));
        std::fs::write(dir.join("area.bif"), &bif).unwrap();

        let mut key = Vec::new();
        key.extend_from_slice(&le32(KEY_MAGIC));
        key.extend_from_slice(&le32(KEY_VERSION));
        key.extend_from_slice(&le32(1));
        key.extend_from_slice(&le32(2));
        key.extend_from_slice(&le32(24));
        key.extend_from_slice(&le32(36));
        key.extend_from_slice(&le32(8));
        key.extend_from_slice(&le32(64));
        key.extend_from_slice(&8u16.to_le_bytes());
        key.extend_from_slice(&0u16.to_le_bytes());
        key.extend_from_slice(b"AR0200HT");
        key.extend_from_slice(&1u16.to_le_bytes());
        key.extend_from_slice(&le32(0));
        key.extend_from_slice(b"AR0200\0\0");
        key.extend_from_slice(&0x03ebu16.to_le_bytes());
        key.extend_from_slice(&le32(1 << 14));
        key.extend_from_slice(b"area.bif");
        let keyPath = dir.join("chitin.key");
        std::fs::write(&keyPath, &key).unwrap();

        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some(&keyPath.to_string_lossy()), Tag::None);
        let binary = Binary_Key::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut cursor = Cursor::new(key);
        getResult(binary.read(&arc, Some(&mut cursor), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        let tis = files.iter().find(|f| f.path.ends_with("AR0200.tis")).expect("tis");
        assert_eq!(tis.offset, 60);
        assert_eq!(tis.fileSize, 12);
        assert!(files.iter().any(|f| f.path.ends_with("AR0200HT.bmp") && f.fileSize == 4));
    }
}
