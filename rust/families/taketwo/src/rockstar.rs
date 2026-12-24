// PORT-SOURCE: Families/GameX.TakeTwo/Rockstar.cs
// PORT-SHA: cc79e0fa608e3516
// PORT-STATUS: partial
//
// Ported: constructor, getArcBinary (.pak Binary_Pck, .rpf Binary_Rpf, .xxx Binary_XXX),
// assetFactory (metadata.dat Binary_MetaPng, Unreal EpicArchive::unrealAssetFactory, else Uncore),
// and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening Rockstar fails with "unknown ArchiveType".
// Do not register until an isolated open lists files. UPackage still requires a spec key.

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, fileName, FileSource, Tag};
use gamex_epic::epic::EpicArchive;
use gamex_epic::formats::binary::Binary_Pck;
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::binary_rockstar::Binary_XXX;
use crate::formats::rage::binary_metapng::Binary_MetaPng;
use crate::formats::rage::binary_rpf::Binary_Rpf;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.TakeTwo.RockstarArchive, GameX.TakeTwo", |parent, state| Ok(RockstarArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// RockstarArchive
pub struct RockstarArchive;

impl RockstarArchive {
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
            ".pak" => Some(Binary_Pck::current()),
            ".rpf" => Some(Binary_Rpf::current()),
            ".xxx" => Some(Binary_XXX::current()),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        if fileName(&source.path).eq_ignore_ascii_case("metadata.dat") {
            return (Tag::Int(0), Some(Binary_MetaPng::factory));
        }
        match game.engine.0.as_deref() {
            Some("Unreal") => EpicArchive::unrealAssetFactory(source, game),
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn pakRpfAndXxxSelectReaders() {
        let game = FamilyGame::default();
        assert!(RockstarArchive::getArcBinary(&game, "").unwrap().is_none());
        assert!(RockstarArchive::getArcBinary(&game, ".pak").unwrap().is_some());
        assert!(RockstarArchive::getArcBinary(&game, ".rpf").unwrap().is_some());
        assert!(RockstarArchive::getArcBinary(&game, ".xxx").unwrap().is_some());
        assert!(RockstarArchive::getArcBinary(&game, ".img").is_err());
        let factory = |path: &str, engine: Option<&str>| {
            let mut game = FamilyGame::default();
            game.engine.0 = engine.map(str::to_string);
            RockstarArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1
        };
        assert!(factory("rageunreal/gtavc/metadata.dat", None).is_some());
        assert!(factory("Common/UI/UI_PauseMenu.uasset", Some("Unreal")).is_some());
        assert!(factory("music.ogg", None).is_some());
    }
}
