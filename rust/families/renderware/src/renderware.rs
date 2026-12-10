// PORT-SOURCE: Families/GameX.RenderWare/RenderWare.cs
// PORT-SHA: 017b2c6a30115f82
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (empty extension is a directory, .img is
// Binary_RenderWare), assetFactory (.txd is Binary_Txd, .dff is Binary_Dff, .col is Binary_Col, every other
// extension is UncoreArchive.assetFactory). .ifp is Binary_Ifp, .ide is Binary_Ide,
// .ipl is Binary_Ipl, .gxt is Binary_Gxt, and .scm is Binary_Scm. handling.cfg is
// Binary_Handling. water.dat is Binary_Water. .zon is Binary_Zone. .sdt is Binary_Sdt.
// .adf is Binary_Adf. register().
// ITransformAsset is not wired: UnknownTransform stays unwired.
// The Explorer must call register(), or opening RenderWare fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::renderware::binary::{Binary_Adf, Binary_Col, Binary_Dff, Binary_Gxt, Binary_Handling, Binary_Ide, Binary_Ifp, Binary_Ipl, Binary_RenderWare, Binary_Scm, Binary_Sdt, Binary_Txd, Binary_Water, Binary_Zone};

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
            ".sdt" => Some(Binary_Sdt::current()),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        let name = source.path.rsplit(['\\', '/']).next().unwrap();
        if name.eq_ignore_ascii_case("handling.cfg") { return (Tag::Int(0), Some(Binary_Handling::factory)); }
        if name.eq_ignore_ascii_case("water.dat") { return (Tag::Int(0), Some(Binary_Water::factory)); }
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
        assert!(RenderWareArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(RenderWareArchive::getArcBinary(&game, ".img").unwrap().is_some());
        assert!(RenderWareArchive::getArcBinary(&game, ".dff").is_err());
        assert!(RenderWareArchive::getArcBinary(&game, ".col").is_err());
        assert!(RenderWareArchive::getArcBinary(&game, ".ifp").is_err());
        assert!(RenderWareArchive::getArcBinary(&game, ".scm").is_err());
        assert!(RenderWareArchive::getArcBinary(&game, ".cfg").is_err());
        assert!(RenderWareArchive::getArcBinary(&game, ".dat").is_err());
        assert!(RenderWareArchive::getArcBinary(&game, ".zon").is_err());
        assert!(RenderWareArchive::getArcBinary(&game, ".sdt").unwrap().is_some());
        assert!(RenderWareArchive::getArcBinary(&game, ".raw").is_err());
        assert!(RenderWareArchive::getArcBinary(&game, ".adf").is_err());
        let factory = |path: &str| RenderWareArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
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
        assert_eq!(factory("map.zon"), Some(Binary_Zone::factory));
        assert_eq!(factory(r"data\info.zon"), Some(Binary_Zone::factory));
        assert_eq!(factory(r"data\navig.zon"), Some(Binary_Zone::factory));
        assert_eq!(factory("EMOTION.adf"), Some(Binary_Adf::factory));
        assert_eq!(factory(r"Audio\KCHAT.adf"), Some(Binary_Adf::factory));
    }
}
