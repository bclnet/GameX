// PORT-SOURCE: Families/GameX.WB/Formats/Binary.cs
// PORT-SHA: unstamped
// PORT-STATUS: partial
//
// Ported: Binary_AC.Read (seek 0x140, Header, Directory BTree walk, AddFiles)
// and ReadData (ReadBytes follows the sector next-address in the first 4 bytes
// of each block). ReadT marshals the sector bytes with MarshalS; OpenX's Rust
// MarshalT is still unported, and these packed headers are little-endian.
// GetPath lives on WBArchive. Iteration.FILE_ID is the FileTypes constant
// 0xFFFF0001; the Iteration reader itself is still a todo stub.
// PORT_MAP has no row for this file yet.

use std::io::{self, Cursor, Error, ErrorKind, Read};
use std::sync::{Arc, LazyLock};

use bytemuck::{Pod, Zeroable};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_poly::prelude::{BinaryReaderExt, IStruct};
use openx_poly::system::unsafe_x::MarshalS;
use openx_vfx::vfx::VfsRead;

use crate::wb::WBArchive;

fn reader<'a>(r: Option<&'a mut dyn VfsRead>) -> io::Result<&'a mut dyn VfsRead> { r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "r")) }

// #region Binary_AC

pub struct Binary_AC;

impl Binary_AC {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_AC));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_AC {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = reader(r)?;
            let mut files = Vec::new();
            r.seekTo(DAT_HEADER_OFFSET as i64)?;
            let header = r.readS::<Header>()?;
            let btree = header.BTree;
            let blockSize = header.BlockSize;
            let dataSet = header.DataSet;
            let directory = Directory::new(r, btree as i64, blockSize as i32)?;
            directory.AddFiles(r, dataSet, &mut files, "", blockSize as i32)?;
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = reader(r)?;
            Ok(Some(Box::new(Cursor::new(ReadBytes(r, file.offset, file.fileSize as i32, file.hash as i32)?)) as Stream))
        })
    }
}

// #region Headers

const DAT_HEADER_OFFSET: u32 = 0x140;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
#[allow(dead_code)]
struct Header {
    FileType: u32,
    BlockSize: u32,
    FileSize: u32,
    DataSet: u32,
    DataSubset: u32,

    FreeHead: u32,
    FreeTail: u32,
    FreeCount: u32,
    BTree: u32,

    NewLRU: u32,
    OldLRU: u32,
    UseLRU: u32, // UseLRU != 0

    MasterMapId: u32,

    EnginePackVersion: u32,
    GamePackVersion: u32,

    VersionMajor: [u8; 16],
    VersionMinor: u32,
}
impl IStruct for Header { const Struct: (&'static str, usize) = ("<15I16sI", 80); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
#[allow(dead_code)]
struct DirectoryHeader {
    Branches: [u32; 0x3E],
    EntryCount: u32,
    Entries: [File; 0x3D],
}
impl DirectoryHeader {
    const SizeOf: i32 = (4 * 0x3E) + 4 + (File::SizeOf * 0x3D);
}
impl IStruct for DirectoryHeader { const Struct: (&'static str, usize) = ("<429I", 1716); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
#[allow(dead_code)]
pub struct File {
    BitFlags: u32, // not-used
    ObjectId: u32,
    FileOffset: u32,
    FileSize: u32,
    Date: u32, // not-used
    Iteration: u32, // not-used
}
impl File {
    const SizeOf: i32 = 4 * 6;
}
impl IStruct for File { const Struct: (&'static str, usize) = ("<6I", 24); }

struct Directory {
    Header: DirectoryHeader,
    Directories: Vec<Directory>,
}

impl Directory {
    fn new(r: &mut dyn VfsRead, offset: i64, blockSize: i32) -> io::Result<Self> {
        let Header = ReadT::<DirectoryHeader>(r, offset, DirectoryHeader::SizeOf, blockSize)?;
        let branches = Header.Branches;
        let entryCount = Header.EntryCount;
        let mut Directories = Vec::new();
        if branches[0] != 0 { for i in 0..entryCount as usize + 1 { Directories.push(Directory::new(r, branches[i] as i64, blockSize)?); } }
        Ok(Self { Header, Directories })
    }

    fn AddFiles(&self, r: &mut dyn VfsRead, pakType: u32, files: &mut Vec<Arc<FileSource>>, path: &str, blockSize: i32) -> io::Result<()> {
        //var did = 0; Directories.ForEach(d => d.AddFiles(pakType, files, Path.Combine(path, did++.ToString()), blockSize));
        for d in &self.Directories { d.AddFiles(r, pakType, files, path, blockSize)?; }
        let entryCount = self.Header.EntryCount;
        let entries = self.Header.Entries;
        for i in 0..entryCount as usize {
            let entry = entries[i];
            let objectId = entry.ObjectId;
            let fileOffset = entry.FileOffset;
            let fileSize = entry.FileSize;
            let mut file = FileSource {
                id: objectId as i32,
                offset: fileOffset as i64,
                fileSize: fileSize as i64,
                hash: blockSize as u64,
                tag: Tag::Any(Arc::new(entry)),
                ..Default::default()
            };
            let mut fileType = None;
            file.path = combine(path, &WBArchive::GetPath(&file, r, pakType, &mut fileType)?);
            file.tag2 = Tag::Any(Arc::new((pakType, fileType)));
            files.push(Arc::new(file));
        }
        Ok(())
    }
}

// #endregion

fn combine(path: &str, name: &str) -> String {
    if path.is_empty() { name.to_string() } else { format!("{path}/{name}") }
}

fn ReadT<T: IStruct>(r: &mut dyn VfsRead, offset: i64, size: i32, blockSize: i32) -> io::Result<T> {
    let bytes = ReadBytes(r, offset, size, blockSize)?;
    MarshalS(&mut |_| Ok(bytes.clone()), 0)
}

fn ReadBytes(r: &mut dyn VfsRead, offset: i64, mut size: i32, blockSize: i32) -> io::Result<Vec<u8>> {
    let mut buffer = vec![0u8; size as usize];
    r.seekTo(offset)?;
    // Dat "file" is broken up into sectors that are not neccessarily congruous. Next address is stored in first four bytes of each sector.
    let mut nextAddress = r.readUInt32()? as i64;
    let mut bufferOffset = 0usize;

    while size > 0 {
        if size >= blockSize {
            let n = (blockSize - 4) as usize; // Read in our sector into the buffer[]
            let read = r.read(&mut buffer[bufferOffset..bufferOffset + n])?;
            bufferOffset += read; // Adjust this so we know where in our buffer[] the next sector gets appended to
            size -= read as i32; // Decrease this by the amount of data we just read into buffer[] so we know how much more to go
            r.seekTo(nextAddress)?; // Move the file pointer to the start of the next sector we read above.
            nextAddress = r.readUInt32()? as i64; // Get the start location of the next sector.
        } else {
            r.read(&mut buffer[bufferOffset..bufferOffset + size as usize])?;
            return Ok(buffer);
        }
    }
    Ok(buffer)
}

// #endregion

const _: () = {
    assert!(std::mem::size_of::<Header>() == 80);
    assert!(std::mem::size_of::<File>() == 24);
    assert!(std::mem::size_of::<DirectoryHeader>() == 1716);
    assert!(DirectoryHeader::SizeOf == 1716);
};
