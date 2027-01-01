// PORT-SOURCE: Families/GameX.Embracer/Warhorse/Warhorse.cs
// PORT-SHA: 456360d59d367e9e
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary, assetFactory, and register().
// CryEngine `.pak` is Crytek `Binary_Cry3`. An empty extension is a directory.
// Any other extension throws. CryEngine files use `CrytekArchive::assetFactory`
// (`.xml` is `Binary_CryXml`, `.cgf` / `.cga` / `.chr` / `.skin` / `.anim` are
// `Binary_CryFile`). Every other game uses `UncoreArchive` with no additions.
// `Binary_Cry3` lists a Cry3 pak from ZipArchiveX. A short stream still fails there.
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening Warhorse fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_crytek::crytek::CrytekArchive;
use gamex_crytek::formats::binary::Binary_Cry3;
use gamex_uncore::uncore::UncoreArchive;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Embracer.WarhorseArchive, GameX.Embracer", |parent, state| Ok(WarhorseArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// WarhorseArchive
pub struct WarhorseArchive;

impl WarhorseArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let extension = extension(&state.path).to_lowercase();
        let engine = state.game.engine.0.clone();
        let arcBinary = Self::getArcBinary(&state.game, &extension)?;
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(match engine.as_deref() {
            Some("CryEngine") => CrytekArchive::assetFactory,
            _ => Self::assetFactory,
        });
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame, extension: &str) -> io::Result<Option<Arc<dyn ArcBinary>>> {
        Ok(match (game.engine.0.as_deref(), extension) {
            (Some("CryEngine"), ".pak") => Some(Binary_Cry3::current()),
            (_, "") => None,
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        UncoreArchive::assetFactory(source, game, None)
    }

    // #endregion
}

#[cfg(test)]
mod tests {
    use super::*;
    use gamex::binary::getResult;
    use gamex_crytek::formats::binary::{Binary_CryFile, Binary_CryXml};
    use openx_vfx::vfx::{DirectoryFileSystem, VfsRead};
    use std::io::Cursor;

    fn game(id: &str, engine: Option<&str>) -> Arc<FamilyGame> {
        Arc::new(FamilyGame { id: id.into(), engine: (engine.map(|s| s.to_string()), None), ..Default::default() })
    }

    fn open(id: &str, engine: Option<&str>, path: &str) -> io::Result<Arc<BinaryArchive>> {
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), game(id, engine), None, Some(path), Tag::None);
        WarhorseArchive::new(None, state)
    }

    #[test]
    fn cryPakUsesCry3AndAnEmptyPathDoesNot() {
        let arc = open("KC:D", Some("CryEngine"), "Data/Tables.pak").unwrap();
        let binary = arc.arcBinary.clone().unwrap();
        assert!(Arc::ptr_eq(&binary, &Binary_Cry3::current()));
        let mut cursor = Cursor::new(vec![0u8; 16]);
        let err = getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("ZipArchiveX"), "{err}");
        let cgf = FileSource { path: "a.cgf".into(), ..Default::default() };
        let cryFile: Option<AssetFactory> = Some(Binary_CryFile::factory);
        let got = (arc.base.assetFactoryFunc.unwrap())(&cgf, &arc.base.game).1.map(|f| f as usize);
        assert_eq!(got, cryFile.map(|f| f as usize));
        let xml = FileSource { path: "Libs/UI/HUD.xml".into(), ..Default::default() };
        let cryXml: Option<AssetFactory> = Some(Binary_CryXml::factory);
        let got = (arc.base.assetFactoryFunc.unwrap())(&xml, &arc.base.game).1.map(|f| f as usize);
        assert_eq!(got, cryXml.map(|f| f as usize));

        let dir = open("KC:U", None, "Data").unwrap();
        assert!(dir.arcBinary.is_none());
        let got = (dir.base.assetFactoryFunc.unwrap())(&cgf, &dir.base.game).1.map(|f| f as usize);
        assert_ne!(got, cryFile.map(|f| f as usize));

        let err = open("KC:D", Some("CryEngine"), "a.dat").err().unwrap();
        assert!(err.to_string().contains("ArgumentOutOfRangeException"), "{err}");
        let err = open("KC:U", None, "a.pak").err().unwrap();
        assert!(err.to_string().contains("ArgumentOutOfRangeException"), "{err}");
    }
}
