// PORT-SOURCE: Families/GameX.RenderWare/Formats/RenderWare/Binary.cs
// PORT-SHA: fdf742996ae9f35e
// PORT-STATUS: partial
//
// GTA III / Vice City version 1 is the directory-at-end form: the sibling .dir has no header and is read to its last byte.
// San Andreas version 2 starts with VER2, then the count, then the entries. A sector is 2048 bytes.
// Bad magic or a short directory throws. readData returns one entry and does not read the rest of the img.
// Binary_Txd reads a platform-8 texture dictionary. Binary_Dff reads a clump. Binary_Col reads COLL version 1.
// The hash stays until those readers match C# and cargo has compiled this file.

use std::any::Any;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::path::Path;
use std::sync::{Arc, LazyLock, Mutex, Weak};
use gamex::binary::{ArcBinary, Archive, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};
use glam::{Vec2, Vec3};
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
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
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
        Ok(Self { Version: dffVersion(lib), Frames: frames, Geoms: geoms, Atomics: atomics })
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
        for root in [r"C:\_GITHUB\Grand Theft Auto Vice City", r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City"] {
            let path = Path::new(root);
            if path.join(r"models\gta3.img").is_file() { return Some(path.to_path_buf()); }
        }
        None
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
        let mesh = crate::engines::dff_object_builder::toGeometry(&arrow);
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
        let mesh = crate::engines::dff_object_builder::toGeometry(&wheels);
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
        let mesh = crate::engines::dff_object_builder::toGeometry(&air);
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
}
