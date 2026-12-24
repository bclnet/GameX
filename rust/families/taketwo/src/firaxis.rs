// PORT-SOURCE: Families/GameX.TakeTwo/Firaxis.cs
// PORT-SHA: ecd9666c5e60c613
// PORT-STATUS: partial
//
// Ported: constructor (Binary_Hpl), assetFactory (Uncore), and register().
// ITransformAsset is not wired: UnknownTransform is a stub, the same choice as Crystal.
// The Explorer must call register(), or opening Firaxis fails with "unknown ArchiveType".
// Do not register until an isolated open lists files. Binary_Hpl stores an empty file list.
// Python has no FiraxisArchive twin.

use std::io;
use std::sync::Arc;
use gamex::binary::{newArchive, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::formats::binary_firaxis::Binary_Hpl;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.TakeTwo.FiraxisArchive, GameX.TakeTwo", |parent, state| Ok(FiraxisArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// FiraxisArchive
pub struct FiraxisArchive;

impl FiraxisArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let mut s = BinaryArchive::new(parent, state, Some(Binary_Hpl::current()));
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    // #region Factories

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn assetFactoryUsesUncore() {
        let game = FamilyGame::default();
        let factory = |path: &str| FiraxisArchive::assetFactory(&FileSource { path: path.into(), ..Default::default() }, &game).1;
        assert!(factory("music.ogg").is_some());
        let _ = Binary_Hpl::current();
    }
}
