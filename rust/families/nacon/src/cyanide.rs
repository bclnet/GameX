// PORT-SOURCE: Families/GameX.Nacon/Cyanide.cs
// PORT-SHA: e2a2f1ad3bfacf90
// PORT-STATUS: partial
//
// Ported: constructor always Binary_Cpk::current(), assetFactory (.dds is
// Binary_Dds::factory, otherwise (0, null)), and register().
// ITransformAsset is not wired: UnknownTransform is a stub.
// The Explorer must call register(), or opening Nacon fails with "unknown ArchiveType".

use std::sync::Arc;
use gamex::binary::{newArchive, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::formats::binary::Binary_Dds;
use crate::formats::binary::Binary_Cpk;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Nacon.CyanideArchive, GameX.Nacon", |parent, state| Ok(CyanideArchive::new(parent, state) as Arc<dyn Archive>));
}

/// CyanideArchive
pub struct CyanideArchive;

impl CyanideArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> Arc<BinaryArchive> {
        let mut s = BinaryArchive::new(parent, state, Some(Binary_Cpk::current()));
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        newArchive(s)
    }

    // #region Factories

    pub fn assetFactory(source: &FileSource, _game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".dds" => (Tag::Int(0), Some(Binary_Dds::factory)),
            _ => (Tag::Int(0), None),
        }
    }

    // #endregion
}
