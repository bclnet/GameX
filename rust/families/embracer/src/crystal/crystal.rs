// PORT-SOURCE: Families/GameX.Embracer/Crystal/Crystal.cs
// PORT-SHA: b53dccb3560fc2f8
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (empty, .pak is Binary_Zip, Unreal .pak is Binary_Pck,
// .car is Binary_Iso, .pkg is Binary_Pkg, Cdc .tiger is Binary_Tiger, Cdc .000 and .dat are Binary_Bigfile),
// assetFactory (.cnf, .nfo, .json, .hlsl, .toc, and .rtf are Binary_Txt, .jam is Binary_Jam,
// .sag is Binary_Sag, .ogg goes to Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as ID.
// The Explorer must call register(), or opening Crystal fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_epic::formats::binary::Binary_Pck;
use gamex_uncore::formats::binary::{Binary_Iso, Binary_Txt, Binary_Zip};
use gamex_uncore::uncore::UncoreArchive;
use crate::crystal::formats::binary::{Binary_Jam, Binary_Pkg, Binary_Sag};
use crate::crystal::formats::cdc::binary::{Binary_Bigfile, Binary_Tiger};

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
        Ok(match (game.engine.0.as_deref(), extension) {
            (Some("Unreal"), ".pak") => Some(Binary_Pck::current()),
            (_, "") => None,
            (_, ".pak") => Some(Binary_Zip::getArcBinary(game)),
            (_, ".car") => Some(Binary_Iso::mode2()),
            (_, ".pkg") => Some(Binary_Pkg::current()),
            (Some("Cdc"), ".tiger") => Some(Binary_Tiger::current()),
            (Some("Cdc"), ".000" | ".dat") => Some(Binary_Bigfile::current()),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".cnf" | ".nfo" | ".json" | ".hlsl" | ".toc" | ".rtf" => (Tag::Int(0), Some(Binary_Txt::factory)),
            ".jam" => (Tag::Int(0), Some(Binary_Jam::factory)),
            ".sag" => (Tag::Int(0), Some(Binary_Sag::factory)),
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}
