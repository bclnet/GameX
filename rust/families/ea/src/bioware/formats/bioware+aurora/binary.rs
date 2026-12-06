// PORT-SOURCE: Families/GameX.EA/Bioware/Formats/Aurora/Binary.cs
// PORT-SHA: unstamped
// PORT-STATUS: partial
//
// Binary_Aurora lists an Aurora or Odyssey KEY, BIFF, or BIFC. The resref is
// 16 bytes. The resource index is the low 20 bits and the bif index is bits
// 31-20. Fixed BIFF rows are not read. Inflate, path, and the shared readers
// stay in formats/binary.rs.

use std::collections::HashMap;
use std::io::{self, Error, ErrorKind};
use std::sync::atomic::Ordering;
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;
use crate::bioware::formats::binary::{
    bad, bifPath, readBifc, readExact, readName, readStored, readU16, readU32, resRef, seekTo, unknownHex,
    BIFC_MAGIC, BIFF_MAGIC, BIFF_VERSION, KEY_MAGIC, KEY_VERSION,
};

// #region Binary_Aurora

// 16-byte resref. Resource index is id & 0xFFFFF. Bif index is (id >> 20) & 0xFFF.
// The BIFF fixed-resource count is skipped. There is no tileset bitfield.

pub struct Binary_Aurora;

impl Binary_Aurora {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Aurora));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Aurora {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let mut files = Vec::new();
            let magic = readU32(r)?;
            source.magic.store(magic, Ordering::Relaxed);
            if magic == KEY_MAGIC { auroraReadKey(source, r, &mut files)?; }
            else if magic == BIFF_MAGIC { auroraReadBiff(source, r, &mut files, None, None, None, true)?; }
            else if magic == BIFC_MAGIC { readBifc(source, r, &mut files, None, None, None, None, true, true)?; }
            else { return Err(unknownHex(magic)); }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move { readStored(source, r, file, true) })
    }
}

fn auroraReadKey(source: &BinaryArchive, r: &mut dyn VfsRead, files: &mut Vec<Arc<FileSource>>) -> io::Result<()> {
    let version = readU32(r)?;
    if version != KEY_VERSION { return Err(bad("BAD MAGIC")); }
    source.version.store(version, Ordering::Relaxed);
    let bifCount = readU32(r)?;
    let keyCount = readU32(r)?;
    let filesOffset = readU32(r)?;
    let keysOffset = readU32(r)?;
    _ = readU32(r)?;
    _ = readU32(r)?;
    _ = readExact(r, 32)?;

    let mut raw = Vec::new();
    seekTo(r, filesOffset as u64)?;
    for _ in 0..bifCount {
        _ = readU32(r)?;
        let nameOfs = readU32(r)?;
        let nameLen = readU16(r)?;
        _ = readU16(r)?;
        raw.push((nameOfs, nameLen));
    }
    let mut bifs = Vec::with_capacity(raw.len());
    for (nameOfs, nameLen) in raw { bifs.push(readName(r, nameOfs, nameLen)?); }

    let mut byBif: HashMap<u32, HashMap<u32, (String, u16)>> = HashMap::new();
    seekTo(r, keysOffset as u64)?;
    for _ in 0..keyCount {
        let resref = resRef(&readExact(r, 16)?);
        let resType = readU16(r)?;
        let id = readU32(r)?;
        let bif = (id >> 20) & 0xFFF;
        let index = id & 0xFFFFF;
        let map = byBif.entry(bif).or_default();
        if !map.contains_key(&index) { map.insert(index, (resref, resType)); }
    }

    for (i, rel) in bifs.iter().enumerate() {
        let full = bifPath(&source.base.binPath, rel);
        if !std::path::Path::new(&full).is_file() { continue; }
        let empty = HashMap::new();
        let map = byBif.get(&(i as u32)).unwrap_or(&empty);
        auroraOpenBif(source, files, &full, rel, map)?;
    }
    Ok(())
}

fn auroraOpenBif(source: &BinaryArchive, files: &mut Vec<Arc<FileSource>>, full: &str, rel: &str, map: &HashMap<u32, (String, u16)>) -> io::Result<()> {
    let mut br = std::fs::File::open(full)?;
    let magic = readU32(&mut br)?;
    if magic == BIFF_MAGIC { auroraReadBiff(source, &mut br, files, Some(rel), Some(full), Some(map), false) }
    else if magic == BIFC_MAGIC { readBifc(source, &mut br, files, Some(rel), Some(full), Some(map), None, false, true) }
    else { Err(unknownHex(magic)) }
}

pub(crate) fn auroraReadBiff(source: &BinaryArchive, r: &mut dyn VfsRead, files: &mut Vec<Arc<FileSource>>, rel: Option<&str>, tagPath: Option<&str>, map: Option<&HashMap<u32, (String, u16)>>, setVersion: bool) -> io::Result<()> {
    let version = readU32(r)?;
    if version != BIFF_VERSION { return Err(bad("BAD MAGIC")); }
    if setVersion { source.version.store(version, Ordering::Relaxed); }
    let fileCount = readU32(r)?;
    _ = readU32(r)?;
    let fileTableOffset = readU32(r)?;
    seekTo(r, fileTableOffset as u64)?;
    for i in 0..fileCount {
        let fileId = readU32(r)?;
        let offset = readU32(r)?;
        let size = readU32(r)?;
        let resType = readU32(r)?;
        if let Some(map) = map {
            let Some((resref, resType)) = map.get(&(fileId & 0xFFFFF)) else { continue; };
            files.push(Arc::new(FileSource {
                path: format!("{}/{resref}{}", rel.unwrap_or(""), auroraExt(*resType as u32)),
                offset: offset as i64,
                fileSize: size as i64,
                tag: tagPath.map(|p| Tag::Str(p.to_string())).unwrap_or(Tag::None),
                ..Default::default()
            }));
        }
        else {
            files.push(Arc::new(FileSource {
                path: format!("{i:04}{}", auroraExt(resType)),
                offset: offset as i64,
                fileSize: size as i64,
                ..Default::default()
            }));
        }
    }
    Ok(())
}

fn auroraExt(resType: u32) -> &'static str {
    match resType {
        0x0000 => ".res", 0x0001 => ".bmp", 0x0002 => ".mve", 0x0003 => ".tga", 0x0004 => ".wav",
        0x0006 => ".plt", 0x0007 => ".ini", 0x0008 => ".mp3", 0x0009 => ".mpg", 0x000A => ".txt", 0x000B => ".xml",
        0x07D0 => ".plh", 0x07D1 => ".tex", 0x07D2 => ".mdl", 0x07D3 => ".thg", 0x07D5 => ".fnt",
        0x07D7 => ".lua", 0x07D8 => ".slt", 0x07D9 => ".nss", 0x07DA => ".ncs", 0x07DB => ".mod",
        0x07DC => ".are", 0x07DD => ".set", 0x07DE => ".ifo", 0x07DF => ".bic", 0x07E0 => ".wok",
        0x07E1 => ".2da", 0x07E2 => ".tlk", 0x07E6 => ".txi", 0x07E7 => ".git", 0x07E8 => ".bti",
        0x07E9 => ".uti", 0x07EA => ".btc", 0x07EB => ".utc", 0x07ED => ".dlg", 0x07EE => ".itp",
        0x07EF => ".btt", 0x07F0 => ".utt", 0x07F1 => ".dds", 0x07F2 => ".bts", 0x07F3 => ".uts",
        0x07F4 => ".ltr", 0x07F5 => ".gff", 0x07F6 => ".fac", 0x07F7 => ".bte", 0x07F8 => ".ute",
        0x07F9 => ".btd", 0x07FA => ".utd", 0x07FB => ".btp", 0x07FC => ".utp", 0x07FD => ".dft",
        0x07FE => ".gic", 0x07FF => ".gui", 0x0800 => ".css", 0x0801 => ".ccs", 0x0802 => ".btm",
        0x0803 => ".utm", 0x0804 => ".dwk", 0x0805 => ".pwk", 0x0806 => ".btg", 0x0808 => ".jrl",
        0x0809 => ".sav", 0x080A => ".utw", 0x080B => ".4pc", 0x080C => ".ssf", 0x080F => ".bik",
        0x0810 => ".ndb", 0x0811 => ".ptm", 0x0812 => ".ptt", 0x0813 => ".ncm", 0x0814 => ".mfx",
        0x0815 => ".mat", 0x0816 => ".mdb", 0x0817 => ".say", 0x0818 => ".ttf", 0x0819 => ".ttc",
        0x081A => ".cut", 0x081B => ".ka", 0x081C => ".jpg", 0x081D => ".ico", 0x081E => ".ogg",
        0x081F => ".spt", 0x0820 => ".spw", 0x0821 => ".wfx", 0x0822 => ".ugm", 0x0823 => ".qdb",
        0x0824 => ".qst", 0x0825 => ".npc", 0x0826 => ".spn", 0x0827 => ".utx", 0x0828 => ".mmd",
        0x0829 => ".smm", 0x082A => ".uta", 0x082B => ".mde", 0x082C => ".mdv", 0x082D => ".mda",
        0x082E => ".mba", 0x082F => ".oct", 0x0830 => ".bfx", 0x0831 => ".pdb", 0x0832 => ".TheWitcherSave",
        0x0833 => ".pvs", 0x0834 => ".cfx", 0x0835 => ".luc", 0x0837 => ".prb", 0x0838 => ".cam",
        0x0839 => ".vds", 0x083A => ".bin", 0x083B => ".wob", 0x083C => ".api", 0x083D => ".properties",
        0x083E => ".png", 0x270B => ".big", 0x270D => ".erf", 0x270E => ".bif", 0x270F => ".key",
        _ => "",
    }
}

// #endregion

#[cfg(test)]
mod auroraTests {
    use super::*;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::{createFileSystem, FamilyGame, SystemPath};
    use std::io::Cursor;

    #[test]
    fn unknownMagicNamesTheBytes() {
        let vfx = createFileSystem(None, &SystemPath { root: ".".into(), ..Default::default() }, None, None).unwrap();
        let state = BinaryState::new(vfx, FamilyGame::empty(), None, Some("nwn.key"), Tag::None);
        let binary = Binary_Aurora::current();
        let arc = newArchive(BinaryArchive::new(None, state, Some(binary.clone())));
        let mut cursor = Cursor::new(vec![0xFFu8; 8]);
        let err = getResult(binary.read(&arc, Some(&mut cursor), &Tag::None)).unwrap_err();
        let text = err.to_string();
        assert!(text.contains("FFFFFFFF"), "{text}");
    }
}
