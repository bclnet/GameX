// PORT-SOURCE: Families/GameX.Red/Red.cs
// PORT-SHA: 7c93fb5fce0df415
// PORT-STATUS: partial
//
// Ported: constructor (always Binary_Red.Current), assetFactory
// (.dlg/.qdb/.qst to Binary_Gff, otherwise Uncore), and register().
// Binary_Gff is GameX.EA.Formats.Binary_Gff; GameX.Red has no reader of
// that name. The factory calls gamex-bioware, which re-exports the EA port.
// ITransformAsset is not wired: UnknownTransform is a stub.
// The Explorer must call register(), or opening Red fails with "unknown ArchiveType".

use std::sync::Arc;
use gamex::binary::{newArchive, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_bioware::formats::binary::Binary_Gff;
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::redengine::binary::Binary_Red;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Red.RedArchive, GameX.Red", |parent, state| Ok(RedArchive::new(parent, state) as Arc<dyn Archive>));
}

/// RedArchive
pub struct RedArchive;

impl RedArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> Arc<BinaryArchive> {
        let mut s = BinaryArchive::new(parent, state, Some(Binary_Red::current()));
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        newArchive(s)
    }

    // #region Factories

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            // witcher 1
            ".dlg" | ".qdb" | ".qst" => (Tag::Int(0), Some(Binary_Gff::factory)),
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}
