// PORT-SOURCE: Families/GameX.EA/Bullfrog.cs
// PORT-SHA: 7efeca652e1b5e37
// PORT-STATUS: partial
//
// Ported: BullfrogArchive constructor, getArcBinary, assetFactory, and register().
// DKGame, DK2Game, P2Game, and SGame Loaded stay out: registerGameLoaded exists,
// and the Rust databases those hooks call are still todo stubs.
// ITransformAsset stays unwired.
// The Explorer must call register(), or opening Bullfrog fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{FileSource, Tag};
use crate::bullfrog::formats::binary::{Binary_Bullfrog, Binary_Populus, Binary_Syndicate};

pub fn register() {
    registerType::<ArchiveFactory>("GameX.EA.BullfrogArchive, GameX.EA", |parent, state| Ok(BullfrogArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// BullfrogArchive
pub struct BullfrogArchive;

impl BullfrogArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let arcBinary = Self::getArcBinary(&state.game, &state.path)?;
        let mut s = BinaryArchive::new(parent, state, Some(arcBinary));
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame, _filePath: &str) -> io::Result<Arc<dyn ArcBinary>> {
        Ok(match game.id.as_str() {
            "DK" | "DK2" => Binary_Bullfrog::current(),           // Keeper
            "P" | "P2" | "P3" => Binary_Populus::current(),      // Populus
            "S" | "S2" => Binary_Syndicate::current(),           // Syndicate
            "MC" | "MC2" => Binary_Bullfrog::current(),          // Carpet
            "TP" | "TH" => Binary_Bullfrog::current(),           // Theme
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match game.id.as_str() {
            "DK" | "DK2" => Binary_Bullfrog::assetFactory(source, game),
            "P" | "P2" | "P3" => Binary_Populus::assetFactory(source, game),
            "S" | "S2" => Binary_Syndicate::assetFactory(source, game),
            _ => panic!("ArgumentOutOfRangeException"),
        }
    }

    // #endregion
}
