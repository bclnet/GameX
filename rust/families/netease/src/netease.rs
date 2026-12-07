// PORT-SOURCE: Families/GameX.NetEase/NetEase.cs
// PORT-SHA: 6f98aff2752d621a
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (an empty extension is a directory; an
// unknown extension throws), assetFactory (Uncore, null add), and register().
// ITransformAsset is not wired: UnknownTransform is a stub.
// No container is selected. The Explorer must call register(), or opening
// NetEase fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.NetEase.NetEaseArchive, GameX.NetEase", |parent, state| Ok(NetEaseArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// NetEaseArchive
pub struct NetEaseArchive;

impl NetEaseArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let extension = extension(&state.path).to_lowercase();
        let arcBinary = Self::getArcBinary(&state.game, &extension)?;
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    fn getArcBinary(_game: &FamilyGame, extension: &str) -> io::Result<Option<Arc<dyn ArcBinary>>> {
        Ok(match extension {
            "" => None,
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        UncoreArchive::assetFactory(source, game, None)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn emptyIsADirectoryAndAnUnknownExtensionThrows() {
        let game = FamilyGame::default();
        assert!(NetEaseArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(NetEaseArchive::getArcBinary(&game, ".pak").is_err());
    }
}
