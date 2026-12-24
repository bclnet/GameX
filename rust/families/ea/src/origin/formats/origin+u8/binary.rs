// PORT-SOURCE: Families/GameX.EA/Formats/Origin+U8/Binary.cs
// PORT-SHA: unstamped
// PORT-STATUS: partial
//
// Ported: Binary_Shp header and frame reads, Binary_U8 assetFactory, FLX list, and readData.
// The crate has no openx-poly dependency, so the packed headers are read as little-endian fields.
// Binary_Shp stores nothing after those reads, matching C#.

use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, Archive, AssetFactory, BinaryArchive, Stream, Task};
use gamex::family::FamilyGame;
use gamex::meta::{extension, fileName, FileSource, Tag};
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

fn skip(r: &mut dyn VfsRead, n: i64) -> io::Result<()> {
    r.seek(SeekFrom::Current(n))?;
    Ok(())
}

// #region Binary_Shp

pub struct Binary_Shp;

impl Binary_Shp {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            Self::new(r)?;
            Ok(Tag::Any(Arc::new(Binary_Shp)))
        })
    }

    // #region Headers

    // Header: "<3H", 6 bytes. MaximumSizeX, MaximumSizeY, Count.
    // ShapeHeader: Sequential, 8 bytes. Offset, FrameSize. FrameOffset is Offset & 0x0fff.
    // Shape: "<2HI5H", 18 bytes.

    // #endregion

    pub fn new(r: &mut dyn VfsRead) -> io::Result<Self> {
        let _maximumSizeX = readU16(r)?;
        let _maximumSizeY = readU16(r)?;
        let count = readU16(r)?;
        for _ in 0..count {
            let offset = readU32(r)?;
            let _frameSize = readI32(r)?;
            let frameOffset = offset & 0x0fff;
            r.seek(SeekFrom::Start(frameOffset as u64))?;
            let _shapeIndex = readU16(r)?;
            let _frameIndex = readU16(r)?;
            let _reserved = readU32(r)?;
            let _compression = readU16(r)?;
            let _sizeX = readU16(r)?;
            let _sizeY = readU16(r)?;
            let _offsetX = readU16(r)?;
            let _offsetY = readU16(r)?;
        }
        Ok(Self)
    }
}

// #endregion

// #region Binary_U8

pub struct Binary_U8;

impl Binary_U8 {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_U8));
        CURRENT.clone()
    }

    pub fn assetFactory(source: &FileSource, _game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match source.path.to_lowercase().as_str() {
            _ => match extension(&source.path).to_lowercase().as_str() {
                _ => (Tag::Int(0), None),
            }
        }
    }
}

// #region Headers
// https://wiki.ultimacodex.com/wiki/Ultima_VIII_internal_formats

const MAGIC: u32 = 0x00001a1a;

// FLX_Header: Pack = 1, "<803I", 92 bytes. Title[80], Magic, Count, Version.
// FLX_Record: Pack = 1, "<2I", 8 bytes. Offset, Size.

// #endregion

const NAMETOEXTS: &[(&str, &str)] = &[
    ("damage", ".dmg"),
    ("dtable", ".dtb"),
    ("usecode", ".scr"),
    ("font", ".fnt"),
    ("glob", ".glb"),
    ("gump", ".gmp"),
    ("shape", ".shp"),
    ("sound", ".snd"),
    ("music", ".mus"),
];

impl ArcBinary for Binary_U8 {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let fileName = fileName(&source.base.binPath).to_lowercase();
            let nameToExt = NAMETOEXTS.iter().find(|x| fileName.contains(x.0));
            let ext = nameToExt.map(|x| x.1).unwrap_or(".dat");

            // read header
            let _title = take(r, 80)?;
            let magic = readU32(r)?;
            let count = readU32(r)?;
            let _version = readU32(r)?;
            skip(r, 9 * 4)?;
            if magic != MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }

            // read files
            let mut id = 0i32;
            let mut files = Vec::new();
            for _ in 0..count {
                let offset = readU32(r)?;
                let size = readU32(r)?;
                if offset > 0 && size > 0 {
                    let path = format!("file_{:x}{}", id, ext);
                    id += 1;
                    files.push(Arc::new(FileSource {
                        path,
                        id,
                        offset: offset as i64,
                        fileSize: size as i64,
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
