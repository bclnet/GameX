// PORT-SOURCE: Families/GameX.Embracer/Crystal/Formats/Binary.cs
// PORT-SHA: 475f5402fd8f6094
// PORT-STATUS: done
//
// Raw Mode 2/2352. The 2048 user bytes start at offset 24. ISO9660 names are stored without the ;version.
// FileSource.offset is the logical block, and readData copies each sector's user bytes.

use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;

// #region Binary_Car

pub struct Binary_Car;

impl Binary_Car {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Car));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Car {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            if length < 16 * SECTOR + USER_AT + USER as u64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Car: no sample")); }
            let head = readAt(r, 0, 16)?;
            if head[0] != 0 || head[1] != 0xFF || head[15] != 2 {
                let magic = u32::from_le_bytes(head[0..4].try_into().unwrap());
                return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Car: unknown magic {magic:08X}")));
            }
            let pvd = userOf(r, length, 16)?;
            if &pvd[1..6] != b"CD001" {
                let magic = u32::from_le_bytes(pvd[1..5].try_into().unwrap());
                return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Car: unknown magic {magic:08X}")));
            }
            if u16::from_le_bytes(pvd[128..130].try_into().unwrap()) != USER as u16 {
                let magic = u32::from_le_bytes(pvd[128..132].try_into().unwrap());
                return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Car: unknown magic {magic:08X}")));
            }
            let extent = u32::from_le_bytes(pvd[158..162].try_into().unwrap());
            let size = u32::from_le_bytes(pvd[166..170].try_into().unwrap());
            let mut files = Vec::new();
            walk(r, length, extent, size, "", &mut files)?;
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            let mut lba = file.offset as u64;
            let mut left = file.fileSize as u64;
            let mut body = Vec::new();
            while left > 0 {
                let user = userOf(r, length, lba)?;
                let n = std::cmp::min(USER, left as usize);
                body.extend_from_slice(&user[..n]);
                left -= n as u64;
                lba += 1;
            }
            Ok(Some(Box::new(Cursor::new(body)) as Stream))
        })
    }
}

const SECTOR: u64 = 2352;
const USER: usize = 2048;
const USER_AT: u64 = 24;

fn walk(r: &mut dyn VfsRead, length: u64, lba: u32, size: u32, prefix: &str, files: &mut Vec<Arc<FileSource>>) -> io::Result<()> {
    if size == 0 { return Ok(()); }
    if size as u64 > length { return Err(Error::new(ErrorKind::InvalidData, "Binary_Car: no sample")); }
    let data = extent(r, length, lba, size)?;
    let mut i = 0usize;
    while i < data.len() {
        let len = data[i] as usize;
        if len == 0 {
            let aligned = (i + 2047) & !2047;
            i = if aligned == i { i + 2048 } else { aligned };
            continue;
        }
        if i + len > data.len() || len < 33 { break; }
        let nameLen = data[i + 32] as usize;
        if i + 33 + nameLen > data.len() { break; }
        let flags = data[i + 25];
        let childExtent = u32::from_le_bytes(data[i + 2..i + 6].try_into().unwrap());
        let child = u32::from_le_bytes(data[i + 10..i + 14].try_into().unwrap());
        if nameLen == 1 && (data[i + 33] == 0 || data[i + 33] == 1) { i += len; continue; }
        let name = isoName(&data[i + 33..i + 33 + nameLen]);
        if !name.is_empty() {
            let path = format!("{prefix}{name}");
            if flags & 2 != 0 { walk(r, length, childExtent, child, &format!("{path}/"), files)?; }
            else { files.push(Arc::new(FileSource { path, offset: childExtent as i64, fileSize: child as i64, ..Default::default() })); }
        }
        i += len;
    }
    Ok(())
}

fn extent(r: &mut dyn VfsRead, length: u64, lba: u32, size: u32) -> io::Result<Vec<u8>> {
    let mut data = Vec::with_capacity(size as usize);
    let mut at = lba as u64;
    while data.len() < size as usize {
        let user = userOf(r, length, at)?;
        let n = std::cmp::min(USER, size as usize - data.len());
        data.extend_from_slice(&user[..n]);
        at += 1;
    }
    Ok(data)
}

fn userOf(r: &mut dyn VfsRead, length: u64, lba: u64) -> io::Result<Vec<u8>> {
    let pos = lba * SECTOR + USER_AT;
    if pos + USER as u64 > length { return Err(Error::new(ErrorKind::InvalidData, "Binary_Car: no sample")); }
    readAt(r, pos, USER)
}

fn isoName(raw: &[u8]) -> String {
    let mut n = raw.iter().position(|b| *b == b';').unwrap_or(raw.len());
    while n > 0 && raw[n - 1] == b' ' { n -= 1; }
    raw[..n].iter().map(|c| if *c < 128 { *c as char } else { '?' }).collect()
}

fn streamLen(r: &mut dyn VfsRead) -> io::Result<u64> {
    let pos = r.stream_position()?;
    let end = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(end)
}

fn readAt(r: &mut dyn VfsRead, pos: u64, n: usize) -> io::Result<Vec<u8>> {
    r.seek(SeekFrom::Start(pos))?;
    let mut buf = vec![0u8; n];
    r.read_exact(&mut buf)?;
    Ok(buf)
}

// #endregion
