// PORT-SOURCE: Families/GameX.Frictional/Frictional.cs
// PORT-SHA: da52f7ee683f213d
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (an empty extension is a directory; Binary_Hpl
// is not selected), assetFactory (.hpm* and the checked text extensions are
// Binary_Txt, .msh is Binary_Msh, .anm is Binary_Anm, .map_cache is
// Binary_MapCache, .fsb is Uncore Binary_Fsb, then Uncore, which owns .ogg),
// and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening Frictional fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::formats::binary::{Binary_Fsb, Binary_Txt};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::hpl::binary::{Binary_Anm, Binary_MapCache, Binary_Msh};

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
            ".msh" => (Tag::Int(0), Some(Binary_Msh::factory)),
            ".anm" => (Tag::Int(0), Some(Binary_Anm::factory)),
            ".fsb" => (Tag::Int(0), Some(Binary_Fsb::factory)),
            ".map_cache" => (Tag::Int(0), Some(Binary_MapCache::factory)),
            ".beam" | ".bnt" | ".cg" | ".collcach" | ".comment" | ".dae" | ".dae_anim" | ".dat" | ".def" | ".ent" | ".flash" | ".fnt" | ".glsl" | ".gui" | ".ho" | ".hpc" | ".hpe" | ".hps" | ".hpsl" | ".hud" | ".json" | ".lang" | ".lnt" | ".map" | ".mat" | ".nodes" | ".obj" | ".ps" | ".rope" | ".skin" | ".snt" | ".snv" | ".sps" | ".voice" => (Tag::Int(0), Some(Binary_Txt::factory)),
            _ => UncoreArchive::assetFactory(source, game, None),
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
        assert_eq!(factory("core/models/core_12_12_sphere.msh").map(|f| f as *const () as usize), Some(Binary_Msh::factory as *const () as usize));
        assert_eq!(factory("entities/character/agrippa/animations/hanging.anm").map(|f| f as *const () as usize), Some(Binary_Anm::factory as *const () as usize));
        assert_eq!(factory("main_menu/main/menu_bg.map_cache").map(|f| f as *const () as usize), Some(Binary_MapCache::factory as *const () as usize));
        assert_eq!(factory("music/00_00/00_introsequence_stream.fsb").map(|f| f as *const () as usize), Some(Binary_Fsb::factory as *const () as usize));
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

    fn archive(family: &gamex::family::Family, id: &str) -> Arc<gamex::binary::BinaryArchive> {
        assert!(family.games[id].found.is_some(), "{id} is installed");
        let arc = family.getArchive(&format!("game:/#{id}"), true).unwrap().unwrap();
        arc.downcastBinaryArchive().expect("a directory archive")
    }

    fn group(bin: &gamex::binary::BinaryArchive, tail: &str) -> (String, Vec<String>) {
        let files = bin.files().unwrap();
        let path = files.iter().find(|s| s.path.replace('\\', "/").ends_with(tail)).unwrap_or_else(|| panic!("{tail}")).path.clone();
        let tag = getResult(bin.getAsset(&Tag::Str(path), &Tag::None, true)).unwrap();
        let Tag::Info(info) = tag else { panic!("{tail} {tag:?}") };
        let nodes = info.getInfoNodes(None, None, &Tag::None);
        let name = nodes[0].name.clone().unwrap_or_default();
        let items = nodes[0].items.iter().filter_map(|n| n.name.clone()).collect();
        (name, items)
    }

    #[test]
    fn headerRejectsABadMagic() {
        use std::io::Cursor;
        let mut r = Cursor::new(vec![0u8; 16]);
        assert!(Binary_Msh::new(&mut r).is_err());
        r.set_position(0);
        assert!(Binary_Anm::new(&mut r).is_err());
        r.set_position(0);
        assert!(Binary_MapCache::new(&mut r).is_err());
    }

    #[test]
    fn installedFilesDecodeTheirHeaders() {
        register();
        let family = getFamily("Frictional", true).unwrap().unwrap();
        for id in ["P:O", "P:BP"] {
            let bin = archive(&family, id);
            let files = bin.files().unwrap();
            assert!(files.iter().all(|s| {
                let p = s.path.replace('\\', "/");
                !p.ends_with(".msh") && !p.ends_with(".anm") && !p.ends_with(".map_cache") && !p.ends_with(".fsb")
            }), "{id} is HPL1");
        }
        let tdd = archive(&family, "A:TDD");
        let (mesh, sphere) = group(&tdd, "core/models/core_12_12_sphere.msh");
        assert_eq!(mesh, "Mesh");
        assert_eq!(sphere, vec!["Version: 7", "Submeshes: 1", "Vertices: 552", "Indices: 792", "Bones: 0", "Nodes: 1", "Animations: 0", "Frames: 0"]);
        let (mesh, agrippa) = group(&tdd, "entities/character/agrippa/agrippa.msh");
        assert_eq!(mesh, "Mesh");
        assert_eq!(agrippa[0], "Version: 7");
        assert_eq!(agrippa[1], "Submeshes: 2");
        assert_eq!(agrippa[2], "Vertices: 12784");
        assert_eq!(agrippa[3], "Indices: 19710");
        assert_eq!(agrippa[4], "Bones: 44");
        assert_eq!(agrippa[5], "Nodes: 0");
        let (anim, hanging) = group(&tdd, "entities/character/agrippa/animations/hanging.anm");
        assert_eq!(anim, "Animation");
        assert_eq!(hanging, vec!["Version: 7", "Tracks: 44", "Frames: 344", "BoundingBoxes: 0"]);
        let (map, menu) = group(&tdd, "main_menu/main/menu_bg.map_cache");
        assert_eq!(map, "MapCache");
        assert_eq!(menu, vec!["Version: 10", "MeshBodies: 5", "ShapeBodies: 0", "MeshEntities: 26"]);
        let soma = archive(&family, "SOMA");
        let (mesh, sphere) = group(&soma, "core/models/core_12_12_sphere.msh");
        assert_eq!(mesh, "Mesh");
        assert_eq!(sphere[0], "Version: 8");
        assert_eq!(sphere[1], "Submeshes: 1");
        assert_eq!(sphere[2], "Vertices: 552");
        assert_eq!(sphere[3], "Indices: 792");
        assert_eq!(sphere[4], "Bones: 0");
        assert_eq!(sphere[5], "Nodes: 1");
        let (anim, eat) = group(&soma, "entities/character/deepsea_diver/deepsea_diver_monster/animations/eats_player.anm");
        assert_eq!(anim, "Animation");
        assert_eq!(eat, vec!["Version: 10", "Tracks: 160", "Frames: 7677", "BoundingBoxes: 15"]);
        let (map, intro) = group(&soma, "maps/chapter00/00_00_intro/00_00_intro.map_cache");
        assert_eq!(map, "MapCache");
        assert_eq!(intro, vec![
            "Version: 20", "MeshBodies: 1", "ShapeBodies: 0", "MeshEntities: 1",
            "Materials: 1", "VertexBuffers: 1", "Extra: 1",
        ]);
        let fsb = soma.files().unwrap().iter().find(|s| s.path.replace('\\', "/").ends_with("music/00_00/00_introsequence_stream.fsb")).expect("fsb").path.clone();
        let mut stream = getResult(soma.getData(&Tag::Str(fsb.clone()), &Tag::None, true)).unwrap().unwrap();
        let mut magic = [0u8; 4];
        stream.read_exact(&mut magic).unwrap();
        assert_eq!(&magic, b"FSB5");
        let tag = getResult(soma.getAsset(&Tag::Str(fsb), &Tag::None, true)).unwrap();
        let Tag::Info(info) = tag else { panic!("{tag:?}") };
        let nodes = info.getInfoNodes(None, None, &Tag::None);
        let Tag::MetaContent(content) = &nodes[0].tag else { panic!("{:?}", nodes[0].tag) };
        assert_eq!(content.value, Tag::Str("FSB B_Audio".into()));
        let rebirth = archive(&family, "A:R");
        let (mesh, sphere) = group(&rebirth, "core/models/core_12_12_sphere.msh");
        assert_eq!(mesh, "Mesh");
        assert_eq!(sphere[0], "Version: 8");
        assert_eq!(sphere[1], "Submeshes: 1");
        assert_eq!(sphere[2], "Vertices: 552");
        assert_eq!(sphere[3], "Indices: 792");
        let (anim, ballista) = group(&rebirth, "entities/arabic_fort/special/02_04_ballista_trap/animation/ballista_trap_fire.anm");
        assert_eq!(anim, "Animation");
        assert_eq!(ballista, vec!["Version: 10", "Tracks: 15", "Frames: 143", "BoundingBoxes: 0"]);
        let (map, intro) = group(&rebirth, "maps/chapter_01/01_00_intro/01_00_intro.map_cache");
        assert_eq!(map, "MapCache");
        assert_eq!(intro, vec![
            "Version: 24", "MeshBodies: 6", "ShapeBodies: 0", "MeshEntities: 12",
            "Materials: 7", "VertexBuffers: 1", "Extra: 12",
        ]);
        let creatures = rebirth.files().unwrap().iter().find(|s| s.path.replace('\\', "/").ends_with("sounds/creatures/creatures.fsb")).expect("fsb").path.clone();
        let mut stream = getResult(rebirth.getData(&Tag::Str(creatures), &Tag::None, true)).unwrap().unwrap();
        let mut magic = [0u8; 4];
        stream.read_exact(&mut magic).unwrap();
        assert_eq!(&magic, b"FSB5");
    }
}
