// PORT-SOURCE: Families/GameX.ZeniMax/Formats/Bethesda+Creation/Binary.cs
// PORT-STATUS: partial
//
// Ported: `Binary_Ba2` (`Read` and `ReadData` for GNRL, DX10, and GNMF) and
// `Binary_Bsa` (`Read` for TES4/TES5 and Morrowind, and `ReadData` for
// uncompressed and zlib payloads).
//
// Not ported:
// - `Binary_Esm.Read`, `Process`, `Convert`, `Query`, and `IQueryFunc`:
//   `records.rs` is enums only. `Reader`, `Record`, `RecordGroup`, and the
//   record classes are not in Rust. `GetFormat` and the cell-query constants
//   and `GetCellId` / `World` / `SetWorld` are here. The find methods stay
//   unported. `asQueryFunc` stays the default `None`.
// - Skyrim SE `ReadData` calls `DecompressLz4`. Uncore's Rust `Compression`
//   has zlib and not LZ4, so that arm returns `DecompressLz4 isn't ported`.
// - `FindTAG` serialization (`DesSer`) and `BethesdaCellBuilder`.

use std::io::{self, Cursor, Error, ErrorKind, Seek, SeekFrom, Write};
use std::mem::size_of;
use std::sync::atomic::Ordering;
use std::sync::{Arc, LazyLock, Mutex};

use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use gamex_uncore::formats::compression::Compression;
use glam::Vec3;
use openx_gfx::gfx_texture::{D3D10_RESOURCE_DIMENSION, DDSCAPS, DDSCAPS2, DDSD, DDPF, DDS_ALPHA_MODE, DDS_HEADER, DDS_HEADER_DXT10, DDS_PIXELFORMAT, DXGI_FORMAT, FourCC};
use openx_poly::poly::Int3;
use openx_poly::prelude::{BinaryReaderExt, IStruct};
use openx_vfx::vfx::VfsRead;

use super::records::FormType;

fn reader<'a>(r: Option<&'a mut dyn VfsRead>) -> io::Result<&'a mut dyn VfsRead> { r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "r")) }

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

fn writeDdsHeaderDxt10(w: &mut impl Write, h: &DDS_HEADER_DXT10) -> io::Result<()> {
    writeU32(w, h.dxgiFormat as u32)?;
    writeU32(w, h.resourceDimension as u32)?;
    writeU32(w, h.miscFlag)?;
    writeU32(w, h.arraySize)?;
    writeU32(w, h.miscFlags2)
}

fn emptyDdsHeader() -> DDS_HEADER {
    DDS_HEADER {
        dwSize: 0, dwFlags: DDSD::empty(), dwHeight: 0, dwWidth: 0, dwPitchOrLinearSize: 0, dwDepth: 0, dwMipMapCount: 0, dwReserved1: [0; 11],
        ddspf: DDS_PIXELFORMAT { dwSize: 0, dwFlags: DDPF::empty(), dwFourCC: FourCC::NONE, dwRGBBitCount: 0, dwRBitMask: 0, dwGBitMask: 0, dwBBitMask: 0, dwABitMask: 0 },
        dwCaps: DDSCAPS::empty(), dwCaps2: DDSCAPS2::empty(), dwCaps3: 0, dwCaps4: 0, dwReserved2: 0,
    }
}

// #region Binary_Ba2
// https://en.uesp.net/wiki/Bethesda5Mod:Archive_File_Format

pub struct Binary_Ba2;

impl Binary_Ba2 {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Ba2));
        CURRENT.clone()
    }
}

// #region Headers : TES5

// Default header data
const F4_MAGIC: u32 = 0x58445442; // Magic for Fallout 4 BA2, the literal string "BTDX".
const F4_VERSION1: u32 = 0x01; // Version number of a Fallout 4 BA2
const F4_VERSION2: u32 = 0x02; // Version number of a Starfield BA2
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum HDR5Type { GNRL = 0x4c524e47, DX10 = 0x30315844, GNMF = 0x464d4e47 }

#[repr(C, packed)]
#[derive(Debug, Clone, Copy, Default, bytemuck::Pod, bytemuck::Zeroable)]
struct HDR5 {
    Version: u32,            // 04
    Type: u32,               // 08 GNRL=General, DX10=Textures, GNMF=?, ___=?
    NumFiles: u32,           // 0C
    NameTableOffset: u64,    // 10 - relative to start of file
}
impl IStruct for HDR5 { const Struct: (&'static str, usize) = ("<3IQ", 20); }

#[repr(C, packed)]
#[derive(Debug, Clone, Copy, Default, bytemuck::Pod, bytemuck::Zeroable)]
struct FILE5 {
    NameHash: u32,           // 00
    Ext: u32,                // 04 - extension
    DirHash: u32,            // 08
    Flags: u32,              // 0C - flags? 00100100
    Offset: u64,             // 10 - relative to start of file
    PackedSize: u32,         // 18 - packed length (zlib)
    FileSize: u32,           // 1C - unpacked length
    Align: u32,              // 20 - BAADF00D
}
impl IStruct for FILE5 { const Struct: (&'static str, usize) = ("<4IQ3I", 36); }

#[repr(C)]
#[derive(Debug, Clone, Copy, Default, bytemuck::Pod, bytemuck::Zeroable)]
struct TEX5 {
    NameHash: u32,           // 00
    Ext: u32,                // 04 - extension
    DirHash: u32,            // 08
    Unk0C: u8,               // 0C
    NumChunks: u8,           // 0D
    ChunkHeaderSize: u16,    // 0E - size of one chunk header
    Height: u16,             // 10
    Width: u16,              // 12
    NumMips: u8,             // 14
    Format: u8,              // 15 - DXGI_FORMAT
    IsCubemap: u8,           // 16
    TileMode: u8,            // 17
}
impl IStruct for TEX5 { const Struct: (&'static str, usize) = ("<3I2B3H4B", 24); }

#[repr(C)]
#[derive(Debug, Clone, Copy, Default, bytemuck::Pod, bytemuck::Zeroable)]
struct TEXC5 {
    Offset: u64,             // 00
    PackedSize: u32,         // 08
    FileSize: u32,           // 0C
    StartMip: u16,           // 10
    EndMip: u16,             // 12
    Align: u32,              // 14 - BAADFOOD
}
impl IStruct for TEXC5 { const Struct: (&'static str, usize) = ("<Q2I2HI", 24); }

#[repr(C)]
#[derive(Debug, Clone, Copy, bytemuck::Pod, bytemuck::Zeroable)]
struct GNMF5 {
    NameHash: u32,           // 00
    Ext: u32,                // 04 - extension
    DirHash: u32,            // 08
    Unk0C: u8,               // 0C
    NumChunks: u8,           // 0D
    Unk0E: u16,              // 0E
    Header: [u8; 32],        // 10
    Offset: u64,             // 30
    PackedSize: u32,         // 38
    FileSize: u32,           // 3C
    Unk40: u32,              // 40
    Align: u32,              // 44
}
impl IStruct for GNMF5 { const Struct: (&'static str, usize) = ("<3I2BH32sQ4I", 72); }

#[derive(Clone)]
enum Ba2Tex { Tex(TEX5), Gnmf(GNMF5) }

#[derive(Clone)]
struct Ba2Tag { tex: Ba2Tex, chunks: Vec<TEXC5> }

// #endregion

impl ArcBinary for Binary_Ba2 {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = reader(r)?;

            // Fallout 4 - Starfield
            let magic = r.readUInt32()?;
            source.magic.store(magic, Ordering::Relaxed);
            if magic == F4_MAGIC {
                let hdr5 = r.readS::<HDR5>()?;
                let hdr5Version = hdr5.Version;
                let hdr5Type = hdr5.Type;
                let hdr5NumFiles = hdr5.NumFiles;
                let hdr5NameTableOffset = hdr5.NameTableOffset;
                if hdr5Version > F4_VERSION2 { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
                source.version.store(hdr5Version, Ordering::Relaxed);
                let mut files: Vec<FileSource> = vec![FileSource::default(); hdr5NumFiles as usize];
                // version2
                //if (header.Version == F4_VERSION2) r.Skip(8);

                let mut i = 0usize;
                match hdr5Type {
                    // General BA2 Format
                    x if x == HDR5Type::GNRL as u32 => {
                        for s in r.readSArray::<FILE5>(hdr5NumFiles as usize, size_of::<FILE5>() as i32)? {
                            let packedSize = s.PackedSize;
                            let fileSize = s.FileSize;
                            let offset = s.Offset;
                            files[i] = FileSource {
                                compressed: if packedSize != 0 { 1 } else { 0 },
                                packedSize: packedSize as i64,
                                fileSize: fileSize as i64,
                                offset: offset as i64,
                                ..Default::default()
                            };
                            i += 1;
                        }
                    }
                    // Texture BA2 Format
                    x if x == HDR5Type::DX10 as u32 => {
                        for i in 0..hdr5NumFiles as usize {
                            let tex5 = r.readS::<TEX5>()?;
                            let texc5s = r.readSArray::<TEXC5>(tex5.NumChunks as usize, size_of::<TEXC5>() as i32)?;
                            let texc5 = texc5s[0];
                            files[i] = FileSource {
                                packedSize: texc5.PackedSize as i64,
                                fileSize: texc5.FileSize as i64,
                                offset: texc5.Offset as i64,
                                tag: Tag::Any(Arc::new(Ba2Tag { tex: Ba2Tex::Tex(tex5), chunks: texc5s })),
                                ..Default::default()
                            };
                        }
                    }
                    // GNMF BA2 Format
                    x if x == HDR5Type::GNMF as u32 => {
                        for i in 0..hdr5NumFiles as usize {
                            let gnmf5 = r.readS::<GNMF5>()?;
                            let texc5s = r.readSArray::<TEXC5>(gnmf5.NumChunks as usize, size_of::<TEXC5>() as i32)?;
                            files[i] = FileSource {
                                packedSize: gnmf5.PackedSize as i64,
                                fileSize: gnmf5.FileSize as i64,
                                offset: gnmf5.Offset as i64,
                                tag: Tag::Any(Arc::new(Ba2Tag { tex: Ba2Tex::Gnmf(gnmf5), chunks: texc5s })),
                                ..Default::default()
                            };
                        }
                    }
                    _ => return Err(Error::new(ErrorKind::InvalidInput, format!("ArgumentOutOfRangeException: Type {}", hdr5Type))),
                }

                // assign full names to each file
                if hdr5NameTableOffset > 0 {
                    r.seek(SeekFrom::Start(hdr5NameTableOffset))?;
                    let path = r.readL16UString(0, false)?.ok_or_else(|| Error::new(ErrorKind::InvalidData, "NullReferenceException"))?.replace('\\', "/");
                    for file in &mut files { file.path = path.clone(); }
                }
                source.setFiles(Some(files.into_iter().map(Arc::new).collect()));
            }
            else { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            const GNF_MAGIC: i32 = 0x20464E47;
            const GNF_CONTENTSIZE: i32 = 248;
            let r = reader(r)?;

            // position
            r.seek(SeekFrom::Start(file.offset as u64))?;

            // General BA2 Format
            if file.tag.isNone() {
                return Ok(Some(Box::new(Cursor::new(if file.compressed != 0 {
                    r.decompressZlib2(file.packedSize as i32, file.fileSize as i32)?
                } else {
                    r.readBytes(file.fileSize as usize)?
                })) as Stream));
            }

            let tag = file.tag.asAny().and_then(|s| s.downcast_ref::<Ba2Tag>()).ok_or_else(|| Error::new(ErrorKind::InvalidData, "InvalidCastException: Tag"))?;

            // Texture BA2 Format
            if let Ba2Tex::Tex(tex) = tag.tex {
                let mut s = Cursor::new(Vec::new());
                // write header
                let mut ddsHeader = emptyDdsHeader();
                ddsHeader.dwSize = DDS_HEADER::SIZE_OF as u32;
                ddsHeader.dwFlags = DDSD::HEADER_FLAGS_TEXTURE | DDSD::HEADER_FLAGS_LINEARSIZE | DDSD::HEADER_FLAGS_MIPMAP;
                ddsHeader.dwHeight = tex.Height as u32;
                ddsHeader.dwWidth = tex.Width as u32;
                ddsHeader.dwMipMapCount = tex.NumMips as u32;
                ddsHeader.dwCaps = DDSCAPS::SURFACE_FLAGS_TEXTURE | DDSCAPS::SURFACE_FLAGS_MIPMAP;
                ddsHeader.dwCaps2 = if tex.IsCubemap == 1 { DDSCAPS2::CUBEMAP_ALLFACES } else { DDSCAPS2::empty() };
                ddsHeader.ddspf.dwSize = DDS_PIXELFORMAT::SIZE_OF as u32;
                match tex.Format as u32 {
                    x if x == DXGI_FORMAT::BC1_UNORM as u32 => {
                        ddsHeader.ddspf.dwFlags = DDPF::FOURCC;
                        ddsHeader.ddspf.dwFourCC = FourCC::DXT1;
                        ddsHeader.dwPitchOrLinearSize = tex.Width as u32 * tex.Height as u32 / 2; // 4bpp
                    }
                    x if x == DXGI_FORMAT::BC2_UNORM as u32 => {
                        ddsHeader.ddspf.dwFlags = DDPF::FOURCC;
                        ddsHeader.ddspf.dwFourCC = FourCC::DXT3;
                        ddsHeader.dwPitchOrLinearSize = tex.Width as u32 * tex.Height as u32; // 8bpp
                    }
                    x if x == DXGI_FORMAT::BC3_UNORM as u32 => {
                        ddsHeader.ddspf.dwFlags = DDPF::FOURCC;
                        ddsHeader.ddspf.dwFourCC = FourCC::DXT5;
                        ddsHeader.dwPitchOrLinearSize = tex.Width as u32 * tex.Height as u32; // 8bpp
                    }
                    x if x == DXGI_FORMAT::BC5_UNORM as u32 => {
                        ddsHeader.ddspf.dwFlags = DDPF::FOURCC;
                        ddsHeader.ddspf.dwFourCC = FourCC::ATI2;
                        ddsHeader.dwPitchOrLinearSize = tex.Width as u32 * tex.Height as u32; // 8bpp
                    }
                    x if x == DXGI_FORMAT::BC1_UNORM_SRGB as u32 => {
                        ddsHeader.ddspf.dwFlags = DDPF::FOURCC;
                        ddsHeader.ddspf.dwFourCC = FourCC::DX10;
                        ddsHeader.dwPitchOrLinearSize = tex.Width as u32 * tex.Height as u32 / 2; // 4bpp
                    }
                    x if x == DXGI_FORMAT::BC3_UNORM_SRGB as u32
                        || x == DXGI_FORMAT::BC4_UNORM as u32
                        || x == DXGI_FORMAT::BC5_SNORM as u32
                        || x == DXGI_FORMAT::BC7_UNORM as u32
                        || x == DXGI_FORMAT::BC7_UNORM_SRGB as u32 => {
                        ddsHeader.ddspf.dwFlags = DDPF::FOURCC;
                        ddsHeader.ddspf.dwFourCC = FourCC::DX10;
                        ddsHeader.dwPitchOrLinearSize = tex.Width as u32 * tex.Height as u32; // 8bpp
                    }
                    x if x == DXGI_FORMAT::R8G8B8A8_UNORM as u32 || x == DXGI_FORMAT::R8G8B8A8_UNORM_SRGB as u32 => {
                        ddsHeader.ddspf.dwFlags = DDPF::RGB | DDPF::ALPHA;
                        ddsHeader.ddspf.dwRGBBitCount = 32;
                        ddsHeader.ddspf.dwRBitMask = 0x000000FF;
                        ddsHeader.ddspf.dwGBitMask = 0x0000FF00;
                        ddsHeader.ddspf.dwBBitMask = 0x00FF0000;
                        ddsHeader.ddspf.dwABitMask = 0xFF000000;
                        ddsHeader.dwPitchOrLinearSize = tex.Width as u32 * tex.Height as u32 * 4; // 32bpp
                    }
                    x if x == DXGI_FORMAT::B8G8R8A8_UNORM as u32 || x == DXGI_FORMAT::B8G8R8X8_UNORM as u32 => {
                        ddsHeader.ddspf.dwFlags = DDPF::RGB | DDPF::ALPHA;
                        ddsHeader.ddspf.dwRGBBitCount = 32;
                        ddsHeader.ddspf.dwRBitMask = 0x00FF0000;
                        ddsHeader.ddspf.dwGBitMask = 0x0000FF00;
                        ddsHeader.ddspf.dwBBitMask = 0x000000FF;
                        ddsHeader.ddspf.dwABitMask = 0xFF000000;
                        ddsHeader.dwPitchOrLinearSize = tex.Width as u32 * tex.Height as u32 * 4; // 32bpp
                    }
                    x if x == DXGI_FORMAT::R8_UNORM as u32 => {
                        ddsHeader.ddspf.dwFlags = DDPF::RGB | DDPF::ALPHA;
                        ddsHeader.ddspf.dwRGBBitCount = 8;
                        ddsHeader.ddspf.dwRBitMask = 0xFF;
                        ddsHeader.dwPitchOrLinearSize = tex.Width as u32 * tex.Height as u32; // 8bpp
                    }
                    _ => return Err(Error::new(ErrorKind::InvalidInput, format!("ArgumentOutOfRangeException: Format Unsupported DDS r format. File: {}", file.path))),
                }
                writeU32(&mut s, DDS_HEADER::MAGIC)?;
                writeDdsHeader(&mut s, &ddsHeader)?;
                match tex.Format as u32 {
                    x if x == DXGI_FORMAT::BC1_UNORM_SRGB as u32
                        || x == DXGI_FORMAT::BC3_UNORM_SRGB as u32
                        || x == DXGI_FORMAT::BC4_UNORM as u32
                        || x == DXGI_FORMAT::BC5_SNORM as u32
                        || x == DXGI_FORMAT::BC7_UNORM as u32
                        || x == DXGI_FORMAT::BC7_UNORM_SRGB as u32 => {
                        writeDdsHeaderDxt10(&mut s, &DDS_HEADER_DXT10 {
                            dxgiFormat: dxgiFormat(tex.Format as u32),
                            resourceDimension: D3D10_RESOURCE_DIMENSION::TEXTURE2D,
                            miscFlag: 0,
                            arraySize: 1,
                            miscFlags2: DDS_ALPHA_MODE::ALPHA_MODE_UNKNOWN as u32,
                        })?;
                    }
                    _ => {}
                }

                // write chunks
                let chunks = &tag.chunks;
                for i in 0..tex.NumChunks as usize {
                    let chunk = chunks[i];
                    r.seek(SeekFrom::Start(chunk.Offset))?;
                    if chunk.PackedSize != 0 { s.write_all(&r.decompressZlib(file.packedSize as i32, file.fileSize as i32, false)?)?; }
                    else { s.write_all(&r.readBytes(file.fileSize as usize)?)?; }
                }
                s.set_position(0);
                return Ok(Some(Box::new(s) as Stream));
            }
            // GNMF BA2 Format
            else if let Ba2Tex::Gnmf(gnmf) = tag.tex {
                let mut s = Cursor::new(Vec::new());
                // write header
                s.write_all(&GNF_MAGIC.to_le_bytes())?; // 'GNF ' magic
                s.write_all(&GNF_CONTENTSIZE.to_le_bytes())?; // Content-size. Seems to be either 4 or 8 bytes
                s.write_all(&[0x2])?; // Version
                s.write_all(&[0x1])?; // Texture Count
                s.write_all(&[0x8])?; // Alignment
                s.write_all(&[0x0])?; // Unused
                s.write_all(&(gnmf.FileSize + 256).to_be_bytes())?; // File size + header size
                s.write_all(&gnmf.Header)?;
                for _ in 0..208 { s.write_all(&[0x0])?; } // Padding

                // write chunks
                let chunks = &tag.chunks;
                for i in 0..gnmf.NumChunks as usize {
                    let chunk = chunks[i];
                    r.seek(SeekFrom::Start(chunk.Offset))?;
                    if chunk.PackedSize != 0 { s.write_all(&r.decompressZlib2(file.packedSize as i32, file.fileSize as i32)?)?; }
                    else { s.write_all(&r.readBytes(file.fileSize as usize)?)?; }
                }
                s.set_position(0);
                return Ok(Some(Box::new(s) as Stream));
            }
            else { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException: tex")); }
        })
    }
}

fn dxgiFormat(v: u32) -> DXGI_FORMAT {
    match v {
        x if x == DXGI_FORMAT::BC1_UNORM_SRGB as u32 => DXGI_FORMAT::BC1_UNORM_SRGB,
        x if x == DXGI_FORMAT::BC3_UNORM_SRGB as u32 => DXGI_FORMAT::BC3_UNORM_SRGB,
        x if x == DXGI_FORMAT::BC4_UNORM as u32 => DXGI_FORMAT::BC4_UNORM,
        x if x == DXGI_FORMAT::BC5_SNORM as u32 => DXGI_FORMAT::BC5_SNORM,
        x if x == DXGI_FORMAT::BC7_UNORM as u32 => DXGI_FORMAT::BC7_UNORM,
        x if x == DXGI_FORMAT::BC7_UNORM_SRGB as u32 => DXGI_FORMAT::BC7_UNORM_SRGB,
        _ => DXGI_FORMAT::UNKNOWN,
    }
}

// #endregion

// #region Binary_Bsa
// https://en.uesp.net/wiki/Bethesda4Mod:BSA_File_Format
// https://en.uesp.net/wiki/Bethesda3Mod:BSA_File_Format

pub struct Binary_Bsa;

impl Binary_Bsa {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Bsa));
        CURRENT.clone()
    }
}

// #region Headers : TES4

// Default header data
const OB_MAGIC: u32 = 0x00415342;    // Magic for Oblivion BSA, the literal string "BSA\0".
const OB_VERSION: u32 = 0x67;        // Version number of an Oblivion BSA
const F3_VERSION: u32 = 0x68;        // Version number of a Fallout 3 BSA
const SE_VERSION: u32 = 0x69;        // Version number of a Skyrim SE BSA

// Archive flags
const FLAG4_PATHNAMES: u32 = 0x0001;  // Whether the BSA has names for paths
const FLAG4_FILENAMES: u32 = 0x0002;  // Whether the BSA has names for files
const FLAG4_COMPRESSFILES: u32 = 0x0004; // Whether the files are compressed
const FLAG4_PREFIXS: u32 = 0x0100; // Whether the name is prefixed to the data

// Bitmasks for the size field in the header
const FILE4_SIZEMASK: u32 = 0x3fffffff; // Bit mask with OB_HeaderFile:SizeFlags to get the compression status
const FILE4_SIZECOMPRESS: u32 = 0xC0000000; // Bit mask with OB_HeaderFile:SizeFlags to get the compression status

#[repr(C)]
#[derive(Debug, Clone, Copy, Default, bytemuck::Pod, bytemuck::Zeroable)]
struct HDR4 {
    Version: u32,            // 04
    FolderRecordOffset: u32, // Offset of beginning of folder records
    ArchiveFlags: u32,       // Archive flags
    FolderCount: u32,        // Total number of folder records (OBBSAFolderInfo)
    FileCount: u32,          // Total number of file records (OBBSAFileInfo)
    FolderNameLength: u32,   // Total length of folder names
    FileNameLength: u32,     // Total length of file names
    FileFlags: u32,          // File flags
}
impl IStruct for HDR4 { const Struct: (&'static str, usize) = ("<8I", 32); }

#[repr(C)]
#[derive(Debug, Clone, Copy, Default, bytemuck::Pod, bytemuck::Zeroable)]
struct DIR4 {
    Hash: u64,               // Hash of the folder name
    FileCount: u32,          // Number of files in folder
    Offset: u32,             // The offset
}
impl IStruct for DIR4 { const Struct: (&'static str, usize) = ("<Q2I", 16); }

#[repr(C)]
#[derive(Debug, Clone, Copy, Default, bytemuck::Pod, bytemuck::Zeroable)]
struct DIR4SE {
    Hash: u64,               // Hash of the folder name
    FileCount: u32,          // Number of files in folder
    Unk: u32,                // Unknown
    Offset: u64,             // The offset
}
impl IStruct for DIR4SE { const Struct: (&'static str, usize) = ("<Q2IQ", 24); }

#[repr(C)]
#[derive(Debug, Clone, Copy, Default, bytemuck::Pod, bytemuck::Zeroable)]
struct FILE4 {
    Hash: u64,               // Hash of the filename
    Size: u32,               // Size of the data, possibly with OB_BSAFILE_SIZECOMPRESS set
    Offset: u32,             // Offset to raw file data
}
impl IStruct for FILE4 { const Struct: (&'static str, usize) = ("<Q2I", 16); }

// #endregion

// #region Headers : TES3

// Default header data
const MW_MAGIC: u32 = 0x00000100; // Magic for Morrowind BSA

#[repr(C)]
#[derive(Debug, Clone, Copy, Default, bytemuck::Pod, bytemuck::Zeroable)]
struct HDR3 {
    HashOffset: u32,         // Offset of hash table minus header size (12)
    FileCount: u32,          // Number of files in the archive
}
impl IStruct for HDR3 { const Struct: (&'static str, usize) = ("<2I", 8); }

#[repr(C)]
#[derive(Debug, Clone, Copy, Default, bytemuck::Pod, bytemuck::Zeroable)]
struct FILE3 {
    FileSize: u32,           // File size
    FileOffset: u32,         // File offset relative to data position
}
impl IStruct for FILE3 { const Struct: (&'static str, usize) = ("<2I", 8); }
impl FILE3 {
    fn Size(&self) -> u32 { if self.FileSize > 0 { self.FileSize & 0x3FFFFFFF } else { 0 } } // The size of the file inside the BSA
}

// #endregion

impl ArcBinary for Binary_Bsa {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = reader(r)?;
            let magic = r.readUInt32()?;
            source.magic.store(magic, Ordering::Relaxed);

            // Oblivion - Skyrim
            if magic == OB_MAGIC {
                let hdr4 = r.readS::<HDR4>()?;
                if hdr4.Version != OB_VERSION && hdr4.Version != F3_VERSION && hdr4.Version != SE_VERSION { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
                if (hdr4.ArchiveFlags & FLAG4_PATHNAMES) == 0 || (hdr4.ArchiveFlags & FLAG4_FILENAMES) == 0 { return Err(Error::new(ErrorKind::InvalidData, "HEADER FLAGS")); }
                source.version.store(hdr4.Version, Ordering::Relaxed);

                // calculate some useful values
                let compressedToggle = (hdr4.ArchiveFlags & FLAG4_COMPRESSFILES) > 0;
                if hdr4.Version == F3_VERSION || hdr4.Version == SE_VERSION {
                    *source.base.tag.lock().unwrap() = Tag::Bool((hdr4.ArchiveFlags & FLAG4_PREFIXS) > 0);
                }

                // read-all folders
                let foldersFiles: Vec<u32> = if hdr4.Version == SE_VERSION {
                    r.readSArray::<DIR4SE>(hdr4.FolderCount as usize, size_of::<DIR4SE>() as i32)?.into_iter().map(|x| x.FileCount).collect()
                } else {
                    r.readSArray::<DIR4>(hdr4.FolderCount as usize, size_of::<DIR4>() as i32)?.into_iter().map(|x| x.FileCount).collect()
                };

                // read-all folder files
                let mut i = 0usize;
                let mut files = vec![FileSource::default(); hdr4.FileCount as usize];
                for f in 0..hdr4.FolderCount as usize {
                    let folderLen = (r.readByte()? as i32 - 1) as usize;
                    let folderName = r.readFAString(folderLen)?.ok_or_else(|| Error::new(ErrorKind::InvalidData, "NullReferenceException"))?.replace('\\', "/");
                    r.skip(1)?;
                    for s in r.readSArray::<FILE4>(foldersFiles[f] as usize, size_of::<FILE4>() as i32)? {
                        let compressed = (s.Size & FILE4_SIZECOMPRESS) != 0;
                        let packedSize = if compressed { s.Size ^ FILE4_SIZECOMPRESS } else { s.Size };
                        files[i] = FileSource {
                            path: folderName.clone(),
                            offset: s.Offset as i64,
                            compressed: if compressed ^ compressedToggle { 1 } else { 0 },
                            packedSize: packedSize as i64,
                            fileSize: if source.version.load(Ordering::Relaxed) == SE_VERSION { (packedSize & FILE4_SIZEMASK) as i64 } else { packedSize as i64 },
                            ..Default::default()
                        };
                        i += 1;
                    }
                }

                // read-all names
                for file in &mut files { file.path = format!("{}/{}", file.path, r.readVAString(usize::MAX, 0, None)?); }
                source.setFiles(Some(files.into_iter().map(Arc::new).collect()));
            }
            // Morrowind
            else if magic == MW_MAGIC {
                let hdr3 = r.readS::<HDR3>()?;
                let dataOffset = 12 + hdr3.HashOffset + (hdr3.FileCount << 3);

                // create filesources
                let mut i = 0usize;
                let mut files = vec![FileSource::default(); hdr3.FileCount as usize];
                for s in r.readSArray::<FILE3>(hdr3.FileCount as usize, size_of::<FILE3>() as i32)? {
                    files[i] = FileSource {
                        offset: (dataOffset + s.FileOffset) as i64,
                        fileSize: s.Size() as i64,
                        packedSize: s.Size() as i64,
                        ..Default::default()
                    };
                    i += 1;
                }

                // read filename offsets
                let fnof3s = r.readPArray::<u32>("I", hdr3.FileCount as usize)?; // relative offset in filenames section

                // read filenames
                let tell = r.tell()?;
                for i in 0..files.len() { r.seek(SeekFrom::Start(tell + fnof3s[i] as u64))?; files[i].path = r.readVAString(1000, 0, None)?.replace('\\', "/"); }
                source.setFiles(Some(files.into_iter().map(Arc::new).collect()));
            }
            else { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = reader(r)?;
            // position
            let mut fileSize = file.fileSize as i32;
            r.seek(SeekFrom::Start(file.offset as u64))?;
            if matches!(&*source.base.tag.lock().unwrap(), Tag::Bool(true)) {
                let prefixLength = r.readByte()? as i32 + 1;
                if source.version.load(Ordering::Relaxed) == SE_VERSION { fileSize -= prefixLength; }
                r.seek(SeekFrom::Start(file.offset as u64 + prefixLength as u64))?;
            }

            // not compressed
            if fileSize <= 0 || file.compressed == 0 { return Ok(Some(Box::new(Cursor::new(r.readBytes(fileSize as usize)?)) as Stream)); }

            // compressed
            let newFileSize = r.readUInt32()? as i32; fileSize -= 4;
            Ok(Some(Box::new(Cursor::new(if source.version.load(Ordering::Relaxed) == SE_VERSION {
                return Err(Error::new(ErrorKind::Unsupported, "DecompressLz4 isn't ported"));
            } else {
                r.decompressZlib(fileSize, newFileSize, false)? //was:Zlib2
            })) as Stream))
        })
    }
}

// #endregion

// #region Binary_Esm

/// <summary>
/// Binary_Esm
/// </summary>
/// <seealso cref="GameX.Formats._Packages.PakBinaryBethesdaEsm" />
pub struct Binary_Esm {
    pub Format: Mutex<FormType>,
}

impl Binary_Esm {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Esm { Format: Mutex::new(FormType::TES3) }));
        CURRENT.clone()
    }

    fn GetFormat(game: &str) -> io::Result<FormType> {
        Ok(match game {
            // tes
            "Morrowind" => FormType::TES3,
            "Oblivion" | "Oblivion:R" => FormType::TES4,
            "Skyrim" | "SkyrimSE" | "SkyrimVR" => FormType::TES5,
            // fallout
            "Fallout3" | "FalloutNV" => FormType::TES4,
            "Fallout4" | "Fallout4VR" => FormType::TES5,
            "Fallout76" => FormType::TES5,
            // starfield
            "Starfield" => FormType::TES6,
            _ => return Err(Error::new(ErrorKind::InvalidInput, format!("ArgumentOutOfRangeException: game {game}"))),
        })
    }
}

impl ArcBinary for Binary_Esm {
    /// <summary>
    /// Reads the asynchronous.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="b">The r.</param>
    /// <param name="stage">The stage.</param>
    /// <returns></returns>
    /// <exception cref="ArgumentOutOfRangeException">stage</exception>
    fn read<'a>(&'a self, source: &'a BinaryArchive, _b: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            *self.Format.lock().unwrap() = Self::GetFormat(&source.base.game.id)?;
            Err(Error::new(ErrorKind::Unsupported, "Record classes aren't ported"))
        })
    }

    fn process<'a>(&'a self, _source: &'a BinaryArchive) -> Task<'a, ()> {
        Box::pin(async move { Err(Error::new(ErrorKind::Unsupported, "Record classes aren't ported")) })
    }
}

// #region CellQuery

const _YardInUnits: i32 = 64;
const _MeterInYards: f32 = 1.09361;
pub(crate) const _MeterInUnits: f32 = _MeterInYards * _YardInUnits as f32;
const _CellLengthInUnits: i32 = 128 * _YardInUnits;
const _CellLengthInMeters: f32 = _CellLengthInUnits as f32 / _MeterInUnits;
static _Radius: [i32; 2] = [0, 0]; //{ 0, 0 }; //{ 4, 3 };

pub struct Tes3CellQuery;

impl Tes3CellQuery {
    pub fn MeterInUnits(&self) -> f32 { _MeterInUnits }
    pub fn CellLengthInMeters(&self) -> f32 { _CellLengthInMeters }
    pub fn Radius(&self) -> &'static [i32] { &_Radius }
    pub fn World(&self) -> i32 { 0 }
    pub fn SetWorld(&self, _world: i32) { }
    pub fn GetCellId(&self, point: Vec3) -> Int3 { Int3::new((point.x / _CellLengthInMeters).floor() as i32, (point.z / _CellLengthInMeters).floor() as i32, 0) }
    // FindAnyByName, FindLtex, FindLand, FindCell, FindCellByName, CreateCellBuilder: Record classes aren't ported.
}

pub struct ElseCellQuery {
    World: Mutex<i32>,
}

impl ElseCellQuery {
    pub fn new() -> Self { Self { World: Mutex::new(0) } }
    pub fn MeterInUnits(&self) -> f32 { _MeterInUnits }
    pub fn CellLengthInMeters(&self) -> f32 { _CellLengthInMeters }
    pub fn Radius(&self) -> &'static [i32] { &_Radius }
    pub fn World(&self) -> i32 { *self.World.lock().unwrap() }
    pub fn SetWorld(&self, world: i32) { *self.World.lock().unwrap() = world; }
    pub fn GetCellId(&self, point: Vec3) -> Int3 { Int3::new((point.x / _CellLengthInMeters).floor() as i32, (point.z / _CellLengthInMeters).floor() as i32, self.World()) }
    // FindAnyByName, FindLtex, FindLand, FindCell, FindCellByName, CreateCellBuilder: Record classes aren't ported.
}

// #endregion

// #region Query

// FindTAG, Convert, Query: Record classes aren't ported.

// #endregion

// #endregion

//if (r.Format == FormType.TES3) Groups = [.. Records.GroupBy(s => s.Type).Select(s => new RecordGroup(null) { Records = [.. s], Label = s.Key })];
//class SubEsm(BinaryArchive source, Binary_Esm arc, string path, object tag) : BinaryArchive(new BinaryState(source.Vfx, source.Game, source.Edition, path, tag), Current) {
//    Binary_Esm Arc = arc;
//    public async override Task Read(object tag) {
//        //var entry = (P4kEntry)Tag;
//        //var stream = Arc.GetInputStream(entry.ZipFileIndex);
//        //using var r2 = new BinaryReader(stream);
//        //await ArcBinary.Read(this, r2, tag);
//    }
//}
