// PORT-SOURCE: Families/GameX.Embracer/Beamdog/Beamdog.cs
// PORT-SHA: 1ec2b2b3f227d598
// PORT-STATUS: partial
//
// PARTIAL PORT: engine `Unreal` dispatches to Epic, the same switch as Arkane.
// `getArcBinary` returns `Binary_Pck` for that engine. `Binary_Pck` lists an
// UnrealPak v11; a file with no pak magic still fails in `UPackage`. Infinity `.key` / `.bif` is Bioware `Binary_Key`. Aurora `.key` / `.bif`
// is Bioware `Binary_Aurora` in `formats/aurora/binary.rs`. Electron `.asar` is `Binary_Asar`. `.tar` is
// `Binary_Tar` and `.dat` is `Binary_Dat`. Those archive readers stay in `formats/binary.rs`.
// `Binary_Bam`, `Binary_Pvrz`, and `Binary_Mos` are in `formats/infinity/binary.rs`.
// `assetFactory` sends `.bam` to `Binary_Bam`, `.mod` to `Binary_Mod`,
// `.pvrz` to `Binary_Pvrz`, `.mos` to `Binary_Mos`, and
// `.lua` / `.shd` to `Binary_Txt`. `.wav` joins `.ogg` through Uncore's add map.
// Every other extension goes to `UncoreArchive` with no additions.
// Unreal uses `EpicArchive::assetFactory`.
// `ITransformAsset` is not wired: `UnknownTransform` is a stub,
// the same choice as Arkane. C# finds `BeamdogArchive` by name through
// Type.GetType; `register` adds it under the same spec string.

use std::collections::HashMap;
use std::io::{self, Error, ErrorKind};
use std::sync::{Arc, OnceLock};
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_bioware::formats::aurora::binary::Binary_Aurora;
use gamex_bioware::formats::infinity::binary::Binary_Key;
use gamex_bioware::formats::wed::binary::Binary_Wed;
use gamex_epic::epic::EpicArchive;
use gamex_epic::formats::binary::Binary_Pck;
use gamex_uncore::uncore::UncoreArchive;
use gamex_uncore::formats::binary::{Binary_Snd, Binary_Txt};
use crate::beamdog::formats::binary::{Binary_Asar, Binary_Dat, Binary_Mod, Binary_Tar};
use crate::beamdog::formats::infinity::binary::{Binary_Bam, Binary_Mos, Binary_Pvrz};

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Embracer.BeamdogArchive, GameX.Embracer", |parent, state| Ok(BeamdogArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// BeamdogArchive
pub struct BeamdogArchive;

impl BeamdogArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let arcBinary = Self::getArcBinary(&state.game, &extension(&state.path).to_lowercase())?;
        let engine = state.game.engine.0.clone();
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(match engine.as_deref() {
            Some("Unreal") => EpicArchive::assetFactory,
            _ => Self::assetFactory,
        });
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame, extension: &str) -> io::Result<Option<Arc<dyn ArcBinary>>> {
        Ok(match (game.engine.0.as_deref(), extension) {
            (Some("Unreal"), _) => Some(Binary_Pck::current()),
            (Some("Infinity"), ".key" | ".bif") => Some(Binary_Key::current()),
            (Some("Aurora"), ".key" | ".bif") => Some(Binary_Aurora::current()),
            (Some("Electron"), ".asar") => Some(Binary_Asar::current()),
            (_, ".tar") => Some(Binary_Tar::current()),
            (_, ".dat") => Some(Binary_Dat::current()),
            (_, "") => None,
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".bam" => (Tag::Int(0), Some(Binary_Bam::factory)),
            ".mod" => (Tag::Int(0), Some(Binary_Mod::factory)),
            ".pvrz" => (Tag::Int(0), Some(Binary_Pvrz::factory)),
            ".mos" => (Tag::Int(0), Some(Binary_Mos::factory)),
            ".wed" => (Tag::Int(0), Some(Binary_Wed::factory)),
            ".lua" | ".shd" => (Tag::Int(0), Some(Binary_Txt::factory)),
            _ => UncoreArchive::assetFactory(source, game, Some(Self::wavAsOgg())),
        }
    }

    fn wavAsOgg() -> &'static HashMap<String, String> {
        static ADD: OnceLock<HashMap<String, String>> = OnceLock::new();
        ADD.get_or_init(|| HashMap::from([(".wav".into(), ".ogg".into())]))
    }

    // #endregion
}

#[cfg(test)]
mod tests {
    use super::*;
    use gamex::binary::getResult;
    use openx_vfx::vfx::{DirectoryFileSystem, VfsRead};
    use std::io::Cursor;

    fn game(id: &str, engine: Option<&str>) -> Arc<FamilyGame> {
        Arc::new(FamilyGame { id: id.into(), engine: (engine.map(|s| s.to_string()), Some("5".into())), ..Default::default() })
    }

    fn open(id: &str, engine: Option<&str>, path: &str) -> (Arc<FamilyGame>, Arc<BinaryArchive>) {
        let game = game(id, engine);
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), game.clone(), None, Some(path), Tag::None);
        (game.clone(), BeamdogArchive::new(None, state).unwrap())
    }

    #[test]
    fn unrealUsesThePakReaderAndAKeyDoesNot() {
        let (_game, arc) = open("M", Some("Unreal"), "pakchunk0-Windows.pak");
        let binary = arc.arcBinary.clone().unwrap();
        let mut cursor = Cursor::new(vec![0u8; 16]);
        let err = getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("UPackage"), "{err}");

        let (bg, keyArc) = open("BG:EE", Some("Infinity"), "chitin.key");
        let binary = keyArc.arcBinary.clone().unwrap();
        let mut cursor = Cursor::new(vec![0u8; 16]);
        let err = getResult(binary.read(&keyArc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(!err.to_string().contains("UPackage"), "{err}");
        let bam = FileSource { path: "a.bam".into(), ..Default::default() };
        let bamFactory: Option<AssetFactory> = Some(Binary_Bam::factory);
        let got = (keyArc.base.assetFactoryFunc.unwrap())(&bam, &bg).1.map(|f| f as usize);
        assert_eq!(got, bamFactory.map(|f| f as usize));
        let modFile = FileSource { path: "a.mod".into(), ..Default::default() };
        let modFactory: Option<AssetFactory> = Some(Binary_Mod::factory);
        let got = (keyArc.base.assetFactoryFunc.unwrap())(&modFile, &bg).1.map(|f| f as usize);
        assert_eq!(got, modFactory.map(|f| f as usize));
        let lua = FileSource { path: "boss.lua".into(), ..Default::default() };
        let txtFactory: Option<AssetFactory> = Some(Binary_Txt::factory);
        let got = (keyArc.base.assetFactoryFunc.unwrap())(&lua, &bg).1.map(|f| f as usize);
        assert_eq!(got, txtFactory.map(|f| f as usize));
        let pvrz = FileSource { path: "a.pvrz".into(), ..Default::default() };
        let pvrzFactory: Option<AssetFactory> = Some(Binary_Pvrz::factory);
        let got = (keyArc.base.assetFactoryFunc.unwrap())(&pvrz, &bg).1.map(|f| f as usize);
        assert_eq!(got, pvrzFactory.map(|f| f as usize));
        let mos = FileSource { path: "a.mos".into(), ..Default::default() };
        let mosFactory: Option<AssetFactory> = Some(Binary_Mos::factory);
        let got = (keyArc.base.assetFactoryFunc.unwrap())(&mos, &bg).1.map(|f| f as usize);
        assert_eq!(got, mosFactory.map(|f| f as usize));
        let wav = FileSource { path: "a.wav".into(), ..Default::default() };
        let sndFactory: Option<AssetFactory> = Some(Binary_Snd::factory);
        let got = (keyArc.base.assetFactoryFunc.unwrap())(&wav, &bg).1.map(|f| f as usize);
        assert_eq!(got, sndFactory.map(|f| f as usize));
        let ogg = FileSource { path: "a.ogg".into(), ..Default::default() };
        let got = (keyArc.base.assetFactoryFunc.unwrap())(&ogg, &bg).1.map(|f| f as usize);
        assert_eq!(got, sndFactory.map(|f| f as usize));

        let (myth, pakArc) = open("M", Some("Unreal"), "a.pak");
        let got = (pakArc.base.assetFactoryFunc.unwrap())(&bam, &myth).1.map(|f| f as usize);
        assert_ne!(got, bamFactory.map(|f| f as usize));

        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), game("bad", None), None, Some("a.xx"), Tag::None);
        let err = BeamdogArchive::new(None, state).err().unwrap();
        assert!(err.to_string().contains("ArgumentOutOfRangeException"), "{err}");

        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), game("AA", Some("Electron")), None, Some("live.asar"), Tag::None);
        let arc = BeamdogArchive::new(None, state).unwrap();
        let mut cursor = Cursor::new(vec![0u8; 8]);
        let err = getResult(arc.arcBinary.clone().unwrap().read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("00000000"), "{err}");

        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), game("MDK2:HD", None), None, Some("mdk2.tar"), Tag::None);
        let arc = BeamdogArchive::new(None, state).unwrap();
        let mut cursor = Cursor::new(vec![0u8; 16]);
        let err = getResult(arc.arcBinary.clone().unwrap().read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("no sample"), "{err}");

        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), game("old", None), None, Some("a.gob"), Tag::None);
        let err = BeamdogArchive::new(None, state).err().unwrap();
        assert!(err.to_string().contains("ArgumentOutOfRangeException"), "{err}");
    }

    #[test]
    fn emptyExtensionOpensAndUnrealStillUsesPak() {
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), game("BG:EE", Some("Infinity")), None, Some("folder"), Tag::None);
        let arc = BeamdogArchive::new(None, state).unwrap();
        assert!(arc.arcBinary.is_none());

        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), game("old", None), None, Some(""), Tag::None);
        let arc = BeamdogArchive::new(None, state).unwrap();
        assert!(arc.arcBinary.is_none());

        let (_game, arc) = open("M", Some("Unreal"), "");
        let binary = arc.arcBinary.clone().unwrap();
        let mut cursor = Cursor::new(vec![0u8; 16]);
        let err = getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("UPackage"), "{err}");
    }

    #[test]
    fn retailNwnRetailKeyListsTheOverride() {
        let path = r"G:\SteamLibrary\steamapps\common\Neverwinter Nights\data\nwn_retail.key";
        if !std::path::Path::new(path).is_file() { return; }
        let game = game("NWN:EE", Some("Aurora"));
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), game, None, Some(path), Tag::None);
        let arc = BeamdogArchive::new(None, state).unwrap();
        let mut file = std::fs::File::open(path).unwrap();
        getResult(arc.arcBinary.clone().unwrap().read(&arc, Some(&mut file as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files.read().unwrap().clone().unwrap_or_default();
        assert_eq!(files.len(), 93);
        let ammo = files.iter().find(|f| f.path.replace('\\', "/").ends_with("ammunitiontypes.2da")).unwrap();
        assert_eq!(ammo.fileSize, 3842);
    }
}
