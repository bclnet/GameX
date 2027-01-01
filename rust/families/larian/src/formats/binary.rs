// PORT-SOURCE: Families/GameX.Larian/Formats/Binary.cs
// PORT-SHA: bc1c3a7c1de405fc
// PORT-STATUS: done
//
// LSPK versions 7, 9, 10, 13, 15, 16, and 18. The file list after version 10 is one LZ4 block.
// Uncore's Rust compression has no LZ4, so the block decoder is in this file. A solid archive
// and zstd throw NotSupportedException. A part above 0 reads that range from the sibling pak.

use std::fs::File;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::path::Path;
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use gamex_uncore::formats::compression::Compression;
use openx_vfx::vfx::{FileSystem, VfsRead};

const Signature: u32 = 0x4B50534C;

struct Head {
    version: u32,
    listAt: i64,
    listSize: u32,
    count: u32,
    dataOffset: i64,
    flags: u8,
}

struct Loc {
    part: i32,
    solid: bool,
}

pub struct Binary_Larian;

impl Binary_Larian {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Larian));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Larian {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let Some(r) = r else { return Err(bad("Binary_Larian: bad magic")); };
            if streamLen(r)? < 4 { return Err(bad("Binary_Larian: bad magic")); }
            match list(r) {
                Ok(files) => source.setFiles(Some(files)),
                Err(e) if e.to_string() == "Binary_Larian: bad magic" => {
                    if !skipPayload(source, r)? { return Err(e); }
                    source.setFiles(Some(Vec::new()));
                }
                Err(e) => return Err(e),
            }
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let held = file.tag.asAny().cloned().and_then(|a| a.downcast::<Loc>().ok());
            if held.as_ref().map(|l| l.solid).unwrap_or(false) {
                return Err(Error::new(ErrorKind::Unsupported, "NotSupportedException: Binary_Larian: solid"));
            }
            let part = held.as_ref().map(|l| l.part).unwrap_or(0);
            let packed = if part == 0 {
                let r = r.ok_or_else(|| bad("Binary_Larian: truncated"))?;
                readHere(r, file.offset, file.packedSize)?
            }
            else { readAt(source, &partPath(source.base.binPath.as_str(), part), file.offset, file.packedSize)? };
            let body = match file.compressed {
                0 => packed,
                1 => {
                    let mut cur = Cursor::new(packed);
                    cur.decompressZlib(cur.get_ref().len() as i32, 0, false)?
                }
                2 => lz4(&packed, fit(file.fileSize)? as usize)?,
                3 => return Err(Error::new(ErrorKind::Unsupported, "NotSupportedException: Binary_Larian: zstd")),
                method => return Err(Error::new(ErrorKind::Unsupported, format!("NotSupportedException: Binary_Larian: method {method}"))),
            };
            Ok(Some(Box::new(Cursor::new(body)) as Stream))
        })
    }
}

fn list(r: &mut dyn VfsRead) -> io::Result<Vec<Arc<FileSource>>> {
    let length = streamLen(r)?;
    if let Some(head) = try13(r, length)? { return rows(r, &head); }
    r.seek(SeekFrom::Start(0))?;
    let sig = readU32(r)?;
    if sig == Signature {
        let version = readU32(r)?;
        r.seek(SeekFrom::Start(4))?;
        let head = match version {
            10 => read10(r)?,
            15 => read15(r)?,
            16 | 18 => read16(r)?,
            _ => return Err(bad(format!("Binary_Larian: version {version}"))),
        };
        return rows(r, &head);
    }
    r.seek(SeekFrom::Start(0))?;
    let ver = readU32(r)?;
    if ver == 7 || ver == 9 {
        r.seek(SeekFrom::Start(0))?;
        let head = read7(r)?;
        return rows(r, &head);
    }
    Err(bad("Binary_Larian: bad magic"))
}

fn try13(r: &mut dyn VfsRead, length: u64) -> io::Result<Option<Head>> {
    if length < 8 { return Ok(None); }
    r.seek(SeekFrom::Start(length - 8))?;
    let headerSize = readI32(r)?;
    if readU32(r)? != Signature || headerSize < 32 || headerSize as u64 > length { return Ok(None); }
    let at = length - headerSize as u64;
    r.seek(SeekFrom::Start(at))?;
    if readU32(r)? != 13 { return Ok(None); }
    r.seek(SeekFrom::Start(at))?;
    Ok(Some(read13(r)?))
}

fn read7(r: &mut dyn VfsRead) -> io::Result<Head> {
    need(r, 21)?;
    let version = readU32(r)?;
    let data = readU32(r)? as i64;
    let _ = readU32(r)?;
    let listSize = readU32(r)?;
    let _ = readU8(r)?;
    let count = readU32(r)?;
    Ok(Head { version, listAt: 0, listSize, count, dataOffset: data, flags: 0 })
}

fn read10(r: &mut dyn VfsRead) -> io::Result<Head> {
    need(r, 20)?;
    let version = readU32(r)?;
    let data = readU32(r)? as i64;
    let listSize = readU32(r)?;
    let _ = readU16(r)?;
    let flags = readU8(r)?;
    let _ = readU8(r)?;
    let count = readU32(r)?;
    Ok(Head { version, listAt: 0, listSize, count, dataOffset: data, flags })
}

fn read13(r: &mut dyn VfsRead) -> io::Result<Head> {
    need(r, 32)?;
    let version = readU32(r)?;
    let listAt = readU32(r)? as i64;
    let listSize = readU32(r)?;
    let _ = readU16(r)?;
    let flags = readU8(r)?;
    let _ = readU8(r)?;
    let _ = readExact(r, 16)?;
    Ok(Head { version, listAt, listSize, count: 0, dataOffset: 0, flags })
}

fn read15(r: &mut dyn VfsRead) -> io::Result<Head> {
    need(r, 34)?;
    let version = readU32(r)?;
    let listAt = readU64(r)? as i64;
    let listSize = readU32(r)?;
    let flags = readU8(r)?;
    let _ = readU8(r)?;
    let _ = readExact(r, 16)?;
    Ok(Head { version, listAt, listSize, count: 0, dataOffset: 0, flags })
}

fn read16(r: &mut dyn VfsRead) -> io::Result<Head> {
    need(r, 36)?;
    let version = readU32(r)?;
    let listAt = readU64(r)? as i64;
    let listSize = readU32(r)?;
    let flags = readU8(r)?;
    let _ = readU8(r)?;
    let _ = readExact(r, 16)?;
    let _ = readU16(r)?;
    Ok(Head { version, listAt, listSize, count: 0, dataOffset: 0, flags })
}

fn rows(r: &mut dyn VfsRead, h: &Head) -> io::Result<Vec<Arc<FileSource>>> {
    let width = entrySize(h.version)? as i64;
    let (count, table) = if h.version <= 10 {
        let count = fit(h.count as i64)?;
        let table = readExact(r, fit(count as i64 * width)? as usize)?;
        (count, table)
    }
    else {
        if h.listAt < 0 { return Err(bad("Binary_Larian: truncated")); }
        r.seek(SeekFrom::Start(h.listAt as u64))?;
        need(r, 4)?;
        let count = readI32(r)?;
        if count < 0 { return Err(bad("Binary_Larian: truncated")); }
        let packed = if h.version > 13 {
            need(r, 4)?;
            readI32(r)?
        }
        else { fit(h.listSize as i64 - 4)? };
        if packed < 0 { return Err(bad("Binary_Larian: truncated")); }
        if count == 0 {
            let pos = r.stream_position()?;
            let len = streamLen(r)?;
            if pos > len || len - pos < packed as u64 { return Err(bad("Binary_Larian: truncated")); }
            r.seek(SeekFrom::Start(pos + packed as u64))?;
            (count, Vec::new())
        }
        else {
            let src = readExact(r, packed as usize)?;
            let size = fit(count as i64 * width)? as usize;
            (count, lz4(&src, size)?)
        }
    };
    let solid = (h.flags & 4) != 0;
    let tableLen = table.len() as u64;
    let mut br = Cursor::new(table);
    let mut files = Vec::with_capacity(count as usize);
    for i in 0..count { files.push(entry(&mut br, h, i, solid)?); }
    if br.position() != tableLen { return Err(bad("Binary_Larian: truncated")); }
    Ok(files)
}

fn entry(r: &mut dyn VfsRead, h: &Head, index: i32, solid: bool) -> io::Result<Arc<FileSource>> {
    let name = nameOf(r)?;
    let (mut offset, mut packed, mut size, part, method, crc) = if h.version <= 9 {
        let offset = readU32(r)? as i64;
        let packed = readU32(r)? as i64;
        let size = readU32(r)? as i64;
        let part = fit(readU32(r)? as i64)?;
        let method = if size > 0 { 1 } else { 0 };
        (offset, packed, size, part, method, 0u32)
    }
    else if h.version <= 13 {
        let offset = readU32(r)? as i64;
        let packed = readU32(r)? as i64;
        let size = readU32(r)? as i64;
        let part = fit(readU32(r)? as i64)?;
        let flags = readU32(r)?;
        let crc = readU32(r)?;
        (offset, packed, size, part, (flags & 0x0F) as i32, crc)
    }
    else if h.version <= 16 {
        let offset = readU64(r)? as i64;
        let packed = readU64(r)? as i64;
        let size = readU64(r)? as i64;
        let part = fit(readU32(r)? as i64)?;
        let flags = readU32(r)?;
        let crc = readU32(r)?;
        let _ = readU32(r)?;
        (offset, packed, size, part, (flags & 0x0F) as i32, crc)
    }
    else {
        let low = readU32(r)?;
        let high = readU16(r)?;
        let part = readU8(r)? as i32;
        let flags = readU8(r)?;
        let packed = readU32(r)? as i64;
        let size = readU32(r)? as i64;
        let offset = (low as i64) | ((high as i64) << 32);
        (offset, packed, size, part, (flags & 0x0F) as i32, 0)
    };
    if method == 0 { size = packed; }
    if h.version <= 10 && part == 0 { offset += h.dataOffset; }
    Ok(Arc::new(FileSource {
        id: index,
        path: name,
        offset,
        packedSize: packed,
        fileSize: size,
        compressed: method,
        hash: crc as u64,
        tag: Tag::Any(Arc::new(Loc { part, solid })),
        ..Default::default()
    }))
}

fn entrySize(version: u32) -> io::Result<i32> {
    Ok(match version {
        7 | 9 | 18 => 272,
        10 | 13 => 280,
        15 | 16 => 296,
        _ => return Err(bad(format!("Binary_Larian: version {version}"))),
    })
}

fn nameOf(r: &mut dyn VfsRead) -> io::Result<String> {
    let raw = readExact(r, 256)?;
    let n = raw.iter().position(|&b| b == 0).unwrap_or(raw.len());
    Ok(String::from_utf8_lossy(&raw[..n]).replace('\\', "/"))
}

fn lz4(src: &[u8], size: usize) -> io::Result<Vec<u8>> {
    if size == 0 { return Ok(Vec::new()); }
    let mut dst = vec![0u8; size];
    let mut ip = 0usize;
    let mut op = 0usize;
    while op < size {
        if ip >= src.len() { return Err(bad("Binary_Larian: lz4")); }
        let token = src[ip];
        ip += 1;
        let mut lit = (token >> 4) as usize;
        if lit == 15 {
            loop {
                if ip >= src.len() { return Err(bad("Binary_Larian: lz4")); }
                let s = src[ip] as usize;
                ip += 1;
                if lit > size || s > size - lit { return Err(bad("Binary_Larian: lz4")); }
                lit += s;
                if s != 255 { break; }
            }
        }
        if lit > size - op || ip + lit > src.len() { return Err(bad("Binary_Larian: lz4")); }
        dst[op..op + lit].copy_from_slice(&src[ip..ip + lit]);
        ip += lit;
        op += lit;
        if op == size { break; }
        if ip + 2 > src.len() { return Err(bad("Binary_Larian: lz4")); }
        let offset = u16::from_le_bytes([src[ip], src[ip + 1]]) as usize;
        ip += 2;
        if offset == 0 || offset > op { return Err(bad("Binary_Larian: lz4")); }
        let mut matchLen = (token & 0x0F) as usize;
        if matchLen == 15 {
            loop {
                if ip >= src.len() { return Err(bad("Binary_Larian: lz4")); }
                let s = src[ip] as usize;
                ip += 1;
                if matchLen > size || s > size - matchLen { return Err(bad("Binary_Larian: lz4")); }
                matchLen += s;
                if s != 255 { break; }
            }
        }
        matchLen += 4;
        if matchLen > size - op { return Err(bad("Binary_Larian: lz4")); }
        let mut m = op - offset;
        for _ in 0..matchLen {
            dst[op] = dst[m];
            op += 1;
            m += 1;
        }
    }
    Ok(dst)
}

fn readHere(r: &mut dyn VfsRead, offset: i64, size: i64) -> io::Result<Vec<u8>> {
    let n = fit(size)?;
    let length = streamLen(r)?;
    if offset < 0 || (offset as u64) > length || length - (offset as u64) < (n as u64) { return Err(bad("Binary_Larian: truncated")); }
    r.seek(SeekFrom::Start(offset as u64))?;
    readExact(r, n as usize)
}

fn readAt(source: &BinaryArchive, path: &str, offset: i64, size: i64) -> io::Result<Vec<u8>> {
    if Path::new(path).is_file() {
        let mut stream = File::open(path)?;
        return readHere(&mut stream, offset, size);
    }
    let Some(mut stream) = source.base.vfx.open(path) else {
        return Err(Error::new(ErrorKind::NotFound, format!("Binary_Larian: {path}")));
    };
    readHere(&mut *stream, offset, size)
}

fn partPath(path: &str, part: i32) -> String {
    let p = Path::new(path);
    let dir = p.parent().map(|d| d.to_string_lossy().into_owned()).unwrap_or_default();
    let stem = p.file_stem().map(|s| s.to_string_lossy().into_owned()).unwrap_or_default();
    let ext = match p.extension() { Some(e) => format!(".{}", e.to_string_lossy()), None => String::new() };
    let name = format!("{stem}_{part}{ext}");
    if dir.is_empty() { name } else { Path::new(&dir).join(name).to_string_lossy().into_owned() }
}

// A part payload is {stem}_{digits}.pak beside the LSPK {stem}.pak. Chromium launcher paks are version 4 or 5.
fn skipPayload(source: &BinaryArchive, r: &mut dyn VfsRead) -> io::Result<bool> {
    if numberedSibling(source, source.base.binPath.as_str()) { return Ok(true); }
    r.seek(SeekFrom::Start(0))?;
    let ver = readU32(r)?;
    Ok(chromiumPak(source.base.binPath.as_str(), ver))
}

fn numberedSibling(source: &BinaryArchive, path: &str) -> bool {
    if path.is_empty() { return false; }
    let p = Path::new(path);
    let Some(stemOs) = p.file_stem() else { return false; };
    let stem = stemOs.to_string_lossy();
    let Some(us) = stem.rfind('_') else { return false; };
    if us == 0 || us + 1 >= stem.len() { return false; }
    if !stem[us + 1..].bytes().all(|c| c.is_ascii_digit()) { return false; }
    let ext = match p.extension() { Some(e) => format!(".{}", e.to_string_lossy()), None => String::new() };
    let parentName = format!("{}{ext}", &stem[..us]);
    let parentStr = match path.rfind(['/', '\\']) {
        Some(i) => format!("{}{}{parentName}", &path[..i], &path[i..i + 1]),
        None => parentName,
    };
    source.base.vfx.fileExists(&parentStr) || Path::new(&parentStr).is_file()
}

fn chromiumPak(path: &str, ver: u32) -> bool {
    if ver != 4 && ver != 5 { return false; }
    if path.is_empty() { return false; }
    if path.to_ascii_lowercase().contains("locales") { return true; }
    let name = Path::new(path).file_name().map(|s| s.to_string_lossy().into_owned()).unwrap_or_default();
    let low = name.to_ascii_lowercase();
    if low.contains("cef") { return true; }
    if low.starts_with("chrome_") { return true; }
    low == "resources.pak" || low == "devtools_resources.pak"
}

fn need(r: &mut dyn VfsRead, n: u64) -> io::Result<()> {
    let pos = r.stream_position()?;
    let len = streamLen(r)?;
    if pos > len || len - pos < n { return Err(bad("Binary_Larian: truncated")); }
    Ok(())
}

fn readExact(r: &mut dyn VfsRead, n: usize) -> io::Result<Vec<u8>> {
    if n > i32::MAX as usize { return Err(bad("Binary_Larian: truncated")); }
    need(r, n as u64)?;
    let mut buf = vec![0u8; n];
    let mut got = 0;
    while got < n {
        let k = r.read(&mut buf[got..])?;
        if k == 0 { return Err(bad("Binary_Larian: truncated")); }
        got += k;
    }
    Ok(buf)
}

fn fit(n: i64) -> io::Result<i32> {
    if n < 0 || n > i32::MAX as i64 { return Err(bad("Binary_Larian: truncated")); }
    Ok(n as i32)
}

fn readU8(r: &mut dyn VfsRead) -> io::Result<u8> { Ok(readExact(r, 1)?[0]) }

fn readU16(r: &mut dyn VfsRead) -> io::Result<u16> {
    let b = readExact(r, 2)?;
    Ok(u16::from_le_bytes([b[0], b[1]]))
}

fn readU32(r: &mut dyn VfsRead) -> io::Result<u32> {
    let b = readExact(r, 4)?;
    Ok(u32::from_le_bytes([b[0], b[1], b[2], b[3]]))
}

fn readI32(r: &mut dyn VfsRead) -> io::Result<i32> { Ok(readU32(r)? as i32) }

fn readU64(r: &mut dyn VfsRead) -> io::Result<u64> {
    let b = readExact(r, 8)?;
    Ok(u64::from_le_bytes([b[0], b[1], b[2], b[3], b[4], b[5], b[6], b[7]]))
}

fn streamLen(r: &mut dyn VfsRead) -> io::Result<u64> {
    let pos = r.stream_position()?;
    let end = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(end)
}

fn bad(msg: impl Into<String>) -> Error { Error::new(ErrorKind::InvalidData, msg.into()) }

#[cfg(test)]
mod tests {
    use super::*;
    use std::cell::Cell;
    use std::collections::HashMap;
    use std::rc::Rc;
    use gamex::binary::{getResult, ArcBinary, BinaryState};
    use gamex::family::FamilyGame;
    use openx_vfx::vfx::{DirectoryFileSystem, FileInfo, FileSystem};

    fn archive(path: &str, vfx: gamex::binary::Vfx) -> BinaryArchive {
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some(path), Tag::None);
        BinaryArchive::new(None, state, Some(Binary_Larian::current()))
    }

    fn dir() -> gamex::binary::Vfx { Arc::new(DirectoryFileSystem::new("", None)) }

    fn filesOf(bytes: &[u8], path: &str) -> (BinaryArchive, Cursor<Vec<u8>>, Vec<Arc<FileSource>>) {
        let cursor = Cursor::new(bytes.to_vec());
        let arc = archive(path, dir());
        let mut cursor = cursor;
        getResult(Binary_Larian.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        (arc, cursor, files)
    }

    fn bodies(bytes: &[u8], path: &str) -> (Vec<Arc<FileSource>>, Vec<Vec<u8>>) {
        let (arc, mut cursor, files) = filesOf(bytes, path);
        let mut out = Vec::new();
        for file in &files {
            let mut body = getResult(Binary_Larian.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), file, &Tag::None)).unwrap().unwrap();
            let mut got = Vec::new();
            body.read_to_end(&mut got).unwrap();
            out.push(got);
        }
        (files, out)
    }

    fn putName(buf: &mut [u8], name: &str) { let b = name.as_bytes(); buf[..b.len()].copy_from_slice(b); }

    fn entry7(name: &str, offset: u32, packed: u32, size: u32, part: u32) -> Vec<u8> {
        let mut e = vec![0u8; 272];
        putName(&mut e, name);
        e[256..260].copy_from_slice(&offset.to_le_bytes());
        e[260..264].copy_from_slice(&packed.to_le_bytes());
        e[264..268].copy_from_slice(&size.to_le_bytes());
        e[268..272].copy_from_slice(&part.to_le_bytes());
        e
    }

    fn entry10(name: &str, offset: u32, packed: u32, size: u32, part: u32, flags: u32, crc: u32) -> Vec<u8> {
        let mut e = vec![0u8; 280];
        putName(&mut e, name);
        for (i, v) in [offset, packed, size, part, flags, crc].iter().enumerate() {
            e[256 + i * 4..260 + i * 4].copy_from_slice(&v.to_le_bytes());
        }
        e
    }

    fn entry15(name: &str, offset: u64, packed: u64, size: u64, part: u32, flags: u32) -> Vec<u8> {
        let mut e = vec![0u8; 296];
        putName(&mut e, name);
        e[256..264].copy_from_slice(&offset.to_le_bytes());
        e[264..272].copy_from_slice(&packed.to_le_bytes());
        e[272..280].copy_from_slice(&size.to_le_bytes());
        e[280..284].copy_from_slice(&part.to_le_bytes());
        e[284..288].copy_from_slice(&flags.to_le_bytes());
        e
    }

    fn entry18(name: &str, offset: u64, packed: u32, size: u32, part: u8, flags: u8) -> Vec<u8> {
        let mut e = vec![0u8; 272];
        putName(&mut e, name);
        e[256..260].copy_from_slice(&(offset as u32).to_le_bytes());
        e[260..262].copy_from_slice(&((offset >> 32) as u16).to_le_bytes());
        e[262] = part;
        e[263] = flags;
        e[264..268].copy_from_slice(&packed.to_le_bytes());
        e[268..272].copy_from_slice(&size.to_le_bytes());
        e
    }

    fn pak7(entries: &[Vec<u8>], payload: &[u8], dataOffset: u32) -> Vec<u8> {
        let mut o = Vec::new();
        o.extend_from_slice(&7u32.to_le_bytes());
        o.extend_from_slice(&dataOffset.to_le_bytes());
        o.extend_from_slice(&1u32.to_le_bytes());
        o.extend_from_slice(&(entries.iter().map(|e| e.len()).sum::<usize>() as u32).to_le_bytes());
        o.push(1);
        o.extend_from_slice(&(entries.len() as u32).to_le_bytes());
        for e in entries { o.extend_from_slice(e); }
        while o.len() < dataOffset as usize { o.push(0); }
        o.extend_from_slice(payload);
        o
    }

    fn pak10(entries: &[Vec<u8>], payload: &[u8], dataOffset: u32, flags: u8) -> Vec<u8> {
        let mut o = Vec::new();
        o.extend_from_slice(&Signature.to_le_bytes());
        o.extend_from_slice(&10u32.to_le_bytes());
        o.extend_from_slice(&dataOffset.to_le_bytes());
        o.extend_from_slice(&(entries.iter().map(|e| e.len()).sum::<usize>() as u32).to_le_bytes());
        o.extend_from_slice(&1u16.to_le_bytes());
        o.push(flags);
        o.push(0);
        o.extend_from_slice(&(entries.len() as u32).to_le_bytes());
        for e in entries { o.extend_from_slice(e); }
        while o.len() < dataOffset as usize { o.push(0); }
        o.extend_from_slice(payload);
        o
    }

    fn pak13(count: i32, table: &[u8], payload: &[u8], flags: u8) -> Vec<u8> {
        let lz = lz4Literals(table);
        let mut o = payload.to_vec();
        let listAt = o.len() as u32;
        o.extend_from_slice(&count.to_le_bytes());
        o.extend_from_slice(&lz);
        let listSize = (4 + lz.len()) as u32;
        o.extend_from_slice(&13u32.to_le_bytes());
        o.extend_from_slice(&listAt.to_le_bytes());
        o.extend_from_slice(&listSize.to_le_bytes());
        o.extend_from_slice(&1u16.to_le_bytes());
        o.push(flags);
        o.push(0);
        o.extend_from_slice(&[0u8; 16]);
        o.extend_from_slice(&40u32.to_le_bytes());
        o.extend_from_slice(&Signature.to_le_bytes());
        o
    }

    fn pak15(version: u32, table: &[u8], payload: &[u8], dataAt: u64) -> Vec<u8> {
        let lz = lz4Literals(table);
        let mut o = Vec::new();
        o.extend_from_slice(&Signature.to_le_bytes());
        let headerAt = o.len();
        o.extend_from_slice(&version.to_le_bytes());
        o.extend_from_slice(&0u64.to_le_bytes());
        o.extend_from_slice(&0u32.to_le_bytes());
        o.push(0);
        o.push(0);
        o.extend_from_slice(&[0u8; 16]);
        if version != 15 { o.extend_from_slice(&1u16.to_le_bytes()); }
        o.extend_from_slice(payload);
        let listAt = o.len() as u64;
        o.extend_from_slice(&1i32.to_le_bytes());
        o.extend_from_slice(&(lz.len() as i32).to_le_bytes());
        o.extend_from_slice(&lz);
        let at = headerAt + 4;
        o[at..at + 8].copy_from_slice(&listAt.to_le_bytes());
        o[at + 8..at + 12].copy_from_slice(&((8 + lz.len()) as u32).to_le_bytes());
        let _ = dataAt;
        o
    }

    fn lz4Literals(data: &[u8]) -> Vec<u8> {
        let n = data.len();
        let mut o = Vec::new();
        o.push((n.min(15) as u8) << 4);
        if n >= 15 {
            let mut remain = n - 15;
            while remain >= 255 { o.push(255); remain -= 255; }
            o.push(remain as u8);
        }
        o.extend_from_slice(data);
        o
    }

    fn adler32(data: &[u8]) -> u32 {
        let mut a = 1u32;
        let mut b = 0u32;
        for &c in data { a = (a + c as u32) % 65521; b = (b + a) % 65521; }
        (b << 16) | a
    }

    fn zlibStored(data: &[u8]) -> Vec<u8> {
        let n = data.len() as u16;
        let mut o = vec![0x78, 0x01, 0x01];
        o.extend_from_slice(&n.to_le_bytes());
        o.extend_from_slice(&(!n).to_le_bytes());
        o.extend_from_slice(data);
        o.extend_from_slice(&adler32(data).to_be_bytes());
        o
    }

    struct Probe { inner: Cursor<Vec<u8>>, hit: Rc<Cell<bool>>, end: u64 }
    impl Read for Probe {
        fn read(&mut self, buf: &mut [u8]) -> io::Result<usize> {
            let pos = self.inner.stream_position()?;
            if pos < self.end { self.hit.set(true); }
            self.inner.read(buf)
        }
    }
    impl Seek for Probe { fn seek(&mut self, pos: SeekFrom) -> io::Result<u64> { self.inner.seek(pos) } }

    struct MemFs { files: HashMap<String, Vec<u8>> }
    impl FileSystem for MemFs {
        fn glob(&self, _path: &str, _searchPattern: &str) -> Vec<String> { Vec::new() }
        fn fileExists(&self, path: &str) -> bool { self.files.contains_key(path) }
        fn fileInfo(&self, path: &str) -> Option<FileInfo> {
            self.files.get(path).map(|b| FileInfo { path: path.to_string(), length: b.len() as u64 })
        }
        fn open(&self, path: &str) -> Option<Box<dyn VfsRead + '_>> {
            Some(Box::new(Cursor::new(self.files.get(path)?.clone())))
        }
    }

    #[test]
    fn lz4BlockDecodesLiteralsAndMatches() {
        let mut src = vec![0xF0, 5];
        src.extend(1u8..=20);
        assert_eq!(super::lz4(&src, 20).unwrap(), (1u8..=20).collect::<Vec<u8>>());
        let mut src = vec![0x60];
        src.extend(b"abcdef");
        src.extend_from_slice(&6u16.to_le_bytes());
        assert_eq!(super::lz4(&src, 10).unwrap(), b"abcdefabcd");
        assert_eq!(super::lz4(&[0x10, b'a', 1, 0], 5).unwrap(), b"aaaaa");
        assert!(super::lz4(&[0x10], 5).is_err());
    }

    #[test]
    fn version7AddsDataOffsetAndInflatesZlib() {
        let plain = b"plain";
        let zipped = zlibStored(b"hello");
        let e0 = entry7("a\\b.txt", 0, plain.len() as u32, 0, 0);
        let e1 = entry7("c.txt", plain.len() as u32, zipped.len() as u32, 5, 0);
        let dataOffset = (21 + e0.len() + e1.len()) as u32;
        let mut payload = plain.to_vec();
        payload.extend_from_slice(&zipped);
        let pak = pak7(&[e0, e1], &payload, dataOffset);
        let (files, got) = bodies(&pak, "game.pak");
        assert_eq!(files.len(), 2);
        assert_eq!(files[0].path, "a/b.txt");
        assert_eq!(files[0].offset, dataOffset as i64);
        assert_eq!(files[0].compressed, 0);
        assert_eq!(files[0].fileSize, plain.len() as i64);
        assert_eq!(got[0], plain);
        assert_eq!(files[1].compressed, 1);
        assert_eq!(files[1].offset, dataOffset as i64 + plain.len() as i64);
        assert_eq!(got[1], b"hello");
    }

    #[test]
    fn version10ListsASolidArchiveAndDoesNotReadIt() {
        let e = entry10("n.txt", 0, 3, 0, 0, 0, 7);
        let dataOffset = (24 + e.len()) as u32;
        let pak = pak10(&[e], b"xyz", dataOffset, 4);
        let (arc, mut cursor, files) = filesOf(&pak, "game.pak");
        assert_eq!(files.len(), 1);
        assert_eq!(files[0].hash, 7);
        assert_eq!(files[0].offset, dataOffset as i64);
        let err = mustErr(getResult(Binary_Larian.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)));
        assert_eq!(err.kind(), ErrorKind::Unsupported);
        assert_eq!(err.to_string(), "NotSupportedException: Binary_Larian: solid");
    }

    #[test]
    fn version13ReadsTheLz4ListWithoutThePayload() {
        let payload = vec![0xABu8; 64];
        let e = entry10("mods/note.txt", 0, payload.len() as u32, 0, 0, 0, 0);
        let pak = pak13(1, &e, &payload, 0);
        let hit = Rc::new(Cell::new(false));
        let mut probe = Probe { inner: Cursor::new(pak.clone()), hit: hit.clone(), end: payload.len() as u64 };
        let arc = archive("m.pak", dir());
        getResult(Binary_Larian.read(&arc, Some(&mut probe as &mut dyn VfsRead), &Tag::None)).unwrap();
        assert!(!hit.get());
        let (files, got) = bodies(&pak, "m.pak");
        assert_eq!(files[0].path, "mods/note.txt");
        assert_eq!(files[0].offset, 0);
        assert_eq!(got[0], payload);
    }

    #[test]
    fn version15And16And18ReadAbsoluteEntries() {
        let payload = b"wide";
        let e = entry15("wide.txt", 40, payload.len() as u64, 0, 0, 0);
        let pak = pak15(16, &e, payload, 40);
        let (files, got) = bodies(&pak, "v16.pak");
        assert_eq!(files[0].path, "wide.txt");
        assert_eq!(files[0].offset, 40);
        assert_eq!(got[0], payload);

        let e = entry15("early.txt", 38, payload.len() as u64, 0, 0, 0);
        let pak = pak15(15, &e, payload, 38);
        let (files, got) = bodies(&pak, "v15.pak");
        assert_eq!(files[0].offset, 38);
        assert_eq!(got[0], payload);

        let block = [0x10u8, b'a', 1, 0];
        let e = entry18("run.txt", 40, block.len() as u32, 5, 0, 2);
        let pak = pak15(18, &e, &block, 40);
        let (files, got) = bodies(&pak, "v18.pak");
        assert_eq!(files[0].compressed, 2);
        assert_eq!(files[0].fileSize, 5);
        assert_eq!(got[0], b"aaaaa");
    }

    #[test]
    fn partOneReadsTheSiblingRange() {
        let e = entry10("p.txt", 0, 4, 0, 1, 0, 0);
        let pak = pak10(&[e], b"", (24 + 280) as u32, 0);
        let vfx = Arc::new(MemFs { files: HashMap::from([("game_1.pak".into(), b"side".to_vec())]) });
        let mut cursor = Cursor::new(pak);
        let arc = archive("game.pak", vfx);
        getResult(Binary_Larian.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files[0].offset, 0);
        let mut body = getResult(Binary_Larian.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
        let mut got = Vec::new();
        body.read_to_end(&mut got).unwrap();
        assert_eq!(got, b"side");
        assert!(partPath("game.pak", 1).ends_with("game_1.pak"));
        assert!(partPath("a/game.pak", 2).ends_with("game_2.pak"));
    }

    #[test]
    fn zstdAndUnknownMethodAreListedThenRejected() {
        let e = entry10("z.txt", 0, 4, 4, 0, 3, 0);
        let pak = pak10(&[e], b"zzzz", (24 + 280) as u32, 0);
        let (arc, mut cursor, files) = filesOf(&pak, "z.pak");
        assert_eq!(files[0].compressed, 3);
        let err = mustErr(getResult(Binary_Larian.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)));
        assert_eq!(err.to_string(), "NotSupportedException: Binary_Larian: zstd");
        let e = entry10("q.txt", 0, 4, 4, 0, 4, 0);
        let pak = pak10(&[e], b"qqqq", (24 + 280) as u32, 0);
        let (arc, mut cursor, files) = filesOf(&pak, "q.pak");
        let err = mustErr(getResult(Binary_Larian.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)));
        assert_eq!(err.to_string(), "NotSupportedException: Binary_Larian: method 4");
    }

    #[test]
    fn badMagicUnknownVersionAndAShortHeaderThrow() {
        let err = filesErr(&[1, 2, 3, 4]);
        assert_eq!(err.to_string(), "Binary_Larian: bad magic");
        let mut fake = vec![0u8; 48];
        fake[40..44].copy_from_slice(&40u32.to_le_bytes());
        fake[44..48].copy_from_slice(&Signature.to_le_bytes());
        assert_eq!(filesErr(&fake).to_string(), "Binary_Larian: bad magic");
        let mut unknown = Vec::new();
        unknown.extend_from_slice(&Signature.to_le_bytes());
        unknown.extend_from_slice(&11u32.to_le_bytes());
        assert_eq!(filesErr(&unknown).to_string(), "Binary_Larian: version 11");
        let mut short = Vec::new();
        short.extend_from_slice(&Signature.to_le_bytes());
        short.extend_from_slice(&10u32.to_le_bytes());
        assert_eq!(filesErr(&short).to_string(), "Binary_Larian: truncated");
        let (files, _) = bodies(&pak10(&[], b"", 24, 0), "empty.pak");
        assert!(files.is_empty());
        let chrome = [5u8, 0, 0, 0, 1, 0, 0, 0];
        let (_, _, files) = filesOf(&chrome, "locales/af.pak");
        assert!(files.is_empty());
        let (_, _, files) = filesOf(&chrome, "cef.pak");
        assert!(files.is_empty());
        assert_eq!(filesErr(&chrome).to_string(), "Binary_Larian: bad magic");
    }

    fn mustErr<T>(r: Result<T, Error>) -> Error { match r { Err(e) => e, Ok(_) => panic!("expected error") } }

    fn filesErr(bytes: &[u8]) -> Error {
        let mut cursor = Cursor::new(bytes.to_vec());
        let arc = archive("bad.pak", dir());
        getResult(Binary_Larian.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err()
    }
}
