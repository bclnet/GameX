// PORT-SOURCE: Families/GameX.Arkane/Formats/Binary.cs
// PORT-SHA: 0a45a0a3dc4309a2
// PORT-STATUS: done
//
// `Binary_Void` moved here from `formats/binary.rs`.
// C#'s `ArcBinary<Self>.Current` is `current()`. The `(string, string, string)`
// file tag is a `Tag::Any` holding that tuple.

use std::collections::HashSet;
use std::io::{self, Cursor, Error, ErrorKind, Seek, SeekFrom};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, SubArchive, Task};
use gamex::meta::{FileSource, Tag};
use gamex_uncore::formats::compression::Compression;
use openx_poly::prelude::{BinaryReaderExt, IStruct};
use openx_vfx::vfx::VfsRead;

fn reader<'a>(r: Option<&'a mut dyn VfsRead>) -> io::Result<&'a mut dyn VfsRead> { r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "r")) }

// #region Binary_Void

pub struct Binary_Void;

// #region Headers

#[repr(C, packed)]
#[derive(Debug, Clone, Copy, Default, bytemuck::Pod, bytemuck::Zeroable)]
struct V_File {
    pub Offset: u64,
    pub FileSize: u32,
    pub PackedSize: u32,
    pub Unknown1: u32,
    pub Flags: u32,
    pub Flags2: u16,
}
impl IStruct for V_File { const Struct: (&'static str, usize) = (">Q4IH", 26); }

// #endregion

impl Binary_Void {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Void));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Void {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = reader(r)?;
            if !source.base.binPath.ends_with(".index") { return Err(Error::new(ErrorKind::InvalidData, "must be a .index file")); }

            // master.index file
            if source.base.binPath == "master.index" {
                const MAGIC: u32 = 0x04534552;
                const SubMarker: u32 = 0x18000000;
                const EndMarker: u32 = 0x01000000;

                let mut files = Vec::new();
                let magic = r.readUInt32E()?;
                if magic != MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
                r.skip(4)?;
                let mut first = true;
                let parent = source.base.this().downcastBinaryArchive().ok_or_else(|| Error::new(ErrorKind::InvalidData, "source"))?;
                loop {
                    let mut pathSize = r.readUInt32()?;
                    if pathSize == SubMarker { first = false; pathSize = r.readUInt32()?; }
                    else if pathSize == EndMarker { break; }
                    let path = r.readFAString(pathSize as usize)?.unwrap_or_default().replace('\\', "/");
                    let packId = if first { 0 } else { r.readUInt16()? };
                    if !path.ends_with(".index") { continue; }
                    files.push(Arc::new(FileSource {
                        arc: Some(SubArchive::new(&parent, None, &path, Tag::None, Self::current())),
                        path,
                        ..Default::default()
                    }));
                }
                source.setFiles(Some(files));
                return Ok(());
            }

            // find files
            let vfx = &source.base.vfx;
            let binPath = &source.base.binPath;
            let resourcePath = format!("{}.resources", &binPath[..binPath.len() - 6]);
            if !vfx.fileExists(&resourcePath) { return Err(Error::new(ErrorKind::InvalidData, "Unable to find resources extension")); }
            let sharedResourcePath = [
                "shared_2_3.sharedrsc",
                "shared_2_3_4.sharedrsc",
                "shared_1_2_3.sharedrsc",
                "shared_1_2_3_4.sharedrsc"]
                .into_iter().find(|s| vfx.fileExists(s));

            // read
            r.seek(SeekFrom::Start(4))?;
            let mainFileSize = r.readUInt32E()?;
            r.skip(24)?;
            let numFiles = r.readUInt32E()?;
            let mut files = Vec::with_capacity(numFiles as usize);
            for i in 0..numFiles {
                let id = r.readUInt32E()?;
                let tag1 = r.readL32UString(0, false)?;
                let tag2 = r.readL32UString(0, false)?;
                let path = r.readL32UString(0, false)?.unwrap_or_default().replace('\\', "/");
                let file: V_File = r.readS()?;
                let useSharedResources = (file.Flags & 0x20) != 0 && file.Flags2 == 0x8000;
                if useSharedResources && sharedResourcePath.is_none() { return Err(Error::new(ErrorKind::InvalidData, "sharedResourcePath not available")); }
                let newPath = if useSharedResources { sharedResourcePath.unwrap().to_string() } else { resourcePath.clone() };
                files.push(Arc::new(FileSource {
                    id: id as i32,
                    path,
                    compressed: if file.FileSize != file.PackedSize { 1 } else { 0 },
                    fileSize: file.FileSize as i64,
                    packedSize: file.PackedSize as i64,
                    offset: file.Offset as i64,
                    tag: Tag::Any(Arc::new((newPath, tag1, tag2))),
                    ..Default::default()
                }));
            }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            if file.fileSize == 0 || _badPositions.contains(&file.offset) { return Ok(Some(Box::new(Cursor::new(Vec::new())) as Stream)); }
            let (path, tag1, tag2) = file.tag.asAny().and_then(|s| s.downcast_ref::<(String, Option<String>, Option<String>)>()).ok_or_else(|| Error::new(ErrorKind::InvalidData, "InvalidCastException: Tag"))?;
            let mut r2 = source.getReader(Some(path))?.ok_or_else(|| Error::new(ErrorKind::NotFound, path.clone()))?;
            r2.seek(SeekFrom::Start(file.offset as u64))?;
            Ok(Some(Box::new(Cursor::new(if file.compressed != 0
                { r2.decompressZlib(file.packedSize as i32, file.fileSize as i32, false)? }
                else { r2.readBytes(file.packedSize as usize)? })) as Stream))
        })
    }
}

// Bad Positions - Dishonored2
static _badPositions: LazyLock<HashSet<i64>> = LazyLock::new(|| HashSet::from([
    293, //: generated/decls/renderparm/atm/worldfog/artistscatteringcolor.decl
    917004, //: generated/decls/renderparm/ocean/patchtransform.decl
    9923823, //: generated/decls/soundevent/sound_events/bsp/bsp_physmat/bsp_foosteps/bsp_fs_player/emily/fs_e_metal_chandelier/fs_e_metal_chandelier_w.decl
    9924002, //: generated/decls/fx/contactsystem/w.emily_env.metal.chandelier.fx.decl
    32872162, //: generated/image/models/effects/textures/gameplay/blood/blood_leads_05_fl.bimage7
    32966564, //: generated/decls/material/models/effects/materials/gameplay/blood/blood_leads_05_bf.material.decl
    45704814, //: generated/decls/fx/contactsystem/pr.ar.venom_env.tile.fx.decl
]));

// #endregion
