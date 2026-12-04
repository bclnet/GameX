// PORT-SOURCE: Families/GameX.Crystal/Crystal.cs
// PORT-SHA: e571de3e4d864f2e
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (empty, .pak is Binary_Zip, .car is Binary_Car),
// assetFactory (.ogg is Binary_Snd, .cnf is Binary_Txt, then Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as ID.
// The Explorer must call register(), or opening Crystal fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::formats::binary::{Binary_Snd, Binary_Txt, Binary_Zip};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::binary::Binary_Car;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Crystal.CrystalArchive, GameX.Crystal", |parent, state| Ok(CrystalArchive::new(parent, state)? as Arc<dyn Archive>));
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
            ".ogg" => (Tag::Int(0), Some(Binary_Snd::factory)),
            ".cnf" => (Tag::Int(0), Some(Binary_Txt::factory)),
            _ => UncoreArchive::assetFactory(source, game),
        }
    }

    // #endregion
}
