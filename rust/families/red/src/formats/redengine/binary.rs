// PORT-SOURCE: Families/GameX.Red/Formats/RedEngine/Binary.cs
// PORT-STATUS: partial
//
// Ported: Binary_Red.Read for KEY, BIFF, DZIP, BUNDLE, RDAR, and .cache
// (texture, CS3W, and the unnamed packed header). ReadData for BIFF, the
// BUNDLE zlib and stored arms, RDAR stored sectors, and texture.cache DDS.
// KEY lists each BIF whose path exists as a SubArchive. BIFF, DZIP, BUNDLE,
// RDAR, and texture.cache set Files. CS3W and the other .cache branch read
// the header C# reads and leave Files unset.
//
// Not ported:
// - CP77.Hashes. rust/core/resource/src/red/cp77.rs is a todo stub, so an
//   RDAR row is named {hash:X2}.bin. No hash dictionary is invented.
// - DZIP ReadData calls DecompressLzf. Uncore's Rust Compression has no Lzf.
// - BUNDLE compressed 2, 3, 4, and 5 call Snappy, Doboz, and Lz4. Those
//   decompressors are not in Uncore's Rust Compression.
// - RDAR sectors whose PhysicalSize differs from VirtualSize call
//   DecompressOodle. That decompressor is not in Uncore's Rust Compression.
// - C# BUNDLE_HeaderFile.Struct and CACHE_TEX_HeaderFile.Struct store
//   sizeof of the parent header (12 and 20). ReadS uses that size. This
//   port reads the packed field size the pattern names (320 and 52).

use std::collections::{HashMap, HashSet};
use std::io::{self, Cursor, Error, ErrorKind, Seek, SeekFrom, Write};
use std::path::{Path, PathBuf};
use std::sync::atomic::Ordering;
use std::sync::{Arc, LazyLock};
use bytemuck::{Pod, Zeroable};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, SubArchive, Task};
use gamex::meta::{directoryName, extension, fileName, FileSource, Tag};
use gamex_uncore::formats::compression::Compression;
use openx_gfx::gfx_texture::{D3D10_RESOURCE_DIMENSION, DDSCAPS, DDSCAPS2, DDSD, DDPF, DDS_HEADER, DDS_HEADER_DXT10, DDS_PIXELFORMAT, DXGI_FORMAT, FourCC};
use openx_poly::log::Log;
use openx_poly::prelude::{BinaryReaderExt, IStruct};
use openx_vfx::vfx::VfsRead;

fn reader<'a>(r: Option<&'a mut dyn VfsRead>) -> io::Result<&'a mut dyn VfsRead> { r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r")) }
fn bad(msg: &str) -> Error { Error::new(ErrorKind::InvalidData, msg) }
fn range(name: &str, value: impl std::fmt::Display) -> Error { Error::new(ErrorKind::InvalidInput, format!("ArgumentOutOfRangeException: {name} {value}")) }

/// C# `UnsafeX.FixedAString`: ASCII, `?` above 0x7F, trailing NULs trimmed.
fn fixedAString(data: &[u8]) -> String {
    let end = data.iter().rposition(|&c| c != 0).map(|i| i + 1).unwrap_or(0);
    data[..end].iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect()
}

fn fileNameWithoutExtension(path: &str) -> String {
    let name = fileName(path);
    name.rfind('.').map(|i| name[..i].to_string()).unwrap_or(name)
}

fn writeU32(w: &mut impl Write, v: u32) -> io::Result<()> { w.write_all(&v.to_le_bytes()) }

fn writeDdsHeader(w: &mut impl Write, h: &DDS_HEADER) -> io::Result<()> {
    writeU32(w, h.dwSize)?;
    writeU32(w, h.dwFlags.bits())?;
    writeU32(w, h.dwHeight)?;
    writeU32(w, h.dwWidth)?;
    writeU32(w, h.dwPitchOrLinearSize)?;
    writeU32(w, h.dwDepth)?;
    writeU32(w, h.dwMipMapCount)?;
    for v in h.dwReserved1 { writeU32(w, v)?; }
    writeU32(w, h.ddspf.dwSize)?;
    writeU32(w, h.ddspf.dwFlags.bits())?;
    writeU32(w, h.ddspf.dwFourCC as u32)?;
    writeU32(w, h.ddspf.dwRGBBitCount)?;
    writeU32(w, h.ddspf.dwRBitMask)?;
    writeU32(w, h.ddspf.dwGBitMask)?;
    writeU32(w, h.ddspf.dwBBitMask)?;
    writeU32(w, h.ddspf.dwABitMask)?;
    writeU32(w, h.dwCaps.bits())?;
    writeU32(w, h.dwCaps2.bits())?;
    writeU32(w, h.dwCaps3)?;
    writeU32(w, h.dwCaps4)?;
    writeU32(w, h.dwReserved2)
}

fn emptyDdsHeader() -> DDS_HEADER {
    DDS_HEADER {
        dwSize: 0, dwFlags: DDSD::empty(), dwHeight: 0, dwWidth: 0, dwPitchOrLinearSize: 0, dwDepth: 0, dwMipMapCount: 0, dwReserved1: [0; 11],
        ddspf: DDS_PIXELFORMAT { dwSize: 0, dwFlags: DDPF::empty(), dwFourCC: FourCC::NONE, dwRGBBitCount: 0, dwRBitMask: 0, dwGBitMask: 0, dwBBitMask: 0, dwABitMask: 0 },
        dwCaps: DDSCAPS::empty(), dwCaps2: DDSCAPS2::empty(), dwCaps3: 0, dwCaps4: 0, dwReserved2: 0,
    }
}

// https://witcher.fandom.com/wiki/File_format
// https://witcher.fandom.com/wiki/Extracting_the_original_files
// https://witcher.fandom.com/wiki/Extracting_The_Witcher_2_files
// https://github.com/JLouis-B/RedTools
// https://github.com/yole/Gibbed.RED
// https://forums.cdprojektred.com/index.php?threads/tw2-tw3-redkit-tool-3d-models-converter.1043/page-2

// #region Binary_Red

/// Binary_Red
pub struct Binary_Red;

impl Binary_Red {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Red));
        CURRENT.clone()
    }
}

//class SubArchive : BinaryArchive
//{
//    public SubArchive(FamilyGame game, IFileSystem fileSystem, string filePath, object tag = null) : base(game, fileSystem, filePath, Instance, tag) => Open();
//}

// Headers : KEY/BIF (Witcher)
// #region Headers : KEY/BIF

// https://witcher.fandom.com/wiki/KEY_BIF_V1.1_format

const KEY_MAGIC: u32 = 0x2059454b;
const KEY_VERSION: u32 = 0x312e3156;

const BIFF_MAGIC: u32 = 0x46464942;
const BIFF_VERSION: u32 = 0x312e3156;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct KEY_Header {
    Version: u32,            // Version ("V1.1")
    NumFiles: u32,           // Number of entries in FILETABLE
    NumKeys: u32,            // Number of entries in KEYTABLE.
    NotUsed01: u32,          // Not used
    FilesOffset: u32,        // Offset to FILETABLE (0x440000).
    KeysOffset: u32,         // Offset to KEYTABLE.
    BuildYear: u32,          // Build year (less 1900).
    BuildDay: u32,           // Build day
    NotUsed02: [u8; 32],     // Not used
}
impl IStruct for KEY_Header { const Struct: (&'static str, usize) = ("<8i32c", 64); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct KEY_HeaderFile {
    FileSize: u32,           // BIF Filesize
    FileNameOffset: u32,     // Offset To BIF name
    FileNameSize: u32,       // Size of BIF name
}
impl IStruct for KEY_HeaderFile { const Struct: (&'static str, usize) = ("<3i", 12); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct KEY_HeaderKey {
    Name: [u8; 0x10],        // Null-padded string Resource Name (sans extension).
    ResourceType: u16,       // Resource Type
    ResourceId: u32,         // Resource ID
    Flags: u32,              // Flags (BIF index is in this value, (flags & 0xFFF00000) >> 20). The rest appears to define 'fixed' index.
}
impl KEY_HeaderKey {
    fn Id(&self) -> u32 { (self.Flags & 0xFFF00000) >> 20 } // BIF index
}
impl IStruct for KEY_HeaderKey { const Struct: (&'static str, usize) = ("<16sH2I", 26); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct BIFF_Header {
    Version: u32,            // Version ("V1.1")
    NumFiles: u32,           // Resource Count
    NotUsed01: u32,          // Not used
    FilesOffset: u32,        // Offset to RESOURCETABLE (0x14000000).
}
impl IStruct for BIFF_Header { const Struct: (&'static str, usize) = ("<4I", 16); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct BIFF_HeaderFile {
    FileId: u32,             // File ID
    Flags: u32,              // Flags (BIF index is now in this value, (flags & 0xFFF00000) >> 20). The rest appears to define 'fixed' index.
    FileOffset: u32,         // Offset to File Data.
    FileSize: u32,           // Size of File Data.
    FileType: u16,           // File Type
    NotUsed01: u16,          // Not used
}
impl IStruct for BIFF_HeaderFile { const Struct: (&'static str, usize) = ("<4I2H", 20); }

fn BIFF_FileTypes(fileType: u16) -> Option<&'static str> {
    Some(match fileType {
        0x0000 => "res", // Misc. GFF resources
        0x0001 => "bmp", // Microsoft Windows Bitmap
        0x0002 => "mve",
        0x0003 => "tga", // Targa Graphics Format
        0x0004 => "wav", // Wave

        0x0006 => "plt", // Bioware Packed Layer Texture
        0x0007 => "ini", // Windows INI
        0x0008 => "mp3", // MP3
        0x0009 => "mpg", // MPEG
        0x000A => "txt", // Text file
        0x000B => "xml",

        0x07D0 => "plh",
        0x07D1 => "tex",
        0x07D2 => "mdl", // Model
        0x07D3 => "thg",

        0x07D5 => "fnt", // Font

        0x07D7 => "lua", // Lua script source code
        0x07D8 => "slt",
        0x07D9 => "nss", // NWScript source code
        0x07DA => "ncs", // NWScript bytecode
        0x07DB => "mod", // Module
        0x07DC => "are", // Area (GFF)
        0x07DD => "set", // Tileset (unused in KOTOR?)
        0x07DE => "ifo", // Module information
        0x07DF => "bic", // Character sheet (unused)
        0x07E0 => "wok", // Walk-mesh
        0x07E1 => "2da", // 2-dimensional array
        0x07E2 => "tlk", // conversation file

        0x07E6 => "txi", // Texture information
        0x07E7 => "git", // Dynamic area information, game instance file, all area and objects that are scriptable
        0x07E8 => "bti",
        0x07E9 => "uti", // item blueprint
        0x07EA => "btc",
        0x07EB => "utc", // Creature blueprint

        0x07ED => "dlg", // Dialogue
        0x07EE => "itp", // tile blueprint pallet file
        0x07EF => "btt",
        0x07F0 => "utt", // trigger blueprint
        0x07F1 => "dds", // compressed texture file
        0x07F2 => "bts",
        0x07F3 => "uts", // sound blueprint
        0x07F4 => "ltr", // letter combo probability info
        0x07F5 => "gff", // Generic File Format
        0x07F6 => "fac", // faction file
        0x07F7 => "bte",
        0x07F8 => "ute", // encounter blueprint
        0x07F9 => "btd",
        0x07FA => "utd", // door blueprint
        0x07FB => "btp",
        0x07FC => "utp", // placeable object blueprint
        0x07FD => "dft", // default values file (text-ini)
        0x07FE => "gic", // game instance comments
        0x07FF => "gui", // GUI definition (GFF)
        0x0800 => "css",
        0x0801 => "ccs",
        0x0802 => "btm",
        0x0803 => "utm", // store merchant blueprint
        0x0804 => "dwk", // door walkmesh
        0x0805 => "pwk", // placeable object walkmesh
        0x0806 => "btg",

        0x0808 => "jrl", // Journal
        0x0809 => "sav", // Saved game (ERF)
        0x080A => "utw", // waypoint blueprint
        0x080B => "4pc",
        0x080C => "ssf", // sound set file

        0x080F => "bik", // movie file (bik format)
        0x0810 => "ndb", // script debugger file
        0x0811 => "ptm", // plot manager/plot instance
        0x0812 => "ptt", // plot wizard blueprint
        0x0813 => "ncm",
        0x0814 => "mfx",
        0x0815 => "mat",
        0x0816 => "mdb", // not the standard MDB, multiple file formats present despite same type
        0x0817 => "say",
        0x0818 => "ttf", // standard .ttf font files
        0x0819 => "ttc",
        0x081A => "cut", // cutscene? (GFF)
        0x081B => "ka",  // karma file (XML)
        0x081C => "jpg", // jpg image
        0x081D => "ico", // standard windows .ico files
        0x081E => "ogg", // ogg vorbis sound file
        0x081F => "spt",
        0x0820 => "spw",
        0x0821 => "wfx", // woot effect class (XML)
        0x0822 => "ugm", // 2082 ?? [textures00.bif]
        0x0823 => "qdb", // quest database (GFF v3.38)
        0x0824 => "qst", // quest (GFF)
        0x0825 => "npc", // spawn point? (GFF)
        0x0826 => "spn",
        0x0827 => "utx",
        0x0828 => "mmd",
        0x0829 => "smm",
        0x082A => "uta", // uta (GFF)
        0x082B => "mde",
        0x082C => "mdv",
        0x082D => "mda",
        0x082E => "mba",
        0x082F => "oct",
        0x0830 => "bfx",
        0x0831 => "pdb",
        0x0832 => "TheWitcherSave",
        0x0833 => "pvs",
        0x0834 => "cfx",
        0x0835 => "luc", // compiled lua script

        0x0837 => "prb",
        0x0838 => "cam",
        0x0839 => "vds",
        0x083A => "bin",
        0x083B => "wob",
        0x083C => "api",
        0x083D => "properties",
        0x083E => "png",

        0x270B => "big",

        0x270D => "erf", // Encapsulated Resource Format
        0x270E => "bif",
        0x270F => "key",
        _ => return None,
    })
}

struct KeyTag {
    keys: HashMap<(u32, u32), String>,
    bifId: u32,
}

// #endregion

// Headers : DZIP (Witcher 2)
// #region Headers : DZIP

const DZIP_MAGIC: u32 = 0x50495a44;
const DZIP_VERSION: u32 = 0x50495a44;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct DZIP_Header {
    Version: u32,            //
    NumFiles: u32,           //
    Unk02: u32,              //
    FilesPosition: u64,      //
    Hash: u64,               //
}
impl IStruct for DZIP_Header { const Struct: (&'static str, usize) = ("<3I2Q", 28); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct DZIP_HeaderFile {
    Timestamp: u64,          //
    FileSize: u64,           //
    Position: u64,           //
    PackedSize: u64,         //
}
impl IStruct for DZIP_HeaderFile { const Struct: (&'static str, usize) = ("<4Q", 32); }

// #endregion

// Headers : BUNDLE (Witcher 3)
// #region Headers : BUNDLE

const BUNDLE_MAGIC: u32 = 0x41544f50; const BUNDLE_MAGIC2: u32 = 0x30374f54; // POTATO70

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct BUNDLE_Header {
    FileSize: u32,           //
    NotUsed01: u32,          //
    DataPosition: u32,       //
}
impl BUNDLE_Header {
    fn NumFiles(&self) -> i32 { (self.DataPosition / 320) as i32 }
}
impl IStruct for BUNDLE_Header { const Struct: (&'static str, usize) = ("<3I", 12); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct BUNDLE_HeaderFile {
    Name: [u8; 0x100],       //
    Hash: [u8; 16],          //
    NotUsed01: u32,          //
    FileSize: u32,           //
    PackedSize: u32,         //
    FilePosition: u32,       //
    Timestamp: u64,          //
    NotUsed02: [u8; 16],     //
    NotUsed03: u32,          //
    Compressed: u32,         //
}
impl IStruct for BUNDLE_HeaderFile { const Struct: (&'static str, usize) = ("<256s16s4IQ16c2I", 320); }

// #endregion

// Headers : CACHE:Texture (Witcher 3)
// #region Headers : CACHE:Texture
// https://github.com/hhrhhr/Lua-utils-for-Witcher-3

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct CACHE_TEX_Header {
    NumFiles: u32,           // number of textures
    NamesSize: u32,          // names
    ChunksSize: u32,         // relative offsets of packed chunks (* 4 bytes)
    Unk1: u32,               // const 1415070536
    Unk2: u32,               // const 6
}
impl IStruct for CACHE_TEX_Header { const Struct: (&'static str, usize) = ("<5I", 20); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct CACHE_TEX_HeaderFile {
    Id: u32,                 // 01:crc or id??
    FileNameOffset: u32,     // 02:filename, start offset in block2
    StartOffset: u32,        // 03:* 4096 = start offset, first chunk
    PackedSize: u32,         // 04:packed size (all cunks)
    FileSize: u32,           // 05:unpacked size
    Bpp: u32,                // 06:Bpp // bpp? always 16
    Width: u16,              // 07:width
    Height: u16,             // 08:height
    NumMips: u16,            // 09:mips
    Caps: u16,               // 10:1/6/N, single, cubemaps, arrays
    ChunkStartIndex: u32,    // 11:offset in block1, second packed chunk
    T12: u32,                // 12:the number of remaining packed chunks
    T13: u32,                // 13:????
    T14: u32,                // 14:????
    Format: u8,              // 15:0-????, 7-DXT1, 8-DXT5, 10-????, 13-DXT3, 14-ATI1, 15-????, 253-RGBA
    T16: u8,                 // 16:3-cubemaps, 4-texture, 0-???
    T17: u16,                // 17:0/1 ???
}
impl CACHE_TEX_HeaderFile {
    fn HasSkip(&self) -> bool { self.Caps == 6 && (self.Format == 253 || self.Format == 0) }
    fn HasCubemap(&self) -> bool { (self.T16 == 3 || self.T16 == 0) && self.Caps == 6 }
}
impl IStruct for CACHE_TEX_HeaderFile { const Struct: (&'static str, usize) = ("<6I4H4I2cH", 52); }

// #endregion

// Headers : CACHE:CS3W (Witcher 3)
// #region Headers : CACHE:CS3W

const CS3W_MAGIC: u32 = 0x57335343;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct CACHE_CS3W_Header {
    NotUsed01: u64,          // Not used
    InfoPosition: u64,       // Offset to Info
    NumFiles: u64,           // Number of entries in FILETABLE
    NameOffset: u64,         // Offset to Names
    NameSize: u64,           // Size of to Names
}
impl IStruct for CACHE_CS3W_Header { const Struct: (&'static str, usize) = ("<5Q", 40); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct CACHE_CS3W_HeaderV1 {
    NotUsed01: u64,          // Not used
    InfoPosition: u32,       // Offset to Info
    NumFiles: u32,           // Number of entries in FILETABLE
    NameOffset: u32,         // Offset to Names
    NameSize: u32,           // Size of to Names
}
impl CACHE_CS3W_HeaderV1 {
    fn ToHeader(&self) -> CACHE_CS3W_Header {
        CACHE_CS3W_Header {
            NotUsed01: self.NotUsed01,
            InfoPosition: self.InfoPosition as u64,
            NumFiles: self.NumFiles as u64,
            NameOffset: self.NameOffset as u64,
            NameSize: self.NameSize as u64,
        }
    }
}
impl IStruct for CACHE_CS3W_HeaderV1 { const Struct: (&'static str, usize) = ("<Q4I", 24); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct CS3W_HeaderFileV1 {
    NamePosition: u32,       //
    Position: u32,           //
    Size: u32,               //
}
impl IStruct for CS3W_HeaderFileV1 { const Struct: (&'static str, usize) = ("<3I", 12); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct CS3W_HeaderFileV2 {
    NamePosition: u64,       //
    Position: u64,           //
    Size: u64,               //
}
impl IStruct for CS3W_HeaderFileV2 { const Struct: (&'static str, usize) = ("<3Q", 24); }

// #endregion

// Headers : RDAR (Cyberpunk 2077)
// #region Headers : RDAR

const RDAR_MAGIC: u32 = 0x52414452; // RDAR

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct RDAR_Header {
    Version: u32,
    TableOffset: u64,
    TableSize: u64,
    Unk3: u64,
    FileSize: u64,
}
impl IStruct for RDAR_Header { const Struct: (&'static str, usize) = ("<I4Q", 36); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct RDAR_HeaderTable {
    Num: u32,
    Size: u32,
    Checksum: u64,
    Table1Count: u32,
    Table2Count: u32,
    Table3Count: u32,
}
impl IStruct for RDAR_HeaderTable { const Struct: (&'static str, usize) = ("<2IQ3I", 28); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct RDAR_HeaderFile {
    NameHash64: u64,
    DateTime: i64,
    FileFlags: u32,
    FirstDataSector: u32,
    NextDataSector: u32,
    FirstUnkIndex: u32,
    NextUnkIndex: u32,
    SHA1Hash: [u8; 0x14],
}
impl IStruct for RDAR_HeaderFile { const Struct: (&'static str, usize) = ("<Qq5I20c", 56); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct RDAR_HeaderOffset {
    Offset: u64,
    PhysicalSize: u32,
    VirtualSize: u32,
}
impl IStruct for RDAR_HeaderOffset { const Struct: (&'static str, usize) = ("<Q2I", 16); }

struct RdarTag {
    startIndex: u32,
    nextIndex: u32,
    offsets: Vec<RDAR_HeaderOffset>,
}

// #endregion

// https://zenhax.com/viewtopic.php?t=3954
// https://forums.cdprojektred.com/index.php?threads/modding-the-witcher-3-a-collection-of-tools-you-need.64557/
// https://github.com/rfuzzo/CP77Tools

impl ArcBinary for Binary_Red {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = reader(r)?;
            readRed(source, r)
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = reader(r)?;
            readRedData(source, r, file)
        })
    }
}

fn readRed(source: &BinaryArchive, r: &mut dyn VfsRead) -> io::Result<()> {
    let fileNameWithoutExtension = fileNameWithoutExtension(&source.base.binPath);
    let extension = extension(&source.base.binPath);
    let magic = r.readUInt32()?;
    source.magic.store(magic, Ordering::Relaxed);
    // KEY
    match magic {
        KEY_MAGIC => { // Signature("KEY ")
            let header: KEY_Header = r.readS()?;
            if header.Version != KEY_VERSION { return Err(bad("BAD MAGIC")); }
            source.version.store(header.Version, Ordering::Relaxed);

            // parts
            r.seek(SeekFrom::Start(header.FilesOffset as u64))?;
            let headerFileRows = r.readSArray::<KEY_HeaderFile>(header.NumFiles as usize, 0)?;
            let mut headerFiles = Vec::with_capacity(headerFileRows.len());
            for s in headerFileRows {
                r.seek(SeekFrom::Start(s.FileNameOffset as u64))?;
                let path = r.readFAString(s.FileNameSize as usize)?.unwrap_or_default();
                headerFiles.push((s, path));
            }
            r.seek(SeekFrom::Start(header.KeysOffset as u64))?;
            let headerKeyRows = r.readSArray::<KEY_HeaderKey>(header.NumKeys as usize, 0)?;
            let mut headerKeys = HashMap::new();
            for s in headerKeyRows {
                let key = (s.Id(), s.ResourceId);
                if headerKeys.contains_key(&key) { return Err(bad("An item with the same key has already been added.")); }
                headerKeys.insert(key, fixedAString(&s.Name));
            }

            // combine
            let sourceName = &source.base.name;
            let mut chars = sourceName.chars();
            let c0 = chars.next().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "IndexOutOfRangeException"))?;
            let c1 = chars.next().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "IndexOutOfRangeException"))?;
            let voiceKey = c0 == 'M' && c1.is_numeric();
            let dir = directoryName(&source.base.binPath);
            let parent = source.base.this().downcastBinaryArchive().ok_or_else(|| bad("source"))?;
            let mut files = Vec::new();
            for i in 0..header.NumFiles as usize {
                let (file, path) = &headerFiles[i];
                let leaf = if !voiceKey { path.clone() } else { format!("voices\\{path}") };
                let subPath = if dir.is_empty() { PathBuf::from(&leaf) } else { Path::new(dir).join(&leaf) };
                if !subPath.is_file() { continue; }
                let subPath = subPath.to_string_lossy().into_owned();
                files.push(Arc::new(FileSource {
                    path: path.clone(),
                    fileSize: file.FileSize as i64,
                    arc: Some(SubArchive::new(&parent, None, &subPath, Tag::Any(Arc::new(KeyTag { keys: headerKeys.clone(), bifId: i as u32 })), Binary_Red::current())),
                    ..Default::default()
                }));
            }
            source.setFiles(Some(files));
            Ok(())
        }
        // BIFF
        BIFF_MAGIC => { // Signature("BIFF")
            let tag = source.base.tag.lock().unwrap_or_else(|p| p.into_inner()).clone();
            let tag = tag.asAny().and_then(|z| z.downcast_ref::<KeyTag>()).ok_or_else(|| bad("BIFF files can only be processed through KEY files"))?;
            let header: BIFF_Header = r.readS()?;
            if header.Version != BIFF_VERSION { return Err(bad("BAD MAGIC")); }
            source.version.store(header.Version, Ordering::Relaxed);

            // files
            r.seek(SeekFrom::Start(header.FilesOffset as u64))?;
            let headerFiles = r.readSArray::<BIFF_HeaderFile>(header.NumFiles as usize, 0)?;
            let mut files2 = Vec::new();
            for i in 0..header.NumFiles as usize {
                let headerFile = headerFiles[i];
                // Curiously the last resource entry of djinni.bif seem to be missing
                if headerFile.FileId > i as u32 { continue; }
                let key = tag.keys.get(&(tag.bifId, headerFile.FileId)).cloned().unwrap_or_else(|| format!("{i}"));
                let path = match BIFF_FileTypes(headerFile.FileType) {
                    Some(z) => format!("{key}.{z}"),
                    None => key,
                }.replace('\\', "/");
                files2.push(Arc::new(FileSource {
                    path,
                    fileSize: headerFile.FileSize as i64,
                    offset: headerFile.FileOffset as i64,
                    ..Default::default()
                }));
            }
            source.setFiles(Some(files2));
            Ok(())
        }
        // DZIP
        DZIP_MAGIC => { // Signature("DZIP")
            let header: DZIP_Header = r.readS()?;
            if header.Version < 2 { return Err(bad("unsupported version")); }
            source.version.store(DZIP_VERSION, Ordering::Relaxed);
            let mut cryptKey = source.base.tag.lock().unwrap_or_else(|p| p.into_inner()).asAny().and_then(|z| z.downcast_ref::<u64>().copied());
            r.seek(SeekFrom::Start(header.FilesPosition))?;
            let mut hash = 0x00000000FFFFFFFFu64;
            let mut files = Vec::with_capacity(header.NumFiles as usize);
            for _ in 0..header.NumFiles {
                let path = if cryptKey.is_none() {
                    r.readL16UString(0, false)?.unwrap_or_default()
                } else {
                    let mut crypt = cryptKey.unwrap();
                    let n = r.readUInt16()? as usize;
                    let mut pathBytes = r.readBytes(n)?;
                    for j in 0..pathBytes.len() { pathBytes[j] ^= (crypt >> (j % 8)) as u8; crypt = crypt.wrapping_mul(0x00000100000001B3); }
                    cryptKey = Some(crypt);
                    let nameBytesLength = pathBytes.len().saturating_sub(1);
                    let take = if !pathBytes.is_empty() && pathBytes[nameBytesLength] == 0 { nameBytesLength } else { pathBytes.len() };
                    pathBytes[..take].iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect()
                };
                let headerFile: DZIP_HeaderFile = r.readS()?;
                files.push(Arc::new(FileSource {
                    path: path.replace('\\', "/"),
                    compressed: 1,
                    packedSize: headerFile.PackedSize as i64,
                    fileSize: headerFile.FileSize as i64,
                    offset: headerFile.Position as i64,
                    ..Default::default()
                }));
                // build digest
                if !path.is_empty() {
                    for ch in path.encode_utf16() { hash ^= (ch as u8) as u64; hash = hash.wrapping_mul(0x00000100000001B3); }
                    hash ^= path.encode_utf16().count() as u64; hash = hash.wrapping_mul(0x00000100000001B3);
                }
                hash ^= headerFile.Timestamp; hash = hash.wrapping_mul(0x00000100000001B3);
                hash ^= headerFile.FileSize; hash = hash.wrapping_mul(0x00000100000001B3);
                hash ^= headerFile.Position; hash = hash.wrapping_mul(0x00000100000001B3);
                hash ^= headerFile.PackedSize; hash = hash.wrapping_mul(0x00000100000001B3);
            }
            if hash != header.Hash { return Err(bad("bad entry table hash (wrong cdkey for DLC archives?)")); }
            source.setFiles(Some(files));
            Ok(())
        }
        // BUNDLE
        BUNDLE_MAGIC => { // Signature("POTATO70")
            if r.readUInt32()? != BUNDLE_MAGIC2 { return Err(bad("BAD MAGIC")); }
            let header: BUNDLE_Header = r.readS()?;
            source.version.store(BUNDLE_MAGIC, Ordering::Relaxed);

            // files
            r.seek(SeekFrom::Start(0x20))?;
            let headerFiles = r.readSArray::<BUNDLE_HeaderFile>(header.NumFiles() as usize, 0)?;
            let mut files = Vec::with_capacity(headerFiles.len());
            for headerFile in headerFiles {
                files.push(Arc::new(FileSource {
                    path: fixedAString(&headerFile.Name).replace('\\', "/"),
                    compressed: headerFile.Compressed as i32,
                    fileSize: headerFile.FileSize as i64,
                    packedSize: headerFile.PackedSize as i64,
                    offset: headerFile.FilePosition as i64,
                    ..Default::default()
                }));
            }
            source.setFiles(Some(files));
            Ok(())
        }
        // RDAR (.archive)
        RDAR_MAGIC => { // Signature("RDAR")
            let hashLookup: HashMap<u64, String> = HashMap::new(); // CP77.Hashes is a todo stub
            let header: RDAR_Header = r.readS()?;
            if header.Version != 12 { return Err(bad("unsupported version")); }
            source.version.store(RDAR_MAGIC, Ordering::Relaxed);
            r.seek(SeekFrom::Start(header.TableOffset))?;
            let headerTable: RDAR_HeaderTable = r.readS()?;
            let headerFiles = r.readSArray::<RDAR_HeaderFile>(headerTable.Table1Count as usize, 0)?;
            let headerOffsets = r.readSArray::<RDAR_HeaderOffset>(headerTable.Table2Count as usize, 0)?;
            //var headerHashs = r.ReadPArray<ulong>("Q", (int)headerTable.Table3Count);
            let mut files2 = Vec::new();
            let mut nameHashs = HashSet::new();
            for i in 0..headerFiles.len() {
                let headerFile = headerFiles[i];
                let hash = headerFile.NameHash64;
                if nameHashs.contains(&hash) { Log::info(&format!("File already added in Query {}: hash {hash}, idx {i}", source.base.binPath)); continue; }
                nameHashs.insert(hash);
                files2.push(Arc::new(FileSource {
                    path: hashLookup.get(&hash).map(|z| z.replace('\\', "/")).unwrap_or_else(|| format!("{hash:02X}.bin")),
                    tag: Tag::Any(Arc::new(RdarTag { startIndex: headerFile.FirstDataSector, nextIndex: headerFile.NextDataSector, offsets: headerOffsets.clone() })),
                    ..Default::default()
                }));
            }
            source.setFiles(Some(files2));
            Ok(())
        }
        _ => {
            // CACHE
            if extension == ".cache" {
                if fileNameWithoutExtension == "texture" {
                    source.version.store('T' as u32, Ordering::Relaxed);
                    let length = r.seek(SeekFrom::End(0))?;
                    r.seek(SeekFrom::Start(length - 20))?;
                    let header: CACHE_TEX_Header = r.readS()?;
                    let unk1 = header.Unk1;
                    let unk2 = header.Unk2;
                    debug_assert_eq!(unk1, 1415070536);
                    debug_assert_eq!(unk2, 6);
                    let offset = 20 + 12 + (header.NumFiles * 52) + header.NamesSize + (header.ChunksSize * 4);
                    r.seek(SeekFrom::Start(length - offset as u64))?;

                    // check block
                    let headerChunks = r.readPArray::<u32>("I", header.ChunksSize as usize)?;
                    *source.base.tag.lock().unwrap_or_else(|p| p.into_inner()) = Tag::Any(Arc::new(headerChunks));

                    // name block
                    let mut filePaths = Vec::with_capacity(header.NumFiles as usize);
                    for _ in 0..header.NumFiles { filePaths.push(r.readVAString(1000, 0, None)?); }

                    // file block
                    let headerFiles = r.readSArray::<CACHE_TEX_HeaderFile>(header.NumFiles as usize, 0)?;
                    let mut files = Vec::with_capacity(header.NumFiles as usize);
                    for i in 0..header.NumFiles as usize {
                        files.push(Arc::new(FileSource {
                            path: filePaths[i].replace('\\', "/"),
                            offset: headerFiles[i].StartOffset as i64,
                            packedSize: headerFiles[i].PackedSize as i64,
                            fileSize: headerFiles[i].FileSize as i64,
                            tag: Tag::Any(Arc::new(headerFiles[i])),
                            ..Default::default()
                        }));
                    }
                    source.setFiles(Some(files));
                } else if magic == CS3W_MAGIC {
                    let version = r.readUInt32()?;
                    let header = if version >= 2 {
                        r.readS::<CACHE_CS3W_Header>()?
                    } else {
                        r.readS::<CACHE_CS3W_HeaderV1>()?.ToHeader()
                    };
                    r.seek(SeekFrom::Start(header.NameOffset))?;
                    let _name = r.readFAString(header.NameSize as usize)?;
                } else {
                    r.seek(SeekFrom::Start(0))?;
                    let mut packedSize = r.readUInt32()?;
                    if packedSize == 0 { packedSize = r.readUInt32()? << 4; }
                    let _fileSize = r.readUInt32()?;
                    let _type = r.readByte()?;
                }
                Ok(())
            } else { Err(bad(&format!("Unknown File Type {magic}"))) }
        }
    }
}

#[repr(u32)]
#[derive(Clone, Copy, PartialEq, Eq)]
pub enum FORMAT {
    RGB = 0,        // RGBA = RGB

    // DX9 formats
    DXT1 = 1,       // BC1 = DXT1
    DXT1a = 2,      // DXT1 with binary alpha. BC1a = DXT1a
    DXT3 = 3,       // BC2 = DXT3
    DXT5 = 4,       // BC3 = DXT5
    DXT5n = 5,      // Compressed HILO: R = 1, G = y, B = 0, A = x. BC3n = DXT5n

    // DX10 formats
    BC4 = 6,        // ATI1
    BC5 = 7,        // 3DC, ATI2
}

fn readRedData(source: &BinaryArchive, r: &mut dyn VfsRead, file: &Arc<FileSource>) -> io::Result<Option<Stream>> {
    r.seek(SeekFrom::Start(file.offset as u64))?;
    match source.version.load(Ordering::Relaxed) {
        BIFF_VERSION => {
            Ok(Some(Box::new(Cursor::new(r.readBytes(file.fileSize as usize)?)) as Stream))
        }
        DZIP_VERSION => {
            Err(Error::new(ErrorKind::Unsupported, "DecompressLzf isn't ported"))
        }
        BUNDLE_MAGIC => {
            let newFileSize = file.fileSize;
            match file.compressed {
                0 => Ok(None), // no compression
                1 => Ok(Some(Box::new(Cursor::new(r.decompressZlib2(file.packedSize as i32, newFileSize as i32)?)) as Stream)),
                2 => Err(Error::new(ErrorKind::Unsupported, "DecompressSnappy isn't ported")),
                3 => Err(Error::new(ErrorKind::Unsupported, "DecompressDoboz isn't ported")),
                4 | 5 => Err(Error::new(ErrorKind::Unsupported, "DecompressLz4 isn't ported")),
                n => Err(range("file.Compressed", n)),
            }
        }
        RDAR_MAGIC => {
            let tag = file.tag.asAny().and_then(|z| z.downcast_ref::<RdarTag>()).ok_or_else(|| bad("InvalidCastException: Tag"))?;
            let mut fileData = Vec::new();
            for i in tag.startIndex..tag.nextIndex {
                let offset = tag.offsets.get(i as usize).ok_or_else(|| Error::new(ErrorKind::InvalidInput, "IndexOutOfRangeException"))?;
                r.seek(SeekFrom::Start(offset.Offset))?;
                let buf = if offset.PhysicalSize == offset.VirtualSize {
                    r.readBytes(offset.PhysicalSize as usize)?
                } else {
                    return Err(Error::new(ErrorKind::Unsupported, "DecompressOodle isn't ported"));
                };
                fileData.extend_from_slice(&buf);
            }
            Ok(Some(Box::new(Cursor::new(fileData)) as Stream))
        }
        v if v == 'T' as u32 => {
            let headerChunks = source.base.tag.lock().unwrap_or_else(|p| p.into_inner()).asAny().and_then(|z| z.downcast_ref::<Vec<u32>>().cloned()).ok_or_else(|| bad("InvalidCastException: Tag"))?;
            let mut tex = *file.tag.asAny().and_then(|z| z.downcast_ref::<CACHE_TEX_HeaderFile>()).ok_or_else(|| bad("InvalidCastException: Tag"))?;
            let fmt = match tex.Format {
                7 => FORMAT::DXT1,
                8 => FORMAT::DXT5,
                10 => FORMAT::DXT5,
                13 => FORMAT::DXT3,
                14 => FORMAT::BC4,
                15 => FORMAT::DXT5,
                253 => FORMAT::RGB,
                0 => FORMAT::RGB,
                n => return Err(range("tex.Format", n)),
            };

            // skip tons of env probes??
            if tex.HasSkip() { return Err(bad("SKIP")); }

            let cubemap = tex.HasCubemap();

            // mark as texture arrays
            let depth = if tex.Caps > 1 && tex.T16 == 4 { tex.Caps as u32 } else { 0 };

            // TODO: check this
            if tex.T16 == 3 && tex.Format == 253 { tex.Bpp = 32; } // 32 bit

            //if (tex.T16 == 0 && tex.Format == 0) tex.Bpp = 16; // 16 bit

            let mut s = Cursor::new(Vec::new());
            {
                // write header
                let mut ddsHeader = emptyDdsHeader();
                ddsHeader.dwSize = DDS_HEADER::SIZE_OF as u32;
                ddsHeader.dwFlags = DDSD::HEADER_FLAGS_TEXTURE | if tex.NumMips > 1 { DDSD::MIPMAPCOUNT } else { DDSD::empty() };
                ddsHeader.dwHeight = tex.Height as u32;
                ddsHeader.dwWidth = tex.Width as u32;
                ddsHeader.dwMipMapCount = tex.NumMips as u32;
                ddsHeader.dwCaps = DDSCAPS::TEXTURE;
                ddsHeader.ddspf.dwSize = DDS_PIXELFORMAT::SIZE_OF as u32;
                let mut dxt10 = DDS_HEADER_DXT10 {
                    dxgiFormat: DXGI_FORMAT::UNKNOWN,
                    resourceDimension: D3D10_RESOURCE_DIMENSION::UNKNOWN,
                    miscFlag: 0,
                    arraySize: 0,
                    miscFlags2: 0,
                };

                // depth
                if depth > 0 {
                    ddsHeader.dwFlags |= DDSD::DEPTH;
                    ddsHeader.dwDepth = depth;
                    ddsHeader.dwCaps2 = DDSCAPS2::VOLUME;
                    dxt10.resourceDimension = D3D10_RESOURCE_DIMENSION::TEXTURE3D;
                } else { dxt10.resourceDimension = D3D10_RESOURCE_DIMENSION::TEXTURE2D; }

                // cubemap
                if cubemap {
                    ddsHeader.dwCaps |= DDSCAPS::COMPLEX;
                    ddsHeader.dwCaps2 |= DDSCAPS2::CUBEMAP | DDSCAPS2::CUBEMAP_ALLFACES;
                    dxt10.resourceDimension = D3D10_RESOURCE_DIMENSION::TEXTURE2D;
                    dxt10.arraySize = 6;
                }

                // ddspf
                if fmt == FORMAT::RGB {
                    ddsHeader.dwFlags |= DDSD::PITCH;
                    let pitch = (tex.Bpp + 7) / 8 * tex.Width as u32;
                    ddsHeader.dwPitchOrLinearSize = (pitch + 3) / 4 * 4;
                    if tex.Bpp == 8 {
                        ddsHeader.ddspf.dwFlags = DDPF::RGB | DDPF::ALPHAPIXELS;
                        ddsHeader.ddspf.dwRGBBitCount = 8;
                        ddsHeader.ddspf.dwRBitMask = 0x0f00;
                        ddsHeader.ddspf.dwGBitMask = 0x00f0;
                        ddsHeader.ddspf.dwBBitMask = 0x000f;
                        ddsHeader.ddspf.dwABitMask = 0xf000;
                    } else if tex.Bpp == 16 {
                        ddsHeader.ddspf.dwFlags = DDPF::RGB | DDPF::ALPHAPIXELS;
                        ddsHeader.ddspf.dwRGBBitCount = 16;
                        ddsHeader.ddspf.dwRBitMask = 0x03f000;
                        ddsHeader.ddspf.dwGBitMask = 0x000fc0;
                        ddsHeader.ddspf.dwBBitMask = 0x00003f;
                        ddsHeader.ddspf.dwABitMask = 0xfc0000;
                    } else if tex.Bpp == 32 {
                        ddsHeader.ddspf.dwFlags = DDPF::RGB | DDPF::ALPHAPIXELS;
                        ddsHeader.ddspf.dwRGBBitCount = 32;
                        ddsHeader.ddspf.dwRBitMask = 0x00ff0000;
                        ddsHeader.ddspf.dwGBitMask = 0x0000ff00;
                        ddsHeader.ddspf.dwBBitMask = 0x000000ff;
                        ddsHeader.ddspf.dwABitMask = 0xff000000;
                    }
                } else {
                    let bs = [8u32, 8, 16, 16, 16, 8, 16];
                    ddsHeader.dwPitchOrLinearSize = bs[fmt as usize] * ((tex.Width as u32 + 3) / 4) * ((tex.Height as u32 + 3) / 4);
                    ddsHeader.dwFlags = DDSD::LINEARSIZE;
                    ddsHeader.ddspf.dwFlags = DDPF::FOURCC;
                    if fmt == FORMAT::DXT1 || fmt == FORMAT::DXT1a { ddsHeader.ddspf.dwFourCC = FourCC::DXT1; }
                    else if fmt == FORMAT::DXT3 { ddsHeader.ddspf.dwFourCC = FourCC::DXT3; }
                    else if fmt == FORMAT::DXT5 { ddsHeader.ddspf.dwFourCC = FourCC::DXT5; }
                    else if fmt == FORMAT::DXT5n { ddsHeader.ddspf.dwFourCC = FourCC::DXT5; }
                    else if fmt == FORMAT::BC4 { ddsHeader.ddspf.dwFourCC = FourCC::ATI1; }
                    else if fmt == FORMAT::DXT3 { ddsHeader.ddspf.dwFourCC = FourCC::ATI2; }
                }
                writeU32(&mut s, DDS_HEADER::MAGIC)?;
                writeDdsHeader(&mut s, &ddsHeader)?;

                fn readChunk(r: &mut dyn VfsRead, w: &mut Cursor<Vec<u8>>, position: i64) -> io::Result<()> {
                    r.seek(SeekFrom::Start(position as u64))?;
                    let packedSize = r.readUInt32()?;
                    let _fileSize = r.readUInt32()?;
                    let _part = r.readByte()?;
                    w.write_all(&r.decompressZlib(packedSize as i32, -1, false)?)?;
                    Ok(())
                }

                // write primary
                let offset = tex.StartOffset as i64 * 4096;
                readChunk(r, &mut s, offset)?;

                // write mips
                for i in 0..tex.NumMips {
                    let chunk = headerChunks.get(tex.ChunkStartIndex as usize + i as usize).copied().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "IndexOutOfRangeException"))?;
                    readChunk(r, &mut s, offset + chunk as i64)?;
                }
                s.set_position(0);
                let _ = dxt10;
            }
            Ok(Some(Box::new(s) as Stream))
        }
        v => Err(range("source.Version", v)),
    }
}

// #endregion
