// PORT-SOURCE: Families/GameX.IO/IO.cs
// PORT-SHA: 1a51da40015729a0
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (empty extension is a directory, .pc_headerlib
// is Binary_IO), assetFactory (Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening IO fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::glacier::binary::Binary_IO;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.IO.IOArchive, GameX.IO", |parent, state| Ok(IOArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// IOArchive
pub struct IOArchive;

impl IOArchive {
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
            ".pc_headerlib" => Some(Binary_IO::current()),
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
    fn headerlibUsesIoAndAnUnknownExtensionThrows() {
        let game = FamilyGame::empty();
        assert!(IOArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(IOArchive::getArcBinary(&game, ".pc_headerlib").unwrap().is_some());
        assert!(IOArchive::getArcBinary(&game, ".rpkg").is_err());
        assert!(IOArchive::getArcBinary(&game, ".zip").is_err());
        let factory = |path: &str| IOArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("note.txt").is_some());
        assert!(factory("panda.foo").is_none());
    }
}
