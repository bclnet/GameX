// PORT-SOURCE: Families/GameX.EA/Origin.cs
// PORT-SHA: f260d926a7c8da93
// PORT-STATUS: partial
//
// Ported: U8Game and U9Game ToString, OriginArchive constructor, getArcBinary,
// assetFactory, and register() under GameX.EA.OriginArchive, GameX.EA.
// UOGame is not ported. The UO arm stays partial: Binary_UO is not in the Rust
// tree, so getArcBinary for UO returns an error and assetFactory returns (0, None).
// ITransformAsset is not wired: UnknownTransform stays unwired.
// The Explorer must call register(), or opening Origin fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{newArchive, ArcBinary, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{FileSource, Tag};
use crate::origin::formats::u8::binary::Binary_U8;
use crate::origin::formats::u9::binary::Binary_U9;

pub fn register() {
    registerType::<ArchiveFactory>("GameX.EA.OriginArchive, GameX.EA", |parent, state| Ok(OriginArchive::new(parent, state)? as Arc<dyn Archive>));
}

/// U8Game
pub struct U8Game;

impl U8Game {
    pub fn toString() -> &'static str { "U8" }
}

/// U9Game
pub struct U9Game;

impl U9Game {
    pub fn toString() -> &'static str { "U9" }
}

/// OriginArchive
pub struct OriginArchive;

impl OriginArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> io::Result<Arc<BinaryArchive>> {
        let arcBinary = Self::getArcBinary(&state.game)?;
        let mut s = BinaryArchive::new(parent, state, arcBinary);
        s.base.assetFactoryFunc = Some(Self::assetFactory);
        Ok(newArchive(s))
    }

    // #region Factories

    fn getArcBinary(game: &FamilyGame) -> io::Result<Option<Arc<dyn ArcBinary>>> {
        Ok(match game.id.as_str() {
            "U8" => Some(Binary_U8::current()),
            "UO" => return Err(Error::new(ErrorKind::Unsupported, "Binary_UO is not ported")),
            "U9" => Some(Binary_U9::current()),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    pub fn assetFactory(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        match game.id.as_str() {
            "U8" => Binary_U8::assetFactory(source, game),
            "UO" => (Tag::Int(0), None),
            "U9" => Binary_U9::assetFactory(source, game),
            _ => (Tag::Int(0), None),
        }
    }

    // #endregion
}
