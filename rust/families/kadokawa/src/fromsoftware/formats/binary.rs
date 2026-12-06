// PORT-SOURCE: Families/GameX.Kadokawa/FromSoftware/Formats/Binary.cs
// PORT-SHA: d0f0f80067c12827
// PORT-STATUS: done
//
// Binary_FromSoftware lists DCX (DFLT zlib, EDGE chunked deflate), DCP, BND4, BHF4, and plaintext BHD5.
// KRAK and ZSTD read the declared payload, then take the DllNotFound path: Oodle and ZstdNet are not linked,
// so the result is NotSupportedException("Oodle") or NotSupportedException("ZSTD"). The hash table is not parsed.
// A file body is one seek plus that range. A sibling .bdt is not loaded whole.
// ReadJis uses formats/cp932.bin for bytes at or above 0x80.

#[path = "cp932.rs"]
mod cp932;

use std::fs::File;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::path::Path;
use std::sync::{Arc, LazyLock};
use aes::Aes128;
use aes::cipher::{BlockDecrypt, KeyInit, generic_array::GenericArray};
use flate2::read::DeflateDecoder;
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use gamex_uncore::formats::compression::Compression;
use openx_poly::io::reader::BinaryReaderExt;
use openx_vfx::vfx::VfsRead;

// #region Binary_FromSoftware

#[derive(Clone, Copy, PartialEq, Eq)]
struct Format(u8);

impl Format {
    const None: Self = Self(0);
    const BigEndian: Self = Self(0x01);
    const IDs: Self = Self(0x02);
    const Names1: Self = Self(0x04);
    const Names2: Self = Self(0x08);
    const LongOffsets: Self = Self(0x10);
    const Compression: Self = Self(0x20);

    fn has(self, flag: Self) -> bool { self.0 & flag.0 != 0 }
}

#[derive(Clone, Copy, PartialEq, Eq)]
enum BhdGame { None, Ds1, Ds2, Ds3, Er }

struct Loc {
    path: Option<String>,
    key: Option<Vec<u8>>,
    ranges: Option<Vec<i64>>,
}

pub struct Binary_FromSoftware;

impl Binary_FromSoftware {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_FromSoftware));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_FromSoftware {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let Some(r) = r else { return Err(bad("Binary_FromSoftware: bad magic")); };
            if streamLen(r)? < 4 { return Err(bad("Binary_FromSoftware: bad magic")); }
            r.seek(SeekFrom::Start(0))?;
            let magic = asciiN(r, 4)?;
            if magic == "DCX\0" || magic == "DCP\0" {
                let image = unwrap(r)?;
                setTag(source, Tag::Bytes(image.clone()));
                readContainer(source, &mut Cursor::new(image))?;
            }
            else {
                r.seek(SeekFrom::Start(0))?;
                readContainer(source, r)?;
            }
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let loc = file.tag.asAny().cloned().and_then(|a| a.downcast::<Loc>().ok());
            let mut packed = if let Some(path) = loc.as_ref().and_then(|l| l.path.clone()) {
                readAt(source, &path, file.offset, file.packedSize)?
            }
            else {
                let image = {
                    let guard = source.base.tag.lock().unwrap_or_else(|p| p.into_inner());
                    if let Tag::Bytes(buf) = &*guard { Some(slice(buf, file.offset, file.packedSize)?) } else { None }
                };
                if let Some(image) = image { image }
                else {
                    let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
                    readRange(r, file.offset, file.packedSize)?
                }
            };
            if loc.as_ref().and_then(|l| l.key.as_ref()).is_some() { decrypt(&mut packed, loc.as_ref().unwrap())?; }
            if file.compressed != 0 { packed = unwrap(&mut Cursor::new(packed))?; }
            else if file.fileSize >= 0 && file.fileSize < packed.len() as i64 { packed = slice(&packed, 0, file.fileSize)?; }
            Ok(Some(Box::new(Cursor::new(packed)) as Stream))
        })
    }
}

fn readContainer(source: &BinaryArchive, r: &mut dyn VfsRead) -> io::Result<()> {
    r.seek(SeekFrom::Start(0))?;
    let magic = asciiN(r, 4)?;
    if magic == "BND4" { readBnd4(source, r, false) }
    else if magic == "BHF4" { readBnd4(source, r, true) }
    else if magic == "BHD5" { readBhd5(source, r) }
    else { Err(bad(format!("Binary_FromSoftware: bad magic {}", magic.trim_end_matches('\0')))) }
}

fn readBnd4(source: &BinaryArchive, r: &mut dyn VfsRead, bhf: bool) -> io::Result<()> {
    r.seek(SeekFrom::Start(4))?;
    let _ = byte(r)?;
    let _ = byte(r)?;
    if byte(r)? != 0 || byte(r)? != 0 || byte(r)? != 0 { return Err(bad("Binary_FromSoftware: bad magic")); }
    let big = byte(r)? != 0;
    let bitBig = byte(r)? == 0;
    if byte(r)? != 0 { return Err(bad("Binary_FromSoftware: bad magic")); }
    let count = r.readInt32X(big).map_err(endOf)?;
    if r.readInt64X(big).map_err(endOf)? != 0x40 { return Err(bad("Binary_FromSoftware: bad magic")); }
    let _ = readSome(r, 8)?;
    let headerSize = r.readInt64X(big).map_err(endOf)?;
    let headersEnd = r.readInt64X(big).map_err(endOf)?;
    if bhf && headersEnd != 0 { return Err(bad("Binary_FromSoftware: bad magic")); }
    let unicode = byte(r)? != 0;
    let format = readFormat(byte(r)?, bitBig);
    let extended = byte(r)?;
    if byte(r)? != 0 { return Err(bad("Binary_FromSoftware: bad magic")); }
    if bhf { if extended != 0 && extended != 4 { return Err(bad("Binary_FromSoftware: bad magic")); } }
    else if extended != 0 && extended != 1 && extended != 4 && extended != 0x80 { return Err(bad("Binary_FromSoftware: bad magic")); }
    if r.readInt32X(big).map_err(endOf)? != 0 { return Err(bad("Binary_FromSoftware: bad magic")); }
    let hash = r.readInt64X(big).map_err(endOf)?;
    if extended != 4 && hash != 0 { return Err(bad("Binary_FromSoftware: bad magic")); }
    let expect = headerSizeOf(format);
    if headerSize != expect { return Err(bad(format!("Binary_FromSoftware: header 0x{headerSize:X} expected 0x{expect:X}"))); }
    if r.stream_position()? != 0x40 { return Err(bad("Binary_FromSoftware: bad magic")); }
    let bdt = if bhf { Some(requireBdt(source)?) } else { None };
    if count < 0 { return Err(bad("Binary_FromSoftware: bad magic")); }
    let mut files = Vec::with_capacity(count as usize);
    for i in 0..count { files.push(readBnd4File(r, big, bitBig, unicode, format, i, bdt.as_deref())?); }
    source.setFiles(Some(files));
    Ok(())
}

fn readBnd4File(r: &mut dyn VfsRead, big: bool, bitBig: bool, unicode: bool, format: Format, index: i32, bdt: Option<&str>) -> io::Result<Arc<FileSource>> {
    let flags = readFlags(byte(r)?, bitBig);
    if byte(r)? != 0 || byte(r)? != 0 || byte(r)? != 0 { return Err(bad("Binary_FromSoftware: bad magic")); }
    if r.readInt32X(big).map_err(endOf)? != -1 { return Err(bad("Binary_FromSoftware: bad magic")); }
    let packed = r.readInt64X(big).map_err(endOf)?;
    let mut size = packed;
    if format.has(Format::Compression) { size = r.readInt64X(big).map_err(endOf)?; }
    let offset = if format.has(Format::LongOffsets) { r.readInt64X(big).map_err(endOf)? } else { r.readUInt32X(big).map_err(endOf)? as i64 };
    let mut id = -1i32;
    if format.has(Format::IDs) { id = r.readInt32X(big).map_err(endOf)?; }
    let mut name = None;
    if format.has(Format::Names1) || format.has(Format::Names2) {
        let nameAt = r.readUInt32X(big).map_err(endOf)?;
        let save = r.stream_position()?;
        r.seek(SeekFrom::Start(nameAt as u64))?;
        name = Some(if unicode { readUtf16(r, big)? } else { readJis(r)? });
        r.seek(SeekFrom::Start(save))?;
    }
    if format == Format::Names1 {
        id = r.readInt32X(big).map_err(endOf)?;
        if r.readInt32X(big).map_err(endOf)? != 0 { return Err(bad("Binary_FromSoftware: bad magic")); }
    }
    let compressed = (flags & 1) != 0;
    let name = match name { Some(s) if !s.is_empty() => s, _ => format!("{index:04}") };
    Ok(Arc::new(FileSource {
        id,
        path: name.replace('\\', "/"),
        offset,
        packedSize: packed,
        fileSize: if size < 0 { packed } else { size },
        compressed: if compressed { 1 } else { 0 },
        flags,
        tag: match bdt {
            Some(path) => Tag::Any(Arc::new(Loc { path: Some(path.to_string()), key: None, ranges: None })),
            None => Tag::None,
        },
        ..Default::default()
    }))
}

fn readBhd5(source: &BinaryArchive, r: &mut dyn VfsRead) -> io::Result<()> {
    r.seek(SeekFrom::Start(4))?;
    let endian = r.readSByte().map_err(endOf)?;
    if endian != 0 && endian != -1 { return Err(bad("Binary_FromSoftware: bad magic")); }
    let big = endian == 0;
    let _ = byte(r)?;
    if byte(r)? != 0 || byte(r)? != 0 { return Err(bad("Binary_FromSoftware: bad magic")); }
    if r.readInt32X(big).map_err(endOf)? != 1 { return Err(bad("Binary_FromSoftware: bad magic")); }
    let _ = r.readInt32X(big).map_err(endOf)?;
    let bucketCount = r.readInt32X(big).map_err(endOf)?;
    let bucketsAt = r.readInt32X(big).map_err(endOf)?;
    if bucketCount < 0 || bucketsAt < 0 { return Err(bad("Binary_FromSoftware: bad magic")); }
    let mut game = gameOf(&source.base.game.id);
    if bucketsAt == 0x18 { game = BhdGame::Ds1; }
    else if game != BhdGame::Ds2 && game != BhdGame::Ds3 && game != BhdGame::Er { return Err(bad("Binary_FromSoftware: BHD5")); }
    let bdt = requireBdt(source)?;
    r.seek(SeekFrom::Start(bucketsAt as u64))?;
    let mut buckets = Vec::with_capacity(bucketCount as usize);
    for _ in 0..bucketCount {
        let n = r.readInt32X(big).map_err(endOf)?;
        let at = r.readInt32X(big).map_err(endOf)?;
        if n < 0 || at < 0 { return Err(bad("Binary_FromSoftware: bad magic")); }
        buckets.push((n, at));
    }
    let mut files = Vec::new();
    for bucket in buckets {
        r.seek(SeekFrom::Start(bucket.1 as u64))?;
        for _ in 0..bucket.0 { files.push(readBhd5File(r, big, game, &bdt)?); }
    }
    source.setFiles(Some(files));
    Ok(())
}

fn readBhd5File(r: &mut dyn VfsRead, big: bool, game: BhdGame, bdt: &str) -> io::Result<Arc<FileSource>> {
    let hash;
    let padded;
    let size;
    let offset;
    let mut aesAt = 0i64;
    if game == BhdGame::Er {
        hash = r.readUInt64X(big).map_err(endOf)?;
        padded = r.readInt32X(big).map_err(endOf)?;
        size = r.readInt32X(big).map_err(endOf)? as i64;
        offset = r.readInt64X(big).map_err(endOf)?;
        let _shaAt = r.readInt64X(big).map_err(endOf)?;
        aesAt = r.readInt64X(big).map_err(endOf)?;
    }
    else {
        hash = r.readUInt32X(big).map_err(endOf)? as u64;
        padded = r.readInt32X(big).map_err(endOf)?;
        offset = r.readInt64X(big).map_err(endOf)?;
        if game != BhdGame::Ds1 {
            let _shaAt = r.readInt64X(big).map_err(endOf)?;
            aesAt = r.readInt64X(big).map_err(endOf)?;
        }
        size = if game == BhdGame::Ds3 { r.readInt64X(big).map_err(endOf)? } else { padded as i64 };
    }
    let mut loc = Loc { path: Some(bdt.to_string()), key: None, ranges: None };
    if aesAt != 0 {
        let save = r.stream_position()?;
        r.seek(SeekFrom::Start(aesAt as u64))?;
        let key = readSome(r, 16)?;
        let n = r.readInt32X(big).map_err(endOf)?;
        if key.len() != 16 || n < 0 { return Err(bad("Binary_FromSoftware: aes")); }
        let mut ranges = Vec::with_capacity((n as usize) * 2);
        for _ in 0..n {
            ranges.push(r.readInt64X(big).map_err(endOf)?);
            ranges.push(r.readInt64X(big).map_err(endOf)?);
        }
        r.seek(SeekFrom::Start(save))?;
        loc.key = Some(key);
        loc.ranges = Some(ranges);
    }
    let wide = game == BhdGame::Er;
    Ok(Arc::new(FileSource {
        path: if wide { format!("{hash:016x}") } else { format!("{hash:08x}") },
        offset,
        packedSize: padded as i64,
        fileSize: if size < 0 { padded as i64 } else { size },
        hash,
        tag: Tag::Any(Arc::new(loc)),
        ..Default::default()
    }))
}

fn gameOf(id: &str) -> BhdGame {
    match id {
        "DS" => BhdGame::Ds1,
        "DS2" | "DS2:S" => BhdGame::Ds2,
        "DS3" | "BB" | "Sekiro" => BhdGame::Ds3,
        "ER" | "ER:NR" | "AC6" => BhdGame::Er,
        _ => BhdGame::None,
    }
}

fn requireBdt(source: &BinaryArchive) -> io::Result<String> {
    let path = bdtOf(&source.base.binPath);
    if let Some(path) = &path {
        if Path::new(path).is_file() || source.base.vfx.fileExists(path) { return Ok(path.clone()); }
    }
    Err(Error::new(ErrorKind::NotFound, format!("Binary_FromSoftware: {}", path.unwrap_or_else(|| "bdt".to_string()))))
}

fn bdtOf(path: &str) -> Option<String> {
    if path.is_empty() { return None; }
    let mut p = path.to_string();
    if p.len() >= 4 && p[p.len() - 4..].eq_ignore_ascii_case(".dcx") { p.truncate(p.len() - 4); }
    Some(changeExtension(&p, ".bdt"))
}

fn changeExtension(path: &str, ext: &str) -> String {
    let sep = path.rfind(['/', '\\']).map(|i| i + 1).unwrap_or(0);
    let name = &path[sep..];
    let stem = match name.rfind('.') { Some(dot) => &name[..dot], None => name };
    format!("{}{stem}{ext}", &path[..sep])
}

fn unwrap(r: &mut dyn VfsRead) -> io::Result<Vec<u8>> {
    r.seek(SeekFrom::Start(0))?;
    let magic = asciiN(r, 4)?;
    if magic == "DCP\0" {
        let format = asciiN(r, 4)?;
        if format == "DFLT" { return dfltDcp(r); }
        if format == "EDGE" { return edgeDcp(r); }
        return Err(Error::new(ErrorKind::Unsupported, format));
    }
    if magic != "DCX\0" { return Err(bad("Binary_FromSoftware: bad magic")); }
    r.seek(SeekFrom::Start(0x28))?;
    let method = asciiN(r, 4)?;
    if method == "DFLT" { return dfltDcx(r); }
    if method == "KRAK" { return krak(r); }
    if method == "ZSTD" { return zstd(r); }
    if method == "EDGE" { return edgeDcx(r); }
    Err(Error::new(ErrorKind::Unsupported, method))
}

fn dfltDcx(r: &mut dyn VfsRead) -> io::Result<Vec<u8>> {
    need(r, 0, "DCX\0")?;
    need(r, 0x18, "DCS\0")?;
    let size = be(r, 0x1C)?;
    let raw = be(r, 0x20)?;
    need(r, 0x24, "DCP\0")?;
    need(r, 0x28, "DFLT")?;
    need(r, 0x44, "DCA\0")?;
    if size < 0 || raw < 0 { return Err(bad("Binary_FromSoftware: DCX")); }
    r.seek(SeekFrom::Start(0x4C))?;
    let got = zlibAt(r, raw, size)?;
    if got.len() != size as usize { return Err(bad(format!("Binary_FromSoftware: zlib {}", got.len()))); }
    Ok(got)
}

fn krak(r: &mut dyn VfsRead) -> io::Result<Vec<u8>> {
    let (_size, _data) = dcxCompressed(r, "KRAK")?;
    Err(Error::new(ErrorKind::Unsupported, "Oodle"))
}

fn zstd(r: &mut dyn VfsRead) -> io::Result<Vec<u8>> {
    let (_size, _data) = dcxCompressed(r, "ZSTD")?;
    Err(Error::new(ErrorKind::Unsupported, "ZSTD"))
}

fn dcxCompressed(r: &mut dyn VfsRead, method: &str) -> io::Result<(i32, Vec<u8>)> {
    need(r, 0, "DCX\0")?;
    need(r, 0x18, "DCS\0")?;
    let size = be(r, 0x1C)?;
    let raw = be(r, 0x20)?;
    need(r, 0x24, "DCP\0")?;
    need(r, 0x28, method)?;
    need(r, 0x44, "DCA\0")?;
    if size < 0 || raw < 0 { return Err(bad("Binary_FromSoftware: DCX")); }
    r.seek(SeekFrom::Start(0x4C))?;
    let data = readSome(r, raw as usize)?;
    if data.len() != raw as usize { return Err(bad("Binary_FromSoftware: truncated")); }
    Ok((size, data))
}

fn dfltDcp(r: &mut dyn VfsRead) -> io::Result<Vec<u8>> {
    need(r, 0, "DCP\0")?;
    need(r, 4, "DFLT")?;
    need(r, 32, "DCS\0")?;
    let size = be(r, 36)?;
    let raw = be(r, 40)?;
    if size < 0 || raw < 0 { return Err(bad("Binary_FromSoftware: DCX")); }
    r.seek(SeekFrom::Start(44))?;
    let got = zlibAt(r, raw, size)?;
    if got.len() != size as usize { return Err(bad(format!("Binary_FromSoftware: zlib {}", got.len()))); }
    Ok(got)
}

fn edgeDcx(r: &mut dyn VfsRead) -> io::Result<Vec<u8>> {
    r.seek(SeekFrom::Start(0))?;
    needHere(r, "DCX\0")?;
    if r.readInt32E().map_err(endOf)? != 0x10000 || r.readInt32E().map_err(endOf)? != 0x18 || r.readInt32E().map_err(endOf)? != 0x24 || r.readInt32E().map_err(endOf)? != 0x24 { return Err(bad("Binary_FromSoftware: EDGE")); }
    let unk14 = r.readInt32E().map_err(endOf)?;
    needHere(r, "DCS\0")?;
    let size = r.readInt32E().map_err(endOf)?;
    let _ = r.readInt32E().map_err(endOf)?;
    needHere(r, "DCP\0")?;
    needHere(r, "EDGE")?;
    if r.readInt32E().map_err(endOf)? != 0x20 || byte(r)? != 9 || byte(r)? != 0 || byte(r)? != 0 || byte(r)? != 0 { return Err(bad("Binary_FromSoftware: EDGE")); }
    if r.readInt32E().map_err(endOf)? != 0x10000 || r.readInt32E().map_err(endOf)? != 0 || r.readInt32E().map_err(endOf)? != 0 || r.readInt32E().map_err(endOf)? != 0x00100100 { return Err(bad("Binary_FromSoftware: EDGE")); }
    let dcaStart = r.stream_position()? as i64;
    needHere(r, "DCA\0")?;
    let dcaSize = r.readInt32E().map_err(endOf)?;
    needHere(r, "EgdT")?;
    if r.readInt32E().map_err(endOf)? != 0x00010100 || r.readInt32E().map_err(endOf)? != 0x24 || r.readInt32E().map_err(endOf)? != 0x10 || r.readInt32E().map_err(endOf)? != 0x10000 { return Err(bad("Binary_FromSoftware: EDGE")); }
    let trailing = r.readInt32E().map_err(endOf)?;
    let expect = size % 0x10000;
    if size < 0 || (trailing != expect && trailing != 0x10000) { return Err(bad("Binary_FromSoftware: EDGE")); }
    let egdtSize = r.readInt32E().map_err(endOf)?;
    let chunkCount = r.readInt32E().map_err(endOf)?;
    if r.readInt32E().map_err(endOf)? != 0x100000 || chunkCount < 0 { return Err(bad("Binary_FromSoftware: EDGE")); }
    if unk14 != 0x50 + chunkCount * 0x10 || egdtSize != 0x24 + chunkCount * 0x10 { return Err(bad("Binary_FromSoftware: EDGE")); }
    let chunks = readChunks(r, chunkCount)?;
    inflateChunks(r, &chunks, dcaStart + dcaSize as i64, size)
}

fn edgeDcp(r: &mut dyn VfsRead) -> io::Result<Vec<u8>> {
    r.seek(SeekFrom::Start(0))?;
    needHere(r, "DCP\0")?;
    needHere(r, "EDGE")?;
    if r.readInt32E().map_err(endOf)? != 0x20 || byte(r)? != 9 || byte(r)? != 0 || byte(r)? != 0 || byte(r)? != 0 { return Err(bad("Binary_FromSoftware: EDGE")); }
    if r.readInt32E().map_err(endOf)? != 0x10000 || r.readInt32E().map_err(endOf)? != 0 || r.readInt32E().map_err(endOf)? != 0 || r.readInt32E().map_err(endOf)? != 0x00100100 { return Err(bad("Binary_FromSoftware: EDGE")); }
    needHere(r, "DCS\0")?;
    let size = r.readInt32E().map_err(endOf)?;
    let raw = r.readInt32E().map_err(endOf)?;
    if r.readInt32E().map_err(endOf)? != 0 || size < 0 || raw < 0 { return Err(bad("Binary_FromSoftware: EDGE")); }
    let dataStart = r.stream_position()? as i64;
    r.seek(SeekFrom::Start((dataStart + raw as i64) as u64))?;
    needHere(r, "DCA\0")?;
    let _ = r.readInt32E().map_err(endOf)?;
    needHere(r, "EgdT")?;
    if r.readInt32E().map_err(endOf)? != 0x00010000 || r.readInt32E().map_err(endOf)? != 0x20 || r.readInt32E().map_err(endOf)? != 0x10 || r.readInt32E().map_err(endOf)? != 0x10000 { return Err(bad("Binary_FromSoftware: EDGE")); }
    let egdtSize = r.readInt32E().map_err(endOf)?;
    let chunkCount = r.readInt32E().map_err(endOf)?;
    if r.readInt32E().map_err(endOf)? != 0x100000 || chunkCount < 0 { return Err(bad("Binary_FromSoftware: EDGE")); }
    if egdtSize != 0x20 + chunkCount * 0x10 { return Err(bad("Binary_FromSoftware: EDGE")); }
    let chunks = readChunks(r, chunkCount)?;
    inflateChunks(r, &chunks, dataStart, size)
}

fn readChunks(r: &mut dyn VfsRead, count: i32) -> io::Result<Vec<(i32, i32, bool)>> {
    let mut chunks = Vec::with_capacity(count as usize);
    for _ in 0..count {
        if r.readInt32E().map_err(endOf)? != 0 { return Err(bad("Binary_FromSoftware: EDGE")); }
        let offset = r.readInt32E().map_err(endOf)?;
        let size = r.readInt32E().map_err(endOf)?;
        let flag = r.readInt32E().map_err(endOf)?;
        if flag != 0 && flag != 1 { return Err(bad("Binary_FromSoftware: EDGE")); }
        chunks.push((offset, size, flag == 1));
    }
    Ok(chunks)
}

fn inflateChunks(r: &mut dyn VfsRead, chunks: &[(i32, i32, bool)], dataAt: i64, size: i32) -> io::Result<Vec<u8>> {
    if size < 0 { return Err(Error::new(ErrorKind::InvalidInput, "OverflowException")); }
    let mut output = vec![0u8; size as usize];
    let mut at = 0usize;
    for c in chunks {
        let pos = dataAt + c.0 as i64;
        if pos < 0 || c.1 < 0 { return Err(bad("Binary_FromSoftware: truncated")); }
        r.seek(SeekFrom::Start(pos as u64))?;
        let chunk = readSome(r, c.1 as usize)?;
        if chunk.len() != c.1 as usize { return Err(bad("Binary_FromSoftware: truncated")); }
        let plain = if c.2 {
            let mut dec = DeflateDecoder::new(&chunk[..]);
            let mut out = Vec::new();
            dec.read_to_end(&mut out)?;
            out
        }
        else { chunk };
        let end = at + plain.len();
        if end > output.len() { return Err(Error::new(ErrorKind::Unsupported, "NotSupportedException")); }
        output[at..end].copy_from_slice(&plain);
        at = end;
    }
    Ok(output)
}

fn decrypt(bytes: &mut [u8], loc: &Loc) -> io::Result<()> {
    let key = loc.key.as_ref().ok_or_else(|| bad("Binary_FromSoftware: aes"))?;
    if key.len() != 16 { return Err(bad("Binary_FromSoftware: aes")); }
    let cipher = Aes128::new(GenericArray::from_slice(key));
    let ranges = loc.ranges.as_deref().unwrap_or(&[]);
    let mut i = 0;
    while i < ranges.len() {
        if i + 1 >= ranges.len() { return Err(Error::new(ErrorKind::InvalidInput, "IndexOutOfRangeException")); }
        let start = ranges[i];
        let end = ranges[i + 1];
        i += 2;
        if start < 0 || end < 0 || start == end { continue; }
        let count = i32::try_from(end - start).map_err(|_| Error::new(ErrorKind::InvalidInput, "OverflowException"))?;
        if start > bytes.len() as i64 - count as i64 || (count & 15) != 0 { return Err(bad("Binary_FromSoftware: aes")); }
        let from = start as usize;
        for block in bytes[from..from + count as usize].chunks_mut(16) {
            cipher.decrypt_block(GenericArray::from_mut_slice(block));
        }
    }
    Ok(())
}

fn readAt(source: &BinaryArchive, path: &str, offset: i64, size: i64) -> io::Result<Vec<u8>> {
    if Path::new(path).is_file() {
        let mut stream = File::open(path)?;
        return readRange(&mut stream, offset, size);
    }
    let Some(mut stream) = source.base.vfx.open(path) else {
        return Err(Error::new(ErrorKind::NotFound, format!("Binary_FromSoftware: {path}")));
    };
    readRange(&mut *stream, offset, size)
}

fn readRange(r: &mut dyn VfsRead, offset: i64, size: i64) -> io::Result<Vec<u8>> {
    let length = streamLen(r)?;
    if offset < 0 || size < 0 { return Err(bad("Binary_FromSoftware: truncated")); }
    let end = (offset as u64).checked_add(size as u64).ok_or_else(|| bad("Binary_FromSoftware: truncated"))?;
    if end > length { return Err(bad("Binary_FromSoftware: truncated")); }
    let n = i32::try_from(size).map_err(|_| Error::new(ErrorKind::InvalidInput, "OverflowException"))? as usize;
    r.seek(SeekFrom::Start(offset as u64))?;
    let mut buf = vec![0u8; n];
    let mut got = 0;
    while got < n {
        let k = r.read(&mut buf[got..])?;
        if k == 0 { return Err(Error::new(ErrorKind::UnexpectedEof, "Binary_FromSoftware: truncated")); }
        got += k;
    }
    Ok(buf)
}

fn slice(image: &[u8], offset: i64, size: i64) -> io::Result<Vec<u8>> {
    let o = i32::try_from(offset).map_err(|_| Error::new(ErrorKind::InvalidInput, "OverflowException"))?;
    let n = i32::try_from(size).map_err(|_| Error::new(ErrorKind::InvalidInput, "OverflowException"))?;
    if o < 0 || n < 0 || (o as u64) + (n as u64) > image.len() as u64 { return Err(bad("Binary_FromSoftware: truncated")); }
    if n == 0 { return Ok(Vec::new()); }
    Ok(image[o as usize..(o as usize) + (n as usize)].to_vec())
}

fn headerSizeOf(format: Format) -> i64 {
    0x10
        + if format.has(Format::LongOffsets) { 8 } else { 4 }
        + if format.has(Format::Compression) { 8 } else { 0 }
        + if format.has(Format::IDs) { 4 } else { 0 }
        + if format.has(Format::Names1) || format.has(Format::Names2) { 4 } else { 0 }
        + if format == Format::Names1 { 8 } else { 0 }
}

fn readFormat(raw: u8, bitBig: bool) -> Format {
    let reverse = bitBig || (raw & 1) != 0 && (raw & 0x80) == 0;
    Format(if reverse { raw } else { raw.reverse_bits() })
}

fn readFlags(raw: u8, bitBig: bool) -> i32 { (if bitBig { raw } else { raw.reverse_bits() }) as i32 }

fn readUtf16(r: &mut dyn VfsRead, big: bool) -> io::Result<String> {
    let mut bytes = Vec::new();
    loop {
        let a = byte(r)?;
        let b = byte(r)?;
        if a == 0 && b == 0 { break; }
        if big { bytes.push(b); bytes.push(a); }
        else { bytes.push(a); bytes.push(b); }
    }
    let units: Vec<u16> = bytes.chunks_exact(2).map(|c| u16::from_le_bytes([c[0], c[1]])).collect();
    Ok(String::from_utf16_lossy(&units))
}

fn readJis(r: &mut dyn VfsRead) -> io::Result<String> {
    let mut bytes = Vec::new();
    loop {
        let b = byte(r)?;
        if b == 0 { break; }
        bytes.push(b);
    }
    Ok(cp932::decode(&bytes))
}

fn ascii(bytes: &[u8]) -> String { bytes.iter().map(|&b| if b < 0x80 { b as char } else { '?' }).collect() }

fn asciiN(r: &mut dyn VfsRead, n: usize) -> io::Result<String> { Ok(ascii(&readSome(r, n)?)) }

fn need(r: &mut dyn VfsRead, at: u64, magic: &str) -> io::Result<()> {
    r.seek(SeekFrom::Start(at))?;
    needHere(r, magic)
}

fn needHere(r: &mut dyn VfsRead, magic: &str) -> io::Result<()> {
    let s = asciiN(r, magic.len())?;
    if s != magic { return Err(bad(format!("Binary_FromSoftware: {}", magic.trim_end_matches('\0')))); }
    Ok(())
}

fn be(r: &mut dyn VfsRead, at: u64) -> io::Result<i32> {
    r.seek(SeekFrom::Start(at))?;
    r.readInt32E().map_err(endOf)
}

fn zlibAt(r: &mut dyn VfsRead, raw: i32, size: i32) -> io::Result<Vec<u8>> {
    r.decompressZlib(raw, size, false).map_err(|e| if e.kind() == ErrorKind::UnexpectedEof { bad("Binary_FromSoftware: truncated") } else { e })
}

fn readSome(r: &mut dyn VfsRead, n: usize) -> io::Result<Vec<u8>> {
    let mut buf = vec![0u8; n];
    let mut got = 0;
    while got < n {
        match r.read(&mut buf[got..]) {
            Ok(0) => break,
            Ok(k) => got += k,
            Err(e) if e.kind() == ErrorKind::Interrupted => continue,
            Err(e) => return Err(e),
        }
    }
    buf.truncate(got);
    Ok(buf)
}

fn streamLen(r: &mut dyn VfsRead) -> io::Result<u64> {
    let pos = r.stream_position()?;
    let end = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(end)
}

fn byte(r: &mut dyn VfsRead) -> io::Result<u8> { r.readByte().map_err(endOf) }

fn endOf(e: Error) -> Error {
    if e.kind() == ErrorKind::UnexpectedEof { Error::new(ErrorKind::UnexpectedEof, "EndOfStreamException") } else { e }
}

fn setTag(source: &BinaryArchive, tag: Tag) {
    *source.base.tag.lock().unwrap_or_else(|p| p.into_inner()) = tag;
}

fn bad(msg: impl Into<String>) -> Error { Error::new(ErrorKind::InvalidData, msg.into()) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::cell::Cell;
    use std::collections::HashMap;
    use std::rc::Rc;
    use std::sync::atomic::{AtomicUsize, Ordering};
    use aes::cipher::BlockEncrypt;
    use gamex::binary::{getResult, BinaryArchive, BinaryState};
    use gamex::family::FamilyGame;
    use openx_vfx::vfx::{DirectoryFileSystem, FileInfo, FileSystem};

    fn archive(path: &str, game: Arc<FamilyGame>) -> BinaryArchive {
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), game, None, Some(path), Tag::None);
        BinaryArchive::new(None, state, Some(Binary_FromSoftware::current()))
    }

    fn readAll(stream: &mut Stream) -> Vec<u8> { let mut v = Vec::new(); stream.read_to_end(&mut v).unwrap(); v }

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

    fn deflateStored(data: &[u8]) -> Vec<u8> {
        let n = data.len() as u16;
        let mut o = vec![0x01];
        o.extend_from_slice(&n.to_le_bytes());
        o.extend_from_slice(&(!n).to_le_bytes());
        o.extend_from_slice(data);
        o
    }

    fn utf16(s: &str) -> Vec<u8> {
        let mut o = Vec::new();
        for c in s.encode_utf16() { o.extend_from_slice(&c.to_le_bytes()); }
        o.extend_from_slice(&0u16.to_le_bytes());
        o
    }

    struct Row { name: Vec<u8>, body: Vec<u8>, size: i64, compressed: bool, offset: Option<u64>, id: i32 }

    fn pushU32(o: &mut Vec<u8>, n: u32, big: bool) { let b = if big { n.to_be_bytes() } else { n.to_le_bytes() }; o.extend_from_slice(&b); }
    fn pushU64(o: &mut Vec<u8>, n: u64, big: bool) { let b = if big { n.to_be_bytes() } else { n.to_le_bytes() }; o.extend_from_slice(&b); }
    fn pushI32(o: &mut Vec<u8>, n: i32, big: bool) { let b = if big { n.to_be_bytes() } else { n.to_le_bytes() }; o.extend_from_slice(&b); }
    fn be32(o: &mut Vec<u8>, n: u32) { o.extend_from_slice(&n.to_be_bytes()); }

    /// PC format byte 0x74, byte 10 = 1, so the file header is 0x24 bytes.
    fn buildBinder(magic: &[u8], big: bool, unicode: bool, rows: &[Row], appendBodies: bool) -> (Vec<u8>, usize) {
        let record = 0x24usize;
        let table = 64 + rows.len() * record;
        let mut nameBytes = Vec::new();
        let mut nameAt = Vec::new();
        for row in rows {
            nameAt.push((table + nameBytes.len()) as u32);
            let mut name = row.name.clone();
            if big && unicode {
                for pair in name.chunks_exact_mut(2) { pair.swap(0, 1); }
            }
            nameBytes.extend(name);
        }
        let dataAt = table + nameBytes.len();
        let mut placed = Vec::new();
        let mut cursor = dataAt as u64;
        for row in rows {
            let off = row.offset.unwrap_or(cursor);
            placed.push(off);
            if row.offset.is_none() { cursor += row.body.len() as u64; }
        }
        let mut o = Vec::new();
        o.extend(magic);
        o.push(0);
        o.push(0);
        o.extend(&[0, 0, 0]);
        o.push(if big { 1 } else { 0 });
        o.push(1);
        o.push(0);
        pushU32(&mut o, rows.len() as u32, big);
        pushU64(&mut o, 64, big);
        o.extend(b"07D7R6\0\0");
        pushU64(&mut o, record as u64, big);
        pushU64(&mut o, if magic == b"BHF4" { 0 } else { dataAt as u64 }, big);
        o.push(if unicode { 1 } else { 0 });
        o.push(0x74);
        o.push(0);
        o.extend(&[0; 5]);
        pushU64(&mut o, 0, big);
        for (i, row) in rows.iter().enumerate() {
            o.push(if row.compressed { 1u8.reverse_bits() } else { 0 });
            o.extend(&[0, 0, 0]);
            pushI32(&mut o, -1, big);
            pushU64(&mut o, row.body.len() as u64, big);
            pushU64(&mut o, row.size as u64, big);
            pushU32(&mut o, placed[i] as u32, big);
            pushI32(&mut o, row.id, big);
            pushU32(&mut o, nameAt[i], big);
        }
        o.extend(nameBytes);
        if appendBodies {
            for row in rows { if row.offset.is_none() { o.extend(&row.body); } }
        }
        (o, dataAt)
    }

    fn sampleRows() -> Vec<Row> {
        vec![
            Row { name: utf16("a\\b.txt"), body: b"hi".to_vec(), size: 2, compressed: false, offset: None, id: 1 },
            Row { name: utf16("b.txt"), body: wrapDcx(b"hello"), size: 5, compressed: true, offset: None, id: 2 },
        ]
    }

    fn wrapDcx(plain: &[u8]) -> Vec<u8> {
        let z = zlibStored(plain);
        let mut o = Vec::new();
        o.extend(b"DCX\0");
        be32(&mut o, 0x10000);
        be32(&mut o, 0x18);
        be32(&mut o, 0x24);
        be32(&mut o, 0x24);
        be32(&mut o, 0x2C);
        o.extend(b"DCS\0");
        be32(&mut o, plain.len() as u32);
        be32(&mut o, z.len() as u32);
        o.extend(b"DCP\0");
        o.extend(b"DFLT");
        be32(&mut o, 0x20);
        o.push(9);
        o.extend(&[0, 0, 0]);
        be32(&mut o, 0);
        o.extend(&[0, 0, 0, 0]);
        be32(&mut o, 0);
        be32(&mut o, 0x00010100);
        o.extend(b"DCA\0");
        be32(&mut o, 8);
        o.extend(z);
        o
    }

    fn wrapDcp(plain: &[u8]) -> Vec<u8> {
        let z = zlibStored(plain);
        let mut o = vec![0u8; 44];
        o[0..4].copy_from_slice(b"DCP\0");
        o[4..8].copy_from_slice(b"DFLT");
        o[32..36].copy_from_slice(b"DCS\0");
        o[36..40].copy_from_slice(&(plain.len() as u32).to_be_bytes());
        o[40..44].copy_from_slice(&(z.len() as u32).to_be_bytes());
        o.extend(z);
        o
    }

    fn wrapEdge(plain: &[u8], comp: bool) -> Vec<u8> {
        let payload = if comp { deflateStored(plain) } else { plain.to_vec() };
        let mut o = Vec::new();
        o.extend(b"DCX\0");
        be32(&mut o, 0x10000);
        be32(&mut o, 0x18);
        be32(&mut o, 0x24);
        be32(&mut o, 0x24);
        be32(&mut o, 0x60);
        o.extend(b"DCS\0");
        be32(&mut o, plain.len() as u32);
        be32(&mut o, payload.len() as u32);
        o.extend(b"DCP\0");
        o.extend(b"EDGE");
        be32(&mut o, 0x20);
        o.push(9);
        o.extend(&[0, 0, 0]);
        be32(&mut o, 0x10000);
        be32(&mut o, 0);
        be32(&mut o, 0);
        be32(&mut o, 0x00100100);
        let dcaStart = o.len();
        o.extend(b"DCA\0");
        let dcaSizeAt = o.len();
        be32(&mut o, 0);
        o.extend(b"EgdT");
        be32(&mut o, 0x00010100);
        be32(&mut o, 0x24);
        be32(&mut o, 0x10);
        be32(&mut o, 0x10000);
        be32(&mut o, plain.len() as u32);
        be32(&mut o, 0x34);
        be32(&mut o, 1);
        be32(&mut o, 0x100000);
        be32(&mut o, 0);
        be32(&mut o, 0);
        be32(&mut o, payload.len() as u32);
        be32(&mut o, if comp { 1 } else { 0 });
        let dcaSize = (o.len() - dcaStart) as u32;
        o[dcaSizeAt..dcaSizeAt + 4].copy_from_slice(&dcaSize.to_be_bytes());
        o.extend(payload);
        o
    }

    fn wrapEdgeDcp(plain: &[u8]) -> Vec<u8> {
        let mut o = Vec::new();
        o.extend(b"DCP\0");
        o.extend(b"EDGE");
        be32(&mut o, 0x20);
        o.push(9);
        o.extend(&[0, 0, 0]);
        be32(&mut o, 0x10000);
        be32(&mut o, 0);
        be32(&mut o, 0);
        be32(&mut o, 0x00100100);
        o.extend(b"DCS\0");
        be32(&mut o, plain.len() as u32);
        be32(&mut o, plain.len() as u32);
        be32(&mut o, 0);
        o.extend(plain);
        o.extend(b"DCA\0");
        be32(&mut o, 0);
        o.extend(b"EgdT");
        be32(&mut o, 0x00010000);
        be32(&mut o, 0x20);
        be32(&mut o, 0x10);
        be32(&mut o, 0x10000);
        be32(&mut o, 0x30);
        be32(&mut o, 1);
        be32(&mut o, 0x100000);
        be32(&mut o, 0);
        be32(&mut o, 0);
        be32(&mut o, plain.len() as u32);
        be32(&mut o, 0);
        o
    }

    struct Probe { inner: Cursor<Vec<u8>>, read: Rc<Cell<usize>> }
    impl Read for Probe {
        fn read(&mut self, buf: &mut [u8]) -> io::Result<usize> {
            let n = self.inner.read(buf)?;
            self.read.set(self.read.get() + n);
            Ok(n)
        }
    }
    impl Seek for Probe { fn seek(&mut self, pos: SeekFrom) -> io::Result<u64> { self.inner.seek(pos) } }

    struct CountRead { inner: Cursor<Vec<u8>>, read: Arc<AtomicUsize> }
    impl Read for CountRead {
        fn read(&mut self, buf: &mut [u8]) -> io::Result<usize> {
            let n = self.inner.read(buf)?;
            self.read.fetch_add(n, Ordering::Relaxed);
            Ok(n)
        }
    }
    impl Seek for CountRead { fn seek(&mut self, pos: SeekFrom) -> io::Result<u64> { self.inner.seek(pos) } }

    struct MemFs { files: HashMap<String, Vec<u8>>, read: Arc<AtomicUsize> }
    impl FileSystem for MemFs {
        fn glob(&self, _path: &str, _searchPattern: &str) -> Vec<String> { Vec::new() }
        fn fileExists(&self, path: &str) -> bool { self.files.contains_key(path) }
        fn fileInfo(&self, path: &str) -> Option<FileInfo> {
            self.files.get(path).map(|b| FileInfo { path: path.to_string(), length: b.len() as u64 })
        }
        fn open(&self, path: &str) -> Option<Box<dyn VfsRead + '_>> {
            let data = self.files.get(path)?.clone();
            Some(Box::new(CountRead { inner: Cursor::new(data), read: self.read.clone() }))
        }
    }

    fn openRows(bytes: &[u8], path: &str) -> Vec<Arc<FileSource>> {
        let mut cursor = Cursor::new(bytes.to_vec());
        let arc = archive(path, FamilyGame::empty());
        getResult(Binary_FromSoftware.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        let mut out = Vec::new();
        for file in &files {
            let mut body = getResult(Binary_FromSoftware.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), file, &Tag::None)).unwrap().unwrap();
            let got = readAll(&mut body);
            out.push(file.clone());
            let _ = got;
        }
        // Re-read so callers can check bytes through the archive the function returns files from.
        // The archive is dropped. Callers that need bytes use openBytes.
        out
    }

    fn openBytes(bytes: &[u8], path: &str) -> (Vec<Arc<FileSource>>, Vec<Vec<u8>>) {
        let mut cursor = Cursor::new(bytes.to_vec());
        let arc = archive(path, FamilyGame::empty());
        getResult(Binary_FromSoftware.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        let mut bodies = Vec::new();
        for file in &files {
            let mut body = getResult(Binary_FromSoftware.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), file, &Tag::None)).unwrap().unwrap();
            bodies.push(readAll(&mut body));
        }
        (files, bodies)
    }

    #[test]
    fn bnd4ListsPlainAndDcxWithoutReadingBodiesEarly() {
        let rows = sampleRows();
        let (bnd, dataAt) = buildBinder(b"BND4", false, true, &rows, true);
        let read = Rc::new(Cell::new(0usize));
        let mut cursor = Probe { inner: Cursor::new(bnd.clone()), read: read.clone() };
        let arc = archive("one.bnd4", FamilyGame::empty());
        getResult(Binary_FromSoftware.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files.len(), 2);
        assert_eq!(files[0].path, "a/b.txt");
        assert_eq!(files[0].id, 1);
        assert_eq!(files[0].compressed, 0);
        assert_eq!(files[0].fileSize, 2);
        assert_eq!(files[1].path, "b.txt");
        assert_eq!(files[1].compressed, 1);
        assert_eq!(files[1].fileSize, 5);
        assert!(read.get() <= dataAt + 8, "list read {} dataAt {dataAt}", read.get());
        let mut plain = getResult(Binary_FromSoftware.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
        assert_eq!(readAll(&mut plain), b"hi");
        let mut packed = getResult(Binary_FromSoftware.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[1], &Tag::None)).unwrap().unwrap();
        assert_eq!(readAll(&mut packed), b"hello");
    }

    #[test]
    fn dcxZlibAndDcpListTheInnerBinder() {
        let (bnd, _) = buildBinder(b"BND4", false, true, &sampleRows(), true);
        for wrapped in [wrapDcx(&bnd), wrapDcp(&bnd)] {
            let (files, bodies) = openBytes(&wrapped, "one.bnd4.dcx");
            assert_eq!(files[0].path, "a/b.txt");
            assert_eq!(bodies[0], b"hi");
            assert_eq!(bodies[1], b"hello");
        }
    }

    #[test]
    fn dcxOfBytesThatAreNotABinderThrows() {
        let mut cursor = Cursor::new(wrapDcx(b"xyz"));
        let arc = archive("note.dcx", FamilyGame::empty());
        let err = getResult(Binary_FromSoftware.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("bad magic"), "{err}");
    }

    #[test]
    fn jisNameAndEmptyName() {
        let rows = vec![
            Row { name: vec![0x82, 0xA0, 0], body: b"q".to_vec(), size: 1, compressed: false, offset: None, id: -1 },
            Row { name: vec![0, 0], body: b"z".to_vec(), size: 1, compressed: false, offset: None, id: 7 },
        ];
        let (bnd, _) = buildBinder(b"BND4", false, false, &rows, true);
        // The second name is a single 0, which ends a JIS string immediately. UTF-16 empty is 00 00.
        let (files, bodies) = openBytes(&bnd, "names.bnd4");
        assert_eq!(files[0].path, "\u{3042}");
        assert_eq!(bodies[0], b"q");
        assert_eq!(files[1].path, "0001");
        assert_eq!(files[1].id, 7);
    }

    #[test]
    fn krakAndZstdStayUnsupportedWithoutReadingTheTail() {
        for (method, text) in [(b"KRAK", "Oodle"), (b"ZSTD", "ZSTD")] {
            let mut dcx = wrapDcx(b"xyz");
            dcx[0x28..0x2C].copy_from_slice(method);
            let raw = u32::from_be_bytes(dcx[0x20..0x24].try_into().unwrap()) as usize;
            let marked = dcx.len();
            dcx.extend(std::iter::repeat(0u8).take(100_000));
            let read = Rc::new(Cell::new(0usize));
            let mut cursor = Probe { inner: Cursor::new(dcx.clone()), read: read.clone() };
            let arc = archive("a.dcx", FamilyGame::empty());
            let err = getResult(Binary_FromSoftware.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
            assert!(err.to_string().contains(text), "{err}");
            assert!(arc.files().is_none());
            assert!(read.get() < marked + 64, "{} read {} of {}", text, read.get(), dcx.len());
            assert!(read.get() < 0x4C + raw + 256);
        }
    }

    #[test]
    fn aDataFileIsNotReadWhole() {
        let mut data = vec![0u8; 1_000_000];
        data[..4].copy_from_slice(b"BDF4");
        let read = Rc::new(Cell::new(0usize));
        let mut cursor = Probe { inner: Cursor::new(data), read: read.clone() };
        let arc = archive("data0.bdt", FamilyGame::empty());
        let err = getResult(Binary_FromSoftware.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("bad magic BDF4"), "{err}");
        assert!(read.get() <= 16, "bdt read {}", read.get());
    }

    #[test]
    fn bhf4ReadsOneRangeOfTheSibling() {
        let rows = vec![Row { name: utf16("c.txt"), body: b"xyz".to_vec(), size: 3, compressed: false, offset: Some(0x30), id: 3 }];
        let (bhf, _) = buildBinder(b"BHF4", false, true, &rows, false);
        let mut bdt = vec![0u8; 1_000_000];
        bdt[0x30..0x33].copy_from_slice(b"xyz");
        let read = Arc::new(AtomicUsize::new(0));
        let mut files = HashMap::new();
        files.insert("C:/no/pair.bdt".to_string(), bdt);
        let mut arc = archive("C:/no/pair.bhd", FamilyGame::empty());
        arc.base.vfx = Arc::new(MemFs { files, read: read.clone() });
        let mut cursor = Cursor::new(bhf);
        getResult(Binary_FromSoftware.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        assert_eq!(read.load(Ordering::Relaxed), 0);
        let listed = arc.files().unwrap();
        assert_eq!(listed[0].path, "c.txt");
        let mut body = getResult(Binary_FromSoftware.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &listed[0], &Tag::None)).unwrap().unwrap();
        assert_eq!(readAll(&mut body), b"xyz");
        assert!(read.load(Ordering::Relaxed) < 64, "bdt bytes {}", read.load(Ordering::Relaxed));
    }

    #[test]
    fn missingSiblingNamesTheBdt() {
        let rows = vec![Row { name: utf16("c.txt"), body: Vec::new(), size: 0, compressed: false, offset: Some(0), id: 1 }];
        let (bhf, _) = buildBinder(b"BHF4", false, true, &rows, false);
        let mut cursor = Cursor::new(bhf);
        let arc = archive("C:/no/lone.bhd", FamilyGame::empty());
        let err = getResult(Binary_FromSoftware.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("lone.bdt"), "{err}");
        assert_eq!(bdtOf("C:/no/wrap.bhd.dcx").as_deref(), Some("C:/no/wrap.bdt"));
    }

    #[test]
    fn bhd5Ds1AndDs3SeekTheBdt() {
        let mut ds1 = Vec::new();
        ds1.extend(b"BHD5");
        ds1.push(0xFF);
        ds1.extend(&[0, 0, 0]);
        ds1.extend(&1i32.to_le_bytes());
        ds1.extend(&0i32.to_le_bytes());
        ds1.extend(&1i32.to_le_bytes());
        ds1.extend(&0x18i32.to_le_bytes());
        ds1.extend(&1i32.to_le_bytes());
        ds1.extend(&0x20i32.to_le_bytes());
        ds1.extend(&0x1234abcdu32.to_le_bytes());
        ds1.extend(&8i32.to_le_bytes());
        ds1.extend(&0i64.to_le_bytes());
        let mut bdt = vec![0u8; 64];
        bdt[..8].copy_from_slice(b"12345678");
        let read = Arc::new(AtomicUsize::new(0));
        let mut map = HashMap::new();
        map.insert("C:/no/dvdbnd.bdt".into(), bdt);
        let mut arc = archive("C:/no/dvdbnd.bhd5", FamilyGame::empty());
        arc.base.vfx = Arc::new(MemFs { files: map, read: read.clone() });
        let mut cursor = Cursor::new(ds1);
        getResult(Binary_FromSoftware.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files[0].path, "1234abcd");
        assert_eq!(files[0].hash, 0x1234abcd);
        let mut body = getResult(Binary_FromSoftware.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
        assert_eq!(readAll(&mut body), b"12345678");

        let mut ds3 = Vec::new();
        ds3.extend(b"BHD5");
        ds3.push(0xFF);
        ds3.extend(&[0, 0, 0]);
        ds3.extend(&1i32.to_le_bytes());
        ds3.extend(&0i32.to_le_bytes());
        ds3.extend(&1i32.to_le_bytes());
        ds3.extend(&0x20i32.to_le_bytes());
        ds3.extend(&[0u8; 8]);
        ds3.extend(&1i32.to_le_bytes());
        ds3.extend(&0x28i32.to_le_bytes());
        ds3.extend(&0x00abcdefu32.to_le_bytes());
        ds3.extend(&8i32.to_le_bytes());
        ds3.extend(&0i64.to_le_bytes());
        ds3.extend(&0i64.to_le_bytes());
        ds3.extend(&0i64.to_le_bytes());
        ds3.extend(&4i64.to_le_bytes());
        let mut game = FamilyGame::default();
        game.id = "DS3".into();
        let mut bdt3 = vec![0u8; 32];
        bdt3[..8].copy_from_slice(b"abcdefgH");
        let mut map3 = HashMap::new();
        map3.insert("C:/no/dvdbnd3.bdt".into(), bdt3);
        let mut arc3 = archive("C:/no/dvdbnd3.bhd", Arc::new(game));
        arc3.base.vfx = Arc::new(MemFs { files: map3, read: Arc::new(AtomicUsize::new(0)) });
        let mut cursor3 = Cursor::new(ds3);
        getResult(Binary_FromSoftware.read(&arc3, Some(&mut cursor3 as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files3 = arc3.files().unwrap();
        assert_eq!(files3[0].path, "00abcdef");
        assert_eq!(files3[0].packedSize, 8);
        assert_eq!(files3[0].fileSize, 4);
        let mut body3 = getResult(Binary_FromSoftware.readData(&arc3, Some(&mut cursor3 as &mut dyn VfsRead), &files3[0], &Tag::None)).unwrap().unwrap();
        assert_eq!(readAll(&mut body3), b"abcd");
    }

    #[test]
    fn unknownBhd5ThrowsBeforeTheBdt() {
        let mut raw = Vec::new();
        raw.extend(b"BHD5");
        raw.push(0xFF);
        raw.extend(&[0, 0, 0]);
        raw.extend(&1i32.to_le_bytes());
        raw.extend(&0i32.to_le_bytes());
        raw.extend(&1i32.to_le_bytes());
        raw.extend(&0x20i32.to_le_bytes());
        let mut cursor = Cursor::new(raw);
        let arc = archive("C:/no/x.bhd5", FamilyGame::empty());
        let err = getResult(Binary_FromSoftware.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("Binary_FromSoftware: BHD5"), "{err}");
    }

    #[test]
    fn bhd5DecryptsAes128Ranges() {
        let key = [0x11u8; 16];
        let plain = b"0123456789abcdef";
        let cipher = {
            let c = Aes128::new(GenericArray::from_slice(&key));
            let mut buf = plain.to_vec();
            c.encrypt_block(GenericArray::from_mut_slice(&mut buf));
            buf
        };
        let mut raw = Vec::new();
        raw.extend(b"BHD5");
        raw.push(0xFF);
        raw.extend(&[0, 0, 0]);
        raw.extend(&1i32.to_le_bytes());
        raw.extend(&0i32.to_le_bytes());
        raw.extend(&1i32.to_le_bytes());
        raw.extend(&0x20i32.to_le_bytes());
        raw.extend(&[0u8; 8]);
        raw.extend(&1i32.to_le_bytes());
        raw.extend(&0x28i32.to_le_bytes());
        raw.extend(&0x11u32.to_le_bytes());
        raw.extend(&16i32.to_le_bytes());
        raw.extend(&0i64.to_le_bytes());
        raw.extend(&0i64.to_le_bytes());
        raw.extend(&0x48i64.to_le_bytes());
        raw.extend(&key);
        raw.extend(&1i32.to_le_bytes());
        raw.extend(&0i64.to_le_bytes());
        raw.extend(&16i64.to_le_bytes());
        let mut game = FamilyGame::default();
        game.id = "DS2".into();
        let mut map = HashMap::new();
        map.insert("C:/no/enc.bdt".into(), cipher);
        let mut arc = archive("C:/no/enc.bhd", Arc::new(game));
        arc.base.vfx = Arc::new(MemFs { files: map, read: Arc::new(AtomicUsize::new(0)) });
        let mut cursor = Cursor::new(raw);
        getResult(Binary_FromSoftware.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files[0].path, "00000011");
        let mut body = getResult(Binary_FromSoftware.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
        assert_eq!(readAll(&mut body), plain);
    }

    #[test]
    fn edgeStoredAndDeflateRoundTrip() {
        let (bnd, _) = buildBinder(b"BND4", false, true, &sampleRows(), true);
        for wrapped in [wrapEdge(&bnd, false), wrapEdge(&bnd, true), wrapEdgeDcp(&bnd)] {
            let (files, bodies) = openBytes(&wrapped, "edge.dcx");
            assert_eq!(files[0].path, "a/b.txt");
            assert_eq!(bodies[0], b"hi");
            assert_eq!(bodies[1], b"hello");
        }
    }

    #[test]
    fn bigEndianBinderReadsTheName() {
        let rows = vec![Row { name: utf16("ab"), body: b"Z".to_vec(), size: 1, compressed: false, offset: None, id: 9 }];
        let (bnd, _) = buildBinder(b"BND4", true, true, &rows, true);
        let (files, bodies) = openBytes(&bnd, "be.bnd4");
        assert_eq!(files[0].path, "ab");
        assert_eq!(files[0].id, 9);
        assert_eq!(bodies[0], b"Z");
    }

    #[allow(dead_code)]
    fn _openRowsUnused() { let _ = openRows; }
}
