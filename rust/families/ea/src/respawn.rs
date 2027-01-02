// PORT-SOURCE: Families/GameX.EA/Respawn.cs
// PORT-SHA: 6e649f906ea91486
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (an empty extension is a directory; no
// container is installed, so every other extension throws), assetFactory
// (Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening Respawn fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.EA.RespawnArchive, GameX.EA", |parent, state| Ok(RespawnArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// RespawnArchive
pub struct RespawnArchive;

impl RespawnArchive {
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
        assert!(RespawnArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(RespawnArchive::getArcBinary(&game, ".map").is_err());
        assert!(RespawnArchive::getArcBinary(&game, ".pak").is_err());
        let factory = |path: &str| RespawnArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("music.ogg").is_some());
        assert!(factory("panda.tex").is_none());
    }
}
