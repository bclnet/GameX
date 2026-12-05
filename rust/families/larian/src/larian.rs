// PORT-SOURCE: Families/GameX.Larian/Larian.cs
// PORT-SHA: a082994dc5d917ff
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (empty is a directory, .pak is Binary_Larian), assetFactory
// (Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub.
// The Explorer must call register(), or opening Larian fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::binary::Binary_Larian;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Larian.LarianArchive, GameX.Larian", |parent, state| Ok(LarianArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// LarianArchive
pub struct LarianArchive;

impl LarianArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let extension = extension(&state.path).to_lowercase();
        let arcBinary = Self::getArcBinary(&state.game, &extension)?;
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame, extension: &str) -> io::Result<Option<Arc<dyn ArcBinary>>> {
        let _ = game;
        Ok(match extension {
            "" => None,
            ".pak" => Some(Binary_Larian::current()),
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
    fn pakSelectsTheReader() {
        let game = FamilyGame::empty();
        assert!(LarianArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(LarianArchive::getArcBinary(&game, ".pak").unwrap().is_some());
        let err = match LarianArchive::getArcBinary(&game, ".dat") { Err(e) => e, Ok(_) => panic!("expected error") };
        assert_eq!(err.kind(), ErrorKind::InvalidInput);
        assert_eq!(err.to_string(), "ArgumentOutOfRangeException");
    }
}
