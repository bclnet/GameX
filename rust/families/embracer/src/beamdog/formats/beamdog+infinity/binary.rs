// PORT-SOURCE: Families/GameX.Embracer/Beamdog/Formats/Infinity/Binary.cs
// PORT-SHA: e93edac27853607f
// PORT-STATUS: done
//
// Binary_Bam, Binary_Pvrz, and Binary_Mos. The archive readers stay in formats/binary.rs.
// A BAM frame with bit 31 clear is RLE. BAMC V1 is a uint32 size and a zlib stream of a BAM.
// BAM V2 frames are runs of PVRZ blocks. A cycle is a contiguous run of frames.

use std::any::Any;
use std::collections::HashMap;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek};
use std::sync::{Arc, Mutex, Weak};
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};
use gamex_uncore::formats::compression::Compression;
use openx_gfx::gfx::{AnyArc, GfxSpriteImage, GfxSpriteSheet, ITexture, TextureAsBytes};
use openx_gfx::gfx_texture::{TextureFlags, TextureFormat, TexturePixel};
use crate::beamdog::formats::binary::{lenOf, readExact, readI16, readU16, readU32, readU8, seekTo};

// PST irongolm.bif GLOW3 frame 0 is 10 00 10 00 08 00 08 00 2A 04 00 00: 16x16, data offset 0x42A, bit 31 clear, 98 payload bytes. Header byte 0x0B is 0.
// pillar.bif BONE has the same 0 and a clear bit 31, and its payload length equals width*height with no 0 byte, so that byte is the RLE color, not "0 means uncompressed".
// 668 of 669 PST V1 BAMs store 0 there; one stores 28. Uncompressed is bit 31 set: irongolm.bif entry 1 frame 0 is 96 00 96 00 01 00 01 00 E0 05 00 80 (0x800005E0), 32 frames, 720000 pixels, file 721504.
// Bit 31 clear is RLE: a byte other than the header color is one pixel, and that color followed by x is (x+1) copies. A run past the frame or a short read is truncated. BAMC V1 is BAMCV1  , a uint32 size, and a zlib stream of a BAM. Cycles follow the frames as uint16 count plus uint16 lookup start. GLOW3 at file+36 is 01 00 00 00 and the lookup at 1064 is 00 00. BONE's lookup is 32 bytes for 16 uint16 indexes.
// BAM V2 is BAM V2  . A frame is width, height, center, then a run of 28-byte blocks: PVRZ page, source x/y, width, height, target x/y. The page is MOS####.PVRZ. A cycle is a contiguous run of frames. https://gibberlings3.github.io/iesdp/file_formats/ie_formats/bam_v2.htm

// #region Binary_Bam

struct BamPic {
    rgba: Vec<u8>,
    w: i32,
    h: i32,
    cx: i32,
    cy: i32,
}

struct BamPlay {
    cycle: i32,
    frame: i32,
    width: i32,
    height: i32,
    bytes: Vec<u8>,
}

pub struct Binary_Bam {
    frames: usize,
    sheet: GfxSpriteSheet,
    pics: Vec<BamPic>,
    cycles: Vec<Vec<i32>>,
    selectNames: Vec<String>,
    play: Mutex<BamPlay>,
    me: Weak<Binary_Bam>,
}

impl Binary_Bam {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated"))?;
            Ok(arcInfo(Self::read(&data, s).await?, |m| &mut m.me))
        })
    }

    pub async fn read(data: &[u8], archive: &dyn Archive) -> io::Result<Self> {
        let mut owned = data.to_vec();
        loop {
            if owned.len() < 8 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated")); }
            if &owned[..8] != b"BAMCV1  " { break; }
            if owned.len() < 12 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated")); }
            let size = u32::from_le_bytes(owned[8..12].try_into().unwrap());
            if size > i32::MAX as u32 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: zlib")); }
            owned = inflate(&owned[12..], size as i32, "Binary_Bam: zlib")?;
        }
        if owned.len() >= 8 && &owned[..8] == b"BAM V2  " { return Self::fromV2(&owned, archive).await; }
        Self::new(&mut Cursor::new(owned))
    }

    async fn fromV2(data: &[u8], archive: &dyn Archive) -> io::Result<Self> {
        if data.len() < 32 || &data[..8] != b"BAM V2  " { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: not BAM V1")); }
        let mut r = Cursor::new(data);
        let _sig = readExact(&mut r, 8)?;
        let frameCount = fitI32(readU32(&mut r)?, "Binary_Bam: truncated")?;
        let cycleCount = fitI32(readU32(&mut r)?, "Binary_Bam: truncated")?;
        let blockCount = fitI32(readU32(&mut r)?, "Binary_Bam: truncated")?;
        let frameOfs = readU32(&mut r)? as u64;
        let cycleOfs = readU32(&mut r)? as u64;
        let blockOfs = readU32(&mut r)? as u64;
        let len = data.len() as u64;
        fn need(len: u64, at: u64, n: u64) -> io::Result<()> {
            match at.checked_add(n) {
                Some(end) if end <= len => Ok(()),
                _ => Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated")),
            }
        }
        need(len, frameOfs, frameCount as u64 * 12)?;
        need(len, cycleOfs, cycleCount as u64 * 4)?;
        need(len, blockOfs, blockCount as u64 * 28)?;
        seekTo(&mut r, frameOfs)?;
        let mut frames = Vec::with_capacity(frameCount as usize);
        for _ in 0..frameCount {
            let w = readU16(&mut r)?;
            let h = readU16(&mut r)?;
            let cx = readI16(&mut r)?;
            let cy = readI16(&mut r)?;
            frames.push((w, h, cx, cy, readU16(&mut r)?, readU16(&mut r)?));
        }
        seekTo(&mut r, cycleOfs)?;
        let mut heads = Vec::with_capacity(cycleCount as usize);
        for _ in 0..cycleCount { heads.push((readU16(&mut r)?, readU16(&mut r)?)); }
        seekTo(&mut r, blockOfs)?;
        let mut blocks = Vec::with_capacity(blockCount as usize);
        for _ in 0..blockCount {
            let page = readU32(&mut r)?;
            if page >= 100000 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated")); }
            blocks.push((
                page as i32,
                fitI32(readU32(&mut r)?, "Binary_Bam: truncated")?,
                fitI32(readU32(&mut r)?, "Binary_Bam: truncated")?,
                fitI32(readU32(&mut r)?, "Binary_Bam: truncated")?,
                fitI32(readU32(&mut r)?, "Binary_Bam: truncated")?,
                fitI32(readU32(&mut r)?, "Binary_Bam: truncated")?,
                fitI32(readU32(&mut r)?, "Binary_Bam: truncated")?,
            ));
        }
        let mut pages = HashMap::new();
        let mut cells = Vec::with_capacity(frameCount as usize);
        let mut pics = Vec::with_capacity(frameCount as usize);
        for (w, h, cx, cy, start, count) in frames {
            let pixels = (w as u64).checked_mul(h as u64).and_then(|n| n.checked_mul(4)).ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated"))?;
            if pixels > i32::MAX as u64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated")); }
            if start as u64 + count as u64 > blockCount as u64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated")); }
            let mut rgba = vec![0u8; pixels as usize];
            for i in 0..count {
                let b = blocks[start as usize + i as usize];
                if !pages.contains_key(&b.0) { pages.insert(b.0, loadPage(archive, b.0).await?); }
                let page = pages.get(&b.0).unwrap();
                Binary_Pvrz::blit(page, b.1, b.2, b.3, b.4, &mut rgba, b.5, b.6, w as i32, h as i32)?;
            }
            pics.push(BamPic { rgba: rgba.clone(), w: w as i32, h: h as i32, cx: cx as i32, cy: cy as i32 });
            cells.push((rgba, w as i32, h as i32, 0.1f32));
        }
        let mut anims = Vec::new();
        for (count, first) in heads {
            if first as u64 + count as u64 > frameCount as u64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated")); }
            let idx = (0..count).map(|k| first as i32 + k as i32).collect();
            anims.push((anims.len().to_string(), idx));
        }
        let sheet = GfxSpriteSheet::pack(&cells, &anims);
        Ok(finish(frameCount as usize, sheet, pics, cyclesOf(&anims, frameCount as usize)))
    }

    pub fn new<R: Read + Seek + ?Sized>(r: &mut R) -> io::Result<Self> {
        let sig = readExact(r, 8)?;
        if sig == b"BAMCV1  " {
            let size32 = readU32(r)?;
            if size32 > i32::MAX as u32 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: zlib")); }
            let mut payload = Vec::new();
            r.read_to_end(&mut payload).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated"))?;
            let raw = inflate(&payload, size32 as i32, "Binary_Bam: zlib")?;
            return Self::new(&mut Cursor::new(raw));
        }
        if sig != b"BAM V1  " { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: not BAM V1")); }
        let frameCount = readU16(r)? as usize;
        let cycleCount = readU8(r)? as usize;
        let rleColor = readU8(r)?;
        let frameOfs = readU32(r)? as u64;
        let paletteOfs = readU32(r)? as u64;
        let lookupOfs = readU32(r)? as u64;
        let len = lenOf(r)?;
        fn need(len: u64, at: u64, n: u64) -> io::Result<()> {
            match at.checked_add(n) {
                Some(end) if end <= len => Ok(()),
                _ => Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated")),
            }
        }
        need(len, frameOfs, (frameCount as u64) * 12 + (cycleCount as u64) * 4)?;
        seekTo(r, frameOfs)?;
        let mut frames = Vec::with_capacity(frameCount);
        for _ in 0..frameCount {
            let w = readU16(r)?;
            let h = readU16(r)?;
            let cx = readI16(r)?;
            let cy = readI16(r)?;
            frames.push((w, h, cx, cy, readU32(r)?));
        }
        let mut heads = Vec::with_capacity(cycleCount);
        for _ in 0..cycleCount { heads.push((readU16(r)?, readU16(r)?)); }
        need(len, paletteOfs, 1024)?;
        seekTo(r, paletteOfs)?;
        let pal = readExact(r, 1024)?;
        let mut cells = Vec::with_capacity(frameCount);
        let mut pics = Vec::with_capacity(frameCount);
        for (w, h, cx, cy, data) in frames {
            let n = (w as u64).checked_mul(h as u64).ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated"))?;
            if n > i32::MAX as u64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated")); }
            let at = (data & 0x7FFFFFFF) as u64;
            let idx = if data & 0x80000000 != 0 {
                need(len, at, n)?;
                seekTo(r, at)?;
                readExact(r, n as usize)?
            } else {
                if at > len { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated")); }
                seekTo(r, at)?;
                readBamRle(r, n as usize, rleColor)?
            };
            let mut rgba = vec![0u8; idx.len() * 4];
            for (i, p) in idx.into_iter().enumerate() {
                let o = p as usize * 4;
                rgba[i * 4] = pal[o + 2];
                rgba[i * 4 + 1] = pal[o + 1];
                rgba[i * 4 + 2] = pal[o];
                rgba[i * 4 + 3] = if p == 0 { 0 } else if pal[o + 3] == 0 { 255 } else { pal[o + 3] };
            }
            pics.push(BamPic { rgba: rgba.clone(), w: w as i32, h: h as i32, cx: cx as i32, cy: cy as i32 });
            cells.push((rgba, w as i32, h as i32, 0.1f32));
        }
        let mut anims = Vec::new();
        if lookupOfs != 0 {
            for (count, first) in heads {
                need(len, lookupOfs + 2 * first as u64, 2 * count as u64)?;
                seekTo(r, lookupOfs + 2 * first as u64)?;
                let mut idx = Vec::with_capacity(count as usize);
                for _ in 0..count { idx.push(readU16(r)? as i32); }
                anims.push((anims.len().to_string(), idx));
            }
        }
        let sheet = GfxSpriteSheet::pack(&cells, &anims);
        Ok(finish(frameCount, sheet, pics, cyclesOf(&anims, frameCount)))
    }

    pub fn toSheet(&self) -> &GfxSpriteSheet { &self.sheet }
}

fn cyclesOf(anims: &[(String, Vec<i32>)], frameCount: usize) -> Vec<Vec<i32>> {
    if anims.is_empty() { return vec![(0..frameCount as i32).collect()]; }
    anims.iter().map(|(_, idx)| idx.clone()).collect()
}

// One cycle shares NearInfinity's canvas: x1 = min(-cx), y1 = min(-cy), x2 = max(w-cx), y2 = max(h-cy).
fn bamBounds(pics: &[BamPic], indexes: &[i32]) -> (i32, i32, i32, i32) {
    let mut x1 = i32::MAX;
    let mut y1 = i32::MAX;
    let mut x2 = i32::MIN;
    let mut y2 = i32::MIN;
    let mut any = false;
    for k in indexes {
        let p = &pics[*k as usize];
        any = true;
        x1 = x1.min(-p.cx);
        y1 = y1.min(-p.cy);
        x2 = x2.max(p.w - p.cx);
        y2 = y2.max(p.h - p.cy);
    }
    if !any { return (0, 0, 1, 1); }
    (x1, y1, (x2 - x1 + 1).max(1), (y2 - y1 + 1).max(1))
}

fn bamPlace(dst: &mut [u8], dw: i32, dh: i32, src: &[u8], sw: i32, sh: i32, dx: i32, dy: i32) {
    if sw <= 0 || sh <= 0 || src.is_empty() { return; }
    let x0 = dx.max(0);
    let y0 = dy.max(0);
    let x1 = (dx + sw).min(dw);
    let y1 = (dy + sh).min(dh);
    if x0 >= x1 || y0 >= y1 { return; }
    let row = ((x1 - x0) * 4) as usize;
    for y in y0..y1 {
        let s = (((y - dy) * sw + (x0 - dx)) * 4) as usize;
        let d = ((y * dw + x0) * 4) as usize;
        if s + row > src.len() || d + row > dst.len() { continue; }
        dst[d..d + row].copy_from_slice(&src[s..s + row]);
    }
}

fn showPlay(pics: &[BamPic], cycles: &[Vec<i32>], mut cycle: i32, mut frame: i32) -> BamPlay {
    if cycles.is_empty() { return BamPlay { cycle: 0, frame: 0, width: 1, height: 1, bytes: vec![0, 0, 0, 0] }; }
    if cycle < 0 { cycle = 0; }
    if cycle >= cycles.len() as i32 { cycle = cycles.len() as i32 - 1; }
    let indexes = &cycles[cycle as usize];
    if indexes.is_empty() { return BamPlay { cycle, frame: 0, width: 1, height: 1, bytes: vec![0, 0, 0, 0] }; }
    frame = frame.rem_euclid(indexes.len() as i32);
    let (x1, y1, cw, ch) = bamBounds(pics, indexes);
    let mut canvas = vec![0u8; cw as usize * ch as usize * 4];
    let pic = &pics[indexes[frame as usize] as usize];
    bamPlace(&mut canvas, cw, ch, &pic.rgba, pic.w, pic.h, -x1 - pic.cx, -y1 - pic.cy);
    BamPlay { cycle, frame, width: cw, height: ch, bytes: canvas }
}

fn showSheet(sheet: &GfxSpriteSheet, cycle: i32) -> BamPlay {
    let mut rgba = Vec::new();
    let mut width = 1i32;
    let mut height = 1i32;
    let _ = sheet.texture.create("", &mut |any| {
        if let Some(img) = any.downcast_ref::<GfxSpriteImage>() {
            rgba = img.rgba.clone();
            width = img.width;
            height = img.height;
        }
    });
    if rgba.is_empty() { rgba = vec![0, 0, 0, 0]; }
    if width < 1 { width = 1; }
    if height < 1 { height = 1; }
    BamPlay { cycle, frame: 0, width, height, bytes: rgba }
}

fn finish(frames: usize, sheet: GfxSpriteSheet, pics: Vec<BamPic>, cycles: Vec<Vec<i32>>) -> Binary_Bam {
    let play = showSheet(&sheet, cycles.len() as i32);
    let mut selectNames: Vec<String> = cycles.iter().enumerate().map(|(i, c)| format!("{i} ({})", c.len())).collect();
    selectNames.push("Sheet".into());
    Binary_Bam { frames, sheet, pics, cycles, selectNames, play: Mutex::new(play), me: Weak::new() }
}

impl ITexture for Binary_Bam {
    fn width(&self) -> i32 { self.play.lock().unwrap().width }
    fn height(&self) -> i32 { self.play.lock().unwrap().height }
    fn depth(&self) -> i32 { 1 }
    fn mipMaps(&self) -> i32 { 1 }
    fn texFlags(&self) -> TextureFlags { TextureFlags::empty() }
    fn cycle(&self) -> Option<i32> { Some(self.play.lock().unwrap().cycle) }
    // The explorer draws the current frame of the cycle, on that cycle's canvas.
    fn create(&self, _platform: &str, func: &mut dyn FnMut(&dyn Any)) -> io::Result<()> {
        let rgba = self.play.lock().unwrap().bytes.clone();
        let spans = vec![0..rgba.len()];
        let packed = TextureAsBytes {
            bytes: rgba,
            format: Arc::new((TextureFormat::RGBA32, TexturePixel::Unknown)) as AnyArc,
            spans,
        };
        func(&packed);
        Ok(())
    }
    fn fps(&self) -> i32 { 66 }
    fn hasFrames(&self) -> bool {
        let cycle = self.play.lock().unwrap().cycle as usize;
        self.cycles.get(cycle).map(|c| c.len() > 1).unwrap_or(false)
    }
    fn nextFrame(&self) -> bool {
        if !self.hasFrames() { return false; }
        let (cycle, frame) = { let p = self.play.lock().unwrap(); (p.cycle, p.frame) };
        *self.play.lock().unwrap() = showPlay(&self.pics, &self.cycles, cycle, frame + 1);
        true
    }
    fn maxId(&self) -> i32 { self.cycles.len() as i32 + 1 }
    fn select(&self, id: i32) {
        let play = if id == self.cycles.len() as i32 { showSheet(&self.sheet, id) } else { showPlay(&self.pics, &self.cycles, id, 0) };
        *self.play.lock().unwrap() = play;
    }
}

impl IHaveMetaInfo for Binary_Bam {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let name = match file {
            Some(f) => f.path.rsplit(['\\', '/']).next().unwrap_or("").to_string(),
            None => String::new(),
        };
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
                type_: "Texture".into(),
                name,
                value: thisTexture(&self.me),
                ..Default::default()
            })), vec![], false),
            MetaInfo::new(Some("Binary_Bam".into()), Tag::None, vec![
                metaLine(format!("Frames: {}", self.frames)),
                metaLine(format!("Cycles: {}", self.cycles.len())),
                metaLine(format!("Cycle: {}", self.selectNames.get(self.cycle().unwrap_or(0) as usize).map(|s| s.as_str()).unwrap_or(""))),
                metaLine(format!("Width: {}", self.width())),
                metaLine(format!("Height: {}", self.height())),
            ], false),
        ]
    }
}

// #endregion

fn readBamRle<R: Read + ?Sized>(r: &mut R, n: usize, color: u8) -> io::Result<Vec<u8>> {
    let mut idx = vec![0u8; n];
    let mut i = 0;
    while i < n {
        let b = readU8(r).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated"))?;
        if b != color { idx[i] = b; i += 1; continue; }
        let x = readU8(r).map_err(|_| Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated"))?;
        let run = x as usize + 1;
        if i + run > n { return Err(Error::new(ErrorKind::InvalidData, "Binary_Bam: truncated")); }
        for _ in 0..run { idx[i] = color; i += 1; }
    }
    Ok(idx)
}

fn arcInfo<T: IHaveMetaInfo + 'static>(mut value: T, me: fn(&mut T) -> &mut Weak<T>) -> Tag {
    Tag::Info(Arc::new_cyclic(|w| { *me(&mut value) = w.clone(); value }))
}

fn thisTexture<T: ITexture + 'static>(me: &Weak<T>) -> Tag {
    me.upgrade().map_or(Tag::None, |s| Tag::Texture(s))
}

fn textureNodes(file: Option<&Arc<FileSource>>, value: Tag, lines: Vec<MetaInfo>) -> Vec<MetaInfo> {
    let name = match file {
        Some(f) => f.path.rsplit(['\\', '/']).next().unwrap_or("").to_string(),
        None => String::new(),
    };
    vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Texture".into(), name, value, ..Default::default() })), vec![], false),
        MetaInfo::new(Some("Texture".into()), Tag::None, lines, false),
    ]
}

fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

// PVR v3, or a uint32 uncompressed size plus a zlib stream of one.
// Pixel format 7 is DXT1 and 11 is DXT5. Only mip 0 is uploaded.
// https://gibberlings3.github.io/iesdp/file_formats/ie_formats/pvrz.htm

// #region Binary_Pvrz

const PvrMagic: u32 = 0x03525650;

pub struct Binary_Pvrz {
    pub Width: i32,
    pub Height: i32,
    pub Format: (TextureFormat, TexturePixel),
    pub Bytes: Vec<u8>,
    spans: Vec<std::ops::Range<usize>>,
    me: Weak<Binary_Pvrz>,
}

impl Binary_Pvrz {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(arcInfo(Self::read(&data)?, |s| &mut s.me))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        if data.len() < 4 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Pvrz: truncated")); }
        let data = if u32At(data, 0, "Binary_Pvrz: truncated")? != PvrMagic {
            let size = u32At(data, 0, "Binary_Pvrz: truncated")?;
            if size > i32::MAX as u32 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Pvrz: zlib")); }
            inflate(&data[4..], size as i32, "Binary_Pvrz: zlib")?
        } else { data.to_vec() };
        Self::parse(&data)
    }

    pub fn block(&self) -> i32 { if self.Format.0 == TextureFormat::DXT1 { 8 } else { 16 } }

    fn formatName(&self) -> &'static str { if self.Format.0 == TextureFormat::DXT1 { "DXT1" } else { "DXT5" } }

    pub fn create<T>(&self, _platform: &str, func: impl FnOnce(Box<dyn Any>) -> T) -> io::Result<T> {
        Ok(func(Box::new(TextureAsBytes { bytes: self.Bytes.clone(), format: Arc::new(self.Format) as AnyArc, spans: self.spans.clone() })))
    }

    pub fn blit(page: &Binary_Pvrz, sx: i32, sy: i32, w: i32, h: i32, dest: &mut [u8], dx: i32, dy: i32, destW: i32, destH: i32) -> io::Result<()> {
        if w < 0 || h < 0 || sx < 0 || sy < 0 || dx < 0 || dy < 0
            || sx as i64 + w as i64 > page.Width as i64 || sy as i64 + h as i64 > page.Height as i64
            || dx as i64 + w as i64 > destW as i64 || dy as i64 + h as i64 > destH as i64 {
            return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: block"));
        }
        if w == 0 || h == 0 { return Ok(()); }
        let blocksX = (page.Width + 3) / 4;
        let x1 = sx + w;
        let y1 = sy + h;
        let mut px = [0u8; 64];
        let mut by = sy / 4;
        while by < (y1 + 3) / 4 {
            let mut bx = sx / 4;
            while bx < (x1 + 3) / 4 {
                let at = (by as i64 * blocksX as i64 + bx as i64) * page.block() as i64;
                if at < 0 || at + page.block() as i64 > page.Bytes.len() as i64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: block")); }
                if page.block() == 16 { decodeDxt5(&page.Bytes, at as usize, &mut px); }
                else { decodeDxt1(&page.Bytes, at as usize, &mut px, false); }
                for py in 0..4 {
                    for pxI in 0..4 {
                        let ix = bx * 4 + pxI;
                        let iy = by * 4 + py;
                        if ix < sx || iy < sy || ix >= x1 || iy >= y1 || ix >= page.Width || iy >= page.Height { continue; }
                        let s = ((py * 4 + pxI) * 4) as usize;
                        let d = (((dy + (iy - sy)) * destW + (dx + (ix - sx))) * 4) as usize;
                        dest[d..d + 4].copy_from_slice(&px[s..s + 4]);
                    }
                }
                bx += 1;
            }
            by += 1;
        }
        Ok(())
    }

    fn parse(pvr: &[u8]) -> io::Result<Self> {
        if pvr.len() < 52 || u32At(pvr, 0, "Binary_Pvrz: truncated")? != PvrMagic { return Err(Error::new(ErrorKind::InvalidData, "Binary_Pvrz: PVR")); }
        let fmt = u64At(pvr, 8)?;
        let cs = u32At(pvr, 16, "Binary_Pvrz: truncated")?;
        let channel = u32At(pvr, 20, "Binary_Pvrz: truncated")?;
        let height = u32At(pvr, 24, "Binary_Pvrz: truncated")?;
        let width = u32At(pvr, 28, "Binary_Pvrz: truncated")?;
        let depth = u32At(pvr, 32, "Binary_Pvrz: truncated")?;
        let surfaces = u32At(pvr, 36, "Binary_Pvrz: truncated")?;
        let faces = u32At(pvr, 40, "Binary_Pvrz: truncated")?;
        let meta = u32At(pvr, 48, "Binary_Pvrz: truncated")? as u64;
        if (fmt >> 32) != 0 || (fmt != 7 && fmt != 11) { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Pvrz: format {fmt}"))); }
        if channel != 0 { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Pvrz: channel {channel}"))); }
        if cs > 1 { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Pvrz: color {cs}"))); }
        if depth > 1 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Pvrz: depth")); }
        if faces != 1 || surfaces > 1 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Pvrz: surface")); }
        if width == 0 || height == 0 || width > i32::MAX as u32 || height > i32::MAX as u32 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Pvrz: size")); }
        let block: u64 = if fmt == 7 { 8 } else { 16 };
        let mip = ((width as u64 + 3) / 4) * ((height as u64 + 3) / 4) * block;
        let pixel = 52u64 + meta;
        if mip > i32::MAX as u64 || pixel + mip > pvr.len() as u64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Pvrz: truncated")); }
        let bytes = pvr[pixel as usize..(pixel + mip) as usize].to_vec();
        let format = if fmt == 7 { TextureFormat::DXT1 } else { TextureFormat::DXT5 };
        let pixelFormat = if cs == 1 { TexturePixel::Signed } else { TexturePixel::Unknown };
        Ok(Self { Width: width as i32, Height: height as i32, Format: (format, pixelFormat), spans: vec![0..bytes.len()], Bytes: bytes, me: Weak::new() })
    }
}

impl ITexture for Binary_Pvrz {
    fn width(&self) -> i32 { self.Width }
    fn height(&self) -> i32 { self.Height }
    fn depth(&self) -> i32 { 0 }
    fn mipMaps(&self) -> i32 { 1 }
    fn texFlags(&self) -> TextureFlags { TextureFlags::empty() }
    fn create(&self, platform: &str, func: &mut dyn FnMut(&dyn Any)) -> io::Result<()> { Self::create(self, platform, |x| func(&*x)) }
}

impl IHaveMetaInfo for Binary_Pvrz {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        textureNodes(file, thisTexture(&self.me), vec![
            metaLine(format!("Format: {}", self.formatName())),
            metaLine(format!("Width: {}", self.Width)),
            metaLine(format!("Height: {}", self.Height)),
            metaLine(format!("Mipmaps: {}", self.mipMaps())),
        ])
    }
}

fn decodeDxt1(src: &[u8], at: usize, px: &mut [u8], alwaysFour: bool) {
    let c0 = u16::from_le_bytes([src[at], src[at + 1]]);
    let c1 = u16::from_le_bytes([src[at + 2], src[at + 3]]);
    let bits = u32::from_le_bytes([src[at + 4], src[at + 5], src[at + 6], src[at + 7]]);
    let mut color = [0u8; 16];
    rgb565(c0, &mut color, 0);
    rgb565(c1, &mut color, 4);
    if alwaysFour || c0 > c1 {
        mix(&mut color, 0, 4, 2, 1, 3, 8);
        mix(&mut color, 0, 4, 1, 2, 3, 12);
    } else {
        mix(&mut color, 0, 4, 1, 1, 2, 8);
        color[12] = 0; color[13] = 0; color[14] = 0; color[15] = 0;
    }
    for i in 0..16 {
        let code = ((bits >> (2 * i)) & 3) as usize;
        let s = code * 4;
        let d = i * 4;
        px[d..d + 4].copy_from_slice(&color[s..s + 4]);
    }
}

fn decodeDxt5(src: &[u8], at: usize, px: &mut [u8]) {
    let a0 = src[at];
    let a1 = src[at + 1];
    decodeDxt1(src, at + 8, px, true);
    for i in 0..16 { px[i * 4 + 3] = alpha(a0, a1, alphaCode(src, at + 2, i)); }
}

fn rgb565(c: u16, o: &mut [u8], at: usize) {
    let r = ((c >> 11) & 31) as u16;
    let g = ((c >> 5) & 63) as u16;
    let b = (c & 31) as u16;
    o[at] = ((r << 3) | (r >> 2)) as u8;
    o[at + 1] = ((g << 2) | (g >> 4)) as u8;
    o[at + 2] = ((b << 3) | (b >> 2)) as u8;
    o[at + 3] = 255;
}

fn mix(c: &mut [u8], a: usize, b: usize, na: i32, nb: i32, d: i32, at: usize) {
    c[at] = ((na * c[a] as i32 + nb * c[b] as i32) / d) as u8;
    c[at + 1] = ((na * c[a + 1] as i32 + nb * c[b + 1] as i32) / d) as u8;
    c[at + 2] = ((na * c[a + 2] as i32 + nb * c[b + 2] as i32) / d) as u8;
    c[at + 3] = 255;
}

fn alphaCode(b: &[u8], at: usize, pixel: usize) -> i32 {
    let bit = pixel * 3;
    let mut v = 0i32;
    for k in 0..3 {
        let pos = bit + k;
        v |= (((b[at + (pos >> 3)] >> (pos & 7)) & 1) as i32) << k;
    }
    v
}

fn alpha(a0: u8, a1: u8, code: i32) -> u8 {
    if code == 0 { return a0; }
    if code == 1 { return a1; }
    if a0 > a1 { return (((8 - code) * a0 as i32 + (code - 1) * a1 as i32) / 7) as u8; }
    if code == 6 { return 0; }
    if code == 7 { return 255; }
    (((6 - code) * a0 as i32 + (code - 1) * a1 as i32) / 5) as u8
}

fn inflate(payload: &[u8], size: i32, error: &str) -> io::Result<Vec<u8>> {
    if size < 0 || payload.len() > i32::MAX as usize { return Err(Error::new(ErrorKind::InvalidData, error.to_string())); }
    let mut c = Cursor::new(payload.to_vec());
    let got = c.decompressZlib(payload.len() as i32, size, false).map_err(|_| Error::new(ErrorKind::InvalidData, error.to_string()))?;
    if got.len() != size as usize { return Err(Error::new(ErrorKind::InvalidData, error.to_string())); }
    Ok(got)
}

fn u32At(d: &[u8], o: usize, error: &str) -> io::Result<u32> {
    let Some(end) = o.checked_add(4) else { return Err(Error::new(ErrorKind::InvalidData, error.to_string())); };
    if end > d.len() { return Err(Error::new(ErrorKind::InvalidData, error.to_string())); }
    Ok(u32::from_le_bytes(d[o..end].try_into().unwrap()))
}

fn u64At(d: &[u8], o: usize) -> io::Result<u64> {
    let lo = u32At(d, o, "Binary_Pvrz: truncated")? as u64;
    let hi = u32At(d, o + 4, "Binary_Pvrz: truncated")? as u64;
    Ok(lo | (hi << 32))
}

// #endregion

// MOS V1 is 64px tiles. Palette bytes are B,G,R,A and alpha is forced to 255.
// MOSC V1 is a uint32 length and a zlib stream of a MOS.
// MOS V2 names pages MOS0000.pvrz. filesByPath is filled only by process, so the page scan walks files.
// https://gibberlings3.github.io/iesdp/file_formats/ie_formats/mos_v1.htm

// #region Binary_Mos

pub struct Binary_Mos {
    pub Width: i32,
    pub Height: i32,
    pub Rgba: Vec<u8>,
    spans: Vec<std::ops::Range<usize>>,
    me: Weak<Binary_Mos>,
}

impl Binary_Mos {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(arcInfo(Self::read(&data, s).await?, |m| &mut m.me))
        })
    }

    pub async fn read(data: &[u8], archive: &dyn Archive) -> io::Result<Self> {
        let inflated = if data.len() >= 4 && &data[..4] == b"MOSC" { Some(inflateMosc(data)?) } else { None };
        let data = inflated.as_deref().unwrap_or(data);
        if data.len() < 8 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: MOS")); }
        if &data[..8] == b"MOS V1  " { return Self::fromV1(data); }
        if &data[..8] == b"MOS V2  " { return Self::fromV2(data, archive).await; }
        Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: MOS"))
    }

    pub fn create<T>(&self, _platform: &str, func: impl FnOnce(Box<dyn Any>) -> T) -> io::Result<T> {
        Ok(func(Box::new(TextureAsBytes { bytes: self.Rgba.clone(), format: Arc::new((TextureFormat::RGBA32, TexturePixel::Unknown)) as AnyArc, spans: self.spans.clone() })))
    }

    pub fn fromV1(data: &[u8]) -> io::Result<Self> {
        if data.len() < 24 || &data[..8] != b"MOS V1  " { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: MOS")); }
        let width = u16At(data, 8)? as i32;
        let height = u16At(data, 10)? as i32;
        let cols = u16At(data, 12)? as i32;
        let rows = u16At(data, 14)? as i32;
        let block = u32At(data, 16, "Binary_Mos: truncated")?;
        let palette = u32At(data, 20, "Binary_Mos: truncated")? as i64;
        if block != 64 || palette < 24 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: block")); }
        if width <= 0 || height <= 0 || cols <= 0 || rows <= 0 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: size")); }
        if (cols as i64 - 1) * 64 >= width as i64 || cols as i64 * 64 < width as i64 || (rows as i64 - 1) * 64 >= height as i64 || rows as i64 * 64 < height as i64 {
            return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: block"));
        }
        let countL = cols as i64 * rows as i64;
        if countL > i32::MAX as i64 || width as i64 * height as i64 * 4 > i32::MAX as i64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: truncated")); }
        let count = countL as i32;
        let lookup = palette + count as i64 * 1024;
        let pixels = lookup + count as i64 * 4;
        mosNeed(data, palette, count as i64 * 1024)?;
        mosNeed(data, lookup, count as i64 * 4)?;
        let mut rgba = vec![0u8; (width * height * 4) as usize];
        for i in 0..count {
            let col = i % cols;
            let row = i / cols;
            let tw = if col == cols - 1 { width - col * 64 } else { 64 };
            let th = if row == rows - 1 { height - row * 64 } else { 64 };
            if tw <= 0 || th <= 0 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: block")); }
            let palAt = (palette + i as i64 * 1024) as usize;
            let src = pixels + u32At(data, (lookup + i as i64 * 4) as usize, "Binary_Mos: truncated")? as i64;
            mosNeed(data, src, tw as i64 * th as i64)?;
            let srcAt = src as usize;
            for y in 0..th {
                for x in 0..tw {
                    let p = data[srcAt + (y * tw + x) as usize] as usize;
                    let o = palAt + p * 4;
                    let d = (((row * 64 + y) * width + (col * 64 + x)) * 4) as usize;
                    rgba[d] = data[o + 2];
                    rgba[d + 1] = data[o + 1];
                    rgba[d + 2] = data[o];
                    rgba[d + 3] = 255;
                }
            }
        }
        Ok(Self { Width: width, Height: height, spans: vec![0..rgba.len()], Rgba: rgba, me: Weak::new() })
    }

    pub fn compose(width: i32, height: i32, blocks: &[(i32, i32, i32, i32, i32, i32, i32)], pages: &HashMap<i32, Binary_Pvrz>) -> io::Result<Self> {
        if width <= 0 || height <= 0 || width as i64 * height as i64 * 4 > i32::MAX as i64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: size")); }
        let mut rgba = vec![0u8; (width * height * 4) as usize];
        for b in blocks {
            let Some(page) = pages.get(&b.0) else { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Mos: MOS{:04}.pvrz", b.0))); };
            Binary_Pvrz::blit(page, b.1, b.2, b.3, b.4, &mut rgba, b.5, b.6, width, height)?;
        }
        Ok(Self { Width: width, Height: height, spans: vec![0..rgba.len()], Rgba: rgba, me: Weak::new() })
    }

    async fn fromV2(data: &[u8], archive: &dyn Archive) -> io::Result<Self> {
        if data.len() < 24 || &data[..8] != b"MOS V2  " { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: MOS")); }
        let width = fitI32(u32At(data, 8, "Binary_Mos: truncated")?, "Binary_Mos: size")?;
        let height = fitI32(u32At(data, 12, "Binary_Mos: truncated")?, "Binary_Mos: size")?;
        let count = u32At(data, 16, "Binary_Mos: truncated")?;
        let offset = u32At(data, 20, "Binary_Mos: truncated")?;
        if width <= 0 || height <= 0 || offset < 24 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: size")); }
        mosNeed(data, offset as i64, count as i64 * 28)?;
        let mut blocks = Vec::with_capacity(count as usize);
        let mut pages = HashMap::new();
        for i in 0..count {
            let o = offset as usize + i as usize * 28;
            let page = u32At(data, o, "Binary_Mos: truncated")?;
            if page >= 100000 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: block")); }
            let page = page as i32;
            let block = (
                page,
                fitI32(u32At(data, o + 4, "Binary_Mos: truncated")?, "Binary_Mos: block")?,
                fitI32(u32At(data, o + 8, "Binary_Mos: truncated")?, "Binary_Mos: block")?,
                fitI32(u32At(data, o + 12, "Binary_Mos: truncated")?, "Binary_Mos: block")?,
                fitI32(u32At(data, o + 16, "Binary_Mos: truncated")?, "Binary_Mos: block")?,
                fitI32(u32At(data, o + 20, "Binary_Mos: truncated")?, "Binary_Mos: block")?,
                fitI32(u32At(data, o + 24, "Binary_Mos: truncated")?, "Binary_Mos: block")?,
            );
            if !pages.contains_key(&page) {
                let loaded = loadPage(archive, page).await?;
                pages.insert(page, loaded);
            }
            blocks.push(block);
        }
        Self::compose(width, height, &blocks, &pages)
    }
}

impl ITexture for Binary_Mos {
    fn width(&self) -> i32 { self.Width }
    fn height(&self) -> i32 { self.Height }
    fn depth(&self) -> i32 { 0 }
    fn mipMaps(&self) -> i32 { 1 }
    fn texFlags(&self) -> TextureFlags { TextureFlags::empty() }
    fn create(&self, platform: &str, func: &mut dyn FnMut(&dyn Any)) -> io::Result<()> { Self::create(self, platform, |x| func(&*x)) }
}

impl IHaveMetaInfo for Binary_Mos {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        textureNodes(file, thisTexture(&self.me), vec![
            metaLine("Format: RGBA32".into()),
            metaLine(format!("Width: {}", self.Width)),
            metaLine(format!("Height: {}", self.Height)),
            metaLine(format!("Mipmaps: {}", self.mipMaps())),
        ])
    }
}

async fn loadPage(archive: &dyn Archive, page: i32) -> io::Result<Binary_Pvrz> {
    let name = format!("MOS{page:04}.pvrz");
    let arc = archive.asBinaryArchive().ok_or_else(|| Error::new(ErrorKind::InvalidData, format!("Binary_Mos: {name}")))?;
    let tail = format!("/{name}");
    let hit = {
        let files = arc.files().unwrap_or_default();
        files.into_iter().find(|f| {
            let p = f.path.replace('\\', "/");
            p.eq_ignore_ascii_case(&name) || (p.len() >= tail.len() && p[p.len() - tail.len()..].eq_ignore_ascii_case(&tail))
        }).ok_or_else(|| Error::new(ErrorKind::InvalidData, format!("Binary_Mos: {name}")))?
    };
    let none = Tag::None;
    let mut stream = arc.readData(&hit, &none).await?.ok_or_else(|| Error::new(ErrorKind::InvalidData, format!("Binary_Mos: {name}")))?;
    let mut bytes = Vec::new();
    stream.read_to_end(&mut bytes)?;
    Binary_Pvrz::read(&bytes)
}

fn inflateMosc(data: &[u8]) -> io::Result<Vec<u8>> {
    if data.len() < 12 || &data[..8] != b"MOSCV1  " { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: version")); }
    let size = u32At(data, 8, "Binary_Mos: truncated")?;
    if size > i32::MAX as u32 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: zlib")); }
    inflate(&data[12..], size as i32, "Binary_Mos: zlib")
}

fn mosNeed(data: &[u8], at: i64, n: i64) -> io::Result<()> {
    if n == 0 { return Ok(()); }
    if at < 0 || n < 0 || at + n > data.len() as i64 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: truncated")); }
    Ok(())
}

fn u16At(d: &[u8], o: usize) -> io::Result<u16> {
    if o + 2 > d.len() { return Err(Error::new(ErrorKind::InvalidData, "Binary_Mos: truncated")); }
    Ok(u16::from_le_bytes([d[o], d[o + 1]]))
}

fn fitI32(v: u32, error: &str) -> io::Result<i32> {
    if v > i32::MAX as u32 { return Err(Error::new(ErrorKind::InvalidData, error.to_string())); }
    Ok(v as i32)
}

// #endregion

#[cfg(test)]
mod bamTests {
    use super::*;
    use openx_gfx::gfx::{GfxSpriteImage, ITexture};
    use std::io::Cursor;

    fn putU16(b: &mut Vec<u8>, v: u16) { b.extend_from_slice(&v.to_le_bytes()); }
    fn putU32(b: &mut Vec<u8>, v: u32) { b.extend_from_slice(&v.to_le_bytes()); }

    // 2 frames, 2x2, one cycle. Palette index 0 stores alpha 4 and must come out 0.
    fn sampleBam() -> Vec<u8> {
        let mut pal = vec![0u8; 1024];
        pal[0..4].copy_from_slice(&[9, 8, 7, 4]);
        pal[4..8].copy_from_slice(&[0, 0, 255, 0]);
        let mut b = Vec::new();
        b.extend_from_slice(b"BAM V1  ");
        putU16(&mut b, 2);
        b.push(1);
        b.push(0);
        putU32(&mut b, 24);
        putU32(&mut b, 52);
        putU32(&mut b, 1076);
        putU16(&mut b, 2); putU16(&mut b, 2); putU16(&mut b, 0); putU16(&mut b, 0); putU32(&mut b, 1080 | 0x80000000);
        putU16(&mut b, 2); putU16(&mut b, 2); putU16(&mut b, 1); putU16(&mut b, 1); putU32(&mut b, 1084 | 0x80000000);
        putU16(&mut b, 2); putU16(&mut b, 0);
        b.extend_from_slice(&pal);
        putU16(&mut b, 0); putU16(&mut b, 1);
        b.extend_from_slice(&[0, 1, 1, 1, 1, 1, 1, 0]);
        b
    }

    fn rgbaOf(sheet: &GfxSpriteSheet) -> Vec<u8> {
        let mut rgba = Vec::new();
        sheet.texture.create("", &mut |any| {
            if let Some(img) = any.downcast_ref::<GfxSpriteImage>() { rgba = img.rgba.clone(); }
        }).unwrap();
        rgba
    }

    #[test]
    fn uncompressedBamToSheet() {
        let mut cursor = Cursor::new(sampleBam());
        let bam = Binary_Bam::new(&mut cursor).unwrap();
        let sheet = bam.toSheet();
        assert_eq!(sheet.frames.len(), 2);
        assert_eq!(sheet.frames[0].duration, 0.1f32);
        assert_eq!(sheet.anims.len(), 1);
        assert_eq!(sheet.anims[0].frames, vec![0, 1]);
        let rgba = rgbaOf(sheet);
        assert_eq!(rgba[3], 0);
        assert_eq!(&rgba[0..4], &[7, 8, 9, 0]);
        assert_eq!(rgba[7], 255);
        assert_eq!(bam.maxId(), 2);
        assert_eq!(bam.selectNames, vec!["0 (2)".to_string(), "Sheet".to_string()]);
        assert!(!bam.hasFrames());
        assert_eq!(bam.cycle(), Some(1));
        assert_eq!(bam.width(), 4);
        assert_eq!(bam.height(), 2);
        bam.select(0);
        assert!(bam.hasFrames());
        assert_eq!(bam.width(), 4);
        assert_eq!(bam.height(), 4);
    }

    #[test]
    fn rleBamToSheet() {
        let mut raw = sampleBam();
        let off = u32::from_le_bytes(raw[32..36].try_into().unwrap());
        assert_eq!(off, 1080 | 0x80000000);
        raw[35] = 0; // bit 31 of frame 0's data offset. color 0, bytes 0,1,1,1 are two zeros then two ones
        let mut cursor = Cursor::new(raw);
        let bam = Binary_Bam::new(&mut cursor).unwrap();
        let rgba = rgbaOf(bam.toSheet());
        assert_eq!(&rgba[0..8], &[7, 8, 9, 0, 7, 8, 9, 0]);
        assert_eq!(&rgba[16..24], &[255, 0, 0, 255, 255, 0, 0, 255]);
    }

    fn zlibStore(data: &[u8]) -> Vec<u8> {
        let mut o = Vec::new();
        o.extend_from_slice(&[0x78, 0x01, 0x01]);
        let n = data.len() as u16;
        o.extend_from_slice(&n.to_le_bytes());
        o.extend_from_slice(&(!n).to_le_bytes());
        o.extend_from_slice(data);
        let (mut a, mut b) = (1u32, 0u32);
        for &byte in data {
            a = (a + byte as u32) % 65521;
            b = (b + a) % 65521;
        }
        o.extend_from_slice(&((b << 16) | a).to_be_bytes());
        o
    }

    #[test]
    fn bamcWrapsV1() {
        let inner = sampleBam();
        let mut wrapped = b"BAMCV1  ".to_vec();
        wrapped.extend_from_slice(&(inner.len() as u32).to_le_bytes());
        wrapped.extend_from_slice(&zlibStore(&inner));
        let mut cursor = Cursor::new(wrapped);
        let bam = Binary_Bam::new(&mut cursor).unwrap();
        assert_eq!(bam.frames, 2);
        let rgba = rgbaOf(bam.toSheet());
        assert_eq!(&rgba[0..4], &[7, 8, 9, 0]);
    }

    #[test]
    fn bamV2EmptyFrame() {
        let mut b = b"BAM V2  ".to_vec();
        putU32(&mut b, 1);
        putU32(&mut b, 1);
        putU32(&mut b, 0);
        putU32(&mut b, 32);
        putU32(&mut b, 44);
        putU32(&mut b, 48);
        putU16(&mut b, 2); putU16(&mut b, 2); putU16(&mut b, 0); putU16(&mut b, 0); putU16(&mut b, 0); putU16(&mut b, 0);
        putU16(&mut b, 1); putU16(&mut b, 0);
        let empty = <dyn Archive>::empty();
        let bam = gamex::binary::getResult(Binary_Bam::read(&b, empty.as_ref())).unwrap();
        assert_eq!(bam.frames, 1);
        assert_eq!(bam.toSheet().anims[0].frames, vec![0]);
        assert_eq!(rgbaOf(bam.toSheet()), vec![0u8; 16]);
    }
}

#[cfg(test)]
mod pvrzMosTests {
    use super::*;
    use gamex_bioware::formats::infinity::binary::Binary_Key;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::{createFileSystem, FamilyGame, SystemPath};
    use std::io::Read;

    fn putU16(b: &mut Vec<u8>, v: u16) { b.extend_from_slice(&v.to_le_bytes()); }
    fn putU32(b: &mut Vec<u8>, v: u32) { b.extend_from_slice(&v.to_le_bytes()); }

    fn whitePvr() -> Vec<u8> {
        let mut b = vec![0u8; 60];
        b[..4].copy_from_slice(&0x03525650u32.to_le_bytes());
        b[8..16].copy_from_slice(&7u64.to_le_bytes());
        b[24..28].copy_from_slice(&4u32.to_le_bytes());
        b[28..32].copy_from_slice(&4u32.to_le_bytes());
        b[32..36].copy_from_slice(&1u32.to_le_bytes());
        b[36..40].copy_from_slice(&1u32.to_le_bytes());
        b[40..44].copy_from_slice(&1u32.to_le_bytes());
        b[44..48].copy_from_slice(&1u32.to_le_bytes());
        b[52..60].copy_from_slice(&[0xFF, 0xFF, 0, 0, 0, 0, 0, 0]);
        b
    }

    fn wrapSize(size: u32, zlib: &[u8]) -> Vec<u8> {
        let mut b = size.to_le_bytes().to_vec();
        b.extend_from_slice(zlib);
        b
    }

    fn edgeMos() -> Vec<u8> {
        let mut b = Vec::new();
        b.extend_from_slice(b"MOS V1  ");
        putU16(&mut b, 65);
        putU16(&mut b, 1);
        putU16(&mut b, 2);
        putU16(&mut b, 1);
        putU32(&mut b, 64);
        putU32(&mut b, 24);
        b.extend_from_slice(&[0u8; 1024]);
        let mut pal = vec![0u8; 1024];
        pal[4..8].copy_from_slice(&[0, 0, 255, 0]);
        b.extend_from_slice(&pal);
        putU32(&mut b, 0);
        putU32(&mut b, 64);
        b.extend_from_slice(&[0u8; 64]);
        b.push(1);
        b
    }

    fn twoBlockPage() -> Binary_Pvrz {
        let mut b = whitePvr();
        b[28..32].copy_from_slice(&8u32.to_le_bytes());
        b.extend_from_slice(&[0u8; 8]);
        Binary_Pvrz::read(&b).unwrap()
    }

    fn assertErr(result: io::Result<impl Sized>, text: &str) {
        match result {
            Err(err) => assert!(err.to_string().contains(text), "{err}"),
            Ok(_) => panic!("expected {text}"),
        }
    }

    #[test]
    fn pvrzAndMos() {
        let raw = whitePvr();
        let tex = Binary_Pvrz::read(&raw).unwrap();
        assert_eq!(tex.Width, 4);
        assert_eq!(tex.Height, 4);
        assert_eq!(tex.Format.0, TextureFormat::DXT1);
        assert_eq!(tex.Format.1, TexturePixel::Unknown);
        assert_eq!(tex.Bytes, vec![0xFF, 0xFF, 0, 0, 0, 0, 0, 0]);
        assert_eq!(tex.mipMaps(), 1);
        let zlib = [0x78, 0x9c, 0x0b, 0x08, 0x0b, 0x62, 0x66, 0x60, 0x60, 0x60, 0x60, 0x07, 0x11, 0x48, 0x80, 0x05, 0x8a, 0x19, 0xd1, 0x30, 0x08, 0xfc, 0xff, 0x0f, 0x61, 0x00, 0x00, 0x4b, 0xd2, 0x03, 0x0d];
        let wrapped = wrapSize(raw.len() as u32, &zlib);
        let tex = Binary_Pvrz::read(&wrapped).unwrap();
        assert_eq!(tex.Bytes, raw[52..].to_vec());
        let mut signed = raw.clone();
        signed[16] = 1;
        let tex = Binary_Pvrz::read(&signed).unwrap();
        assert_eq!(tex.Format.1, TexturePixel::Signed);
        let mut bad = raw.clone();
        bad[8] = 6;
        assertErr(Binary_Pvrz::read(&bad), "format 6");
        assertErr(Binary_Pvrz::read(&wrapSize(59, &zlib)), "zlib");

        let mos = Binary_Mos::fromV1(&edgeMos()).unwrap();
        assert_eq!(mos.Width, 65);
        assert_eq!(mos.Height, 1);
        assert_eq!(&mos.Rgba[0..4], &[0, 0, 0, 255]);
        assert_eq!(&mos.Rgba[256..260], &[255, 0, 0, 255]);
        let moscZlib = [0x78, 0x9c, 0xf3, 0xf5, 0x0f, 0x56, 0x08, 0x33, 0x54, 0x50, 0x70, 0x64, 0x60, 0x64, 0x60, 0x62, 0x60, 0x64, 0x70, 0x60, 0x60, 0x60, 0x90, 0x60, 0x18, 0x05, 0xa3, 0x60, 0x14, 0x8c, 0x82, 0xff, 0x03, 0xed, 0x80, 0x51, 0x30, 0x0a, 0x46, 0x01, 0xc3, 0xc0, 0x00, 0x50, 0x5b, 0x80, 0x52, 0xc0, 0x08, 0x00, 0xd2, 0x00, 0x03, 0xb4];
        let body = edgeMos();
        let mut mosc = b"MOSCV1  ".to_vec();
        mosc.extend_from_slice(&(body.len() as u32).to_le_bytes());
        mosc.extend_from_slice(&moscZlib);
        let empty = <dyn Archive>::empty();
        let pic = getResult(Binary_Mos::read(&mosc, empty.as_ref())).unwrap();
        assert_eq!(pic.Rgba, mos.Rgba);

        let page = twoBlockPage();
        let mut pages = HashMap::new();
        pages.insert(0, page);
        let black = Binary_Mos::compose(4, 4, &[(0, 4, 0, 4, 4, 0, 0)], &pages).unwrap();
        assert!(black.Rgba.chunks(4).all(|p| p == [0, 0, 0, 255]));
        let sub = Binary_Mos::compose(2, 2, &[(0, 1, 1, 2, 2, 0, 0)], &pages).unwrap();
        assert!(sub.Rgba.chunks(4).all(|p| p == [255, 255, 255, 255]));
        assertErr(Binary_Mos::compose(4, 4, &[(7, 0, 0, 1, 1, 0, 0)], &HashMap::new()), "MOS0007.pvrz");
        let page = pages.get(&0).unwrap();
        let mut dest = vec![0u8; 16];
        assertErr(Binary_Pvrz::blit(page, 1, 1, 4, 4, &mut dest, 0, 0, 4, 4), "block");

        let mut dxt5 = whitePvr();
        dxt5[8] = 11;
        dxt5.truncate(52);
        dxt5.extend_from_slice(&[0xFF, 0xFF, 0, 0, 0, 0, 0, 0, 0xFF, 0xFF, 0, 0, 0, 0, 0, 0]);
        let page = Binary_Pvrz::read(&dxt5).unwrap();
        assert_eq!(page.Format.0, TextureFormat::DXT5);
        let mut pages = HashMap::new();
        pages.insert(0, page);
        let white = Binary_Mos::compose(4, 4, &[(0, 0, 0, 4, 4, 0, 0)], &pages).unwrap();
        assert!(white.Rgba.chunks(4).all(|p| p == [255, 255, 255, 255]));
    }

    fn endsName(path: &str, name: &str) -> bool {
        let p = path.replace('\\', "/");
        let tail = format!("/{name}");
        p.eq_ignore_ascii_case(name) || (p.len() >= tail.len() && p[p.len() - tail.len()..].eq_ignore_ascii_case(&tail))
    }

    #[test]
    fn retailBgee() {
        let path = std::path::PathBuf::from(r"G:\SteamLibrary\steamapps\common\Baldur's Gate Enhanced Edition\chitin.key");
        if !path.is_file() { return; }
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some(path.to_str().unwrap()), Tag::None);
        let binary = Binary_Key::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut file = std::fs::File::open(&path).unwrap();
        getResult(binary.read(&arc, Some(&mut file), &Tag::None)).unwrap();
        arc.useReader.store(false, std::sync::atomic::Ordering::Relaxed);
        let files = arc.files().unwrap_or_default();
        let mut open = |name: &str| {
            let src = files.iter().find(|f| endsName(&f.path, name)).unwrap_or_else(|| panic!("missing {name} ({} files)", files.len()));
            let mut out = getResult(binary.readData(&arc, Some(&mut file), src, &Tag::None)).unwrap().unwrap();
            let mut bytes = Vec::new();
            out.read_to_end(&mut bytes).unwrap();
            bytes
        };
        let pvrz = Binary_Pvrz::read(&open("A020000.pvrz")).unwrap();
        assert_eq!((pvrz.Width, pvrz.Height), (1024, 1024));
        assert_eq!(pvrz.Format.0, TextureFormat::DXT1);
        assert_eq!(pvrz.Format.1, TexturePixel::Unknown);
        assert_eq!(pvrz.Bytes.len(), 524288);
        let area = Binary_Mos::fromV1(&open("AR0200.mos")).unwrap();
        assert_eq!((area.Width, area.Height), (690, 500));
        assert_eq!(area.Rgba.len(), 690 * 500 * 4);
        let colored = area.Rgba.chunks(4).filter(|p| p[0] != 0 || p[1] != 0 || p[2] != 0).count();
        assert!(colored > 50_000, "{colored}");
        let barBytes = open("BGDECBAR.mos");
        let bar = getResult(Binary_Mos::read(&barBytes, arc.as_ref())).unwrap();
        assert_eq!((bar.Width, bar.Height), (864, 58));
        assert_eq!(bar.Rgba.len(), 864 * 58 * 4);
        let gui = getResult(Binary_Mos::read(&open("GMPNCGE1.mos"), arc.as_ref())).unwrap();
        assert!(gui.Width > 0 && gui.Height > 0);
        assert_eq!(gui.Rgba.len(), (gui.Width * gui.Height * 4) as usize);
    }
}
