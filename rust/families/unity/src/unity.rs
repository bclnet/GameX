// PORT-SOURCE: Families/GameX.Unity/Unity.cs
// PORT-SHA: 2bf84501d082f766
// PORT-STATUS: partial
//
// Ported: constructor (`Binary_Unity.Current`), getArcBinary (always `Binary_Unity`),
// assetFactory (every extension goes to Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub.
// The Explorer must call register(), or opening Unity fails with "unknown ArchiveType".

use std::io;
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::unity::binary::Binary_Unity;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Unity.UnityArchive, GameX.Unity", |parent, state| Ok(UnityArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// UnityArchive
pub struct UnityArchive;

impl UnityArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let arcBinary = Self::getArcBinary(&state.game)?;
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(_game: &FamilyGame) -> io::Result<Option<Arc<dyn ArcBinary>>> {
        Ok(Some(Binary_Unity::current()))
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match gamex::meta::extension(&source.path).to_lowercase().as_str() {
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}
