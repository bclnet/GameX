// PORT-SOURCE: Families/GameX.Embracer/Crystal.cs
// PORT-SHA: b53dccb3560fc2f8
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (empty, .pak is Binary_Zip, Unreal .pak is Binary_Pck,
// .car is Binary_Iso, .pkg is Binary_Pkg, Cdc .tiger is Binary_Tiger, Cdc .000 and .dat are Binary_Bigfile,
// .dat outside Cdc is Binary_SrDat, .big is Binary_Goe, .rkv is Binary_Rkv),
// assetFactory (.cnf, .nfo, .json, .hlsl, .toc, .rtf, .erg, .react, and .fnt are Binary_Txt, .jam is Binary_Jam,
// .sag is Binary_Sag, .tfb is Binary_Tfb, .srm is Binary_Srm, LoK:BO2 .raw is Binary_War and .san is Binary_San,
// .ogg goes to Uncore, TR:L, TR:A, TR:U, LC:GoL, and LC:ToO hash names are Binary_Drm), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as ID.
// The Explorer must call register(), or opening Crystal fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, fileName, FileSource, Tag};
use gamex_epic::formats::binary::Binary_Pck;
use gamex_uncore::formats::binary::{Binary_Iso, Binary_Txt, Binary_Zip};
use gamex_uncore::uncore::UncoreArchive;
use crate::crystal::formats::binary::{Binary_Goe, Binary_Jam, Binary_Pkg, Binary_Rkv, Binary_Sag, Binary_San, Binary_SrDat, Binary_Srm, Binary_Tfb, Binary_War};
use crate::crystal::formats::cdc::binary::{Binary_Bigfile, Binary_Drm, Binary_Tiger};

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
            (_, ".dat") => Some(Binary_SrDat::current()),
            (_, ".big") => Some(Binary_Goe::current()),
            (_, ".rkv") => Some(Binary_Rkv::current()),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        let extension = extension(&source.path).to_lowercase();
        if game.id == "LoK:BO2" && extension == ".raw" { return (Tag::Int(0), Some(Binary_War::factory)); }
        if game.id == "LoK:BO2" && extension == ".san" { return (Tag::Int(0), Some(Binary_San::factory)); }
        if (game.id == "TR:L" || game.id == "TR:A" || game.id == "TR:U" || game.id == "LC:GoL" || game.id == "LC:ToO") && Self::cdcHash(&source.path) { return (Tag::Int(0), Some(Binary_Drm::factory)); }
        match extension.as_str() {
            ".cnf" | ".nfo" | ".json" | ".hlsl" | ".toc" | ".rtf" | ".erg" | ".react" | ".fnt" => (Tag::Int(0), Some(Binary_Txt::factory)),
            ".jam" => (Tag::Int(0), Some(Binary_Jam::factory)),
            ".sag" => (Tag::Int(0), Some(Binary_Sag::factory)),
            ".tfb" => (Tag::Int(0), Some(Binary_Tfb::factory)),
            ".srm" => (Tag::Int(0), Some(Binary_Srm::factory)),
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    fn cdcHash(path: &str) -> bool {
        let mut name = fileName(path);
        if let Some(tilde) = name.find('~') {
            if tilde + 1 >= name.len() || !name[tilde + 1..].bytes().all(|c| c.is_ascii_digit()) { return false; }
            name.truncate(tilde);
        }
        let bytes = name.as_bytes();
        if bytes.len() != 17 || bytes[8] != b'.' { return false; }
        bytes.iter().enumerate().all(|(i, &c)| i == 8 || c.is_ascii_digit() || (b'A'..=b'F').contains(&c) || (b'a'..=b'f').contains(&c))
    }

    // #endregion
}
