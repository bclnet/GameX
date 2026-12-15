// PORT-SOURCE: Families/GameX.EA/Formats/Criterion+RenderWare/Binary.cs
// PORT-SHA: e05674c847cce042
// PORT-STATUS: partial
//
// GTA III / Vice City version 1 is the directory-at-end form: the sibling .dir has no header and is read to its last byte.
// San Andreas version 2 starts with VER2, then the count, then the entries. A sector is 2048 bytes.
// Bad magic or a short directory throws. readData returns one entry and does not read the rest of the img.
// Binary_Txd reads a platform-8 texture dictionary. Binary_Dff reads a clump. Binary_Col reads COLL version 1.
// Binary_Ifp reads ANPK. Binary_Ide and Binary_Ipl read the text sections. Binary_Gxt reads a TABL file.
// Binary_Scm reads a Vice City main.scm header. Offsets are file offsets. Opcodes are not decoded.
// Binary_Handling reads handling.cfg. A line whose first character is ; is a comment, and ;the end stops the file.
// Binary_Water reads water.dat. A line whose first character is ; is a comment, and a line whose first character is * stops the file.
// Binary_Weapon reads weapon.dat. A line whose first character is # is a comment, and ENDWEAPONDATA stops the file.
// Binary_Zone reads a .zon section. A row is a name, a type, two corners, and a level. end closes it.
// Binary_Sdt reads sfx.SDT. The PCM is the sibling .RAW, and each sound is returned as 0000.wav.
// Binary_Adf reads a .adf radio file. Each byte is XOR 0x22 and the result is an MP3.
// The hash stays until those readers match C# and cargo has compiled this file.

use std::any::Any;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::path::Path;
use std::sync::{Arc, LazyLock, Mutex, Weak};
use gamex::binary::{ArcBinary, Archive, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};
use glam::{Vec2, Vec3, Vec4};
use openx_gfx::gfx::{AnyArc, ITexture, TextureAsBytes};
use openx_gfx::gfx_texture::{TextureFlags, TextureFormat, TexturePixel};
use openx_vfx::vfx::VfsRead;

const SECTOR: u64 = 2048;

// #region Binary_RenderWare

pub struct Binary_RenderWare;

impl Binary_RenderWare {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_RenderWare));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_RenderWare {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            if length < 4 { return Err(badMagic()); }
            let magic = take(r, 4).map_err(|_| badMagic())?;
            let files = if magic.as_slice() == b"VER2" { readVer2(r, length)? } else { readDir(source, length)? };
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            let size = file.packedSize;
            if file.offset < 0 || size < 0 || size > i32::MAX as i64 || file.offset as u64 > length || size as u64 > length - file.offset as u64 {
                return Err(shortDirectory());
            }
            r.seek(SeekFrom::Start(file.offset as u64))?;
            let buf = take(r, size as usize)?;
            Ok(Some(Box::new(Cursor::new(buf)) as Stream))
        })
    }
}

fn readVer2(r: &mut dyn VfsRead, length: u64) -> io::Result<Vec<Arc<FileSource>>> {
    if length < 8 { return Err(shortDirectory()); }
    let count = readU32(r)?;
    if count > i32::MAX as u32 || 8 + count as u64 * 32 > length { return Err(shortDirectory()); }
    let mut files = Vec::with_capacity(count as usize);
    for i in 0..count {
        let offset = readU32(r)?;
        let streaming = readU16(r)?;
        let stored = readU16(r)?;
        let name = take(r, 24)?;
        let storedSectors = if stored != 0 { stored } else { streaming };
        let logicalSectors = if streaming != 0 { streaming } else { stored };
        files.push(entry(i as i32, &name, offset, logicalSectors, storedSectors, length)?);
    }
    Ok(files)
}

fn readDir(source: &BinaryArchive, imgLength: u64) -> io::Result<Vec<Arc<FileSource>>> {
    let path = dirOf(&source.base.binPath).ok_or_else(badMagic)?;
    let bytes = if Path::new(&path).is_file() {
        std::fs::read(&path)?
    } else if source.base.vfx.fileExists(&path) {
        let mut s = source.base.vfx.open(&path).ok_or_else(badMagic)?;
        let mut buf = Vec::new();
        s.read_to_end(&mut buf)?;
        buf
    } else {
        return Err(badMagic());
    };
    let length = bytes.len() as u64;
    if length == 0 || length % 32 != 0 || length / 32 > i32::MAX as u64 { return Err(shortDirectory()); }
    let count = (length / 32) as usize;
    let mut r = Cursor::new(bytes);
    let mut files = Vec::with_capacity(count);
    for i in 0..count {
        let offset = readU32(&mut r)?;
        let size = readU32(&mut r)?;
        let name = take(&mut r, 24)?;
        files.push(entry(i as i32, &name, offset, size, size, imgLength)?);
    }
    Ok(files)
}

fn entry(id: i32, name: &[u8], sector: u32, logical: u32, stored: u32, imgLength: u64) -> io::Result<Arc<FileSource>> {
    let offset = sector as u64 * SECTOR;
    let packed = stored as u64 * SECTOR;
    if offset > imgLength || packed > imgLength - offset { return Err(shortDirectory()); }
    Ok(Arc::new(FileSource {
        id,
        path: nameOf(name),
        offset: offset as i64,
        fileSize: logical as u64 as i64 * SECTOR as i64,
        packedSize: packed as i64,
        ..Default::default()
    }))
}

fn nameOf(raw: &[u8]) -> String {
    let n = raw.iter().position(|b| *b == 0).unwrap_or(raw.len());
    raw[..n].iter().map(|b| if *b < 128 { *b as char } else { '?' }).collect()
}

fn dirOf(path: &str) -> Option<String> {
    if path.is_empty() { return None; }
    let sep = path.rfind(['/', '\\']).map(|i| i + 1).unwrap_or(0);
    let name = &path[sep..];
    let stem = match name.rfind('.') { Some(dot) => &name[..dot], None => name };
    Some(format!("{}{stem}.dir", &path[..sep]))
}

fn readU16(r: &mut dyn VfsRead) -> io::Result<u32> {
    let b = take(r, 2)?;
    Ok(u16::from_le_bytes([b[0], b[1]]) as u32)
}

fn readU32(r: &mut dyn VfsRead) -> io::Result<u32> {
    let b = take(r, 4)?;
    Ok(u32::from_le_bytes([b[0], b[1], b[2], b[3]]))
}

fn take(r: &mut dyn VfsRead, n: usize) -> io::Result<Vec<u8>> {
    let mut buf = vec![0u8; n];
    r.read_exact(&mut buf).map_err(|_| shortDirectory())?;
    Ok(buf)
}

fn streamLen(r: &mut dyn VfsRead) -> io::Result<u64> {
    let pos = r.stream_position()?;
    let end = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(end)
}

fn badMagic() -> Error { Error::new(ErrorKind::InvalidData, "Binary_RenderWare: bad magic") }
fn shortDirectory() -> Error { Error::new(ErrorKind::InvalidData, "Binary_RenderWare: short directory") }

// #endregion

// Vice City sound bank. sfx.SDT is 20-byte records and the PCM is the sibling .RAW.
// A record is offset, size, sample rate, loop start, and loop end. Loop end 0xFFFFFFFF is no loop.
// A loop end past the sample is stored. Each sound is named 0000.wav and returned as 16-bit mono PCM.

// #region Binary_Sdt

pub struct Binary_Sdt;

impl Binary_Sdt {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Sdt));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Sdt {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            if length == 0 || length % 20 != 0 || length > i32::MAX as u64 { return Err(sdtTruncated()); }
            r.seek(SeekFrom::Start(0))?;
            let mut data = vec![0u8; length as usize];
            r.read_exact(&mut data).map_err(|_| sdtTruncated())?;
            source.setFiles(Some(sdtFiles(&data, rawLength(source)?)?));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let tag = file.tag.asBytes().ok_or_else(sdtTruncated)?;
            if tag.len() < 12 { return Err(sdtTruncated()); }
            let rate = u32::from_le_bytes(tag[0..4].try_into().unwrap());
            let size = file.packedSize;
            if file.offset < 0 || size <= 0 || size > i32::MAX as i64 { return Err(sdtTruncated()); }
            let pcm = readRawAt(source, file.offset as u64, size as usize)?;
            Ok(Some(Box::new(Cursor::new(sdtWav(&pcm, rate)?)) as Stream))
        })
    }
}

fn sdtFiles(sdt: &[u8], rawLength: u64) -> io::Result<Vec<Arc<FileSource>>> {
    if sdt.is_empty() || sdt.len() % 20 != 0 || sdt.len() / 20 > i32::MAX as usize { return Err(sdtTruncated()); }
    let count = sdt.len() / 20;
    let mut files = Vec::with_capacity(count);
    for i in 0..count {
        let o = i * 20;
        let offset = u32::from_le_bytes(sdt[o..o + 4].try_into().unwrap());
        let size = u32::from_le_bytes(sdt[o + 4..o + 8].try_into().unwrap());
        let rate = u32::from_le_bytes(sdt[o + 8..o + 12].try_into().unwrap());
        let loopStart = u32::from_le_bytes(sdt[o + 12..o + 16].try_into().unwrap());
        let loopEnd = u32::from_le_bytes(sdt[o + 16..o + 20].try_into().unwrap());
        if size == 0 || size % 2 != 0 || rate == 0 || size > i32::MAX as u32 { return Err(sdtTruncated()); }
        if offset as u64 > rawLength || size as u64 > rawLength - offset as u64 { return Err(sdtTruncated()); }
        let mut tag = Vec::with_capacity(12);
        tag.extend(rate.to_le_bytes());
        tag.extend(loopStart.to_le_bytes());
        tag.extend(loopEnd.to_le_bytes());
        files.push(Arc::new(FileSource {
            id: i as i32,
            path: format!("{:04}.wav", i),
            offset: offset as i64,
            fileSize: 44 + size as i64,
            packedSize: size as i64,
            tag: Tag::Bytes(tag),
            ..Default::default()
        }));
    }
    Ok(files)
}

fn sdtWav(pcm: &[u8], rate: u32) -> io::Result<Vec<u8>> {
    if rate == 0 || rate > 0x7FFFFFFF || pcm.len() > i32::MAX as usize - 44 { return Err(sdtTruncated()); }
    let mut wav = Vec::with_capacity(44 + pcm.len());
    wav.extend(b"RIFF");
    wav.extend((36 + pcm.len() as u32).to_le_bytes());
    wav.extend(b"WAVE");
    wav.extend(b"fmt ");
    wav.extend(16u32.to_le_bytes());
    wav.extend(1u16.to_le_bytes());
    wav.extend(1u16.to_le_bytes());
    wav.extend(rate.to_le_bytes());
    wav.extend((rate * 2).to_le_bytes());
    wav.extend(2u16.to_le_bytes());
    wav.extend(16u16.to_le_bytes());
    wav.extend(b"data");
    wav.extend((pcm.len() as u32).to_le_bytes());
    wav.extend(pcm);
    Ok(wav)
}

fn rawLength(source: &BinaryArchive) -> io::Result<u64> {
    let path = rawOf(&source.base.binPath).ok_or_else(sdtTruncated)?;
    if Path::new(&path).is_file() { return std::fs::metadata(&path).map(|m| m.len()).map_err(|_| sdtTruncated()); }
    if source.base.vfx.fileExists(&path) {
        let mut opened = source.base.vfx.open(&path).ok_or_else(sdtTruncated)?;
        return opened.seek(SeekFrom::End(0)).map_err(|_| sdtTruncated());
    }
    Err(sdtTruncated())
}

fn readRawAt(source: &BinaryArchive, offset: u64, size: usize) -> io::Result<Vec<u8>> {
    let path = rawOf(&source.base.binPath).ok_or_else(sdtTruncated)?;
    let mut buf = vec![0u8; size];
    if Path::new(&path).is_file() {
        let mut file = std::fs::File::open(&path).map_err(|_| sdtTruncated())?;
        file.seek(SeekFrom::Start(offset)).map_err(|_| sdtTruncated())?;
        file.read_exact(&mut buf).map_err(|_| sdtTruncated())?;
        return Ok(buf);
    }
    if source.base.vfx.fileExists(&path) {
        let mut opened = source.base.vfx.open(&path).ok_or_else(sdtTruncated)?;
        opened.seek(SeekFrom::Start(offset)).map_err(|_| sdtTruncated())?;
        opened.read_exact(&mut buf).map_err(|_| sdtTruncated())?;
        return Ok(buf);
    }
    Err(sdtTruncated())
}

fn rawOf(path: &str) -> Option<String> {
    if path.is_empty() { return None; }
    let sep = path.rfind(['/', '\\']).map(|i| i + 1).unwrap_or(0);
    let name = &path[sep..];
    let stem = match name.rfind('.') { Some(dot) => &name[..dot], None => name };
    Some(format!("{}{stem}.RAW", &path[..sep]))
}

fn sdtTruncated() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Sdt: truncated") }

// #endregion

// Vice City radio. Each byte is XOR 0x22. The result is an MP3. A short file is truncated.
// A header that is not an MPEG frame is bad magic. KCHAT and VCPR keep a 128-byte ID3v1 tag.

// #region Binary_Adf

#[derive(Clone, Debug)]
pub struct Binary_Adf {
    pub Data: Vec<u8>,
    pub Version: i32,
    pub Layer: i32,
    pub BitRate: i32,
    pub SampleRate: i32,
    pub Channels: i32,
}

impl Binary_Adf {
    const Rate1L1: [i32; 16] = [0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448, 0];
    const Rate1L2: [i32; 16] = [0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384, 0];
    const Rate1L3: [i32; 16] = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0];
    const Rate2L1: [i32; 16] = [0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256, 0];
    const Rate2: [i32; 16] = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0];
    const Sr1: [i32; 3] = [44100, 48000, 32000];
    const Sr2: [i32; 3] = [22050, 24000, 16000];
    const Sr25: [i32; 3] = [11025, 12000, 8000];

    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(data)?)))
        })
    }

    pub fn read(mut data: Vec<u8>) -> io::Result<Self> {
        if data.len() < 4 { return Err(adfTrunc()); }
        for b in &mut data { *b ^= 0x22; }
        let mut adf = Self::header(&data)?;
        adf.Data = data;
        Ok(adf)
    }

    fn header(data: &[u8]) -> io::Result<Self> {
        let verBits = (data[1] >> 3) & 3;
        let layerBits = (data[1] >> 1) & 3;
        if data[0] != 0xFF || (data[1] & 0xE0) != 0xE0 || verBits == 1 || layerBits == 0 { return Err(adfMagic()); }
        let version = if verBits == 3 { 1 } else if verBits == 2 { 2 } else { 25 };
        let layer = if layerBits == 3 { 1 } else if layerBits == 2 { 2 } else { 3 };
        let index = ((data[2] >> 4) & 15) as usize;
        let sr = ((data[2] >> 2) & 3) as usize;
        if index == 0 || index == 15 || sr == 3 { return Err(adfMagic()); }
        let table = if version == 1 { if layer == 1 { &Self::Rate1L1 } else if layer == 2 { &Self::Rate1L2 } else { &Self::Rate1L3 } } else if layer == 1 { &Self::Rate2L1 } else { &Self::Rate2 };
        let rates = if version == 1 { &Self::Sr1 } else if version == 2 { &Self::Sr2 } else { &Self::Sr25 };
        Ok(Self { Data: Vec::new(), Version: version, Layer: layer, BitRate: table[index], SampleRate: rates[sr], Channels: if ((data[3] >> 6) & 3) == 3 { 1 } else { 2 } })
    }
}

impl IHaveMetaInfo for Binary_Adf {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let name = match file {
            Some(f) => f.path.rsplit(['\\', '/']).next().unwrap_or("").to_string(),
            None => String::new(),
        };
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
                type_: "AudioPlayer".into(), name, value: Tag::stream(Box::new(Cursor::new(self.Data.clone()))), tag: Tag::Str(".mp3".into()), ..Default::default()
            })), vec![], false),
            MetaInfo::new(Some("Mpeg".into()), Tag::None, vec![
                metaLine(format!("Version: {}", self.Version)),
                metaLine(format!("Layer: {}", self.Layer)),
                metaLine(format!("BitRate: {}", self.BitRate)),
                metaLine(format!("SampleRate: {}", self.SampleRate)),
                metaLine(format!("Channels: {}", self.Channels)),
            ], false),
        ]
    }
}

fn adfMagic() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Adf: bad magic") }
fn adfTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Adf: truncated") }

// #endregion

// Vice City texture dictionary. A chunk is type, size, library id. Type 22 is the dictionary
// and type 21 is one texture. Platform 8 is D3D8. Compression 1 is DXT1, and 1555 is DXT1A.
// 3 is DXT3 and 5 is DXT5. An 8-bit palette is 1024 bytes of RwRGBA (R, G, B, A).
// Only mip 0 is kept. Any other platform throws.

// #region Binary_Txd

struct TxdFace {
    name: String,
    width: i32,
    height: i32,
    format: (TextureFormat, TexturePixel),
    bytes: Vec<u8>,
}

pub struct Binary_Txd {
    faces: Vec<TxdFace>,
    selectNames: Vec<String>,
    index: Mutex<usize>,
    me: Weak<Binary_Txd>,
}

impl Binary_Txd {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            let mut value = Self::read(&data)?;
            Ok(Tag::Info(Arc::new_cyclic(|w| { value.me = w.clone(); value })))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        if data.len() < 12 { return Err(txdTrunc()); }
        let type_ = u32At(data, 0)?;
        let size = u32At(data, 4)?;
        if type_ != 22 { return Err(txdMagic()); }
        if size > i32::MAX as u32 || 12 + size as usize > data.len() { return Err(txdTrunc()); }
        let end = 12 + size as usize;
        let mut at = 12usize;
        let Some((structType, structBody, structEnd, nextAt)) = nextChunk(data, at, end)? else { return Err(txdTrunc()); };
        if structType != 1 || structEnd - structBody < 4 { return Err(txdTrunc()); }
        at = nextAt;
        let count = u32At(data, structBody)?;
        if count == 0 || count > i32::MAX as u32 || count as usize * 12 > end - at {
            return Err(if count == 0 { txdFormat() } else { txdTrunc() });
        }
        let mut faces = Vec::with_capacity(count as usize);
        while faces.len() < count as usize {
            let Some((child, body, bodyEnd, nextAt)) = nextChunk(data, at, end)? else { return Err(txdTrunc()); };
            at = nextAt;
            if child == 21 { faces.push(readNative(data, body, bodyEnd)?); }
        }
        let selectNames = faces.iter().map(|f| f.name.clone()).collect();
        Ok(Self { faces, selectNames, index: Mutex::new(0), me: Weak::new() })
    }

    /// The face whose name matches, ignoring case. An empty name misses.
    pub fn tryFace(&self, name: &str) -> Option<usize> {
        if name.is_empty() { return None; }
        self.faces.iter().position(|face| face.name.eq_ignore_ascii_case(name))
    }

    pub fn create<T>(&self, _platform: &str, func: impl FnOnce(Box<dyn Any>) -> T) -> io::Result<T> {
        let face = &self.faces[*self.index.lock().unwrap()];
        let packed = TextureAsBytes { bytes: face.bytes.clone(), format: Arc::new(face.format) as AnyArc, spans: vec![0..face.bytes.len()] };
        Ok(func(Box::new(packed)))
    }
}

impl ITexture for Binary_Txd {
    fn width(&self) -> i32 { self.faces[*self.index.lock().unwrap()].width }
    fn height(&self) -> i32 { self.faces[*self.index.lock().unwrap()].height }
    fn depth(&self) -> i32 { 0 }
    fn mipMaps(&self) -> i32 { 1 }
    fn texFlags(&self) -> TextureFlags { TextureFlags::empty() }
    fn create(&self, platform: &str, func: &mut dyn FnMut(&dyn Any)) -> io::Result<()> { Self::create(self, platform, |x| func(&*x)) }
    fn maxId(&self) -> i32 { self.faces.len() as i32 }
    fn select(&self, id: i32) { if id >= 0 && (id as usize) < self.faces.len() { *self.index.lock().unwrap() = id as usize; } }
}

impl IHaveMetaInfo for Binary_Txd {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let index = *self.index.lock().unwrap();
        let face = &self.faces[index];
        let name = match file {
            Some(f) => f.path.rsplit(['\\', '/']).next().unwrap_or("").to_string(),
            None => String::new(),
        };
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Texture".into(), name, value: thisTexture(&self.me), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Texture".into()), Tag::None, vec![
                metaLine(format!("Count: {}", self.faces.len())),
                metaLine(format!("Name: {}", face.name)),
                metaLine(format!("Format: {}", formatName(face.format.0))),
                metaLine(format!("Width: {}", face.width)),
                metaLine(format!("Height: {}", face.height)),
            ], false),
        ]
    }
}

fn thisTexture(me: &Weak<Binary_Txd>) -> Tag { me.upgrade().map_or(Tag::None, |s| Tag::Texture(s)) }
fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

fn readNative(data: &[u8], mut at: usize, end: usize) -> io::Result<TxdFace> {
    let mut native: Option<&[u8]> = None;
    while let Some((child, body, bodyEnd, nextAt)) = nextChunk(data, at, end)? {
        at = nextAt;
        if child == 1 && native.is_none() { native = Some(&data[body..bodyEnd]); }
    }
    let native = native.ok_or_else(txdTrunc)?;
    if native.len() < 88 { return Err(txdTrunc()); }
    if u32At(native, 0)? != 8 { return Err(txdPlatform()); }
    let name = cString(native, 8, 32);
    let raster = u32At(native, 72)?;
    let width = u16At(native, 80)?;
    let height = u16At(native, 82)?;
    let levels = native[85];
    let compression = native[87];
    if width == 0 || height == 0 || levels == 0 { return Err(txdFormat()); }
    let mut cursor = 88usize;
    let mut palette: Option<&[u8]> = None;
    if raster & 0x2000 != 0 { let (p, n) = takeAt(native, cursor, 1024)?; palette = Some(p); cursor = n; }
    else if raster & 0x4000 != 0 { let (p, n) = takeAt(native, cursor, 64)?; palette = Some(p); cursor = n; }
    let mut level0: Option<&[u8]> = None;
    for i in 0..levels {
        if native.len() - cursor < 4 { return Err(txdTrunc()); }
        let n = u32At(native, cursor)?;
        cursor += 4;
        let (bytes, next) = takeAt(native, cursor, if n > i32::MAX as u32 { usize::MAX } else { n as usize })?;
        cursor = next;
        if i == 0 { level0 = Some(bytes); }
    }
    let (format, bytes) = decode(raster, compression, width, height, palette, level0.unwrap())?;
    Ok(TxdFace { name, width: width as i32, height: height as i32, format, bytes })
}

fn decode(raster: u32, compression: u8, width: u16, height: u16, palette: Option<&[u8]>, level0: &[u8]) -> io::Result<((TextureFormat, TexturePixel), Vec<u8>)> {
    let blocks = ((width as u64 + 3) / 4) * ((height as u64 + 3) / 4);
    let count = width as u64 * height as u64;
    if count == 0 || count > i32::MAX as u64 / 4 { return Err(txdFormat()); }
    let format = match compression {
        1 => if raster & 0x0F00 == 0x0100 { TextureFormat::DXT1A } else { TextureFormat::DXT1 },
        3 => TextureFormat::DXT3,
        5 => TextureFormat::DXT5,
        0 => TextureFormat::RGBA32,
        _ => return Err(txdFormat()),
    };
    if compression != 0 {
        let expect = blocks * if compression == 1 { 8 } else { 16 };
        if expect > i32::MAX as u64 || level0.len() as u64 != expect { return Err(txdFormat()); }
        return Ok(((format, TexturePixel::Unknown), level0.to_vec()));
    }
    if let Some(palette) = palette {
        let pal8 = raster & 0x2000 != 0;
        let expect = if pal8 { count } else { (count + 1) / 2 };
        if level0.len() as u64 != expect { return Err(txdFormat()); }
        return Ok(((format, TexturePixel::Unknown), expandPalette(palette, level0, count as usize, pal8)?));
    }
    Ok(((format, TexturePixel::Unknown), expandRaw(raster, level0, count as usize)?))
}

fn expandPalette(palette: &[u8], indices: &[u8], count: usize, pal8: bool) -> io::Result<Vec<u8>> {
    let mut px = vec![0u8; count * 4];
    for i in 0..count {
        let index = if pal8 { indices[i] } else if i & 1 == 0 { indices[i / 2] & 0xF } else { indices[i / 2] >> 4 };
        let p = index as usize * 4;
        if p + 4 > palette.len() { return Err(txdFormat()); }
        let d = i * 4;
        px[d] = palette[p];
        px[d + 1] = palette[p + 1];
        px[d + 2] = palette[p + 2];
        px[d + 3] = palette[p + 3];
    }
    Ok(px)
}

fn expandRaw(raster: u32, src: &[u8], count: usize) -> io::Result<Vec<u8>> {
    let mut px = vec![0u8; count * 4];
    let format = raster & 0x0F00;
    if format == 0x0500 {
        if src.len() != count * 4 { return Err(txdFormat()); }
        for i in 0..count { let s = i * 4; px[s] = src[s + 2]; px[s + 1] = src[s + 1]; px[s + 2] = src[s]; px[s + 3] = src[s + 3]; }
    } else if format == 0x0600 {
        if src.len() != count * 3 { return Err(txdFormat()); }
        for i in 0..count { let s = i * 3; let d = i * 4; px[d] = src[s + 2]; px[d + 1] = src[s + 1]; px[d + 2] = src[s]; px[d + 3] = 255; }
    } else if format == 0x0200 || format == 0x0100 || format == 0x0300 {
        if src.len() != count * 2 { return Err(txdFormat()); }
        for i in 0..count {
            let c = src[i * 2] as u32 | ((src[i * 2 + 1] as u32) << 8);
            let d = i * 4;
            if format == 0x0200 { px[d] = scale5((c >> 11) & 31); px[d + 1] = scale6((c >> 5) & 63); px[d + 2] = scale5(c & 31); px[d + 3] = 255; }
            else if format == 0x0100 { px[d] = scale5((c >> 10) & 31); px[d + 1] = scale5((c >> 5) & 31); px[d + 2] = scale5(c & 31); px[d + 3] = (((c >> 15) & 1) * 255) as u8; }
            else { px[d] = (((c >> 8) & 15) * 17) as u8; px[d + 1] = (((c >> 4) & 15) * 17) as u8; px[d + 2] = ((c & 15) * 17) as u8; px[d + 3] = (((c >> 12) & 15) * 17) as u8; }
        }
    } else { return Err(txdFormat()); }
    Ok(px)
}

fn scale5(v: u32) -> u8 { ((v << 3) | (v >> 2)) as u8 }
fn scale6(v: u32) -> u8 { ((v << 2) | (v >> 4)) as u8 }
fn formatName(type_: TextureFormat) -> &'static str {
    match type_ {
        TextureFormat::DXT1 => "DXT1", TextureFormat::DXT1A => "DXT1A", TextureFormat::DXT3 => "DXT3", TextureFormat::DXT5 => "DXT5", TextureFormat::RGBA32 => "RGBA32", _ => "Texture",
    }
}
fn cString(raw: &[u8], at: usize, n: usize) -> String {
    let end = raw[at..at + n].iter().position(|b| *b == 0).unwrap_or(n);
    raw[at..at + end].iter().map(|b| if *b < 128 { *b as char } else { '?' }).collect()
}
fn nextChunk(data: &[u8], at: usize, end: usize) -> io::Result<Option<(u32, usize, usize, usize)>> {
    if end - at < 12 { return Ok(None); }
    let type_ = u32At(data, at)?;
    let size = u32At(data, at + 4)?;
    if size > i32::MAX as u32 || at + 12 + size as usize > end { return Err(txdTrunc()); }
    let body = at + 12;
    let bodyEnd = body + size as usize;
    Ok(Some((type_, body, bodyEnd, bodyEnd)))
}
fn takeAt(data: &[u8], at: usize, n: usize) -> io::Result<(&[u8], usize)> {
    if n > data.len() || at > data.len() - n { return Err(txdTrunc()); }
    Ok((&data[at..at + n], at + n))
}
fn u32At(data: &[u8], at: usize) -> io::Result<u32> {
    if at > data.len() || data.len() - at < 4 { return Err(txdTrunc()); }
    Ok(u32::from_le_bytes([data[at], data[at + 1], data[at + 2], data[at + 3]]))
}
fn u16At(data: &[u8], at: usize) -> io::Result<u16> {
    if at > data.len() || data.len() - at < 2 { return Err(txdTrunc()); }
    Ok(u16::from_le_bytes([data[at], data[at + 1]]))
}
fn txdTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Txd: truncated") }
fn txdMagic() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Txd: bad magic") }
fn txdPlatform() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Txd: platform") }
fn txdFormat() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Txd: format") }

// #endregion

// #region Binary_Dff

#[derive(Clone, Debug)]
pub struct Binary_Dff {
    pub Version: i32,
    pub Frames: Vec<DffFrame>,
    pub Geoms: Vec<DffGeom>,
    pub Atomics: Vec<DffAtomic>,
    pub BinPath: String,
}

#[derive(Clone, Debug)]
pub struct DffFrame {
    pub Right: Vec3,
    pub Up: Vec3,
    pub At: Vec3,
    pub Pos: Vec3,
    pub Parent: i32,
    pub Flags: u32,
}

#[derive(Clone, Debug, Default)]
pub struct DffMaterial {
    pub Texture: String,
    pub Color: u32,
}

#[derive(Clone, Debug, Default)]
pub struct DffGeom {
    pub Flags: u32,
    pub Version: i32,
    pub Positions: Vec<Vec3>,
    pub Normals: Vec<Vec3>,
    pub UVs: Vec<Vec2>,
    pub Indices: Vec<i32>,
    pub MatIds: Vec<i32>,
    pub Materials: Vec<DffMaterial>,
}

#[derive(Clone, Debug, Default)]
pub struct DffAtomic {
    pub Frame: i32,
    pub Geom: i32,
    pub Flags: u32,
}

impl Binary_Dff {
    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            let mut dff = Self::read(&data)?;
            dff.BinPath = f.path.clone();
            Ok(Tag::Info(Arc::new(dff)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        if data.len() < 12 { return Err(dffTrunc()); }
        let Some((type_, body, bodyEnd, _, lib)) = dffNext(data, 0, data.len())? else { return Err(dffTrunc()); };
        if type_ != 16 { return Err(dffMagic()); }
        let mut at = body;
        let mut frames = Vec::new();
        let mut geoms = Vec::new();
        let mut atomics = Vec::new();
        while let Some((child, childBody, childEnd, nextAt, _)) = dffNext(data, at, bodyEnd)? {
            at = nextAt;
            if child == 14 { frames.extend(dffReadFrames(data, childBody, childEnd)?); }
            else if child == 26 { geoms.extend(dffReadGeomList(data, childBody, childEnd)?); }
            else if child == 20 { atomics.push(dffReadAtomic(data, childBody, childEnd)?); }
        }
        Ok(Self { Version: dffVersion(lib), Frames: frames, Geoms: geoms, Atomics: atomics, BinPath: String::new() })
    }
}

impl IHaveMetaInfo for Binary_Dff {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let verts: usize = self.Geoms.iter().map(|g| g.Positions.len()).sum();
        let tris: usize = self.Geoms.iter().map(|g| g.Indices.len() / 3).sum();
        let name = match file {
            Some(f) => f.path.rsplit(['\\', '/']).next().unwrap_or("dff").to_string(),
            None => "dff".into(),
        };
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Object".into(), name, value: Tag::Info(Arc::new(self.clone())), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Model".into()), Tag::None, vec![
                metaLine(format!("Geometries: {}", self.Geoms.len())),
                metaLine(format!("Frames: {}", self.Frames.len())),
                metaLine(format!("Atomics: {}", self.Atomics.len())),
                metaLine(format!("Vertices: {verts}")),
                metaLine(format!("Triangles: {tris}")),
            ], false),
        ]
    }
}

fn dffReadFrames(data: &[u8], body: usize, end: usize) -> io::Result<Vec<DffFrame>> {
    let Some((type_, st, stEnd, _, _)) = dffNext(data, body, end)? else { return Err(dffTrunc()); };
    if type_ != 1 { return Err(dffTrunc()); }
    let count = dffU32(data, st)? as i32;
    if count < 0 || (count as i64) * 56 + 4 > (stEnd - st) as i64 { return Err(dffTrunc()); }
    let mut frames = Vec::with_capacity(count as usize);
    for i in 0..count as usize {
        let o = st + 4 + i * 56;
        frames.push(DffFrame {
            Right: dffV3(data, o)?, Up: dffV3(data, o + 12)?, At: dffV3(data, o + 24)?, Pos: dffV3(data, o + 36)?,
            Parent: dffI32(data, o + 48)?, Flags: dffU32(data, o + 52)?,
        });
    }
    Ok(frames)
}

fn dffReadGeomList(data: &[u8], body: usize, end: usize) -> io::Result<Vec<DffGeom>> {
    let mut list = Vec::new();
    let mut at = body;
    while let Some((type_, child, childEnd, nextAt, lib)) = dffNext(data, at, end)? {
        at = nextAt;
        if type_ == 15 { list.push(dffReadGeom(data, child, childEnd, dffVersion(lib))?); }
    }
    Ok(list)
}

fn dffReadGeom(data: &[u8], body: usize, end: usize, version: i32) -> io::Result<DffGeom> {
    let mut structured: Option<Vec<u8>> = None;
    let mut structVer = version;
    let mut mats = Vec::new();
    let mut at = body;
    while let Some((type_, child, childEnd, nextAt, lib)) = dffNext(data, at, end)? {
        at = nextAt;
        if type_ == 1 && structured.is_none() { structured = Some(dffSlice(data, child, (childEnd - child) as i32)?); structVer = dffVersion(lib); }
        else if type_ == 8 { mats.extend(dffReadMaterials(data, child, childEnd)?); }
    }
    let Some(structured) = structured else { return Err(dffTrunc()); };
    let mut geom = dffReadGeomStruct(&structured, structVer)?;
    geom.Materials = mats;
    Ok(geom)
}

fn dffReadGeomStruct(st: &[u8], version: i32) -> io::Result<DffGeom> {
    if st.len() < 16 { return Err(dffGeom()); }
    let flags = dffU32(st, 0)?;
    let numTri = dffU32(st, 4)? as i32;
    let numVert = dffU32(st, 8)? as i32;
    let numMorph = dffU32(st, 12)? as i32;
    let mut geom = DffGeom { Flags: flags, Version: version, ..Default::default() };
    if (flags & 0x01000000) != 0 || numTri < 0 || numVert < 0 || numMorph < 0 {
        if (flags & 0x01000000) != 0 { return Ok(geom); }
        return Err(dffGeom());
    }
    let mut o = 16usize;
    if version < 0x34000 { o = dffSkip(st, o, 12)?; }
    if (flags & 8) != 0 { o = dffSkip(st, o, (numVert as i64) * 4)?; }
    if (flags & 4) != 0 {
        o = dffSkip(st, o, (numVert as i64) * 8)?;
        let u = o - (numVert as usize) * 8;
        let mut uvs = Vec::with_capacity(numVert as usize);
        for i in 0..numVert as usize { uvs.push(Vec2::new(dffF32(st, u + i * 8)?, dffF32(st, u + i * 8 + 4)?)); }
        geom.UVs = uvs;
    }
    if (flags & 0x80) != 0 { o = dffSkip(st, o, (numVert as i64) * 8)?; }
    o = dffSkip(st, o, (numTri as i64) * 8)?;
    let mut tri = o - (numTri as usize) * 8;
    let mut indices = Vec::with_capacity((numTri as usize) * 3);
    let mut mats = Vec::with_capacity(numTri as usize);
    for _ in 0..numTri {
        let v2 = dffU16(st, tri)? as i32;
        let v1 = dffU16(st, tri + 2)? as i32;
        let mat = dffU16(st, tri + 4)? as i32;
        let v3 = dffU16(st, tri + 6)? as i32;
        tri += 8;
        if v1 >= numVert || v2 >= numVert || v3 >= numVert { return Err(dffGeom()); }
        indices.extend([v2, v1, v3]);
        mats.push(mat);
    }
    geom.Indices = indices;
    geom.MatIds = mats;
    let mut pos = Vec::new();
    let mut nrm = Vec::new();
    for m in 0..numMorph {
        o = dffSkip(st, o, 16)?;
        o = dffSkip(st, o, 8)?;
        let hasV = dffI32(st, o - 8)?;
        let hasN = dffI32(st, o - 4)?;
        if (hasV != 0 && hasV != 1) || (hasN != 0 && hasN != 1) { return Err(dffGeom()); }
        if hasV != 0 {
            o = dffSkip(st, o, (numVert as i64) * 12)?;
            if m == 0 {
                let p = o - (numVert as usize) * 12;
                pos = (0..numVert as usize).map(|i| dffV3(st, p + i * 12)).collect::<io::Result<_>>()?;
            }
        }
        if hasN != 0 {
            o = dffSkip(st, o, (numVert as i64) * 12)?;
            if m == 0 {
                let p = o - (numVert as usize) * 12;
                nrm = (0..numVert as usize).map(|i| dffV3(st, p + i * 12)).collect::<io::Result<_>>()?;
            }
        }
    }
    if o != st.len() { return Err(dffGeom()); }
    geom.Positions = pos;
    geom.Normals = nrm;
    Ok(geom)
}

fn dffReadMaterials(data: &[u8], body: usize, end: usize) -> io::Result<Vec<DffMaterial>> {
    let mut list = Vec::new();
    let mut at = body;
    while let Some((type_, child, childEnd, nextAt, lib)) = dffNext(data, at, end)? {
        at = nextAt;
        if type_ == 7 { list.push(dffReadMaterial(data, child, childEnd, dffVersion(lib))?); }
    }
    Ok(list)
}

fn dffReadMaterial(data: &[u8], body: usize, end: usize, version: i32) -> io::Result<DffMaterial> {
    let mut st: Option<Vec<u8>> = None;
    let mut texBody = usize::MAX;
    let mut texEnd = 0usize;
    let mut at = body;
    while let Some((type_, child, childEnd, nextAt, _)) = dffNext(data, at, end)? {
        at = nextAt;
        if type_ == 1 && st.is_none() { st = Some(dffSlice(data, child, (childEnd - child) as i32)?); }
        else if type_ == 6 && texBody == usize::MAX { texBody = child; texEnd = childEnd; }
    }
    let Some(st) = st else { return Err(dffTrunc()); };
    if st.len() < 16 || (version >= 0x30400 && st.len() < 28) { return Err(dffTrunc()); }
    let mut name = String::new();
    if dffI32(&st, 12)? != 0 && texBody != usize::MAX { name = dffFirstString(data, texBody, texEnd)?; }
    Ok(DffMaterial { Texture: name, Color: dffU32(&st, 4)? })
}

fn dffFirstString(data: &[u8], body: usize, end: usize) -> io::Result<String> {
    let mut at = body;
    while let Some((type_, child, childEnd, nextAt, _)) = dffNext(data, at, end)? {
        at = nextAt;
        if type_ == 2 { return Ok(dffCString(data, child, childEnd - child)); }
    }
    Ok(String::new())
}

fn dffReadAtomic(data: &[u8], body: usize, end: usize) -> io::Result<DffAtomic> {
    let Some((type_, st, stEnd, _, _)) = dffNext(data, body, end)? else { return Err(dffTrunc()); };
    if type_ != 1 || stEnd - st < 16 { return Err(dffTrunc()); }
    Ok(DffAtomic { Frame: dffU32(data, st)? as i32, Geom: dffU32(data, st + 4)? as i32, Flags: dffU32(data, st + 8)? })
}

fn dffVersion(lib: u32) -> i32 {
    if (lib & 0xFFFF0000) != 0 { ((((lib >> 14) & 0x3FF00) + 0x30000) | ((lib >> 16) & 0x3F)) as i32 }
    else { (lib << 8) as i32 }
}

fn dffSkip(st: &[u8], o: usize, n: i64) -> io::Result<usize> {
    if o > st.len() || n < 0 || (n as u64) > (st.len() - o) as u64 { return Err(dffGeom()); }
    Ok(o + n as usize)
}

fn dffSlice(data: &[u8], at: usize, n: i32) -> io::Result<Vec<u8>> {
    if n < 0 || at > data.len() || (n as usize) > data.len() - at { return Err(dffTrunc()); }
    Ok(data[at..at + n as usize].to_vec())
}

fn dffNext(data: &[u8], at: usize, end: usize) -> io::Result<Option<(u32, usize, usize, usize, u32)>> {
    if end < at || end - at < 12 { return Ok(None); }
    let type_ = dffU32(data, at)?;
    let size = dffU32(data, at + 4)?;
    let lib = dffU32(data, at + 8)?;
    if size > i32::MAX as u32 || at as i64 + 12 + size as i64 > end as i64 { return Err(dffTrunc()); }
    let body = at + 12;
    let bodyEnd = body + size as usize;
    Ok(Some((type_, body, bodyEnd, bodyEnd, lib)))
}

fn dffU32(data: &[u8], at: usize) -> io::Result<u32> {
    if at > data.len() || data.len() - at < 4 { return Err(dffTrunc()); }
    Ok(u32::from_le_bytes([data[at], data[at + 1], data[at + 2], data[at + 3]]))
}
fn dffI32(data: &[u8], at: usize) -> io::Result<i32> { Ok(dffU32(data, at)? as i32) }
fn dffU16(data: &[u8], at: usize) -> io::Result<u16> {
    if at > data.len() || data.len() - at < 2 { return Err(dffTrunc()); }
    Ok(u16::from_le_bytes([data[at], data[at + 1]]))
}
fn dffF32(data: &[u8], at: usize) -> io::Result<f32> { Ok(f32::from_bits(dffU32(data, at)?)) }
fn dffV3(data: &[u8], at: usize) -> io::Result<Vec3> { Ok(Vec3::new(dffF32(data, at)?, dffF32(data, at + 4)?, dffF32(data, at + 8)?)) }
fn dffCString(raw: &[u8], at: usize, n: usize) -> String {
    let end = raw[at..at + n].iter().position(|b| *b == 0).unwrap_or(n);
    raw[at..at + end].iter().map(|b| if *b < 128 { *b as char } else { '?' }).collect()
}
fn dffTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Dff: truncated") }
fn dffMagic() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Dff: bad magic") }
fn dffGeom() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Dff: geometry") }

// #endregion

// COLL is version 1, packed back to back. Three Vice City peds are one byte short, so the counts sit at 71.
// cop's box count does not fit in the model; the vertices and faces after that count do. COL2, COL3, and COL4 are rejected.

// #region Binary_Col

#[derive(Clone, Debug)]
pub struct Binary_Col {
    pub Models: Vec<ColModel>,
}

#[derive(Clone, Debug)]
pub struct ColModel {
    pub Name: String,
    pub ModelId: i32,
    pub Radius: f32,
    pub Center: Vec3,
    pub Min: Vec3,
    pub Max: Vec3,
    pub Spheres: Vec<ColSphere>,
    pub Boxes: Vec<ColBox>,
    pub Lines: Vec<ColLine>,
    pub Vertices: Vec<Vec3>,
    pub Faces: Vec<ColFace>,
}

#[derive(Clone, Debug)]
pub struct ColSphere {
    pub Radius: f32,
    pub Center: Vec3,
    pub Surface: u32,
}

#[derive(Clone, Debug)]
pub struct ColBox {
    pub Min: Vec3,
    pub Max: Vec3,
    pub Surface: u32,
}

#[derive(Clone, Debug)]
pub struct ColLine {
    pub A: Vec3,
    pub B: Vec3,
}

#[derive(Clone, Debug)]
pub struct ColFace {
    pub A: i32,
    pub B: i32,
    pub C: i32,
    pub Surface: u32,
}

impl Binary_Col {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        if data.len() < 8 { return Err(colTrunc()); }
        let mut offs = Vec::new();
        let mut i = 0;
        while i + 4 <= data.len() {
            if data[i] == b'C' && data[i + 1] == b'O' && data[i + 2] == b'L' {
                let kind = data[i + 3];
                if kind == b'L' || kind == b'2' || kind == b'3' || kind == b'4' { offs.push(i); }
            }
            i += 1;
        }
        if offs.is_empty() || offs[0] != 0 { return Err(colMagic()); }
        let mut models = Vec::with_capacity(offs.len());
        for n in 0..offs.len() {
            let at = offs[n];
            let end = if n + 1 < offs.len() { offs[n + 1] } else { data.len() };
            if data[at + 3] != b'L' { return Err(colVersion()); }
            models.push(colReadModel(data, at, end)?);
        }
        Ok(Self { Models: models })
    }
}

impl IHaveMetaInfo for Binary_Col {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let spheres: usize = self.Models.iter().map(|m| m.Spheres.len()).sum();
        let boxes: usize = self.Models.iter().map(|m| m.Boxes.len()).sum();
        let lines: usize = self.Models.iter().map(|m| m.Lines.len()).sum();
        let verts: usize = self.Models.iter().map(|m| m.Vertices.len()).sum();
        let faces: usize = self.Models.iter().map(|m| m.Faces.len()).sum();
        vec![MetaInfo::new(Some("Collision".into()), Tag::None, vec![
            metaLine(format!("Models: {}", self.Models.len())),
            metaLine(format!("Spheres: {spheres}")),
            metaLine(format!("Boxes: {boxes}")),
            metaLine(format!("Lines: {lines}")),
            metaLine(format!("Vertices: {verts}")),
            metaLine(format!("Faces: {faces}")),
        ], false)]
    }
}

fn colReadModel(data: &[u8], at: usize, end: usize) -> io::Result<ColModel> {
    if let Some(model) = colTryModel(data, at, end, 72) { return Ok(model); }
    if let Some(model) = colTryModel(data, at, end, 71) { return Ok(model); }
    Err(colTrunc())
}

fn colTryModel(data: &[u8], at: usize, end: usize, countsAt: usize) -> Option<ColModel> {
    if end < at || end - at < countsAt { return None; }
    let (spheres, lines, boxes, vertices, faces) = colReadBody(data, at + countsAt, end)?;
    let bounds = at + countsAt - 40;
    Some(ColModel {
        Name: colName(data, at + 8),
        ModelId: colI16(data, at + countsAt - 42).ok()?,
        Radius: colF32(data, bounds).ok()?,
        Center: colV3(data, bounds + 4).ok()?,
        Min: colV3(data, bounds + 16).ok()?,
        Max: colV3(data, bounds + 28).ok()?,
        Spheres: spheres,
        Lines: lines,
        Boxes: boxes,
        Vertices: vertices,
        Faces: faces,
    })
}

fn colReadBody(data: &[u8], mut o: usize, end: usize) -> Option<(Vec<ColSphere>, Vec<ColLine>, Vec<ColBox>, Vec<Vec3>, Vec<ColFace>)> {
    let ns = colTryU32(data, &mut o, end)?;
    if !colFit(o, end, ns, 20) { return None; }
    let mut spheres = Vec::with_capacity(ns as usize);
    for _ in 0..ns {
        spheres.push(ColSphere { Radius: colF32(data, o).ok()?, Center: colV3(data, o + 4).ok()?, Surface: colU32(data, o + 16).ok()? });
        o += 20;
    }
    let nl = colTryU32(data, &mut o, end)?;
    if !colFit(o, end, nl, 24) { return None; }
    let mut lines = Vec::with_capacity(nl as usize);
    for _ in 0..nl {
        lines.push(ColLine { A: colV3(data, o).ok()?, B: colV3(data, o + 12).ok()? });
        o += 24;
    }
    let nb = colTryU32(data, &mut o, end)?;
    let mut boxes = Vec::new();
    if colFit(o, end, nb, 28) {
        boxes.reserve(nb as usize);
        for _ in 0..nb {
            boxes.push(ColBox { Min: colV3(data, o).ok()?, Max: colV3(data, o + 12).ok()?, Surface: colU32(data, o + 24).ok()? });
            o += 28;
        }
    }
    let nv = colTryU32(data, &mut o, end)?;
    if !colFit(o, end, nv, 12) { return None; }
    let mut vertices = Vec::with_capacity(nv as usize);
    for _ in 0..nv {
        vertices.push(colV3(data, o).ok()?);
        o += 12;
    }
    let nf = colTryU32(data, &mut o, end)?;
    if !colFit(o, end, nf, 16) { return None; }
    let mut faces = Vec::with_capacity(nf as usize);
    for _ in 0..nf {
        faces.push(ColFace { A: colU32(data, o).ok()? as i32, B: colU32(data, o + 4).ok()? as i32, C: colU32(data, o + 8).ok()? as i32, Surface: colU32(data, o + 12).ok()? });
        o += 16;
    }
    if o != end { return None; }
    Some((spheres, lines, boxes, vertices, faces))
}

fn colFit(o: usize, end: usize, count: u32, stride: usize) -> bool {
    o <= end && (count as u64).saturating_mul(stride as u64) <= (end - o) as u64
}
fn colTryU32(data: &[u8], o: &mut usize, end: usize) -> Option<u32> {
    if *o > end || end - *o < 4 || *o > data.len() || data.len() - *o < 4 { return None; }
    let v = colU32(data, *o).ok()?;
    *o += 4;
    Some(v)
}
fn colU32(data: &[u8], at: usize) -> io::Result<u32> {
    if at > data.len() || data.len() - at < 4 { return Err(colTrunc()); }
    Ok(u32::from_le_bytes([data[at], data[at + 1], data[at + 2], data[at + 3]]))
}
fn colI16(data: &[u8], at: usize) -> io::Result<i32> {
    if at > data.len() || data.len() - at < 2 { return Err(colTrunc()); }
    Ok(i16::from_le_bytes([data[at], data[at + 1]]) as i32)
}
fn colF32(data: &[u8], at: usize) -> io::Result<f32> { Ok(f32::from_bits(colU32(data, at)?)) }
fn colV3(data: &[u8], at: usize) -> io::Result<Vec3> { Ok(Vec3::new(colF32(data, at)?, colF32(data, at + 4)?, colF32(data, at + 8)?)) }
fn colName(data: &[u8], at: usize) -> String {
    let mut end = at;
    while end < at + 22 && end < data.len() && colNameByte(data[end]) { end += 1; }
    data[at..end].iter().map(|b| *b as char).collect()
}
fn colNameByte(c: u8) -> bool { c.is_ascii_alphanumeric() || c == b'_' }
fn colTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Col: truncated") }
fn colMagic() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Col: bad magic") }
fn colVersion() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Col: version") }

// #endregion

// ANPK is version 1. A NAME chunk is padded to 4 bytes. Each keyframe ends with its time.
// KR00 is rotation, KRT0 adds position, and KRTS adds scale. ANP3 is rejected.

// #region Binary_Ifp

#[derive(Clone, Debug)]
pub struct Binary_Ifp {
    pub Name: String,
    pub Anims: Vec<IfpAnim>,
}

#[derive(Clone, Debug)]
pub struct IfpAnim {
    pub Name: String,
    pub Unknown: i32,
    pub Bones: Vec<IfpBone>,
}

#[derive(Clone, Debug)]
pub struct IfpBone {
    pub Name: String,
    pub Unknown: i32,
    pub Next: i32,
    pub Prev: i32,
    pub Kind: String,
    pub Frames: Vec<IfpFrame>,
}

#[derive(Clone, Debug)]
pub struct IfpFrame {
    pub Rot: Vec4,
    pub Pos: Vec3,
    pub Scale: Vec3,
    pub Time: f32,
}

impl Binary_Ifp {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        if data.len() < 8 { return Err(ifpTrunc()); }
        let magic = ifpFour(data, 0);
        if magic == "ANP3" { return Err(ifpVersion()); }
        if magic != "ANPK" { return Err(ifpMagic()); }
        let size = ifpU32(data, 4)?;
        if size > i32::MAX as u32 - 8 || 8 + size as u64 != data.len() as u64 { return Err(ifpTrunc()); }
        let mut o = 8usize;
        let info = ifpChunk(data, &mut o, data.len(), "INFO")?;
        if info.len() < 4 { return Err(ifpTrunc()); }
        let count = ifpU32(&info, 0)? as i32;
        if count < 0 { return Err(ifpTrunc()); }
        let mut anims = Vec::with_capacity(count as usize);
        for _ in 0..count {
            let named = ifpChunk(data, &mut o, data.len(), "NAME")?;
            let dgan = ifpChunk(data, &mut o, data.len(), "DGAN")?;
            anims.push(ifpReadAnim(&dgan, &ifpCString(&named, 0))?);
        }
        if o != data.len() { return Err(ifpTrunc()); }
        Ok(Self { Name: ifpCString(&info, 4), Anims: anims })
    }
}

impl IHaveMetaInfo for Binary_Ifp {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut bones = 0usize;
        let mut frames = 0usize;
        for anim in &self.Anims {
            bones += anim.Bones.len();
            for bone in &anim.Bones { frames += bone.Frames.len(); }
        }
        vec![MetaInfo::new(Some("Animation".into()), Tag::None, vec![
            metaLine(format!("Name: {}", self.Name)),
            metaLine(format!("Anims: {}", self.Anims.len())),
            metaLine(format!("Bones: {bones}")),
            metaLine(format!("Frames: {frames}")),
        ], false)]
    }
}

fn ifpReadAnim(data: &[u8], name: &str) -> io::Result<IfpAnim> {
    let mut o = 0usize;
    let info = ifpChunk(data, &mut o, data.len(), "INFO")?;
    if info.len() < 8 { return Err(ifpTrunc()); }
    let bones = ifpU32(&info, 0)? as i32;
    if bones < 0 { return Err(ifpTrunc()); }
    let mut list = Vec::with_capacity(bones as usize);
    for _ in 0..bones {
        let cpan = ifpChunk(data, &mut o, data.len(), "CPAN")?;
        list.push(ifpReadBone(&cpan)?);
    }
    if o != data.len() { return Err(ifpTrunc()); }
    Ok(IfpAnim { Name: name.to_string(), Unknown: ifpU32(&info, 4)? as i32, Bones: list })
}

fn ifpReadBone(data: &[u8]) -> io::Result<IfpBone> {
    let mut o = 0usize;
    let anim = ifpChunk(data, &mut o, data.len(), "ANIM")?;
    if anim.len() < 44 { return Err(ifpTrunc()); }
    let (kind, raw) = ifpTake(data, &mut o, data.len())?;
    let stride = if kind == "KR00" { 20 } else if kind == "KRT0" { 32 } else if kind == "KRTS" { 44 } else { 0 };
    let frames = ifpU32(&anim, 28)? as i32;
    if stride == 0 || frames < 0 || frames as i64 * stride as i64 != raw.len() as i64 || o != data.len() { return Err(ifpFrame()); }
    let mut list = Vec::with_capacity(frames as usize);
    for i in 0..frames {
        let at = i as usize * stride;
        list.push(IfpFrame {
            Rot: Vec4::new(ifpF32(&raw, at)?, ifpF32(&raw, at + 4)?, ifpF32(&raw, at + 8)?, ifpF32(&raw, at + 12)?),
            Pos: if stride >= 32 { ifpV3(&raw, at + 16)? } else { Vec3::ZERO },
            Scale: if stride >= 44 { ifpV3(&raw, at + 28)? } else { Vec3::ONE },
            Time: ifpF32(&raw, at + stride - 4)?,
        });
    }
    Ok(IfpBone {
        Name: ifpCString(&anim, 0),
        Unknown: ifpU32(&anim, 32)? as i32,
        Next: ifpU32(&anim, 36)? as i32,
        Prev: ifpU32(&anim, 40)? as i32,
        Kind: kind,
        Frames: list,
    })
}

fn ifpChunk(data: &[u8], o: &mut usize, end: usize, expect: &str) -> io::Result<Vec<u8>> {
    let (kind, payload) = ifpTake(data, o, end)?;
    if kind != expect { return Err(ifpMagic()); }
    Ok(payload)
}

fn ifpTake(data: &[u8], o: &mut usize, end: usize) -> io::Result<(String, Vec<u8>)> {
    if *o > end || end - *o < 8 || *o > data.len() || data.len() - *o < 8 { return Err(ifpTrunc()); }
    let kind = ifpFour(data, *o);
    let size = ifpU32(data, *o + 4)? as usize;
    if (*o as u64) + 8 + size as u64 > end as u64 { return Err(ifpTrunc()); }
    let payload = data[*o + 8..*o + 8 + size].to_vec();
    *o += 8 + size;
    if *o & 3 != 0 {
        let aligned = (*o + 3) & !3;
        if aligned > end {
            if *o != end { return Err(ifpTrunc()); }
        } else { *o = aligned; }
    }
    Ok((kind, payload))
}

fn ifpU32(data: &[u8], at: usize) -> io::Result<u32> {
    if at > data.len() || data.len() - at < 4 { return Err(ifpTrunc()); }
    Ok(u32::from_le_bytes([data[at], data[at + 1], data[at + 2], data[at + 3]]))
}
fn ifpF32(data: &[u8], at: usize) -> io::Result<f32> { Ok(f32::from_bits(ifpU32(data, at)?)) }
fn ifpV3(data: &[u8], at: usize) -> io::Result<Vec3> { Ok(Vec3::new(ifpF32(data, at)?, ifpF32(data, at + 4)?, ifpF32(data, at + 8)?)) }
fn ifpCString(data: &[u8], at: usize) -> String {
    let mut end = at;
    while end < data.len() && data[end] != 0 { end += 1; }
    ifpAscii(&data[at..end])
}
fn ifpFour(data: &[u8], at: usize) -> String { ifpAscii(&data[at..at + 4]) }
fn ifpAscii(data: &[u8]) -> String { data.iter().map(|b| if *b < 128 { *b as char } else { '?' }).collect() }
fn ifpTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Ifp: truncated") }
fn ifpMagic() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Ifp: bad magic") }
fn ifpVersion() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Ifp: version") }
fn ifpFrame() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Ifp: frame") }

// #endregion

// A TABL file is Vice City. MAIN points at TKEY. Every other table is an 8-byte name, then TKEY. Strings are UTF-16.

// #region Binary_Gxt

#[derive(Clone, Debug)]
pub struct Binary_Gxt {
    pub Tables: Vec<GxtTable>,
}

#[derive(Clone, Debug)]
pub struct GxtTable {
    pub Name: String,
    pub Entries: Vec<GxtEntry>,
}

#[derive(Clone, Debug)]
pub struct GxtEntry {
    pub Key: String,
    pub Text: String,
    pub Offset: i32,
}

impl Binary_Gxt {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        if data.len() < 8 || &data[..4] != b"TABL" { return Err(gxtMagic()); }
        let size = gxtU32(data, 4)?;
        if size % 12 != 0 || 8 + size as u64 > data.len() as u64 { return Err(gxtTrunc()); }
        let count = (size / 12) as usize;
        let mut tables = Vec::with_capacity(count);
        for i in 0..count {
            let at = 8 + i * 12;
            let name = gxtName8(data, at)?;
            let offset = gxtU32(data, at + 8)? as i32;
            if offset < 0 || offset as usize > data.len() { return Err(gxtTrunc()); }
            let mut pos = offset as usize;
            if name != "MAIN" {
                if pos > data.len() - 8 || gxtName8(data, pos)? != name { return Err(gxtTable()); }
                pos += 8;
            }
            if pos > data.len() - 8 || &data[pos..pos + 4] != b"TKEY" { return Err(gxtMagic()); }
            let keySize = gxtU32(data, pos + 4)?;
            if keySize % 12 != 0 || pos as u64 + 8 + keySize as u64 > data.len() as u64 { return Err(gxtTrunc()); }
            let keys = (keySize / 12) as usize;
            let mut entries = Vec::with_capacity(keys);
            for k in 0..keys {
                let row = pos + 8 + k * 12;
                entries.push(GxtEntry { Key: gxtName8(data, row + 4)?, Text: String::new(), Offset: gxtU32(data, row)? as i32 });
            }
            let dataAt = pos + 8 + keySize as usize;
            if dataAt > data.len() - 8 || &data[dataAt..dataAt + 4] != b"TDAT" { return Err(gxtMagic()); }
            let dataSize = gxtU32(data, dataAt + 4)? as i32;
            let textAt = dataAt + 8;
            if dataSize < 0 || textAt as u64 + dataSize as u64 > data.len() as u64 { return Err(gxtTrunc()); }
            let textEnd = textAt + dataSize as usize;
            for entry in &mut entries { entry.Text = gxtUtf16(data, textAt, textEnd, entry.Offset)?; }
            if i + 1 < count {
                let next = gxtU32(data, 8 + (i + 1) * 12 + 8)? as i32;
                if next < textEnd as i32 || next as i64 - textEnd as i64 > 3 { return Err(gxtTrunc()); }
            } else if textEnd != data.len() { return Err(gxtTrunc()); }
            tables.push(GxtTable { Name: name, Entries: entries });
        }
        Ok(Self { Tables: tables })
    }
}

impl IHaveMetaInfo for Binary_Gxt {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let entries: usize = self.Tables.iter().map(|t| t.Entries.len()).sum();
        vec![MetaInfo::new(Some("Text".into()), Tag::None, vec![
            metaLine(format!("Tables: {}", self.Tables.len())),
            metaLine(format!("Entries: {entries}")),
        ], false)]
    }
}

fn gxtUtf16(data: &[u8], start: usize, end: usize, offset: i32) -> io::Result<String> {
    if offset < 0 { return Err(gxtTrunc()); }
    let mut o = start + offset as usize;
    if o > end { return Err(gxtTrunc()); }
    let mut chars = Vec::new();
    while o + 1 < end {
        let c = u16::from_le_bytes([data[o], data[o + 1]]);
        o += 2;
        if c == 0 { return Ok(gxtString(&chars)); }
        chars.push(c);
    }
    Err(gxtTrunc())
}

fn gxtString(chars: &[u16]) -> String {
    match String::from_utf16(chars) {
        Ok(s) => s,
        Err(_) => chars.iter().map(|c| char::from_u32(*c as u32).unwrap_or('\u{FFFD}')).collect(),
    }
}

fn gxtName8(data: &[u8], at: usize) -> io::Result<String> {
    if at > data.len() || data.len() - at < 8 { return Err(gxtTrunc()); }
    let mut n = 0;
    while n < 8 && data[at + n] != 0 { n += 1; }
    Ok(ifpAscii(&data[at..at + n]))
}

fn gxtU32(data: &[u8], at: usize) -> io::Result<u32> {
    if at > data.len() || data.len() - at < 4 { return Err(gxtTrunc()); }
    Ok(u32::from_le_bytes([data[at], data[at + 1], data[at + 2], data[at + 3]]))
}
fn gxtTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Gxt: truncated") }
fn gxtMagic() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Gxt: bad magic") }
fn gxtTable() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Gxt: table") }

// #endregion

// IDE and IPL are the text sections of a level. A line that starts a block is the section name, and end closes it.

// #region Binary_Ide

#[derive(Clone, Debug)]
pub struct Binary_Ide {
    pub Sections: Vec<IdeSection>,
    pub Objs: Vec<IdeObj>,
    pub Tobjs: Vec<IdeTobj>,
    pub Weaps: Vec<IdeWeap>,
    pub Hiers: Vec<IdeHier>,
    pub Peds: Vec<IdePed>,
    pub Cars: Vec<IdeCar>,
    pub Fxs: Vec<IdeFx>,
}

#[derive(Clone, Debug)]
pub struct IdeSection {
    pub Name: String,
    pub Rows: Vec<Vec<String>>,
    pub Comments: Vec<String>,
}

impl Binary_Ide {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let sections = Self::sectionsOf(data, "Binary_Ide: truncated")?;
        let mut objs = Vec::new();
        let mut tobjs = Vec::new();
        let mut weaps = Vec::new();
        let mut hiers = Vec::new();
        let mut peds = Vec::new();
        let mut cars = Vec::new();
        let mut fxs = Vec::new();
        for section in &sections {
            if section.Name.eq_ignore_ascii_case("objs") {
                for row in &section.Rows {
                    if let Some(obj) = ideTryObj(row) { objs.push(obj); }
                }
            } else if section.Name.eq_ignore_ascii_case("tobj") {
                for row in &section.Rows {
                    if let Some(tobj) = ideTryTobj(row) { tobjs.push(tobj); }
                }
            } else if section.Name.eq_ignore_ascii_case("weap") {
                for row in &section.Rows {
                    if let Some(weap) = ideTryWeap(row) { weaps.push(weap); }
                }
            } else if section.Name.eq_ignore_ascii_case("hier") {
                for row in &section.Rows {
                    if let Some(hier) = ideTryHier(row) { hiers.push(hier); }
                }
            } else if section.Name.eq_ignore_ascii_case("peds") {
                let mut got = Vec::new();
                let mut ok = true;
                for row in &section.Rows {
                    match ideTryPed(row) {
                        Some(ped) => got.push(ped),
                        None => { ok = false; break; }
                    }
                }
                if ok { peds.extend(got); }
            } else if section.Name.eq_ignore_ascii_case("cars") {
                if !ideCarsComment(&section.Comments) { continue; }
                for row in &section.Rows {
                    if let Some(car) = ideTryCar(row) { cars.push(car); }
                }
            } else if section.Name.eq_ignore_ascii_case("2dfx") {
                let mut got = Vec::new();
                let mut ok = true;
                for row in &section.Rows {
                    match ideTryFx(row) {
                        Some(fx) => got.push(fx),
                        None => { ok = false; break; }
                    }
                }
                if ok { fxs.extend(got); }
            }
        }
        Ok(Self { Sections: sections, Objs: objs, Tobjs: tobjs, Weaps: weaps, Hiers: hiers, Peds: peds, Cars: cars, Fxs: fxs })
    }

    pub fn sectionsOf(data: &[u8], error: &str) -> io::Result<Vec<IdeSection>> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut sections = Vec::new();
        let mut cur: Option<String> = None;
        let mut rows: Vec<Vec<String>> = Vec::new();
        let mut comments: Vec<String> = Vec::new();
        for raw in text.split('\n') {
            let line = raw.trim();
            if line.is_empty() { continue; }
            if line.starts_with('#') {
                if cur.is_some() { comments.push(line.to_string()); }
                continue;
            }
            if cur.is_none() {
                cur = Some(line.to_string());
                rows.clear();
                comments.clear();
            } else if line.eq_ignore_ascii_case("end") {
                sections.push(IdeSection { Name: cur.take().unwrap(), Rows: std::mem::take(&mut rows), Comments: std::mem::take(&mut comments) });
            } else {
                rows.push(line.split(',').map(|part| part.trim().to_string()).collect());
            }
        }
        if cur.is_some() { return Err(Error::new(ErrorKind::InvalidData, error.to_string())); }
        Ok(sections)
    }
}

impl IHaveMetaInfo for Binary_Ide {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![
            metaLine(format!("Objs: {}", self.Objs.len())),
            metaLine(format!("Tobjs: {}", self.Tobjs.len())),
            metaLine(format!("Weaps: {}", self.Weaps.len())),
            metaLine(format!("Hiers: {}", self.Hiers.len())),
            metaLine(format!("Peds: {}", self.Peds.len())),
            metaLine(format!("Cars: {}", self.Cars.len())),
            metaLine(format!("Fxs: {}", self.Fxs.len())),
        ];
        items.extend(self.Sections.iter().map(|section| metaLine(format!("{}: {}", section.Name, section.Rows.len()))));
        vec![MetaInfo::new(Some("Definitions".into()), Tag::None, items, false)]
    }
}

// objs is id, model, texture, the count of draw distances, those distances, and flags. tobj adds time on and time off.

#[derive(Clone, Debug)]
pub struct IdeObj {
    pub Id: i32,
    pub Model: String,
    pub Texture: String,
    pub DrawDistances: Vec<f32>,
    pub Flags: i32,
}

#[derive(Clone, Debug)]
pub struct IdeTobj {
    pub Id: i32,
    pub Model: String,
    pub Texture: String,
    pub DrawDistances: Vec<f32>,
    pub Flags: i32,
    pub TimeOn: i32,
    pub TimeOff: i32,
}

// weap is id, model, texture, an animation name, a count, one draw distance, and flags.

#[derive(Clone, Debug)]
pub struct IdeWeap {
    pub Id: i32,
    pub Model: String,
    pub Texture: String,
    pub Anim: String,
    pub Count: i32,
    pub DrawDistance: i32,
    pub Flags: i32,
}

// hier is id, model, and texture.

#[derive(Clone, Debug)]
pub struct IdeHier {
    pub Id: i32,
    pub Model: String,
    pub Texture: String,
}

fn ideTryObj(row: &[String]) -> Option<IdeObj> {
    let (id, model, texture, distances, flags, _) = ideTryBody(row, 1)?;
    Some(IdeObj { Id: id, Model: model, Texture: texture, DrawDistances: distances, Flags: flags })
}

fn ideTryTobj(row: &[String]) -> Option<IdeTobj> {
    let (id, model, texture, distances, flags, tail) = ideTryBody(row, 3)?;
    Some(IdeTobj { Id: id, Model: model, Texture: texture, DrawDistances: distances, Flags: flags, TimeOn: tail[1], TimeOff: tail[2] })
}

fn ideTryWeap(row: &[String]) -> Option<IdeWeap> {
    if row.len() != 7 { return None; }
    Some(IdeWeap {
        Id: row[0].parse::<i32>().ok()?,
        Model: row[1].clone(),
        Texture: row[2].clone(),
        Anim: row[3].clone(),
        Count: row[4].parse::<i32>().ok()?,
        DrawDistance: row[5].parse::<i32>().ok()?,
        Flags: row[6].parse::<i32>().ok()?,
    })
}

fn ideTryHier(row: &[String]) -> Option<IdeHier> {
    if row.len() != 3 { return None; }
    Some(IdeHier { Id: row[0].parse::<i32>().ok()?, Model: row[1].clone(), Texture: row[2].clone() })
}

fn ideTryBody(row: &[String], tail: usize) -> Option<(i32, String, String, Vec<f32>, i32, Vec<i32>)> {
    if tail < 1 || row.len() < 5 + tail { return None; }
    let id = row[0].parse::<i32>().ok()?;
    let count = row[3].parse::<i32>().ok()?;
    if count < 1 { return None; }
    let need = 4usize.checked_add(count as usize)?.checked_add(tail)?;
    if row.len() != need { return None; }
    let mut distances = Vec::with_capacity(count as usize);
    for i in 0..count as usize { distances.push(row[4 + i].parse::<f32>().ok()?); }
    let mut rest = Vec::with_capacity(tail);
    for i in 0..tail { rest.push(row[4 + count as usize + i].parse::<i32>().ok()?); }
    let flags = *rest.first()?;
    Some((id, row[1].clone(), row[2].clone(), distances, flags, rest))
}

// peds is ten columns. Column 7 stays text. One row that is not those ten columns leaves the section raw.

#[derive(Clone, Debug)]
pub struct IdePed {
    pub Id: i32,
    pub Model: String,
    pub Texture: String,
    pub PedType: String,
    pub Stat: String,
    pub Anim: String,
    pub Mask: String,
    pub AnimFile: String,
    pub Radio1: i32,
    pub Radio2: i32,
}

fn ideTryPed(row: &[String]) -> Option<IdePed> {
    if row.len() != 10 { return None; }
    Some(IdePed {
        Id: row[0].parse::<i32>().ok()?,
        Model: row[1].clone(),
        Texture: row[2].clone(),
        PedType: row[3].clone(),
        Stat: row[4].clone(),
        Anim: row[5].clone(),
        Mask: row[6].clone(),
        AnimFile: row[7].clone(),
        Radio1: row[8].parse::<i32>().ok()?,
        Radio2: row[9].parse::<i32>().ok()?,
    })
}

// cars is the eleven names in the cars comment. Type car and bike add wheel id and wheel scale. Type plane adds a lod model id. Without that comment the section stays raw.

#[derive(Clone, Debug)]
pub struct IdeCar {
    pub Id: i32,
    pub Model: String,
    pub Texture: String,
    pub Type: String,
    pub Handling: String,
    pub Game: String,
    pub Anim: String,
    pub Class: String,
    pub Frq: i32,
    pub Lvl: i32,
    pub Comprules: String,
    pub WheelId: Option<i32>,
    pub WheelScale: Option<f32>,
    pub LodId: Option<i32>,
}

fn ideCarsComment(comments: &[String]) -> bool {
    let mut wheels = false;
    let mut plane = false;
    for line in comments {
        if line.contains("wheelmodelId") && line.contains("wheel scale") { wheels = true; }
        if line.contains("one extra field") && line.contains("low level of detail") { plane = true; }
    }
    wheels && plane
}

fn ideTryCar(row: &[String]) -> Option<IdeCar> {
    if row.len() < 11 { return None; }
    let id = row[0].parse::<i32>().ok()?;
    let frq = row[8].parse::<i32>().ok()?;
    let lvl = row[9].parse::<i32>().ok()?;
    let mut wheelId = None;
    let mut wheelScale = None;
    let mut lodId = None;
    if row[3].eq_ignore_ascii_case("car") || row[3].eq_ignore_ascii_case("bike") {
        if row.len() != 13 { return None; }
        wheelId = Some(row[11].parse::<i32>().ok()?);
        wheelScale = Some(row[12].parse::<f32>().ok()?);
    } else if row[3].eq_ignore_ascii_case("plane") {
        if row.len() != 12 { return None; }
        lodId = Some(row[11].parse::<i32>().ok()?);
    } else if row.len() != 11 { return None; }
    Some(IdeCar {
        Id: id,
        Model: row[1].clone(),
        Texture: row[2].clone(),
        Type: row[3].clone(),
        Handling: row[4].clone(),
        Game: row[5].clone(),
        Anim: row[6].clone(),
        Class: row[7].clone(),
        Frq: frq,
        Lvl: lvl,
        Comprules: row[10].clone(),
        WheelId: wheelId,
        WheelScale: wheelScale,
        LodId: lodId,
    })
}

// 2dfx kind is the ninth column. Kind 0 has 20 columns, 1 has 14, 3 has 16, and 4 has 10. One row that breaks that leaves the section raw.

#[derive(Clone, Debug)]
pub struct IdeFx {
    pub Id: i32,
    pub X: f32,
    pub Y: f32,
    pub Z: f32,
    pub N4: i32,
    pub N5: i32,
    pub N6: i32,
    pub N7: i32,
    pub Kind: i32,
    pub Text: Vec<String>,
    pub Values: Vec<f32>,
}

fn ideFxWidth(kind: i32) -> Option<usize> {
    match kind {
        0 => Some(20),
        1 => Some(14),
        3 => Some(16),
        4 => Some(10),
        _ => None,
    }
}

fn ideTryFx(row: &[String]) -> Option<IdeFx> {
    if row.len() < 9 { return None; }
    let kind = row[8].parse::<i32>().ok()?;
    if row.len() != ideFxWidth(kind)? { return None; }
    let mut text = Vec::new();
    let mut values = Vec::new();
    for (i, cell) in row.iter().enumerate().skip(9) {
        if cell.is_empty() {
            if i + 1 != row.len() { return None; }
            continue;
        }
        if cell.len() >= 2 && cell.starts_with('"') && cell.ends_with('"') {
            text.push(cell[1..cell.len() - 1].to_string());
            continue;
        }
        values.push(cell.parse::<f32>().ok()?);
    }
    Some(IdeFx {
        Id: row[0].parse::<i32>().ok()?,
        X: row[1].parse::<f32>().ok()?,
        Y: row[2].parse::<f32>().ok()?,
        Z: row[3].parse::<f32>().ok()?,
        N4: row[4].parse::<i32>().ok()?,
        N5: row[5].parse::<i32>().ok()?,
        N6: row[6].parse::<i32>().ok()?,
        N7: row[7].parse::<i32>().ok()?,
        Kind: kind,
        Text: text,
        Values: values,
    })
}

// #endregion

// #region Binary_Ipl

#[derive(Clone, Debug)]
pub struct Binary_Ipl {
    pub Sections: Vec<IdeSection>,
    pub Instances: Vec<IplInst>,
    pub Culls: Vec<IplCull>,
    pub Occls: Vec<IplOccl>,
    pub Paths: Vec<IplPathGroup>,
}

#[derive(Clone, Debug)]
pub struct IplInst {
    pub Id: i32,
    pub Interior: i32,
    pub Model: String,
    pub Position: Vec3,
    pub Scale: Vec3,
    pub Rotation: Vec4,
}

impl Binary_Ipl {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let sections = Binary_Ide::sectionsOf(data, "Binary_Ipl: truncated")?;
        let mut insts = Vec::new();
        let mut culls = Vec::new();
        let mut occls = Vec::new();
        let mut paths = Vec::new();
        for section in &sections {
            if section.Name.eq_ignore_ascii_case("inst") {
                for row in &section.Rows {
                    if let Some(inst) = iplTryInst(row) { insts.push(inst); }
                }
            } else if section.Name.eq_ignore_ascii_case("cull") {
                for row in &section.Rows {
                    if let Some(cull) = iplTryCull(row) { culls.push(cull); }
                }
            } else if section.Name.eq_ignore_ascii_case("occl") {
                for row in &section.Rows {
                    if let Some(occl) = iplTryOccl(row) { occls.push(occl); }
                }
            } else if section.Name.eq_ignore_ascii_case("path") {
                if let Some(groups) = iplTryPaths(&section.Rows) { paths.extend(groups); }
            }
        }
        Ok(Self { Sections: sections, Instances: insts, Culls: culls, Occls: occls, Paths: paths })
    }
}

impl IHaveMetaInfo for Binary_Ipl {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![
            metaLine(format!("Instances: {}", self.Instances.len())),
            metaLine(format!("Culls: {}", self.Culls.len())),
            metaLine(format!("Occls: {}", self.Occls.len())),
            metaLine(format!("Paths: {}", self.Paths.len())),
        ];
        for section in &self.Sections { items.push(metaLine(format!("{}: {}", section.Name, section.Rows.len()))); }
        let name = match file {
            Some(f) => f.path.rsplit(['\\', '/']).next().unwrap_or("ipl").to_string(),
            None => "ipl".into(),
        };
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Level".into(), name, value: Tag::Info(Arc::new(self.clone())), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Level".into()), Tag::None, items, false),
        ]
    }
}

fn iplTryInst(row: &[String]) -> Option<IplInst> {
    if row.len() < 13 { return None; }
    let id = row[0].parse::<i32>().ok()?;
    let interior = row[2].parse::<i32>().ok()?;
    let x = row[3].parse::<f32>().ok()?;
    let y = row[4].parse::<f32>().ok()?;
    let z = row[5].parse::<f32>().ok()?;
    let sx = row[6].parse::<f32>().ok()?;
    let sy = row[7].parse::<f32>().ok()?;
    let sz = row[8].parse::<f32>().ok()?;
    let rx = row[9].parse::<f32>().ok()?;
    let ry = row[10].parse::<f32>().ok()?;
    let rz = row[11].parse::<f32>().ok()?;
    let rw = row[12].parse::<f32>().ok()?;
    Some(IplInst {
        Id: id,
        Interior: interior,
        Model: row[1].clone(),
        Position: Vec3::new(x, y, z),
        Scale: Vec3::new(sx, sy, sz),
        Rotation: Vec4::new(rx, ry, rz, rw),
    })
}

// cull is a center, a lower corner, an upper corner, flags, and one trailing integer.

#[derive(Clone, Debug)]
pub struct IplCull {
    pub Center: Vec3,
    pub Min: Vec3,
    pub Max: Vec3,
    pub Flags: i32,
}

fn iplTryCull(row: &[String]) -> Option<IplCull> {
    if row.len() != 11 { return None; }
    let cx = row[0].parse::<f32>().ok()?;
    let cy = row[1].parse::<f32>().ok()?;
    let cz = row[2].parse::<f32>().ok()?;
    let x0 = row[3].parse::<f32>().ok()?;
    let y0 = row[4].parse::<f32>().ok()?;
    let z0 = row[5].parse::<f32>().ok()?;
    let x1 = row[6].parse::<f32>().ok()?;
    let y1 = row[7].parse::<f32>().ok()?;
    let z1 = row[8].parse::<f32>().ok()?;
    let flags = row[9].parse::<i32>().ok()?;
    row[10].parse::<i32>().ok()?;
    Some(IplCull { Center: Vec3::new(cx, cy, cz), Min: Vec3::new(x0, y0, z0), Max: Vec3::new(x1, y1, z1), Flags: flags })
}

// occl is a position, three positive sizes, and a rotation.

#[derive(Clone, Debug)]
pub struct IplOccl {
    pub Position: Vec3,
    pub Size: Vec3,
    pub Rotation: f32,
}

// path is one two-column header and the twelve point rows after it. A two-column row in those twelve leaves the section raw.

#[derive(Clone, Debug)]
pub struct IplPathGroup {
    pub A: i32,
    pub B: i32,
    pub Points: Vec<IplPathPoint>,
}

#[derive(Clone, Debug)]
pub struct IplPathPoint {
    pub N0: i32,
    pub N1: i32,
    pub N2: i32,
    pub N3: f32,
    pub N4: f32,
    pub N5: f32,
    pub N6: f32,
    pub N7: i32,
    pub N8: i32,
    pub N9: i32,
    pub N10: i32,
    pub N11: f32,
}

fn iplTryPaths(rows: &[Vec<String>]) -> Option<Vec<IplPathGroup>> {
    if rows.len() % 13 != 0 { return None; }
    let mut groups = Vec::new();
    let mut i = 0;
    while i < rows.len() {
        let head = &rows[i];
        if head.len() != 2 { return None; }
        let a = head[0].parse::<i32>().ok()?;
        let b = head[1].parse::<i32>().ok()?;
        let mut points = Vec::with_capacity(12);
        for n in 0..12 {
            points.push(iplTryPoint(&rows[i + 1 + n])?);
        }
        groups.push(IplPathGroup { A: a, B: b, Points: points });
        i += 13;
    }
    Some(groups)
}

fn iplTryPoint(row: &[String]) -> Option<IplPathPoint> {
    if row.len() != 12 { return None; }
    Some(IplPathPoint {
        N0: row[0].parse::<i32>().ok()?,
        N1: row[1].parse::<i32>().ok()?,
        N2: row[2].parse::<i32>().ok()?,
        N3: row[3].parse::<f32>().ok()?,
        N4: row[4].parse::<f32>().ok()?,
        N5: row[5].parse::<f32>().ok()?,
        N6: row[6].parse::<f32>().ok()?,
        N7: row[7].parse::<i32>().ok()?,
        N8: row[8].parse::<i32>().ok()?,
        N9: row[9].parse::<i32>().ok()?,
        N10: row[10].parse::<i32>().ok()?,
        N11: row[11].parse::<f32>().ok()?,
    })
}

fn iplTryOccl(row: &[String]) -> Option<IplOccl> {
    if row.len() != 7 { return None; }
    Some(IplOccl {
        Position: Vec3::new(row[0].parse::<f32>().ok()?, row[1].parse::<f32>().ok()?, row[2].parse::<f32>().ok()?),
        Size: Vec3::new(row[3].parse::<f32>().ok()?, row[4].parse::<f32>().ok()?, row[5].parse::<f32>().ok()?),
        Rotation: row[6].parse::<f32>().ok()?,
    })
}

// #endregion

// A Vice City main.scm is three GOTO chunks. Offsets in the third chunk are file offsets. Opcodes stay unread.

// #region Binary_Scm

#[derive(Clone, Debug)]
pub struct Binary_Scm {
    pub Game: u8,
    pub Globals: i32,
    pub Models: Vec<String>,
    pub Main: i32,
    pub Largest: i32,
    pub Exclusive: i32,
    pub Offsets: Vec<i32>,
}

impl Binary_Scm {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        if data.len() < 8 || data[0] != 0x02 || data[1] != 0x00 || data[2] != 0x01 { return Err(scmMagic()); }
        let target1 = scmU32(data, 3)?;
        if target1 < 8 || target1 as usize > data.len() { return Err(scmTrunc()); }
        let target1 = target1 as usize;
        if !scmGoto(data, target1) { return Err(if target1 + 7 > data.len() { scmTrunc() } else { scmMagic() }); }
        if target1 > data.len() - 12 { return Err(scmTrunc()); }
        let target2 = scmU32(data, target1 + 3)?;
        if data[target1 + 7] != 0 { return Err(scmVersion()); }
        let modelCount = scmU32(data, target1 + 8)?;
        if modelCount > i32::MAX as u32 { return Err(scmTrunc()); }
        let namesAt = target1 + 12;
        let namesEnd = namesAt as u64 + modelCount as u64 * 24;
        if namesEnd > data.len() as u64 { return Err(scmTrunc()); }
        if namesEnd != target2 as u64 { return Err(scmVersion()); }
        let mut models = Vec::with_capacity(modelCount as usize);
        for i in 0..modelCount as usize { models.push(scmName24(data, namesAt + i * 24)); }
        let target2 = target2 as usize;
        if !scmGoto(data, target2) { return Err(if target2 + 7 > data.len() { scmTrunc() } else { scmMagic() }); }
        if target2 > data.len() - 20 { return Err(scmTrunc()); }
        let target3 = scmU32(data, target2 + 3)?;
        if data[target2 + 7] != 0 { return Err(scmVersion()); }
        let main = scmU32(data, target2 + 8)?;
        let largest = scmU32(data, target2 + 12)?;
        let missionCount = scmU16(data, target2 + 16)?;
        let exclusive = scmU16(data, target2 + 18)?;
        let tableEnd = target2 as u64 + 20 + missionCount as u64 * 4;
        if tableEnd > data.len() as u64 { return Err(scmTrunc()); }
        if tableEnd != target3 as u64 { return Err(scmVersion()); }
        if main > i32::MAX as u32 || largest > i32::MAX as u32 || target3 as u64 + main as u64 > data.len() as u64 { return Err(scmTrunc()); }
        let mut offsets = Vec::with_capacity(missionCount as usize);
        for i in 0..missionCount as usize {
            let off = scmU32(data, target2 + 20 + i * 4)?;
            if off as usize >= data.len() { return Err(scmTrunc()); }
            offsets.push(off as i32);
        }
        Ok(Self {
            Game: data[7],
            Globals: (target1 - 8) as i32,
            Models: models,
            Main: main as i32,
            Largest: largest as i32,
            Exclusive: exclusive as i32,
            Offsets: offsets,
        })
    }
}

impl IHaveMetaInfo for Binary_Scm {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![
            metaLine(format!("Game: {}", scmGame(self.Game))),
            metaLine(format!("Globals: {}", self.Globals)),
            metaLine(format!("Models: {}", self.Models.len())),
        ];
        if let Some(name) = self.Models.iter().find(|name| !name.is_empty()) { items.push(metaLine(format!("Model: {name}"))); }
        items.push(metaLine(format!("Missions: {}", self.Offsets.len())));
        items.push(metaLine(format!("Exclusive: {}", self.Exclusive)));
        items.push(metaLine(format!("Main: {}", self.Main)));
        items.push(metaLine(format!("Largest: {}", self.Largest)));
        vec![MetaInfo::new(Some("Script".into()), Tag::None, items, false)]
    }
}

fn scmGoto(data: &[u8], at: usize) -> bool {
    at + 7 <= data.len() && data[at] == 0x02 && data[at + 1] == 0x00 && data[at + 2] == 0x01
}

fn scmName24(data: &[u8], at: usize) -> String {
    let mut n = 0;
    while n < 24 && data[at + n] != 0 { n += 1; }
    data[at..at + n].iter().map(|b| char::from_u32(*b as u32).unwrap()).collect()
}

fn scmGame(b: u8) -> String {
    if (32..127).contains(&b) { (b as char).to_string() } else { b.to_string() }
}

fn scmU32(data: &[u8], at: usize) -> io::Result<u32> {
    if at > data.len() || data.len() - at < 4 { return Err(scmTrunc()); }
    Ok(u32::from_le_bytes([data[at], data[at + 1], data[at + 2], data[at + 3]]))
}

fn scmU16(data: &[u8], at: usize) -> io::Result<u16> {
    if at > data.len() || data.len() - at < 2 { return Err(scmTrunc()); }
    Ok(u16::from_le_bytes([data[at], data[at + 1]]))
}

fn scmTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Scm: truncated") }
fn scmMagic() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Scm: bad magic") }
fn scmVersion() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Scm: version") }

// #endregion

// handling.cfg is space-separated text. A line whose first character is ; is a comment. ;the end stops the file.

// #region Binary_Handling

#[derive(Clone, Debug)]
pub struct HandlingVehicle {
    pub Id: String,
    pub Mass: f32,
    pub Dimensions: Vec3,
    pub CentreOfMass: Vec3,
    pub PercentSubmerged: i32,
    pub TractionMultiplier: f32,
    pub TractionLoss: f32,
    pub TractionBias: f32,
    pub Gears: i32,
    pub MaxVelocity: f32,
    pub EngineAcceleration: f32,
    pub Drive: String,
    pub Engine: String,
    pub BrakeDeceleration: f32,
    pub BrakeBias: f32,
    pub Abs: i32,
    pub SteeringLock: f32,
    pub SuspensionForce: f32,
    pub SuspensionDamping: f32,
    pub SeatOffset: f32,
    pub CollisionDamage: f32,
    pub Monetary: i32,
    pub SuspensionUpper: f32,
    pub SuspensionLower: f32,
    pub SuspensionBias: f32,
    pub AntiDive: f32,
    pub Flags: i32,
    pub FrontLights: i32,
    pub RearLights: i32,
}

#[derive(Clone, Debug)]
pub struct HandlingBoat {
    pub Id: String,
    pub ThrustY: f32,
    pub ThrustZ: f32,
    pub ThrustAppZ: f32,
    pub AqPlaneForce: f32,
    pub AqPlaneLimit: f32,
    pub AqPlaneOffset: f32,
    pub WaveAudioMult: f32,
    pub MoveRes: Vec3,
    pub TurnRes: Vec3,
    pub LookLRBehindCamHeight: f32,
}

#[derive(Clone, Debug)]
pub struct HandlingBike {
    pub Id: String,
    pub LeanFwdCOM: f32,
    pub LeanFwdForce: f32,
    pub LeanBakCOM: f32,
    pub LeanBackForce: f32,
    pub MaxLean: f32,
    pub FullAnimLean: f32,
    pub DesLean: f32,
    pub SpeedSteer: f32,
    pub SlipSteer: f32,
    pub NoPlayerCOMz: f32,
    pub WheelieAng: f32,
    pub StoppieAng: f32,
    pub WheelieSteer: f32,
    pub WheelieStabMult: f32,
    pub StoppieStabMult: f32,
}

#[derive(Clone, Debug)]
pub struct HandlingFlying {
    pub Id: String,
    pub Thrust: f32,
    pub ThrustFallOff: f32,
    pub Yaw: f32,
    pub YawStab: f32,
    pub SideSlip: f32,
    pub Roll: f32,
    pub RollStab: f32,
    pub Pitch: f32,
    pub PitchStab: f32,
    pub FormLift: f32,
    pub AttackLift: f32,
    pub MoveRes: f32,
    pub TurnRes: Vec3,
    pub SpeedRes: Vec3,
}

#[derive(Clone, Debug)]
pub struct Binary_Handling {
    pub Vehicles: Vec<HandlingVehicle>,
    pub Boats: Vec<HandlingBoat>,
    pub Bikes: Vec<HandlingBike>,
    pub Aircraft: Vec<HandlingFlying>,
}

impl Binary_Handling {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut vehicles = Vec::new();
        let mut boats = Vec::new();
        let mut bikes = Vec::new();
        let mut aircraft = Vec::new();
        let mut ended = false;
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            if line == ";the end" { ended = true; break; }
            if line.is_empty() || line.starts_with(';') { continue; }
            let parts: Vec<&str> = line.split(|c| c == ' ' || c == '\t').filter(|s| !s.is_empty()).collect();
            if parts.is_empty() { continue; }
            let mark = parts[0];
            if mark == "%" || mark == "!" || mark == "$" {
                if mark == "%" && parts.len() == 16 { boats.push(handlingBoat(&parts)?); }
                else if mark == "!" && parts.len() == 17 { bikes.push(handlingBike(&parts)?); }
                else if mark == "$" && parts.len() == 20 { aircraft.push(handlingAircraft(&parts)?); }
                else { return Err(handlingLine()); }
            } else if parts.len() == 33 { vehicles.push(handlingVehicle(&parts)?); }
            else { return Err(handlingLine()); }
        }
        if !ended { return Err(handlingTrunc()); }
        Ok(Self { Vehicles: vehicles, Boats: boats, Bikes: bikes, Aircraft: aircraft })
    }
}

impl IHaveMetaInfo for Binary_Handling {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![
            metaLine(format!("Vehicles: {}", self.Vehicles.len())),
            metaLine(format!("Boats: {}", self.Boats.len())),
            metaLine(format!("Bikes: {}", self.Bikes.len())),
            metaLine(format!("Aircraft: {}", self.Aircraft.len())),
        ];
        if let Some(vehicle) = self.Vehicles.first() {
            items.push(metaLine(format!("Vehicle: {}", vehicle.Id)));
            items.push(metaLine(format!("Mass: {}", vehicle.Mass)));
        }
        vec![MetaInfo::new(Some("Handling".into()), Tag::None, items, false)]
    }
}

fn handlingVehicle(p: &[&str]) -> io::Result<HandlingVehicle> {
    Ok(HandlingVehicle {
        Id: p[0].to_string(), Mass: handlingF(p[1])?, Dimensions: handlingV(p[2], p[3], p[4])?, CentreOfMass: handlingV(p[5], p[6], p[7])?,
        PercentSubmerged: handlingI(p[8])?, TractionMultiplier: handlingF(p[9])?, TractionLoss: handlingF(p[10])?, TractionBias: handlingF(p[11])?,
        Gears: handlingI(p[12])?, MaxVelocity: handlingF(p[13])?, EngineAcceleration: handlingF(p[14])?, Drive: p[15].to_string(), Engine: p[16].to_string(),
        BrakeDeceleration: handlingF(p[17])?, BrakeBias: handlingF(p[18])?, Abs: handlingI(p[19])?, SteeringLock: handlingF(p[20])?,
        SuspensionForce: handlingF(p[21])?, SuspensionDamping: handlingF(p[22])?, SeatOffset: handlingF(p[23])?, CollisionDamage: handlingF(p[24])?,
        Monetary: handlingI(p[25])?, SuspensionUpper: handlingF(p[26])?, SuspensionLower: handlingF(p[27])?, SuspensionBias: handlingF(p[28])?,
        AntiDive: handlingF(p[29])?, Flags: handlingH(p[30])?, FrontLights: handlingI(p[31])?, RearLights: handlingI(p[32])?,
    })
}

fn handlingBoat(p: &[&str]) -> io::Result<HandlingBoat> {
    Ok(HandlingBoat {
        Id: p[1].to_string(), ThrustY: handlingF(p[2])?, ThrustZ: handlingF(p[3])?, ThrustAppZ: handlingF(p[4])?, AqPlaneForce: handlingF(p[5])?,
        AqPlaneLimit: handlingF(p[6])?, AqPlaneOffset: handlingF(p[7])?, WaveAudioMult: handlingF(p[8])?, MoveRes: handlingV(p[9], p[10], p[11])?,
        TurnRes: handlingV(p[12], p[13], p[14])?, LookLRBehindCamHeight: handlingF(p[15])?,
    })
}

fn handlingBike(p: &[&str]) -> io::Result<HandlingBike> {
    Ok(HandlingBike {
        Id: p[1].to_string(), LeanFwdCOM: handlingF(p[2])?, LeanFwdForce: handlingF(p[3])?, LeanBakCOM: handlingF(p[4])?, LeanBackForce: handlingF(p[5])?,
        MaxLean: handlingF(p[6])?, FullAnimLean: handlingF(p[7])?, DesLean: handlingF(p[8])?, SpeedSteer: handlingF(p[9])?, SlipSteer: handlingF(p[10])?,
        NoPlayerCOMz: handlingF(p[11])?, WheelieAng: handlingF(p[12])?, StoppieAng: handlingF(p[13])?, WheelieSteer: handlingF(p[14])?,
        WheelieStabMult: handlingF(p[15])?, StoppieStabMult: handlingF(p[16])?,
    })
}

fn handlingAircraft(p: &[&str]) -> io::Result<HandlingFlying> {
    Ok(HandlingFlying {
        Id: p[1].to_string(), Thrust: handlingF(p[2])?, ThrustFallOff: handlingF(p[3])?, Yaw: handlingF(p[4])?, YawStab: handlingF(p[5])?, SideSlip: handlingF(p[6])?,
        Roll: handlingF(p[7])?, RollStab: handlingF(p[8])?, Pitch: handlingF(p[9])?, PitchStab: handlingF(p[10])?, FormLift: handlingF(p[11])?, AttackLift: handlingF(p[12])?,
        MoveRes: handlingF(p[13])?, TurnRes: handlingV(p[14], p[15], p[16])?, SpeedRes: handlingV(p[17], p[18], p[19])?,
    })
}

fn handlingF(s: &str) -> io::Result<f32> {
    s.parse::<f32>().map_err(|_| handlingLine())
}

fn handlingI(s: &str) -> io::Result<i32> {
    s.parse::<i32>().map_err(|_| handlingLine())
}

fn handlingH(s: &str) -> io::Result<i32> {
    if s.is_empty() || s.len() > 8 || !s.bytes().all(|c| c.is_ascii_hexdigit()) { return Err(handlingLine()); }
    let v = i64::from_str_radix(s, 16).map_err(|_| handlingLine())?;
    if v > i32::MAX as i64 { return Err(handlingLine()); }
    Ok(v as i32)
}

fn handlingV(a: &str, b: &str, c: &str) -> io::Result<Vec3> {
    Ok(Vec3::new(handlingF(a)?, handlingF(b)?, handlingF(c)?))
}

fn handlingTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Handling: truncated") }
fn handlingLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Handling: line") }

// #endregion

// water.dat is comma-separated text. A line whose first character is ; is a comment. A line whose first character is * stops the file.

// #region Binary_Water

#[derive(Clone, Debug)]
pub struct WaterPlane {
    pub Level: f32,
    pub XLeft: f32,
    pub YBottom: f32,
    pub XRight: f32,
    pub YTop: f32,
}

#[derive(Clone, Debug)]
pub struct Binary_Water {
    pub Planes: Vec<WaterPlane>,
}

impl Binary_Water {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut planes = Vec::new();
        let mut ended = false;
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            if line.is_empty() || line.starts_with(';') { continue; }
            if line.starts_with('*') { ended = true; break; }
            let tokens: Vec<&str> = line.split(',').map(|s| s.trim()).filter(|s| !s.is_empty()).collect();
            if tokens.is_empty() { continue; }
            if tokens.len() != 5 { return Err(waterLine()); }
            planes.push(WaterPlane {
                Level: waterF(tokens[0])?, XLeft: waterF(tokens[1])?, YBottom: waterF(tokens[2])?, XRight: waterF(tokens[3])?, YTop: waterF(tokens[4])?,
            });
        }
        if !ended { return Err(waterTrunc()); }
        Ok(Self { Planes: planes })
    }
}

impl IHaveMetaInfo for Binary_Water {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Rects: {}", self.Planes.len()))];
        if let Some(plane) = self.Planes.first() {
            items.push(metaLine(format!("Level: {}", plane.Level)));
        }
        vec![MetaInfo::new(Some("Water".into()), Tag::None, items, false)]
    }
}

fn waterF(s: &str) -> io::Result<f32> {
    s.parse::<f32>().map_err(|_| waterLine())
}

fn waterTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Water: truncated") }
fn waterLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Water: line") }

// #endregion

// weapon.dat is whitespace-separated text. A line whose first character is # is a comment. ENDWEAPONDATA stops the file.
// A row is a name, a fire type, twelve numbers, an animation, nine numbers, a hex flag, and a slot.

// #region Binary_Weapon

#[derive(Clone, Debug)]
pub struct Weapon {
    pub Name: String,
    pub FireType: String,
    pub Anim: String,
    pub Range: f32,
    pub Speed: f32,
    pub Radius: f32,
    pub LifeSpan: f32,
    pub Spread: f32,
    pub FiringRate: i32,
    pub Reload: i32,
    pub Ammo: i32,
    pub Damage: i32,
    pub FireOffset: Vec3,
    pub AnimLoopStart: i32,
    pub AnimLoopEnd: i32,
    pub AnimFire: i32,
    pub Anim2LoopStart: i32,
    pub Anim2LoopEnd: i32,
    pub Anim2Fire: i32,
    pub Breakout: i32,
    pub ModelId: i32,
    pub Model2Id: i32,
    pub Flags: i32,
    pub Slot: i32,
}

#[derive(Clone, Debug)]
pub struct Binary_Weapon {
    pub Weapons: Vec<Weapon>,
}

impl Binary_Weapon {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut weapons = Vec::new();
        let mut ended = false;
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            if line.is_empty() || line.starts_with('#') { continue; }
            let word = line.trim();
            if word.is_empty() { continue; }
            if word.eq_ignore_ascii_case("ENDWEAPONDATA") { ended = true; break; }
            let tokens: Vec<&str> = word.split([' ', '\t']).filter(|s| !s.is_empty()).collect();
            if tokens.len() != 26 { return Err(weaponLine()); }
            weapons.push(weaponOf(&tokens)?);
        }
        if !ended { return Err(weaponTrunc()); }
        Ok(Self { Weapons: weapons })
    }
}

impl IHaveMetaInfo for Binary_Weapon {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Weapons: {}", self.Weapons.len()))];
        if let Some(weapon) = self.Weapons.first() {
            items.push(metaLine(format!("Weapon: {}", weapon.Name)));
            items.push(metaLine(format!("Fire: {}", weapon.FireType)));
            items.push(metaLine(format!("Slot: {}", weapon.Slot)));
        }
        vec![MetaInfo::new(Some("Weapons".into()), Tag::None, items, false)]
    }
}

fn weaponOf(p: &[&str]) -> io::Result<Weapon> {
    Ok(Weapon {
        Name: p[0].to_string(), FireType: p[1].to_string(), Range: weaponF(p[2])?, FiringRate: weaponI(p[3])?, Reload: weaponI(p[4])?, Ammo: weaponI(p[5])?, Damage: weaponI(p[6])?,
        Speed: weaponF(p[7])?, Radius: weaponF(p[8])?, LifeSpan: weaponF(p[9])?, Spread: weaponF(p[10])?, FireOffset: Vec3::new(weaponF(p[11])?, weaponF(p[12])?, weaponF(p[13])?), Anim: p[14].to_string(),
        AnimLoopStart: weaponI(p[15])?, AnimLoopEnd: weaponI(p[16])?, AnimFire: weaponI(p[17])?, Anim2LoopStart: weaponI(p[18])?, Anim2LoopEnd: weaponI(p[19])?,
        Anim2Fire: weaponI(p[20])?, Breakout: weaponI(p[21])?, ModelId: weaponI(p[22])?, Model2Id: weaponI(p[23])?, Flags: weaponH(p[24])?, Slot: weaponI(p[25])?,
    })
}

fn weaponF(s: &str) -> io::Result<f32> { s.parse::<f32>().map_err(|_| weaponLine()) }
fn weaponI(s: &str) -> io::Result<i32> { s.parse::<i32>().map_err(|_| weaponLine()) }
fn weaponH(s: &str) -> io::Result<i32> { i32::from_str_radix(s, 16).map_err(|_| weaponLine()) }
fn weaponTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Weapon: truncated") }
fn weaponLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Weapon: line") }

// #endregion

// A .zon file is one zone section. A row is a name, a type, two corners, and a level. end closes it.

// #region Binary_Zone

#[derive(Clone, Debug)]
pub struct Zone {
    pub Name: String,
    pub Type: i32,
    pub Min: Vec3,
    pub Max: Vec3,
    pub Level: i32,
}

#[derive(Clone, Debug)]
pub struct Binary_Zone {
    pub Zones: Vec<Zone>,
}

impl Binary_Zone {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut zones = Vec::new();
        let mut opened = false;
        let mut ended = false;
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            if line.is_empty() || line.starts_with('#') || line.starts_with(';') { continue; }
            let word = line.trim();
            if word.is_empty() { continue; }
            if !opened {
                if word.eq_ignore_ascii_case("zone") { opened = true; continue; }
                return Err(zoneMagic());
            }
            if word.eq_ignore_ascii_case("end") { ended = true; break; }
            let parts: Vec<&str> = word.split(',').map(|s| s.trim()).collect();
            if parts.len() != 9 || parts.iter().any(|s| s.is_empty()) { return Err(zoneLine()); }
            zones.push(Zone {
                Name: parts[0].to_string(), Type: zoneI(parts[1])?, Min: zoneV(parts[2], parts[3], parts[4])?, Max: zoneV(parts[5], parts[6], parts[7])?, Level: zoneI(parts[8])?,
            });
        }
        if !opened { return Err(zoneMagic()); }
        if !ended { return Err(zoneTrunc()); }
        Ok(Self { Zones: zones })
    }
}

impl IHaveMetaInfo for Binary_Zone {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Zones: {}", self.Zones.len()))];
        if let Some(zone) = self.Zones.first() {
            items.push(metaLine(format!("Zone: {}", zone.Name)));
            items.push(metaLine(format!("Type: {}", zone.Type)));
        }
        vec![MetaInfo::new(Some("Zones".into()), Tag::None, items, false)]
    }
}

fn zoneF(s: &str) -> io::Result<f32> {
    s.parse::<f32>().map_err(|_| zoneLine())
}

fn zoneI(s: &str) -> io::Result<i32> {
    s.parse::<i32>().map_err(|_| zoneLine())
}

fn zoneV(a: &str, b: &str, c: &str) -> io::Result<Vec3> {
    Ok(Vec3::new(zoneF(a)?, zoneF(b)?, zoneF(c)?))
}

fn zoneMagic() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Zone: bad magic") }
fn zoneTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Zone: truncated") }
fn zoneLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Zone: line") }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::cell::Cell;
    use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
    use std::path::Path;
    use std::rc::Rc;
    use gamex::binary::{getResult, BinaryState};
    use gamex::family::FamilyGame;
    use gamex::meta::Tag;
    use super::{sdtFiles, sdtWav};
    use openx_vfx::vfx::{DirectoryFileSystem, FileSystem, VirtualFileSystem};

    fn archive(path: &str) -> BinaryArchive {
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), FamilyGame::empty(), None, Some(path), Tag::None);
        BinaryArchive::new(None, state, Some(Binary_RenderWare::current()))
    }

    fn readArchive(arc: &BinaryArchive, img: &mut dyn VfsRead) -> io::Result<()> {
        getResult(Binary_RenderWare.read(arc, Some(img), &Tag::None))
    }

    struct Limited {
        len: u64,
        pos: u64,
        head: Vec<u8>,
        reads: Rc<Cell<u64>>,
    }

    impl Read for Limited {
        fn read(&mut self, buf: &mut [u8]) -> io::Result<usize> {
            if self.pos >= self.head.len() as u64 { return Err(Error::new(ErrorKind::InvalidData, "img body")); }
            let n = std::cmp::min(buf.len(), self.head.len() - self.pos as usize);
            buf[..n].copy_from_slice(&self.head[self.pos as usize..self.pos as usize + n]);
            self.pos += n as u64;
            self.reads.set(self.reads.get() + n as u64);
            Ok(n)
        }
    }

    impl Seek for Limited {
        fn seek(&mut self, pos: SeekFrom) -> io::Result<u64> {
            let next = match pos {
                SeekFrom::Start(n) => n as i64,
                SeekFrom::End(n) => self.len as i64 + n,
                SeekFrom::Current(n) => self.pos as i64 + n,
            };
            if next < 0 { return Err(Error::new(ErrorKind::InvalidInput, "seek")); }
            self.pos = next as u64;
            Ok(self.pos)
        }
    }

    fn dirRecord(sector: u32, size: u32, name: &str) -> Vec<u8> {
        let mut raw = vec![0u8; 32];
        raw[0..4].copy_from_slice(&sector.to_le_bytes());
        raw[4..8].copy_from_slice(&size.to_le_bytes());
        raw[8..8 + name.len()].copy_from_slice(name.as_bytes());
        raw
    }

    #[test]
    fn ver2ListsTheDirectoryAndReadsOneEntry() {
        let mut img = vec![0u8; 3 * 2048];
        img[0..4].copy_from_slice(b"VER2");
        img[4..8].copy_from_slice(&2u32.to_le_bytes());
        let mut e0 = dirRecord(1, 1, "a.dff");
        // version 2 stores two uint16 sizes after the offset. Rewrite bytes 4..8.
        e0[4..6].copy_from_slice(&1u16.to_le_bytes());
        e0[6..8].copy_from_slice(&1u16.to_le_bytes());
        let mut e1 = dirRecord(2, 0, "b.txd");
        e1[4..6].copy_from_slice(&2u16.to_le_bytes());
        e1[6..8].copy_from_slice(&1u16.to_le_bytes());
        img[8..40].copy_from_slice(&e0);
        img[40..72].copy_from_slice(&e1);
        img[2048..2052].copy_from_slice(b"AAAA");
        img[4096..4100].copy_from_slice(b"BBBB");
        let reads = Rc::new(Cell::new(0u64));
        let mut cursor = Count { inner: Cursor::new(img), reads: reads.clone() };
        let arc = archive("ver2.img");
        readArchive(&arc, &mut cursor).unwrap();
        assert_eq!(cursor.stream_position().unwrap(), 72);
        assert_eq!(reads.get(), 72);
        let files = arc.files().unwrap();
        assert_eq!(files.len(), 2);
        assert_eq!(files[0].path, "a.dff");
        assert_eq!(files[0].offset, 2048);
        assert_eq!(files[0].fileSize, 2048);
        assert_eq!(files[0].packedSize, 2048);
        assert_eq!(files[1].path, "b.txd");
        assert_eq!(files[1].fileSize, 4096);
        assert_eq!(files[1].packedSize, 2048);
        let mut body = getResult(Binary_RenderWare.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[1], &Tag::None)).unwrap().unwrap();
        let mut got = Vec::new();
        body.read_to_end(&mut got).unwrap();
        assert_eq!(got.len(), 2048);
        assert_eq!(&got[..4], b"BBBB");
        assert!(reads.get() < 72 + 2048 + 64);
    }

    #[test]
    fn ver2ZeroCountIsEmpty() {
        let img = b"VER2\0\0\0\0".to_vec();
        let arc = archive("empty.img");
        let mut cursor = Cursor::new(img);
        readArchive(&arc, &mut cursor).unwrap();
        assert!(arc.files().unwrap().is_empty());
    }

    #[test]
    fn version1ReadsTheSiblingDirAndNotTheImgBody() {
        let dir = std::env::temp_dir().join("gamex-renderware-v1");
        let _ = std::fs::create_dir_all(&dir);
        let imgPath = dir.join("pack.img");
        let dirPath = dir.join("pack.dir");
        std::fs::write(&dirPath, dirRecord(0, 1, "radar.txd")).unwrap();
        let reads = Rc::new(Cell::new(0u64));
        let mut img = Limited { len: 327487488, pos: 0, head: b"XXXX".to_vec(), reads: reads.clone() };
        let arc = archive(&imgPath.to_string_lossy());
        readArchive(&arc, &mut img).unwrap();
        assert_eq!(reads.get(), 4);
        assert_eq!(img.pos, 4);
        let files = arc.files().unwrap();
        assert_eq!(files.len(), 1);
        assert_eq!(files[0].path, "radar.txd");
        assert_eq!(files[0].offset, 0);
        assert_eq!(files[0].packedSize, 2048);
        let _ = std::fs::remove_file(&dirPath);
        let _ = std::fs::remove_file(&imgPath);
    }

    #[test]
    fn version1OpensTheDirThroughTheVfs() {
        let mut record = dirRecord(0, 1, "x.dff");
        record[8] = 0xE9;
        let mut files = std::collections::HashMap::new();
        files.insert("C:/no/such/models/gta3.dir".to_string(), record);
        let mut arc = archive("C:/no/such/models/gta3.img");
        arc.base.vfx = Arc::new(VirtualFileSystem::new(files));
        let mut img = Cursor::new(vec![b'X'; 2048]);
        readArchive(&arc, &mut img).unwrap();
        assert_eq!(arc.files().unwrap()[0].path, "?.dff");
        assert_eq!(img.stream_position().unwrap(), 4);
    }

    #[test]
    fn badMagicAndAShortDirectoryThrow() {
        let arc = archive("C:/no/missing.img");
        let mut short = Cursor::new(vec![1u8, 2, 3]);
        let err = readArchive(&arc, &mut short).unwrap_err();
        assert!(err.to_string().contains("bad magic"), "{err}");
        let mut bare = Cursor::new(b"XXXX".to_vec());
        let err = readArchive(&arc, &mut bare).unwrap_err();
        assert!(err.to_string().contains("bad magic"), "{err}");
        let mut ver2 = Cursor::new(b"VER2".to_vec());
        let err = readArchive(&arc, &mut ver2).unwrap_err();
        assert!(err.to_string().contains("short directory"), "{err}");
        let mut cut = b"VER2".to_vec();
        cut.extend(&1u32.to_le_bytes());
        cut.extend(std::iter::repeat(0u8).take(16));
        let mut cut = Cursor::new(cut);
        let err = readArchive(&arc, &mut cut).unwrap_err();
        assert!(err.to_string().contains("short directory"), "{err}");
        let dir = std::env::temp_dir().join("gamex-renderware-short");
        let _ = std::fs::create_dir_all(&dir);
        let imgPath = dir.join("bad.img");
        let dirPath = dir.join("bad.dir");
        std::fs::write(&dirPath, vec![0u8; 31]).unwrap();
        let mut img = Cursor::new(vec![b'Z'; 64]);
        let arc = archive(&imgPath.to_string_lossy());
        let err = readArchive(&arc, &mut img).unwrap_err();
        assert!(err.to_string().contains("short directory"), "{err}");
        std::fs::write(&dirPath, dirRecord(9, 1, "past.dff")).unwrap();
        let mut img = Cursor::new(vec![b'Z'; 2048]);
        let err = readArchive(&arc, &mut img).unwrap_err();
        assert!(err.to_string().contains("short directory"), "{err}");
        let _ = std::fs::remove_file(&dirPath);
    }

    #[test]
    fn viceCityRoot() -> Option<std::path::PathBuf> {
        for root in [r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City", r"C:\Users\smorey01\Games\Grand Theft Auto Vice City", r"C:\_GITHUB\Grand Theft Auto Vice City"] {
            let path = Path::new(root);
            if path.join(r"models\gta3.img").is_file() { return Some(path.to_path_buf()); }
        }
        None
    }

    #[test]
    fn scmHeaderReadsTheRetailScript() {
        let Some(root) = viceCityRoot() else { return; };
        let path = root.join(r"data\main.scm");
        let data = std::fs::read(&path).unwrap();
        let scm = Binary_Scm::read(&data).unwrap();
        assert_eq!(scm.Game, b'm');
        assert_eq!(scm.Globals, 34328);
        assert_eq!(scm.Models.len(), 204);
        assert_eq!(scm.Models[0], "");
        assert_eq!(scm.Models[1], "DTN_STADDOORA");
        assert_eq!(scm.Main, 204596);
        assert_eq!(scm.Largest, 32408);
        assert_eq!(scm.Exclusive, 0);
        assert_eq!(scm.Offsets.len(), 97);
        assert_eq!(scm.Offsets[0], 0x31F34);
        assert_eq!(scm.Offsets[96], 0x134087);
        let err = Binary_Scm::read(&[0x02, 0x00, 0x06]).unwrap_err();
        assert!(err.to_string().contains("bad magic"), "{err}");
    }

    #[test]
    fn handlingStopsAtTheEndAndKeepsTheFourRows() {
        let text = b"LANDSTAL 1700.0 2.0 5.0 2.0 0.0 0.0 0.0 85 0.85 0.85 0.51 5 160.0 20.0 4 D 6.2 0.60 0 35.0 1.7 0.08 0.27 0.23 25000 0.25 -0.15 0.5 0.25 C00B 0 1\n% PREDATOR 0.79 0.5 0.6 7.0 0.60 -1.9 4.0 0.8 0.998 0.998 0.85 0.98 0.97 4.0\n;skip\n! BIKE 0.33 0.15 0.28 0.15 45.0 38.0 0.93 0.70 0.5 0.1 35.0 -40.0 -0.009 0.7 0.6\n$ SEAPLANE 0.0032 0.97 -0.00018 0.006 0.10 0.002 -0.007 0.0002 0.0080 0.012 0.19 1.0 0.998 0.997 0.990 0.0 200.0 0.0\n;the end\n";
        let h = Binary_Handling::read(text).unwrap();
        assert_eq!(h.Vehicles.len(), 1);
        assert_eq!(h.Vehicles[0].Id, "LANDSTAL");
        assert_eq!(h.Vehicles[0].Mass, 1700.0);
        assert_eq!(h.Vehicles[0].Flags, 0xC00B);
        assert_eq!(h.Vehicles[0].Drive, "4");
        assert_eq!(h.Vehicles[0].Engine, "D");
        assert_eq!(h.Boats[0].ThrustY, "0.79".parse::<f32>().unwrap());
        assert_eq!(h.Bikes[0].LeanFwdCOM, "0.33".parse::<f32>().unwrap());
        assert_eq!(h.Aircraft[0].Thrust, "0.0032".parse::<f32>().unwrap());
        assert!(Binary_Handling::read(b"; comment\n").unwrap_err().to_string().contains("truncated"));
        assert!(Binary_Handling::read(b"% ONLY\n;the end\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn handlingCfgReadsTheRetailFile() {
        let Some(root) = viceCityRoot() else { return; };
        let path = root.join(r"data\handling.cfg");
        let data = std::fs::read(&path).unwrap();
        let h = Binary_Handling::read(&data).unwrap();
        assert_eq!(h.Vehicles.len(), 106);
        assert_eq!(h.Boats.len(), 11);
        assert_eq!(h.Bikes.len(), 5);
        assert_eq!(h.Aircraft.len(), 10);
        assert_eq!(h.Vehicles[0].Id, "LANDSTAL");
        assert_eq!(h.Vehicles[0].Mass, 1700.0);
        assert_eq!(h.Vehicles[0].Flags, 0xC00B);
        assert_eq!(h.Vehicles[0].Drive, "4");
        assert_eq!(h.Vehicles[0].Engine, "D");
        assert_eq!(h.Vehicles[0].FrontLights, 0);
        assert_eq!(h.Vehicles[0].RearLights, 1);
        assert_eq!(h.Boats[0].Id, "PREDATOR");
        assert_eq!(h.Boats[0].ThrustY, "0.79".parse::<f32>().unwrap());
        assert_eq!(h.Bikes[0].Id, "BIKE");
        assert_eq!(h.Bikes[0].LeanFwdCOM, "0.33".parse::<f32>().unwrap());
        assert_eq!(h.Aircraft[0].Id, "SEAPLANE");
        assert_eq!(h.Aircraft[0].Thrust, "0.0032".parse::<f32>().unwrap());
        assert_eq!(h.Vehicles.iter().find(|v| v.Id == "RCCOPTER").unwrap().Engine, "p");
    }

    #[test]
    fn waterStopsAtTheStarAndKeepsOneRect() {
        let text = b"; comment\n6.0,\t-3000.0,\t\t-3000.0,\t\t3000.0,\t\t3000.0,\t\t\n;0.0, -4479.0, -4479.0, 4479.0, 4479.0,\n* ;end of file\n";
        let w = Binary_Water::read(text).unwrap();
        assert_eq!(w.Planes.len(), 1);
        assert_eq!(w.Planes[0].Level, "6.0".parse::<f32>().unwrap());
        assert_eq!(w.Planes[0].XLeft, "-3000.0".parse::<f32>().unwrap());
        assert_eq!(w.Planes[0].YBottom, "-3000.0".parse::<f32>().unwrap());
        assert_eq!(w.Planes[0].XRight, "3000.0".parse::<f32>().unwrap());
        assert_eq!(w.Planes[0].YTop, "3000.0".parse::<f32>().unwrap());
        assert!(Binary_Water::read(b"; comment\n").unwrap_err().to_string().contains("truncated"));
        assert!(Binary_Water::read(b"6.0, 1.0\n* ;end\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn waterDatReadsTheRetailFile() {
        let Some(root) = viceCityRoot() else { return; };
        let path = root.join(r"data\water.dat");
        let data = std::fs::read(&path).unwrap();
        let w = Binary_Water::read(&data).unwrap();
        assert_eq!(w.Planes.len(), 1);
        assert_eq!(w.Planes[0].Level, "6.0".parse::<f32>().unwrap());
        assert_eq!(w.Planes[0].XLeft, "-3000.0".parse::<f32>().unwrap());
        assert_eq!(w.Planes[0].YBottom, "-3000.0".parse::<f32>().unwrap());
        assert_eq!(w.Planes[0].XRight, "3000.0".parse::<f32>().unwrap());
        assert_eq!(w.Planes[0].YTop, "3000.0".parse::<f32>().unwrap());
    }

    #[test]
    fn weaponStopsAtEndAndKeepsTheRow() {
        let text = b"# comment\nUnarmed MELEE 2.4 250 100 1000 8 -1.0 0.6 -1.0 -1.0 0.1 0.65 0.30 unarmed 0 99 6 0 99 12 99 -1 -1 102000 0\nENDWEAPONDATA\n";
        let w = Binary_Weapon::read(text).unwrap();
        assert_eq!(w.Weapons.len(), 1);
        assert_eq!(w.Weapons[0].Name, "Unarmed");
        assert_eq!(w.Weapons[0].FireType, "MELEE");
        assert_eq!(w.Weapons[0].Range, "2.4".parse::<f32>().unwrap());
        assert_eq!(w.Weapons[0].Flags, 0x102000);
        assert_eq!(w.Weapons[0].Slot, 0);
        assert!(Binary_Weapon::read(b"# comment\n").unwrap_err().to_string().contains("truncated"));
        assert!(Binary_Weapon::read(b"Unarmed MELEE\nENDWEAPONDATA\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn weaponDatReadsTheRetailFile() {
        let Some(root) = viceCityRoot() else { return; };
        let path = root.join(r"data\weapon.dat");
        let data = std::fs::read(&path).unwrap();
        let w = Binary_Weapon::read(&data).unwrap();
        assert_eq!(w.Weapons.len(), 37);
        assert_eq!(w.Weapons[0].Name, "Unarmed");
        assert_eq!(w.Weapons[0].FireType, "MELEE");
        assert_eq!(w.Weapons[0].Range, "2.4".parse::<f32>().unwrap());
        assert_eq!(w.Weapons[0].Flags, 0x102000);
        assert_eq!(w.Weapons[0].Slot, 0);
        let python = w.Weapons.iter().find(|v| v.Name == "Python").unwrap();
        assert_eq!(python.FireType, "INSTANT_HIT");
        assert_eq!(python.Damage, 135);
        assert_eq!(python.Flags, 0x28040);
        assert_eq!(python.ModelId, 275);
        assert_eq!(python.Slot, 3);
        let colt = w.Weapons.iter().find(|v| v.Name == "Colt45").unwrap();
        assert_eq!(colt.Flags, 0x680C0);
        let camera = w.Weapons.iter().find(|v| v.Name == "Camera").unwrap();
        assert_eq!(camera.FireType, "CAMERA");
        assert_eq!(camera.Slot, 9);
    }

    #[test]
    fn zoneStopsAtEndAndKeepsTheRow() {
        let text = b"# note\nzone\nRich2, 2, -41.223, -1696.02, 0.0, 158.777, -1476.02, 100.0, 1\nend\n";
        let z = Binary_Zone::read(text).unwrap();
        assert_eq!(z.Zones.len(), 1);
        assert_eq!(z.Zones[0].Name, "Rich2");
        assert_eq!(z.Zones[0].Type, 2);
        assert_eq!(z.Zones[0].Level, 1);
        assert_eq!(z.Zones[0].Min.x, "-41.223".parse::<f32>().unwrap());
        assert_eq!(z.Zones[0].Min.y, "-1696.02".parse::<f32>().unwrap());
        assert!(Binary_Zone::read(b"Rich2, 2, 0, 0, 0, 1, 1, 1, 1\n").unwrap_err().to_string().contains("bad magic"));
        assert!(Binary_Zone::read(b"zone\n").unwrap_err().to_string().contains("truncated"));
        assert!(Binary_Zone::read(b"zone\nRich2, 2, 0, 0, 0, 1, 1, 1\nend\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn zoneFilesReadTheRetailBoxes() {
        let Some(root) = viceCityRoot() else { return; };
        let root = root.join("data");
        let info = root.join("info.zon");
        let info = Binary_Zone::read(&std::fs::read(&info).unwrap()).unwrap();
        assert_eq!(info.Zones.len(), 165);
        assert_eq!(info.Zones[0].Name, "Rich2");
        assert_eq!(info.Zones[0].Type, 2);
        assert_eq!(info.Zones[0].Level, 1);
        assert_eq!(info.Zones[0].Min.x, "-41.223".parse::<f32>().unwrap());
        assert_eq!(info.Zones[164].Name, "Airport");
        let map = Binary_Zone::read(&std::fs::read(root.join("map.zon")).unwrap()).unwrap();
        assert_eq!(map.Zones.len(), 33);
        assert_eq!(map.Zones[0].Name, "Box01");
        assert_eq!(map.Zones[0].Type, 3);
        assert_eq!(map.Zones[0].Level, 2);
        assert_eq!(map.Zones[0].Min.z, "-400.0".parse::<f32>().unwrap());
        assert_eq!(map.Zones[32].Name, "Box06");
        let navig = Binary_Zone::read(&std::fs::read(root.join("navig.zon")).unwrap()).unwrap();
        assert_eq!(navig.Zones.len(), 12);
        assert_eq!(navig.Zones[0].Name, "DTOWN");
        assert_eq!(navig.Zones[0].Type, 0);
        assert_eq!(navig.Zones[8].Name, "JUNKY");
        assert_eq!(navig.Zones[8].Type, 1);
        assert_eq!(navig.Zones[11].Name, "HAITI");
    }

    #[test]
    fn viceCityListsTheDirectory() {
        let Some(root) = viceCityRoot() else { return; };
        let cuts = root.join(r"anim\cuts.img");
        let mut file = std::fs::File::open(&cuts).unwrap();
        let reads = Rc::new(Cell::new(0u64));
        let mut img = Count { inner: &mut file, reads: reads.clone() };
        let arc = archive(&cuts.to_string_lossy());
        readArchive(&arc, &mut img).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files.len(), 148);
        assert_eq!(files[0].path, "ass_1.ifp");
        assert_eq!(files[0].packedSize, 130 * 2048);
        assert_eq!(img.stream_position().unwrap(), 4);
        assert_eq!(reads.get(), 4);
        let mut body = getResult(Binary_RenderWare.readData(&arc, Some(&mut img as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
        let mut got = [0u8; 4];
        body.read_exact(&mut got).unwrap();
        assert_eq!(&got, b"ANPK");
        let gta = root.join(r"models\gta3.img");
        let mut file = std::fs::File::open(&gta).unwrap();
        let reads = Rc::new(Cell::new(0u64));
        let mut img = Count { inner: &mut file, reads: reads.clone() };
        let arc = archive(&gta.to_string_lossy());
        readArchive(&arc, &mut img).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files.len(), 6043);
        assert_eq!(files[0].path, "radar00.txd");
        assert_eq!(files[0].packedSize, 5 * 2048);
        assert_eq!(reads.get(), 4);
        let mut body = getResult(Binary_RenderWare.readData(&arc, Some(&mut img as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
        let mut got = [0u8; 4];
        body.read_exact(&mut got).unwrap();
        assert_eq!(got[0], 0x16);
        assert!(reads.get() < 4 + 5 * 2048 + 64);
    }

    struct Count<R> {
        inner: R,
        reads: Rc<Cell<u64>>,
    }

    impl<R: Read> Read for Count<R> {
        fn read(&mut self, buf: &mut [u8]) -> io::Result<usize> {
            let n = self.inner.read(buf)?;
            self.reads.set(self.reads.get() + n as u64);
            Ok(n)
        }
    }

    impl<R: Seek> Seek for Count<R> {
        fn seek(&mut self, pos: SeekFrom) -> io::Result<u64> { self.inner.seek(pos) }
    }

    #[test]
    fn aHighByteBecomesAQuestionMark() {
        let mut img = b"VER2".to_vec();
        img.extend(&1u32.to_le_bytes());
        let mut rec = dirRecord(0, 1, "a.dff");
        rec[9] = 0x80;
        img.extend(&rec);
        img.resize(2048, 0);
        let arc = archive("one.img");
        let mut cursor = Cursor::new(img);
        readArchive(&arc, &mut cursor).unwrap();
        assert_eq!(arc.files().unwrap()[0].path, "a?dff");
    }

    fn chunk(typ: u32, payload: &[u8]) -> Vec<u8> {
        let mut v = Vec::new();
        v.extend(typ.to_le_bytes());
        v.extend((payload.len() as u32).to_le_bytes());
        v.extend(0u32.to_le_bytes());
        v.extend(payload);
        v
    }

    fn native(name: &str, raster: u32, w: u16, h: u16, comp: u8, depth: u8, palette: &[u8], pixels: &[u8]) -> Vec<u8> {
        let mut head = vec![0u8; 88];
        head[0] = 8;
        head[8..8 + name.len()].copy_from_slice(name.as_bytes());
        head[72..76].copy_from_slice(&raster.to_le_bytes());
        head[80..82].copy_from_slice(&w.to_le_bytes());
        head[82..84].copy_from_slice(&h.to_le_bytes());
        head[84] = depth;
        head[85] = 1;
        head[86] = 4;
        head[87] = comp;
        let mut body = head;
        body.extend(palette);
        body.extend((pixels.len() as u32).to_le_bytes());
        body.extend(pixels);
        chunk(21, &chunk(1, &body))
    }

    fn dict(textures: &[Vec<u8>]) -> Vec<u8> {
        let mut payload = chunk(1, &(textures.len() as u32).to_le_bytes());
        for texture in textures { payload.extend(texture); }
        chunk(22, &payload)
    }

    #[test]
    fn txdReadsDxtAndPalette() {
        let dxt = [1u8, 2, 3, 4, 5, 6, 7, 8];
        let txd = Binary_Txd::read(&dict(&[native("wheel", 0x200, 4, 4, 1, 16, &[], &dxt)])).unwrap();
        assert_eq!(txd.maxId(), 1);
        assert_eq!(txd.selectNames[0], "wheel");
        assert_eq!(txd.width(), 4);
        assert_eq!(txd.faces[0].format.0, TextureFormat::DXT1);
        assert_eq!(txd.faces[0].bytes, dxt);
        let alpha = Binary_Txd::read(&dict(&[native("dot", 0x100, 4, 4, 1, 16, &[], &dxt)])).unwrap();
        assert_eq!(alpha.faces[0].format.0, TextureFormat::DXT1A);
        let mut palette = vec![0u8; 1024];
        palette[0] = 10; palette[1] = 20; palette[2] = 30; palette[3] = 255;
        let pal = Binary_Txd::read(&dict(&[native("intro", 0x2600, 1, 1, 0, 8, &palette, &[0])])).unwrap();
        assert_eq!(pal.faces[0].format.0, TextureFormat::RGBA32);
        assert_eq!(pal.faces[0].bytes, vec![10, 20, 30, 255]);
        let wide = native("a", 0x200, 4, 4, 1, 16, &[], &dxt);
        let tall = native("b", 0x300, 8, 4, 3, 16, &[], &[0u8; 32]);
        let two = Binary_Txd::read(&dict(&[wide, tall])).unwrap();
        assert_eq!(two.selectNames, vec!["a".to_string(), "b".to_string()]);
        two.select(1);
        assert_eq!(two.width(), 8);
        assert_eq!(two.faces[1].format.0, TextureFormat::DXT3);
        assert!(Binary_Txd::read(&dict(&[native("x", 0x200, 4, 4, 1, 16, &[], &dxt)])).is_ok());
        let mut bad = dict(&[native("x", 0x200, 4, 4, 1, 16, &[], &dxt)]);
        // dict header, count struct, native header, struct header, then the platform byte.
        assert_eq!(bad[52], 8);
        bad[52] = 9;
        let err = Binary_Txd::read(&bad).unwrap_err();
        assert_eq!(err.to_string(), "Binary_Txd: platform");
        assert_eq!(Binary_Txd::read(&[0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]).unwrap_err().to_string(), "Binary_Txd: bad magic");
    }

    #[test]
    fn viceCityTxd() {
        let Some(root) = viceCityRoot() else { return; };
        let wheels = std::fs::read(root.join(r"models\generic\wheels.TXD")).unwrap();
        let txd = Binary_Txd::read(&wheels).unwrap();
        assert_eq!(txd.maxId(), 11);
        assert_eq!(txd.selectNames[0], "wheel_sport64");
        assert_eq!(txd.width(), 64);
        assert_eq!(txd.height(), 64);
        assert_eq!(txd.faces[0].format.0, TextureFormat::DXT1);
        assert_eq!(txd.faces[0].bytes.len(), 2048);
        let hud = std::fs::read(root.join(r"models\hud.txd")).unwrap();
        let hud = Binary_Txd::read(&hud).unwrap();
        let view = hud.selectNames.iter().position(|n| n == "viewfinder_128").unwrap();
        hud.select(view as i32);
        assert_eq!(hud.width(), 128);
        assert_eq!(hud.height(), 128);
        assert_eq!(hud.faces[view].format.0, TextureFormat::DXT3);
        assert_eq!(hud.faces[view].bytes.len(), 16384);
        let intro = std::fs::read(root.join(r"txd\intro1.txd")).unwrap();
        let intro = Binary_Txd::read(&intro).unwrap();
        assert_eq!(intro.selectNames[0], "intro1");
        assert_eq!(intro.width(), 512);
        assert_eq!(intro.height(), 512);
        assert_eq!(intro.faces[0].format.0, TextureFormat::RGBA32);
        assert_eq!(intro.faces[0].bytes.len(), 512 * 512 * 4);
    }

    #[test]
    fn dffRejectsAShortHeader() {
        assert_eq!(Binary_Dff::read(&[0u8; 12]).unwrap_err().to_string(), "Binary_Dff: bad magic");
        assert_eq!(Binary_Dff::read(&[0u8; 11]).unwrap_err().to_string(), "Binary_Dff: truncated");
    }

    #[test]
    fn viceCityDff() {
        let Some(root) = viceCityRoot() else { return; };
        let arrow = Binary_Dff::read(&std::fs::read(root.join(r"models\generic\arrow.DFF")).unwrap()).unwrap();
        assert_eq!(arrow.Version, 0x31000);
        assert_eq!(arrow.Geoms.len(), 1);
        assert_eq!(arrow.Frames.len(), 1);
        assert_eq!(arrow.Atomics.len(), 1);
        assert_eq!(arrow.Geoms[0].Positions.len(), 138);
        assert_eq!(arrow.Geoms[0].Indices.len(), 52 * 3);
        assert_eq!(&arrow.Geoms[0].Indices[..3], &[1, 0, 2]);
        assert_eq!(arrow.Geoms[0].Materials[0].Texture, "");
        assert_eq!(arrow.Atomics[0].Flags, 5);
        let mesh = crate::criterion::engines::dff_object_builder::toGeometry(&arrow);
        assert_eq!(mesh.Vertices.len(), 138);
        assert_eq!(mesh.Submeshes.len(), 1);
        assert_eq!(mesh.Vertices[0], arrow.Geoms[0].Positions[0]);
        let wheels = Binary_Dff::read(&std::fs::read(root.join(r"models\generic\wheels.DFF")).unwrap()).unwrap();
        assert_eq!(wheels.Version, 0x33002);
        assert_eq!(wheels.Geoms.len(), 20);
        assert_eq!(wheels.Frames.len(), 31);
        assert_eq!(wheels.Atomics.len(), 20);
        assert_eq!(wheels.Geoms[0].Flags, 0x10037);
        assert_eq!(wheels.Geoms[0].Positions.len(), 60);
        assert_eq!(wheels.Geoms[0].UVs.len(), 60);
        assert_eq!(&wheels.Geoms[0].Indices[..3], &[44, 40, 41]);
        assert_eq!(wheels.Geoms[0].Materials[0].Texture, "wheel_smallcar64");
        assert_eq!(wheels.Geoms[0].Materials[1].Texture, "tyre64a");
        assert_eq!(wheels.Atomics[0].Frame, 29);
        let mesh = crate::criterion::engines::dff_object_builder::toGeometry(&wheels);
        let local = wheels.Geoms[0].Positions[0];
        let world = mesh.Vertices[0];
        assert_ne!(world, local);
        assert!((world.x + 0.25242546).abs() < 1e-5 && (world.y - 7.254329).abs() < 1e-4, "{world:?}");
        assert!(mesh.Vertices.len() > 60);
        assert_eq!(mesh.Submeshes.len(), 50);
        let air = Binary_Dff::read(&std::fs::read(root.join(r"models\generic\air_vlo.DFF")).unwrap()).unwrap();
        assert_eq!(air.Geoms[0].Positions.len(), 145);
        assert_eq!(air.Geoms[0].Indices.len(), 91 * 3);
        assert_eq!(air.Geoms[0].Flags, 0x75);
        assert_eq!(air.Geoms[0].Materials[0].Color, 0xFFBFBFBF);
        assert_eq!(air.Geoms[0].Materials[1].Color, 0xFF6F6F6F);
        let mesh = crate::criterion::engines::dff_object_builder::toGeometry(&air);
        assert_eq!(mesh.Vertices.len(), 145);
        assert_eq!(mesh.Submeshes.len(), 2);
        let dir = std::fs::read(root.join(r"models\gta3.dir")).unwrap();
        let mut cgoon = None;
        let mut i = 0;
        while i + 32 <= dir.len() {
            let name = &dir[i + 8..i + 32];
            let end = name.iter().position(|b| *b == 0).unwrap_or(name.len());
            if &name[..end] == b"cgoonb.dff" {
                let sector = u32::from_le_bytes(dir[i..i + 4].try_into().unwrap()) as u64;
                let size = u32::from_le_bytes(dir[i + 4..i + 8].try_into().unwrap()) as u64;
                let mut file = std::fs::File::open(root.join(r"models\gta3.img")).unwrap();
                use std::io::{Read, Seek};
                file.seek(std::io::SeekFrom::Start(sector * 2048)).unwrap();
                let mut buf = vec![0u8; (size * 2048) as usize];
                file.read_exact(&mut buf).unwrap();
                cgoon = Some(buf);
                break;
            }
            i += 32;
        }
        let pre = Binary_Dff::read(cgoon.as_ref().unwrap()).unwrap();
        assert_eq!(pre.Geoms[0].Flags & 0xFF, 0x3d);
        assert_eq!(pre.Geoms[0].Flags & 0x01000000, 0);
        assert_eq!(pre.Geoms[0].Version, 0x34003);
        assert!(pre.Geoms[0].Positions.len() > 0);
    }

    #[test]
    fn sdtListsOneRecordAndRejectsAnOddSize() {
        let mut rec = [0u8; 20];
        rec[4] = 2;
        rec[8..12].copy_from_slice(&8000u32.to_le_bytes());
        rec[16..20].copy_from_slice(&0xFFFFFFFFu32.to_le_bytes());
        let files = sdtFiles(&rec, 2).unwrap();
        assert_eq!(files.len(), 1);
        assert_eq!(files[0].path, "0000.wav");
        assert_eq!(files[0].offset, 0);
        assert_eq!(files[0].packedSize, 2);
        assert_eq!(files[0].fileSize, 46);
        let tag = files[0].tag.asBytes().unwrap();
        assert_eq!(u32::from_le_bytes(tag[0..4].try_into().unwrap()), 8000);
        assert_eq!(u32::from_le_bytes(tag[8..12].try_into().unwrap()), 0xFFFFFFFF);
        let wav = sdtWav(&[0x11, 0x22], 8000).unwrap();
        assert_eq!(&wav[..4], b"RIFF");
        assert_eq!(wav.len(), 46);
        rec[4] = 1;
        assert!(sdtFiles(&rec, 2).unwrap_err().to_string().contains("truncated"));
        assert!(sdtFiles(&[], 0).unwrap_err().to_string().contains("truncated"));
        assert!(sdtFiles(&[0u8; 19], 0).unwrap_err().to_string().contains("truncated"));
    }

    #[test]
    fn sdtReadsTheRetailBank() {
        let Some(root) = viceCityRoot() else { return; };
        let sdtPath = root.join(r"Audio\sfx.SDT");
        let rawPath = root.join(r"Audio\sfx.RAW");
        let sdt = std::fs::read(&sdtPath).unwrap();
        let rawLen = std::fs::metadata(&rawPath).unwrap().len();
        let files = sdtFiles(&sdt, rawLen).unwrap();
        assert_eq!(files.len(), 9941);
        assert_eq!(files[0].path, "0000.wav");
        assert_eq!(files[0].offset, 0);
        assert_eq!(files[0].packedSize, 1400);
        assert_eq!(files[0].fileSize, 1444);
        let tag = files[0].tag.asBytes().unwrap();
        assert_eq!(u32::from_le_bytes(tag[0..4].try_into().unwrap()), 26513);
        assert_eq!(u32::from_le_bytes(tag[4..8].try_into().unwrap()), 1232);
        assert_eq!(u32::from_le_bytes(tag[8..12].try_into().unwrap()), 1398);
        let tag100 = files[100].tag.asBytes().unwrap();
        assert_eq!(u32::from_le_bytes(tag100[0..4].try_into().unwrap()), 12000);
        assert_eq!(u32::from_le_bytes(tag100[8..12].try_into().unwrap()), 0xFFFFFFFF);
        let last = &files[9940];
        assert_eq!(last.offset + last.packedSize, rawLen as i64);
        let tag439 = files[439].tag.asBytes().unwrap();
        assert_eq!(u32::from_le_bytes(tag439[8..12].try_into().unwrap()), 134678);
        let mut file = std::fs::File::open(&rawPath).unwrap();
        file.seek(SeekFrom::Start(0)).unwrap();
        let mut pcm = vec![0u8; 1400];
        file.read_exact(&mut pcm).unwrap();
        let wav = sdtWav(&pcm, 26513).unwrap();
        assert_eq!(&wav[..4], b"RIFF");
        assert_eq!(u32::from_le_bytes(wav[24..28].try_into().unwrap()), 26513);
        assert_eq!(wav.len(), 1444);
        let arc = archive(&sdtPath.to_string_lossy());
        let mut index = std::fs::File::open(&sdtPath).unwrap();
        getResult(Binary_Sdt.read(&arc, Some(&mut index), &Tag::None)).unwrap();
        let listed = arc.files().unwrap();
        assert_eq!(listed.len(), 9941);
        let mut body = getResult(Binary_Sdt.readData(&arc, None, &listed[0], &Tag::None)).unwrap().unwrap();
        let mut got = Vec::new();
        body.read_to_end(&mut got).unwrap();
        assert_eq!(got.len(), 1444);
        assert_eq!(&got[..4], b"RIFF");
        assert_eq!(u32::from_le_bytes(got[24..28].try_into().unwrap()), 26513);
    }

    #[test]
    fn adfReadsOneFrameAndRejectsAShortFile() {
        let adf = Binary_Adf::read(vec![0xDD, 0xD9, 0xBA, 0x26]).unwrap();
        assert_eq!(&adf.Data[..], &[0xFF, 0xFB, 0x98, 0x04]);
        assert_eq!((adf.Version, adf.Layer, adf.BitRate, adf.SampleRate, adf.Channels), (1, 3, 128, 32000, 2));
        let chat = Binary_Adf::read(vec![0xDD, 0xD0, 0xAA, 0x42]).unwrap();
        assert_eq!((chat.Version, chat.Layer, chat.BitRate, chat.SampleRate, chat.Channels), (2, 3, 64, 16000, 2));
        assert!(Binary_Adf::read(vec![0, 0, 0]).unwrap_err().to_string().contains("truncated"));
        assert!(Binary_Adf::read(vec![0, 0, 0, 0]).unwrap_err().to_string().contains("bad magic"));
    }

    #[test]
    fn adfReadsTheRetailStations() {
        let Some(root) = viceCityRoot() else { return; };
        let cases = [
            ("EMOTION.adf", 52853184u64, 1, 128, 32000, false),
            ("ESPANT.adf", 53224128, 1, 128, 32000, false),
            ("FEVER.adf", 54946944, 1, 128, 32000, false),
            ("FLASH.adf", 53359488, 1, 128, 32000, false),
            ("VROCK.adf", 69740352, 1, 128, 32000, false),
            ("WAVE.adf", 63460224, 1, 128, 32000, false),
            ("WILD.adf", 52418880, 1, 128, 32000, false),
            ("KCHAT.adf", 49886336, 2, 64, 16000, true),
            ("VCPR.adf", 41475296, 2, 64, 16000, true),
        ];
        for (name, len, ver, rate, hz, tag) in cases {
            let data = std::fs::read(root.join("Audio").join(name)).unwrap();
            assert_eq!(data.len() as u64, len);
            let adf = Binary_Adf::read(data).unwrap();
            assert_eq!(adf.Data.len() as u64, len);
            assert_eq!((adf.Version, adf.Layer, adf.BitRate, adf.SampleRate, adf.Channels), (ver, 3, rate, hz, 2));
            assert_eq!(adf.Data[0], 0xFF);
            assert_eq!(adf.Data[1], if ver == 1 { 0xFB } else { 0xF2 });
            if tag { assert_eq!(&adf.Data[adf.Data.len() - 128..adf.Data.len() - 125], b"TAG"); }
        }
    }
}
