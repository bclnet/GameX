// PORT-SOURCE: Families/GameX.EA/Mythic.cs
// PORT-SHA: 10efb04bc670401d
// PORT-STATUS: partial
//
// Ported: MythicArchive constructor, getArcBinary, assetFactory, and register()
// under GameX.EA.MythicArchive, GameX.EA.
// Empty extension is a directory. .mpk and .npk are Binary_Mpk. .myp is the
// Hero Binary_Myp. Anything else throws ArgumentOutOfRangeException.
// .nif uses a Binary_Nif stub that throws, matching Bethesda: Gamebryo's Nif
// is not ported. .crf is Binary_Crf. Other extensions go to Uncore.
// ITransformAsset stays unwired: UnknownTransform is a stub.
// The Explorer must call register(), or opening Mythic fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState, FileOption, Stream, Task};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use gamex_uncore::uncore::UncoreArchive;
use crate::bioware::formats::hero::binary::Binary_Myp;
use crate::mythic::formats::binary::{Binary_Crf, Binary_Mpk};

pub fn register() {
    registerType::<ArchiveFactory>("GameX.EA.MythicArchive, GameX.EA", |parent, state| Ok(MythicArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// MythicArchive
pub struct MythicArchive;

impl MythicArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let arcBinary = Self::getArcBinary(&state.game, &extension(&state.path).to_lowercase())?;
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(_game: &FamilyGame, extension: &str) -> io::Result<Option<Arc<dyn ArcBinary>>> {
        Ok(match extension {
            "" => None,
            ".mpk" | ".npk" => Some(Binary_Mpk::current()),
            ".myp" => Some(Binary_Myp::current()),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match extension(&source.path).to_lowercase().as_str() {
            ".nif" => (Tag::Int(FileOption::StreamObject.bits() as i64), Some(Binary_Nif::factory)),
            ".crf" => (Tag::Int(FileOption::StreamObject.bits() as i64), Some(Binary_Crf::factory)),
            _ => UncoreArchive::assetFactory(source, game, None),
        }
    }

    // #endregion

    // #region Transforms

    // ITransformAsset stays unwired.

    // #endregion
}

/// C# `GameX.Gamebase.Formats.Gamebryo.Binary_Nif`. The Gamebryo reader is not ported.
struct Binary_Nif;
impl Binary_Nif {
    fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "Binary_Nif isn't ported")) })
    }
}
