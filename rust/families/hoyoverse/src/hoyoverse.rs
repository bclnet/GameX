// PORT-SOURCE: Families/GameX.HoYoverse/HoYoverse.cs
// PORT-SHA: 96a4e85d1680a512
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (an empty extension is a directory; an
// unknown extension throws), assetFactory (Uncore, null add), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// Binary_HoYoverse is not selected. No install was opened, so no container was added.
// The Explorer must call register(), or opening HoYoverse fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.HoYoverse.HoYoverseArchive, GameX.HoYoverse", |parent, state| Ok(HoYoverseArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// HoYoverseArchive
pub struct HoYoverseArchive;

impl HoYoverseArchive {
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
            "" => None,
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        UncoreArchive::assetFactory(source, game, None)
    }

    // #endregion
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn emptyIsADirectoryAndAnUnknownExtensionThrows() {
        let game = FamilyGame::default();
        assert!(HoYoverseArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(HoYoverseArchive::getArcBinary(&game, ".pak").is_err());
        assert!(HoYoverseArchive::getArcBinary(&game, ".blk").is_err());
        assert!(HoYoverseArchive::getArcBinary(&game, ".assets").is_err());
        let factory = |path: &str| HoYoverseArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("music.ogg").is_some());
        assert!(factory("panda.tex").is_none());
    }
}
