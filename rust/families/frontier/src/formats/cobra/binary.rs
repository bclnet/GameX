// PORT-SOURCE: Families/GameX.Frontier/Formats/Cobra/Binary.cs
// PORT-SHA: c9842029410cd083
// PORT-STATUS: partial
//
// Cobra .ovl (magic FRES). The checked-out C# file is still the empty stub, so this
// reader follows source/formats/ovl and ovl_base: list every FileEntry, and readData
// returns that file's STATIC buffers. Archive meta is present from version 18;
// LostWinds 14 has none. Oodle is not linked, so those payloads return
// NotImplementedException after the file is listed. Binary_Abc is not ported.
// No sibling .ovs is opened.

use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::atomic::Ordering;
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::family::FamilyGame;
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;

const FRES: &[u8] = b"FRES";
const FREA: &[u8] = b"FREA";
const HEADER: usize = 144;
const SET_SIG_A: u32 = 1065336831;
const SET_SIG_B: u32 = 16909320;

// #region Binary_Frontier

pub struct Binary_Frontier;

impl Binary_Frontier {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Frontier));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Frontier {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let head = readExact(r, HEADER)?;
            if &head[0..4] == FREA { return Err(Error::new(ErrorKind::InvalidData, "Binary_Frontier: encrypted")); }
            if &head[0..4] != FRES {
                let magic = u32::from_le_bytes(head[0..4].try_into().unwrap());
                return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Frontier: unknown magic {magic:08X}")));
            }
            let version = head[5] as u32;
            let user = u32At(&head, 8);
            let lenNames = u32At(&head, 16) as usize;
            let numAux = u32At(&head, 24);
            let numIncluded = u16At(&head, 28) as u32;
            let numMimes = u16At(&head, 30) as usize;
            let numFiles = u32At(&head, 32) as usize;
            let numDeps = u32At(&head, 40);
            let numArchives = u32At(&head, 44) as usize;
            let numStreams = u32At(&head, 64);
            let lenArchiveNames = u32At(&head, 80) as usize;
            let numTriplets = u32At(&head, 92) as usize;
            let names = readExact(r, lenNames)?;
            if version <= 15 { skip(r, ((8 - (lenNames % 8)) % 8) as u64)?; }
            let mimeSize = mimeSize(version);
            let mut mimes = Vec::with_capacity(numMimes);
            for _ in 0..numMimes {
                let entry = readExact(r, mimeSize)?;
                mimes.push(mimeExt(&cString(&names, u32At(&entry, 0))));
            }
            if version >= 20 {
                let trip = 3 * numTriplets;
                skip(r, (trip + (4 - (trip % 4)) % 4) as u64)?;
            }
            let mut rows = Vec::with_capacity(numFiles);
            for i in 0..numFiles {
                let entry = readExact(r, 12)?;
                let ext = mimes.get(u16At(&entry, 10) as usize).map(String::as_str).unwrap_or("");
                let base = cString(&names, u32At(&entry, 0));
                let path = if ext.is_empty() { base } else { format!("{base}.{ext}") };
                rows.push((i as i32, path, u32At(&entry, 4)));
            }
            let archiveNames = readExact(r, lenArchiveNames)?;
            let mut staticInfo: Option<StaticInfo> = None;
            for _ in 0..numArchives {
                let entry = readExact(r, 68)?;
                if cString(&archiveNames, u32At(&entry, 0)) == "STATIC" && staticInfo.is_none() {
                    staticInfo = Some(StaticInfo {
                        numPools: u32At(&entry, 12),
                        numDatas: u16At(&entry, 16) as u32,
                        numPoolGroups: u16At(&entry, 18) as u32,
                        numBufferGroups: u32At(&entry, 20),
                        numBuffers: u32At(&entry, 24),
                        numFragments: u32At(&entry, 28),
                        numRoots: u32At(&entry, 32),
                        setSize: u32At(&entry, 40),
                        compressedSize: u32At(&entry, 44),
                        uncompressedSize: u64At(&entry, 48),
                        offset: 0,
                    });
                }
            }
            skip(r, 4 * numIncluded as u64)?;
            if depsAfterAux(version, &source.base.game) {
                skip(r, 12 * numAux as u64 + 20 * numDeps as u64)?;
            } else {
                skip(r, 20 * numDeps as u64 + 12 * numAux as u64)?;
            }
            skip(r, 12 * numStreams as u64)?;
            if version >= 18 { skip(r, 8 * numArchives as u64)?; }
            let offset = r.stream_position()?;
            let codec = (user >> 7) & 7;
            if let Some(info) = staticInfo.as_mut() { info.offset = offset; }
            source.version.store(version, Ordering::Relaxed);
            source.magic.store(user, Ordering::Relaxed);
            if let Some(info) = &staticInfo {
                source.params.lock().unwrap().insert("static".into(), info.encode());
            }
            let tag = match codec {
                0 => "None",
                1 => "Zlib",
                4 => "Oodle",
                _ => "None",
            };
            let (offset, packed, size) = match &staticInfo {
                Some(info) => (info.offset as i64, info.compressedSize as i64, info.uncompressedSize as i64),
                None => (0, 0, 0),
            };
            let files = rows.into_iter().map(|(id, path, hash)| Arc::new(FileSource {
                id,
                path,
                offset,
                fileSize: size,
                packedSize: packed,
                compressed: codec as i32,
                hash: hash as u64,
                tag: Tag::Str(tag.into()),
                ..Default::default()
            })).collect();
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let codec = file.compressed;
            if codec != 0 && codec != 1 { return Err(Error::new(ErrorKind::Unsupported, "NotImplementedException")); }
            let Some(info) = source.params.lock().unwrap().get("static").and_then(|s| StaticInfo::decode(s)) else {
                return Ok(Some(Box::new(Cursor::new(Vec::new())) as Stream));
            };
            if info.compressedSize == 0 { return Ok(Some(Box::new(Cursor::new(Vec::new())) as Stream)); }
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            r.seek(SeekFrom::Start(info.offset))?;
            let raw = readExact(r, info.compressedSize as usize)?;
            let body = if codec == 1 { inflateZlib(&raw)? } else { raw };
            let version = source.version.load(Ordering::Relaxed);
            let useDjb = (source.magic.load(Ordering::Relaxed) >> 14) & 1 != 0;
            let key = if useDjb { file.hash as u32 } else { file.id as u32 };
            let bytes = fileBuffers(&body, version, &info, key)?;
            Ok(Some(Box::new(Cursor::new(bytes)) as Stream))
        })
    }
}

struct StaticInfo {
    offset: u64,
    compressedSize: u32,
    uncompressedSize: u64,
    numPools: u32,
    numDatas: u32,
    numPoolGroups: u32,
    numBufferGroups: u32,
    numBuffers: u32,
    numFragments: u32,
    numRoots: u32,
    setSize: u32,
}

impl StaticInfo {
    fn encode(&self) -> String {
        format!("{},{},{},{},{},{},{},{},{},{}", self.offset, self.compressedSize, self.uncompressedSize, self.numPools, self.numDatas, self.numPoolGroups, self.numBufferGroups, self.numBuffers, self.numFragments, self.numRoots) + &format!(",{}", self.setSize)
    }

    fn decode(s: &str) -> Option<Self> {
        let n: Vec<u64> = s.split(',').map(|p| p.parse().ok()).collect::<Option<_>>()?;
        if n.len() != 11 { return None; }
        Some(Self {
            offset: n[0],
            compressedSize: n[1] as u32,
            uncompressedSize: n[2],
            numPools: n[3] as u32,
            numDatas: n[4] as u32,
            numPoolGroups: n[5] as u32,
            numBufferGroups: n[6] as u32,
            numBuffers: n[7] as u32,
            numFragments: n[8] as u32,
            numRoots: n[9] as u32,
            setSize: n[10] as u32,
        })
    }
}

fn depsAfterAux(version: u32, game: &FamilyGame) -> bool {
    if version <= 18 { return true; }
    let name = game.name.as_deref().unwrap_or("");
    name == "Planet Coaster 2" || name == "Jurassic World Evolution 3"
}

fn mimeSize(version: u32) -> usize {
    let mut n = 8;
    if version >= 18 { n += 4; }
    n += 12;
    if version <= 17 { n += 4; }
    if version >= 20 { n += 8; }
    n
}

fn mimeExt(name: &str) -> String {
    name.rsplit(':').next().unwrap_or("").to_string()
}

fn cString(buf: &[u8], offset: u32) -> String {
    let start = offset as usize;
    if start >= buf.len() { return String::new(); }
    let end = buf[start..].iter().position(|b| *b == 0).map(|i| start + i).unwrap_or(buf.len());
    String::from_utf8_lossy(&buf[start..end]).replace('"', "")
}

fn poolStride(version: u32) -> usize {
    if version >= 19 { 32 } else if version >= 17 { 24 } else if version == 16 { 16 } else { 24 }
}

fn fileBuffers(body: &[u8], version: u32, info: &StaticInfo, key: u32) -> io::Result<Vec<u8>> {
    let mut c = Cursor::new(body);
    skip(&mut c, 4 * info.numPoolGroups as u64)?;
    let stride = poolStride(version);
    let mut poolBytes = 0u64;
    let sizeAt = if version >= 17 { 8 } else { 0 };
    for _ in 0..info.numPools {
        let rec = readExact(&mut c, stride)?;
        if sizeAt + 4 > rec.len() { return Err(Error::new(ErrorKind::InvalidData, "Binary_Frontier: truncated")); }
        poolBytes += u32At(&rec, sizeAt) as u64;
    }
    let dataSize = if version >= 19 { 32 } else { 24 };
    let mut datas = Vec::with_capacity(info.numDatas as usize);
    for _ in 0..info.numDatas {
        let rec = readExact(&mut c, dataSize)?;
        datas.push((u32At(&rec, 0), u16At(&rec, if version >= 19 { 10 } else { 6 }) as u32));
    }
    let mut buffers = Vec::with_capacity(info.numBuffers as usize);
    for _ in 0..info.numBuffers {
        let rec = readExact(&mut c, 8)?;
        if version >= 20 { buffers.push((u32At(&rec, 0), u32At(&rec, 4))); }
        else { buffers.push((u32At(&rec, 4), 0)); }
    }
    let mut owned: Vec<Vec<usize>> = datas.iter().map(|_| Vec::new()).collect();
    if version >= 20 {
        for _ in 0..info.numBufferGroups {
            let rec = readExact(&mut c, 32)?;
            let bufferOffset = u32At(&rec, 0) as usize;
            let bufferCount = u32At(&rec, 4) as usize;
            let dataOffset = u32At(&rec, 24) as usize;
            let dataCount = u32At(&rec, 28) as usize;
            for bi in 0..bufferCount {
                let abs = bufferOffset + bi;
                let hash = buffers.get(abs).map(|b| b.1).unwrap_or(u32::MAX);
                let end = dataOffset.saturating_add(dataCount);
                for di in dataOffset..end {
                    if datas.get(di).map(|row| row.0 == hash).unwrap_or(false) {
                        owned[di].push(abs);
                        break;
                    }
                }
            }
        }
    } else {
        skip(&mut c, 32 * info.numBufferGroups as u64)?;
        let mut i = 0usize;
        for (di, (_, count)) in datas.iter().enumerate() {
            for _ in 0..*count {
                if i < buffers.len() { owned[di].push(i); }
                i += 1;
            }
        }
    }
    let root = if version >= 19 { 16 } else { 12 };
    skip(&mut c, root * info.numRoots as u64 + 16 * info.numFragments as u64)?;
    if info.setSize >= 16 {
        let set = readExact(&mut c, info.setSize as usize)?;
        if u32At(&set, 8) != SET_SIG_A || u32At(&set, 12) != SET_SIG_B {
            return Err(Error::new(ErrorKind::InvalidData, "Binary_Frontier: set header"));
        }
    } else {
        skip(&mut c, info.setSize as u64)?;
    }
    skip(&mut c, poolBytes)?;
    let mut payload = Vec::new();
    let mut at = Vec::with_capacity(buffers.len());
    for (size, _) in &buffers {
        let bytes = readExact(&mut c, *size as usize)?;
        at.push(payload.len());
        payload.extend(bytes);
    }
    let mut out = Vec::new();
    for (di, (hash, _)) in datas.iter().enumerate() {
        if *hash != key { continue; }
        for bi in &owned[di] {
            let start = at[*bi];
            let size = buffers[*bi].0 as usize;
            out.extend_from_slice(&payload[start..start + size]);
        }
    }
    Ok(out)
}

fn inflateZlib(data: &[u8]) -> io::Result<Vec<u8>> {
    if data.len() < 2 { return Err(Error::new(ErrorKind::InvalidData, "Binary_Frontier: truncated")); }
    let mut out = Vec::new();
    flate2::read::DeflateDecoder::new(&data[2..]).read_to_end(&mut out)?;
    Ok(out)
}

fn readExact(r: &mut dyn VfsRead, n: usize) -> io::Result<Vec<u8>> {
    let mut v = vec![0u8; n];
    r.read_exact(&mut v)?;
    Ok(v)
}

fn skip(r: &mut dyn VfsRead, n: u64) -> io::Result<()> {
    if n == 0 { return Ok(()); }
    let pos = r.stream_position()?;
    r.seek(SeekFrom::Start(pos.checked_add(n).ok_or_else(|| Error::new(ErrorKind::InvalidData, "Binary_Frontier: truncated"))?))?;
    Ok(())
}

fn u16At(b: &[u8], at: usize) -> u16 { u16::from_le_bytes(b[at..at + 2].try_into().unwrap()) }
fn u32At(b: &[u8], at: usize) -> u32 { u32::from_le_bytes(b[at..at + 4].try_into().unwrap()) }
fn u64At(b: &[u8], at: usize) -> u64 { u64::from_le_bytes(b[at..at + 8].try_into().unwrap()) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::io::Read;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::FamilyGame;
    use gamex::meta::Tag;
    use openx_vfx::vfx::DirectoryFileSystem;

    fn archive() -> Arc<BinaryArchive> {
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), FamilyGame::empty(), None, Some("a.ovl"), Tag::None);
        newArchive(BinaryArchive::new(None, state, Some(Binary_Frontier::current())))
    }

    fn putU16(buf: &mut Vec<u8>, v: u16) { buf.extend_from_slice(&v.to_le_bytes()); }
    fn putU32(buf: &mut Vec<u8>, v: u32) { buf.extend_from_slice(&v.to_le_bytes()); }
    fn putU64(buf: &mut Vec<u8>, v: u64) { buf.extend_from_slice(&v.to_le_bytes()); }

    fn adler32(data: &[u8]) -> u32 {
        let (mut s1, mut s2) = (1u32, 0u32);
        for &b in data {
            s1 = (s1 + b as u32) % 65521;
            s2 = (s2 + s1) % 65521;
        }
        (s2 << 16) | s1
    }

    fn zlibStored(data: &[u8]) -> Vec<u8> {
        let mut o = vec![0x78, 0x01, 0x01];
        let n = data.len() as u16;
        o.extend_from_slice(&n.to_le_bytes());
        o.extend_from_slice(&(!n).to_le_bytes());
        o.extend_from_slice(data);
        o.extend_from_slice(&adler32(data).to_be_bytes());
        o
    }

    /// v19, user 8340, one mime, one file, one STATIC, zlib body whose buffer is `hi`.
    fn panda() -> Vec<u8> {
        let mut body = Vec::new();
        putU32(&mut body, 0);
        putU32(&mut body, 0);
        putU16(&mut body, 0);
        putU16(&mut body, 1);
        putU32(&mut body, 0);
        putU64(&mut body, 2);
        putU64(&mut body, 2);
        putU32(&mut body, 0);
        putU32(&mut body, 2);
        putU32(&mut body, 0);
        putU32(&mut body, 0);
        putU32(&mut body, SET_SIG_A);
        putU32(&mut body, SET_SIG_B);
        body.extend_from_slice(b"hi");
        let compressed = zlibStored(&body);
        let mut names = b"tex\0panda\0".to_vec();
        names.resize(16, 0);
        let mut arch = b"STATIC\0".to_vec();
        arch.resize(8, 0);
        let mut head = vec![0u8; HEADER];
        head[0..4].copy_from_slice(FRES);
        head[4] = 1;
        head[5] = 19;
        head[7] = 1;
        head[8..12].copy_from_slice(&8340u32.to_le_bytes());
        head[16..20].copy_from_slice(&16u32.to_le_bytes());
        head[28..30].copy_from_slice(&0u16.to_le_bytes());
        head[30..32].copy_from_slice(&1u16.to_le_bytes());
        head[32..36].copy_from_slice(&1u32.to_le_bytes());
        head[36..40].copy_from_slice(&1u32.to_le_bytes());
        head[44..48].copy_from_slice(&1u32.to_le_bytes());
        head[56..60].copy_from_slice(&1u32.to_le_bytes());
        head[60..64].copy_from_slice(&1u32.to_le_bytes());
        head[80..84].copy_from_slice(&8u32.to_le_bytes());
        head[84..88].copy_from_slice(&1u32.to_le_bytes());
        head[88..92].copy_from_slice(&3u32.to_le_bytes());
        let mut out = head;
        out.extend(names);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 1);
        putU32(&mut out, 4);
        putU32(&mut out, 0);
        putU16(&mut out, 0);
        putU16(&mut out, 0);
        out.extend(arch);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU16(&mut out, 1);
        putU16(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 1);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 16);
        putU32(&mut out, compressed.len() as u32);
        putU64(&mut out, body.len() as u64);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        out.extend_from_slice(&[0u8; 8]);
        out.extend(compressed);
        out
    }

    fn open(bytes: Vec<u8>) -> io::Result<(Arc<BinaryArchive>, Vec<Arc<FileSource>>)> {
        let binary = Binary_Frontier::current();
        let arc = archive();
        let mut cursor = Cursor::new(bytes);
        getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None))?;
        let files = arc.files().unwrap_or_default();
        Ok((arc, files))
    }

    #[test]
    fn zlibReadsTheBuffer() {
        let bytes = panda();
        let (arc, files) = open(bytes.clone()).unwrap();
        assert_eq!(files.len(), 1);
        assert_eq!(files[0].path, "panda.tex");
        assert_eq!(files[0].compressed, 1);
        let binary = Binary_Frontier::current();
        let mut cursor = Cursor::new(bytes);
        let mut data = getResult(binary.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
        let mut got = Vec::new();
        data.read_to_end(&mut got).unwrap();
        assert_eq!(got, b"hi");
    }

    #[test]
    fn badMagicThrows() {
        let binary = Binary_Frontier::current();
        let arc = archive();
        let mut cursor = Cursor::new(vec![0u8; HEADER]);
        let err = getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("unknown magic"), "{err}");
        cursor = Cursor::new({ let mut b = vec![0u8; HEADER]; b[0..4].copy_from_slice(FREA); b });
        let err = getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("encrypted"), "{err}");
    }

    #[test]
    fn oodleListsAndReadDataIsNotImplemented() {
        let mut bytes = panda();
        bytes[8..12].copy_from_slice(&8724u32.to_le_bytes());
        let (arc, files) = open(bytes.clone()).unwrap();
        assert_eq!(files[0].path, "panda.tex");
        assert_eq!(files[0].tag.asStr(), Some("Oodle"));
        let binary = Binary_Frontier::current();
        let mut cursor = Cursor::new(bytes);
        let err = getResult(binary.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)).err().unwrap();
        assert!(err.to_string().contains("NotImplementedException"), "{err}");
    }

    #[test]
    fn installedOvlListsWhenPresent() {
        let samples = [
            r"G:\SteamLibrary\steamapps\common\Planet Zoo\win64\ovldata\Content0\Animals\Shared\Death_Bone_Piles\Bone_Pile_ExtraSmall\Bone_Pile_ExtraSmall.ovl",
            r"G:\SteamLibrary\steamapps\common\LostWinds\_Win32\Production\GUI\GUI_save.ovl",
            r"C:\GogLibrary\Planet Zoo\win64\ovldata\Content0\Animals\Shared\Death_Bone_Piles\Bone_Pile_ExtraSmall\Bone_Pile_ExtraSmall.ovl",
        ];
        let mut opened = false;
        for path in samples {
            if !std::path::Path::new(path).exists() { continue; }
            opened = true;
            let binary = Binary_Frontier::current();
            let arc = archive();
            let mut file = std::fs::File::open(path).unwrap();
            getResult(binary.read(&arc, Some(&mut file as &mut dyn VfsRead), &Tag::None)).unwrap();
            let files = arc.files().unwrap_or_default();
            if path.contains("Bone_Pile") {
                assert!(files.iter().any(|f| f.path.ends_with(".mdl2")), "{path}");
                let mut file = std::fs::File::open(path).unwrap();
                let err = getResult(binary.readData(&arc, Some(&mut file as &mut dyn VfsRead), &files[0], &Tag::None)).err().unwrap();
                assert!(err.to_string().contains("NotImplementedException"), "{err}");
            }
        }
        let _ = opened;
    }
}
