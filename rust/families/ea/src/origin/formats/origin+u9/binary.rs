// PORT-SOURCE: Families/GameX.EA/Formats/Origin+U9/Binary+.cs
// PORT-SHA: unstamped
// PORT-STATUS: partial
//
// Ported: Binary_Music, Binary_Sfx, Binary_Speech, Binary_AnimU9, Binary_Bitmap,
// Binary_Book, Binary_Text, Binary_Mesh, Binary_Texture, Binary_Typename, and
// Binary_U9 list / readData / assetFactory.
// The crate has no openx-poly dependency, so the packed headers are read as little-endian fields.
// Binary_Bitmap and Binary_Texture read Database.Palette. That Database is still a todo stub,
// so an 8-bit picture throws NotImplementedException, matching C# when Palette is null.
// Compression 1 calls DecompressLz4. Uncore's Rust Compression has no LZ4, so that arm
// returns DecompressLz4 isn't ported.

use std::any::Any;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::{Arc, LazyLock, Weak};
use gamex::binary::{ArcBinary, Archive, AssetFactory, BinaryArchive, Stream, Task};
use gamex::family::FamilyGame;
use gamex::meta::{extension, fileName, FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};
use gamex_uncore::formats::binary::Binary_Pal;
use glam::Vec3;
use openx_gfx::gfx::{AnyArc, ITexture, TextureAsBytes};
use openx_gfx::gfx_texture::{TextureFlags, TextureFormat, TexturePixel};
use openx_vfx::vfx::VfsRead;

fn take(r: &mut dyn VfsRead, n: usize) -> io::Result<Vec<u8>> {
    let mut buf = vec![0u8; n];
    r.read_exact(&mut buf)?;
    Ok(buf)
}

fn readU16(r: &mut dyn VfsRead) -> io::Result<u16> {
    let b = take(r, 2)?;
    Ok(u16::from_le_bytes([b[0], b[1]]))
}

fn readU32(r: &mut dyn VfsRead) -> io::Result<u32> {
    let b = take(r, 4)?;
    Ok(u32::from_le_bytes([b[0], b[1], b[2], b[3]]))
}

fn readI32(r: &mut dyn VfsRead) -> io::Result<i32> {
    Ok(readU32(r)? as i32)
}

fn readU64(r: &mut dyn VfsRead) -> io::Result<u64> {
    let b = take(r, 8)?;
    Ok(u64::from_le_bytes([b[0], b[1], b[2], b[3], b[4], b[5], b[6], b[7]]))
}

fn readF32(r: &mut dyn VfsRead) -> io::Result<f32> {
    Ok(f32::from_le_bytes(readU32(r)?.to_le_bytes()))
}

fn skip(r: &mut dyn VfsRead, n: i64) -> io::Result<()> {
    r.seek(SeekFrom::Current(n))?;
    Ok(())
}

fn decodeAsciiTrim(data: &[u8]) -> String {
    let end = data.iter().rposition(|&c| c != 0).map(|i| i + 1).unwrap_or(0);
    data[..end].iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect()
}

fn readL32AString(r: &mut dyn VfsRead) -> io::Result<Option<String>> {
    let length = readU32(r)? as i32;
    if length < 0 { return Err(Error::new(ErrorKind::InvalidData, "string length")); }
    if length == 0 { return Ok(None); }
    Ok(Some(decodeAsciiTrim(&take(r, length as usize)?)))
}

fn readL32PArrayU32(r: &mut dyn VfsRead) -> io::Result<Vec<u32>> {
    let n = readU32(r)? as usize;
    let mut s = Vec::with_capacity(n);
    for _ in 0..n { s.push(readU32(r)?); }
    Ok(s)
}

fn readVWString(r: &mut dyn VfsRead) -> io::Result<String> {
    let mut bytes = Vec::new();
    loop {
        let mut b = [0u8; 1];
        match r.read(&mut b) {
            Ok(0) => break,
            Ok(_) => { if b[0] == 0 { break; } bytes.push(b[0]); }
            Err(e) if e.kind() == ErrorKind::Interrupted => continue,
            Err(e) => return Err(e),
        }
    }
    if bytes.len() % 2 != 0 { return Err(Error::new(ErrorKind::InvalidData, "ArgumentException")); }
    let units: Vec<u16> = bytes.chunks_exact(2).map(|c| u16::from_le_bytes([c[0], c[1]])).collect();
    Ok(String::from_utf16_lossy(&units))
}

fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

fn contentName(file: Option<&Arc<FileSource>>) -> String {
    match file {
        Some(f) => fileName(&f.path),
        None => String::new(),
    }
}

fn tagChar(s: &dyn Archive) -> io::Result<char> {
    match &*s.base().tag.lock().unwrap() {
        Tag::Str(z) => z.chars().next().ok_or_else(|| Error::new(ErrorKind::InvalidData, "InvalidCastException")),
        Tag::Int(z) => char::from_u32(*z as u32).ok_or_else(|| Error::new(ErrorKind::InvalidData, "InvalidCastException")),
        _ => Err(Error::new(ErrorKind::InvalidData, "InvalidCastException")),
    }
}

fn paletteRecords() -> io::Result<Vec<Vec<u8>>> {
    // C# Database.Palette?.Records ?? throw new NotImplementedException()
    // Games.U9.Database is still a todo stub, so Palette stays unset.
    Err(Error::new(ErrorKind::Unsupported, "NotImplementedException"))
}

fn expandPalette(data: &[u8], palette: &[Vec<u8>]) -> io::Result<Vec<u8>> {
    let mut pixels = Vec::with_capacity(data.len() * 4);
    for &x in data {
        let row = palette.get(x as usize).ok_or_else(|| Error::new(ErrorKind::InvalidData, "IndexOutOfRangeException"))?;
        pixels.extend_from_slice(row);
    }
    Ok(pixels)
}

// #region Binary_Music

pub struct Binary_Music {
    me: Weak<Binary_Music>,
}

impl Binary_Music {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut value = Self::new(r)?;
            Ok(Tag::Info(Arc::new_cyclic(|w| { value.me = w.clone(); value })))
        })
    }

    // file: sound/music.flx:file0000.sfm
    pub fn new(_r: &mut dyn VfsRead) -> io::Result<Self> {
        Ok(Self { me: Weak::new() })
    }
}

impl IHaveMetaInfo for Binary_Music {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Text".into(), name: contentName(file), value: Tag::Str("Music File".into()), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Music".into()), Tag::None, vec![], false),
        ]
    }
}

// #endregion

// #region Binary_Sfx

pub struct Binary_Sfx {
    me: Weak<Binary_Sfx>,
}

impl Binary_Sfx {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut value = Self::new(r)?;
            Ok(Tag::Info(Arc::new_cyclic(|w| { value.me = w.clone(); value })))
        })
    }

    // file: sound/sfx.flx:file0000.sfx
    pub fn new(_r: &mut dyn VfsRead) -> io::Result<Self> {
        Ok(Self { me: Weak::new() })
    }
}

impl IHaveMetaInfo for Binary_Sfx {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Text".into(), name: contentName(file), value: Tag::Str("Sfx File".into()), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Sfx".into()), Tag::None, vec![], false),
        ]
    }
}

// #endregion

// #region Binary_Speech

pub struct Binary_Speech {
    me: Weak<Binary_Speech>,
}

impl Binary_Speech {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut value = Self::new(r)?;
            Ok(Tag::Info(Arc::new_cyclic(|w| { value.me = w.clone(); value })))
        })
    }

    // file: sound/Speech.flx:file0000.spk
    pub fn new(_r: &mut dyn VfsRead) -> io::Result<Self> {
        Ok(Self { me: Weak::new() })
    }
}

impl IHaveMetaInfo for Binary_Speech {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Text".into(), name: contentName(file), value: Tag::Str("Speech File".into()), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Speech".into()), Tag::None, vec![], false),
        ]
    }
}

// #endregion

// #region Binary_AnimU9

// AnimHeader: Pack = 1, "<IQIQ", 24 bytes.
// AnimFrame: Pack = 1. C# Struct string is "<5HI"; sizeof is 44: MS, four rotation floats, Position, Scale.

#[derive(Clone)]
pub struct AnimFrame {
    pub MS: u32,
    pub RotationW: f32,
    pub RotationX: f32,
    pub RotationY: f32,
    pub RotationZ: f32,
    pub Position: Vec3,
    pub Scale: Vec3,
}

pub struct AnimPart {
    pub Id: u32,
    pub Name: Option<String>,
    pub Frames: Vec<AnimFrame>,
}

impl AnimPart {
    pub fn toString(&self) -> String {
        format!("{:03}: {}", self.Id, self.Name.as_deref().unwrap_or(""))
    }
}

pub struct Binary_AnimU9 {
    pub Filename: Option<String>,
    pub Elements: Vec<u32>,
    pub Parts: Vec<AnimPart>,
    pub Suffixs: Vec<(u32, u32, u32)>,
    me: Weak<Binary_AnimU9>,
}

impl Binary_AnimU9 {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut value = Self::new(r)?;
            Ok(Tag::Info(Arc::new_cyclic(|w| { value.me = w.clone(); value })))
        })
    }

    fn readFrame(r: &mut dyn VfsRead) -> io::Result<AnimFrame> {
        Ok(AnimFrame {
            MS: readU32(r)?,
            RotationW: readF32(r)?,
            RotationX: readF32(r)?,
            RotationY: readF32(r)?,
            RotationZ: readF32(r)?,
            Position: Vec3::new(readF32(r)?, readF32(r)?, readF32(r)?),
            Scale: Vec3::new(readF32(r)?, readF32(r)?, readF32(r)?),
        })
    }

    // file: static/anim.flx:file00ac.anim
    pub fn new(r: &mut dyn VfsRead) -> io::Result<Self> {
        let _index = readU32(r)?;
        let _unknown1 = readU64(r)?;
        let _frameCount = readU32(r)?;
        let _unknown2 = readU64(r)?;
        let filename = readL32AString(r)?;
        let elements = readL32PArrayU32(r)?;
        let partCount = readI32(r)?;
        if partCount < 0 { return Err(Error::new(ErrorKind::InvalidData, "part count")); }
        let mut parts = Vec::with_capacity(partCount as usize);
        for _ in 0..partCount {
            let id = readU32(r)?;
            let name = readL32AString(r)?;
            let frameCount = readU32(r)? as usize;
            let mut frames = Vec::with_capacity(frameCount);
            for _ in 0..frameCount { frames.push(Self::readFrame(r)?); }
            parts.push(AnimPart { Id: id, Name: name, Frames: frames });
        }
        let suffixCount = readU32(r)? as usize;
        let mut suffixs = Vec::with_capacity(suffixCount);
        for _ in 0..suffixCount {
            suffixs.push((readU32(r)?, readU32(r)?, readU32(r)?));
        }
        Ok(Self { Filename: filename, Elements: elements, Parts: parts, Suffixs: suffixs, me: Weak::new() })
    }
}

impl IHaveMetaInfo for Binary_AnimU9 {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Text".into(), name: contentName(file), value: Tag::Str(format!("Anim: {}", self.Filename.as_deref().unwrap_or(""))), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Anim".into()), Tag::None, vec![
                metaLine(format!("Elements: {}", self.Elements.len())),
                metaLine(format!("Parts: {}", self.Parts.len())),
                metaLine(format!("Suffixs: {}", self.Suffixs.len())),
            ], false),
        ]
    }
}

// #endregion

// #region Binary_Bitmap

struct Record {
    Width: i32,
    Height: i32,
    Pixels: Option<Vec<u8>>,
}

// BmpHeader: Pack = 1. C# Struct string is "<5HI"; sizeof is 16.
// BmpFrameOffset: Pack = 1, "<2I", 8 bytes.
// BmpFrame: Pack = 1, "<2H4I", 20 bytes.

pub struct Binary_Bitmap {
    Index: usize,
    Records: Vec<Record>,
    BytesPerPixel: i32,
    me: Weak<Binary_Bitmap>,
}

impl Binary_Bitmap {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut value = Self::new(r, s)?;
            Ok(Tag::Info(Arc::new_cyclic(|w| { value.me = w.clone(); value })))
        })
    }

    fn current(&self) -> &Record { &self.Records[self.Index] }

    // file: static/bitmap16.flx:file0001.bmp
    pub fn new(r: &mut dyn VfsRead, s: &dyn Archive) -> io::Result<Self> {
        let mut bytesPerPixel = 1;
        match tagChar(s)? {
            '6' => bytesPerPixel = 2,
            'c' => bytesPerPixel = 2,
            _ => {}
        }

        // get palette
        let palette = if bytesPerPixel == 1 { Some(paletteRecords()?) } else { None };

        // read header
        let _width = readU16(r)?;
        let _format = readU16(r)?;
        let _height = readU16(r)?;
        let compression = readU16(r)?;
        let frameCount = readU32(r)?;
        let _reserved = readU32(r)?;

        // read records
        let mut offsets = Vec::with_capacity(frameCount as usize);
        for _ in 0..frameCount {
            offsets.push((readU32(r)?, readU32(r)?));
        }
        let mut records = Vec::with_capacity(frameCount as usize);
        for (offset, size) in offsets {
            r.seek(SeekFrom::Start(offset as u64))?;
            let _unknown1 = readU16(r)?;
            let _unknown2 = readU16(r)?;
            let width = readU32(r)? as i32;
            let height = readU32(r)? as i32;
            let _unknown3 = readU32(r)?;
            let _unknown4 = readU32(r)?;
            let mut rowOffsets = Vec::with_capacity(height as usize);
            for _ in 0..height { rowOffsets.push(readU32(r)?); }
            if rowOffsets[0] == 0xcdcdcdcd {
                records.push(Record { Width: width, Height: height, Pixels: None });
                continue;
            }
            r.seek(SeekFrom::Start(offset as u64 + rowOffsets[0] as u64))?;
            let length = (width * height * bytesPerPixel) as usize;
            let data = if compression == 1 {
                let _ = size;
                return Err(Error::new(ErrorKind::Unsupported, "DecompressLz4 isn't ported"));
            } else {
                take(r, length)?
            };
            let pixels = if bytesPerPixel == 1 { expandPalette(&data, palette.as_ref().unwrap())? } else { data };
            records.push(Record { Width: width, Height: height, Pixels: Some(pixels) });
        }
        Ok(Self { Index: 0, Records: records, BytesPerPixel: bytesPerPixel, me: Weak::new() })
    }

    pub fn create<T>(&self, _platform: &str, func: impl FnOnce(Box<dyn Any>) -> T) -> io::Result<T> {
        let current = self.Records.get(self.Index);
        let format: AnyArc = if self.BytesPerPixel == 1 {
            Arc::new((TextureFormat::RGBA32, TexturePixel::Int as i32 | TexturePixel::Reversed as i32))
        } else {
            Arc::new((TextureFormat::RGB565, TexturePixel::Unknown))
        };
        let bytes = current.and_then(|c| c.Pixels.clone()).unwrap_or_default();
        let spans = if bytes.is_empty() { vec![] } else { vec![0..bytes.len()] };
        Ok(func(Box::new(TextureAsBytes { bytes, format, spans })))
    }
}

impl ITexture for Binary_Bitmap {
    fn width(&self) -> i32 { self.current().Width }
    fn height(&self) -> i32 { self.current().Height }
    fn depth(&self) -> i32 { 0 }
    fn mipMaps(&self) -> i32 { 1 }
    fn texFlags(&self) -> TextureFlags { TextureFlags::empty() }
    fn create(&self, platform: &str, func: &mut dyn FnMut(&dyn Any)) -> io::Result<()> { Self::create(self, platform, |x| func(&*x)) }
}

impl IHaveMetaInfo for Binary_Bitmap {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let current = self.current();
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Texture".into(), name: contentName(file), value: thisTextureBitmap(&self.me), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Bitmap".into()), Tag::None, vec![
                metaLine(format!("BytesPerPixel: {}", self.BytesPerPixel)),
                metaLine(format!("Index: {}", self.Index)),
                metaLine(format!("Width: {}", current.Width)),
                metaLine(format!("Height: {}", current.Height)),
            ], false),
        ]
    }
}

fn thisTextureBitmap(me: &Weak<Binary_Bitmap>) -> Tag { me.upgrade().map_or(Tag::None, |s| Tag::Texture(s)) }

// #endregion

// #region Binary_Book

pub struct Binary_Book {
    pub Title: Option<String>,
    pub Body: Option<String>,
    me: Weak<Binary_Book>,
}

impl Binary_Book {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut value = Self::new(r)?;
            Ok(Tag::Info(Arc::new_cyclic(|w| { value.me = w.clone(); value })))
        })
    }

    // file: static/BOOKS-EN.FLX:file0000.book
    pub fn new(r: &mut dyn VfsRead) -> io::Result<Self> {
        Ok(Self { Title: readL32AString(r)?, Body: readL32AString(r)?, me: Weak::new() })
    }
}

impl IHaveMetaInfo for Binary_Book {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Text".into(), name: contentName(file), value: Tag::Str(self.Body.clone().unwrap_or_default()), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Book".into()), Tag::None, vec![
                metaLine(format!("Title: {}", self.Title.as_deref().unwrap_or(""))),
            ], false),
        ]
    }
}

// #endregion

// #region Binary_Text

pub struct Binary_Text {
    pub Text: String,
    me: Weak<Binary_Text>,
}

impl Binary_Text {
    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut value = Self::new(r, f.fileSize as i32)?;
            Ok(Tag::Info(Arc::new_cyclic(|w| { value.me = w.clone(); value })))
        })
    }

    // file: static/misctext.flx:file0000.str
    // file: static/text.flx:file0000.str
    pub fn new(r: &mut dyn VfsRead, length: i32) -> io::Result<Self> {
        if length < 0 { return Err(Error::new(ErrorKind::InvalidData, "length")); }
        let bytes = take(r, length as usize)?;
        if bytes.len() % 2 != 0 { return Err(Error::new(ErrorKind::InvalidData, "ArgumentException")); }
        let units: Vec<u16> = bytes.chunks_exact(2).map(|c| u16::from_le_bytes([c[0], c[1]])).collect();
        Ok(Self { Text: String::from_utf16_lossy(&units), me: Weak::new() })
    }
}

impl IHaveMetaInfo for Binary_Text {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Text".into(), name: contentName(file), value: Tag::Str(self.Text.clone()), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Text".into()), Tag::None, vec![], false),
        ]
    }
}

// #endregion

// #region Binary_Mesh

pub struct Binary_Mesh {
    me: Weak<Binary_Mesh>,
}

impl Binary_Mesh {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut value = Self::new(r)?;
            Ok(Tag::Info(Arc::new_cyclic(|w| { value.me = w.clone(); value })))
        })
    }

    // file: static/sappear.flx:file0000.mesh
    pub fn new(_r: &mut dyn VfsRead) -> io::Result<Self> {
        Ok(Self { me: Weak::new() })
    }
}

impl IHaveMetaInfo for Binary_Mesh {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Text".into(), name: contentName(file), value: Tag::Str("Mesh File".into()), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Mesh".into()), Tag::None, vec![], false),
        ]
    }
}

// #endregion

// #region Binary_Texture

pub struct Binary_Texture {
    BytesPerPixel: i32,
    Pixels: Vec<u8>,
    pub Width: i32,
    pub Height: i32,
    me: Weak<Binary_Texture>,
}

impl Binary_Texture {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut value = Self::new(r, s)?;
            Ok(Tag::Info(Arc::new_cyclic(|w| { value.me = w.clone(); value })))
        })
    }

    // file: static/Texture8.9:file043f.tex
    // file: static/texture16.9:file043f.tex
    pub fn new(r: &mut dyn VfsRead, s: &dyn Archive) -> io::Result<Self> {
        let mut bytesPerPixel = 1;
        match tagChar(s)? {
            '6' => bytesPerPixel = 2,
            _ => {}
        }

        // get palette
        let palette = if bytesPerPixel == 1 { Some(paletteRecords()?) } else { None };

        // read header
        let width = readI32(r)?;
        let height = readI32(r)?;
        skip(r, 8)?;

        // read record
        let data = take(r, (width * height * bytesPerPixel) as usize)?;
        let pixels = if bytesPerPixel == 1 { expandPalette(&data, palette.as_ref().unwrap())? } else { data };
        Ok(Self { BytesPerPixel: bytesPerPixel, Pixels: pixels, Width: width, Height: height, me: Weak::new() })
    }

    pub fn create<T>(&self, _platform: &str, func: impl FnOnce(Box<dyn Any>) -> T) -> io::Result<T> {
        let format: AnyArc = if self.BytesPerPixel == 1 {
            Arc::new((TextureFormat::RGBA32, TexturePixel::Int as i32 | TexturePixel::Reversed as i32))
        } else {
            Arc::new((TextureFormat::RGB565, TexturePixel::Unknown))
        };
        let bytes = self.Pixels.clone();
        let spans = if bytes.is_empty() { vec![] } else { vec![0..bytes.len()] };
        Ok(func(Box::new(TextureAsBytes { bytes, format, spans })))
    }
}

impl ITexture for Binary_Texture {
    fn width(&self) -> i32 { self.Width }
    fn height(&self) -> i32 { self.Height }
    fn depth(&self) -> i32 { 0 }
    fn mipMaps(&self) -> i32 { 1 }
    fn texFlags(&self) -> TextureFlags { TextureFlags::empty() }
    fn create(&self, platform: &str, func: &mut dyn FnMut(&dyn Any)) -> io::Result<()> { Self::create(self, platform, |x| func(&*x)) }
}

impl IHaveMetaInfo for Binary_Texture {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Texture".into(), name: contentName(file), value: thisTextureTex(&self.me), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Texture".into()), Tag::None, vec![
                metaLine(format!("BytesPerPixel: {}", self.BytesPerPixel)),
                metaLine(format!("Width: {}", self.Width)),
                metaLine(format!("Height: {}", self.Height)),
            ], false),
        ]
    }
}

fn thisTextureTex(me: &Weak<Binary_Texture>) -> Tag { me.upgrade().map_or(Tag::None, |s| Tag::Texture(s)) }

// #endregion

// #region Binary_Typename

pub struct Binary_Typename {
    pub ScriptId: u32,
    pub IconId: u16,
    pub ToolTip: String,
    me: Weak<Binary_Typename>,
}

impl Binary_Typename {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut value = Self::new(r)?;
            Ok(Tag::Info(Arc::new_cyclic(|w| { value.me = w.clone(); value })))
        })
    }

    // file: static/TYPENAME.FLX:file0001.type
    pub fn new(r: &mut dyn VfsRead) -> io::Result<Self> {
        Ok(Self { ScriptId: readU32(r)?, IconId: readU16(r)?, ToolTip: readVWString(r)?, me: Weak::new() })
    }
}

impl IHaveMetaInfo for Binary_Typename {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Text".into(), name: contentName(file), value: Tag::Str(self.ToolTip.clone()), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Typename".into()), Tag::None, vec![
                metaLine(format!("ScriptId: {}", self.ScriptId)),
                metaLine(format!("IconId: {}", self.IconId)),
            ], false),
        ]
    }
}

// #endregion

// #region Binary_U9

pub struct Binary_U9;

impl Binary_U9 {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_U9));
        CURRENT.clone()
    }

    // #region Factories

    pub fn assetFactory(source: &FileSource, _game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match source.path.to_lowercase().as_str() {
            _ => match extension(&source.path).to_lowercase().as_str() {
                ".pal" => (Tag::Int(0), Some(Binary_Pal::factory_4)),
                ".sfm" => (Tag::Int(0), Some(Binary_Music::factory)),
                ".sfx" => (Tag::Int(0), Some(Binary_Sfx::factory)),
                ".spk" => (Tag::Int(0), Some(Binary_Speech::factory)),
                ".anim" => (Tag::Int(0), Some(Binary_AnimU9::factory)),
                ".bmp" => (Tag::Int(0), Some(Binary_Bitmap::factory)),
                ".book" => (Tag::Int(0), Some(Binary_Book::factory)),
                ".str" => (Tag::Int(0), Some(Binary_Text::factory)),
                ".mesh" => (Tag::Int(0), Some(Binary_Mesh::factory)),
                ".tex" => (Tag::Int(0), Some(Binary_Texture::factory)),
                ".type" => (Tag::Int(0), Some(Binary_Typename::factory)),
                _ => (Tag::Int(0), None),
            }
        }
    }

    // #endregion
}

// #region Headers
// https://wiki.ultimacodex.com/wiki/Ultima_IX_Internal_Formats#FLX_Format

// FlxRecord: Pack = 1, "<2I", 8 bytes. Offset, FileSize.

// #endregion

const NAMETOEXTS: &[(&str, &str)] = &[
    ("music", ".sfm"),
    ("sfx", ".sfx"),
    ("speech", ".spk"),
    ("anim", ".anim"),
    ("bitmap", ".bmp"),
    ("book", ".book"),
    ("texture", ".tex"),
    ("text", ".str"),
    ("sappear", ".mesh"),
    ("typename", ".type"),
];

impl ArcBinary for Binary_U9 {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let fileName = fileName(&source.base.binPath).to_lowercase();
            let nameToExt = NAMETOEXTS.iter().find(|x| fileName.contains(x.0));
            let ext = nameToExt.map(|x| x.1).unwrap_or(".dat");

            let stem = match fileName.rfind('.') { Some(i) => &fileName[..i], None => fileName.as_str() };
            let tag = stem.chars().last().ok_or_else(|| Error::new(ErrorKind::InvalidData, "IndexOutOfRangeException"))?;
            *source.base.tag.lock().unwrap() = Tag::Str(tag.to_string());

            // read header
            r.seek(SeekFrom::Start(0x50))?;
            let numFiles = readI32(r)?;
            r.seek(SeekFrom::Start(0x80))?;

            // read files
            if numFiles < 0 { return Err(Error::new(ErrorKind::InvalidData, "numFiles")); }
            let mut i = 0i32;
            let mut files = Vec::new();
            for _ in 0..numFiles {
                let offset = readU32(r)?;
                let fileSize = readU32(r)?;
                let path = format!("file{:04x}{}", i, ext);
                i += 1;
                if offset != 0 {
                    files.push(Arc::new(FileSource {
                        path,
                        fileSize: fileSize as i64,
                        offset: offset as i64,
                        ..Default::default()
                    }));
                }
            }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            r.seek(SeekFrom::Start(file.offset as u64))?;
            Ok(Some(Box::new(Cursor::new(take(r, file.fileSize as usize)?)) as Stream))
        })
    }
}

// #endregion
