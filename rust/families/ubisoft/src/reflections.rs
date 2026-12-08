// PORT-SOURCE: Families/GameX.Ubisoft/Reflections.cs
// PORT-SHA: 1a004208a6d254f4
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (an empty extension is a directory; no
// container is installed, so every other extension throws), assetFactory
// (Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening ReflectionsArchive fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Ubisoft.ReflectionsArchive, GameX.Ubisoft", |parent, state| Ok(ReflectionsArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// ReflectionsArchive
pub struct ReflectionsArchive;

impl ReflectionsArchive {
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
    fn emptyExtensionIsADirectoryAndAMapThrows() {
        let game = FamilyGame::default();
        assert!(ReflectionsArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(ReflectionsArchive::getArcBinary(&game, ".map").is_err());
        assert!(ReflectionsArchive::getArcBinary(&game, ".pak").is_err());
        let factory = |path: &str| ReflectionsArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("music.ogg").is_some());
        assert!(factory("panda.tex").is_none());
    }
}
