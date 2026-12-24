// PORT-SOURCE: Families/GameX.Disney/Formats/Binary.cs
// PORT-STATUS: partial
//
// Ported: Binary_Nwx WAXF reader, palette lookup, ITexture, ToSheet; Binary_San
// ANIM/AHDR/FRME walk. Binary_Abc, Binary_XX, and Binary_Xga are not selected
// by LucasArchive and are not ported. SCUMM costumes do not produce pixel
// buffers in C#, so they have no sheet.
// Binary_San X_AHeader Struct size is sizeof, which includes Palette[0x300],
// matching C# MarshalS. Frame chunks other than the FRME header are skipped
// after logging the fourCC, as C# does.

use std::any::Any;
use std::collections::HashMap;
use std::io::{Error, ErrorKind, Seek, SeekFrom};
use std::sync::{Arc, Mutex, Weak};
use bytemuck::{Pod, Zeroable};
use gamex::binary::{getResult, Archive, ArchiveExt, Stream, Task};
use gamex::meta::{fileName, FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};
use gamex_uncore::formats::binary::Binary_Pcx;
use openx_gfx::gfx::{AnyArc, GfxSpriteImage, GfxSpriteSheet, ITexture, TextureAsBytes};
use openx_gfx::gfx_texture::{TextureFlags, TextureFormat, TexturePixel};
use openx_poly::log::Log;
use openx_poly::prelude::{BinaryReaderExt, IStruct};

fn fromResult<'a>(value: std::io::Result<Tag>) -> Task<'a, Tag> { Box::pin(std::future::ready(value)) }
fn arc<T: IHaveMetaInfo>(mut s: T, me: fn(&mut T) -> &mut Weak<T>) -> Tag { Tag::Info(Arc::new_cyclic(|w| { *me(&mut s) = w.clone(); s })) }
fn thisTexture<T: ITexture + 'static>(me: &Weak<T>) -> Tag { me.upgrade().map_or(Tag::None, |s| Tag::Texture(s)) }
fn name(file: Option<&Arc<FileSource>>) -> String { file.map_or(String::new(), |s| fileName(&s.path)) }
fn node(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }
fn content(type_: &str, file: Option<&Arc<FileSource>>, value: Tag) -> MetaInfo { MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: type_.into(), name: name(file), value, ..Default::default() })), vec![], false) }

// #region Binary_Nwx

const WAXF_MAGIC: u32 = 0x46584157;
const CELT_MAGIC: u32 = 0x544c4543;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct Binary_NwxX_Header {
    magic: u32, // 'WAXF'
    majorVersion: u32,
    minorVersion: u32,
    scaleX: f32,
    scaleY: f32,
    cellTableOffset: u32,
    frameTableOffset: u32,
    choreographyTableOffset: u32,
}
impl IStruct for Binary_NwxX_Header { const Struct: (&'static str, usize) = ("<3I2F3I", 32); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct Binary_NwxX_CellHeader {
    magic: u32, // 'CELT'
    count: u32,
    tableSize: u32,
}
impl IStruct for Binary_NwxX_CellHeader { const Struct: (&'static str, usize) = ("<3I", 12); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct Binary_NwxX_Cell {
    id: u32,
    size: u32,
    width: u32,
    height: u32,
    flags: u32,
}
impl IStruct for Binary_NwxX_Cell { const Struct: (&'static str, usize) = ("<5I", 20); }

static PALETTES: Mutex<Option<HashMap<String, Option<Vec<(u8, u8, u8)>>>>> = Mutex::new(None);

fn paletteBuilder(path: &str, arc: &dyn Archive) -> std::io::Result<Option<Vec<(u8, u8, u8)>>> {
    let paths: Vec<&str> = path.split(':').collect();
    let Some(archive) = arc.getArchive(&Tag::Str(paths[0].to_string()), true)? else { return Ok(None); };
    let tag = getResult(archive.getAsset(&Tag::Str(paths[1].to_string()), &Tag::None, false))?;
    if tag.isNone() { return Ok(None); }
    let Tag::Info(info) = tag else { return Err(Error::new(ErrorKind::InvalidData, "InvalidCastException")); };
    let Some(pcx) = (info.as_ref() as &dyn Any).downcast_ref::<Binary_Pcx>() else { return Err(Error::new(ErrorKind::InvalidData, "InvalidCastException")); };
    let pal = pcx.getPalette()?;
    let mut b = Vec::with_capacity(256);
    for i in 0..256 { b.push((pal[(i * 3) + 0], pal[(i * 3) + 1], pal[(i * 3) + 2])); }
    Ok(Some(b))
}

struct NwxView {
    width: i32,
    height: i32,
    flip: bool,
    cellData: Vec<u8>,
}

/// C# `Binary_Nwx`. `cells` are `(width, height, flip, data)`. `data` is column-major indexes.
pub struct Binary_Nwx {
    palette: Option<Vec<(u8, u8, u8)>>,
    cells: Vec<(i32, i32, bool, Vec<u8>)>,
    view: Mutex<NwxView>,
    me: Weak<Binary_Nwx>,
}

impl Binary_Nwx {
    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Binary_Nwx::read(r, &f, s).map(|s| arc(s, |s| &mut s.me)))
    }

    pub fn read(r: &mut Stream, _f: &FileSource, s: &dyn Archive) -> std::io::Result<Self> {
        let key = match s.base().game.id.as_str() {
            "O" => "outlaws.lab:simms.pcx",
            "SW:DF" => "DARK.GOB:simms.pcx",
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        };
        let palette = {
            let mut palettes = PALETTES.lock().unwrap();
            let map = palettes.get_or_insert_with(HashMap::new);
            if let Some(z) = map.get(key) { z.clone() }
            else {
                let z = paletteBuilder(key, s)?;
                map.insert(key.to_string(), z.clone());
                z
            }
        };

        let header = r.readS::<Binary_NwxX_Header>()?;
        if header.magic != WAXF_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
        else if header.majorVersion != 2 { return Err(Error::new(ErrorKind::InvalidData, "BAD VERSION")); }
        else if header.minorVersion != 1 { return Err(Error::new(ErrorKind::InvalidData, "BAD VERSION")); }

        r.seek(SeekFrom::Start(header.cellTableOffset as u64))?;
        let cellHeader = r.readS::<Binary_NwxX_CellHeader>()?;
        if cellHeader.magic != CELT_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }

        let mut cells = Vec::new();
        for i in 0..cellHeader.count {
            let mut cell = r.readS::<Binary_NwxX_Cell>()?;
            if cell.size == 1 && cell.width == 0 { Log::info(&format!("Empty Cell: {i}")); r.readByte()?; continue; }

            let flip = (cell.flags & 0x00000001) == 0;
            if flip { let temp = cell.width; cell.width = cell.height; cell.height = temp; }

            let cellOffsetTablePosition = r.stream_position()?;
            let cellOffsets = r.readPArray::<u32>("I", cell.width as usize)?;
            let mut data = Vec::new();
            for offset in cellOffsets {
                r.seek(SeekFrom::Start(cellOffsetTablePosition + offset as u64))?;
                let mut pixels = Vec::new();
                let mut pixelCount = 0u32;
                while pixelCount < cell.height {
                    let control = r.readByte()?;
                    if control < 0x02 {
                        pixels.push(r.readByte()?);
                        pixelCount += 1;
                    }
                    else {
                        let length = (control / 2) + 1;
                        if control % 2 == 0 { pixels.extend(r.readBytes(length as usize)?); }
                        else { pixels.extend(std::iter::repeat(r.readByte()?).take(length as usize)); }
                        pixelCount += length as u32;
                    }
                }
                data.extend(pixels);
            }
            cells.push((cell.width as i32, cell.height as i32, flip, data));
            r.readByte()?;
        }
        let nwx = Self::fromCells(cells, palette);
        nwx.select(0);
        Ok(nwx)
    }

    pub fn new(cells: Vec<(i32, i32, bool, Vec<u8>)>, palette: Option<Vec<(u8, u8, u8)>>) -> Self {
        Self::fromCells(cells, palette)
    }

    fn fromCells(cells: Vec<(i32, i32, bool, Vec<u8>)>, palette: Option<Vec<(u8, u8, u8)>>) -> Self {
        Self {
            palette,
            cells,
            view: Mutex::new(NwxView { width: 0, height: 0, flip: false, cellData: Vec::new() }),
            me: Weak::new(),
        }
    }

    /// Column-major indexes. `flip` writes top-down; otherwise the same walk is stored backwards. Index 0 is transparent.
    fn rgba(&self, width: i32, height: i32, flip: bool, data: &[u8]) -> Vec<u8> {
        let mut bytes = vec![0u8; (width as usize) * (height as usize) * 4];
        let mut i: isize = if flip { 0 } else { bytes.len() as isize - 4 };
        let step: isize = if flip { 4 } else { -4 };
        for row in 0..height {
            for col in 0..width {
                let pixel = data[(col * height + row) as usize];
                let at = i as usize;
                if let Some(pal) = &self.palette {
                    let (r, g, b) = pal[pixel as usize];
                    bytes[at] = r;
                    bytes[at + 1] = g;
                    bytes[at + 2] = b;
                }
                else {
                    bytes[at] = pixel;
                    bytes[at + 1] = pixel;
                    bytes[at + 2] = pixel;
                }
                bytes[at + 3] = if pixel == 0 { 0 } else { 255 };
                i += step;
            }
        }
        bytes
    }

    /// One frame per cell, duration 0.1s.
    pub fn toSheet(&self) -> GfxSpriteSheet {
        let cells: Vec<(Vec<u8>, i32, i32, f32)> = self.cells.iter()
            .map(|(width, height, flip, data)| (self.rgba(*width, *height, *flip, data), *width, *height, 0.1))
            .collect();
        GfxSpriteSheet::pack(&cells, &[])
    }

    pub fn maxId(&self) -> i32 { -1 }

    pub fn select(&self, id: i32) {
        let c = &self.cells[(id as usize) % self.cells.len()];
        *self.view.lock().unwrap() = NwxView { width: c.0, height: c.1, flip: c.2, cellData: c.3.clone() };
    }

    const Format: (TextureFormat, TexturePixel) = (TextureFormat::RGBA32, TexturePixel::Unknown);

    pub fn create<T>(&self, _platform: &str, func: impl FnOnce(Box<dyn Any>) -> T) -> std::io::Result<T> {
        let view = self.view.lock().unwrap();
        Ok(func(Box::new(TextureAsBytes {
            bytes: self.rgba(view.width, view.height, view.flip, &view.cellData),
            format: Arc::new(Self::Format) as AnyArc,
            spans: vec![],
        })))
    }
}

impl ITexture for Binary_Nwx {
    fn width(&self) -> i32 { self.view.lock().unwrap().width }
    fn height(&self) -> i32 { self.view.lock().unwrap().height }
    fn depth(&self) -> i32 { 0 }
    fn mipMaps(&self) -> i32 { 1 }
    fn texFlags(&self) -> TextureFlags { TextureFlags::empty() }
    fn create(&self, platform: &str, func: &mut dyn FnMut(&dyn Any)) -> std::io::Result<()> { Self::create(self, platform, |x| func(&*x)) }
    fn maxId(&self) -> i32 { Self::maxId(self) }
    fn select(&self, id: i32) { Self::select(self, id); }
}

impl IHaveMetaInfo for Binary_Nwx {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        content("Texture", file, thisTexture(&self.me)),
        MetaInfo::new(Some("Binary_Nwx".into()), Tag::None, vec![
            node(format!("Cells: {}", self.cells.len())),
        ], false),
    ] }
}

// #endregion

// #region Binary_San

const ANIM_MAGIC: u32 = 0x414e494d;
const AHDR_MAGIC: u32 = 0x41484452;
const FRME_MAGIC: u32 = 0x46524d45;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct Binary_SanX_Header {
    magic: u32, // 'ANIM'
    chunkSize: u32,
}
impl IStruct for Binary_SanX_Header { const Struct: (&'static str, usize) = (">2I", 8); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct Binary_SanX_AHeader {
    magic: u32, // 'AHDR'
    size: u32,
    version: u16,
    numFrames: u16,
    unknown: u16,
    palette: [u8; 0x300],
}
impl IStruct for Binary_SanX_AHeader { const Struct: (&'static str, usize) = (">2I3H", 782); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct Binary_SanX_Chunk {
    magic: u32, // 'FRME'
    chunkSize: u32,
}
impl IStruct for Binary_SanX_Chunk { const Struct: (&'static str, usize) = (">2I", 8); }

impl Binary_SanX_Chunk {
    fn size(&self) -> u32 { self.chunkSize + if (self.chunkSize & 1) != 0 { 1 } else { 0 } }
}

pub struct Binary_San {
    palDirtyStart: i32,
    palDirtyEnd: i32,
    me: Weak<Binary_San>,
}

impl Binary_San {
    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Binary_San::new(r, f.fileSize as i32).map(|s| arc(s, |s| &mut s.me)))
    }

    fn setDirtyColors(&mut self, _min: i32, _max: i32) {}

    pub fn new(r: &mut Stream, _fileSize: i32) -> std::io::Result<Self> {
        let mut s = Self { palDirtyStart: 0, palDirtyEnd: 255, me: Weak::new() };
        let header = r.readS::<Binary_SanX_Header>()?;
        if header.magic != ANIM_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }

        let aheader = r.readS::<Binary_SanX_AHeader>()?;
        if aheader.magic != AHDR_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
        let _aheaderBody = r.readBytes((aheader.size as i32 - 6) as usize)?;

        for _f in 0..aheader.numFrames {
            let mut chunk = r.readS::<Binary_SanX_Chunk>()?;
            if chunk.magic != FRME_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
            let chunkEnd = r.stream_position()? + chunk.chunkSize as u64;
            while r.stream_position()? < chunkEnd {
                chunk = r.readS::<Binary_SanX_Chunk>()?;
                match chunk.magic {
                    _ => {
                        let z = chunk.magic.to_be_bytes();
                        Log::info(&String::from_utf8_lossy(&z));
                        r.skip(chunk.size() as i64)?;
                    }
                }
            }
        }
        s.setDirtyColors(0, 255);
        Ok(s)
    }

    fn handleFrame(&self, _r: &mut Stream, _frameSize: i32) {}
}

impl IHaveMetaInfo for Binary_San {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let ext = file.map(|s| gamex::meta::extension(&s.path)).unwrap_or_default();
        vec![MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Sbi".into(), name: name(file), value: Tag::None, tag: Tag::Str(ext), ..Default::default() })), vec![], false)]
    }
}

// #endregion

#[cfg(test)]
mod tests {
    use super::Binary_Nwx;
    use openx_gfx::gfx::GfxSpriteImage;
    use std::any::Any;

    #[test]
    fn nwxToSheetTwoCells() {
        let pal = Some(vec![(0, 0, 0), (10, 20, 30), (40, 50, 60), (70, 80, 90)]);
        let nwx = Binary_Nwx::new(vec![
            (2, 1, true, vec![1, 2]),
            (1, 2, false, vec![3, 0]),
        ], pal);
        let sheet = nwx.toSheet();
        assert_eq!(sheet.frames.len(), 2);
        assert_eq!(sheet.frames[0].duration, 0.1f32);
        assert_eq!(sheet.frames[1].duration, 0.1f32);
        assert_eq!((sheet.frames[0].x, sheet.frames[0].width, sheet.frames[0].height), (0, 2, 1));
        assert_eq!((sheet.frames[1].x, sheet.frames[1].width, sheet.frames[1].height), (2, 1, 2));
        assert_eq!(sheet.anims.len(), 1);
        assert_eq!(sheet.anims[0].name, "all");
        assert_eq!(sheet.anims[0].frames, vec![0, 1]);
        let mut image = None;
        sheet.texture.create("", &mut |any| {
            image = any.downcast_ref::<GfxSpriteImage>().cloned();
        }).unwrap();
        let image = image.expect("image");
        assert_eq!((image.width, image.height), (3, 2));
        assert_eq!(image.rgba, vec![
            10, 20, 30, 255, 40, 50, 60, 255, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 70, 80, 90, 255,
        ]);
        let gray = Binary_Nwx::new(vec![(1, 1, true, vec![7])], None).toSheet();
        let mut g = None;
        gray.texture.create("", &mut |any| {
            g = any.downcast_ref::<GfxSpriteImage>().cloned();
        }).unwrap();
        let g = g.expect("gray");
        assert_eq!(g.rgba, vec![7, 7, 7, 255]);
    }
}
