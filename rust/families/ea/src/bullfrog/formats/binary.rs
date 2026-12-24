// PORT-SOURCE: Families/GameX.EA/Formats/Binary.Bullfrog.cs
// PORT-SHA: unstamped
// PORT-STATUS: partial
//
// Ported: Binary_Bullfrog, Binary_Populus, and Binary_Syndicate archive readers,
// plus Binary_SyndicateX.ToSheet and the sprite fields it reads.
// Binary_Bullfrog.Read leaves the creature, GUI, sound, and texture parsers commented
// out, so that reader stores an empty file list. ReadData slices Data, which Read never fills.
// Binary_Populus.Read lists P2 sprites from the sibling .TAB, P2 LAND blocks, and P3 SPR records.
// ParseSprite keeps C#'s `Length - 4 / sizeof(DAT_Sprite)`, which is Length.
// Binary_Syndicate does not override Read or ReadData, so those stay NotSupported.
// Binary_Fli and the Binary_SyndicateX kind constructors are not ported. Syndicate
// assetFactory still names those factories; each one returns NotSupported.
// Rnc.Read is not ported. Binary_Bullfrog.binary_RawFunc stops when the peek is RNC magic.
// P2 Database.getPalette is not ported, so the .raw palette callback cannot load DATA/MQAZ.
// C# and Python fill ToSheet fields when a tab, frame, anim, or palette file is opened.

use std::any::Any;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::{Arc, LazyLock, Mutex};

use gamex::binary::{ArcBinary, Archive, AssetFactory, BinaryArchive, Stream, Task};
use gamex::family::FamilyGame;
use gamex::meta::{extension, fileName, FileSource, Tag};
use gamex_uncore::formats::binary::{Binary_Iif, Binary_Pal, Binary_Raw, Binary_RawTag, Binary_Snd, FuncAsset};
use openx_gfx::gfx::{GfxSpriteImage, GfxSpriteSheet, ITexture};
use openx_vfx::vfx::VfsRead;

fn readU16(r: &mut dyn VfsRead) -> io::Result<u16> {
    let mut b = [0u8; 2];
    r.read_exact(&mut b)?;
    Ok(u16::from_le_bytes(b))
}

fn readU32(r: &mut dyn VfsRead) -> io::Result<u32> {
    let mut b = [0u8; 4];
    r.read_exact(&mut b)?;
    Ok(u32::from_le_bytes(b))
}

fn readU64(r: &mut dyn VfsRead) -> io::Result<u64> {
    let mut b = [0u8; 8];
    r.read_exact(&mut b)?;
    Ok(u64::from_le_bytes(b))
}

fn readI16(r: &mut dyn VfsRead) -> io::Result<i16> {
    let mut b = [0u8; 2];
    r.read_exact(&mut b)?;
    Ok(i16::from_le_bytes(b))
}

fn take(r: &mut dyn VfsRead, n: usize) -> io::Result<Vec<u8>> {
    let mut buf = vec![0u8; n];
    r.read_exact(&mut buf)?;
    Ok(buf)
}

fn streamLen(r: &mut dyn VfsRead) -> io::Result<u64> {
    let pos = r.stream_position()?;
    let end = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(end)
}

/// C# `UnsafeX.FixedAString`: ASCII, `?` above 0x7F, trailing NULs trimmed.
fn fixedAString(data: &[u8]) -> String {
    let end = data.iter().rposition(|&c| c != 0).map(|i| i + 1).unwrap_or(0);
    data[..end].iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect()
}

fn rawTag(width: i32, height: i32) -> Tag {
    Tag::Any(Arc::new(Binary_RawTag { palette: None, width, height }))
}

fn notPorted<'a>(name: &str) -> Task<'a, Tag> {
    let msg = format!("NotSupported: {name} is not ported");
    Box::pin(async move { Err(Error::new(ErrorKind::Unsupported, msg)) })
}

// #region Binary_Bullfrog

const TEXTURE_BLOCKSA: i32 = 544;
const TEXTURE_BLOCKSB: i32 = 544;
const RNC_MAGIC: u32 = 0x01434e52;
const CRE_SPRITE: usize = 16;
const SBK_HEADER: usize = 18;
const SBK_ENTRY: usize = 16;
const SBK_SAMPLE: usize = 32;

/// C# `Binary_Bullfrog.SBK_Header`.
#[allow(dead_code)]
struct SBK_Header {
    unknown1: [u8; 14],
    unknown2: u32,
}

/// C# `Binary_Bullfrog.SBK_Entry`.
#[allow(dead_code)]
#[derive(Clone, Copy)]
struct SBK_Entry {
    entryOffset: u32,
    bankOffset: u32,
    size: u32,
    unknown: u32,
}

/// C# `Binary_Bullfrog.SBK_Sample`.
#[allow(dead_code)]
struct SBK_Sample {
    path: [u8; 18],
    offset: u64,
    dataSize: u32,
    sfxid: u8,
    unknown: u8,
}

/// C# `Binary_Bullfrog.CRE_Sprite`.
#[allow(dead_code)]
struct CRE_Sprite {
    dataOffset: u32,
    sWidth: u8,
    sHeight: u8,
    frameWidth: u8,
    frameHeight: u8,
    rotable: u8,
    framesCount: u8,
    frameOffsW: u8,
    frameOffsH: u8,
    offsetX: i16,
    offsetY: i16,
}

pub struct Binary_Bullfrog {
    data: Mutex<Option<Vec<u8>>>,
}

impl Binary_Bullfrog {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Bullfrog { data: Mutex::new(None) }));
        CURRENT.clone()
    }

    pub fn assetFactory(_source: &FileSource, _game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        // C# returns default. The extension switch above it is commented out.
        (Tag::None, None)
    }

    #[allow(dead_code)]
    fn binary_RawFunc(s: &mut Binary_Raw, r: &mut Stream, f: &FileSource) -> io::Result<()> {
        let pos = r.stream_position()?;
        let magic = readU32(r.as_mut())?;
        r.seek(SeekFrom::Start(pos))?;
        if magic == RNC_MAGIC {
            return Err(Error::new(ErrorKind::Unsupported, "Rnc.Read is not ported"));
        }
        let mut body = Vec::new();
        r.read_to_end(&mut body)?;
        s.body = Some(body);
        if f.tag.isNone() {
            s.palette = Some(if f.path.ends_with(".bmp") { String::new() } else { f.path[..f.path.len() - 4].to_string() });
            match s.body.as_ref().unwrap().len() {
                1024 => { s.width = 32; s.height = 32; }
                64000 => { s.width = 320; s.height = 200; }
                307200 => { s.width = 640; s.height = 480; }
                1228800 => { s.width = 640; s.height = 1920; }
                n => return Err(Error::new(ErrorKind::InvalidInput, format!("ArgumentOutOfRangeException: {n}"))),
            }
        }
        Ok(())
    }

    #[allow(dead_code)]
    fn parseCreature(r: &mut dyn VfsRead, files: &mut Vec<FileSource>) -> io::Result<()> {
        let length = streamLen(r)?;
        let numSprites = (length / CRE_SPRITE as u64) as usize;
        let mut sprites = Vec::with_capacity(numSprites);
        for _ in 0..numSprites {
            sprites.push(CRE_Sprite {
                dataOffset: readU32(r)?,
                sWidth: { let mut b = [0u8; 1]; r.read_exact(&mut b)?; b[0] },
                sHeight: { let mut b = [0u8; 1]; r.read_exact(&mut b)?; b[0] },
                frameWidth: { let mut b = [0u8; 1]; r.read_exact(&mut b)?; b[0] },
                frameHeight: { let mut b = [0u8; 1]; r.read_exact(&mut b)?; b[0] },
                rotable: { let mut b = [0u8; 1]; r.read_exact(&mut b)?; b[0] },
                framesCount: { let mut b = [0u8; 1]; r.read_exact(&mut b)?; b[0] },
                frameOffsW: { let mut b = [0u8; 1]; r.read_exact(&mut b)?; b[0] },
                frameOffsH: { let mut b = [0u8; 1]; r.read_exact(&mut b)?; b[0] },
                offsetX: readI16(r)?,
                offsetY: readI16(r)?,
            });
        }
        let lastI = numSprites.saturating_sub(1);
        for i in 0..numSprites {
            let s = &sprites[i];
            let end = if i != lastI { sprites[i + 1].dataOffset as u64 } else { length };
            files.push(FileSource {
                path: format!("{i:03}.tex"),
                offset: s.dataOffset as i64,
                fileSize: end as i64 - s.dataOffset as i64,
                tag: rawTag(s.sWidth as i32, s.sHeight as i32),
                ..Default::default()
            });
        }
        Ok(())
    }

    #[allow(dead_code)]
    fn parseGui(_r: &mut dyn VfsRead, files: &mut Vec<FileSource>) {
        const TEXTURE_BLOCK_SIZE: i64 = 100 * 100;
        let mut i = 1;
        let mut o = 0i64;
        while i < 1 {
            files.push(FileSource {
                path: format!("gui/{i:03}.tex"),
                offset: o,
                fileSize: TEXTURE_BLOCK_SIZE,
                tag: rawTag(32, 32),
                ..Default::default()
            });
            i += 1;
            o += TEXTURE_BLOCK_SIZE;
        }
    }

    #[allow(dead_code)]
    fn parseTexure(files: &mut Vec<FileSource>, count: i32) {
        const TEXTURE_BLOCK_SIZE: i64 = 32 * 32;
        let mut i = 1;
        let mut o = 0i64;
        while i < count {
            files.push(FileSource {
                path: format!("texs/{i:03}.tex"),
                offset: o,
                fileSize: TEXTURE_BLOCK_SIZE,
                tag: rawTag(32, 32),
                ..Default::default()
            });
            i += 1;
            o += TEXTURE_BLOCK_SIZE;
        }
    }

    #[allow(dead_code)]
    fn parseSound(r: &mut dyn VfsRead, files: &mut Vec<FileSource>, bankId: usize) -> io::Result<()> {
        r.seek(SeekFrom::End(-4))?;
        let offset = readU32(r)?;
        r.seek(SeekFrom::Start(offset as u64))?;
        let _header = SBK_Header { unknown1: take(r, 14)?.try_into().unwrap(), unknown2: readU32(r)? };
        let _ = SBK_HEADER;
        let mut banks = Vec::with_capacity(9);
        for _ in 0..9 {
            banks.push(SBK_Entry {
                entryOffset: readU32(r)?,
                bankOffset: readU32(r)?,
                size: readU32(r)?,
                unknown: readU32(r)?,
            });
        }
        let _ = SBK_ENTRY;
        let bank = banks[bankId];
        if bank.entryOffset == 0 || bank.size == 0 { return Err(Error::new(ErrorKind::InvalidData, "BAD BANK")); }
        let bankOffset = bank.bankOffset;
        r.seek(SeekFrom::Start(bank.entryOffset as u64))?;
        let numSamples = (bank.size as usize) / SBK_SAMPLE;
        for _ in 0..numSamples {
            let s = SBK_Sample {
                path: take(r, 18)?.try_into().unwrap(),
                offset: readU64(r)?,
                dataSize: readU32(r)?,
                sfxid: { let mut b = [0u8; 1]; r.read_exact(&mut b)?; b[0] },
                unknown: { let mut b = [0u8; 1]; r.read_exact(&mut b)?; b[0] },
            };
            // C# `FixedAString(...) ?? "DEFAULT.WAV"`. FixedAString returns a string, so the fallback does not run.
            let path = fixedAString(&s.path);
            files.push(FileSource {
                path,
                offset: (bankOffset as u64 + s.offset) as i64,
                fileSize: s.dataSize as i64,
                ..Default::default()
            });
        }
        Ok(())
    }
}

impl ArcBinary for Binary_Bullfrog {
    fn read<'a>(&'a self, source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            // C# Read leaves the creature/gui/sound/texture parsers commented out.
            // Data = Rnc.Read(r) is also commented out.
            let _ = (TEXTURE_BLOCKSA, TEXTURE_BLOCKSB);
            source.setFiles(Some(Vec::new()));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let data = self.data.lock().unwrap();
            let Some(data) = data.as_ref() else { return Err(Error::new(ErrorKind::InvalidInput, "NullReferenceException: Data")); };
            let start = file.offset as usize;
            let size = file.fileSize as usize;
            if file.offset < 0 || file.fileSize < 0 || start + size > data.len() {
                return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException"));
            }
            Ok(Some(Box::new(Cursor::new(data[start..start + size].to_vec())) as Stream))
        })
    }
}

// #endregion

// #region Binary_Fli

/// C# `Binary_Fli`. The constructor reads `S.GetEvents` and the FLI frames. Neither is ported.
pub struct Binary_Fli;

impl Binary_Fli {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        notPorted("Binary_Fli")
    }
}

// #endregion

// #region Binary_Populus

const MAGIC_SPR: u32 = 0x42465350;
const SPR_RECORD: usize = 8;
const DAT_SPRITE: usize = 6;

/// C# `Binary_Populus.SPR_Record`.
struct SPR_Record {
    width: u16,
    height: u16,
    offset: u32,
}

/// C# `Binary_Populus.DAT_Sprite`. Pack = 1 layout is 6 bytes: byte, byte, ushort, ushort.
/// The C# format string says `"<2bI"`.
#[allow(dead_code)]
struct DAT_Sprite {
    width: u8,
    height: u8,
    unknown: u16,
    offset: u16,
}

pub struct Binary_Populus;

impl Binary_Populus {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Populus));
        CURRENT.clone()
    }

    pub fn assetFactory(source: &FileSource, _game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".pal" => (Tag::Int(0), Some(Binary_Pal::factory_3)),
            ".wav" => (Tag::Int(0), Some(Binary_Snd::factory)),
            ".raw" => (Tag::Int(0), Some(Self::factory_Raw)),
            _ => (Tag::Int(0), None),
        }
    }

    fn factory_Raw<'a>(r: &'a mut Stream, f: Arc<FileSource>, s: &'a dyn Archive) -> Task<'a, Tag> {
        static FACTORY: LazyLock<FuncAsset> = LazyLock::new(|| Binary_Raw::factoryMethod(
            |raw, r, f| Binary_Populus::binary_RawFunc(raw, r, f),
            |id, _value| match id {
                "P2" => panic!("P2 Database.getPalette is not ported"),
                _ => panic!("ArgumentOutOfRangeException: {id}"),
            },
        ));
        FACTORY(r, f, s)
    }

    fn binary_RawFunc(s: &mut Binary_Raw, r: &mut Stream, f: &FileSource) -> io::Result<()> {
        if f.tag.isNone() {
            let mut body = Vec::new();
            r.read_to_end(&mut body)?;
            if f.path.len() < 4 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
            s.palette = Some(f.path[..f.path.len() - 4].to_string());
            match body.len() {
                64000 => { s.width = 320; s.height = 200; }
                n => return Err(Error::new(ErrorKind::InvalidInput, format!("ArgumentOutOfRangeException: {n}"))),
            }
            s.body = Some(body);
        }
        Ok(())
    }

    fn parseSprite(r: &mut dyn VfsRead, files: &mut Vec<FileSource>) -> io::Result<()> {
        r.seek(SeekFrom::Current(4))?;
        let length = streamLen(r)?;
        // C#: Length - 4 / sizeof(DAT_Sprite). Integer division binds first, sizeof is 6, so this is Length - 0.
        let numSprites = (length - 4 / DAT_SPRITE as u64) as usize;
        let mut sprites = Vec::with_capacity(numSprites);
        for _ in 0..numSprites {
            sprites.push(DAT_Sprite {
                width: { let mut b = [0u8; 1]; r.read_exact(&mut b)?; b[0] },
                height: { let mut b = [0u8; 1]; r.read_exact(&mut b)?; b[0] },
                unknown: readU16(r)?,
                offset: readU16(r)?,
            });
        }
        let lastI = numSprites.saturating_sub(1);
        for i in 0..numSprites {
            let s = &sprites[i];
            let end = if i != lastI { sprites[i + 1].offset as i64 } else { length as i64 };
            files.push(FileSource {
                path: format!("{i:03}.raw"),
                offset: s.offset as i64,
                fileSize: end - s.offset as i64,
                tag: rawTag(s.width as i32, s.height as i32),
                ..Default::default()
            });
        }
        Ok(())
    }

    fn parseOther(files: &mut Vec<FileSource>, count: i32) {
        const TEXTURE_BLOCK_SIZE: i64 = 32 * 32;
        let mut i = 1;
        let mut o = 0i64;
        while i < count {
            files.push(FileSource {
                path: format!("sprs/{i:03}.raw"),
                offset: o,
                fileSize: TEXTURE_BLOCK_SIZE,
                tag: rawTag(32, 32),
                ..Default::default()
            });
            i += 1;
            o += TEXTURE_BLOCK_SIZE;
        }
    }
}

impl ArcBinary for Binary_Populus {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let mut files = Vec::new();
            if source.base.binPath.len() < 4 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
            let tabPath = format!("{}.TAB", &source.base.binPath[..source.base.binPath.len() - 4]);
            let name = fileName(&source.base.binPath);
            match source.base.game.id.as_str() {
                "P2" => {
                    if name.starts_with("EMSCBLK")
                        || name.starts_with("EMSFACES") || name.starts_with("MEMSFACE")
                        || name.starts_with("EMSICON") || name.starts_with("MEMICON")
                        || name.starts_with("EMSSPR") || name.starts_with("MEMSPR")
                        || name.starts_with("HPOINTER") || name.starts_with("MPOINTER")
                        || name.starts_with("MBLOCK")
                    {
                        let mut tab = source.getReader(Some(&tabPath))?.ok_or_else(|| Error::new(ErrorKind::NotFound, tabPath.clone()))?;
                        Self::parseSprite(&mut *tab, &mut files)?;
                    } else if name.starts_with("LAND") {
                        Self::parseOther(&mut files, 10);
                    }
                    source.setFiles(Some(files.into_iter().map(Arc::new).collect()));
                    Ok(())
                }
                "P3" => {
                    let magic = readU32(r)?;
                    match magic {
                        MAGIC_SPR => {
                            let count = readU32(r)?;
                            let mut i = 0;
                            let mut last: Option<usize> = None;
                            let mut lastOffset = r.stream_position()?;
                            for _ in 0..count {
                                let s = SPR_Record { width: readU16(r)?, height: readU16(r)?, offset: readU32(r)? };
                                let _ = SPR_RECORD;
                                files.push(FileSource {
                                    path: format!("sprs/spr{i}.spr"),
                                    offset: s.offset as i64,
                                    tag: Tag::Any(Arc::new((s.width, s.height))),
                                    ..Default::default()
                                });
                                i += 1;
                                if let Some(prev) = last {
                                    lastOffset = files[prev].offset as u64;
                                    files[prev].fileSize = files[files.len() - 1].offset - lastOffset as i64;
                                }
                                last = Some(files.len() - 1);
                            }
                            let Some(prev) = last else { return Err(Error::new(ErrorKind::InvalidData, "NullReferenceException")); };
                            files[prev].fileSize = streamLen(r)? as i64 - lastOffset as i64;
                            source.setFiles(Some(files.into_iter().map(Arc::new).collect()));
                            Ok(())
                        }
                        _ => Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")),
                    }
                }
                _ => {
                    source.setFiles(Some(Vec::new()));
                    Ok(())
                }
            }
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

// #region Binary_Syndicate

const S_FLIFILES: [&str; 25] = ["INTRO.DAT", "MBRIEF.DAT", "MBRIEOUT.DAT", "MCONFOUT.DAT", "MCONFUP.DAT", "MDEBRIEF.DAT", "MDEOUT.DAT", "MENDLOSE.DAT", "MENDWIN.DAT", "MGAMEWIN.DAT", "MLOSA.DAT", "MLOSAOUT.DAT", "MLOSEGAM.DAT", "MMAP.DAT", "MMAPOUT.DAT", "MOPTION.DAT", "MOPTOUT.DAT", "MRESOUT.DAT", "MRESRCH.DAT", "MSCRENUP.DAT", "MSELECT.DAT", "MSELOUT.DAT", "MTITLE.DAT", "MMULTI.DAT", "MMULTOUT.DAT"];

pub struct Binary_Syndicate;

impl Binary_Syndicate {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Syndicate));
        CURRENT.clone()
    }

    pub fn assetFactory(source: &FileSource, _game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        let name = fileName(&source.path).to_uppercase();
        if S_FLIFILES.contains(&name.as_str()) { return (Tag::Int(0), Some(Binary_Fli::factory)); }
        if name == "HFNT01.DAT" { return (Tag::Int(0), Some(Binary_SyndicateX::factory_Font)); }
        if name.starts_with("GAME") && name.ends_with(".DAT") { return (Tag::Int(0), Some(Binary_SyndicateX::factory_Game)); }
        if name == "COL01.DAT" { return (Tag::Int(0), Some(Binary_SyndicateX::factory_MapColumn)); }
        if name.starts_with("MAP") && name.ends_with(".DAT") { return (Tag::Int(0), Some(Binary_SyndicateX::factory_MapData)); }
        if name == "HBLK01.DAT" { return (Tag::Int(0), Some(Binary_SyndicateX::factory_MapTile)); }
        if name.starts_with("MISS") && name.ends_with(".DAT") { return (Tag::Int(0), Some(Binary_SyndicateX::factory_Mission)); }
        if name == "INTRO.XMI" || name == "SYNGAME.XMI" { return (Tag::Int(0), Some(Binary_Iif::factory)); }
        if (name.starts_with("HPAL") && name.ends_with(".DAT")) || name == "HPALETTE.DAT" || name == "MSELECT.PAL" { return (Tag::Int(0), Some(Binary_SyndicateX::factory_Palette)); }
        if name == "MLOGOS.DAT" || name == "MMAPBLK.DAT" || name == "MMINLOGO.PAL" { return (Tag::Int(0), Some(Binary_SyndicateX::factory_Raw)); }
        if name == "HREQ.DAT" { return (Tag::Int(0), Some(Binary_SyndicateX::factory_Req)); }
        if (name.starts_with("ISNDS-") && name.ends_with(".DAT")) || (name.starts_with("SOUND-") && name.ends_with(".DAT")) { return (Tag::Int(0), Some(Binary_SyndicateX::factory_SoundData)); }
        if (name.starts_with("ISNDS-") && name.ends_with(".TAB")) || (name.starts_with("SOUND-") && name.ends_with(".TAB")) { return (Tag::Int(0), Some(Binary_SyndicateX::factory_SoundTab)); }
        if name == "HSTA-0.ANI" { return (Tag::Int(0), Some(Binary_SyndicateX::factory_SpriteAnim)); }
        if name == "HFRA-0.ANI" { return (Tag::Int(0), Some(Binary_SyndicateX::factory_SpriteFrame)); }
        if name == "HELE-0.ANI" { return (Tag::Int(0), Some(Binary_SyndicateX::factory_SpriteElement)); }
        if name == "HPOINTER.TAB" || name == "HSPR-0.TAB" || name == "MFNT-0.TAB" || name == "MSPR-0.TAB" { return (Tag::Int(0), Some(Binary_SyndicateX::factory_SpriteTab)); }
        if name == "HPOINTER.DAT" || name == "HSPR-0.DAT" || name == "MFNT-0.DAT" || name == "MSPR-0.DAT" { return (Tag::Int(0), Some(Binary_SyndicateX::factory_SpriteData)); }
        panic!("ArgumentOutOfRangeException");
    }
}

impl ArcBinary for Binary_Syndicate {}

// #endregion

// #region Binary_SyndicateX

/// C# `Binary_SyndicateX.X_Palette`.
#[derive(Clone, Debug, Default)]
pub struct X_Palette {
    pub r: u8,
    pub g: u8,
    pub b: u8,
}

/// C# `Binary_SyndicateX.Sprite`. Indexed pixels, one byte per pixel.
#[derive(Clone, Debug, Default)]
pub struct Sprite {
    pub width: i32,
    pub height: i32,
    pub stride: i32,
    pub pixels: Vec<u8>,
}

/// C# `Binary_SyndicateX.SpriteFrame`.
#[derive(Clone, Debug, Default)]
pub struct SpriteFrame {
    pub firstElement: i32,
    pub width: i32,
    pub height: i32,
    pub flags: u32,
    pub nextElement: i32,
}

/// C# `class Binary_SyndicateX`. The kind constructors are not in this file.
/// `sprites`, `frames`, `anims`, and `paletteRecords` are what one object holds
/// when those files have been loaded onto it. A tab open sets `sprites` only.
#[derive(Clone, Debug, Default)]
pub struct Binary_SyndicateX {
    pub sprites: Option<Vec<Sprite>>,
    pub frames: Option<Vec<SpriteFrame>>,
    pub anims: Option<Vec<u16>>,
    pub paletteRecords: Option<Vec<X_Palette>>,
}

impl Binary_SyndicateX {
    pub fn factory_Font<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_Font") }
    pub fn factory_Game<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_Game") }
    pub fn factory_MapColumn<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_MapColumn") }
    pub fn factory_MapData<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_MapData") }
    pub fn factory_MapTile<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_MapTile") }
    pub fn factory_Mission<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_Mission") }
    pub fn factory_Palette<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_Palette") }
    pub fn factory_Raw<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_Raw") }
    pub fn factory_Req<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_Req") }
    pub fn factory_SoundData<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_SoundData") }
    pub fn factory_SoundTab<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_SoundTab") }
    pub fn factory_SpriteAnim<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_SpriteAnim") }
    pub fn factory_SpriteFrame<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_SpriteFrame") }
    pub fn factory_SpriteElement<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_SpriteElement") }
    pub fn factory_SpriteTab<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_SpriteTab") }
    pub fn factory_SpriteData<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> { notPorted("Binary_SyndicateX.Factory_SpriteData") }

    /// C# `Binary_SyndicateX.ToSheet`. One cell per sprite, duration 0.1.
    /// A palette already on this object is used. Otherwise each index is grayscale with alpha 255.
    /// SpriteFrame and SpriteAnim are separate files, so a tab open leaves them unset and `pack` names the clip `all`.
    pub fn toSheet(&self) -> GfxSpriteSheet {
        let sprites = self.sprites.as_deref().unwrap_or(&[]);
        let mut cells = Vec::with_capacity(sprites.len());
        for s in sprites {
            let rgba = expand(s, self.paletteRecords.as_deref());
            cells.push((rgba, s.width, s.height, 0.1f32));
        }
        let animList = if self.frames.is_some() && self.anims.is_some() {
            self.anims.as_ref().unwrap().iter().enumerate()
                .map(|(i, index)| (i.to_string(), vec![*index as i32]))
                .collect()
        } else {
            Vec::new()
        };
        GfxSpriteSheet::pack(&cells, &animList)
    }
}

fn expand(s: &Sprite, records: Option<&[X_Palette]>) -> Vec<u8> {
    if s.width <= 0 || s.height <= 0 || s.pixels.is_empty() { return Vec::new(); }
    let w = s.width as usize;
    let h = s.height as usize;
    let stride = if s.stride > 0 { s.stride as usize } else { w };
    let mut rgba = vec![0u8; w * h * 4];
    for y in 0..h {
        for x in 0..w {
            let src = y * stride + x;
            let index = if src < s.pixels.len() { s.pixels[src] } else { 0 };
            let o = (y * w + x) * 4;
            if let Some(records) = records {
                if (index as usize) < records.len() {
                    let c = &records[index as usize];
                    rgba[o] = c.r;
                    rgba[o + 1] = c.g;
                    rgba[o + 2] = c.b;
                    rgba[o + 3] = 255;
                    continue;
                }
            }
            rgba[o] = index;
            rgba[o + 1] = index;
            rgba[o + 2] = index;
            rgba[o + 3] = 255;
        }
    }
    rgba
}

// #endregion

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn twoIndexedSpritesPackOneRow() {
        let sheet = Binary_SyndicateX {
            sprites: Some(vec![
                Sprite { width: 2, height: 2, stride: 2, pixels: vec![1, 2, 3, 4] },
                Sprite { width: 2, height: 2, stride: 2, pixels: vec![5, 6, 7, 8] },
            ]),
            ..Default::default()
        }.toSheet();
        assert_eq!(sheet.frames.len(), 2);
        assert_eq!(sheet.texture.width(), 4);
        assert_eq!(sheet.anims.len(), 1);
        assert_eq!(sheet.anims[0].name, "all");
        assert_eq!(sheet.anims[0].frames, vec![0, 1]);
        assert_eq!(sheet.frames[0].duration, 0.1);
        let mut rgba = Vec::new();
        sheet.texture.create("", &mut |v| {
            rgba = v.downcast_ref::<GfxSpriteImage>().unwrap().rgba.clone();
        }).unwrap();
        assert_eq!(rgba.len(), 2 * 2 * 2 * 4);
        assert_eq!(&rgba[0..4], &[1, 1, 1, 255]);
        assert_eq!(&rgba[8..12], &[5, 5, 5, 255]);
    }

    #[test]
    fn paletteAndAnimIndexes() {
        let sheet = Binary_SyndicateX {
            sprites: Some(vec![Sprite { width: 1, height: 1, stride: 1, pixels: vec![1] }]),
            frames: Some(vec![SpriteFrame { firstElement: 0, width: 1, height: 1, flags: 0, nextElement: 0 }]),
            anims: Some(vec![0]),
            paletteRecords: Some(vec![
                X_Palette { r: 0, g: 0, b: 0 },
                X_Palette { r: 10, g: 20, b: 30 },
            ]),
        }.toSheet();
        assert_eq!(sheet.anims.len(), 1);
        assert_eq!(sheet.anims[0].name, "0");
        assert_eq!(sheet.anims[0].frames, vec![0]);
        let mut rgba = Vec::new();
        sheet.texture.create("", &mut |v| {
            rgba = v.downcast_ref::<GfxSpriteImage>().unwrap().rgba.clone();
        }).unwrap();
        assert_eq!(rgba, vec![10, 20, 30, 255]);
    }
}
