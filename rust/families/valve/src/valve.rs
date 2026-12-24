// PORT-SOURCE: Families/GameX.Valve/Valve.cs
// PORT-SHA: 5804a536771f7fa0
// PORT-STATUS: partial
//
// Ported: `ValveArchive` constructor, `getArcBinary` (Source and Source2
// use `Binary_Vpk`), `assetFactory`, `findBinary`, and `register()`.
// `register()` exists under `GameX.Valve.ValveArchive, GameX.Valve`.
// The Explorer does not call it. C# finds the archive by reflection.
// `ITransformAsset` is not wired: `UnknownTransform` is a stub, the same
// choice as ID and Arkane.
// `getArcBinary` Unity and GoldSrc arms are not ported: `gamex-unity`
// has no `Binary_Unity`, and goldsrc `Binary_Wad3` is not an `ArcBinary`
// `current`. Those arms return `Unsupported`.
// `findBinary` follows C#, including the second `Contains` on the
// original path after a `_c` append. `PathFinder` is `fn(Tag) -> Tag`
// and cannot call `Contains` on the archive, so those checks do not
// see the file list.
// GoldSrc `.bsp` / `.spr` are ID's factories. Source `.mdl` reads the
// `Binary_Mdl40` header. Source 2 and the GoldSrc texture/model factories
// fail when opened.

use std::any::TypeId;
use std::collections::HashMap;
use std::io::{self, Error, ErrorKind};
use std::sync::{Arc, LazyLock, Mutex};
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_zenimax_idtech::formats::idtech::binary::{Binary_BspX, Binary_Spr};
use gamex_uncore::uncore::UncoreArchive;
use openx_poly::log::Log;
use crate::formats::goldsrc::binary::{Binary_Mdl10, Binary_Wad3X};
use crate::formats::source::binary::Binary_Mdl40;
use crate::formats::source2::binary::Binary_Src;
use crate::formats::vpk::binary::Binary_Vpk;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Valve.ValveArchive, GameX.Valve", |parent, state| Ok(ValveArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// ValveArchive
pub struct ValveArchive;

impl ValveArchive {
    /// Initializes a new instance of the <see cref="ValveArchive" /> class.
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let extension = extension(&state.path).to_lowercase();
        let arcBinary = Self::getArcBinary(&state.game, &extension)?;
        let mut s = BinaryArchive::new(parent, state, Some(arcBinary));
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        s.base.pathFinders.insert(TypeId::of::<Tag>(), Self::findBinary);
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame, _extension: &str) -> io::Result<Arc<dyn ArcBinary>> {
        static ArcBinarys: LazyLock<Mutex<HashMap<String, Arc<dyn ArcBinary>>>> = LazyLock::new(Default::default);
        let mut arcBinarys = ArcBinarys.lock().unwrap();
        if let Some(z) = arcBinarys.get(&game.id) { return Ok(z.clone()); }
        let z = match game.engine.0.as_deref() {
            Some("Unity") => return Err(Error::new(ErrorKind::Unsupported, "Binary_Unity isn't ported")),
            Some("GoldSrc") => return Err(Error::new(ErrorKind::Unsupported, "Binary_Wad3 isn't ported")),
            Some("Source") | Some("Source2") => Binary_Vpk::current(),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException: Engine")),
        };
        arcBinarys.insert(game.id.clone(), z.clone());
        Ok(z)
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match game.engine.0.as_deref() {
            Some("GoldSrc") => match extension(&source.path).to_lowercase().as_str() {
                ".pic" | ".tex" | ".tex2" | ".fnt" => (Tag::Int(0), Some(Binary_Wad3X::factory)),
                ".bsp" => (Tag::Int(0), Some(Binary_BspX::factory)),
                ".spr" => (Tag::Int(0), Some(Binary_Spr::factory)),
                ".mdl" => (Tag::Int(0), Some(Binary_Mdl10::factory)),
                _ => UncoreArchive::assetFactory(source, game, None),
            },
            Some("Source") => match extension(&source.path).to_lowercase().as_str() {
                ".mdl" => (Tag::Int(0), Some(Binary_Mdl40::factory)),
                _ => UncoreArchive::assetFactory(source, game, None),
            },
            Some("Source2") => (Tag::Int(0), Some(Binary_Src::factory)),
            _ => panic!("ArgumentOutOfRangeException: game.Engine"),
        }
    }

    // #endregion

    // #region PathFinders

    /// Finds the actual path of a texture.
    pub fn findBinary(path: Tag) -> Tag {
        let Some(p) = path.asStr() else { return path; };
        if containsPath(p) { return Tag::Str(p.to_string()); }
        let _path = if p.ends_with("_c") { p.to_string() } else { format!("{p}_c") };
        if containsPath(p) { return Tag::Str(p.to_string()); }
        Log::info(&format!("Could not find file '{p}' in an arc file."));
        Tag::None
    }

    // #endregion

    // #region Transforms

    // ITransformAsset stays unwired.

    // #endregion
}

fn containsPath(_p: &str) -> bool {
    // PathFinder has no archive, so Contains cannot run here.
    false
}
