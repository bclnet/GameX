// PORT-SOURCE: Families/GameX.Frictional/Frictional.cs
// PORT-SHA: c54a570ff60f5a97
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (an empty extension is a directory),
// assetFactory (.hpm* and the checked text extensions are Binary_Txt, .ogg is
// Binary_Snd, then Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening Frictional fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::formats::binary::{Binary_Snd, Binary_Txt};
use gamex_uncore::uncore::UncoreArchive;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Frictional.FrictionalArchive, GameX.Frictional", |parent, state| Ok(FrictionalArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// FrictionalArchive
pub struct FrictionalArchive;

impl FrictionalArchive {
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
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        let ext = extension(&source.path).to_lowercase();
        if ext.starts_with(".hpm") { return (Tag::Int(0), Some(Binary_Txt::factory)); }
        match ext.as_str() {
            ".ogg" => (Tag::Int(0), Some(Binary_Snd::factory)),
            ".beam" | ".bnt" | ".cg" | ".collcach" | ".comment" | ".dae" | ".dae_anim" | ".dat" | ".def" | ".ent" | ".flash" | ".fnt" | ".glsl" | ".gui" | ".ho" | ".hpc" | ".hpe" | ".hps" | ".hpsl" | ".hud" | ".json" | ".lang" | ".lnt" | ".map" | ".mat" | ".nodes" | ".obj" | ".ps" | ".rope" | ".skin" | ".snt" | ".snv" | ".sps" | ".voice" => (Tag::Int(0), Some(Binary_Txt::factory)),
            _ => UncoreArchive::assetFactory(source, game),
        }
    }

    // #endregion
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::io::Read;
    use gamex::binary::{getResult, Archive};
    use gamex::family::{getFamily, FamilyGame, SearchBy};
    use gamex::meta::{FileSource, Tag};

    #[test]
    fn textAndSoundRouteAndAMeshDoesNot() {
        let game = FamilyGame::default();
        let factory = |path: &str| FrictionalArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("billboards/boat_window_halo.mat").is_some());
        assert!(factory("maps/chapter00/00_00_intro.hpm_Area").is_some());
        assert!(factory("music/music_theme.ogg").is_some());
        assert!(factory("core/models/core_12_12_sphere.msh").is_none());
        assert!(FrictionalArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(FrictionalArchive::getArcBinary(&game, ".pak").is_err());
    }

    #[test]
    fn overtureListsTheRedistTree() {
        register();
        let family = getFamily("Frictional", true).unwrap().unwrap();
        let game = &family.games["P:O"];
        assert_eq!(game.engine.0.as_deref(), Some("HPL1"));
        assert_eq!(game.searchBy, SearchBy::AllDir);
        assert_eq!(family.games["A:TDD"].engine.0.as_deref(), Some("HPL2"));
        assert_eq!(family.games["SOMA"].engine.0.as_deref(), Some("HPL3"));
        assert!(family.samples["P:R"].is_empty());
        assert!(family.samples["A:J"].is_empty());
        assert!(family.samples["A:AMFP"].is_empty());
        let first = family.games["P:O"].getSample("0").unwrap().unwrap();
        assert_eq!(first.paths.as_ref().unwrap()[0], "core/textures/core_spot_negative_reject.tga");
        let soma = family.games["SOMA"].getSample("0").unwrap().unwrap();
        assert_eq!(soma.paths.as_ref().unwrap()[0], "billboards/halo_anamorphic.dds");
        assert!(game.found.is_some(), "Penumbra Overture is installed");
        let arc = family.getArchive("game:/#P:O", true).unwrap().unwrap();
        let bin = arc.downcastBinaryArchive().expect("a directory archive");
        let files = bin.files().unwrap();
        assert!(files.len() > 4000, "{}", files.len());
        let path = files.iter().find(|s| s.path.replace('\\', "/").ends_with("billboards/boat_window_halo.mat")).expect("mat").path.clone();
        let mut stream = getResult(bin.getData(&Tag::Str(path), &Tag::None, true)).unwrap().unwrap();
        let mut data = Vec::new();
        stream.read_to_end(&mut data).unwrap();
        assert!(data.starts_with(b"<"), "{:?}", &data[..data.len().min(16)]);
    }

    #[test]
    fn installedGamesListAKnownFile() {
        register();
        let family = getFamily("Frictional", true).unwrap().unwrap();
        let checks = [
            ("P:BP", "billboards/blue_lightray.mat", 8000usize),
            ("A:TDD", "billboards/bb_lightblue_lightray.mat", 10000),
            ("SOMA", "billboards/halo_anamorphic.mat", 30000),
            ("A:R", "billboards/halo/blur_test.mat", 30000),
        ];
        for (id, tail, least) in checks {
            let game = &family.games[id];
            assert!(game.found.is_some(), "{id} is installed");
            let arc = family.getArchive(&format!("game:/#{id}"), true).unwrap().unwrap();
            let bin = arc.downcastBinaryArchive().expect("a directory archive");
            let files = bin.files().unwrap();
            assert!(files.len() > least, "{id} {}", files.len());
            assert!(files.iter().any(|s| s.path.replace('\\', "/").ends_with(tail)), "{id} {tail}");
        }
    }
}
