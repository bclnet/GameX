// PORT-SOURCE: Families/GameX.Remedy/Remedy.cs
// PORT-SHA: 808762ab7c6748d0
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (an empty extension is a directory; no
// container is selected), assetFactory (Uncore, which owns .ogg), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// No Northlight container: Control, Alan Wake, and Quantum Break are not installed.
// The Explorer must call register(), or opening Remedy fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Remedy.RemedyArchive, GameX.Remedy", |parent, state| Ok(RemedyArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// RemedyArchive
pub struct RemedyArchive;

impl RemedyArchive {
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
    use gamex::family::FamilyGame;
    use gamex::meta::FileSource;

    #[test]
    fn emptyIsADirectoryAndAnExtensionThrows() {
        let game = FamilyGame::default();
        assert!(RemedyArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(RemedyArchive::getArcBinary(&game, ".rmdp").is_err());
        let factory = |path: &str| RemedyArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("music.ogg").is_some());
        assert!(factory("mesh.rmdp").is_none());
    }
}
