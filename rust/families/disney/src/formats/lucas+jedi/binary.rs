// PORT-SOURCE: Families/GameX.Disney/Formats/Lucas+Jedi/Binary.cs
// PORT-STATUS: partial
//
// Binary_Jedi lists .gob, .lfd, and .lab. readData seeks to Offset and returns FileSize bytes.
// OpenX's live Rust port has FixedAStringScan and not FixedAString, so this file decodes
// the field the way C# FixedAString does: ASCII, `?` above 0x7F, trailing NULs trimmed.
// ITransformAsset is not wired.

use std::io::{Cursor, Error, ErrorKind, Seek, SeekFrom};
use std::sync::{Arc, LazyLock};
use bytemuck::{Pod, Zeroable};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{extension, FileSource, Tag};
use openx_poly::prelude::{BinaryReaderExt, IStruct};
use openx_vfx::vfx::VfsRead;

/// C# `UnsafeX.FixedAString`: the whole field, `?` above 0x7F, trailing NULs trimmed.
fn fixedAString(data: &[u8], _length: usize) -> String {
    let end = data.iter().rposition(|&c| c != 0).map(|i| i + 1).unwrap_or(0);
    data[..end].iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect()
}

// #region Binary_Jedi

const GOB_MAGIC: u32 = 0x0a424f47;
const LFD_MAGIC: u32 = 0x50414d52;
const LAB_MAGIC: u32 = 0x4e42414c;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct GOB_Header {
    magic: u32,             // Always 'GOB '
    entryOffset: u32,       // Offset to GOB_Entry
}
impl IStruct for GOB_Header { const Struct: (&'static str, usize) = ("<2I", 8); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct GOB_Entry {
    offset: u32,            // Offset in the archive file
    fileSize: u32,          // Size in bytes of this entry
    path: [u8; 13],         // File name
}
impl IStruct for GOB_Entry { const Struct: (&'static str, usize) = ("<2I13s", 21); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct LFD_Entry {
    type_: u32,
    name: [u8; 8],
    size: u32,
}
impl IStruct for LFD_Entry { const Struct: (&'static str, usize) = ("<I8sI", 16); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct LAB_Header {
    magic: u32,             // Always 'LABN'
    version: u32,           // Apparently always 0x10000 for Outlaws
    fileCount: u32,         // File entry count
    nameTableLength: u32,   // Length including null bytes of the filename list/string
}
impl IStruct for LAB_Header { const Struct: (&'static str, usize) = ("<4I", 16); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct LAB_Entry {
    nameOffset: u32,        // Offset in the name string
    offset: u32,            // Offset in the archive file
    fileSize: u32,          // Size in bytes of this entry
    fourCC: u32,            // All zeros or a 4CC related to the filename extension
}
impl IStruct for LAB_Entry { const Struct: (&'static str, usize) = ("<4I", 16); }

pub struct Binary_Jedi;

impl Binary_Jedi {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Jedi));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Jedi {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            match extension(&source.base.name).to_lowercase().as_str() {
                ".gob" => {
                    let header = r.readS::<GOB_Header>()?;
                    if header.magic != GOB_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
                    r.seek(SeekFrom::Start(header.entryOffset as u64))?;
                    let entries = r.readL32SArray::<GOB_Entry>(0, false)?;
                    let files = entries.iter().map(|s| {
                        let path = s.path;
                        Arc::new(FileSource {
                            path: fixedAString(&path, 13),
                            offset: s.offset as i64,
                            fileSize: s.fileSize as i64,
                            ..Default::default()
                        })
                    }).collect();
                    source.setFiles(Some(files));
                    Ok(())
                }
                ".lfd" => {
                    let header = r.readS::<LFD_Entry>()?;
                    if header.type_ != LFD_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
                    let name = header.name;
                    if fixedAString(&name, 8) != "resource" { return Err(Error::new(ErrorKind::InvalidData, "BAD NAME")); }
                    if header.size % 16 != 0 { return Err(Error::new(ErrorKind::InvalidData, "BAD SIZE")); }
                    let entries = r.readSArray::<LFD_Entry>((header.size / 16) as usize, 0)?;
                    let mut offset = header.size + 16;
                    let files = entries.iter().map(|s| {
                        offset += s.size + 16;
                        let name = s.name;
                        Arc::new(FileSource {
                            path: fixedAString(&name, 8),
                            offset: (offset - s.size) as i64,
                            fileSize: s.size as i64,
                            ..Default::default()
                        })
                    }).collect();
                    source.setFiles(Some(files));
                    Ok(())
                }
                ".lab" => {
                    let header = r.readS::<LAB_Header>()?;
                    if header.magic != LAB_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
                    if header.version != 0x10000 { return Err(Error::new(ErrorKind::InvalidData, "BAD VERSION")); }
                    let entries = r.readSArray::<LAB_Entry>(header.fileCount as usize, 0)?;
                    let paths = r.readCStringArray(header.fileCount as i32)?;
                    let files = entries.iter().enumerate().map(|(i, s)| Arc::new(FileSource {
                        path: paths[i].clone(),
                        offset: s.offset as i64,
                        fileSize: s.fileSize as i64,
                        ..Default::default()
                    })).collect();
                    source.setFiles(Some(files));
                    Ok(())
                }
                _ => Err(Error::new(ErrorKind::InvalidData, "FormatException")),
            }
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            r.seek(SeekFrom::Start(file.offset as u64))?;
            Ok(Some(Box::new(Cursor::new(r.readBytes(file.fileSize as usize)?)) as Stream))
        })
    }
}

// #endregion
