// Descent
// PORT-SOURCE: Families/GameX.Embracer/Formats/Binary.Volition.cs
// PORT-STATUS: partial
//
// Ported: Binary_Descent (DHF, HOG2, PPIG, default PIG) and Binary_Mvl.
// C# bugs kept: last bitmap FileSize is the previous delta; HOG2 path uses
// FixedAString length 13; MAGIC_HOG2 is 0x00474f48.
// Not ported: Binary_Abc, Binary_Hpl, Binary_Bmp, Binary_Rdl.
// OpenX FixedAString is not in the Rust poly port; this file uses the same
// ASCII + TrimEnd NUL rule.

use std::any::Any;
use std::io::{Cursor, Error, ErrorKind, Read, Seek, SeekFrom, Write};
use std::sync::{Arc, LazyLock};
use bytemuck::{Pod, Zeroable};
use gamex::binary::{ArcBinary, Archive, BinaryArchive, Stream, Task};
use gamex::meta::{fileName, FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};
use gamex_uncore::formats::binary::{WavData, WavFmt, WavHeader};
use openx_poly::log::Log;
use openx_poly::prelude::{BinaryReaderExt, IStruct};
use openx_vfx::vfx::VfsRead;

/// C# `UnsafeX.FixedAString`: `length` ASCII bytes, trailing NULs removed. Bytes above 127 are `?`.
fn fixedAString(data: &[u8], length: usize) -> String {
    data[..length.min(data.len())].iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect::<String>().trim_end_matches('\0').to_string()
}

fn fromResult<'a>(value: std::io::Result<Tag>) -> Task<'a, Tag> { Box::pin(std::future::ready(value)) }

// #region Binary_Descent

/// C# `PIG_Flags`.
#[allow(non_upper_case_globals)]
pub mod PIG_Flags {
    pub const TRANSPARENT: u8 = 1;
    pub const SUPER_TRANSPARENT: u8 = 2;
    pub const NO_LIGHTING: u8 = 4;
    pub const RLE: u8 = 8;
    pub const MASK: u8 = 1 | 2 | 4 | 8;
    pub const PAGED_OUT: u8 = 16;
    pub const RLEBIG: u8 = 32;
}

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
pub struct PIG_Bitmap {
    pub Path: [u8; 8],
    pub Frame: u8,
    pub Width: u8,
    pub Height: u8,
    pub Flags: u8,
    pub AvgColor: u8,
    pub Offset: i32,
}
impl IStruct for PIG_Bitmap { const Struct: (&'static str, usize) = ("<13s5bi", std::mem::size_of::<PIG_Bitmap>()); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
pub struct PIG_Bitmap2 {
    pub Path: [u8; 8],
    pub Frame: u8,
    pub Width: u8,
    pub Height: u8,
    pub WHExtra: u8,
    pub Flags: u8,
    pub AvgColor: u8,
    pub Offset: i32,
}
impl IStruct for PIG_Bitmap2 { const Struct: (&'static str, usize) = ("<8s6bi", std::mem::size_of::<PIG_Bitmap2>()); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
pub struct PIG_Sound {
    pub Path: [u8; 8],
    pub Length: i32,
    pub DataLength: i32,
    pub Offset: i32,
}
impl IStruct for PIG_Sound { const Struct: (&'static str, usize) = ("<8s3i", std::mem::size_of::<PIG_Sound>()); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct DHF_Record {
    Path: [u8; 13],
    FileSize: i32,
}
impl IStruct for DHF_Record { const Struct: (&'static str, usize) = ("<13si", std::mem::size_of::<DHF_Record>()); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct HOG2_Header {
    NumFiles: i32,
    Offset: i32,
    Padding: [u8; 56],
}
impl IStruct for HOG2_Header { const Struct: (&'static str, usize) = ("<13s2i56x", std::mem::size_of::<HOG2_Header>()); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct HOG2_Record {
    Path: [u8; 36],
    Unknown: i32,
    FileSize: i32,
    Timestamp: i32,
}
impl IStruct for HOG2_Record { const Struct: (&'static str, usize) = ("<36s3i", std::mem::size_of::<HOG2_Record>()); }

pub struct Binary_Descent;

impl Binary_Descent {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Descent));
        CURRENT.clone()
    }

    // https://github.com/arbruijn/DesDump/blob/master/DesDump/ClassicLoader.cs
    // https://web.archive.org/web/20020213004051/http://descent-3.com/ddn/specs/hog/
    fn loadPig(r: &mut dyn VfsRead, files: &mut Vec<FileSource>, d2: bool, magic: u32, _gameId: &str) -> std::io::Result<()> {
        if d2 { r.skip(4)?; } // descent 2 pig, skip version
        else if magic >= 65536 { r.seek(SeekFrom::Start(magic as u64))?; } // descent reg 1.4+ pig, first int is offset
        else { r.seek(SeekFrom::Start(0))?; } // descent 1 sw / pre 1.4 pig: first int is count
        let numBitmaps = r.readInt32()?;
        let numSounds = if d2 { 0 } else { r.readInt32()? };
        let bitmapHdrSize = if d2 { std::mem::size_of::<PIG_Bitmap2>() } else { std::mem::size_of::<PIG_Bitmap>() };
        let dataOffset = (r.tell()? as i32) + numBitmaps * bitmapHdrSize as i32 + numSounds * std::mem::size_of::<PIG_Sound>() as i32;

        let mut last: Option<usize> = None;
        let mut fileSize = 0i64;
        if d2 {
            let count = if numBitmaps > 0 { numBitmaps as usize } else { 0 };
            for s in r.readSArray::<PIG_Bitmap2>(count, 0)? {
                let frame = s.Frame;
                let path = s.Path;
                let flags = s.Flags;
                let width = s.Width;
                let height = s.Height;
                let whExtra = s.WHExtra;
                let offset = s.Offset;
                files.push(FileSource {
                    path: format!("bmps/{}{}.bmp", fixedAString(&path, 8), if (frame & 64) != 0 { format!(".{}", frame as i32 & 63) } else { String::new() }),
                    offset: (offset + dataOffset) as i64,
                    tag: Tag::Any(Arc::new((flags, width as i16 + (((whExtra & 0x0f) as i16) << 8), height as i16 + (((whExtra & 0xf0) as i16) << 4)))),
                    ..Default::default()
                });
                let n = files.len() - 1;
                if let Some(l) = last { fileSize = files[n].offset - files[l].offset; files[l].fileSize = fileSize; }
                last = Some(n);
            }
        } else {
            let count = if numBitmaps > 0 { numBitmaps as usize } else { 0 };
            for s in r.readSArray::<PIG_Bitmap>(count, 0)? {
                let frame = s.Frame;
                let path = s.Path;
                let flags = s.Flags;
                let width = s.Width;
                let height = s.Height;
                let offset = s.Offset;
                files.push(FileSource {
                    path: format!("bmps/{}{}.bmp", fixedAString(&path, 8), if (frame & 64) != 0 { format!(".{}", frame as i32 & 63) } else { String::new() }),
                    offset: (offset + dataOffset) as i64,
                    tag: Tag::Any(Arc::new((flags, width as i16, height as i16))),
                    ..Default::default()
                });
                let n = files.len() - 1;
                if let Some(l) = last { fileSize = files[n].offset - files[l].offset; files[l].fileSize = fileSize; }
                last = Some(n);
            }
        }
        // Width + ((b.Frame & 128) != 0 ? 256 : 0);
        files[last.expect("NullReferenceException")].fileSize = fileSize;
        if numSounds > 0 {
            let count = numSounds as usize;
            for s in r.readSArray::<PIG_Sound>(count, 0)? {
                let path = s.Path;
                let offset = s.Offset;
                let dataLength = s.DataLength;
                files.push(FileSource {
                    path: format!("snds/{}.wav", fixedAString(&path, 8)),
                    offset: (offset + dataOffset) as i64,
                    fileSize: dataLength as i64,
                    tag: Tag::Any(Arc::new(s)),
                    ..Default::default()
                });
            }
        }
        Ok(())
    }
}

impl ArcBinary for Binary_Descent {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            const MAGIC_PPIG: u32 = 0x47495050;
            //const MAGIC_DPOG: u32 = 0x474f5044;
            const MAGIC_DHF: u32 = 0x00464844;
            const MAGIC_HOG2: u32 = 0x00474f48;

            let mut magic = r.readUInt32()?;
            if (magic & 0x00ffffff) == MAGIC_DHF { magic = MAGIC_DHF; r.skip(-1)?; }

            // read files
            let mut files = Vec::new();
            match magic {
                MAGIC_PPIG => {
                    //case MAGIC_DPOG:
                    Self::loadPig(r, &mut files, true, magic, &source.base.game.id)?;
                    source.setFiles(Some(files.into_iter().map(Arc::new).collect()));
                    return Ok(());
                }
                MAGIC_DHF => {
                    while r.tell()? < r.length()? {
                        let record = r.readS::<DHF_Record>()?;
                        let path = record.Path;
                        let size = record.FileSize;
                        files.push(FileSource {
                            path: fixedAString(&path, 13),
                            offset: r.tell()? as i64,
                            fileSize: size as i64,
                            ..Default::default()
                        });
                        r.skip(size as i64)?;
                    }
                    source.setFiles(Some(files.into_iter().map(Arc::new).collect()));
                    return Ok(());
                }
                MAGIC_HOG2 => {
                    let header = r.readS::<HOG2_Header>()?;
                    let mut offset = header.Offset;
                    let numFiles = header.NumFiles;
                    for _ in 0..numFiles {
                        let record = r.readS::<HOG2_Record>()?;
                        let path = record.Path;
                        let size = record.FileSize;
                        files.push(FileSource {
                            path: fixedAString(&path, 13),
                            offset: offset as i64,
                            fileSize: size as i64,
                            ..Default::default()
                        });
                        offset += size;
                    }
                    source.setFiles(Some(files.into_iter().map(Arc::new).collect()));
                    return Ok(());
                }
                _ => { // PIG
                    Self::loadPig(r, &mut files, false, magic, &source.base.game.id)?;
                    source.setFiles(Some(files.into_iter().map(Arc::new).collect()));
                    return Ok(());
                }
            }
            #[allow(unreachable_code)]
            Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC"))
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            r.seek(SeekFrom::Start(file.offset as u64))?;
            let bytes = r.readBytes(file.fileSize as usize)?;
            if !file.tag.isNone() {
                if let Some(t) = file.tag.asAny().and_then(|z| z.downcast_ref::<PIG_Sound>()) {
                    let length = t.Length;
                    let mut s = Cursor::new(Vec::new());
                    // write header
                    s.write_all(&(WavHeader::RIFF as u32).to_le_bytes())?;
                    s.write_all(&(std::mem::size_of::<WavFmt>() as i32 + std::mem::size_of::<WavData>() as i32 + length).to_le_bytes())?;
                    s.write_all(&(WavHeader::WAVE as u32).to_le_bytes())?;
                    s.write_all(&(WavFmt::FMT_ as u32).to_le_bytes())?;
                    s.write_all(&(std::mem::size_of::<WavHeader>() as i32 + std::mem::size_of::<u32>() as i32).to_le_bytes())?; // fmt size
                    s.write_all(&1u16.to_le_bytes())?; // pcm
                    s.write_all(&1u16.to_le_bytes())?; // mono
                    s.write_all(&11025u32.to_le_bytes())?; // sample rate
                    s.write_all(&11025u32.to_le_bytes())?; // byte rate
                    s.write_all(&1u16.to_le_bytes())?; // align
                    s.write_all(&8u16.to_le_bytes())?; // bits per sample
                    s.write_all(&(WavData::DATA as u32).to_le_bytes())?;
                    s.write_all(&length.to_le_bytes())?;
                    // write data
                    s.write_all(&bytes)?;
                    s.set_position(0);
                    return Ok(Some(Box::new(s) as Stream));
                }
            }
            Ok(Some(Box::new(Cursor::new(bytes)) as Stream))
        })
    }
}

// #endregion

// #region Binary_Mvl

// https://falloutmods.fandom.com/wiki/MVE_File_Format#Header
// https://wiki.multimedia.cx/index.php/Interplay_MVE

pub struct Binary_Mvl {
    #[allow(dead_code)]
    magic: u32,
}

impl Binary_Mvl {
    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, s: &'a dyn Archive) -> Task<'a, Tag> {
        let _ = (f, s);
        fromResult(Binary_Mvl::new(r).map(|s| Tag::Info(Arc::new(s))))
    }

    pub fn new(r: &mut Stream) -> std::io::Result<Self> {
        const MAGIC: u32 = 0x4c564d44;
        const SIGNATURE: &str = "Interplay MVE File\u{1a}\0";

        let magic = r.readUInt32()?;
        if magic != MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
        let count = r.readUInt32()?;
        r.seek(SeekFrom::Start(8 + (17 * count as u64)))?; // past sig+metadata.

        // check the header
        if r.readFAString(20)?.as_deref() != Some(SIGNATURE) { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }

        // skip the next 6 bytes
        r.skip(6)?;

        let mut chunkSize: i32;
        let mut chunkType: u16 = 0;
        let mut opcodeSize: i32;

        const INIT_AUDIO: u16 = 0x0000;
        const AUDIO_ONLY: u16 = 0x0001;
        const INIT_VIDEO: u16 = 0x0002;
        const VIDEO: u16 = 0x0003;
        const SHUTDOWN: u16 = 0x0004;
        const END: u16 = 0x0005;

        // iterate through the chunks in the file
        while chunkType != END {
            chunkSize = r.readUInt16()? as i32;
            chunkType = r.readUInt16()?;
            Log::info(&format!("\nchunk type {chunkType}, {chunkSize} bytes: "));
            match chunkType {
                INIT_AUDIO => Log::info("initialize audio"),
                AUDIO_ONLY => Log::info("audio only"),
                INIT_VIDEO => Log::info("initialize video"),
                VIDEO => Log::info("video (and audio)"),
                SHUTDOWN => Log::info("shutdown"),
                END => Log::info("end"),
                _ => Log::info(" *** unknown chunk type"),
            }
            Log::info("------------------------------------------------------\n");
            // iterate through the individual opcodes
            while chunkSize > 0 {
                opcodeSize = r.readUInt16()? as i32;
                let opcodeType = r.readByte()?;
                let opcodeVersion = r.readByte()?;
                chunkSize -= 4 - opcodeSize;
                Log::info(&format!("  opcode type {opcodeType}, version {opcodeVersion}, {opcodeSize} bytes: "));
                match opcodeType {
                    0x00 => Log::info("end of stream"),
                    0x01 => Log::info("end of chunk"),
                    0x02 => Log::info("create timer"),
                    0x03 => Log::info("initialize audio buffers"),
                    0x04 => Log::info("start/stop audio\n"),
                    0x05 => Log::info("initialize video buffers\n"),
                    0x06 | 0x0E | 0x10 | 0x12 | 0x13 | 0x14 | 0x15 => Log::info(&format!("unknown (but documented) opcode {opcodeType}")),
                    0x07 => Log::info("send buffer"),
                    0x08 => Log::info("audio frame"),
                    0x09 => Log::info("silence frame"),
                    0x0A => Log::info("initialize video mode"),
                    0x0B => Log::info("create gradient"),
                    0x0C => Log::info("set palette"),
                    0x0D => Log::info("set palette compressed"),
                    0x0F => Log::info("set decoding map"),
                    0x11 => Log::info("set video data"),
                    _ => Log::info(" *** unknown opcode type"),
                }
                // skip over the meat of the opcode
                r.skip(opcodeSize as i64)?;
            }
        }
        Ok(Self { magic })
    }
}

impl IHaveMetaInfo for Binary_Mvl {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let name = file.map(|f| fileName(&f.path).to_string()).unwrap_or_default();
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Text".into(), name, value: Tag::Any(Arc::new(())), ..Default::default() })), vec![], false),
            MetaInfo::new(Some("Binary_Mvl".into()), Tag::None, vec![], false),
        ]
    }
    fn asAny(&self) -> &dyn Any { self }
}

// #endregion
