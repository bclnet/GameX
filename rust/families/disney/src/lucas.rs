// PORT-SOURCE: Families/GameX.Disney/Lucas.cs
// PORT-SHA: cc9c588e57cffe3f
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (engine SPUTM is Binary_Scumm, Jedi is
// Binary_Jedi, else null), assetFactory (.nwx is Binary_Nwx, .san is Binary_San,
// else Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub.
// The Explorer calls `register()`.

use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::binary::{Binary_Nwx, Binary_San};
use crate::formats::jedi::binary::Binary_Jedi;
use crate::formats::scumm::binary::Binary_Scumm;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Disney.LucasArchive, GameX.Disney", |parent, state| Ok(LucasArchive::new(parent, state) as Arc<dyn Archive>));
}

/// LucasArchive
pub struct LucasArchive;

impl LucasArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> Arc<BinaryArchive> {
        let extension = extension(&state.path).to_lowercase();
        let arcBinary = Self::getArcBinary(&state.game, &extension);
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        newArchive(s)
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame, _extension: &str) -> Option<Arc<dyn ArcBinary>> {
        match game.engine.0.as_deref() {
            Some("SPUTM") => Some(Binary_Scumm::current()),
            Some("Jedi") => Some(Binary_Jedi::current()),
            _ => None,
        }
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".nwx" => (Tag::Int(0), Some(Binary_Nwx::factory)),
            ".san" => (Tag::Int(0), Some(Binary_San::factory)),
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}
