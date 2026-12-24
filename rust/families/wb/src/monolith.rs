// PORT-SOURCE: Families/GameX.WB/Monolith.cs
// PORT-SHA: 7cea0a7490c7661e
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (null or a non-.zip path is Binary_Lith,
// .zip is Binary_Zip), assetFactory (.dds is Binary_Dds, otherwise a null
// factory), and register() under "GameX.WB.MonolithArchive, GameX.WB".
// ITransformAsset is not wired: UnknownTransform is a stub.
// The Explorer must call register(), or opening WB+Monolith fails with
// "unknown ArchiveType". app_xaml.rs does not call it.

use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::formats::binary::{Binary_Dds, Binary_Zip};
use crate::formats::lithtech::binary::Binary_Lith;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.WB.MonolithArchive, GameX.WB", |parent, state| Ok(MonolithArchive::new(parent, state) as Arc<dyn Archive>));
}

/// MonolithArchive
pub struct MonolithArchive;

impl MonolithArchive {
    /// Initializes a new instance of the MonolithArchive class.
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> Arc<BinaryArchive> {
        let arcBinary = Self::getArcBinary(&state.game, Some(state.path.as_str()));
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        newArchive(s)
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame, filePath: Option<&str>) -> Option<Arc<dyn ArcBinary>> {
        Some(if filePath.is_none() || extension(filePath.unwrap()).to_lowercase() != ".zip" {
            Binary_Lith::current()
        } else {
            Binary_Zip::getArcBinary(game)
        })
    }

    pub fn assetFactory(source: &FileSource, _game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".dds" => (Tag::Int(0), Some(Binary_Dds::factory)),
            _ => (Tag::Int(0), None),
        }
    }

    // #endregion
}
