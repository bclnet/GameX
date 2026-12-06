// PORT-SOURCE: Families/GameX.Sega/Formats/CreativeAssembly+Pack/Binary.cs
// PORT-SHA: 280118ef51c5eb80
// PORT-STATUS: done
//
// PFH pack. List reads the index, not the body. Version-byte 0x40 is a PFH3 absolute offset.
// Flag 0x40 is a per-file timestamp. PFH5 does not skip the 20-byte extended header.
// An encrypted index and a compressed payload are not decoded.

use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;

const Extended: u32 = 0x100;
const EncryptedIndex: u32 = 0x80;
const Timestamps: u32 = 0x40;
const CompressedData: u32 = 0x20;
const EncryptedData: u32 = 0x10;
const IndexMax: u64 = 256 * 1024 * 1024;

// #region Binary_CreativeAssembly

pub struct Binary_CreativeAssembly;

impl Binary_CreativeAssembly {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_CreativeAssembly));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_CreativeAssembly {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            source.setFiles(Some(load(r)?));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            if file.flags != 0 { return Err(encrypted()); }
            if file.compressed != 0 { return Err(compressed()); }
            if file.offset < 0 || file.fileSize < 0 || file.fileSize > i32::MAX as i64 { return Err(trunc()); }
            let n = file.fileSize as usize;
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let end = r.seek(SeekFrom::End(0))?;
            if end > i64::MAX as u64 { return Err(trunc()); }
            let length = end as i64;
            if length - file.offset < n as i64 { return Err(trunc()); }
            r.seek(SeekFrom::Start(file.offset as u64))?;
            let mut bytes = vec![0u8; n];
            r.read_exact(&mut bytes).map_err(|_| trunc())?;
            Ok(Some(Box::new(Cursor::new(bytes)) as Stream))
        })
    }
}

fn load(r: &mut dyn VfsRead) -> io::Result<Vec<Arc<FileSource>>> {
    let end = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(0))?;
    if end > i64::MAX as u64 { return Err(trunc()); }
    let length = end as i64;
    if length < 4 { return Err(magic(None)); }
    let pre = take(r, 3)?;
    if pre.len() == 3 && pre[0] == b'M' && pre[1] == b'F' && pre[2] == b'H' {
        if length < 12 { return Err(trunc()); }
        r.seek(SeekFrom::Start(8))?;
    } else {
        r.seek(SeekFrom::Start(0))?;
    }
    let at = r.stream_position()? as i64;
    if length - at < 8 { return Err(magic(None)); }
    let raw = take(r, 4)?;
    if raw[0] != b'P' || raw[1] != b'F' || raw[2] != b'H' { return Err(magic(Some(&raw))); }
    let version = raw[3] & 0x3F;
    let aligned = (raw[3] & 0x40) != 0 && version == b'3';
    if version != b'0' && version != b'2' && version != b'3' && version != b'4' && version != b'5' && version != b'6' {
        return Err(magic(Some(&raw)));
    }
    let bits = readU32(r)? & !15u32;
    let at = r.stream_position()? as i64;
    if length - at < 16 { return Err(trunc()); }
    let packCount = readU32(r)?;
    let packSize = readU32(r)?;
    let fileCount = readU32(r)?;
    let fileIndexSize = readU32(r)?;
    if version == b'2' || version == b'3' {
        let at = r.stream_position()? as i64;
        if length - at < 8 { return Err(trunc()); }
        readU64(r)?;
    } else if version != b'0' {
        let at = r.stream_position()? as i64;
        if length - at < 4 { return Err(trunc()); }
        readU32(r)?;
        let extra: i64 = if version == b'6' { 280 } else if version == b'4' && (bits & Extended) != 0 { 20 } else { 0 };
        if extra != 0 {
            let at = r.stream_position()? as i64;
            if length - at < extra { return Err(trunc()); }
            r.seek(SeekFrom::Start((at + extra) as u64))?;
        }
    }
    if (bits & EncryptedIndex) != 0 { return Err(encrypted()); }
    if fileCount > i32::MAX as u32 { return Err(trunc()); }
    if (packCount != 0 && packCount > packSize) || (fileCount != 0 && fileCount > fileIndexSize) { return Err(trunc()); }
    let indexLen = packSize as u64 + fileIndexSize as u64;
    let at = r.stream_position()? as i64;
    if indexLen > IndexMax || at > length || indexLen > (length - at) as u64 { return Err(trunc()); }
    let index = take(r, indexLen as usize)?;
    let dataStart = r.stream_position()? as i64;
    let mut ix = Ix { b: &index, p: 0 };
    let mut files = Vec::new();
    let mut cursor = dataStart;
    let timestamps = (bits & Timestamps) != 0;
    let compData = (bits & CompressedData) != 0 && version == b'3';
    let encryptedFlag = if (bits & EncryptedData) != 0 { 1 } else { 0 };
    for _ in 0..packCount { ix.z()?; }
    if ix.p as u64 != packSize as u64 { return Err(trunc()); }
    for i in 0..fileCount {
        let mut compressed = 0i32;
        let offset = if aligned { ix.u64()? as i64 } else { cursor };
        let full = if compData { ix.u32()? } else { 0 };
        let size = ix.u32()?;
        if timestamps && version != b'0' {
            if version == b'2' || version == b'3' { ix.u64()?; } else { ix.u32()?; }
        }
        if version == b'5' || version == b'6' {
            if ix.p >= ix.b.len() { return Err(trunc()); }
            compressed = if ix.b[ix.p] != 0 { 1 } else { 0 };
            ix.p += 1;
        }
        if compData && full != size { compressed = 1; }
        let path = ix.z()?;
        if !aligned { cursor = cursor.wrapping_add(size as i64); }
        let end = offset.wrapping_add(size as i64);
        if offset < 0 || end < offset || end > length { return Err(trunc()); }
        files.push(Arc::new(FileSource {
            id: i as i32,
            path,
            offset,
            fileSize: size as i64,
            packedSize: size as i64,
            compressed,
            flags: encryptedFlag,
            ..Default::default()
        }));
    }
    if ix.p != index.len() { return Err(trunc()); }
    Ok(files)
}

struct Ix<'a> {
    b: &'a [u8],
    p: usize,
}

impl Ix<'_> {
    fn u32(&mut self) -> io::Result<u32> {
        if self.p + 4 > self.b.len() { return Err(trunc()); }
        let v = u32::from_le_bytes(self.b[self.p..self.p + 4].try_into().unwrap());
        self.p += 4;
        Ok(v)
    }

    fn u64(&mut self) -> io::Result<u64> {
        if self.p + 8 > self.b.len() { return Err(trunc()); }
        let v = u64::from_le_bytes(self.b[self.p..self.p + 8].try_into().unwrap());
        self.p += 8;
        Ok(v)
    }

    fn z(&mut self) -> io::Result<String> {
        let start = self.p;
        while self.p < self.b.len() && self.b[self.p] != 0 { self.p += 1; }
        if self.p >= self.b.len() { return Err(trunc()); }
        let text = String::from_utf8_lossy(&self.b[start..self.p]).replace('\\', "/");
        self.p += 1;
        Ok(text)
    }
}

fn take(r: &mut dyn VfsRead, n: usize) -> io::Result<Vec<u8>> {
    let mut buf = vec![0u8; n];
    r.read_exact(&mut buf)?;
    Ok(buf)
}

fn readU32(r: &mut dyn VfsRead) -> io::Result<u32> {
    let b = take(r, 4)?;
    Ok(u32::from_le_bytes(b.try_into().unwrap()))
}

fn readU64(r: &mut dyn VfsRead) -> io::Result<u64> {
    let b = take(r, 8)?;
    Ok(u64::from_le_bytes(b.try_into().unwrap()))
}

fn magic(raw: Option<&[u8]>) -> Error {
    match raw {
        Some(raw) if raw.len() >= 4 => {
            let n = u32::from_le_bytes(raw[..4].try_into().unwrap());
            Error::new(ErrorKind::InvalidData, format!("Binary_CreativeAssembly: unknown magic {n:08X}"))
        }
        _ => Error::new(ErrorKind::InvalidData, "Binary_CreativeAssembly: unknown magic"),
    }
}

fn trunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_CreativeAssembly: truncated") }
fn encrypted() -> Error { Error::new(ErrorKind::Unsupported, "Binary_CreativeAssembly: encrypted") }
fn compressed() -> Error { Error::new(ErrorKind::Unsupported, "Binary_CreativeAssembly: compressed") }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::{createFileSystem, FamilyGame, SystemPath};
    use std::io::{Cursor, Read};

    fn entry(abs: Option<u64>, full: Option<u32>, size: u32, ts: &[u8], compressed: Option<u8>, path: &str) -> Vec<u8> {
        let mut e = Vec::new();
        if let Some(off) = abs { e.extend_from_slice(&off.to_le_bytes()); }
        if let Some(full) = full { e.extend_from_slice(&full.to_le_bytes()); }
        e.extend_from_slice(&size.to_le_bytes());
        e.extend_from_slice(ts);
        if let Some(c) = compressed { e.push(c); }
        e.extend_from_slice(path.as_bytes());
        e.push(0);
        e
    }

    fn pfh(version: u8, flags: u32, ts: &[u8], extra: &[u8], pack_count: u32, pack_index: &[u8], file_count: u32, file_index: &[u8], body: &[u8]) -> Vec<u8> {
        let mut b = Vec::new();
        b.extend_from_slice(&[b'P', b'F', b'H', version]);
        b.extend_from_slice(&flags.to_le_bytes());
        b.extend_from_slice(&pack_count.to_le_bytes());
        b.extend_from_slice(&(pack_index.len() as u32).to_le_bytes());
        b.extend_from_slice(&file_count.to_le_bytes());
        b.extend_from_slice(&(file_index.len() as u32).to_le_bytes());
        b.extend_from_slice(ts);
        b.extend_from_slice(extra);
        b.extend_from_slice(pack_index);
        b.extend_from_slice(file_index);
        b.extend_from_slice(body);
        b
    }

    fn open(bytes: Vec<u8>) -> io::Result<Arc<BinaryArchive>> {
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some("a.pack"), Tag::None);
        let binary = Binary_CreativeAssembly::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut cursor = Cursor::new(bytes);
        getResult(binary.read(&arc, Some(&mut cursor), &Tag::None))?;
        Ok(arc)
    }

    fn filesOf(arc: &BinaryArchive) -> Vec<Arc<FileSource>> {
        arc.files.read().unwrap().clone().unwrap_or_default()
    }

    fn errText(bytes: Vec<u8>) -> String {
        match open(bytes) {
            Ok(_) => panic!("expected an error"),
            Err(e) => e.to_string(),
        }
    }

    fn readBody(bytes: Vec<u8>, index: usize) -> io::Result<Vec<u8>> {
        let arc = open(bytes.clone())?;
        let file = filesOf(&arc)[index].clone();
        let mut cursor = Cursor::new(bytes);
        let mut stream = getResult(Binary_CreativeAssembly::current().readData(&arc, Some(&mut cursor), &file, &Tag::None))?.unwrap();
        let mut out = Vec::new();
        stream.read_to_end(&mut out)?;
        Ok(out)
    }

    fn aligned3() -> Vec<u8> {
        let header = 4 + 4 + 16 + 8;
        let row = 8 + 4 + 6;
        let dataStart = (header + row) as u64;
        pfh(b'3' | 0x40, 1, &[0; 8], &[], 0, &[], 1, &entry(Some(dataStart), None, 4, &[], None, "a.txt"), b"WXYZ")
    }

    #[test]
    fn eachVersionReadsTheFile() {
        let body = b"WXYZ";
        let row = entry(None, None, 4, &[], None, "a.txt");
        let row5 = entry(None, None, 4, &[], Some(0), "a.txt");
        let cases = [
            ("pfh0", pfh(b'0', 1, &[], &[], 0, &[], 1, &row, body)),
            ("pfh2", pfh(b'2', 0x41, &[0; 8], &[], 0, &[], 1, &entry(None, None, 4, &[9; 8], None, "a.txt"), body)),
            ("pfh3", pfh(b'3', 1, &[0; 8], &[], 0, &[], 1, &row, body)),
            ("pfh3aligned", aligned3()),
            ("pfh3same", pfh(b'3', 0x21, &[0; 8], &[], 0, &[], 1, &entry(None, Some(4), 4, &[], None, "a.txt"), body)),
            ("pfh4", pfh(b'4', 0x101, &[0; 4], &[0xAB; 20], 0, &[], 1, &row, body)),
            ("pfh5", pfh(b'5', 1, &[0; 4], &[], 0, &[], 1, &row5, body)),
            ("pfh5ext", pfh(b'5', 0x101, &[0; 4], &[], 0, &[], 1, &row5, body)),
            ("pfh6", pfh(b'6', 1, &[0; 4], &[0x11; 280], 0, &[], 1, &row5, body)),
        ];
        for (name, bytes) in cases {
            let arc = open(bytes.clone()).unwrap_or_else(|e| panic!("{name}: {e}"));
            let files = filesOf(&arc);
            assert_eq!(files.len(), 1, "{name}");
            assert_eq!(files[0].path, "a.txt", "{name}");
            assert_eq!(files[0].fileSize, 4, "{name}");
            assert_eq!(files[0].compressed, 0, "{name}");
            assert_eq!(readBody(bytes, 0).unwrap_or_else(|e| panic!("{name}: {e}")), body, "{name}");
        }
        let aligned = filesOf(&open(aligned3()).unwrap());
        assert_eq!(aligned[0].offset, 50);
    }

    #[test]
    fn pfh5ListsFilesAndSkipsTheDependency() {
        let mut index = entry(None, None, 4, &[], Some(0), "db\\a.txt");
        index.extend(entry(None, None, 2, &[], Some(0), "b.txt"));
        let mut body = b"WXYZ".to_vec();
        body.extend_from_slice(b"hi");
        let bytes = pfh(b'5', 1, &[0; 4], &[], 1, b"dep.pack\0", 2, &index, &body);
        let arc = open(bytes.clone()).unwrap();
        let files = filesOf(&arc);
        assert_eq!(files.len(), 2);
        assert_eq!(files[0].path, "db/a.txt");
        assert_eq!(files[1].path, "b.txt");
        assert_eq!(files[1].offset, files[0].offset + 4);
        assert_eq!(readBody(bytes.clone(), 0).unwrap(), b"WXYZ");
        assert_eq!(readBody(bytes, 1).unwrap(), b"hi");
    }

    #[test]
    fn compressedAndEncryptedThrow() {
        let packed = pfh(b'3', 0x21, &[0; 8], &[], 0, &[], 1, &entry(None, Some(10), 4, &[], None, "a.txt"), b"WXYZ");
        let arc = open(packed.clone()).unwrap();
        let file = filesOf(&arc);
        assert_eq!(file[0].compressed, 1);
        assert_eq!(file[0].fileSize, 4);
        let err = readBody(packed, 0).unwrap_err();
        assert!(err.to_string().contains("compressed"), "{err}");

        let marked = pfh(b'5', 1, &[0; 4], &[], 0, &[], 1, &entry(None, None, 4, &[], Some(1), "a.txt"), b"WXYZ");
        let err = readBody(marked, 0).unwrap_err();
        assert!(err.to_string().contains("compressed"), "{err}");

        let hidden = pfh(b'5', 0x11, &[0; 4], &[], 0, &[], 1, &entry(None, None, 4, &[], Some(0), "a.txt"), b"WXYZ");
        let arc = open(hidden.clone()).unwrap();
        assert_eq!(filesOf(&arc)[0].flags, 1);
        let err = readBody(hidden, 0).unwrap_err();
        assert!(err.to_string().contains("encrypted"), "{err}");

        let mut head = Vec::new();
        head.extend_from_slice(b"PFH5");
        head.extend_from_slice(&0x80u32.to_le_bytes());
        head.extend_from_slice(&0u32.to_le_bytes());
        head.extend_from_slice(&0u32.to_le_bytes());
        head.extend_from_slice(&1u32.to_le_bytes());
        head.extend_from_slice(&0x0FFFFFFFu32.to_le_bytes());
        head.extend_from_slice(&0u32.to_le_bytes());
        let err = errText(head);
        assert!(err.to_string().contains("encrypted"), "{err}");
        assert!(!err.to_string().contains("truncated"), "{err}");
    }

    #[test]
    fn badMagicAndAShortIndexThrow() {
        let err = errText(b"XXXX\0\0\0\0".to_vec());
        assert!(err.to_string().contains("58585858"), "{err}");
        let err = errText(vec![1, 2, 3]);
        assert_eq!(err.to_string(), "Binary_CreativeAssembly: unknown magic");
        let err = errText(b"PFH1\0\0\0\0".to_vec());
        assert!(err.to_string().contains("31484650"), "{err}");
        let err = errText(pfh(b'5', 1, &[0; 4], &[], 0, &[], 1, &[], &[]));
        assert!(err.to_string().contains("truncated"), "{err}");
        let mut huge = Vec::new();
        huge.extend_from_slice(b"PFH5");
        huge.extend_from_slice(&1u32.to_le_bytes());
        huge.extend_from_slice(&0u32.to_le_bytes());
        huge.extend_from_slice(&0u32.to_le_bytes());
        huge.extend_from_slice(&0u32.to_le_bytes());
        huge.extend_from_slice(&300_000_000u32.to_le_bytes());
        huge.extend_from_slice(&0u32.to_le_bytes());
        let err = errText(huge);
        assert!(err.to_string().contains("truncated"), "{err}");
    }

    #[test]
    fn mfhPreambleSeeksToTheRealHeader() {
        let inner = pfh(b'0', 1, &[], &[], 0, &[], 1, &entry(None, None, 4, &[], None, "a.txt"), b"WXYZ");
        let mut bytes = b"MFH".to_vec();
        bytes.extend_from_slice(&[0; 5]);
        bytes.extend(inner);
        assert_eq!(readBody(bytes, 0).unwrap(), b"WXYZ");
        let err = errText(b"MFHxxxxx".to_vec());
        assert!(err.to_string().contains("truncated"), "{err}");
    }
}
