// PORT-SOURCE: Families/GameX.Embracer/Crystal/Formats/Binary.cs
// PORT-SHA: 1170881cd156e0cf
// PORT-STATUS: done
//
// Binary_Pkg, Binary_Sag, Binary_Jam, Binary_Tfb, Binary_SrDat, Binary_Srm, Binary_Goe, Binary_Rkv, Binary_War, and Binary_San. The Mode 2 list is Uncore Binary_Iso.

use std::any::Any;
use std::collections::HashSet;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::{Arc, LazyLock, Weak};
use gamex::binary::{ArcBinary, Archive, BinaryArchive, Stream, Task};
use gamex::meta::{fileName, FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};
use openx_gfx::gfx::{AnyArc, ITexture, TextureAsBytes};
use openx_gfx::gfx_texture::{TextureFlags, TextureFormat, TexturePixel};
use openx_poly::prelude::BinaryReaderExt;
use openx_vfx::vfx::VfsRead;
use glam::{Vec2, Vec3};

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
    else if b.len() >= 3 && &b[0..3] == b"TFB" { ".tfb".into() }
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

// Pandemonium TFB TILER 1.01. The index chunk is skipped. The picture is 256-wide RGB after the 10 00 marker.

// #region Binary_Tfb

const PictureWidth: i32 = 256;

pub struct Binary_Tfb {
    pixels: Vec<u8>,
    pub width: i32,
    pub height: i32,
    me: Weak<Binary_Tfb>,
}

impl Binary_Tfb {
    const FORMAT: (TextureFormat, TexturePixel) = (TextureFormat::RGBA32, TexturePixel::Unknown);

    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Self::decode(r, f.fileSize).map(|mut s| Tag::Info(Arc::new_cyclic(|w| { s.me = w.clone(); s }))))
    }

    pub fn decode(r: &mut Stream, fileSize: i64) -> io::Result<Self> {
        if fileSize < 31 || fileSize > i32::MAX as i64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Tfb: unknown magic")); }
        let raw = r.readBytes(fileSize as usize)?;
        if raw.len() != fileSize as usize { return Err(Error::new(ErrorKind::InvalidData, "Binary_Tfb: unknown magic")); }
        let (height, pixels) = imageAt(&raw)?;
        Ok(Self { pixels, width: PictureWidth, height, me: Weak::new() })
    }

    pub fn create<T>(&self, _platform: &str, func: impl FnOnce(Box<dyn Any>) -> T) -> io::Result<T> {
        Ok(func(Box::new(TextureAsBytes { bytes: self.pixels.clone(), format: Arc::new(Self::FORMAT) as AnyArc, spans: vec![] })))
    }
}

impl ITexture for Binary_Tfb {
    fn width(&self) -> i32 { self.width }
    fn height(&self) -> i32 { self.height }
    fn depth(&self) -> i32 { 0 }
    fn mipMaps(&self) -> i32 { 1 }
    fn texFlags(&self) -> TextureFlags { TextureFlags::empty() }
    fn create(&self, platform: &str, func: &mut dyn FnMut(&dyn Any)) -> io::Result<()> { Self::create(self, platform, |x| func(&*x)) }
}

impl IHaveMetaInfo for Binary_Tfb {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let value = self.me.upgrade().map_or(Tag::None, |s| Tag::Texture(s));
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
                type_: "Texture".into(), name: file.map_or(String::new(), |s| fileName(&s.path)), value, ..Default::default()
            })), vec![], false),
            MetaInfo::new(Some("Binary_Tfb".into()), Tag::None, vec![
                MetaInfo::new(Some(format!("Width: {}", self.width)), Tag::None, vec![], false),
                MetaInfo::new(Some(format!("Height: {}", self.height)), Tag::None, vec![], false),
            ], false),
        ]
    }
}

fn imageAt(raw: &[u8]) -> io::Result<(i32, Vec<u8>)> {
    if raw.len() < 23 || &raw[0..14] != b"TFB TILER 1.01" { return Err(Error::new(ErrorKind::InvalidData, "Binary_Tfb: unknown magic")); }
    let chunk = u32::from_le_bytes(raw[19..23].try_into().unwrap()) as usize;
    if chunk < 4 || raw.len() < 4 || chunk > raw.len() - 4 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Tfb: unknown magic")); }
    let mut found = None;
    let mut limit = raw.len() - chunk - 4;
    if limit > 23 + 4096 { limit = 23 + 4096; }
    let mut p = 23usize;
    while p <= limit {
        let mark = p + chunk;
        if raw[mark] == 0x10 && raw[mark + 1] == 0x00 {
            let h = u16::from_le_bytes([raw[mark + 2], raw[mark + 3]]) as usize;
            let pix = h * 256 * 3;
            if h > 0 && mark + 4 + pix == raw.len() {
                if found.is_some() { return Err(Error::new(ErrorKind::InvalidData, "Binary_Tfb: unknown magic")); }
                found = Some(mark);
            }
        }
        p += 1;
    }
    let found = found.ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Tfb: unknown magic"))?;
    let height = u16::from_le_bytes([raw[found + 2], raw[found + 3]]) as i32;
    let n = height as usize * 256 * 3;
    let mut pixels = vec![0u8; height as usize * 256 * 4];
    let mut d = 0usize;
    let mut i = 0usize;
    while i < n {
        pixels[d] = raw[found + 4 + i];
        pixels[d + 1] = raw[found + 4 + i + 1];
        pixels[d + 2] = raw[found + 4 + i + 2];
        pixels[d + 3] = 255;
        d += 4;
        i += 3;
    }
    Ok((height, pixels))
}

// #endregion

// Soul Reaver BIGFILE.DAT. A count, then 16-byte records (hash, size, offset, name[4]).
// An offset inside the directory is not this table.

// #region Binary_SrDat

pub struct Binary_SrDat;

impl Binary_SrDat {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_SrDat));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_SrDat {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            if length < 20 { return Err(Error::new(ErrorKind::InvalidData, "Binary_SrDat: unknown magic")); }
            let head = readAt(r, 0, 4)?;
            let count = u32::from_le_bytes(head[0..4].try_into().unwrap());
            if count < 1 || count > 100000 {
                return Err(Error::new(ErrorKind::InvalidData, format!("Binary_SrDat: unknown magic {count:08X}")));
            }
            let dir = 4u64 + count as u64 * 16;
            if dir > length { return Err(Error::new(ErrorKind::InvalidData, "Binary_SrDat: unknown magic")); }
            let raw = readAt(r, 0, dir as usize)?;
            let mut files = Vec::with_capacity(count as usize);
            let mut p = 4usize;
            for i in 0..count {
                let hash = u32::from_le_bytes(raw[p..p + 4].try_into().unwrap());
                let size = u32::from_le_bytes(raw[p + 4..p + 8].try_into().unwrap());
                let offset = u32::from_le_bytes(raw[p + 8..p + 12].try_into().unwrap());
                let name = recordName(&raw[p + 12..p + 16]);
                p += 16;
                let end = (offset as u64).saturating_add(size as u64);
                if (offset as u64) < dir || end > length {
                    return Err(Error::new(ErrorKind::InvalidData, "Binary_SrDat: unknown magic"));
                }
                let label = if name.is_empty() { format!("{hash:08X}") } else { name };
                files.push(Arc::new(FileSource { path: format!("{i:04}.{label}"), offset: offset as i64, fileSize: size as i64, ..Default::default() }));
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
            let end = if file.offset < 0 { None } else { (file.offset as u64).checked_add(size as u64) };
            if size < 0 || size > i32::MAX as i64 || end.map(|e| e > length).unwrap_or(true) {
                return Err(Error::new(ErrorKind::InvalidData, "Binary_SrDat: truncated"));
            }
            let buf = readAt(r, file.offset as u64, size as usize).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_SrDat: truncated"))?;
            if buf.len() as i64 != size { return Err(Error::new(ErrorKind::InvalidData, "Binary_SrDat: truncated")); }
            Ok(Some(Box::new(Cursor::new(buf)) as Stream))
        })
    }
}

fn recordName(b: &[u8]) -> String {
    let mut n = 0usize;
    while n < b.len() && b[n] != 0 {
        if b[n] < 32 || b[n] > 126 { return String::new(); }
        n += 1;
    }
    String::from_utf8(b[..n].to_vec()).unwrap_or_default()
}

// #endregion

// Blood Omen 2 goefile. Magic goefile and version 1. A block size includes its 12-byte header.
// The name is 8 bytes, stopped at the first 0. Blocks tile the file from offset 16.

// #region Binary_Goe

pub struct Binary_Goe;

impl Binary_Goe {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Goe));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Goe {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            if length < 16 || length > u32::MAX as u64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Goe: unknown magic")); }
            let head = readAt(r, 0, 16).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Goe: unknown magic"))?;
            if &head[0..8] != b"goefile\0" { return Err(Error::new(ErrorKind::InvalidData, "Binary_Goe: unknown magic")); }
            let declared = u32::from_le_bytes(head[8..12].try_into().unwrap());
            let version = u32::from_le_bytes(head[12..16].try_into().unwrap());
            if declared as u64 != length || version != 1 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Goe: unknown magic")); }
            let mut files = Vec::new();
            let mut pos = 16u64;
            while pos < length {
                if files.len() >= 1_000_000 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Goe: unknown magic")); }
                if pos + 12 > length { return Err(Error::new(ErrorKind::InvalidData, "Binary_Goe: unknown magic")); }
                let blockHead = readAt(r, pos, 12).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Goe: unknown magic"))?;
                let name = goeName(&blockHead[..8])?;
                let block = u32::from_le_bytes(blockHead[8..12].try_into().unwrap());
                if block < 12 || pos + block as u64 > length { return Err(Error::new(ErrorKind::InvalidData, "Binary_Goe: unknown magic")); }
                let path = if name.is_empty() { format!("{:04}", files.len()) } else { format!("{:04}.{}", files.len(), name) };
                files.push(Arc::new(FileSource { path, offset: pos as i64, fileSize: block as i64, ..Default::default() }));
                pos += block as u64;
            }
            if pos != length { return Err(Error::new(ErrorKind::InvalidData, "Binary_Goe: unknown magic")); }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            let size = file.fileSize;
            let end = if file.offset < 0 { None } else { (file.offset as u64).checked_add(size as u64) };
            if size < 0 || size > i32::MAX as i64 || end.map(|e| e > length).unwrap_or(true) {
                return Err(Error::new(ErrorKind::InvalidData, "Binary_Goe: truncated"));
            }
            let buf = readAt(r, file.offset as u64, size as usize).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Goe: truncated"))?;
            if buf.len() as i64 != size { return Err(Error::new(ErrorKind::InvalidData, "Binary_Goe: truncated")); }
            Ok(Some(Box::new(Cursor::new(buf)) as Stream))
        })
    }
}

fn goeName(b: &[u8]) -> io::Result<String> {
    let mut n = 0usize;
    while n < b.len() && b[n] != 0 {
        if b[n] < 32 || b[n] > 126 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Goe: unknown magic")); }
        n += 1;
    }
    String::from_utf8(b[..n].to_vec()).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Goe: unknown magic"))
}

// #endregion

// Blood Omen 2 rkv. Version 1. A language name, then group names, then the file table.
// A payload starts at dataOffset plus sector*2048.
// The next sector is the previous sector plus the 2048-byte span of the previous size.

// #region Binary_Rkv

pub struct Binary_Rkv;

impl Binary_Rkv {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Rkv));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Rkv {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            if length < 12 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
            let head = readAt(r, 0, 12).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic"))?;
            let version = u32::from_le_bytes(head[0..4].try_into().unwrap());
            let dataOffset = u32::from_le_bytes(head[4..8].try_into().unwrap());
            let langCount = u32::from_le_bytes(head[8..12].try_into().unwrap());
            if version != 1 || dataOffset as u64 > length || (dataOffset as u64) < 12 || langCount < 1 || langCount > 32 {
                return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic"));
            }
            let mut pos = 12u64;
            for _ in 0..langCount {
                let nlen = rkvU32(r, &mut pos, dataOffset as u64)?;
                if nlen < 1 || nlen > 64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
                let raw = rkvTake(r, &mut pos, dataOffset as u64, nlen as usize)?;
                rkvName(&raw)?;
                let groupCount = rkvU32(r, &mut pos, dataOffset as u64)?;
                if groupCount < 1 || groupCount > 32 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
                for _ in 0..groupCount {
                    let nlen = rkvU32(r, &mut pos, dataOffset as u64)?;
                    if nlen < 1 || nlen > 64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
                    let raw = rkvTake(r, &mut pos, dataOffset as u64, nlen as usize)?;
                    rkvName(&raw)?;
                }
            }
            let fileCount = rkvU32(r, &mut pos, dataOffset as u64)?;
            let _pad = rkvU32(r, &mut pos, dataOffset as u64)?;
            if fileCount < 1 || fileCount > 1_000_000 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
            let mut files = Vec::with_capacity(fileCount as usize);
            let mut seen = HashSet::new();
            let mut prevSector = 0u32;
            let mut prevSize = 0u32;
            let mut havePrev = false;
            for _ in 0..fileCount {
                let nlen = rkvU32(r, &mut pos, dataOffset as u64)?;
                if nlen < 1 || nlen > 1024 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
                let raw = rkvTake(r, &mut pos, dataOffset as u64, nlen as usize)?;
                let name = rkvName(&raw)?;
                let flags = rkvU32(r, &mut pos, dataOffset as u64)?;
                let sector = rkvU32(r, &mut pos, dataOffset as u64)?;
                let size = rkvU32(r, &mut pos, dataOffset as u64)?;
                let tail = rkvU32(r, &mut pos, dataOffset as u64)?;
                if flags != 1 || size < 1 || tail != 0 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
                if havePrev {
                    let expect = prevSector as u64 + (prevSize as u64 + 2047) / 2048;
                    if sector as u64 != expect { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
                }
                let span = (sector as u64).checked_mul(2048).ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic"))?;
                let offset = (dataOffset as u64).checked_add(span).ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic"))?;
                let end = offset.checked_add(size as u64).ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic"))?;
                if end > length || offset > i64::MAX as u64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
                let mut path = if name.is_empty() { sector.to_string() } else { name };
                if !seen.insert(path.clone()) {
                    path = format!("{path}~{sector}");
                    if !seen.insert(path.clone()) { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
                }
                files.push(Arc::new(FileSource { path, offset: offset as i64, fileSize: size as i64, ..Default::default() }));
                prevSector = sector;
                prevSize = size;
                havePrev = true;
            }
            if pos > dataOffset as u64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            let size = file.fileSize;
            let end = if file.offset < 0 { None } else { (file.offset as u64).checked_add(size as u64) };
            if size < 0 || size > i32::MAX as i64 || end.map(|e| e > length).unwrap_or(true) {
                return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: truncated"));
            }
            let buf = readAt(r, file.offset as u64, size as usize).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Rkv: truncated"))?;
            if buf.len() as i64 != size { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: truncated")); }
            Ok(Some(Box::new(Cursor::new(buf)) as Stream))
        })
    }
}

fn rkvTake(r: &mut dyn VfsRead, pos: &mut u64, dataOffset: u64, n: usize) -> io::Result<Vec<u8>> {
    let end = pos.checked_add(n as u64).ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic"))?;
    if end > dataOffset { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
    let buf = readAt(r, *pos, n).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic"))?;
    *pos = end;
    Ok(buf)
}

fn rkvU32(r: &mut dyn VfsRead, pos: &mut u64, dataOffset: u64) -> io::Result<u32> {
    let b = rkvTake(r, pos, dataOffset, 4)?;
    Ok(u32::from_le_bytes(b[0..4].try_into().unwrap()))
}

fn rkvName(b: &[u8]) -> io::Result<String> {
    for c in b {
        if *c < 32 || *c > 126 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic")); }
    }
    String::from_utf8(b.to_vec()).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Rkv: unknown magic"))
}

// #endregion

// Blood Omen 2 !WAR. A 128-byte header, version 3, then width*height tightly packed
// 32-bit pixels. The masks are R, G, B, A. LoK:BO2 .raw only.

// #region Binary_War

const ZeroAt: [usize; 11] = [68, 72, 84, 88, 92, 96, 100, 104, 108, 120, 124];

pub struct Binary_War {
    pixels: Vec<u8>,
    pub width: i32,
    pub height: i32,
    me: Weak<Binary_War>,
}

impl Binary_War {
    const FORMAT: (TextureFormat, TexturePixel) = (TextureFormat::RGBA32, TexturePixel::Unknown);

    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Self::decode(r, f.fileSize).map(|mut s| Tag::Info(Arc::new_cyclic(|w| { s.me = w.clone(); s }))))
    }

    pub fn decode(r: &mut Stream, fileSize: i64) -> io::Result<Self> {
        if fileSize < 128 || fileSize > i32::MAX as i64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_War: unknown magic")); }
        let raw = r.readBytes(fileSize as usize).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_War: unknown magic"))?;
        if raw.len() != fileSize as usize || &raw[0..4] != b"!WAR" { return Err(Error::new(ErrorKind::InvalidData, "Binary_War: unknown magic")); }
        let header = warU32(&raw, 4);
        let pixels = warU32(&raw, 8);
        let version = warU32(&raw, 12);
        let flags = warU32(&raw, 16);
        let width = warU32(&raw, 20);
        let height = warU32(&raw, 24);
        let stride = warU32(&raw, 28);
        let bpp = warU32(&raw, 32);
        let Some(count) = (width as u64).checked_mul(height as u64).and_then(|n| n.checked_mul(4)) else { return Err(Error::new(ErrorKind::InvalidData, "Binary_War: unknown magic")); };
        if header != 128 || version != 3 || flags != 0x20000 || bpp != 32
            || warU32(&raw, 36) != 8 || warU32(&raw, 40) != 8 || warU32(&raw, 44) != 8 || warU32(&raw, 48) != 8
            || warU32(&raw, 52) != 0xFF000000 || warU32(&raw, 56) != 0xFF || warU32(&raw, 60) != 0xFF00 || warU32(&raw, 64) != 0xFF0000
            || warU32(&raw, 112) != 1 || warU32(&raw, 116) != 1
            || width < 1 || height < 1 || stride as u64 != (width as u64) * 4
            || pixels as u64 != count || fileSize as u64 != 128 + count { return Err(Error::new(ErrorKind::InvalidData, "Binary_War: unknown magic")); }
        for at in ZeroAt {
            if warU32(&raw, at) != 0 { return Err(Error::new(ErrorKind::InvalidData, "Binary_War: unknown magic")); }
        }
        Ok(Self { pixels: raw[128..].to_vec(), width: width as i32, height: height as i32, me: Weak::new() })
    }

    pub fn create<T>(&self, _platform: &str, func: impl FnOnce(Box<dyn Any>) -> T) -> io::Result<T> {
        Ok(func(Box::new(TextureAsBytes { bytes: self.pixels.clone(), format: Arc::new(Self::FORMAT) as AnyArc, spans: vec![] })))
    }
}

impl ITexture for Binary_War {
    fn width(&self) -> i32 { self.width }
    fn height(&self) -> i32 { self.height }
    fn depth(&self) -> i32 { 0 }
    fn mipMaps(&self) -> i32 { 1 }
    fn texFlags(&self) -> TextureFlags { TextureFlags::empty() }
    fn create(&self, platform: &str, func: &mut dyn FnMut(&dyn Any)) -> io::Result<()> { Self::create(self, platform, |x| func(&*x)) }
}

impl IHaveMetaInfo for Binary_War {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let value = self.me.upgrade().map_or(Tag::None, |s| Tag::Texture(s));
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
                type_: "Texture".into(), name: file.map_or(String::new(), |s| fileName(&s.path)), value, ..Default::default()
            })), vec![], false),
            MetaInfo::new(Some("Binary_War".into()), Tag::None, vec![
                MetaInfo::new(Some(format!("Width: {}", self.width)), Tag::None, vec![], false),
                MetaInfo::new(Some(format!("Height: {}", self.height)), Tag::None, vec![], false),
            ], false),
        ]
    }
}

fn warU32(raw: &[u8], at: usize) -> u32 { u32::from_le_bytes(raw[at..at + 4].try_into().unwrap()) }

// #endregion

// Blood Omen 2 san. Version 1. A slice count, a track count, and a stride.
// (tracks - 1) 16-byte records follow the 32-byte header. Each record offset
// is inside that stride. The rest of the file is slices of the stride, and those bytes are not decoded.

// #region Binary_San

pub struct Binary_San {
    pub frames: u32,
    pub tracks: u32,
    pub stride: u32,
}

impl Binary_San {
    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Binary_San::new(r, f.fileSize).map(|s| Tag::Info(Arc::new(s))))
    }

    pub fn new(r: &mut Stream, fileSize: i64) -> io::Result<Self> {
        if fileSize < 32 { return Err(Error::new(ErrorKind::InvalidData, "Binary_San: unknown magic")); }
        let head = r.readBytes(32).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_San: unknown magic"))?;
        if head.len() != 32 { return Err(Error::new(ErrorKind::InvalidData, "Binary_San: unknown magic")); }
        let version = warU32(&head, 0);
        let frames = warU32(&head, 4);
        let tracks = warU32(&head, 8);
        let stride = warU32(&head, 12);
        if version != 1 || frames < 1 || frames > 1000000 || tracks < 1 || tracks > 1000000 || stride < 1 || stride > 1000000
            || warU32(&head, 16) != 0 || warU32(&head, 20) != 0 || warU32(&head, 24) != 0 { return Err(Error::new(ErrorKind::InvalidData, "Binary_San: unknown magic")); }
        let recs = tracks - 1;
        let body = 32u64 + (recs as u64) * 16 + (frames as u64) * (stride as u64);
        if body != fileSize as u64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_San: unknown magic")); }
        let raw = r.readBytes((recs as usize) * 16).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_San: unknown magic"))?;
        if raw.len() != (recs as usize) * 16 { return Err(Error::new(ErrorKind::InvalidData, "Binary_San: unknown magic")); }
        let mut prev = -1i64;
        let mut i = 0u32;
        while i < recs {
            let at = (i as usize) * 16;
            let offset = warU32(&raw, at);
            let flag = warU32(&raw, at + 4);
            let zero = warU32(&raw, at + 8);
            if offset >= stride || (offset as i64) <= prev || (flag != 0 && flag != 0x800000) || zero != 0 { return Err(Error::new(ErrorKind::InvalidData, "Binary_San: unknown magic")); }
            prev = offset as i64;
            i += 1;
        }
        Ok(Self { frames, tracks, stride })
    }
}

impl IHaveMetaInfo for Binary_San {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(Some("Binary_San".into()), Tag::None, vec![
            MetaInfo::new(Some(format!("Frames: {}", self.frames)), Tag::None, vec![], false),
            MetaInfo::new(Some(format!("Tracks: {}", self.tracks)), Tag::None, vec![], false),
            MetaInfo::new(Some(format!("Stride: {}", self.stride)), Tag::None, vec![], false),
        ], false),
    ] }
}

// #endregion

// Soul Reaver remaster SRM. Magic SRM and version 1. A material byte is 1-based.
// UV is u/255 and 1-(v/255). Faces are stored reversed. Positions stay as stored.

// #region Binary_Srm

#[derive(Clone)]
pub struct Binary_Srm {
    pub Materials: Vec<String>,
    pub Textures: Vec<String>,
    pub Positions: Vec<Vec3>,
    pub UVs: Vec<Vec2>,
    pub Indices: Vec<i32>,
    pub Ranges: Vec<(i32, i32)>,
}

impl Binary_Srm {
    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let path = f.path.clone();
            let mut bin = Self::new(r, f.fileSize)?;
            bin.fixTexturePaths(s, &path)?;
            Ok(Tag::Info(Arc::new(bin)))
        })
    }

    pub fn new(r: &mut Stream, fileSize: i64) -> io::Result<Self> {
        if fileSize < 8 || fileSize > i32::MAX as i64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Srm: unknown magic")); }
        let raw = r.readBytes(fileSize as usize)?;
        if raw.len() != fileSize as usize { return Err(Error::new(ErrorKind::InvalidData, "Binary_Srm: unknown magic")); }
        if &raw[0..3] != b"SRM" { return Err(Error::new(ErrorKind::InvalidData, "Binary_Srm: unknown magic")); }
        if raw[3] != 1 { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Srm: version {}", raw[3]))); }
        let mut p = 4usize;
        let shaders = srmU32(&raw, &mut p)?;
        let skip = (shaders as u64).checked_mul(44).ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Srm: truncated"))?;
        srmNeed(&raw, p, skip)?;
        p += skip as usize;
        let nTex = srmU32(&raw, &mut p)?;
        if nTex > 100000 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Srm: truncated")); }
        let mut materials = Vec::with_capacity(nTex as usize);
        let mut textures = Vec::with_capacity(nTex as usize);
        for _ in 0..nTex {
            srmNeed(&raw, p, 32)?;
            materials.push(texName(&raw, p));
            textures.push(String::new());
            p += 32;
        }
        let extra = srmU32(&raw, &mut p)?;
        let bones = 32u64 + extra as u64;
        let boneBytes = bones.checked_mul(48).ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Srm: truncated"))?;
        srmNeed(&raw, p, boneBytes)?;
        p += boneBytes as usize;
        srmNeed(&raw, p, 4)?;
        if u32::from_le_bytes(raw[p..p + 4].try_into().unwrap()) == 0x80000000 { p += 4; }
        srmNeed(&raw, p, 128)?;
        p += 128;
        let nVert = srmU32(&raw, &mut p)?;
        let faceCount = srmU32(&raw, &mut p)?;
        if faceCount % 3 != 0 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Srm: truncated")); }
        let body = (nVert as u64).checked_mul(32).and_then(|n| n.checked_add((faceCount as u64).checked_mul(2)?))
            .ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Srm: truncated"))?;
        if p as u64 + body != raw.len() as u64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Srm: truncated")); }
        let mut positions = Vec::with_capacity(nVert as usize);
        let mut uvs = Vec::with_capacity(nVert as usize);
        let mut mats = Vec::with_capacity(nVert as usize);
        for _ in 0..nVert {
            let x = f32::from_le_bytes(raw[p..p + 4].try_into().unwrap());
            let y = f32::from_le_bytes(raw[p + 4..p + 8].try_into().unwrap());
            let z = f32::from_le_bytes(raw[p + 8..p + 12].try_into().unwrap());
            positions.push(Vec3::new(x, y, z));
            mats.push(raw[p + 19]);
            uvs.push(Vec2::new(raw[p + 23] as f32 / 255.0, 1.0 - raw[p + 27] as f32 / 255.0));
            p += 32;
        }
        let mut groups = vec![Vec::new(); nTex as usize];
        let faces = faceCount / 3;
        for _ in 0..faces {
            let a = u16::from_le_bytes(raw[p..p + 2].try_into().unwrap());
            let b = u16::from_le_bytes(raw[p + 2..p + 4].try_into().unwrap());
            let c = u16::from_le_bytes(raw[p + 4..p + 6].try_into().unwrap());
            p += 6;
            if u32::from(a) >= nVert || u32::from(b) >= nVert || u32::from(c) >= nVert {
                return Err(Error::new(ErrorKind::InvalidData, "Binary_Srm: index"));
            }
            let mat = mats[a as usize];
            if mat < 1 || u32::from(mat) > nTex { return Err(Error::new(ErrorKind::InvalidData, "Binary_Srm: material")); }
            let g = &mut groups[(mat - 1) as usize];
            g.push(c as i32);
            g.push(b as i32);
            g.push(a as i32);
        }
        let mut indices = Vec::new();
        let mut ranges = Vec::with_capacity(nTex as usize);
        for g in &groups {
            ranges.push((indices.len() as i32, g.len() as i32));
            indices.extend_from_slice(g);
        }
        Ok(Self { Materials: materials, Textures: textures, Positions: positions, UVs: uvs, Indices: indices, Ranges: ranges })
    }

    pub fn fixTexturePaths(&mut self, source: &dyn Archive, modelPath: &str) -> io::Result<()> {
        let disc = srmDisc(modelPath);
        let arcName = source.base().name.clone();
        for i in 0..self.Materials.len() {
            let stem = self.Materials[i].clone();
            let mut hit = None;
            if !stem.is_empty() && !srmDigits(&stem) {
                for candidate in srmCandidates(&disc, &stem) {
                    if source.contains(&Tag::Str(candidate.clone()))? { hit = Some(candidate); break; }
                }
            }
            let fallback = if !stem.is_empty() && !srmDigits(&stem) { srmTex(&disc, &stem, "_D.DDS") } else { String::new() };
            self.Textures[i] = match hit {
                Some(h) if !arcName.is_empty() => format!("{arcName}:{h}"),
                Some(h) => h,
                None => fallback,
            };
        }
        Ok(())
    }
}

fn srmNeed(raw: &[u8], p: usize, n: u64) -> io::Result<()> {
    match (p as u64).checked_add(n) {
        Some(end) if end <= raw.len() as u64 => Ok(()),
        _ => Err(Error::new(ErrorKind::InvalidData, "Binary_Srm: truncated")),
    }
}

fn srmU32(raw: &[u8], p: &mut usize) -> io::Result<u32> {
    srmNeed(raw, *p, 4)?;
    let v = u32::from_le_bytes(raw[*p..*p + 4].try_into().unwrap());
    *p += 4;
    Ok(v)
}

fn srmDisc(path: &str) -> String {
    if path.is_empty() { return String::new(); }
    let norm = path.replace('\\', "/");
    let dir = match norm.rfind('/') { Some(slash) => &norm[..slash], None => "" };
    match dir.rfind('/') { Some(up) => dir[..up].to_string(), None => String::new() }
}

fn srmTex(disc: &str, stem: &str, suffix: &str) -> String {
    let name = format!("TEX/{stem}{suffix}");
    if disc.is_empty() { name } else { format!("{disc}/{name}") }
}

fn srmCandidates(disc: &str, stem: &str) -> [String; 4] {
    [srmTex(disc, stem, "_D.DDS"), srmTex(disc, stem, "_D.dds"), srmTex(disc, stem, ".DDS"), srmTex(disc, stem, ".dds")]
}

fn srmDigits(s: &str) -> bool {
    s.bytes().all(|c| (b'0'..=b'9').contains(&c))
}

fn texName(raw: &[u8], p: usize) -> String {
    let mut n = 0usize;
    while n < 31 && raw[p + n] != 0 && raw[p + n] < 128 { n += 1; }
    String::from_utf8(raw[p..p + n].to_vec()).unwrap_or_default()
}

fn srmStem(path: &str) -> String {
    let name = path.rsplit(['\\', '/']).next().unwrap_or("");
    name.rsplit_once('.').map(|(s, _)| s.to_string()).unwrap_or_else(|| name.to_string())
}

impl IHaveMetaInfo for Binary_Srm {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let name = match file { Some(f) => srmStem(&f.path), None => "srm".into() };
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Object".into(), name, value: Tag::Info(Arc::new(self.clone())), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Binary_Srm".into()), Tag::None, vec![
                MetaInfo::new(Some(format!("Vertices: {}", self.Positions.len())), Tag::None, vec![], false),
                MetaInfo::new(Some(format!("Triangles: {}", self.Indices.len() / 3)), Tag::None, vec![], false),
                MetaInfo::new(Some(format!("Textures: {}", self.Materials.len())), Tag::None, vec![], false),
            ], false),
        ]
    }
}

// #endregion
