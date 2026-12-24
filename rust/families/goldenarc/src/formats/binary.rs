// PORT-SOURCE: Families/GameX.GoldenArc/Formats/Binary.cs
// PORT-SHA:
// PORT-STATUS: partial
//
// Ported: Binary_Hogg (header, file and attribute tables, datalist, file journal,
// nested .hogg SubArchive, zlib or raw readData).
// Not ported: Binary_Bin, Binary_Tex, Binary_MSet.
// Factory stubs for those three return Unsupported so CrypticArchive can keep
// C#'s assetFactory arms.

use std::collections::HashMap;
use std::io::{Cursor, Error, ErrorKind, Seek, SeekFrom};
use std::sync::{Arc, LazyLock};
use bytemuck::{Pod, Zeroable};
use gamex::binary::{ArcBinary, Archive, BinaryArchive, Stream, SubArchive, Task};
use gamex::meta::{FileSource, Tag};
use gamex_uncore::formats::compression::Compression;
use openx_poly::prelude::{BinaryReaderExt, IStruct};
use openx_vfx::vfx::VfsRead;

fn bad(msg: &str) -> Error { Error::new(ErrorKind::InvalidData, msg) }

fn ascii(bytes: &[u8]) -> String {
    bytes.iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect()
}

fn unported<'a>(name: &'static str) -> Task<'a, Tag> {
    Box::pin(async move { Err(Error::new(ErrorKind::Unsupported, format!("{name} is not ported"))) })
}

// #region Binary_Bin

pub struct Binary_Bin;

impl Binary_Bin {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        unported("Binary_Bin")
    }
}

// #endregion

// #region Binary_Hogg
// https://github.com/nohbdy/libhogg

const MAGIC: u32 = 0xDEADF00D; // DEADF00D

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct Header {
    Magic: u32,                      // DEADF00D
    Version: u16,                    // Version == 0x0400
    OperationJournalSection: u16,    // Size of the operation journal section == 0x000A
    FileEntrySection: u32,           // Size of the file entry section
    AttributeEntrySection: u32,      // Size of the attribute entry section
    DataFileNumber: u32,             //
    FileJournalSection: u32,         // Size of the file journal section == 0x000A
}
impl IStruct for Header { const Struct: (&'static str, usize) = ("<IHHIIII", 24); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct FileJournalHeader {
    Unknown1: u32,                   // Unknown
    Size: u32,                       // Size
    Size2: u32,                      // Size
}
impl IStruct for FileJournalHeader { const Struct: (&'static str, usize) = ("<III", 12); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct FileEntry {
    Offset: i64,                     // offset to the file's data
    FileSize: i32,                   // size of the filedata within the archive
    Timestamp: u32,                  // 32-bit timestamp (seconds since 1970)
    Checksum: u32,                   // checksum
    Unknown4: u32,                   // Unknown
    Unknown5: u16,                   // Unknown
    Unknown6: u16,                   // Unknown
    Id: i32,                         // Id
}
impl IStruct for FileEntry { const Struct: (&'static str, usize) = ("<qiIIIHHi", 32); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct AttributeEntry {
    PathId: i32,                     // Data ID of the file's path
    ExcerptId: i32,                  // Data ID of a data excerpt, or -1 if there is none
    UncompressedSize: u32,           // Size of the data after decompression, or 0 if the file is not compressed
    Flags: u32,                      // Flags
}
impl IStruct for AttributeEntry { const Struct: (&'static str, usize) = ("<iiII", 16); }

pub struct Binary_Hogg;

impl Binary_Hogg {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Hogg));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Hogg {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;

            // read header
            let header = r.readS::<Header>()?;
            let magic = header.Magic;
            let version = header.Version;
            let operationJournalSection = header.OperationJournalSection;
            let fileEntrySection = header.FileEntrySection;
            let attributeEntrySection = header.AttributeEntrySection;
            let fileJournalSection = header.FileJournalSection;
            if magic != MAGIC { return Err(bad("BAD MAGIC")); }
            if version < 10 || version > 11 { return Err(bad("BAD Version")); }
            if operationJournalSection > 1024 { return Err(bad("BAD Journal")); }
            if fileEntrySection != attributeEntrySection << 1 { return Err(bad("data entry / compression info section size mismatch")); }
            let numFiles = (attributeEntrySection >> 4) as i32;

            // skip journals
            r.skip(operationJournalSection as i64)?;
            let fileJournalPosition = r.tell()?;
            r.skip(fileJournalSection as i64)?;

            // read files
            let fileEntries = r.readSArray::<FileEntry>(numFiles as usize, 0)?;
            let attributeEntries = r.readSArray::<AttributeEntry>(numFiles as usize, 0)?;
            let mut files = vec![FileSource::default(); numFiles as usize];
            for i in 0..files.len() {
                let s = fileEntries[i];
                let a = attributeEntries[i];
                let id = s.Id;
                let offset = s.Offset;
                let fileSize = s.FileSize;
                let uncompressedSize = a.UncompressedSize;
                files[i] = FileSource {
                    id,
                    offset,
                    fileSize: fileSize as i64,
                    packedSize: uncompressedSize as i64,
                    compressed: if uncompressedSize > 0 { 1 } else { 0 },
                    ..Default::default()
                };
            }

            // read "Datalist" file
            let dataListFile = files[0].clone();
            if dataListFile.id != 0 || dataListFile.fileSize == -1 { return Err(bad("BAD DataList")); }
            let mut fileAttribs: HashMap<i32, Vec<u8>> = HashMap::new();
            let dataListArc = Arc::new(dataListFile);
            let mut r2 = self.readData(source, Some(&mut *r), &dataListArc, &Tag::None).await?
                .ok_or_else(|| Error::new(ErrorKind::NotFound, "DataList"))?;
            if r2.readUInt32()? != 0 { return Err(bad("BAD DataList")); }
            let count = r2.readInt32()?;
            for i in 0..count {
                let n = r2.readUInt32()?;
                fileAttribs.insert(i, r2.readBytes(n as usize)?);
            }

            // read file journal
            r.seek(SeekFrom::Start(fileJournalPosition))?;
            let fileJournalHeader = r.readS::<FileJournalHeader>()?;
            let size = fileJournalHeader.Size;
            let endPosition = r.tell()? + size as u64;
            while r.tell()? < endPosition {
                let action = r.readByte()?;
                let targetId = r.readInt32()?;
                match action {
                    1 => {
                        let n = r.readUInt32()?;
                        fileAttribs.insert(targetId, r.readBytes(n as usize)?);
                    }
                    2 => { fileAttribs.remove(&targetId); }
                    _ => {}
                }
            }

            // assign file path
            let parent = source.base.this().downcastBinaryArchive().ok_or_else(|| bad("source"))?;
            let mut listed = Vec::with_capacity(files.len());
            for i in 0..files.len() {
                let mut file = files[i].clone();
                let pathId = attributeEntries[i].PathId;
                let attrib = fileAttribs.get(&pathId).ok_or_else(|| Error::new(ErrorKind::InvalidInput, "KeyNotFoundException"))?;
                if attrib.is_empty() { return Err(Error::new(ErrorKind::InvalidInput, "IndexOutOfRangeException")); }
                file.path = ascii(&attrib[..attrib.len() - 1]);
                let path = file.path.clone();
                let mut arcFile = Arc::new(file);
                if path.len() >= 5 && path[path.len() - 5..].eq_ignore_ascii_case(".hogg") {
                    let sub = SubArchive::new(&parent, Some(arcFile.clone()), &path, Tag::None, Binary_Hogg::current());
                    let mut owned = (*arcFile).clone();
                    owned.arc = Some(sub);
                    arcFile = Arc::new(owned);
                }
                listed.push(arcFile);
            }

            // remove filesize of -1 and file 0
            source.setFiles(Some(listed.into_iter().filter(|x| x.fileSize != -1 && x.id != 0).collect()));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            r.seek(SeekFrom::Start(file.offset as u64))?;
            let body = if file.compressed != 0 {
                r.decompressZlib(file.packedSize as i32, file.fileSize as i32, false)?
            } else {
                r.readBytes(file.fileSize as usize)?
            };
            Ok(Some(Box::new(Cursor::new(body)) as Stream))
        })
    }
}

// #endregion

// #region Binary_MSet

pub struct Binary_MSet;

impl Binary_MSet {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        unported("Binary_MSet")
    }
}

// #endregion

// #region Binary_Tex

pub struct Binary_Tex;

impl Binary_Tex {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        unported("Binary_Tex")
    }
}

// #endregion
