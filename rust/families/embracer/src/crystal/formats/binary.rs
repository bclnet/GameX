// PORT-SOURCE: Families/GameX.Embracer/Crystal/Formats/Binary.cs
// PORT-SHA: b47ae290a01afaed
// PORT-STATUS: done
//
// Raw Mode 2/2352. The 2048 user bytes start at offset 24. ISO9660 names are stored without the ;version.
// FileSource.offset is the logical block, and readData copies each sector's user bytes.

use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, Archive, BinaryArchive, Stream, Task};
use gamex::meta::{fileName, FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};
use openx_poly::prelude::BinaryReaderExt;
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

// Pandemonium PKG. Pairs are little-endian (offset, size). 0xFFFFFFFF is unused.
// A root entry is a folder when the next offset is 0, and those child offsets are relative to the folder.
// The first root offset is 0x800-aligned and ends the directory. The ASCII tail is not a name table.

// #region Binary_Pkg

const UNUSED: u32 = 0xFFFFFFFF;

pub struct Binary_Pkg;

impl Binary_Pkg {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Pkg));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Pkg {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            if length < 16 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Pkg: unknown magic")); }
            let head = readAt(r, 0, 4)?;
            let first = u32::from_le_bytes(head[0..4].try_into().unwrap());
            if (first as u64) < 8 || (first as u64) > length || (first & 0x7FF) != 0 {
                return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Pkg: unknown magic {first:08X}")));
            }
            let dir = readAt(r, 0, first as usize)?;
            let pairs = pkgPairs(&dir, length);
            let mut files = Vec::new();
            let mut index = 0i32;
            let mut k = 0usize;
            while k < pairs.len() {
                let (off, size) = pairs[k];
                if off == UNUSED { k += 1; continue; }
                if k + 1 < pairs.len() && pairs[k + 1].0 == 0 {
                    let folder = index;
                    index += 1;
                    let folderOff = off as u64;
                    k += 1;
                    while k < pairs.len() {
                        let (co, cs) = pairs[k];
                        if co == UNUSED { k += 1; continue; }
                        if co > size { break; }
                        let child = index;
                        index += 1;
                        let path = format!("{folder:04}/{child:04}");
                        pkgAdd(r, length, &mut files, path, folderOff + co as u64, cs)?;
                        k += 1;
                        if co as u64 + cs as u64 == size as u64 || alignUp(co as u64 + cs as u64, 4) == size as u64 { break; }
                    }
                    continue;
                }
                let file = index;
                index += 1;
                pkgAdd(r, length, &mut files, format!("{file:04}"), off as u64, size)?;
                k += 1;
            }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            let size = file.fileSize;
            if size < 0 || file.offset < 0 || file.offset as u64 + size as u64 > length {
                return Err(Error::new(ErrorKind::InvalidData, "Binary_Pkg: no sample"));
            }
            let buf = readAt(r, file.offset as u64, size as usize)?;
            Ok(Some(Box::new(Cursor::new(buf)) as Stream))
        })
    }
}

fn pkgPairs(dir: &[u8], length: u64) -> Vec<(u32, u32)> {
    let mut pairs = Vec::new();
    let mut parentSize = 0u32;
    let mut parent = false;
    let mut i = 0usize;
    let first = dir.len();
    while i + 8 <= first {
        let off = u32::from_le_bytes(dir[i..i + 4].try_into().unwrap());
        let size = u32::from_le_bytes(dir[i + 4..i + 8].try_into().unwrap());
        if parent {
            if (off == UNUSED && size == UNUSED) || (off as u64 <= parentSize as u64 && off as u64 + size as u64 <= parentSize as u64) {
                pairs.push((off, size));
                i += 8;
                if off != UNUSED && (off as u64 + size as u64 == parentSize as u64 || alignUp(off as u64 + size as u64, 4) == parentSize as u64) { parent = false; }
                continue;
            }
            parent = false;
        }
        if off == UNUSED && size == UNUSED {
            pairs.push((off, size));
            i += 8;
            continue;
        }
        if (off & 0x7FF) != 0 || off as u64 > length || size as u64 > length || off as u64 + size as u64 > length { break; }
        if !pairs.is_empty() {
            let mut prev: Option<u32> = None;
            for p in pairs.iter().rev() {
                if p.0 != 0 && p.0 != UNUSED { prev = Some(p.0); break; }
            }
            if let Some(prev) = prev {
                if off < prev { break; }
            }
        }
        pairs.push((off, size));
        i += 8;
        if i + 8 <= first {
            let noff = u32::from_le_bytes(dir[i..i + 4].try_into().unwrap());
            let nsz = u32::from_le_bytes(dir[i + 4..i + 8].try_into().unwrap());
            let next = if i + 16 <= first { u32::from_le_bytes(dir[i + 8..i + 12].try_into().unwrap()) } else { 0 };
            if noff == 0 && (nsz != 0 || (i + 16 <= first && next != 0)) {
                parent = true;
                parentSize = size;
            }
        }
    }
    pairs
}

fn pkgAdd(r: &mut dyn VfsRead, length: u64, files: &mut Vec<Arc<FileSource>>, path: String, offset: u64, size: u32) -> io::Result<()> {
    let ext = pkgExt(r, length, offset, size as u64)?;
    files.push(Arc::new(FileSource { path: format!("{path}{ext}"), offset: offset as i64, fileSize: size as i64, ..Default::default() }));
    Ok(())
}

fn pkgExt(r: &mut dyn VfsRead, length: u64, offset: u64, size: u64) -> io::Result<String> {
    if size < 2 || offset + 2 > length { return Ok(String::new()); }
    let n = std::cmp::min(12, size as usize);
    let b = readAt(r, offset, n)?;
    Ok(if b.len() >= 12 && &b[0..4] == b"RIFF" {
        if &b[8..12] == b"WAVE" { ".wav".into() }
        else if &b[8..12] == b"AVI " { ".avi".into() }
        else { String::new() }
    } else if b.len() >= 2 && &b[0..2] == b"BM" { ".bmp".into() }
    else if b.len() >= 4 && &b[0..4] == b"OggS" { ".ogg".into() }
    else if b.len() >= 4 && &b[0..4] == b"JAM\x00" { ".jam".into() }
    else if b.len() >= 4 && &b[0..4] == b"SLAG" { ".sag".into() }
    else { String::new() })
}

fn alignUp(n: u64, a: u64) -> u64 { (n + a - 1) & !(a - 1) }

// #endregion

// Pandemonium 2 SLAG. The fmt chunk says PCM. The payload is IMA ADPCM, low nibble first.
// Stereo is one byte per frame: low nibble left, high nibble right. Mono is two samples per byte.

// #region Binary_Sag

const IMA_INDEX: [i32; 16] = [-1, -1, -1, -1, 2, 4, 6, 8, -1, -1, -1, -1, 2, 4, 6, 8];
const IMA_STEPS: [i32; 89] = [
    7, 8, 9, 10, 11, 12, 13, 14, 16, 17,
    19, 21, 23, 25, 28, 31, 34, 37, 41, 45,
    50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
    130, 143, 157, 173, 190, 209, 230, 253, 279, 307,
    337, 371, 408, 449, 494, 544, 598, 658, 724, 796,
    876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066,
    2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358,
    5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899,
    15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767,
];

pub struct Binary_Sag {
    pub data: Vec<u8>,
}

impl Binary_Sag {
    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Binary_Sag::new(r, f.fileSize).map(|s| Tag::Info(Arc::new(s))))
    }

    pub fn new(r: &mut Stream, fileSize: i64) -> io::Result<Self> {
        if fileSize < 44 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Sag: unknown magic")); }
        let raw = r.readBytes(fileSize as usize)?;
        if raw.len() < 44 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Sag: unknown magic")); }
        let magic = u32::from_le_bytes(raw[0..4].try_into().unwrap());
        if magic != 0x47414C53 { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Sag: unknown magic {magic:08X}"))); }
        if &raw[8..12] != b"WAVE" || &raw[12..16] != b"fmt " || &raw[36..40] != b"data" {
            return Err(Error::new(ErrorKind::InvalidData, "Binary_Sag: unknown magic"));
        }
        let channels = u16::from_le_bytes(raw[22..24].try_into().unwrap());
        let rate = u32::from_le_bytes(raw[24..28].try_into().unwrap());
        if channels != 1 && channels != 2 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Sag: unknown magic")); }
        let pcm = sagDecode(&raw, 44, raw.len() - 44, channels as i32);
        Ok(Self { data: sagWav(&pcm, channels as u32, rate) })
    }
}

impl IHaveMetaInfo for Binary_Sag {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "AudioPlayer".into(), name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::stream(Box::new(Cursor::new(self.data.clone()))), tag: Tag::Str(".wav".into()),
            ..Default::default() })), vec![], false),
    ] }
}

fn sagDecode(raw: &[u8], at: usize, count: usize, channels: i32) -> Vec<u8> {
    let mut pcm = Vec::with_capacity(count * 4);
    if channels == 2 {
        let mut predL = 0i32;
        let mut idxL = 0i32;
        let mut predR = 0i32;
        let mut idxR = 0i32;
        for i in 0..count {
            let b = raw[at + i];
            predL = sagStep(predL, &mut idxL, (b & 0xF) as i32);
            predR = sagStep(predR, &mut idxR, (b >> 4) as i32);
            sagPut(&mut pcm, predL);
            sagPut(&mut pcm, predR);
        }
    } else {
        let mut pred = 0i32;
        let mut idx = 0i32;
        for i in 0..count {
            let b = raw[at + i];
            pred = sagStep(pred, &mut idx, (b & 0xF) as i32);
            sagPut(&mut pcm, pred);
            pred = sagStep(pred, &mut idx, (b >> 4) as i32);
            sagPut(&mut pcm, pred);
        }
    }
    pcm
}

fn sagStep(mut pred: i32, index: &mut i32, nibble: i32) -> i32 {
    let step = IMA_STEPS[*index as usize];
    let mut diff = step >> 3;
    if nibble & 1 != 0 { diff += step >> 2; }
    if nibble & 2 != 0 { diff += step >> 1; }
    if nibble & 4 != 0 { diff += step; }
    pred = if nibble & 8 != 0 { pred - diff } else { pred + diff };
    if pred > 32767 { pred = 32767; }
    else if pred < -32768 { pred = -32768; }
    *index += IMA_INDEX[nibble as usize];
    if *index < 0 { *index = 0; }
    else if *index > 88 { *index = 88; }
    pred
}

fn sagPut(pcm: &mut Vec<u8>, pred: i32) {
    pcm.extend_from_slice(&(pred as i16).to_le_bytes());
}

fn sagWav(pcm: &[u8], channels: u32, rate: u32) -> Vec<u8> {
    let mut wav = vec![0u8; 44 + pcm.len()];
    wav[0..4].copy_from_slice(b"RIFF");
    wav[4..8].copy_from_slice(&((36 + pcm.len() as u32).to_le_bytes()));
    wav[8..12].copy_from_slice(b"WAVE");
    wav[12..16].copy_from_slice(b"fmt ");
    wav[16..20].copy_from_slice(&16u32.to_le_bytes());
    wav[20..22].copy_from_slice(&1u16.to_le_bytes());
    wav[22..24].copy_from_slice(&(channels as u16).to_le_bytes());
    wav[24..28].copy_from_slice(&rate.to_le_bytes());
    wav[28..32].copy_from_slice(&(rate * channels * 2).to_le_bytes());
    wav[32..34].copy_from_slice(&((channels as u16) * 2).to_le_bytes());
    wav[34..36].copy_from_slice(&16u16.to_le_bytes());
    wav[36..40].copy_from_slice(b"data");
    wav[40..44].copy_from_slice(&(pcm.len() as u32).to_le_bytes());
    wav[44..].copy_from_slice(pcm);
    wav
}

fn fromResult<'a>(value: io::Result<Tag>) -> Task<'a, Tag> { Box::pin(std::future::ready(value)) }

// #endregion

// Pandemonium 2 JAM. The body is not decoded.

// #region Binary_Jam

pub struct Binary_Jam {
    pub width: u32,
    pub height: u32,
    pub a: u32,
    pub b: u32,
    pub c: u32,
}

impl Binary_Jam {
    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Binary_Jam::new(r, f.fileSize).map(|s| Tag::Info(Arc::new(s))))
    }

    pub fn new(r: &mut Stream, fileSize: i64) -> io::Result<Self> {
        if fileSize < 24 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Jam: unknown magic")); }
        let raw = r.readBytes(24)?;
        let magic = u32::from_le_bytes(raw[0..4].try_into().unwrap());
        if magic != 0x004D414A { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Jam: unknown magic {magic:08X}"))); }
        Ok(Self {
            width: u32::from_le_bytes(raw[4..8].try_into().unwrap()),
            height: u32::from_le_bytes(raw[8..12].try_into().unwrap()),
            a: u32::from_le_bytes(raw[12..16].try_into().unwrap()),
            b: u32::from_le_bytes(raw[16..20].try_into().unwrap()),
            c: u32::from_le_bytes(raw[20..24].try_into().unwrap()),
        })
    }
}

impl IHaveMetaInfo for Binary_Jam {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(Some("Binary_Jam".into()), Tag::None, vec![
            MetaInfo::new(Some(format!("Width: {}", self.width)), Tag::None, vec![], false),
            MetaInfo::new(Some(format!("Height: {}", self.height)), Tag::None, vec![], false),
            MetaInfo::new(Some(format!("A: {}", self.a)), Tag::None, vec![], false),
            MetaInfo::new(Some(format!("B: {}", self.b)), Tag::None, vec![], false),
            MetaInfo::new(Some(format!("C: {}", self.c)), Tag::None, vec![], false),
        ], false),
    ] }
}

// #endregion
