// PORT-SOURCE: Families/GameX.Embracer/Formats/Crystal+Cdc/Binary.cs
// PORT-SHA: a9ca1f84c403d621
// PORT-STATUS: done
//
// https://cdcengine.re/docs/files/bigfile and https://cdcengine.re/docs/files/tiger
// Legend and later store a sector, position = offset << 11. Legend and Anniversary split on 0x9600000.
// Underworld and later split on 0x7FF00000. A 0 alignment in the Deus Ex header uses that later value.
// Soul Reaver 2 and Defiance store a byte position in the one file. The uint16 pad may be nonzero.
// The 2024 Defiance remaster stores sorted hashes, then 24-byte records: size, byte offset, and a zero field.
// Tiger magic is TAFS. This Temple of Osiris install is version 4, so the version field picks the entry.
// Names are hashes. A repeated hash is another specialisation. compressedLength > 0 is zlib and is not decoded.
// Legend and Anniversary DRM is version 14. Relocations sit in front of each section and are not applied.
// Underworld is version 19, bare or inside CDRM. A CDRM block flag of 2 is zlib.
// Guardian of Light is version 21. Temple of Osiris is version 22.
// Version 22 stores a 24-byte record per section. The section size is not the on-disk span.
// Section bytes are not decoded.

use std::collections::HashSet;
use std::fs::File;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::path::{Path, PathBuf};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, Archive, BinaryArchive, Stream, Task};
use gamex::meta::{directoryName, extension, fileName, FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};
use gamex_uncore::formats::compression::Compression;
use openx_vfx::vfx::VfsRead;

const LEGEND_ALIGN: i64 = 0x9600000;
const LATER_ALIGN: i64 = 0x7FF00000;

fn bad(msg: impl Into<String>) -> Error { Error::new(ErrorKind::InvalidData, msg.into()) }

fn streamLen(r: &mut dyn VfsRead) -> io::Result<u64> {
    let pos = r.stream_position()?;
    let end = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(end)
}

fn readExact(r: &mut dyn VfsRead, n: usize, name: &str) -> io::Result<Vec<u8>> {
    let mut buf = vec![0u8; n];
    r.read_exact(&mut buf).map_err(|_| bad(format!("{name}: truncated")))?;
    Ok(buf)
}

fn u16(r: &mut dyn VfsRead, name: &str) -> io::Result<u16> {
    let buf = readExact(r, 2, name)?;
    Ok(u16::from_le_bytes([buf[0], buf[1]]))
}

fn u32(r: &mut dyn VfsRead, name: &str) -> io::Result<u32> {
    let buf = readExact(r, 4, name)?;
    Ok(u32::from_le_bytes([buf[0], buf[1], buf[2], buf[3]]))
}

fn u32At(b: &[u8], o: usize) -> u32 { u32::from_le_bytes(b[o..o + 4].try_into().unwrap()) }
fn i32At(b: &[u8], o: usize) -> i32 { i32::from_le_bytes(b[o..o + 4].try_into().unwrap()) }
fn u64At(b: &[u8], o: usize) -> u64 { u64::from_le_bytes(b[o..o + 8].try_into().unwrap()) }

fn partFile(indexPath: &str, part: i32) -> String {
    let file = fileName(indexPath);
    let tiger = file.len() >= 6 && file.to_lowercase().ends_with(".tiger");
    let body = if tiger { &file[..file.len() - 6] } else { file.as_str() };
    let prefix = match body.rfind('.') { Some(i) => &body[..i], None => body };
    if tiger { format!("{prefix}.{part:03}.tiger") } else { format!("{prefix}.{part:03}") }
}

// The part sits beside the index. An absolute path is opened as a file. The archive filesystem is the fallback.
fn openPart<'a>(source: &'a BinaryArchive, part: &str) -> io::Result<Box<dyn VfsRead + 'a>> {
    let dir = directoryName(&source.base.binPath);
    let side = if dir.is_empty() { PathBuf::from(part) } else { Path::new(dir).join(part) };
    if side.is_file() { return Ok(Box::new(File::open(&side)?)); }
    let sideText = side.to_string_lossy();
    if let Some(opened) = source.base.vfx.open(sideText.as_ref()) { return Ok(opened); }
    if let Some(opened) = source.base.vfx.open(part) { return Ok(opened); }
    Err(Error::new(ErrorKind::NotFound, part.to_string()))
}

fn readPart(source: &BinaryArchive, file: &FileSource, name: &str) -> io::Result<Stream> {
    let part = file.tag.asStr().ok_or_else(|| bad(format!("{name}: truncated")))?.to_string();
    if file.compressed != 0 { return Err(Error::new(ErrorKind::Unsupported, format!("{name}: zlib"))); }
    if file.fileSize < 0 || file.fileSize > i32::MAX as i64 || file.offset < 0 { return Err(bad(format!("{name}: truncated"))); }
    let mut s = openPart(source, &part)?;
    let end = streamLen(&mut *s)?;
    if file.offset as u64 + file.fileSize as u64 > end { return Err(bad(format!("{name}: truncated"))); }
    s.seek(SeekFrom::Start(file.offset as u64)).map_err(|_| bad(format!("{name}: truncated")))?;
    let buf = readExact(&mut *s, file.fileSize as usize, name)?;
    Ok(Box::new(Cursor::new(buf)) as Stream)
}

fn deus(head: &[u8]) -> bool {
    let mut n = 0usize;
    while n < 64 && head[4 + n] != 0 { n += 1; }
    if n < 4 { return false; }
    for i in 0..n { if head[4 + i] < 0x20 || head[4 + i] > 0x7E { return false; } }
    for i in n..64 { if head[4 + i] != 0 { return false; } }
    true
}

fn remember(seen: &mut HashSet<String>, i: i32, name: String) -> String {
    if seen.insert(name.clone()) { name } else { format!("{name}~{i}") }
}

fn push(files: &mut Vec<Arc<FileSource>>, i: i32, name: String, hash: u64, size: i64, offset: i64, packed: i64, compressed: i32, tag: String) {
    files.push(Arc::new(FileSource {
        id: i,
        path: name,
        offset,
        fileSize: size,
        packedSize: packed,
        compressed,
        hash,
        tag: Tag::Str(tag),
        ..Default::default()
    }));
}

fn add(source: &BinaryArchive, files: &mut Vec<Arc<FileSource>>, seen: &mut HashSet<String>, i: i32, name: String, hash: u64, size: u32, pos: i64, align: i64, compressed: i32) -> io::Result<()> {
    let name = remember(seen, i, name);
    let part = pos / align;
    if part < 0 || part > 9999 { return Err(bad("Binary_Bigfile: truncated")); }
    let packed = if compressed > 0 { compressed as i64 } else { size as i64 };
    push(files, i, name, hash, size as i64, pos % align, packed, if compressed > 0 { 1 } else { 0 }, partFile(&source.base.binPath, part as i32));
    Ok(())
}

// #region Binary_Bigfile

pub struct Binary_Bigfile;

impl Binary_Bigfile {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Bigfile));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Bigfile {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let files = listBigfile(source, r)?;
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move { Ok(Some(readPart(source, file, "Binary_Bigfile")?)) })
    }
}

fn listBigfile(source: &BinaryArchive, r: &mut dyn VfsRead) -> io::Result<Vec<Arc<FileSource>>> {
    let length = streamLen(r)?;
    if length < 4 { return Err(bad("Binary_Bigfile: unknown magic")); }
    let ext = extension(&source.base.binPath).to_lowercase();
    if length >= 68 {
        let head = readExact(r, 68, "Binary_Bigfile")?;
        if deus(&head) { return readDeus(source, r, length, u32At(&head, 0)); }
        r.seek(SeekFrom::Start(0)).map_err(|_| bad("Binary_Bigfile: truncated"))?;
    }
    if ext == ".dat" {
        if let Some(files) = readRemaster(source, r, length)? { return Ok(files); }
        readSr2(source, r, length)
    } else { readLegend(source, r, length) }
}

fn readLegend(source: &BinaryArchive, r: &mut dyn VfsRead, length: u64) -> io::Result<Vec<Arc<FileSource>>> {
    let count = u32(r, "Binary_Bigfile")?;
    if count == 0 || count > 5_000_000 { return Err(bad(format!("Binary_Bigfile: unknown magic {count:08X}"))); }
    let index = 4u64 + count as u64 * 20;
    if index > length || count as u64 * 16 > i32::MAX as u64 { return Err(bad(format!("Binary_Bigfile: unknown magic {count:08X}"))); }
    let hashes = readExact(r, count as usize * 4, "Binary_Bigfile")?;
    let raw = readExact(r, count as usize * 16, "Binary_Bigfile")?;
    let align = if source.base.game.id == "TR:L" || source.base.game.id == "TR:A" { LEGEND_ALIGN } else { LATER_ALIGN };
    let mut files = Vec::with_capacity(count as usize);
    let mut seen = HashSet::new();
    for i in 0..count {
        let o = i as usize * 16;
        let size = u32At(&raw, o);
        let offset = u32At(&raw, o + 4);
        let spec = u32At(&raw, o + 8);
        let compressed = i32At(&raw, o + 12);
        let hash = u32At(&hashes, i as usize * 4);
        add(source, &mut files, &mut seen, i as i32, format!("{hash:08X}.{spec:08X}"), hash as u64, size, (offset as i64) << 11, align, if compressed > 0 { compressed } else { 0 })?;
    }
    Ok(files)
}

fn readDeus(source: &BinaryArchive, r: &mut dyn VfsRead, length: u64, headerAlign: u32) -> io::Result<Vec<Arc<FileSource>>> {
    let count = u32(r, "Binary_Bigfile")?;
    if count == 0 || count > 5_000_000 { return Err(bad(format!("Binary_Bigfile: unknown magic {count:08X}"))); }
    let index = 72u64 + count as u64 * 20;
    if index > length || count as u64 * 16 > i32::MAX as u64 { return Err(bad(format!("Binary_Bigfile: unknown magic {count:08X}"))); }
    let hashes = readExact(r, count as usize * 4, "Binary_Bigfile")?;
    let raw = readExact(r, count as usize * 16, "Binary_Bigfile")?;
    let align = if headerAlign == 0 { LATER_ALIGN } else { headerAlign as i64 };
    let mut files = Vec::with_capacity(count as usize);
    let mut seen = HashSet::new();
    for i in 0..count {
        let o = i as usize * 16;
        let compressed = i32At(&raw, o + 12);
        let hash = u32At(&hashes, i as usize * 4);
        let spec = u32At(&raw, o + 8);
        add(source, &mut files, &mut seen, i as i32, format!("{hash:08X}.{spec:08X}"), hash as u64, u32At(&raw, o), (u32At(&raw, o + 4) as i64) << 11, align, if compressed > 0 { compressed } else { 0 })?;
    }
    Ok(files)
}

fn readRemaster(source: &BinaryArchive, r: &mut dyn VfsRead, length: u64) -> io::Result<Option<Vec<Arc<FileSource>>>> {
    r.seek(SeekFrom::Start(0)).map_err(|_| bad("Binary_Bigfile: truncated"))?;
    let count = u32(r, "Binary_Bigfile")?;
    if count == 0 || count > 500_000 {
        r.seek(SeekFrom::Start(0)).map_err(|_| bad("Binary_Bigfile: truncated"))?;
        return Ok(None);
    }
    let index = 4u64 + count as u64 * 28;
    if index > length || count as u64 * 24 > i32::MAX as u64 {
        r.seek(SeekFrom::Start(0)).map_err(|_| bad("Binary_Bigfile: truncated"))?;
        return Ok(None);
    }
    let hashes = readExact(r, count as usize * 4, "Binary_Bigfile")?;
    for i in 1..count {
        if u32At(&hashes, i as usize * 4) < u32At(&hashes, (i as usize - 1) * 4) {
            r.seek(SeekFrom::Start(0)).map_err(|_| bad("Binary_Bigfile: truncated"))?;
            return Ok(None);
        }
    }
    let raw = readExact(r, count as usize * 24, "Binary_Bigfile")?;
    let mut any = false;
    for i in 0..count {
        let o = i as usize * 24;
        let size = u64At(&raw, o);
        let pos = u64At(&raw, o + 8);
        let reserved = u64At(&raw, o + 16);
        if reserved != 0 || pos > length || size > length || pos + size > length || (size > 0 && pos < index) {
            r.seek(SeekFrom::Start(0)).map_err(|_| bad("Binary_Bigfile: truncated"))?;
            return Ok(None);
        }
        if size > 0 { any = true; }
    }
    if !any {
        r.seek(SeekFrom::Start(0)).map_err(|_| bad("Binary_Bigfile: truncated"))?;
        return Ok(None);
    }
    let part = fileName(&source.base.binPath);
    let mut files = Vec::with_capacity(count as usize);
    let mut seen = HashSet::new();
    for i in 0..count {
        let hash = u32At(&hashes, i as usize * 4);
        let size = u64At(&raw, i as usize * 24);
        let pos = u64At(&raw, i as usize * 24 + 8);
        let name = remember(&mut seen, i as i32, format!("{hash:08X}"));
        push(&mut files, i as i32, name, hash as u64, size as i64, pos as i64, size as i64, 0, part.clone());
    }
    Ok(Some(files))
}

fn readSr2(source: &BinaryArchive, r: &mut dyn VfsRead, length: u64) -> io::Result<Vec<Arc<FileSource>>> {
    let num = u16(r, "Binary_Bigfile")? as u32;
    let _pad = u16(r, "Binary_Bigfile")?;
    if num == 0 || num > 500_000 { return Err(bad(format!("Binary_Bigfile: unknown magic {num:04X}"))); }
    let index = 4u64 + num as u64 * 16;
    if index > length { return Err(bad(format!("Binary_Bigfile: unknown magic {num:04X}"))); }
    let hashes = readExact(r, num as usize * 4, "Binary_Bigfile")?;
    let raw = readExact(r, num as usize * 12, "Binary_Bigfile")?;
    let mut pos0 = 0u32;
    let mut span0 = 0u32;
    let mut seenBody = false;
    for i in 0..num {
        let size = u32At(&raw, i as usize * 12);
        let compressed = u32At(&raw, i as usize * 12 + 8);
        if size == 0 && compressed == 0 { continue; }
        pos0 = u32At(&raw, i as usize * 12 + 4);
        span0 = if compressed > 0 { compressed } else { size };
        seenBody = true;
        break;
    }
    if seenBody && (pos0 as u64 < index || pos0 as u64 > length || span0 as u64 > length) {
        return Err(bad(format!("Binary_Bigfile: unknown magic {num:04X}")));
    }
    let part = fileName(&source.base.binPath);
    let mut files = Vec::with_capacity(num as usize);
    let mut seen = HashSet::new();
    for i in 0..num {
        let size = u32At(&raw, i as usize * 12);
        let pos = u32At(&raw, i as usize * 12 + 4);
        let compressed = u32At(&raw, i as usize * 12 + 8);
        let hash = u32At(&hashes, i as usize * 4);
        let name = remember(&mut seen, i as i32, format!("{hash:08X}"));
        let packed = if compressed > 0 { compressed as i64 } else { size as i64 };
        push(&mut files, i as i32, name, hash as u64, size as i64, pos as i64, packed, if compressed > 0 { 1 } else { 0 }, part.clone());
    }
    Ok(files)
}

// #endregion

// #region Binary_Tiger

pub struct Binary_Tiger;

impl Binary_Tiger {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Tiger));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Tiger {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let files = listTiger(source, r)?;
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move { Ok(Some(readPart(source, file, "Binary_Tiger")?)) })
    }
}

fn listTiger(source: &BinaryArchive, r: &mut dyn VfsRead) -> io::Result<Vec<Arc<FileSource>>> {
    let length = streamLen(r)?;
    if length < 20 { return Err(bad("Binary_Tiger: unknown magic")); }
    let magic = u32(r, "Binary_Tiger")?;
    if magic != 0x53464154 { return Err(bad(format!("Binary_Tiger: unknown magic {magic:08X}"))); }
    let ver = u32(r, "Binary_Tiger")?;
    let _archives = u32(r, "Binary_Tiger")?;
    let count = u32(r, "Binary_Tiger")?;
    let _dlc = u32(r, "Binary_Tiger")?;
    if ver == 5 { let _language = u32(r, "Binary_Tiger")?; }
    else if ver != 3 && ver != 4 { return Err(bad(format!("Binary_Tiger: unknown magic {ver:08X}"))); }
    readExact(r, 32, "Binary_Tiger")?;
    let esize = if ver == 3 { 16 } else if ver == 4 { 24 } else { 32 };
    if count == 0 || count > 5_000_000 { return Err(bad(format!("Binary_Tiger: unknown magic {count:08X}"))); }
    let pos = r.stream_position().map_err(|_| bad("Binary_Tiger: truncated"))?;
    if pos + count as u64 * esize > length || count as u64 * esize > i32::MAX as u64 {
        return Err(bad(format!("Binary_Tiger: unknown magic {count:08X}")));
    }
    let raw = readExact(r, count as usize * esize as usize, "Binary_Tiger")?;
    let mut files = Vec::with_capacity(count as usize);
    let mut seen = HashSet::new();
    for i in 0..count {
        let o = i as usize * esize as usize;
        let (hash, spec, size, packed) = if ver == 3 {
            (u32At(&raw, o) as u64, u32At(&raw, o + 4) as u64, u32At(&raw, o + 8), u32At(&raw, o + 12) as u64)
        } else if ver == 4 {
            (u32At(&raw, o) as u64, u32At(&raw, o + 4) as u64, u32At(&raw, o + 8), u64At(&raw, o + 16))
        } else {
            (u64At(&raw, o), u64At(&raw, o + 8), u32At(&raw, o + 16), u64At(&raw, o + 24))
        };
        let big = if ver == 3 { (packed & 0xF) as i32 } else { (packed & 0xFFFF) as i32 };
        let off = if ver == 3 { (packed & 0xFFFFF800) as i64 } else { ((packed >> 32) & 0xFFFFFFFF) as i64 };
        let name = if ver == 5 { format!("{hash:016X}.{spec:016X}") } else { format!("{hash:08X}.{spec:08X}") };
        let name = remember(&mut seen, i as i32, name);
        push(&mut files, i as i32, name, hash, size as i64, off, size as i64, 0, partFile(&source.base.binPath, big));
    }
    Ok(files)
}

// #endregion

// Tomb Raider Legend and Anniversary DRM is version 14. Relocations sit in front of
// each section and are not applied. Underworld is version 19, bare or inside CDRM.
// A CDRM block flag of 2 is zlib. Guardian of Light is version 21.
// Temple of Osiris is version 22. Each section is a 20-byte header plus a 24-byte record.
// The section size is not the on-disk span. The section bytes are not decoded.
// https://cdcengine.re/docs/files/drm/

fn fromResult<'a>(value: io::Result<Tag>) -> Task<'a, Tag> { Box::pin(std::future::ready(value)) }

const CDRM_MAGIC: u32 = 0x4D524443;
const DRM_MAX_BLOCK: u32 = 262144;
const DRM_TYPES: [&str; 10] = ["General", "Empty", "Animation", "PushbufferWc", "Pushbuffer", "Texture", "Wave", "DTPData", "Script", "ShaderLib"];
const DRM_LATER: [&str; 14] = ["General", "Empty", "Animation", "PushbufferWc", "Pushbuffer", "Texture", "Wave", "DTPData", "Script", "ShaderLib", "Material", "Obj", "Mesh", "UNK13"];

fn drmTypeName(kind: u8, version: i32) -> String {
    let names: &[&str] = if version >= 19 { &DRM_LATER } else { &DRM_TYPES };
    if (kind as usize) < names.len() { names[kind as usize].to_string() } else { kind.to_string() }
}

fn align16(pos: usize) -> usize { (pos + 15) & !15 }

fn unwrapCdrm(data: &[u8]) -> io::Result<Vec<u8>> {
    if data.len() < 16 { return Err(bad("Binary_Drm: unknown magic")); }
    let blocks = i32At(data, 8);
    if u32At(data, 0) != CDRM_MAGIC || blocks < 1 || blocks > 100000 || 16 + (blocks as usize) * 8 > data.len() { return Err(bad("Binary_Drm: unknown magic")); }
    let mut pos = align16(16 + blocks as usize * 8);
    if pos > data.len() { return Err(bad("Binary_Drm: truncated")); }
    let mut out = Vec::new();
    for i in 0..blocks as usize {
        let at = 16 + i * 8;
        let usize_ = u32At(data, at);
        let csize = i32At(data, at + 4);
        let flag = usize_ & 0xFF;
        let rawSize = usize_ >> 8;
        if csize < 0 || rawSize > DRM_MAX_BLOCK || pos + csize as usize > data.len() { return Err(bad("Binary_Drm: unknown magic")); }
        let blob = &data[pos..pos + csize as usize];
        let piece = if flag == 1 {
            if csize as u32 != rawSize { return Err(bad("Binary_Drm: unknown magic")); }
            blob.to_vec()
        } else if flag == 2 {
            let mut c = Cursor::new(blob.to_vec());
            let got = c.decompressZlib(csize, rawSize as i32, false).map_err(|_| bad("Binary_Drm: unknown magic"))?;
            if got.len() != rawSize as usize { return Err(bad("Binary_Drm: unknown magic")); }
            got
        } else { return Err(bad("Binary_Drm: unknown magic")); };
        out.extend_from_slice(&piece);
        let end = pos + csize as usize;
        pos = align16(end);
        if i + 1 < blocks as usize && pos > data.len() { return Err(bad("Binary_Drm: truncated")); }
        if i + 1 == blocks as usize && end != data.len() { return Err(bad("Binary_Drm: unknown magic")); }
    }
    Ok(out)
}

fn read19(data: &[u8]) -> io::Result<Binary_Drm> {
    if data.len() < 24 { return Err(bad("Binary_Drm: unknown magic")); }
    let version = i32At(data, 0);
    let nameSize = u32At(data, 4) as u64;
    let padSize = u32At(data, 8) as u64;
    let count = i32At(data, 20);
    if version != 19 || count < 1 || count > 100000 { return Err(bad("Binary_Drm: unknown magic")); }
    let table = 24u64 + (count as u64) * 20;
    if table > data.len() as u64 { return Err(bad("Binary_Drm: unknown magic")); }
    let mut cursor = table + nameSize + padSize;
    if cursor > data.len() as u64 { return Err(bad("Binary_Drm: truncated")); }
    let mut sections = Vec::with_capacity(count as usize);
    for i in 0..count as usize {
        let at = 24 + i * 20;
        let size = u32At(data, at);
        let skip = (u32At(data, at + 8) >> 8) as u64;
        if size > i32::MAX as u32 { return Err(bad("Binary_Drm: unknown magic")); }
        let span = skip + size as u64;
        if cursor + span > data.len() as u64 { return Err(bad("Binary_Drm: truncated")); }
        cursor += span;
        sections.push((data[at + 4], size as i32, u32At(data, at + 12), u32At(data, at + 16)));
    }
    if cursor != data.len() as u64 { return Err(bad("Binary_Drm: unknown magic")); }
    Ok(Binary_Drm { version, sections })
}

fn read21(data: &[u8]) -> io::Result<Binary_Drm> {
    if data.len() < 32 { return Err(bad("Binary_Drm: unknown magic")); }
    let version = i32At(data, 0);
    let nameSize = u32At(data, 4) as u64;
    let padSize = u32At(data, 8) as u64;
    let third = u32At(data, 12) as u64;
    let count = i32At(data, 24);
    if version != 21 || count < 1 || count > 100000 { return Err(bad("Binary_Drm: unknown magic")); }
    let table = 32u64 + (count as u64) * 20;
    if table > data.len() as u64 { return Err(bad("Binary_Drm: unknown magic")); }
    let mut cursor = table + nameSize + padSize + third;
    if cursor > data.len() as u64 { return Err(bad("Binary_Drm: truncated")); }
    let mut sections = Vec::with_capacity(count as usize);
    for i in 0..count as usize {
        let at = 32 + i * 20;
        let size = u32At(data, at);
        let skip = (u32At(data, at + 8) >> 8) as u64;
        if size > i32::MAX as u32 { return Err(bad("Binary_Drm: unknown magic")); }
        let span = skip + size as u64;
        if cursor + span > data.len() as u64 { return Err(bad("Binary_Drm: truncated")); }
        cursor += span;
        sections.push((data[at + 4], size as i32, u32At(data, at + 12), u32At(data, at + 16)));
    }
    if cursor != data.len() as u64 { return Err(bad("Binary_Drm: unknown magic")); }
    Ok(Binary_Drm { version, sections })
}

fn read22(data: &[u8]) -> io::Result<Binary_Drm> {
    if data.len() < 32 { return Err(bad("Binary_Drm: unknown magic")); }
    let version = i32At(data, 0);
    let nameSize = u32At(data, 4) as u64;
    let padSize = u32At(data, 8) as u64;
    let third = u32At(data, 12) as u64;
    let count = i32At(data, 24);
    if version != 22 || count < 0 || count > 100000 { return Err(bad("Binary_Drm: unknown magic")); }
    let table = 32u64 + (count as u64) * 20;
    if table > data.len() as u64 { return Err(bad("Binary_Drm: unknown magic")); }
    let mut cursor = table + nameSize + padSize + third;
    if cursor > data.len() as u64 { return Err(bad("Binary_Drm: truncated")); }
    let mut sections = Vec::with_capacity(count as usize);
    for i in 0..count as usize {
        let at = 32 + i * 20;
        let size = u32At(data, at);
        if size > i32::MAX as u32 { return Err(bad("Binary_Drm: unknown magic")); }
        cursor += 24;
        if cursor > data.len() as u64 { return Err(bad("Binary_Drm: truncated")); }
        sections.push((data[at + 4], size as i32, u32At(data, at + 12), u32At(data, at + 16)));
    }
    if cursor != data.len() as u64 { return Err(bad("Binary_Drm: unknown magic")); }
    Ok(Binary_Drm { version, sections })
}

// #region Binary_Drm

pub struct Binary_Drm {
    pub version: i32,
    pub sections: Vec<(u8, i32, u32, u32)>,
}

impl Binary_Drm {
    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Self::open(r, f.fileSize))
    }

    fn open(r: &mut Stream, fileSize: i64) -> io::Result<Tag> {
        let len = streamLen(r.as_mut())?;
        if len >= 4 {
            let ver = u32(r.as_mut(), "Binary_Drm")?;
            r.seek(SeekFrom::Start(0)).map_err(|_| bad("Binary_Drm: truncated"))?;
            if ver == 14 { return Self::new(r, fileSize).map(|d| Tag::Info(Arc::new(d))); }
            if ver == 19 || ver == CDRM_MAGIC {
                if fileSize < 4 || fileSize > i32::MAX as i64 { return Err(bad("Binary_Drm: unknown magic")); }
                let raw = readExact(r, fileSize as usize, "Binary_Drm")?;
                let drm = if ver == 19 { read19(&raw)? } else { read19(&unwrapCdrm(&raw)?)? };
                return Ok(Tag::Info(Arc::new(drm)));
            }
            if ver == 21 {
                if fileSize < 4 || fileSize > i32::MAX as i64 { return Err(bad("Binary_Drm: unknown magic")); }
                let raw = readExact(r, fileSize as usize, "Binary_Drm")?;
                return Ok(Tag::Info(Arc::new(read21(&raw)?)));
            }
            if ver == 22 {
                if fileSize < 4 || fileSize > i32::MAX as i64 { return Err(bad("Binary_Drm: unknown magic")); }
                let raw = readExact(r, fileSize as usize, "Binary_Drm")?;
                return Ok(Tag::Info(Arc::new(read22(&raw)?)));
            }
        }
        r.seek(SeekFrom::Start(0)).map_err(|_| bad("Binary_Drm: truncated"))?;
        let mut buf = Vec::new();
        r.read_to_end(&mut buf).map_err(|_| bad("Binary_Drm: truncated"))?;
        Ok(Tag::Bytes(buf))
    }

    pub fn new(r: &mut Stream, fileSize: i64) -> io::Result<Self> {
        if fileSize < 8 || fileSize > i32::MAX as i64 { return Err(bad("Binary_Drm: unknown magic")); }
        let version = i32At(&readExact(r, 4, "Binary_Drm")?, 0);
        let count = i32At(&readExact(r, 4, "Binary_Drm")?, 0);
        if version != 14 || count < 1 || count > 100000 || 8 + (count as i64) * 20 > fileSize { return Err(bad("Binary_Drm: unknown magic")); }
        let raw = readExact(r, count as usize * 20, "Binary_Drm")?;
        let mut sections = Vec::with_capacity(count as usize);
        let mut cursor = 8i64 + (count as i64) * 20;
        for i in 0..count as usize {
            let at = i * 20;
            let size = i32At(&raw, at);
            let kind = raw[at + 4];
            let rel = (u32At(&raw, at + 8) >> 8) as i64;
            if size < 0 || rel > 1_000_000 { return Err(bad("Binary_Drm: unknown magic")); }
            let span = rel * 8 + size as i64;
            if cursor + span > fileSize { return Err(bad("Binary_Drm: truncated")); }
            cursor += span;
            sections.push((kind, size, u32At(&raw, at + 12), u32At(&raw, at + 16)));
        }
        if cursor != fileSize { return Err(bad("Binary_Drm: unknown magic")); }
        Ok(Self { version, sections })
    }
}

impl IHaveMetaInfo for Binary_Drm {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut counts = [0u32; 256];
        for section in &self.sections { counts[section.0 as usize] += 1; }
        let mut items = vec![
            MetaInfo::new(Some(format!("Version: {}", self.version)), Tag::None, vec![], false),
            MetaInfo::new(Some(format!("Sections: {}", self.sections.len())), Tag::None, vec![], false),
        ];
        for (i, n) in counts.iter().enumerate() {
            if *n != 0 { items.push(MetaInfo::new(Some(format!("{}: {}", drmTypeName(i as u8, self.version), n)), Tag::None, vec![], false)); }
        }
        if let Some(first) = self.sections.first() {
            items.push(MetaInfo::new(Some(format!("First: {} {:08X}", drmTypeName(first.0, self.version), first.2)), Tag::None, vec![], false));
        }
        vec![MetaInfo::new(Some("Binary_Drm".into()), Tag::None, items, false)]
    }
}

// #endregion
