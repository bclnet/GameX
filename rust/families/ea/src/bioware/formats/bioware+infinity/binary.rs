use std::collections::HashMap;
use std::io::{self, Cursor, Error, ErrorKind};
use std::sync::atomic::Ordering;
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{directoryName, FileSource, Tag};
use openx_vfx::vfx::VfsRead;
use crate::bioware::formats::binary::{
    bad, bifPath, inflateBifc, readBifc, readExact, readName, readSome, readStored, readU16, readU32, resRef, seekTo, sliceAt, unknownDec,
    BIFC_MAGIC, BIFF_MAGIC, BIFF_VERSION, KEY_MAGIC, KEY_VERSION,
};

// #region Binary_Key

// Infinity chitin.key. 8-byte resref. Low 14 bits are the file index.
// Bits 19-14 name a tileset row in the bif table. Bits 31-20 are the bif index.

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
            if magic == KEY_MAGIC { keyReadKey(source, r, &mut files)?; }
            else if magic == BIFF_MAGIC { keyReadBiff(source, r, &mut files, None, None, None, None, true)?; }
            else if magic == BIFC_MAGIC { readBifc(source, r, &mut files, None, None, None, None, true, false)?; }
            else { return Err(unknownDec(magic)); }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            if let Tag::Str(path) = &file.tag {
                return Ok(Some(Box::new(Cursor::new(keyReadPath(source, path, file.offset, file.fileSize)?)) as Stream));
            }
            readStored(source, r, file, false)
        })
    }
}

fn keyReadKey(source: &BinaryArchive, r: &mut dyn VfsRead, files: &mut Vec<Arc<FileSource>>) -> io::Result<()> {
    let version = readU32(r)?;
    if version != KEY_VERSION { return Err(bad("BAD MAGIC")); }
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
    let mut byTile: HashMap<u32, HashMap<u32, (String, u16)>> = HashMap::new();
    seekTo(r, resourceOffset as u64)?;
    for _ in 0..resourceCount {
        let resref = resRef(&readExact(r, 8)?);
        let resType = readU16(r)?;
        let locator = readU32(r)?;
        let tile = (locator >> 14) & 0x3F;
        let bif = (locator >> 20) & 0xFFF;
        let index = if tile != 0 { tile } else { locator & 0x3FFF };
        if tile != 0 {
            let map = byTile.entry(bif).or_default();
            if !map.contains_key(&index) { map.insert(index, (resref, resType)); }
        }
        else {
            let map = byBif.entry(bif).or_default();
            if !map.contains_key(&index) { map.insert(index, (resref, resType)); }
        }
    }

    for (i, rel) in bifs.iter().enumerate() {
        let Some((tag, mut br)) = keyLocateBif(source, rel) else { continue; };
        let empty = HashMap::new();
        let map = byBif.get(&(i as u32)).unwrap_or(&empty);
        let tiles = byTile.get(&(i as u32)).unwrap_or(&empty);
        keyOpenBif(source, files, &mut *br, &tag, rel, map, tiles)?;
    }
    Ok(())
}

// bifPath keeps the NWN parent-folder bif. A relative binPath then opens through the archive VFS.
fn keyLocateBif<'a>(source: &'a BinaryArchive, rel: &str) -> Option<(String, Box<dyn VfsRead + 'a>)> {
    let full = bifPath(&source.base.binPath, rel);
    if std::path::Path::new(&full).is_file() {
        let file = std::fs::File::open(&full).ok()?;
        return Some((full, Box::new(file)));
    }
    let dir = directoryName(&source.base.binPath).replace('\\', "/");
    let slash = rel.replace('\\', "/");
    let joined = if dir.is_empty() { slash } else { format!("{dir}/{slash}") };
    let opened = source.base.vfx.open(&joined)?;
    Some((joined, opened))
}

fn keyOpenBif(source: &BinaryArchive, files: &mut Vec<Arc<FileSource>>, br: &mut dyn VfsRead, tag: &str, rel: &str, map: &HashMap<u32, (String, u16)>, tiles: &HashMap<u32, (String, u16)>) -> io::Result<()> {
    let magic = readU32(br)?;
    if magic == BIFF_MAGIC { keyReadBiff(source, br, files, Some(rel), Some(tag), Some(map), Some(tiles), false) }
    else if magic == BIFC_MAGIC { readBifc(source, br, files, Some(rel), Some(tag), Some(map), Some(tiles), false, false) }
    else { Err(unknownDec(magic)) }
}

pub(crate) fn keyReadBiff(source: &BinaryArchive, r: &mut dyn VfsRead, files: &mut Vec<Arc<FileSource>>, rel: Option<&str>, tagPath: Option<&str>, map: Option<&HashMap<u32, (String, u16)>>, tiles: Option<&HashMap<u32, (String, u16)>>, setVersion: bool) -> io::Result<()> {
    let version = readU32(r)?;
    if version != BIFF_VERSION { return Err(bad("BAD MAGIC")); }
    if setVersion { source.version.store(version, Ordering::Relaxed); }
    let fileCount = readU32(r)?;
    let tilesetCount = readU32(r)?;
    let fileTableOffset = readU32(r)?;
    seekTo(r, fileTableOffset as u64)?;
    for i in 0..fileCount {
        let locator = readU32(r)?;
        let offset = readU32(r)?;
        let size = readU32(r)?;
        let resType = readU16(r)?;
        _ = readU16(r)?;
        if let Some(map) = map {
            let Some((resref, resType)) = map.get(&(locator & 0x3FFF)) else { continue; };
            files.push(Arc::new(FileSource {
                path: format!("{}/{resref}{}", rel.unwrap_or(""), keyExt(*resType)),
                offset: offset as i64,
                fileSize: size as i64,
                tag: tagPath.map(|p| Tag::Str(p.to_string())).unwrap_or(Tag::None),
                ..Default::default()
            }));
        }
        else {
            files.push(Arc::new(FileSource {
                path: format!("{i:04}{}", keyExt(resType)),
                offset: offset as i64,
                fileSize: size as i64,
                ..Default::default()
            }));
        }
    }
    // IESDP tileset rows sit after the file table. Bits 14-19 name the row. The payload is tileCount records of tileSize bytes.
    for i in 0..tilesetCount {
        let locator = readU32(r)?;
        let offset = readU32(r)?;
        let tileCount = readU32(r)?;
        let tileSize = readU32(r)?;
        let resType = readU16(r)?;
        _ = readU16(r)?;
        let size = tileCount as i64 * tileSize as i64;
        if let Some(tiles) = tiles {
            let Some((resref, resType)) = tiles.get(&((locator >> 14) & 0x3F)) else { continue; };
            files.push(Arc::new(FileSource {
                path: format!("{}/{resref}{}", rel.unwrap_or(""), keyExt(*resType)),
                offset: offset as i64,
                fileSize: size,
                tag: tagPath.map(|p| Tag::Str(p.to_string())).unwrap_or(Tag::None),
                ..Default::default()
            }));
        }
        else {
            files.push(Arc::new(FileSource {
                path: format!("{i:04}{}", keyExt(resType)),
                offset: offset as i64,
                fileSize: size,
                ..Default::default()
            }));
        }
    }
    Ok(())
}

fn keyReadPath(source: &BinaryArchive, path: &str, offset: i64, size: i64) -> io::Result<Vec<u8>> {
    let mut br: Box<dyn VfsRead> = if std::path::Path::new(path).is_file() {
        Box::new(std::fs::File::open(path)?)
    }
    else {
        source.base.vfx.open(path).ok_or_else(|| Error::new(ErrorKind::NotFound, path.to_string()))?
    };
    let magic = readU32(&mut *br)?;
    if magic == BIFC_MAGIC {
        let inflated = inflateBifc(&mut *br)?;
        return sliceAt(&inflated, offset, size);
    }
    if offset < 0 || size < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
    seekTo(&mut *br, offset as u64)?;
    readSome(&mut *br, size as usize)
}

fn keyExt(resType: u16) -> &'static str {
    match resType {
        0x0001 => ".bmp", 0x0002 => ".mve", 0x0004 => ".wav", 0x0005 => ".wfx", 0x0006 => ".plt",
        0x03e8 => ".bam", 0x03e9 => ".wed", 0x03ea => ".chu", 0x03eb => ".tis", 0x03ec => ".mos",
        0x03ed => ".itm", 0x03ee => ".spl", 0x03ef => ".bcs", 0x03f0 => ".ids", 0x03f1 => ".cre",
        0x03f2 => ".are", 0x03f3 => ".dlg", 0x03f4 => ".2da", 0x03f5 => ".gam", 0x03f6 => ".sto",
        0x03f7 => ".wmp", 0x03f8 => ".eff", 0x03f9 => ".bs", 0x03fa => ".chr", 0x03fb => ".vvc",
        0x03fc => ".vef", 0x03fd => ".pro", 0x03fe => ".bio", 0x03ff => ".wbm", 0x0400 => ".fnt",
        0x0402 => ".gui", 0x0403 => ".sql", 0x0404 => ".pvrz", 0x0405 => ".glsl", 0x0406 => ".tot",
        0x0407 => ".toh", 0x0408 => ".menu", 0x0409 => ".lua", 0x040a => ".ttf", 0x040b => ".png",
        0x044c => ".bah", 0x0802 => ".ini", 0x0803 => ".src", 0x0804 => ".maze",
        _ => "",
    }
}

// #endregion
