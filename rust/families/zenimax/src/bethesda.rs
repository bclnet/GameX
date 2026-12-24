// PORT-SOURCE: Families/GameX.ZeniMax/Bethesda.cs
// PORT-STATUS: partial
//
// Ported: `BethesdaFamily`, `MorrowindGame`, `BethesdaArchive` constructor,
// `findTexture`, `getArcBinary`, `assetFactory`, and `register()`.
// `register()` exists. The Explorer must call it, or opening Bethesda fails
// with "unknown ArchiveType". C# finds the archive by reflection.
// `ITransformAsset` is not wired: `UnknownTransform` is a stub, the same
// choice as Arkane and ID.
// `PathFinders.Add(typeof(ITexture), FindTexture)` is not wired: `PathFinder`
// is `fn(Tag) -> Tag` and cannot call `Contains` on the archive.
// `.nif` stays on the asset factory. `gamex-gamebase` has NIF enums only, so
// that factory returns `Binary_Nif isn't ported`.
// `Binary_Esm` is partial: `records.rs` has enums and no Record classes.

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState, FileOption, Task};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{directoryName, extension, fileName, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use openx_poly::log::Log;
use crate::formats::creation::binary::{Binary_Ba2, Binary_Bsa, Binary_Esm};

pub fn register() {
    registerType::<ArchiveFactory>("GameX.ZeniMax.BethesdaArchive, GameX.ZeniMax", |parent, state| Ok(BethesdaArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// BethesdaFamily
pub struct BethesdaFamily;

/// MorrowindGame
pub struct MorrowindGame;
// Ensures this instance.
// Loaded is commented out in C#.

/// BethesdaArchive
pub struct BethesdaArchive;

impl BethesdaArchive {
    /// Initializes a new instance of the <see cref="BethesdaArchive" /> class.
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let extension = extension(&state.path).to_lowercase();
        let arcBinary = Self::getArcBinary(&state.game, &extension)?;
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    // #region PathFinders

    /// Finds the actual path of a texture.
    /// `Contains` needs the archive. `PathFinder` is `fn(Tag) -> Tag`, so this is not registered.
    pub fn findTexture(archive: &BinaryArchive, path: Tag) -> Tag {
        let Some(p) = path.asStr() else { return path; };
        let textureName = fileStem(p);
        let textureNameInTexturesDir = format!("textures/{textureName}");
        let texturePathWithoutExtension = format!("{}/{}", directoryName(p), textureName);
        let mut z;
        z = format!("{textureNameInTexturesDir}.dds");
        if archive.contains(&Tag::Str(z.clone())).unwrap() { return Tag::Str(z); }
        z = format!("{texturePathWithoutExtension}.dds");
        if archive.contains(&Tag::Str(z.clone())).unwrap() { return Tag::Str(z); }
        z = format!("{textureNameInTexturesDir}.tga");
        if archive.contains(&Tag::Str(z.clone())).unwrap() { return Tag::Str(z); }
        z = format!("{texturePathWithoutExtension}.tga");
        if archive.contains(&Tag::Str(z.clone())).unwrap() { return Tag::Str(z); }
        else { Log::info(&format!("Could not find file '{p}' in an arc file.")); return Tag::None; }
    }

    // #endregion

    // #region Factories

    fn getArcBinary(_game: &FamilyGame, extension: &str) -> io::Result<Option<Arc<dyn ArcBinary>>> {
        Ok(match extension {
            "" => None,
            ".bsa" => Some(Binary_Bsa::current()),
            ".ba2" => Some(Binary_Ba2::current()),
            ".esm" | ".esp" => Some(Binary_Esm::current()),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".nif" => (Tag::Int(FileOption::StreamObject.bits() as i64), Some(Binary_Nif::factory)),
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion

    // #region Transforms

    // ITransformAsset stays unwired.

    // #endregion
}

/// C# `Path.GetFileNameWithoutExtension`.
fn fileStem(path: &str) -> String { let name = fileName(path); name.rsplit_once('.').map(|(s, _)| s.to_string()).unwrap_or(name) }

struct Binary_Nif;
impl Binary_Nif {
    fn factory<'a>(_r: &'a mut gamex::binary::Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "Binary_Nif isn't ported")) })
    }
}
