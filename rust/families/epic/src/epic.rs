// PORT-SOURCE: Families/GameX.Epic/Epic.cs
// PORT-SHA: d6a6da390e1e0e09
// PORT-STATUS: partial
//
// Ported: `EpicArchive::new`, `assetFactory`, and `unrealAssetFactory`.
// `.uasset` and `.umap` are `Binary_UAsset`. `.uexp`, `.ubulk`, `.uptnl`, and
// `.ufont` are `Binary_UBulk`. Anything else is `UncoreArchive::assetFactory`.
// A UE4 header is the empty `Serialize4` summary. Any other package still
// returns "UPackage isn't ported". Transforms are not wired.
// Not registered: `app_xaml.rs` still lists Uncore and Arkane. The spec names
// `GameX.Epic.EpicArchive`.

use std::sync::Arc;
use gamex::binary::{newArchive, AssetFactory, Archive, BinaryArchive, BinaryState};
use gamex::family::FamilyGame;
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::binary::Binary_Pck;
use crate::formats::unreal::{Binary_UAsset, Binary_UBulk};

/// EpicArchive
pub struct EpicArchive;

impl EpicArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> Arc<BinaryArchive> {
        let mut s = BinaryArchive::new(parent, state, Some(Binary_Pck::current()));
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        newArchive(s)
    }

    // #region Factories

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        Self::unrealAssetFactory(source, game)
    }

    pub fn unrealAssetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".uasset" | ".umap" => (Tag::Int(0), Some(Binary_UAsset::factory)),
            ".uexp" | ".ubulk" | ".uptnl" | ".ufont" => (Tag::Int(0), Some(Binary_UBulk::factory)),
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}
