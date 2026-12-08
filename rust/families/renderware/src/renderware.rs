// PORT-SOURCE: Families/GameX.RenderWare/RenderWare.cs
// PORT-SHA: 017b2c6a30115f82
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (empty extension is a directory, .img is
// Binary_RenderWare), assetFactory (.txd is Binary_Txd, .dff is Binary_Dff, .col is Binary_Col, every other
// extension is UncoreArchive.assetFactory), and register().
// ITransformAsset is not wired: UnknownTransform stays unwired.
// The Explorer must call register(), or opening RenderWare fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::renderware::binary::{Binary_Col, Binary_Dff, Binary_RenderWare, Binary_Txd};

pub fn register() {
    registerType::<ArchiveFactory>("GameX.RenderWare.RenderWareArchive, GameX.RenderWare", |parent, state| Ok(RenderWareArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// RenderWareArchive
pub struct RenderWareArchive;

impl RenderWareArchive {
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
            ".img" => Some(Binary_RenderWare::current()),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".txd" => (Tag::Int(0), Some(Binary_Txd::factory)),
            ".dff" => (Tag::Int(0), Some(Binary_Dff::factory)),
            ".col" => (Tag::Int(0), Some(Binary_Col::factory)),
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn imgSelectsTheReaderAndABodyDoesNot() {
        let game = FamilyGame::default();
        assert!(RenderWareArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(RenderWareArchive::getArcBinary(&game, ".img").unwrap().is_some());
        assert!(RenderWareArchive::getArcBinary(&game, ".dff").is_err());
        assert!(RenderWareArchive::getArcBinary(&game, ".col").is_err());
        let factory = |path: &str| RenderWareArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("sound.wav").is_some());
        assert!(factory("wheels.txd").is_some());
        assert!(factory("radar.dff").is_some());
        assert!(factory("ped.col").is_some());
    }
}
