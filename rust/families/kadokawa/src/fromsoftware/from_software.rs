// PORT-SOURCE: Families/GameX.Kadokawa/FromSoftware/FromSoftware.cs
// PORT-SHA: f7f3037b2ecfccd2
// PORT-STATUS: partial
//
// Ported: constructor (Binary_FromSoftware for every extension), assetFactory
// (Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening FromSoftware fails with "unknown ArchiveType".

use std::io;
use std::sync::Arc;
use gamex::binary::{newArchive, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::fromsoftware::formats::binary::Binary_FromSoftware;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.FromSoftware.FromSoftwareArchive, GameX.Kadokawa", |parent, state| Ok(FromSoftwareArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// FromSoftwareArchive
pub struct FromSoftwareArchive;

impl FromSoftwareArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let mut s = BinaryArchive::new(parent, state, Some(Binary_FromSoftware::current()));
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    // #region Factories

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        UncoreArchive::assetFactory(source, game, None)
    }

    // #endregion
}
