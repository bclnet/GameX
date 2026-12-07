// PORT-SOURCE: Families/GameX.ZeniMax/Games/Q/Database.cs
// PORT-SHA: 7966c2cb76ff85ae
// PORT-STATUS: done
//
// `Loaded` waits on both lumps. `Binary_Lmp` keeps them process-wide, and a
// picture reads through that palette and colormap.

use std::io::{self, Error, ErrorKind};
use std::sync::{Arc, Mutex};

use gamex::binary::{getResult, Archive};
use gamex::family::FamilyGame;
use gamex::meta::Tag;

static ARCHIVE: Mutex<Option<Arc<dyn Archive>>> = Mutex::new(None);

/// C# `Database`.
pub struct Database;

impl Database {
    pub fn archive() -> Option<Arc<dyn Archive>> { ARCHIVE.lock().unwrap().clone() }
}

/// C# `Database.Loaded`.
pub fn loaded(game: &FamilyGame) -> io::Result<()> {
    let Some(arc) = game.family().getArchive("game:/#Q", true)? else {
        return Err(Error::new(ErrorKind::NotFound, "game:/#Q"));
    };
    let palette = Tag::Str("PAK0.PAK:gfx/palette.lmp".to_string());
    let colormap = Tag::Str("PAK0.PAK:gfx/colormap.lmp".to_string());
    let none = Tag::None;
    getResult(arc.getAsset(&palette, &none, true))?;
    getResult(arc.getAsset(&colormap, &none, true))?;
    *ARCHIVE.lock().unwrap() = Some(arc);
    Ok(())
}
