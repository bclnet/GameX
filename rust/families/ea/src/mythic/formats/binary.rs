// PORT-SOURCE: Families/GameX.EA/Formats/Binary.Mythic.cs
// PORT-SHA: unstamped
// PORT-STATUS: partial
//
// Ported: Binary_Crf constructor, Header, RealmInfo, and GetInfoNodes.
// Binary_Mpk MAGIC, MPK_File, Read, and ReadData.
// C# `[^0]` on the strings index is one past the last element and throws;
// that index is kept. ITransformAsset is not in this file.

use std::io::{self, Cursor, Error, ErrorKind, Seek, SeekFrom};
use std::sync::{Arc, LazyLock};
use std::time::{Duration, SystemTime, UNIX_EPOCH};
use bytemuck::{Pod, Zeroable};
use gamex::binary::{ArcBinary, Archive, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};
use gamex_uncore::formats::compression::Compression;
use openx_poly::prelude::{BinaryReaderExt, IStruct};
use openx_poly::system::unsafe_x::FixedAStringScan;
use openx_vfx::vfx::VfsRead;

fn reader<'a>(r: Option<&'a mut dyn VfsRead>) -> io::Result<&'a mut dyn VfsRead> {
    r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))
}

fn ascii(bytes: &[u8]) -> String {
    bytes.iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect()
}

fn slice(s: &str, start: i32, end: i32) -> io::Result<String> {
    if start < 0 || end < start { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
    let start = start as usize;
    let end = end as usize;
    if end > s.len() { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
    Ok(s[start..end].to_string())
}

/// C# `new DateTime((long)ticks)`. `None` is `default(DateTime)`.
/// Windows `SystemTime` cannot hold every C# tick before the Unix epoch, so an
/// unrepresentable value stays `None` and the file row is still listed.
fn dateFromTicks(ticks: i64) -> Option<SystemTime> {
    if ticks == 0 { return None; }
    const UNIX_TICKS: i64 = 621_355_968_000_000_000;
    let unixTicks = ticks - UNIX_TICKS;
    let nanos = unixTicks.unsigned_abs().checked_mul(100)?;
    if unixTicks >= 0 { UNIX_EPOCH.checked_add(Duration::from_nanos(nanos)) }
    else { UNIX_EPOCH.checked_sub(Duration::from_nanos(nanos)) }
}

// #region Binary_Crf

pub struct Binary_Crf {
    #[allow(dead_code)]
    strings: Vec<String>,
}

impl Binary_Crf {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            Ok(Tag::Info(Arc::new(Self::new(r)?)))
        })
    }

    // #region Headers

    //const uint MW_BSAHEADER_FILEID = 0x00000100; // Magic for Morrowind BSA

    // #endregion

    pub fn new(r: &mut Stream) -> io::Result<Self> {
        let magic = r.readUInt32()?;
        if magic != 0x66 && magic != 0x67 { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
        let header = r.readS::<Header>()?;
        //if (header.Version != magic) throw new FormatException("BAD MAGIC");
        r.seek(SeekFrom::Start(header.StringsOffset as u64))?;
        let stringsData = r.readFAString(header.StringsBlockSize as usize)?
            .ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: stringsData"))?;
        let stringsIndexTable = r.readPArray::<u32>("I", header.StringsCount as usize)?;
        let mut strings = Vec::new();
        for x in 1..header.StringsCount as usize {
            let start = stringsIndexTable[x - 1] as i32;
            let end = stringsIndexTable[x] as i32 - stringsIndexTable[x - 1] as i32 - 1;
            strings.push(slice(&stringsData, start, end)?);
        }
        // C# `[^0]` is index StringsCount, one past the last element.
        let lastStart = *stringsIndexTable.get(header.StringsCount as usize)
            .ok_or_else(|| Error::new(ErrorKind::InvalidInput, "IndexOutOfRangeException"))? as i32;
        let lastIndex = *stringsIndexTable.last()
            .ok_or_else(|| Error::new(ErrorKind::InvalidInput, "IndexOutOfRangeException"))? as i32;
        let lastEnd = header.StringsBlockSize as i32 - 3 - lastIndex;
        strings.push(slice(&stringsData, lastStart, lastEnd)?);
        Ok(Self { strings })
    }
}

impl IHaveMetaInfo for Binary_Crf {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![MetaInfo::new(Some("BinaryPak".into()), Tag::None, vec![
            //new($"Type: {Type}"),
        ], false)]
    }
}

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct RealmInfo {
    RecipeCount: u32,
    CategoryCount: u32,
    RecipeListOffset: u32,
    CategoryListOffset: u32,
    ProfessionListOffset: u32,
}
impl IStruct for RealmInfo { const Struct: (&'static str, usize) = ("<5I", 20); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct Header {
    Version: u32,
    StringsBlockSize: u32,
    StringsCount: u32,
    StringsOffset: u32,
    Realm0: RealmInfo,
    Realm1: RealmInfo,
    Realm2: RealmInfo,
}
impl IStruct for Header { const Struct: (&'static str, usize) = ("<19I", 76); }

// #endregion

// #region Binary_Mpk

pub struct Binary_Mpk;

impl Binary_Mpk {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Mpk));
        CURRENT.clone()
    }
}

const MAGIC: u32 = 0x4b41504d;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct MPK_File {
    FileName: [u8; 256],
    CreatedDate: u64,
    Unknown1: u32,
    FileSize: u32,
    Offset: u32,
    PackedSize: u32,
    Unknown2: u32,
}
impl IStruct for MPK_File { const Struct: (&'static str, usize) = ("<256sQ5I", 284); }

impl ArcBinary for Binary_Mpk {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = reader(r)?;
            let magic = r.readUInt32()?;
            if magic != MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
            r.seek(SeekFrom::Start(21))?;
            let tagBytes = r.decompressZlibStream(false)?;
            *source.base.tag.lock().unwrap_or_else(|p| p.into_inner()) = Tag::Str(ascii(&tagBytes)); // tag: ArchiveName
            let files = r.decompressZlibStream(false)?;
            let baseOffset = r.tell()?;
            let mut s = Cursor::new(files.as_slice());
            let rows = s.readSArray::<MPK_File>(files.len() / 284, 0)?;
            source.setFiles(Some(rows.into_iter().map(|f| Arc::new(FileSource {
                path: FixedAStringScan(&f.FileName, 256),
                offset: (baseOffset + f.Offset as u64) as i64,
                packedSize: f.PackedSize as i64,
                fileSize: f.FileSize as i64,
                date: dateFromTicks(f.CreatedDate.wrapping_mul(1_000_000) as i64),
                ..Default::default()
            })).collect()));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = reader(r)?;
            r.seek(SeekFrom::Start(file.offset as u64))?;
            let bytes = r.decompressZlib(file.packedSize as i32, file.fileSize as i32, false)?;
            Ok(Some(Box::new(Cursor::new(bytes)) as Stream))
        })
    }
}

// #endregion
