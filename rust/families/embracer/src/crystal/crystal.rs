// PORT-SOURCE: Families/GameX.Embracer/Crystal/Crystal.cs
// PORT-SHA: b53dccb3560fc2f8
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (empty, .pak is Binary_Zip, .car is Binary_Car),
// assetFactory (.cnf is Binary_Txt, .ogg goes to Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as ID.
// The Explorer must call register(), or opening Crystal fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::formats::binary::{Binary_Txt, Binary_Zip};
use gamex_uncore::uncore::UncoreArchive;
use crate::crystal::formats::binary::Binary_Car;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Embracer.CrystalArchive, GameX.Embracer", |parent, state| Ok(CrystalArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// CrystalArchive
pub struct CrystalArchive;

impl CrystalArchive {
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
            ".pak" => Some(Binary_Zip::getArcBinary(game)),
            ".car" => Some(Binary_Car::current()),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".cnf" => (Tag::Int(0), Some(Binary_Txt::factory)),
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}
