// PORT-SOURCE: Families/GameX.GoldenArc/Cryptic.cs
// PORT-SHA: 712494b4aa548ef6
// PORT-STATUS: partial
//
// Ported: constructor always Binary_Hogg::current(), getArcBinary, and
// assetFactory (.bin Binary_Bin, .htex/.wtex Binary_Tex, .mset Binary_MSet,
// .fsb Binary_Fsb, .bik Binary_Bik, otherwise Uncore).
// Binary_Bin, Binary_Tex, and Binary_MSet factories are stubs.
// ITransformAsset is not wired: UnknownTransform is a stub.
// The Explorer must call register(), or opening GoldenArc fails with "unknown ArchiveType".

use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::formats::binary::{Binary_Bik, Binary_Fsb};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::binary::{Binary_Bin, Binary_Hogg, Binary_MSet, Binary_Tex};

pub fn register() {
    registerType::<ArchiveFactory>("GameX.GoldenArc.CrypticArchive, GameX.GoldenArc", |parent, state| Ok(CrypticArchive::new(parent, state) as Arc<dyn Archive>));
}

/// CrypticArchive
pub struct CrypticArchive;

impl CrypticArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> Arc<BinaryArchive> {
        let extension = extension(&state.path).to_lowercase();
        let arcBinary = Self::getArcBinary(&state.game, &extension);
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        newArchive(s)
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame, extension: &str) -> Option<Arc<dyn ArcBinary>> {
        let _ = (game, extension);
        Some(Binary_Hogg::current())
    }

    // ref https://github.com/PlumberTaskForce/Datamining-Guide/blob/master/README.md
    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".bin" => (Tag::Int(0), Some(Binary_Bin::factory)),
            ".htex" | ".wtex" => (Tag::Int(0), Some(Binary_Tex::factory)), // Textures
            ".mset" => (Tag::Int(0), Some(Binary_MSet::factory)), // 3D Models
            ".fsb" => (Tag::Int(0), Some(Binary_Fsb::factory)), // FMod Soundbanks
            ".bik" => (Tag::Int(0), Some(Binary_Bik::factory)), // Bink Video
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}
