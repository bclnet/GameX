// PORT-SOURCE: Families/GameX.Ubisoft/Ubisoft.cs
// PORT-SHA: 7d65a9529c828775
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (null or a non-.zip path is Binary_Ubi, .zip is Binary_Zip),
// assetFactory (.dds is Binary_Dds, otherwise a null factory), and register().
// ITransformAsset is not wired: UnknownTransform is a stub.
// The Explorer must call register(), or opening Ubisoft fails with "unknown ArchiveType".

use std::io;
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::formats::binary::{Binary_Dds, Binary_Zip};
use crate::formats::binary::Binary_Ubi;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Ubisoft.UbisoftArchive, GameX.Ubisoft", |parent, state| Ok(UbisoftArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// UbisoftArchive
pub struct UbisoftArchive;

impl UbisoftArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let arcBinary = Self::getArcBinary(&state.game, Some(state.path.as_str()))?;
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame, filePath: Option<&str>) -> io::Result<Option<Arc<dyn ArcBinary>>> {
        Ok(Some(if filePath.is_none() || extension(filePath.unwrap()).to_lowercase() != ".zip" {
            Binary_Ubi::current()
        } else {
            Binary_Zip::getArcBinary(game)
        }))
    }

    pub fn assetFactory(source: &FileSource, _game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".dds" => (Tag::Int(0), Some(Binary_Dds::factory)),
            _ => (Tag::Int(0), None),
        }
    }

    // #endregion
}
