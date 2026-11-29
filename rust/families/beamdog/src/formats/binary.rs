// PORT-SOURCE: Families/GameX.Beamdog/Formats/Binary.cs
// PORT-SHA: eeb03e503b97fb6f
// PORT-STATUS: done
//
// Binary_Key, Binary_Dat, Binary_Tar, Binary_Da2, Binary_Asar, Binary_Bam, and Binary_Mod are regions of this file.
// Left out of the C# reader too: tileset payloads, KEY V1.1, "BIF " V1.0
// (.cbf), and encrypted bifs. Binary_Dat throws unless the magic is a zip
// local header. MDK2 HD is ustar (`Binary_Tar`). Binary_Abc and Binary_XXX stay the unused stubs.

use std::any::Any;
use std::collections::HashMap;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::atomic::Ordering;
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, Archive, BinaryArchive, Stream, Task};
use openx_gfx::gfx::GfxSpriteSheet;
use glam::{Vec2, Vec3};
use gamex::meta::{directoryName, extension, FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};
use gamex_uncore::formats::binary::Binary_Zip;
use gamex_uncore::formats::compression::Compression;
use openx_vfx::vfx::VfsRead;
use serde_json::Value;

// #region Binary_Abc

pub struct Binary_Abc;

impl Binary_Abc {
    pub fn new(_r: &mut dyn VfsRead) -> Self { Self }
}

impl IHaveMetaInfo for Binary_Abc {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![MetaInfo::new(Some("BinaryPak".into()), Tag::None, vec![], false)]
    }
}

// #endregion

// #region Binary_Key

// Left out of the C# reader too: tileset payloads, KEY V1.1, "BIF " V1.0
// (.cbf: a filename length, the filename, then one zlib stream), and encrypted bifs.
// BIFC is IESDP V1.0 blocks: version, uncompressed size, then declen/complen/zlib.
// https://gibberlings3.github.io/iesdp/file_formats/ie_formats/key_v1.htm
// https://gibberlings3.github.io/iesdp/file_formats/ie_formats/bif_v1.htm

const KEY_MAGIC: u32 = 0x2059454B; // "KEY "
const KEY_VERSION: u32 = 0x20203156; // "V1  "
const BIFF_MAGIC: u32 = 0x46464942; // "BIFF"
const BIFF_VERSION: u32 = 0x20203156; // "V1  "
const BIFC_MAGIC: u32 = 0x43464942; // "BIFC"
const BIFC_VERSION: u32 = 0x302E3156; // "V1.0"

pub struct Binary_Key;

impl Binary_Key {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Key));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Key {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let mut files = Vec::new();
            let magic = readU32(r)?;
            source.magic.store(magic, Ordering::Relaxed);
            if magic == KEY_MAGIC { readKey(source, r, &mut files)?; }
            else if magic == BIFF_MAGIC { readBiff(source, r, &mut files, None, None, None, true)?; }
            else if magic == BIFC_MAGIC { readBifc(source, r, &mut files, None, None, None, true)?; }
            else { return Err(Error::new(ErrorKind::InvalidData, format!("Unknown File Type {magic}"))); }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            if let Tag::Str(path) = &file.tag {
                let bytes = readPath(path, file.offset, file.fileSize)?;
                return Ok(Some(Box::new(Cursor::new(bytes)) as Stream));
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
                if magic != BIFC_MAGIC { return Err(Error::new(ErrorKind::InvalidData, format!("Unknown File Type {magic}"))); }
                let inflated = inflateBifc(r)?;
                return Ok(Some(Box::new(Cursor::new(sliceAt(&inflated, file.offset, file.fileSize)?)) as Stream));
            }
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            seekTo(r, file.offset as u64)?;
            Ok(Some(Box::new(Cursor::new(readSome(r, file.fileSize as usize)?)) as Stream))
        })
    }
}

fn readKey(source: &BinaryArchive, r: &mut dyn VfsRead, files: &mut Vec<Arc<FileSource>>) -> io::Result<()> {
    let version = readU32(r)?;
    if version != KEY_VERSION { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
    source.version.store(version, Ordering::Relaxed);
    let bifCount = readU32(r)?;
    let resourceCount = readU32(r)?;
    let bifOffset = readU32(r)?;
    let resourceOffset = readU32(r)?;

    let mut raw = Vec::new();
    seekTo(r, bifOffset as u64)?;
    for _ in 0..bifCount {
        _ = readU32(r)?;
        let nameOfs = readU32(r)?;
        let nameLen = readU16(r)?;
        _ = readU16(r)?;
        raw.push((nameOfs, nameLen));
    }
    let mut bifs = Vec::with_capacity(raw.len());
    for (nameOfs, nameLen) in raw { bifs.push(readName(r, nameOfs, nameLen)?); }

    let mut byBif: HashMap<u32, HashMap<u32, (String, u16)>> = HashMap::new();
    seekTo(r, resourceOffset as u64)?;
    for _ in 0..resourceCount {
        let resref = resRef(&readExact(r, 8)?);
        let resType = readU16(r)?;
        let locator = readU32(r)?;
        if ((locator >> 14) & 0x3F) != 0 { continue; }
        let bif = (locator >> 20) & 0xFFF;
        let index = locator & 0x3FFF;
        let map = byBif.entry(bif).or_default();
        if !map.contains_key(&index) { map.insert(index, (resref, resType)); }
    }

    for (i, rel) in bifs.iter().enumerate() {
        let full = fullPath(&source.base.binPath, rel);
        if !std::path::Path::new(&full).is_file() { continue; }
        let empty = HashMap::new();
        let map = byBif.get(&(i as u32)).unwrap_or(&empty);
        openBif(source, files, &full, rel, map)?;
    }
    Ok(())
}

fn openBif(source: &BinaryArchive, files: &mut Vec<Arc<FileSource>>, full: &str, rel: &str, map: &HashMap<u32, (String, u16)>) -> io::Result<()> {
    let mut br = std::fs::File::open(full)?;
    let magic = readU32(&mut br)?;
    if magic == BIFF_MAGIC { readBiff(source, &mut br, files, Some(rel), Some(full), Some(map), false) }
    else if magic == BIFC_MAGIC { readBifc(source, &mut br, files, Some(rel), Some(full), Some(map), false) }
    else { Err(Error::new(ErrorKind::InvalidData, format!("Unknown File Type {magic}"))) }
}

fn readBifc(source: &BinaryArchive, r: &mut dyn VfsRead, files: &mut Vec<Arc<FileSource>>, rel: Option<&str>, tagPath: Option<&str>, map: Option<&HashMap<u32, (String, u16)>>, setVersion: bool) -> io::Result<()> {
    let inflated = inflateBifc(r)?;
    if setVersion {
        let mut tag = source.base.tag.lock().unwrap_or_else(|p| p.into_inner());
        if !matches!(*tag, Tag::Map(_)) { *tag = Tag::Bytes(inflated.clone()); }
    }
    let mut inner = Cursor::new(inflated);
    let magic = readU32(&mut inner)?;
    if magic != BIFF_MAGIC { return Err(Error::new(ErrorKind::InvalidData, format!("Unknown File Type {magic}"))); }
    readBiff(source, &mut inner, files, rel, tagPath, map, setVersion)
}

fn readBiff(source: &BinaryArchive, r: &mut dyn VfsRead, files: &mut Vec<Arc<FileSource>>, rel: Option<&str>, tagPath: Option<&str>, map: Option<&HashMap<u32, (String, u16)>>, setVersion: bool) -> io::Result<()> {
    let version = readU32(r)?;
    if version != BIFF_VERSION { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
    if setVersion { source.version.store(version, Ordering::Relaxed); }
    let fileCount = readU32(r)?;
    _ = readU32(r)?;
    let fileTableOffset = readU32(r)?;
    seekTo(r, fileTableOffset as u64)?;
    for i in 0..fileCount {
        let locator = readU32(r)?;
        let offset = readU32(r)?;
        let size = readU32(r)?;
        let resType = readU16(r)?;
        _ = readU16(r)?;
        if let Some(map) = map {
            let index = locator & 0x3FFF;
            let Some((resref, resType)) = map.get(&index) else { continue; };
            files.push(Arc::new(FileSource {
                path: format!("{}/{resref}{}", rel.unwrap_or(""), ext(*resType)),
                offset: offset as i64,
                fileSize: size as i64,
                tag: tagPath.map(|p| Tag::Str(p.to_string())).unwrap_or(Tag::None),
                ..Default::default()
            }));
        }
        else {
            files.push(Arc::new(FileSource {
                path: format!("{i:04}{}", ext(resType)),
                offset: offset as i64,
                fileSize: size as i64,
                ..Default::default()
            }));
        }
    }
    Ok(())
}

// IESDP BIFC V1.0. Cap the copy at the stated uncompressed size.
fn inflateBifc(r: &mut dyn VfsRead) -> io::Result<Vec<u8>> {
    let version = readU32(r)?;
    if version != BIFC_VERSION { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
    let uncompressed = readU32(r)? as usize;
    let mut output = Vec::new();
    while output.len() < uncompressed {
        let declen = readU32(r)? as usize;
        let complen = readU32(r)?;
        if declen == 0 || complen == 0 || complen > i32::MAX as u32 { return Err(Error::new(ErrorKind::InvalidData, "zlib")); }
        let chunk = r.decompressZlib(complen as i32, declen as i32, false)?;
        if chunk.len() < declen { return Err(Error::new(ErrorKind::InvalidData, "zlib")); }
        let room = uncompressed - output.len();
        let take = declen.min(room);
        output.extend_from_slice(&chunk[..take]);
    }
    Ok(output)
}

fn readPath(path: &str, offset: i64, size: i64) -> io::Result<Vec<u8>> {
    let mut br = std::fs::File::open(path)?;
    let magic = readU32(&mut br)?;
    if magic == BIFC_MAGIC {
        let inflated = inflateBifc(&mut br)?;
        return sliceAt(&inflated, offset, size);
    }
    if offset < 0 || size < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
    seekTo(&mut br, offset as u64)?;
    readSome(&mut br, size as usize)
}

fn sliceAt(data: &[u8], offset: i64, size: i64) -> io::Result<Vec<u8>> {
    if offset < 0 || size < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
    let o = offset as usize;
    let n = size as usize;
    let end = o.checked_add(n).ok_or_else(|| Error::new(ErrorKind::InvalidInput, "OverflowException"))?;
    if end > data.len() { return Err(Error::new(ErrorKind::InvalidInput, "Offset and length were out of bounds.")); }
    Ok(data[o..end].to_vec())
}

fn readName(r: &mut dyn VfsRead, offset: u32, length: u16) -> io::Result<String> {
    if length == 0 { return Ok(String::new()); }
    seekTo(r, offset as u64)?;
    Ok(bifName(&readSome(r, length as usize)?))
}

fn bifName(b: &[u8]) -> String { ascii(b).replace('\\', "/") }

fn resRef(b: &[u8]) -> String { ascii(b).trim().to_string() }

fn ascii(b: &[u8]) -> String {
    let n = b.iter().position(|c| *c == 0).unwrap_or(b.len());
    b[..n].iter().map(|c| if *c < 128 { *c as char } else { '?' }).collect()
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

fn ext(resType: u16) -> &'static str {
    match resType {
        0x0001 => ".bmp",
        0x0002 => ".mve",
        0x0004 => ".wav",
        0x0005 => ".wfx",
        0x0006 => ".plt",
        0x03e8 => ".bam",
        0x03e9 => ".wed",
        0x03ea => ".chu",
        0x03eb => ".tis",
        0x03ec => ".mos",
        0x03ed => ".itm",
        0x03ee => ".spl",
        0x03ef => ".bcs",
        0x03f0 => ".ids",
        0x03f1 => ".cre",
        0x03f2 => ".are",
        0x03f3 => ".dlg",
        0x03f4 => ".2da",
        0x03f5 => ".gam",
        0x03f6 => ".sto",
        0x03f7 => ".wmp",
        0x03f8 => ".eff",
        0x03f9 => ".bs",
        0x03fa => ".chr",
        0x03fb => ".vvc",
        0x03fc => ".vef",
        0x03fd => ".pro",
        0x03fe => ".bio",
        0x03ff => ".wbm",
        0x0400 => ".fnt",
        0x0402 => ".gui",
        0x0403 => ".sql",
        0x0404 => ".pvrz",
        0x0405 => ".glsl",
        0x0406 => ".tot",
        0x0407 => ".toh",
        0x0408 => ".menu",
        0x0409 => ".lua",
        0x040a => ".ttf",
        0x040b => ".png",
        0x044c => ".bah",
        0x0802 => ".ini",
        0x0803 => ".src",
        0x0804 => ".maze",
        _ => "",
    }
}

fn readU32(r: &mut (impl Read + ?Sized)) -> io::Result<u32> { let mut b = [0u8; 4]; r.read_exact(&mut b)?; Ok(u32::from_le_bytes(b)) }
fn readI32(r: &mut (impl Read + ?Sized)) -> io::Result<i32> { let mut b = [0u8; 4]; r.read_exact(&mut b)?; Ok(i32::from_le_bytes(b)) }
fn readF32(r: &mut (impl Read + ?Sized)) -> io::Result<f32> { let mut b = [0u8; 4]; r.read_exact(&mut b)?; Ok(f32::from_le_bytes(b)) }
fn readU16(r: &mut (impl Read + ?Sized)) -> io::Result<u16> { let mut b = [0u8; 2]; r.read_exact(&mut b)?; Ok(u16::from_le_bytes(b)) }
fn readI16(r: &mut (impl Read + ?Sized)) -> io::Result<i16> { let mut b = [0u8; 2]; r.read_exact(&mut b)?; Ok(i16::from_le_bytes(b)) }
fn readU8(r: &mut (impl Read + ?Sized)) -> io::Result<u8> { let mut b = [0u8; 1]; r.read_exact(&mut b)?; Ok(b[0]) }
fn lenOf(r: &mut (impl Seek + ?Sized)) -> io::Result<u64> {
    let pos = r.stream_position()?;
    let end = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(end)
}
fn readExact(r: &mut (impl Read + ?Sized), n: usize) -> io::Result<Vec<u8>> { let mut b = vec![0u8; n]; r.read_exact(&mut b)?; Ok(b) }
fn readSome(r: &mut (impl Read + ?Sized), n: usize) -> io::Result<Vec<u8>> {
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
fn seekTo(r: &mut (impl Seek + ?Sized), offset: u64) -> io::Result<()> { r.seek(SeekFrom::Start(offset))?; Ok(()) }

// #endregion

// #region Binary_Dat

// A PK local header (0x04034B50) rewinds and calls Binary_Zip::getArcBinary.
// Any other magic throws. MDK2 HD is ustar (Binary_Tar).

const ZipMagic: u32 = 0x04034B50;

pub struct Binary_Dat;

impl Binary_Dat {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Dat));
        CURRENT.clone()
    }

    fn zipBinary(game: &gamex::family::FamilyGame) -> Arc<dyn ArcBinary> { Binary_Zip::getArcBinary(game) }
}

impl ArcBinary for Binary_Dat {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let mut b = [0u8; 4];
            if let Err(e) = r.read_exact(&mut b) {
                if e.kind() == ErrorKind::UnexpectedEof { return Err(Error::new(ErrorKind::InvalidData, "Binary_Dat: no sample")); }
                return Err(e);
            }
            let magic = u32::from_le_bytes(b);
            if magic == ZipMagic {
                r.seek(SeekFrom::Start(0))?;
                let zip = Self::zipBinary(&source.base.game);
                return zip.read(source, Some(r), tag).await;
            }
            Err(Error::new(ErrorKind::InvalidData, format!("Binary_Dat: unknown magic {magic:08X}")))
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, option: &'a Tag) -> Task<'a, Option<Stream>> {
        // `read` stored the zip on `source.Tag`. `Binary_Zip::readData` does not use `self`, and a local `Arc` cannot satisfy the `'a` borrow.
        static ZIP: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(Binary_Zip::instance);
        ArcBinary::readData(&**ZIP, source, r, file, option)
    }
}

// #endregion

// #region Binary_Tar

// POSIX ustar. MDK2 HD ships mdk2.tar. Each record is a 512-byte header.
// The name is ASCII at 0. A prefix at 345 is joined with a slash. The size is ASCII octal at 124.
// The payload follows, padded to 512. Type '0' is a file. A zero block ends the archive.

pub struct Binary_Tar;

impl Binary_Tar {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Tar));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Tar {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            if length < 512 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Tar: no sample")); }
            let mut files = Vec::new();
            let mut pos = 0u64;
            while pos + 512 <= length {
                let header = readAt(r, pos, 512)?;
                if header.iter().all(|b| *b == 0) { break; }
                if &header[257..262] != b"ustar" {
                    let magic = u32::from_le_bytes(header[257..261].try_into().unwrap());
                    return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Tar: unknown magic {magic:08X}")));
                }
                let size = tarOctal(&header)?;
                let data = pos + 512;
                let typeflag = header[156];
                if typeflag == b'0' || typeflag == 0 {
                    let name = tarName(&header);
                    if !name.is_empty() {
                        files.push(Arc::new(FileSource { path: name, offset: data as i64, fileSize: size as i64, ..Default::default() }));
                    }
                }
                pos = data + ((size + 511) & !511);
            }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            r.seek(SeekFrom::Start(file.offset as u64))?;
            let mut buf = vec![0u8; file.fileSize as usize];
            r.read_exact(&mut buf)?;
            Ok(Some(Box::new(Cursor::new(buf)) as Stream))
        })
    }
}

fn tarOctal(header: &[u8]) -> io::Result<u64> {
    let raw = &header[124..136];
    let end = raw.iter().position(|b| *b == 0).unwrap_or(raw.len());
    let text = String::from_utf8_lossy(&raw[..end]);
    let text = text.trim();
    if text.is_empty() { return Ok(0); }
    u64::from_str_radix(text, 8).map_err(|_| {
        let magic = u32::from_le_bytes(header[124..128].try_into().unwrap());
        Error::new(ErrorKind::InvalidData, format!("Binary_Tar: unknown magic {magic:08X}"))
    })
}

fn tarName(header: &[u8]) -> String {
    let prefix = tarCString(header, 345, 155);
    let name = tarCString(header, 0, 100);
    if prefix.is_empty() { name } else { format!("{prefix}/{name}") }
}

fn tarCString(header: &[u8], start: usize, n: usize) -> String {
    let raw = &header[start..start + n];
    let end = raw.iter().position(|b| *b == 0).unwrap_or(raw.len());
    raw[..end].iter().map(|c| if *c < 128 { *c as char } else { '?' }).collect()
}

// #endregion

// #region Binary_Da2

// GOB and LMP from jbgda GobExtractor / Lmp. Dark Alliance stores the name
// in the 0x40 LMP row. The other Snowblind games store a name offset in a
// 0x0C row. The inline row is tried first. No 2022 PC sample was on disk.
// Snowblind is not a Beamdog engine, so getArcBinary does not select this reader.

const GobStride: usize = 0x28;
const LmpDaStride: usize = 0x40;
const LmpRefStride: usize = 0x0C;
const MaxFiles: u32 = 100000;

pub struct Binary_Da2;

impl Binary_Da2 {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Da2));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Da2 {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            if length < 4 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Da2: no sample")); }
            let ext = extension(&source.base.binPath).to_lowercase();
            let files = if ext == ".gob" { readGob(r, length)? }
            else if ext == ".lmp" { readLmp(r, length)? }
            else {
                let mut b = [0u8; 4];
                r.read_exact(&mut b)?;
                let magic = u32::from_le_bytes(b);
                return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Da2: unknown magic {magic:08X}")));
            };
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            r.seek(SeekFrom::Start(file.offset as u64))?;
            let mut buf = vec![0u8; file.fileSize as usize];
            r.read_exact(&mut buf)?;
            Ok(Some(Box::new(Cursor::new(buf)) as Stream))
        })
    }
}

fn streamLen(r: &mut dyn VfsRead) -> std::io::Result<u64> {
    let pos = r.stream_position()?;
    let end = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(end)
}

fn readAt(r: &mut dyn VfsRead, pos: u64, n: usize) -> std::io::Result<Vec<u8>> {
    r.seek(SeekFrom::Start(pos))?;
    let mut buf = vec![0u8; n];
    r.read_exact(&mut buf)?;
    Ok(buf)
}

fn readGob(r: &mut dyn VfsRead, length: u64) -> std::io::Result<Vec<Arc<FileSource>>> {
    let mut rows: Vec<(String, u64, u64)> = Vec::new();
    let mut pos = 0u64;
    while pos + GobStride as u64 <= length {
        let rec = readAt(r, pos, GobStride)?;
        let name = cString(&rec, 0, 0x20);
        if name.is_empty() { break; }
        if rec[0] < 0x20 || rec[0] > 0x7E {
            let magic = u32::from_le_bytes(rec[0..4].try_into().unwrap());
            return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Da2: unknown magic {magic:08X}")));
        }
        let offset = u32::from_le_bytes(rec[0x20..0x24].try_into().unwrap()) as u64;
        let sizeField = u32::from_le_bytes(rec[0x24..0x28].try_into().unwrap()) as u64;
        rows.push((name.replace('\\', "/"), offset, sizeField));
        pos += GobStride as u64;
    }
    let mut files = Vec::new();
    for i in 0..rows.len() {
        let (name, offset, sizeField) = &rows[i];
        let size = if *sizeField > 0 && offset + sizeField <= length { *sizeField }
        else { (if i + 1 < rows.len() { rows[i + 1].1 } else { length }) - offset };
        if offset + size > length { return Err(Error::new(ErrorKind::InvalidData, "Binary_Da2: bad gob entry")); }
        files.push(Arc::new(FileSource { path: name.clone(), offset: *offset as i64, fileSize: size as i64, ..Default::default() }));
    }
    Ok(files)
}

fn readLmp(r: &mut dyn VfsRead, length: u64) -> std::io::Result<Vec<Arc<FileSource>>> {
    let count = u32::from_le_bytes(readAt(r, 0, 4)?.try_into().unwrap());
    if count == 0 { return Ok(Vec::new()); }
    if count > MaxFiles { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Da2: unknown magic {count:08X}"))); }
    if let Some(files) = tryDa(r, length, count)? { return Ok(files); }
    if let Some(files) = tryRef(r, length, count)? { return Ok(files); }
    Err(Error::new(ErrorKind::InvalidData, format!("Binary_Da2: unknown magic {count:08X}")))
}

fn tryDa(r: &mut dyn VfsRead, length: u64, count: u32) -> std::io::Result<Option<Vec<Arc<FileSource>>>> {
    let mut header = 4u64;
    if header + count as u64 * LmpDaStride as u64 > length { return Ok(None); }
    let mut files = Vec::new();
    for _ in 0..count {
        let rec = readAt(r, header, LmpDaStride)?;
        if !hasCString(&rec, 0, 0x38) { return Ok(None); }
        let name = cString(&rec, 0, 0x38).replace('\\', "/");
        let offset = u32::from_le_bytes(rec[0x38..0x3C].try_into().unwrap()) as u64;
        let size = u32::from_le_bytes(rec[0x3C..0x40].try_into().unwrap()) as u64;
        if name.is_empty() || offset + size > length { return Ok(None); }
        files.push(Arc::new(FileSource { path: name, offset: offset as i64, fileSize: size as i64, ..Default::default() }));
        header += LmpDaStride as u64;
    }
    Ok(Some(files))
}

fn tryRef(r: &mut dyn VfsRead, length: u64, count: u32) -> std::io::Result<Option<Vec<Arc<FileSource>>>> {
    let mut header = 4u64;
    if header + count as u64 * LmpRefStride as u64 > length { return Ok(None); }
    let mut rows = Vec::new();
    for _ in 0..count {
        let rec = readAt(r, header, LmpRefStride)?;
        let strOff = u32::from_le_bytes(rec[0..4].try_into().unwrap()) as u64;
        let offset = u32::from_le_bytes(rec[4..8].try_into().unwrap()) as u64;
        let size = u32::from_le_bytes(rec[8..12].try_into().unwrap()) as u64;
        if strOff >= length || offset + size > length { return Ok(None); }
        rows.push((strOff, offset, size));
        header += LmpRefStride as u64;
    }
    let mut files = Vec::new();
    for (strOff, offset, size) in rows {
        let raw = readAt(r, strOff, (length - strOff) as usize)?;
        let name = cString(&raw, 0, raw.len()).replace('\\', "/");
        if name.is_empty() { return Ok(None); }
        files.push(Arc::new(FileSource { path: name, offset: offset as i64, fileSize: size as i64, ..Default::default() }));
    }
    Ok(Some(files))
}

fn hasCString(rec: &[u8], start: usize, max: usize) -> bool {
    for i in 0..max {
        let b = rec[start + i];
        if b == 0 { return true; }
        if b < 0x20 || b > 0x7E { return false; }
    }
    false
}

fn cString(rec: &[u8], start: usize, max: usize) -> String {
    let mut n = 0;
    while n < max && rec[start + n] != 0 { n += 1; }
    String::from_utf8_lossy(&rec[start..start + n]).into_owned()
}

// #endregion

// Electron asar. A size pickle stores 4, then the header pickle size. That pickle is a string of header JSON.
// File bytes start at 8 + that size. A file's offset is inside the payload. Directories nest under "files".
// Unpacked entries and links are not in the archive.

// #region Binary_Asar

pub struct Binary_Asar;

impl Binary_Asar {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Asar));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Asar {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            if length < 8 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Asar: no sample")); }
            let pickle = readU32(r)?;
            if pickle != 4 { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Asar: unknown magic {pickle:08X}"))); }
            let headerSize = readU32(r)? as u64;
            let payload = readU32(r)? as u64;
            let jsonLen = readU32(r)? as u64;
            if payload < 4 || 8 + jsonLen > headerSize { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Asar: unknown magic {headerSize:08X}"))); }
            let mut raw = vec![0u8; jsonLen as usize];
            r.read_exact(&mut raw)?;
            let text = String::from_utf8(raw).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Asar: unknown magic"))?;
            let doc: Value = serde_json::from_str(&text).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Asar: unknown magic"))?;
            let root = doc.get("files").and_then(|v| v.as_object()).ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Asar: unknown magic"))?;
            let mut files = Vec::new();
            walkAsar(root, "", 8 + headerSize as i64, &mut files)?;
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            r.seek(SeekFrom::Start(file.offset as u64))?;
            let mut buf = vec![0u8; file.fileSize as usize];
            r.read_exact(&mut buf)?;
            Ok(Some(Box::new(Cursor::new(buf)) as Stream))
        })
    }
}

fn jsonI64(v: &Value) -> std::io::Result<i64> {
    match v {
        Value::Number(n) => n.as_i64().or_else(|| n.as_u64().map(|u| u as i64)).ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Asar: unknown magic")),
        Value::String(s) => s.parse().map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Asar: unknown magic")),
        _ => Err(Error::new(ErrorKind::InvalidData, "Binary_Asar: unknown magic")),
    }
}

fn walkAsar(dir: &serde_json::Map<String, Value>, prefix: &str, data: i64, files: &mut Vec<Arc<FileSource>>) -> std::io::Result<()> {
    for (name, node) in dir {
        let path = if prefix.is_empty() { name.clone() } else { format!("{prefix}/{name}") };
        let Some(obj) = node.as_object() else { continue };
        if let Some(nested) = obj.get("files").and_then(|v| v.as_object()) {
            walkAsar(nested, &path, data, files)?;
            continue;
        }
        if obj.get("unpacked").and_then(|v| v.as_bool()) == Some(true) { continue; }
        if obj.contains_key("link") { continue; }
        let (Some(sizeV), Some(offV)) = (obj.get("size"), obj.get("offset")) else { continue };
        let size = jsonI64(sizeV)?;
        let offset = jsonI64(offV)?;
        files.push(Arc::new(FileSource { path, offset: data + offset, fileSize: size, ..Default::default() }));
    }
    Ok(())
}

// #endregion

// PST irongolm.bif GLOW3 frame 0 is 10 00 10 00 08 00 08 00 2A 04 00 00: 16x16, data offset 0x42A, bit 31 clear, 98 payload bytes. Header byte 0x0B is 0.
// pillar.bif BONE has the same 0 and a clear bit 31, and its payload length equals width*height with no 0 byte, so that byte is the RLE color, not "0 means uncompressed".
// 668 of 669 PST V1 BAMs store 0 there; one stores 28. Uncompressed is bit 31 set: irongolm.bif entry 1 frame 0 is 96 00 96 00 01 00 01 00 E0 05 00 80 (0x800005E0), 32 frames, 720000 pixels, file 721504.
// Bit 31 clear is RLE and is not decoded. Cycles follow the frames as uint16 count plus uint16 lookup start. GLOW3 at file+36 is 01 00 00 00 and the lookup at 1064 is 00 00. BONE's lookup is 32 bytes for 16 uint16 indexes.

// #region Binary_Bam

pub struct Binary_Bam {
    frames: usize,
    sheet: GfxSpriteSheet,
}

impl Binary_Bam {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move { Ok(Tag::Info(Arc::new(Self::new(r)?))) })
    }

    pub fn new<R: Read + Seek + ?Sized>(r: &mut R) -> io::Result<Self> {
        let sig = readExact(r, 8)?;
        if sig == b"BAMCV1  " { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: compressed BAMC")); }
        if sig != b"BAM V1  " { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: not BAM V1")); }
        let frameCount = readU16(r)? as usize;
        let cycleCount = readU8(r)? as usize;
        let rleColor = readU8(r)?;
        let frameOfs = readU32(r)? as u64;
        let paletteOfs = readU32(r)? as u64;
        let lookupOfs = readU32(r)? as u64;
        let len = lenOf(r)?;
        fn need(len: u64, at: u64, n: u64) -> io::Result<()> {
            match at.checked_add(n) {
                Some(end) if end <= len => Ok(()),
                _ => Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated")),
            }
        }
        need(len, frameOfs, (frameCount as u64) * 12 + (cycleCount as u64) * 4)?;
        seekTo(r, frameOfs)?;
        let mut frames = Vec::with_capacity(frameCount);
        for _ in 0..frameCount {
            let w = readU16(r)?;
            let h = readU16(r)?;
            let _cx = readI16(r)?;
            let _cy = readI16(r)?;
            frames.push((w, h, readU32(r)?));
        }
        let mut heads = Vec::with_capacity(cycleCount);
        for _ in 0..cycleCount { heads.push((readU16(r)?, readU16(r)?)); }
        need(len, paletteOfs, 1024)?;
        seekTo(r, paletteOfs)?;
        let pal = readExact(r, 1024)?;
        let mut cells = Vec::with_capacity(frameCount);
        for (w, h, data) in frames {
            if data & 0x80000000 == 0 { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Bam: compressed RLE (color {rleColor})"))); }
            let n = (w as u64) * (h as u64);
            let at = (data & 0x7FFFFFFF) as u64;
            need(len, at, n)?;
            seekTo(r, at)?;
            let idx = readExact(r, n as usize)?;
            let mut rgba = vec![0u8; idx.len() * 4];
            for (i, p) in idx.into_iter().enumerate() {
                let o = p as usize * 4;
                rgba[i * 4] = pal[o + 2];
                rgba[i * 4 + 1] = pal[o + 1];
                rgba[i * 4 + 2] = pal[o];
                rgba[i * 4 + 3] = if p == 0 { 0 } else if pal[o + 3] == 0 { 255 } else { pal[o + 3] };
            }
            cells.push((rgba, w as i32, h as i32, 0.1f32));
        }
        let mut anims = Vec::new();
        if lookupOfs != 0 {
            for (count, first) in heads {
                need(len, lookupOfs + 2 * first as u64, 2 * count as u64)?;
                seekTo(r, lookupOfs + 2 * first as u64)?;
                let mut idx = Vec::with_capacity(count as usize);
                for _ in 0..count { idx.push(readU16(r)? as i32); }
                anims.push((anims.len().to_string(), idx));
            }
        }
        let sheet = GfxSpriteSheet::pack(&cells, &anims);
        Ok(Self { frames: frameCount, sheet })
    }

    pub fn toSheet(&self) -> &GfxSpriteSheet { &self.sheet }
}

impl IHaveMetaInfo for Binary_Bam {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![MetaInfo::new(Some(format!("Frames: {}", self.frames)), Tag::None, vec![], false)]
    }
}

// #endregion

// #region Binary_Mod

/// MDK2 model. Version 2002 or 2102, kind 82. A material is 140 bytes.
/// A vertex is 40 bytes, position at 0 and uv at 28. Indices are uint16.
#[derive(Clone)]
pub struct Binary_Mod {
    pub Version: i32,
    pub Materials: Vec<String>,
    pub Textures: Vec<String>,
    pub Positions: Vec<Vec3>,
    pub UVs: Vec<Vec2>,
    pub Indices: Vec<i32>,
    pub Ranges: Vec<(i32, i32)>,
}

impl Binary_Mod {
    pub const Kind: i32 = 82;

    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut bin = Self::new(r)?;
            bin.fixTexturePaths(s)?;
            Ok(Tag::Info(Arc::new(bin)))
        })
    }

    pub fn new<R: Read + Seek + ?Sized>(r: &mut R) -> io::Result<Self> {
        let len = lenOf(r)?;
        let version = readI32(r)?;
        let kind = readI32(r)?;
        if (version != 2002 && version != 2102) || kind != Self::Kind {
            return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Mod: version {version} kind {kind}")));
        }
        for _ in 0..5 { let _ = readI32(r)?; }
        let nMat = readI32(r)?;
        let nVert = readI32(r)?;
        let nIdx = readI32(r)?;
        for _ in 0..4 { let _ = readI32(r)?; }
        let mut offs = [0i32; 12];
        for i in 0..12 { offs[i] = readI32(r)?; }
        if nMat < 0 || nVert < 0 || nIdx < 0 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mod: truncated")); }
        fn need(len: u64, at: i32, n: i64) -> io::Result<()> {
            if n == 0 { return Ok(()); }
            if at < 0 || n < 0 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mod: truncated")); }
            match (at as u64).checked_add(n as u64) {
                Some(end) if end <= len => Ok(()),
                _ => Err(Error::new(ErrorKind::InvalidData, "Binary_Mod: truncated")),
            }
        }
        need(len, offs[0], 140 * nMat as i64)?;
        need(len, offs[6], 40 * nVert as i64)?;
        need(len, offs[7], 2 * nIdx as i64)?;

        let mut materials = Vec::with_capacity(nMat as usize);
        let mut textures = Vec::with_capacity(nMat as usize);
        let mut counts = Vec::with_capacity(nMat as usize);
        if nMat > 0 {
            seekTo(r, offs[0] as u64)?;
            for _ in 0..nMat {
                let rec = readExact(r, 140)?;
                let name = modCString(&rec);
                textures.push(if name.is_empty() { String::new() } else { format!("{name}.dds") });
                counts.push(u16::from_le_bytes(rec[120..122].try_into().unwrap()) as i32);
                materials.push(name);
            }
        }
        let mut positions = Vec::with_capacity(nVert as usize);
        let mut uvs = Vec::with_capacity(nVert as usize);
        if nVert > 0 {
            seekTo(r, offs[6] as u64)?;
            for _ in 0..nVert {
                let x = readF32(r)?;
                let y = readF32(r)?;
                let z = readF32(r)?;
                let _skip = readExact(r, 16)?;
                let u = readF32(r)?;
                let v = readF32(r)?;
                let _tail = readExact(r, 4)?;
                positions.push(Vec3::new(x, y, z));
                uvs.push(Vec2::new(u, v));
            }
        }
        let mut indices = Vec::with_capacity(nIdx as usize);
        if nIdx > 0 {
            seekTo(r, offs[7] as u64)?;
            for _ in 0..nIdx {
                let ix = readU16(r)? as i32;
                if ix >= nVert { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mod: index")); }
                indices.push(ix);
            }
        }
        let mut sum = 0i64;
        for c in &counts { sum += *c as i64; }
        let ranges = if nMat > 0 && sum == nIdx as i64 {
            let mut ranges = Vec::with_capacity(nMat as usize);
            let mut cursor = 0i32;
            for c in counts {
                ranges.push((cursor, c));
                cursor += c;
            }
            ranges
        } else if nIdx > 0 { vec![(0, nIdx)] } else { Vec::new() };
        Ok(Self { Version: version, Materials: materials, Textures: textures, Positions: positions, UVs: uvs, Indices: indices, Ranges: ranges })
    }

    pub fn fixTexturePaths(&mut self, source: &dyn Archive) -> io::Result<()> {
        let arcName = source.base().name.clone();
        for i in 0..self.Materials.len() {
            let stem = self.Materials[i].clone();
            let mut hit: Option<String> = None;
            if !stem.is_empty() {
                for candidate in modCandidates(&stem) {
                    if source.contains(&Tag::Str(candidate.clone()))? { hit = Some(candidate); break; }
                }
            }
            self.Textures[i] = match &hit {
                Some(h) if !arcName.is_empty() => format!("{arcName}:{h}"),
                Some(h) => h.clone(),
                None if !stem.is_empty() => format!("{stem}.dds"),
                None => String::new(),
            };
        }
        Ok(())
    }
}

fn modCandidates(stem: &str) -> Vec<String> {
    let mut out = vec![format!("{stem}.dds")];
    let lower = stem.to_lowercase();
    if stem != lower { out.push(format!("{lower}.dds")); }
    out.push(format!("{lower}_d.dds"));
    out.push(format!("{lower}.png"));
    out
}

fn modCString(rec: &[u8]) -> String {
    let mut n = 0;
    while n < rec.len() && n < 40 && rec[n] != 0 { n += 1; }
    rec[..n].iter().map(|&b| if b < 128 { b as char } else { '?' }).collect()
}

fn modStem(path: &str) -> String {
    let name = path.rsplit(['\\', '/']).next().unwrap_or("");
    name.rsplit_once('.').map(|(s, _)| s.to_string()).unwrap_or_else(|| name.to_string())
}

impl IHaveMetaInfo for Binary_Mod {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let name = match file { Some(f) => modStem(&f.path), None => "mod".into() };
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Object".into(), name, value: Tag::Info(Arc::new(self.clone())), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Binary_Mod".into()), Tag::None, vec![
                MetaInfo::new(Some(format!("Version: {}", self.Version)), Tag::None, vec![], false),
                MetaInfo::new(Some(format!("Vertices: {}", self.Positions.len())), Tag::None, vec![], false),
                MetaInfo::new(Some(format!("Triangles: {}", self.Indices.len() / 3)), Tag::None, vec![], false),
                MetaInfo::new(Some(format!("Materials: {}", self.Materials.len())), Tag::None, vec![], false),
            ], false),
        ]
    }
}

// #endregion

// #region Binary_XXX

pub struct Binary_XXX;

impl Binary_XXX {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_XXX));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_XXX {
    fn read<'a>(&'a self, source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            source.setFiles(Some(Vec::new()));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "NotImplementedException")) })
    }
}

// #endregion

#[cfg(test)]
mod keyTests {
    use super::*;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::{createFileSystem, FamilyGame, SystemPath};
    use openx_vfx::vfx::VfsRead;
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
}

#[cfg(test)]
mod datTests {
    use super::*;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::{createFileSystem, FamilyGame, SystemPath};
    use std::io::Cursor;

    #[test]
    fn unknownMagicNamesTheBytes() {
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some("a.dat"), Tag::None);
        let binary = Binary_Dat::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut cursor = Cursor::new(vec![0u8; 8]);
        let err = getResult(binary.read(&arc, Some(&mut cursor), &Tag::None)).unwrap_err();
        let text = err.to_string();
        assert!(text.contains("00000000"), "{text}");
    }
}

#[cfg(test)]
mod da2Tests {
    use super::*;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::{createFileSystem, FamilyGame, SystemPath};
    use std::io::Cursor;

    fn gobSample() -> Vec<u8> {
        let mut rec = vec![0u8; GobStride];
        rec[..5].copy_from_slice(b"a.lmp");
        rec[0x20..0x24].copy_from_slice(&0x50u32.to_le_bytes());
        rec[0x24..0x28].copy_from_slice(&4u32.to_le_bytes());
        let mut buf = rec;
        buf.extend_from_slice(&[0u8; GobStride]);
        buf.extend_from_slice(b"WXYZ");
        buf
    }

    fn readBuf(path: &str, bytes: Vec<u8>) -> std::io::Result<Vec<Arc<FileSource>>> {
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some(path), Tag::None);
        let binary = Binary_Da2::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut cursor = Cursor::new(bytes);
        getResult(binary.read(&arc, Some(&mut cursor), &Tag::None))?;
        let files = arc.files.read().unwrap().clone().unwrap_or_default();
        Ok(files)
    }

    #[test]
    fn gobListsTheNamedEntry() {
        let files = readBuf("a.gob", gobSample()).unwrap();
        assert_eq!(files.len(), 1);
        assert_eq!(files[0].path, "a.lmp");
        assert_eq!(files[0].offset, 0x50);
        assert_eq!(files[0].fileSize, 4);
    }

    #[test]
    fn unknownMagicNamesTheBytes() {
        let err = readBuf("a.gob", vec![0xFFu8; GobStride]).unwrap_err();
        assert!(err.to_string().contains("FFFFFFFF"), "{}", err);
    }
}

#[cfg(test)]
mod asarTests {
    use super::*;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::{createFileSystem, FamilyGame, SystemPath};
    use std::io::{Cursor, Read};

    fn asarSample() -> Vec<u8> {
        let json = br#"{"files":{"a.txt":{"size":4,"offset":"0"},"gone":{"unpacked":true},"dir":{"files":{"b.txt":{"size":4,"offset":"4"}}},"alias":{"link":"a.txt"}}}"#;
        let jsonLen = json.len() as u32;
        let pad = (4 - (jsonLen % 4)) % 4;
        let payload = 4 + jsonLen + pad;
        let mut header = Vec::new();
        header.extend_from_slice(&payload.to_le_bytes());
        header.extend_from_slice(&jsonLen.to_le_bytes());
        header.extend_from_slice(json);
        header.extend(std::iter::repeat(0u8).take(pad as usize));
        let mut buf = Vec::new();
        buf.extend_from_slice(&4u32.to_le_bytes());
        buf.extend_from_slice(&(header.len() as u32).to_le_bytes());
        buf.extend_from_slice(&header);
        buf.extend_from_slice(b"WXYZABCD");
        buf
    }

    fn readBuf(bytes: Vec<u8>) -> std::io::Result<Vec<Arc<FileSource>>> {
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some("a.asar"), Tag::None);
        let binary = Binary_Asar::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut cursor = Cursor::new(bytes);
        getResult(binary.read(&arc, Some(&mut cursor), &Tag::None))?;
        let files = arc.files.read().unwrap().clone().unwrap_or_default();
        Ok(files)
    }

    #[test]
    fn asarListsFilesAndSkipsUnpackedAndLinks() {
        let bytes = asarSample();
        let files = readBuf(bytes.clone()).unwrap();
        assert_eq!(files.len(), 2);
        assert_eq!(files[0].path, "a.txt");
        assert_eq!(files[1].path, "dir/b.txt");
        assert_eq!(files[1].fileSize, 4);
        assert_eq!(files[1].offset, files[0].offset + 4);
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some("a.asar"), Tag::None);
        let binary = Binary_Asar::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut cursor = Cursor::new(bytes);
        getResult(binary.read(&arc, Some(&mut cursor), &Tag::None)).unwrap();
        let mut out = getResult(binary.readData(&arc, Some(&mut cursor), &files[0], &Tag::None)).unwrap().unwrap();
        let mut got = [0u8; 4];
        out.read_exact(&mut got).unwrap();
        assert_eq!(&got, b"WXYZ");
    }

    #[test]
    fn unknownMagicNamesTheBytes() {
        let err = readBuf(vec![0u8; 8]).unwrap_err();
        assert!(err.to_string().contains("00000000"), "{err}");
    }

    #[test]
    fn retailAsarListsTheGameAndTheShell() {
        let live = std::path::PathBuf::from(r"G:\SteamLibrary\steamapps\common\Axis & Allies Online\resources\app\live.asar");
        let shell = std::path::PathBuf::from(r"G:\SteamLibrary\steamapps\common\Axis & Allies Online\resources\electron.asar");
        if !live.is_file() || !shell.is_file() { return; }
        let liveFiles = openAt(&live);
        assert_eq!(liveFiles.len(), 1993);
        let index = liveFiles.iter().find(|f| f.path == "index.html").unwrap();
        assert_eq!(index.fileSize, 16527);
        let mut file = std::fs::File::open(&live).unwrap();
        let text = readPrefix(&mut file, index, 15);
        assert_eq!(text, b"<!doctype html>");
        let shellFiles = openAt(&shell);
        assert_eq!(shellFiles.len(), 93);
        let app = shellFiles.iter().find(|f| f.path == "browser/api/app.js").unwrap();
        let mut file = std::fs::File::open(&shell).unwrap();
        let text = readPrefix(&mut file, app, 12);
        assert_eq!(text, b"\"use strict\"");
    }

    fn openAt(path: &std::path::Path) -> Vec<Arc<FileSource>> {
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some(path.to_str().unwrap()), Tag::None);
        let binary = Binary_Asar::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut file = std::fs::File::open(path).unwrap();
        getResult(binary.read(&arc, Some(&mut file), &Tag::None)).unwrap();
        let files = arc.files.read().unwrap().clone().unwrap_or_default();
        files
    }

    fn readPrefix(file: &mut std::fs::File, src: &Arc<FileSource>, n: usize) -> Vec<u8> {
        let binary = Binary_Asar::current();
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some("a.asar"), Tag::None);
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut out = getResult(binary.readData(&arc, Some(file), src, &Tag::None)).unwrap().unwrap();
        let mut buf = vec![0u8; n];
        out.read_exact(&mut buf).unwrap();
        buf
    }
}

#[cfg(test)]
mod tarTests {
    use super::*;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::{createFileSystem, FamilyGame, SystemPath};
    use std::io::{Cursor, Read};

    fn header(name: &str, size: u64, typeflag: u8, prefix: &str) -> [u8; 512] {
        let mut h = [0u8; 512];
        h[..name.len()].copy_from_slice(name.as_bytes());
        if !prefix.is_empty() { h[345..345 + prefix.len()].copy_from_slice(prefix.as_bytes()); }
        let oct = format!("{size:011o}");
        h[124..124 + oct.len()].copy_from_slice(oct.as_bytes());
        h[156] = typeflag;
        h[257..262].copy_from_slice(b"ustar");
        h
    }

    fn sample() -> Vec<u8> {
        let mut b = Vec::new();
        b.extend_from_slice(&header("dir", 0, b'5', ""));
        b.extend_from_slice(&header("a.txt", 4, b'0', "sub"));
        b.extend_from_slice(b"WXYZ");
        b.extend(std::iter::repeat(0u8).take(508));
        b.extend_from_slice(&header("b.txt", 1, b'0', ""));
        b.push(b'Q');
        b.extend(std::iter::repeat(0u8).take(511));
        b.extend_from_slice(&[0u8; 1024]);
        b
    }

    fn readBuf(bytes: Vec<u8>) -> std::io::Result<Vec<Arc<FileSource>>> {
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some("a.tar"), Tag::None);
        let binary = Binary_Tar::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut cursor = Cursor::new(bytes);
        getResult(binary.read(&arc, Some(&mut cursor), &Tag::None))?;
        let files = arc.files.read().unwrap().clone().unwrap_or_default();
        Ok(files)
    }

    #[test]
    fn tarListsFilesAndSkipsDirectories() {
        let bytes = sample();
        let files = readBuf(bytes.clone()).unwrap();
        assert_eq!(files.len(), 2);
        assert_eq!(files[0].path, "sub/a.txt");
        assert_eq!(files[0].offset, 1024);
        assert_eq!(files[0].fileSize, 4);
        assert_eq!(files[1].path, "b.txt");
        assert_eq!(files[1].offset, 2048);
        assert_eq!(files[1].fileSize, 1);
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some("a.tar"), Tag::None);
        let binary = Binary_Tar::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut cursor = Cursor::new(bytes);
        getResult(binary.read(&arc, Some(&mut cursor), &Tag::None)).unwrap();
        let mut out = getResult(binary.readData(&arc, Some(&mut cursor), &files[0], &Tag::None)).unwrap().unwrap();
        let mut got = [0u8; 4];
        out.read_exact(&mut got).unwrap();
        assert_eq!(&got, b"WXYZ");
    }

    #[test]
    fn unknownMagicNamesTheBytes() {
        let err = readBuf(vec![0x41u8; 512]).unwrap_err();
        assert!(err.to_string().contains("41414141"), "{err}");
    }

    #[test]
    fn retailMdk2TarListsTheGame() {
        let path = std::path::PathBuf::from(r"G:\SteamLibrary\steamapps\common\MDK 2 HD\mdk2.tar");
        if !path.is_file() { return; }
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some(path.to_str().unwrap()), Tag::None);
        let binary = Binary_Tar::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut file = std::fs::File::open(&path).unwrap();
        getResult(binary.read(&arc, Some(&mut file), &Tag::None)).unwrap();
        let files = arc.files.read().unwrap().clone().unwrap_or_default();
        assert_eq!(files.len(), 5842);
        assert_eq!(files[0].path, "Alien1.mod");
        assert_eq!(files[0].fileSize, 2996);
        assert_eq!(files[0].offset, 512);
        let last = files.last().unwrap();
        assert_eq!(last.path, "zoom_start.wav");
        assert_eq!(last.fileSize, 4646);
        let mut out = getResult(binary.readData(&arc, Some(&mut file), &files[0], &Tag::None)).unwrap().unwrap();
        let mut got = [0u8; 4];
        out.read_exact(&mut got).unwrap();
        assert_eq!(got, [0xD2, 0x07, 0x00, 0x00]);
    }
}

#[cfg(test)]
mod bamTests {
    use super::*;
    use openx_gfx::gfx::GfxSpriteImage;
    use std::io::Cursor;

    fn putU16(b: &mut Vec<u8>, v: u16) { b.extend_from_slice(&v.to_le_bytes()); }
    fn putU32(b: &mut Vec<u8>, v: u32) { b.extend_from_slice(&v.to_le_bytes()); }

    // 2 frames, 2x2, one cycle. Palette index 0 stores alpha 4 and must come out 0.
    fn sampleBam() -> Vec<u8> {
        let mut pal = vec![0u8; 1024];
        pal[0..4].copy_from_slice(&[9, 8, 7, 4]);
        pal[4..8].copy_from_slice(&[0, 0, 255, 0]);
        let mut b = Vec::new();
        b.extend_from_slice(b"BAM V1  ");
        putU16(&mut b, 2);
        b.push(1);
        b.push(0);
        putU32(&mut b, 24);
        putU32(&mut b, 52);
        putU32(&mut b, 1076);
        putU16(&mut b, 2); putU16(&mut b, 2); putU16(&mut b, 0); putU16(&mut b, 0); putU32(&mut b, 1080 | 0x80000000);
        putU16(&mut b, 2); putU16(&mut b, 2); putU16(&mut b, 1); putU16(&mut b, 1); putU32(&mut b, 1084 | 0x80000000);
        putU16(&mut b, 2); putU16(&mut b, 0);
        b.extend_from_slice(&pal);
        putU16(&mut b, 0); putU16(&mut b, 1);
        b.extend_from_slice(&[0, 1, 1, 1, 1, 1, 1, 0]);
        b
    }

    fn rgbaOf(sheet: &GfxSpriteSheet) -> Vec<u8> {
        let mut rgba = Vec::new();
        sheet.texture.create("", &mut |any| {
            if let Some(img) = any.downcast_ref::<GfxSpriteImage>() { rgba = img.rgba.clone(); }
        }).unwrap();
        rgba
    }

    #[test]
    fn uncompressedBamToSheet() {
        let mut cursor = Cursor::new(sampleBam());
        let bam = Binary_Bam::new(&mut cursor).unwrap();
        let sheet = bam.toSheet();
        assert_eq!(sheet.frames.len(), 2);
        assert_eq!(sheet.frames[0].duration, 0.1f32);
        assert_eq!(sheet.anims.len(), 1);
        assert_eq!(sheet.anims[0].frames, vec![0, 1]);
        let rgba = rgbaOf(sheet);
        assert_eq!(rgba[3], 0);
        assert_eq!(&rgba[0..4], &[7, 8, 9, 0]);
        assert_eq!(rgba[7], 255);
    }

    #[test]
    fn compressedBamThrows() {
        let mut raw = sampleBam();
        let off = u32::from_le_bytes(raw[32..36].try_into().unwrap());
        assert_eq!(off, 1080 | 0x80000000);
        raw[35] = 0; // bit 31 of frame 0's data offset
        let mut cursor = Cursor::new(raw);
        match Binary_Bam::new(&mut cursor) {
            Err(err) => assert!(err.to_string().contains("compressed RLE"), "{err}"),
            Ok(_) => panic!("compressed BAM did not throw"),
        }
    }
}

#[cfg(test)]
mod modTests {
    use super::*;
    use crate::engines::mod_object_builder::toGeometry;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::{createFileSystem, FamilyGame, SystemPath};
    use std::io::Cursor;

    fn putI32(b: &mut Vec<u8>, v: i32) { b.extend_from_slice(&v.to_le_bytes()); }
    fn putF32(b: &mut Vec<u8>, v: f32) { b.extend_from_slice(&v.to_le_bytes()); }
    fn putU16(b: &mut Vec<u8>, v: u16) { b.extend_from_slice(&v.to_le_bytes()); }

    fn sampleMod() -> Vec<u8> {
        let mut b = Vec::new();
        putI32(&mut b, 2002);
        putI32(&mut b, 82);
        for _ in 0..5 { putI32(&mut b, 0); }
        putI32(&mut b, 1);
        putI32(&mut b, 4);
        putI32(&mut b, 6);
        for _ in 0..4 { putI32(&mut b, 0); }
        let mat = 104i32;
        let vert = mat + 140;
        let idx = vert + 4 * 40;
        let next = idx + 12;
        putI32(&mut b, mat);
        for _ in 0..5 { putI32(&mut b, -1); }
        putI32(&mut b, vert);
        putI32(&mut b, idx);
        putI32(&mut b, next);
        for _ in 0..3 { putI32(&mut b, -1); }
        let mut rec = vec![0u8; 140];
        rec[..4].copy_from_slice(b"QUAD");
        rec[120..122].copy_from_slice(&6u16.to_le_bytes());
        b.extend_from_slice(&rec);
        let pos = [(-1.0f32, 0.0, 0.0), (1.0, 0.0, 0.0), (1.0, 1.0, 0.0), (-1.0, 1.0, 0.0)];
        for (i, (x, y, z)) in pos.iter().enumerate() {
            putF32(&mut b, *x);
            putF32(&mut b, *y);
            putF32(&mut b, *z);
            b.extend_from_slice(&[0u8; 16]);
            putF32(&mut b, i as f32);
            putF32(&mut b, 0.0);
            b.extend_from_slice(&[0, 0, 0, 255]);
        }
        for ix in [0u16, 1, 2, 0, 2, 3] { putU16(&mut b, ix); }
        b
    }

    #[test]
    fn syntheticQuad() {
        let mut cursor = Cursor::new(sampleMod());
        let m = Binary_Mod::new(&mut cursor).unwrap();
        assert_eq!(m.Version, 2002);
        assert_eq!(m.Materials, vec!["QUAD".to_string()]);
        assert_eq!(m.Textures, vec!["QUAD.dds".to_string()]);
        assert_eq!(m.Positions.len(), 4);
        assert_eq!(m.Indices, vec![0, 1, 2, 0, 2, 3]);
        assert_eq!(m.Ranges, vec![(0, 6)]);
        assert!((m.Positions[0].x + 1.0).abs() < 1e-5);
        let mesh = toGeometry(&m);
        assert_eq!(mesh.Submeshes.len(), 1);
        assert_eq!(mesh.Submeshes[0].Triangles.len(), 6);
        assert!(mesh.Normals.iter().any(|n| n.length() > 0.5));
        let mut bad = sampleMod();
        bad[0] = 1;
        match Binary_Mod::new(&mut Cursor::new(bad)) {
            Err(err) => assert!(err.to_string().contains("version"), "{err}"),
            Ok(_) => panic!("bad version did not throw"),
        }
        let mut bad = sampleMod();
        let at = bad.len() - 12;
        bad[at] = 99;
        match Binary_Mod::new(&mut Cursor::new(bad)) {
            Err(err) => assert!(err.to_string().contains("index"), "{err}"),
            Ok(_) => panic!("bad index did not throw"),
        }
    }

    #[test]
    fn retailMdk2Mod() {
        let path = std::path::PathBuf::from(r"G:\SteamLibrary\steamapps\common\MDK 2 HD\mdk2.tar");
        if !path.is_file() { return; }
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some(path.to_str().unwrap()), Tag::None);
        let binary = Binary_Tar::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut file = std::fs::File::open(&path).unwrap();
        getResult(binary.read(&arc, Some(&mut file), &Tag::None)).unwrap();
        let files = arc.files.read().unwrap().clone().unwrap_or_default();
        let mut open = |name: &str| {
            let src = files.iter().find(|f| f.path == name).unwrap_or_else(|| panic!("missing {name}"));
            let mut out = getResult(binary.readData(&arc, Some(&mut file), src, &Tag::None)).unwrap().unwrap();
            Binary_Mod::new(&mut out).unwrap()
        };
        let alien = open("Alien1.mod");
        assert_eq!(alien.Version, 2002);
        assert_eq!(alien.Positions.len(), 16);
        assert_eq!(alien.Indices.len(), 24);
        assert_eq!(alien.Materials.len(), 4);
        assert_eq!(alien.Materials[0], "ALIEN1_EARTH");
        assert!((alien.Positions[0].x + 968.34).abs() < 0.02, "{}", alien.Positions[0]);
        assert!((alien.Positions[0].y - 968.34).abs() < 0.02, "{}", alien.Positions[0]);
        assert!(alien.Positions[0].z.abs() < 0.02);
        let head = open("BFBHead.mod");
        assert_eq!(head.Version, 2002);
        assert_eq!(head.Positions.len(), 1511);
        assert_eq!(head.Indices.len(), 7266);
        assert_eq!(head.Materials.len(), 5);
        let mesh = toGeometry(&head);
        assert_eq!(mesh.Submeshes.len(), 5);
        assert!(mesh.Vertices.len() > 1000);
        let bfb = open("bfb.mod");
        assert_eq!(bfb.Version, 2102);
        assert_eq!(bfb.Materials.len(), 30);
        assert_eq!(bfb.Positions.len(), 1220);
        assert_eq!(bfb.Indices.len(), 2841);
    }
}

