// PORT-SOURCE: Families/GameX.EA/DICE/Formats/Frostbite/Binary.cs
// PORT-SHA: 23a073f9b98389d1
// PORT-STATUS: done
//
// Frostbite .toc and .sb. A recognized header throws NotSupportedException.
// The file list is not read. .cas has no shared magic and is not selected.

use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;

// #region Binary_DICE

pub struct Binary_DICE;

impl Binary_DICE {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_DICE));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_DICE {
    fn read<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_DICE: unknown magic"))?;
            let len = streamLen(r)?;
            if len < 4 { return Err(Error::new(ErrorKind::InvalidData, "Binary_DICE: unknown magic")); }
            let n = std::cmp::min(len, 24) as usize;
            let head = readAt(r, 0, n)?;
            if toc(&head) || sb(&head) { return Err(Error::new(ErrorKind::Unsupported, "Binary_DICE")); }
            let magic = u32::from_le_bytes(head[0..4].try_into().unwrap());
            Err(Error::new(ErrorKind::InvalidData, format!("Binary_DICE: unknown magic {magic:08X}")))
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "Binary_DICE")) })
    }
}

fn toc(h: &[u8]) -> bool {
    h.len() >= 8 && h[0] == 0x00 && h[1] == 0xD1 && h[2] == 0xCE && h[3] == 0x01 && h[4] == 0 && h[5] == 0 && h[6] == 0 && h[7] == 0
}

fn sb(h: &[u8]) -> bool {
    if h.len() < 12 || h[0] != 0x82 { return false; }
    let marker = [0x01, b'b', b'u', b'n', b'd', b'l', b'e', b's', 0];
    h.windows(marker.len()).skip(1).any(|w| w == marker)
}

fn streamLen(r: &mut dyn VfsRead) -> io::Result<u64> {
    let pos = r.stream_position()?;
    let end = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(end)
}

fn readAt(r: &mut dyn VfsRead, pos: u64, n: usize) -> io::Result<Vec<u8>> {
    r.seek(SeekFrom::Start(pos))?;
    let mut buf = vec![0u8; n];
    r.read_exact(&mut buf)?;
    Ok(buf)
}

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::Arc;
    use gamex::binary::{getResult, BinaryArchive, BinaryState, Vfx};
    use gamex::family::FamilyGame;
    use openx_vfx::vfx::DirectoryFileSystem;

    fn readErr(bytes: &[u8]) -> std::io::Error {
        let vfx: Vfx = Arc::new(DirectoryFileSystem::new(std::env::temp_dir(), None));
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some("chunks0.sb"), Tag::None);
        let arc = BinaryArchive::new(None, state, Some(Binary_DICE::current()));
        let mut cur = Cursor::new(bytes.to_vec());
        getResult(Binary_DICE.read(&arc, Some(&mut cur), &Tag::None)).unwrap_err()
    }

    #[test]
    fn knownMagicThrowsAndTheOpenedFilesMatch() {
        let sb = [0x82, 0x0C, 0x01, b'b', b'u', b'n', b'd', b'l', b'e', b's', 0, 1, 0, 0];
        let tocHead = [0x00, 0xD1, 0xCE, 0x01, 0, 0, 0, 0, 9, 9, 9, 9];
        let sbErr = readErr(&sb);
        assert_eq!(sbErr.kind(), ErrorKind::Unsupported);
        assert_eq!(sbErr.to_string(), "Binary_DICE");
        assert_eq!(readErr(&tocHead).kind(), ErrorKind::Unsupported);
        assert_eq!(readErr(&[0, 1, 2, 3, 4, 5, 6, 7]).to_string(), "Binary_DICE: unknown magic 03020100");
        assert_eq!(readErr(&[0x20, 0x00, 0x01, 0x33, 0x0F, 0xBF, 0x00, 0x04, 0, 0, 0, 0]).kind(), ErrorKind::InvalidData);
        let file = std::fs::read(r"G:\SteamLibrary\steamapps\common\STAR WARS Battlefront\Data\Win32\chunks0.sb").unwrap();
        assert_eq!(file, sb);
        for path in [
            r"G:\SteamLibrary\steamapps\common\STAR WARS Battlefront\Data\layout.toc",
            r"G:\SteamLibrary\steamapps\common\STAR WARS Battlefront II\Data\layout.toc",
        ] {
            let mut head = [0u8; 8];
            std::fs::File::open(path).unwrap().read_exact(&mut head).unwrap();
            assert_eq!(head, [0x00, 0xD1, 0xCE, 0x01, 0, 0, 0, 0]);
        }
        let mut big = [0u8; 16];
        std::fs::File::open(r"G:\SteamLibrary\steamapps\common\STAR WARS Battlefront\Data\Win32\xp4\levels\beach\beach_01\beach_01.sb").unwrap().read_exact(&mut big).unwrap();
        assert_eq!(readErr(&big).kind(), ErrorKind::Unsupported);
    }
}
