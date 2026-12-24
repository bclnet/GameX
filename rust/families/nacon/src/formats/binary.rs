// PORT-SOURCE: Families/GameX.Nacon/Formats/Binary.cs
// PORT-SHA: a7d7ea9e33f1ad51
// PORT-STATUS: done
//
// Binary_Cpk reads magic 0x01439855, NumFiles, Root[512], then FileSize, Offset,
// and FileName[512] per file. Root is decoded and discarded. Paths replace
// backslash with slash. readData seeks to Offset and returns FileSize bytes.
// OpenX's live Rust port has FixedAStringScan and not FixedAString, so this
// file decodes the field the way C# FixedAString does: ASCII, `?` above 0x7F,
// trailing NULs trimmed.

use std::io::{Cursor, Error, ErrorKind, Seek, SeekFrom};
use std::sync::atomic::Ordering;
use std::sync::{Arc, LazyLock};
use bytemuck::{Pod, Zeroable};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_poly::prelude::{BinaryReaderExt, IStruct};
use openx_vfx::vfx::VfsRead;

/// C# `UnsafeX.FixedAString`: the whole field, `?` above 0x7F, trailing NULs trimmed.
fn fixedAString(data: &[u8], _length: usize) -> String {
    let end = data.iter().rposition(|&c| c != 0).map(|i| i + 1).unwrap_or(0);
    data[..end].iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect()
}

// #region Binary_Cpk

const CPK_MAGIC: u32 = 0x01439855;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct CPK_Header {
    numFiles: u32,          // Number of files
    root: [u8; 512],        // Root name
}
impl IStruct for CPK_Header { const Struct: (&'static str, usize) = ("<I512s", 516); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct CPK_HeaderFile {
    fileSize: u32,          // File size
    offset: u64,            // File position
    fileName: [u8; 512],    // File name
}
impl IStruct for CPK_HeaderFile { const Struct: (&'static str, usize) = ("<IQ512s", 524); }

pub struct Binary_Cpk;

impl Binary_Cpk {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Cpk));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Cpk {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let magic = r.readUInt32()?;
            source.magic.store(magic, Ordering::Relaxed);
            if magic != CPK_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
            let header = r.readS::<CPK_Header>()?;
            let numFiles = header.numFiles;
            let root = header.root;
            let headerFiles = r.readSArray::<CPK_HeaderFile>(numFiles as usize, std::mem::size_of::<CPK_HeaderFile>() as i32)?;
            let mut files = Vec::with_capacity(numFiles as usize);
            let _ = fixedAString(&root, 512);
            for i in 0..numFiles as usize {
                let headerFile = headerFiles[i];
                let fileName = headerFile.fileName;
                files.push(Arc::new(FileSource {
                    path: fixedAString(&fileName, 512).replace('\\', "/"),
                    fileSize: headerFile.fileSize as i64,
                    offset: headerFile.offset as i64,
                    ..Default::default()
                }));
            }
            source.setFiles(Some(files));
            Ok(())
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
