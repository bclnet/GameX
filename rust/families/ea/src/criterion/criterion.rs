// PORT-SOURCE: Families/GameX.EA/Criterion.cs
// PORT-SHA: daea8c59feab2e53
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (empty extension is a directory, .img is
// Binary_RenderWare), assetFactory (.txd is Binary_Txd, .dff is Binary_Dff, .col is Binary_Col, every other
// extension is UncoreArchive.assetFactory). .ifp is Binary_Ifp, .ide is Binary_Ide,
// .ipl is Binary_Ipl, .gxt is Binary_Gxt, and .scm is Binary_Scm. handling.cfg is
// Binary_Handling. water.dat is Binary_Water. weapon.dat is Binary_Weapon. pedstats.dat is Binary_PedStats. surface.dat is Binary_Surface. fistfite.dat is Binary_Fist. default.dat, gta_vc.dat, animviewer.dat, and map0.dat through map7.dat are Binary_Load. ped.dat is Binary_Ped. pedgrp.dat is Binary_PedGrp. carcols.dat is Binary_Carcols. timecyc.dat is Binary_Timecyc. particle.cfg is Binary_Particle. train.dat and train2.dat are Binary_Train. flight.dat, flight2.dat, flight3.dat, and spath0.dat are Binary_Path. object.dat is Binary_Object. main.sc and debug.sc are Binary_Sc. A remaining .dat, other than Cullzone.dat, Cullzoneempty.dat, and WATERPRO.DAT, is Binary_CamPath. .scm stays Binary_Scm. .zon is Binary_Zone. .sdt is Binary_Sdt.
// .adf is Binary_Adf. register().
// ITransformAsset is not wired: UnknownTransform stays unwired.
// The Explorer must call register(), or opening RenderWare fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::criterion::formats::renderware::binary::{Binary_Adf, Binary_Col, Binary_Dff, Binary_Gxt, Binary_Handling, Binary_Ide, Binary_Ifp, Binary_Ipl, Binary_RenderWare, Binary_Scm, Binary_Sdt, Binary_Txd, Binary_Water, Binary_Weapon, Binary_Zone};
use crate::criterion::formats::renderware::binary_pedstats::Binary_PedStats;
use crate::criterion::formats::renderware::binary_surface::{Binary_Fist, Binary_Surface};
use crate::criterion::formats::renderware::binary_load::Binary_Load;
use crate::criterion::formats::renderware::binary_ped::{Binary_Ped, Binary_PedGrp};
use crate::criterion::formats::renderware::binary_carcols::Binary_Carcols;
use crate::criterion::formats::renderware::binary_timecyc::Binary_Timecyc;
use crate::criterion::formats::renderware::binary_particle::Binary_Particle;
use crate::criterion::formats::renderware::binary_train::{Binary_Path, Binary_Train};
use crate::criterion::formats::renderware::binary_object::Binary_Object;
use crate::criterion::formats::renderware::binary_sc::Binary_Sc;
use crate::criterion::formats::renderware::binary_campath::Binary_CamPath;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.EA.CriterionArchive, GameX.EA", |parent, state| Ok(CriterionArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// CriterionArchive
pub struct CriterionArchive;

impl CriterionArchive {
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
            ".sdt" => Some(Binary_Sdt::current()),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        let name = source.path.rsplit(['\\', '/']).next().unwrap();
        if name.eq_ignore_ascii_case("handling.cfg") { return (Tag::Int(0), Some(Binary_Handling::factory)); }
        if name.eq_ignore_ascii_case("water.dat") { return (Tag::Int(0), Some(Binary_Water::factory)); }
        if name.eq_ignore_ascii_case("weapon.dat") { return (Tag::Int(0), Some(Binary_Weapon::factory)); }
        if name.eq_ignore_ascii_case("pedstats.dat") { return (Tag::Int(0), Some(Binary_PedStats::factory)); }
        if name.eq_ignore_ascii_case("surface.dat") { return (Tag::Int(0), Some(Binary_Surface::factory)); }
        if name.eq_ignore_ascii_case("fistfite.dat") { return (Tag::Int(0), Some(Binary_Fist::factory)); }
        if name.eq_ignore_ascii_case("default.dat") || name.eq_ignore_ascii_case("gta_vc.dat") || name.eq_ignore_ascii_case("animviewer.dat") { return (Tag::Int(0), Some(Binary_Load::factory)); }
        if name.len() == 8 && name[..3].eq_ignore_ascii_case("map") && name[4..].eq_ignore_ascii_case(".dat") && name.as_bytes()[3].is_ascii_digit() && name.as_bytes()[3] <= b'7' { return (Tag::Int(0), Some(Binary_Load::factory)); }
        if name.eq_ignore_ascii_case("ped.dat") { return (Tag::Int(0), Some(Binary_Ped::factory)); }
        if name.eq_ignore_ascii_case("pedgrp.dat") { return (Tag::Int(0), Some(Binary_PedGrp::factory)); }
        if name.eq_ignore_ascii_case("carcols.dat") { return (Tag::Int(0), Some(Binary_Carcols::factory)); }
        if name.eq_ignore_ascii_case("timecyc.dat") { return (Tag::Int(0), Some(Binary_Timecyc::factory)); }
        if name.eq_ignore_ascii_case("particle.cfg") { return (Tag::Int(0), Some(Binary_Particle::factory)); }
        if name.eq_ignore_ascii_case("train.dat") || name.eq_ignore_ascii_case("train2.dat") { return (Tag::Int(0), Some(Binary_Train::factory)); }
        if name.eq_ignore_ascii_case("flight.dat") || name.eq_ignore_ascii_case("flight2.dat") || name.eq_ignore_ascii_case("flight3.dat") || name.eq_ignore_ascii_case("spath0.dat") { return (Tag::Int(0), Some(Binary_Path::factory)); }
        if name.eq_ignore_ascii_case("object.dat") { return (Tag::Int(0), Some(Binary_Object::factory)); }
        if name.eq_ignore_ascii_case("main.sc") || name.eq_ignore_ascii_case("debug.sc") { return (Tag::Int(0), Some(Binary_Sc::factory)); }
        if name.len() >= 4 && name[name.len() - 4..].eq_ignore_ascii_case(".dat")
            && !name.eq_ignore_ascii_case("cullzone.dat")
            && !name.eq_ignore_ascii_case("cullzoneempty.dat")
            && !name.eq_ignore_ascii_case("waterpro.dat") {
            return (Tag::Int(0), Some(Binary_CamPath::factory));
        }
        match extension(&source.path).to_lowercase().as_str() {
            ".txd" => (Tag::Int(0), Some(Binary_Txd::factory)),
            ".dff" => (Tag::Int(0), Some(Binary_Dff::factory)),
            ".col" => (Tag::Int(0), Some(Binary_Col::factory)),
            ".ifp" => (Tag::Int(0), Some(Binary_Ifp::factory)),
            ".ide" => (Tag::Int(0), Some(Binary_Ide::factory)),
            ".ipl" => (Tag::Int(0), Some(Binary_Ipl::factory)),
            ".gxt" => (Tag::Int(0), Some(Binary_Gxt::factory)),
            ".scm" => (Tag::Int(0), Some(Binary_Scm::factory)),
            ".zon" => (Tag::Int(0), Some(Binary_Zone::factory)),
            ".adf" => (Tag::Int(0), Some(Binary_Adf::factory)),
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
        assert!(CriterionArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(CriterionArchive::getArcBinary(&game, ".img").unwrap().is_some());
        assert!(CriterionArchive::getArcBinary(&game, ".dff").is_err());
        assert!(CriterionArchive::getArcBinary(&game, ".col").is_err());
        assert!(CriterionArchive::getArcBinary(&game, ".ifp").is_err());
        assert!(CriterionArchive::getArcBinary(&game, ".scm").is_err());
        assert!(CriterionArchive::getArcBinary(&game, ".cfg").is_err());
        assert!(CriterionArchive::getArcBinary(&game, ".dat").is_err());
        assert!(CriterionArchive::getArcBinary(&game, ".zon").is_err());
        assert!(CriterionArchive::getArcBinary(&game, ".sdt").unwrap().is_some());
        assert!(CriterionArchive::getArcBinary(&game, ".raw").is_err());
        assert!(CriterionArchive::getArcBinary(&game, ".adf").is_err());
        let factory = |path: &str| CriterionArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("sound.wav").is_some());
        assert!(factory("wheels.txd").is_some());
        assert!(factory("radar.dff").is_some());
        assert!(factory("ped.col").is_some());
        assert!(factory("ped.ifp").is_some());
        assert!(factory("littleha.ide").is_some());
        assert!(factory("littleha.ipl").is_some());
        assert!(factory("american.gxt").is_some());
        assert!(factory("main.scm").is_some());
        assert_eq!(factory("handling.cfg"), Some(Binary_Handling::factory));
        assert_eq!(factory(r"data\handling.cfg"), Some(Binary_Handling::factory));
        assert_ne!(factory("particle.cfg"), Some(Binary_Handling::factory));
        assert_eq!(factory("water.dat"), Some(Binary_Water::factory));
        assert_eq!(factory(r"data\water.dat"), Some(Binary_Water::factory));
        assert_ne!(factory("weapon.dat"), Some(Binary_Water::factory));
        assert_eq!(factory("weapon.dat"), Some(Binary_Weapon::factory));
        assert_eq!(factory(r"data\weapon.dat"), Some(Binary_Weapon::factory));
        assert_eq!(factory("pedstats.dat"), Some(Binary_PedStats::factory));
        assert_eq!(factory(r"data\pedstats.dat"), Some(Binary_PedStats::factory));
        assert_eq!(factory("surface.dat"), Some(Binary_Surface::factory));
        assert_eq!(factory("fistfite.dat"), Some(Binary_Fist::factory));
        assert_eq!(factory(r"data\fistfite.dat"), Some(Binary_Fist::factory));
        assert_eq!(factory("default.dat"), Some(Binary_Load::factory));
        assert_eq!(factory("gta_vc.dat"), Some(Binary_Load::factory));
        assert_eq!(factory("animviewer.dat"), Some(Binary_Load::factory));
        assert_eq!(factory("map0.dat"), Some(Binary_Load::factory));
        assert_eq!(factory(r"data\maps\map7.dat"), Some(Binary_Load::factory));
        assert_ne!(factory("map8.dat"), Some(Binary_Load::factory));
        assert_eq!(factory(r"data\gta_vc.dat"), Some(Binary_Load::factory));
        assert_eq!(factory("ped.dat"), Some(Binary_Ped::factory));
        assert_eq!(factory("pedgrp.dat"), Some(Binary_PedGrp::factory));
        assert_eq!(factory(r"data\ped.dat"), Some(Binary_Ped::factory));
        assert_eq!(factory("carcols.dat"), Some(Binary_Carcols::factory));
        assert_eq!(factory("timecyc.dat"), Some(Binary_Timecyc::factory));
        assert_eq!(factory("particle.cfg"), Some(Binary_Particle::factory));
        assert_eq!(factory(r"data\particle.cfg"), Some(Binary_Particle::factory));
        assert_ne!(factory("handling.cfg"), Some(Binary_Particle::factory));
        assert_eq!(factory("train.dat"), Some(Binary_Train::factory));
        assert_eq!(factory("train2.dat"), Some(Binary_Train::factory));
        assert_eq!(factory(r"data\train.dat"), Some(Binary_Train::factory));
        assert_eq!(factory("flight.dat"), Some(Binary_Path::factory));
        assert_eq!(factory(r"data\paths\flight.dat"), Some(Binary_Path::factory));
        assert_eq!(factory("spath0.dat"), Some(Binary_Path::factory));
        assert_ne!(factory("flight4.dat"), Some(Binary_Path::factory));
        assert_eq!(factory("object.dat"), Some(Binary_Object::factory));
        assert_eq!(factory(r"data\object.dat"), Some(Binary_Object::factory));
        assert_eq!(factory("main.sc"), Some(Binary_Sc::factory));
        assert_eq!(factory("debug.sc"), Some(Binary_Sc::factory));
        assert_eq!(factory(r"data\main.sc"), Some(Binary_Sc::factory));
        assert_ne!(factory("main.scm"), Some(Binary_Sc::factory));
        assert_eq!(factory("ass_1.dat"), Some(Binary_CamPath::factory));
        assert_eq!(factory(r"anim\cuts.img:ass_1.dat"), Some(Binary_CamPath::factory));
        assert_ne!(factory("Cullzone.dat"), Some(Binary_CamPath::factory));
        assert_ne!(factory("WATERPRO.DAT"), Some(Binary_CamPath::factory));
        assert_ne!(factory("water.dat"), Some(Binary_CamPath::factory));
        assert_eq!(factory("map.zon"), Some(Binary_Zone::factory));
        assert_eq!(factory(r"data\info.zon"), Some(Binary_Zone::factory));
        assert_eq!(factory(r"data\navig.zon"), Some(Binary_Zone::factory));
        assert_eq!(factory("EMOTION.adf"), Some(Binary_Adf::factory));
        assert_eq!(factory(r"Audio\KCHAT.adf"), Some(Binary_Adf::factory));
    }
}
