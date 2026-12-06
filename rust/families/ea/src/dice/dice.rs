// PORT-SOURCE: Families/GameX.EA/DICE/DICE.cs
// PORT-SHA: 404cec489fc9c131
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (an empty extension is a directory, .toc and
// .sb are Binary_DICE, anything else throws), assetFactory (Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub.
// The Explorer must call register(), or opening DICE fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::dice::formats::frostbite::binary::Binary_DICE;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.DICE.DICEArchive, GameX.EA", |parent, state| Ok(DICEArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// DICEArchive
pub struct DICEArchive;

impl DICEArchive {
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
            ".toc" | ".sb" => Some(Binary_DICE::current()),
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
    fn tocAndSbAreFrostbiteAndAnEmptyPathIsADirectory() {
        let game = FamilyGame::default();
        assert!(DICEArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(DICEArchive::getArcBinary(&game, ".toc").unwrap().is_some());
        assert!(DICEArchive::getArcBinary(&game, ".sb").unwrap().is_some());
        assert!(DICEArchive::getArcBinary(&game, ".cas").is_err());
        assert!(DICEArchive::getArcBinary(&game, ".pak").is_err());
        let factory = |path: &str| DICEArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("music.ogg").is_some());
        assert!(factory("layout.toc").is_none());
    }
}
