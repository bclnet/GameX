// PORT-SOURCE: Families/GameX.TakeTwo/X2K.cs
// PORT-SHA: 11dd2a37d34f54db
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (.xxx Binary_XXX; any other extension throws),
// assetFactory (Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening X2K fails with "unknown ArchiveType".
// Do not register until an isolated open lists files. Binary_XXX stores an empty file list.
// Python X2KArchive.getArcBinary is pass and does not select .xxx.

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::binary_x2k::Binary_XXX;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.TakeTwo.X2KArchive, GameX.TakeTwo", |parent, state| Ok(X2KArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// X2KArchive
pub struct X2KArchive;

impl X2KArchive {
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

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn xxxSelectsReaderAndOtherExtensionsThrow() {
        let game = FamilyGame::default();
        assert!(X2KArchive::getArcBinary(&game, ".xxx").unwrap().is_some());
        assert!(X2KArchive::getArcBinary(&game, "").is_err());
        assert!(X2KArchive::getArcBinary(&game, ".pak").is_err());
        let factory = |path: &str| X2KArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("music.ogg").is_some());
    }
}
