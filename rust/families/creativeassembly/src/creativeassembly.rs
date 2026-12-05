// PORT-SOURCE: Families/GameX.CreativeAssembly/CreativeAssembly.cs
// PORT-SHA: fa35799fec817fdb
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (empty extension is null, .pack is
// Binary_CreativeAssembly), assetFactory (Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening CreativeAssembly fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::binary::Binary_CreativeAssembly;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.CreativeAssembly.CreativeAssemblyArchive, GameX.CreativeAssembly", |parent, state| Ok(CreativeAssemblyArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// CreativeAssemblyArchive
pub struct CreativeAssemblyArchive;

impl CreativeAssemblyArchive {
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
            ".pack" => Some(Binary_CreativeAssembly::current()),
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
    fn packUsesCreativeAssemblyAndOggStaysWithUncore() {
        let game = FamilyGame::default();
        assert!(CreativeAssemblyArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(CreativeAssemblyArchive::getArcBinary(&game, ".pack").unwrap().is_some());
        assert!(CreativeAssemblyArchive::getArcBinary(&game, ".dat").is_err());
        let factory = |path: &str| CreativeAssemblyArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("music.ogg").is_some());
        assert!(factory("model.unit").is_none());
    }
}
