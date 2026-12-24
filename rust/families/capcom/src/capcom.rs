// PORT-SOURCE: Families/GameX.Capcom/Capcom.cs
// PORT-SHA: 7117567f195c43b1
// PORT-STATUS: partial
//
// Ported: `CapcomArchive` constructor, `getArcBinary`, `assetFactory`, and
// `register()`. `register()` exists under `GameX.Capcom.CapcomArchive, GameX.Capcom`.
// The Explorer calls register(). C# finds the archive by reflection.
// `ITransformAsset` is not wired: `UnknownTransform` is a stub, the same
// choice as ID and Arkane.
// `getArcBinary` Unity arm returns `Binary_Unity::current()`, matching C#.
// Unity `AssetFactory` is Uncore, matching `UnityArchive.AssetFactory`.
// `getArcBinary` caches by `game.Id`, as C# `ConcurrentDictionary.GetOrAdd`.

use std::collections::HashMap;
use std::io;
use std::sync::{Arc, LazyLock, Mutex};
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::formats::binary::{Binary_Plist, Binary_Zip};
use gamex_uncore::uncore::UncoreArchive;
use gamex_unity::formats::unity::binary::Binary_Unity;
use crate::formats::binary::{Binary_Arc, Binary_Big, Binary_Bundle, Binary_Kpka};

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Capcom.CapcomArchive, GameX.Capcom", |parent, state| Ok(CapcomArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// CapcomArchive
pub struct CapcomArchive;

impl CapcomArchive {
    /// Initializes a new instance of the <see cref="CapcomArchive" /> class.
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let extension = extension(&state.path).to_lowercase();
        let engine = state.game.engine.0.clone();
        let arcBinary = Self::getArcBinary(&state.game, &extension)?;
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(match engine.as_deref() {
            Some("Unity") => Self::unityAssetFactory,
            _ => Self::assetFactory,
        });
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame, extension: &str) -> io::Result<Option<Arc<dyn ArcBinary>>> {
        static ArcBinarys: LazyLock<Mutex<HashMap<String, Option<Arc<dyn ArcBinary>>>>> = LazyLock::new(Default::default);
        let mut arcBinarys = ArcBinarys.lock().unwrap();
        if let Some(z) = arcBinarys.get(&game.id) { return Ok(z.clone()); }
        let z = match game.engine.0.as_deref() {
            Some("Zip") => Some(Binary_Zip::getArcBinary(game)),
            Some("Unity") => Some(Binary_Unity::current()),
            _ => match extension {
                ".kpka" => Some(Binary_Kpka::current()),
                ".arc" => Some(Binary_Arc::current()),
                ".big" => Some(Binary_Big::current()),
                ".bundle" => Some(Binary_Bundle::current()),
                ".mbundle" => Some(Binary_Plist::current()),
                _ => None, //throw new ArgumentOutOfRangeException(nameof(extension)),
            },
        };
        arcBinarys.insert(game.id.clone(), z.clone());
        Ok(z)
    }

    fn unityAssetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        UncoreArchive::assetFactory(source, game, None)
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}
