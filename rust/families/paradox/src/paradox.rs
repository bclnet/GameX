// PORT-SOURCE: Families/GameX.Paradox/Paradox.cs
// PORT-SHA: 27c543f8abf7288a
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (an empty extension is a directory; no
// container is installed, so every other extension throws), assetFactory
// (Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening Paradox fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Paradox.ParadoxArchive, GameX.Paradox", |parent, state| Ok(ParadoxArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// ParadoxArchive
pub struct ParadoxArchive;

impl ParadoxArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let extension = extension(&state.path).to_lowercase();
        let arcBinary = Self::getArcBinary(&state.game, &extension)?;
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame, extension: &str) -> io::Result<Option<Arc<dyn ArcBinary>>> {
        Ok(match extension {
            "" => None,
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
    fn emptyExtensionIsADirectoryAndAZipThrows() {
        let game = FamilyGame::default();
        assert!(ParadoxArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(ParadoxArchive::getArcBinary(&game, ".zip").is_err());
        assert!(ParadoxArchive::getArcBinary(&game, ".pak").is_err());
        let factory = |path: &str| ParadoxArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("music.ogg").is_some());
        assert!(factory("save.eu4").is_none());
    }
}
