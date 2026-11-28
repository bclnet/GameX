// PORT-SOURCE: Families/GameX.Epic/Formats/Core/UPackage.cs
// PORT-SHA: 3b2979678d3e292c
// PORT-STATUS: todo (184 live LOC in C#)
//
// CreateLoader tries an encrypted UnrealPak when Game.Key is set.
// The rest of this file is not ported.
// PORT-SHA stays the pre-port hash. PORT_MAP stays todo.

use std::io::{Error, ErrorKind, Seek, SeekFrom};
use gamex::family::FamilyGame;
use openx_vfx::vfx::VfsRead;
use super::u_package_r::{tryReadPak, FObjectExport};

pub struct UPackage;

impl UPackage {
    /// A key means this may be an encrypted UnrealPak. tryReadPak returns the exports.
    pub fn createLoader(r: &mut dyn VfsRead, game: &FamilyGame) -> std::io::Result<Vec<FObjectExport>> {
        if game.key.asBytes().is_some() {
            if let Some(exports) = tryReadPak(game, r)? { return Ok(exports); }
            r.seek(SeekFrom::Start(0))?;
        }
        Err(Error::new(ErrorKind::Unsupported, "UPackage isn't ported"))
    }
}
