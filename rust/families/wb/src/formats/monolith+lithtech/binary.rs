// PORT-SOURCE: Families/GameX.WB/Formats/Monolith+LithTech/Binary.cs
// PORT-SHA: unstamped
// PORT-STATUS: partial
//
// Ported: Binary_Lith.Read (LTAR magic 0x5241544c, version 3, string table,
// file and directory records, sequential Count walk) and ReadData (seek Offset,
// ReadBytes FileSize). X_Headers are declared and unused, matching C#.
// C# `new string(sbyte*)` is decoded as UTF-8 with replacement.
// PORT_MAP has no row for this file yet.

use std::io::{self, Cursor, Error, ErrorKind, Seek, SeekFrom};
use std::sync::atomic::Ordering;
use std::sync::{Arc, LazyLock};
use bytemuck::{Pod, Zeroable};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_poly::prelude::{BinaryReaderExt, IStruct};
use openx_vfx::vfx::VfsRead;

// #region Binary_Lith

// #region X_Headers

const CRLF: u32 = 0x0d0a;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
#[allow(dead_code)]
struct X_FileMainHeader {
    crLf1: u16,
    fileType: [u8; 60],
    crLf2: u16,
    userTitle: [u8; 60],
    crLf3: u16,
    eof1: u8,
    fileFormatVersion: u32,
    rootDirPos: u32,
    rootDirSize: u32,
    rootDirTime: u32,
    nextWritePos: u32,
    time: u32,
    largestKeyAry: u32,
    largestDirNameSize: u32,
    largestRezNameSize: u32,
    largestCommentSize: u32,
    isSorted: u8,
}
impl IStruct for X_FileMainHeader { const Struct: (&'static str, usize) = ("<H60sH60sHB10IB", 168); }

#[derive(Clone, Copy)]
#[allow(dead_code)]
enum FileDirEntryType {
    ResourceEntry = 0,
    DirectoryEntry = 1,
}

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
#[allow(dead_code)]
struct X_FileDirEntryDirHeader {
    pos: u32,
    size: u32,
    time: u32,
}
impl IStruct for X_FileDirEntryDirHeader { const Struct: (&'static str, usize) = ("<3I", 12); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
#[allow(dead_code)]
struct X_FileDirEntryRezHeader {
    pos: u32,
    size: u32,
    time: u32,
    id: u32,
    type_: u32,
    numKeys: u32,
}
impl IStruct for X_FileDirEntryRezHeader { const Struct: (&'static str, usize) = ("<6I", 24); }

#[allow(dead_code)]
struct X_FileDirEntryHeader {
    type_: u32,
    rez: X_FileDirEntryRezHeader,
    dir: X_FileDirEntryDirHeader,
}

// #endregion

// #region Headers

const MAGIC: u32 = 0x5241544c;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct Header {
    magic: u32,
    version: u8,
    unknown1: [u8; 3],
    stringsLength: i32,
    directoryCount: i32,
    fileCount: i32,
    unknown2: [u8; 0x1c],
}
impl Header { const sizeOf: i32 = 0x30; }
impl IStruct for Header { const Struct: (&'static str, usize) = ("<IB3siii28s", 0x30); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct HeaderFile {
    stringAt: i32,
    position: u32,
    unknown1: i32,
    fileSize: i32,
    unknown2: [u8; 0x10],
}
impl IStruct for HeaderFile { const Struct: (&'static str, usize) = ("<iIii16s", 32); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct HeaderDirectory {
    stringAt: i32,
    nextChild: i32,
    nextBrother: i32,
    count: i32,
}
impl IStruct for HeaderDirectory { const Struct: (&'static str, usize) = ("<4i", 16); }

struct ArchBase {
    parent: Option<usize>,
    path: String,
}

struct ArchFile {
    base: ArchBase,
    fileSize: i32,
    position: u32,
}

enum ArchChild {
    File(usize),
    Directory(usize),
}

struct ArchDirectory {
    base: ArchBase,
    files: Vec<ArchChild>,
    count: i32,
}

// #endregion

/// Binary_Lith
pub struct Binary_Lith;

impl Binary_Lith {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Lith));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Lith {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            readLith(source, r)
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let fileData = readLithData(r, file)?;
            Ok(Some(Box::new(Cursor::new(fileData)) as Stream))
        })
    }
}

fn readLith(source: &BinaryArchive, r: &mut dyn VfsRead) -> io::Result<()> {
    // read file
    let header: Header = r.readS()?;
    if header.magic != MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
    if header.version != 3 { return Err(Error::new(ErrorKind::InvalidData, "BAD VERSION")); }
    source.version.store(header.version as u32, Ordering::Relaxed);
    let mut files: Vec<ArchFile> = Vec::with_capacity(header.fileCount as usize);
    let mut directories: Vec<ArchDirectory> = Vec::with_capacity(header.directoryCount as usize);
    let strings = r.readBytes(header.stringsLength as usize)?;
    // files
    let headerFiles = r.readSArray::<HeaderFile>(header.fileCount as usize, 0)?;
    for headerFile in headerFiles {
        files.push(ArchFile {
            base: ArchBase { parent: None, path: cString(&strings, headerFile.stringAt) },
            fileSize: headerFile.fileSize,
            position: headerFile.position,
        });
    }

    // directories
    let headerDirectories = r.readSArray::<HeaderDirectory>(header.directoryCount as usize, 0)?;
    for headerDirectory in headerDirectories {
        directories.push(ArchDirectory {
            base: ArchBase { parent: None, path: cString(&strings, headerDirectory.stringAt).replace('\\', "/") },
            files: Vec::new(),
            count: headerDirectory.count,
        });
    }

    // build tree
    let mut fileIndex = 0usize;
    let mut directoryIdx = 0usize;
    while directoryIdx < directories.len() {
        directories[directoryIdx].files.clear();
        let mut countIdx = 0i32;
        loop {
            if countIdx >= directories[directoryIdx].count {
                if let Some(parent) = directories[directoryIdx].base.parent {
                    directories[parent].files.push(ArchChild::Directory(directoryIdx));
                }
                directoryIdx += 1;
                break;
            }
            files[fileIndex].base.parent = Some(directoryIdx);
            directories[directoryIdx].files.push(ArchChild::File(fileIndex));
            fileIndex += 1;
            countIdx += 1;
        }
    }

    let mut out = Vec::new();
    for a in &directories {
        for b in &a.files {
            let ArchChild::File(fileIdx) = b else { return Err(Error::new(ErrorKind::InvalidInput, "InvalidCastException")); };
            let file = &files[*fileIdx];
            out.push(Arc::new(FileSource {
                path: format!("{}/{}", a.base.path, file.base.path),
                fileSize: file.fileSize as i64,
                offset: file.position as i64,
                ..Default::default()
            }));
        }
    }
    source.setFiles(Some(out));
    Ok(())
}

fn readLithData(r: &mut dyn VfsRead, file: &FileSource) -> io::Result<Vec<u8>> {
    r.seek(SeekFrom::Start(file.offset as u64))?;
    let fileData = r.readBytes(file.fileSize as i32 as usize)?;
    Ok(fileData)
}

fn cString(strings: &[u8], at: i32) -> String {
    let at = at as usize;
    let slice = &strings[at..];
    let n = slice.iter().position(|&b| b == 0).unwrap_or(slice.len());
    String::from_utf8_lossy(&slice[..n]).into_owned()
}

// #endregion
