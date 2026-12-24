// PORT-SOURCE: Families/GameX.Embracer/Volition/Volition.cs
// PORT-SHA: 401bd9c61db69764
// PORT-STATUS: partial
//
// Ported: VolitionArchive constructor, getArcBinary (Descent is Binary_Descent,
// CTG is Binary_Ctg, Geo-Mod and Geo-Mod2 are Binary_GeoMod), assetFactory
// (.256 is Binary_Pal.factory_3, .mvl is Binary_Mvl.factory, otherwise Uncore),
// and register().
// Not ported: DGame.Loaded and D2Game.Loaded (the D and D2 database loaders),
// and ITransformAsset (UnknownTransform is a stub, the same choice as Crystal).
// The Explorer must call register(), or opening Volition fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::formats::binary::Binary_Pal;
use gamex_uncore::uncore::UncoreArchive;
use crate::volition::formats::ctg::Binary_Ctg;
use crate::volition::formats::descent::{Binary_Descent, Binary_Mvl};
use crate::volition::formats::geomod::Binary_GeoMod;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Embracer.VolitionArchive, GameX.Embracer", |parent, state| Ok(VolitionArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// VolitionArchive
pub struct VolitionArchive;

impl VolitionArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let extension = extension(&state.path).to_lowercase();
        let arcBinary = Self::getArcBinary(&state.game, &extension)?;
        let mut s = BinaryArchive::new(parent, state, Some(arcBinary));
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame, _extension: &str) -> io::Result<Arc<dyn ArcBinary>> {
        Ok(match game.engine.0.as_deref() {
            Some("Descent") => Binary_Descent::current(),
            Some("CTG") => Binary_Ctg::current(),
            Some("Geo-Mod") => Binary_GeoMod::current(),
            Some("Geo-Mod2") => Binary_GeoMod::current(),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".256" => (Tag::Int(0), Some(Binary_Pal::factory_3)),
            ".mvl" => (Tag::Int(0), Some(Binary_Mvl::factory)),
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}
