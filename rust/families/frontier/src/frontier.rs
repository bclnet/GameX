// PORT-SOURCE: Families/GameX.Frontier/Frontier.cs
// PORT-SHA: e6979027d68c9167
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (empty extension is a directory, .ovl is
// Binary_Frontier), assetFactory (Uncore, which owns .ogg), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening Frontier fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::cobra::binary::Binary_Frontier;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Frontier.FrontierArchive, GameX.Frontier", |parent, state| Ok(FrontierArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// FrontierArchive
pub struct FrontierArchive;

impl FrontierArchive {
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
            ".ovl" => Some(Binary_Frontier::current()),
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
    fn ovlUsesFrontierAndOggStaysWithUncore() {
        let game = FamilyGame::default();
        assert!(FrontierArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(FrontierArchive::getArcBinary(&game, ".ovl").unwrap().is_some());
        assert!(FrontierArchive::getArcBinary(&game, ".pak").is_err());
        let factory = |path: &str| FrontierArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("music.ogg").is_some());
        assert!(factory("panda.tex").is_none());
    }
}
