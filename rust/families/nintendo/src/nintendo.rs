// PORT-SOURCE: Families/GameX.Nintendo/Nintendo.cs
// PORT-SHA: 264be54abe9ceffe
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (.xxx is Binary_XXX; any other extension throws),
// assetFactory (Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub.
// The Explorer must call register(), or opening Nintendo fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::binary::Binary_XXX;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Nintendo.NintendoArchive, GameX.Nintendo", |parent, state| Ok(NintendoArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// NintendoArchive
pub struct NintendoArchive;

impl NintendoArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let extension = extension(&state.path).to_lowercase();
        let arcBinary = Self::getArcBinary(&state.game, &extension)?;
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(_game: &FamilyGame, extension: &str) -> io::Result<Option<Arc<dyn ArcBinary>>> {
        Ok(match extension {
            ".xxx" => Some(Binary_XXX::current()),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}
