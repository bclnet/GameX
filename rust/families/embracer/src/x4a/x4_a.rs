// PORT-SOURCE: Families/GameX.Embracer/X4A/X4A.cs
// PORT-SHA: e4adf8df735e0e65
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (empty is null, .vfx is Binary_Vfx), assetFactory
// (UncoreArchive with no extra extensions), and register().
// ITransformAsset is not wired: UnknownTransform is a stub.
// The Explorer must call register(), or opening X4A fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::x4a::formats::foura::binary::Binary_Vfx;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Embracer.X4AArchive, GameX.Embracer", |parent, state| Ok(X4AArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// X4AArchive
pub struct X4AArchive;

impl X4AArchive {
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
            ".vfx" => Some(Binary_Vfx::current()),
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
    fn emptyIsNoneAndVfxSelectsTheReader() {
        let game = FamilyGame::empty();
        assert!(X4AArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(X4AArchive::getArcBinary(&game, ".vfx").unwrap().is_some());
        match X4AArchive::getArcBinary(&game, ".vfs") {
            Err(err) => assert!(err.to_string().contains("ArgumentOutOfRangeException"), "{err}"),
            Ok(_) => panic!(".vfs"),
        }
        match X4AArchive::getArcBinary(&game, ".vfx0") {
            Err(err) => assert!(err.to_string().contains("ArgumentOutOfRangeException"), "{err}"),
            Ok(_) => panic!(".vfx0"),
        }
    }
}
