// PORT-SOURCE: Families/GameX.Valve/Formats/Vpk/Binary.cs
// PORT-SHA: 5db52ffb714470c8
// PORT-STATUS: partial
//
// Ported: `Binary_Vpk` `Read` / `ReadData` (the Source archive Arkane opens).
// `ReadVWString` is UTF-16LE stopped on the first 0 byte, so an ASCII Source
// tree does not come out as ASCII. Same as C#. Version 2 runs the MD5 checks
// unless `Engine.v` contains `x`. An empty checksum section is
// `NullReferenceException`, because C# calls `SequenceEqual` on a null array.
// `VerifySignature` reads the key and then fails: RSA PKCS1 SHA-256 is not in
// the Rust tree (`NotImplementedException: RSA.VerifyData`). A CS2 section
// (`SignatureSectionSize == 20` and the next int equal to the magic) returns
// before that, as in C#. Split out of Formats/Binary.cs.

use std::io::{self, Cursor, Error, ErrorKind, Read, SeekFrom};
use std::mem::size_of;
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, Archive, BinaryArchive, Stream, Task};
use gamex::meta::{extension, fileName, FileSource, Tag};
use md5::{Digest, Md5};
use openx::algorithms::crc32_digest;
use openx_poly::prelude::{BinaryReaderExt, IStruct};
use openx_vfx::vfx::VfsRead;

const MAGIC: u32 = 0x55AA1234;
const MAGIC_I32: i32 = 0x55AA1234u32 as i32;

#[repr(C, packed)]
#[derive(Clone, Copy, Default, bytemuck::Pod, bytemuck::Zeroable)]
struct V_HeaderV2 {
    pub FileDataSectionSize: u32,
    pub ArchiveMd5SectionSize: u32,
    pub OtherMd5SectionSize: u32,
    pub SignatureSectionSize: u32,
}
impl IStruct for V_HeaderV2 { const Struct: (&'static str, usize) = ("<4I", 16); }

#[repr(C, packed)]
#[derive(Clone, Copy, bytemuck::Pod, bytemuck::Zeroable)]
struct V_ArchiveMd5 {
    pub ArchiveIndex: u32,
    pub Offset: u32,
    pub Length: u32,
    pub Checksum: [u8; 16],
}
impl IStruct for V_ArchiveMd5 { const Struct: (&'static str, usize) = ("<3I16s", 28); }

struct Verification {
    archiveMd5sP: u64,
    treeChecksum: Option<Vec<u8>>,
    archiveMd5EntriesChecksum: Option<Vec<u8>>,
    wholeFileChecksumP: u64,
    wholeFileChecksum: Option<Vec<u8>>,
    publicKey: Option<Vec<u8>>,
    signature: Option<Vec<u8>>,
}

impl Verification {
    fn read(r: &mut dyn VfsRead, h: &V_HeaderV2) -> io::Result<Self> {
        let mut v = Verification {
            archiveMd5sP: 0,
            treeChecksum: None,
            archiveMd5EntriesChecksum: None,
            wholeFileChecksumP: 0,
            wholeFileChecksum: None,
            publicKey: None,
            signature: None,
        };
        if h.ArchiveMd5SectionSize != 0 {
            v.archiveMd5sP = r.tell()?;
            let count = h.ArchiveMd5SectionSize as usize / size_of::<V_ArchiveMd5>();
            let _entries = r.readSArray::<V_ArchiveMd5>(count, size_of::<V_ArchiveMd5>() as i32)?;
        }
        if h.OtherMd5SectionSize != 0 {
            v.treeChecksum = Some(r.readBytes(16)?);
            v.archiveMd5EntriesChecksum = Some(r.readBytes(16)?);
            v.wholeFileChecksumP = r.tell()?;
            v.wholeFileChecksum = Some(r.readBytes(16)?);
        }
        if h.SignatureSectionSize != 0 {
            let _position = r.tell()?;
            let publicKeySize = r.readInt32()?;
            if h.SignatureSectionSize == 20 && publicKeySize == MAGIC_I32 { return Ok(v); }
            if publicKeySize < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException: publicKeySize")); }
            v.publicKey = Some(r.readBytes(publicKeySize as usize)?);
            let sigLen = r.readInt32()?;
            if sigLen < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException: signature")); }
            v.signature = Some(r.readBytes(sigLen as usize)?);
        }
        Ok(v)
    }

    fn verifyHashes(&self, r: &mut dyn VfsRead, treeSize: u32, h: &V_HeaderV2, headerPosition: u32) -> io::Result<()> {
        r.seek(SeekFrom::Start(headerPosition as u64))?;
        let hash = md5Of(&r.readBytes(treeSize as usize)?);
        let tree = self.treeChecksum.as_deref().ok_or_else(|| Error::new(ErrorKind::InvalidData, "NullReferenceException: TreeChecksum"))?;
        if hash != tree { return Err(Error::new(ErrorKind::InvalidData, format!("File tree checksum mismatch ({} != expected {})", hex(&hash), hex(tree)))); }
        r.seek(SeekFrom::Start(self.archiveMd5sP))?;
        let hash = md5Of(&r.readBytes(h.ArchiveMd5SectionSize as usize)?);
        let entries = self.archiveMd5EntriesChecksum.as_deref().ok_or_else(|| Error::new(ErrorKind::InvalidData, "NullReferenceException: ArchiveMd5EntriesChecksum"))?;
        if hash != entries { return Err(Error::new(ErrorKind::InvalidData, format!("Query MD5 checksum mismatch ({} != expected {})", hex(&hash), hex(entries)))); }
        r.seek(SeekFrom::Start(0))?;
        let hash = md5Of(&r.readBytes(self.wholeFileChecksumP as usize)?);
        let whole = self.wholeFileChecksum.as_deref().ok_or_else(|| Error::new(ErrorKind::InvalidData, "NullReferenceException: WholeFileChecksum"))?;
        if hash != whole { return Err(Error::new(ErrorKind::InvalidData, format!("Package checksum mismatch ({} != expected {})", hex(&hash), hex(whole)))); }
        Ok(())
    }

    fn verifySignature(&self) -> io::Result<()> {
        if self.publicKey.is_none() || self.signature.is_none() { return Ok(()); }
        Err(Error::new(ErrorKind::Unsupported, "NotImplementedException: RSA.VerifyData"))
    }
}

fn md5Of(bytes: &[u8]) -> Vec<u8> { Md5::digest(bytes).to_vec() }
fn hex(bytes: &[u8]) -> String { bytes.iter().map(|b| format!("{b:02x}")).collect() }

/// C# `Path.GetExtension` / `GetFileNameWithoutExtension` mask. `Remove(1, 1)` drops one character.
pub fn vpkFileMask(path: &str) -> String {
    let mut extension = extension(path);
    if extension.ends_with("_c") { extension.truncate(extension.len() - 2); }
    if extension.starts_with(".v") { extension.remove(1); }
    let name = fileName(path);
    let stem = name.rfind('.').map(|i| &name[..i]).unwrap_or(&name);
    format!("{stem}{extension}")
}

pub struct Binary_Vpk;

impl Binary_Vpk {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Vpk));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Vpk {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "r"))?;
            let extended = source.base.game.engine.1.as_deref().is_some_and(|v| v.contains('x'));
            source.setFiles(Some(Vec::new()));
            *source.fileMask.lock().unwrap() = Some(vpkFileMask);

            let mut files = Vec::new();
            let parsed = (|| -> io::Result<(u32, u32, u32, V_HeaderV2)> {
                let mut blobPath = source.base.binPath.clone();
                let dirVpk = blobPath.len() >= 8 && blobPath[blobPath.len() - 8..].eq_ignore_ascii_case("_dir.vpk");
                if dirVpk { blobPath.truncate(blobPath.len() - 8); }
                if r.readUInt32()? != MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }
                let version = r.readUInt32()?;
                let treeSize = r.readUInt32()?;
                if version == 0x00030002 { return Err(Error::new(ErrorKind::InvalidData, "Unsupported VPK: Apex Legends, Titanfall")); }
                else if version > 2 { return Err(Error::new(ErrorKind::InvalidData, format!("Bad VPK version. ({version})"))); }
                let headerV2 = if version == 2 { r.readS::<V_HeaderV2>()? } else { V_HeaderV2::default() };
                let headerPosition = r.tell()? as u32;
                loop {
                    let typeName = r.readVWString(usize::MAX, 0, None)?;
                    if typeName.is_empty() { break; }
                    loop {
                        let directoryName = r.readVWString(usize::MAX, 0, None)?;
                        if directoryName.is_empty() { break; }
                        loop {
                            let fileName = r.readVWString(usize::MAX, 0, None)?;
                            if fileName.is_empty() { break; }
                            let dir = if directoryName.starts_with(' ') { String::new() } else { format!("{directoryName}/") };
                            let hash = r.readUInt32()? as u64;
                            let preloadLen = r.readUInt16()? as usize;
                            let id = r.readUInt16()? as i32;
                            let offset = r.readUInt32()? as i64;
                            let fileSize = r.readUInt32()? as i64;
                            let terminator = r.readUInt16()?;
                            if terminator != 0xFFFF { return Err(Error::new(ErrorKind::InvalidData, format!("Invalid terminator, was 0x{terminator:X} but expected 0xFFFF"))); }
                            let mut data = vec![0u8; preloadLen];
                            if preloadLen > 0 { let _n = r.read(&mut data)?; }
                            let mut file = FileSource {
                                path: format!("{dir}{fileName}.{typeName}"),
                                hash,
                                data: Some(data),
                                id,
                                offset,
                                fileSize,
                                ..Default::default()
                            };
                            if file.id != 0x7FFF {
                                if !dirVpk { return Err(Error::new(ErrorKind::InvalidData, "Given VPK is not a _dir, but entry is referencing an external archive.")); }
                                file.tag = Tag::Str(format!("{blobPath}_{:03}.vpk", file.id as u16));
                            }
                            else { file.tag = Tag::Int(headerPosition.wrapping_add(treeSize) as i64); }
                            files.push(Arc::new(file));
                        }
                    }
                }
                Ok((version, treeSize, headerPosition, headerV2))
            })();
            source.setFiles(Some(files));
            let (version, treeSize, headerPosition, headerV2) = parsed?;
            if version == 2 {
                r.skip(headerV2.FileDataSectionSize as i64)?;
                let v = Verification::read(r, &headerV2)?;
                if !extended { v.verifyHashes(r, treeSize, &headerV2, headerPosition)?; }
                v.verifySignature()?;
            }
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let fileDataLength = file.data.as_ref().map(|d| d.len()).unwrap_or(0);
            if file.fileSize < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException: FileSize")); }
            let mut data = vec![0u8; fileDataLength + file.fileSize as usize];
            if fileDataLength > 0 { data[..fileDataLength].copy_from_slice(file.data.as_ref().unwrap()); }
            if file.fileSize == 0 { }
            else if let Tag::Int(offset) = file.tag {
                let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "r"))?;
                let at = file.offset + offset;
                if at < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException: Offset")); }
                r.seek(SeekFrom::Start(at as u64))?;
                let _n = r.read(&mut data[fileDataLength..])?;
            }
            else if let Tag::Str(blobPath) = &file.tag {
                let mut r2 = source.getReader(Some(blobPath))?.ok_or_else(|| Error::new(ErrorKind::InvalidData, "NullReferenceException: Reader"))?;
                if file.offset < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException: Offset")); }
                r2.seek(SeekFrom::Start(file.offset as u64))?;
                let _n = r2.read(&mut data[fileDataLength..])?;
            }
            let actual = crc32_digest::compute(&data);
            if file.hash != actual as u64 {
                return Err(Error::new(ErrorKind::InvalidData, format!("CRC32 mismatch for read data (expected {:02X}, got {actual:02X})", file.hash)));
            }
            Ok(Some(Box::new(Cursor::new(data)) as Stream))
        })
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use gamex::binary::{getResult, Archive, BinaryArchive, BinaryState, Stream};
    use gamex::family::FamilyGame;
    use openx_vfx::vfx::{DirectoryFileSystem, VfsRead};
    use std::io::{Cursor, Read};

    fn vw(s: &str) -> Vec<u8> {
        let mut b = Vec::new();
        for u in s.encode_utf16() { b.extend_from_slice(&u.to_le_bytes()); }
        b.push(0);
        b
    }

    fn archive(path: &str, version: Option<&str>) -> BinaryArchive {
        let game = Arc::new(FamilyGame { engine: (Some("Source".into()), version.map(|s| s.to_string())), ..Default::default() });
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), game, None, Some(path), Tag::None);
        BinaryArchive::new(None, state, Some(Binary_Vpk::current()))
    }

    /// One embedded file. The names are UTF-16 with no zero byte until the end.
    fn vpk(version: u32, id: u16, payload: &[u8], binEndsDir: bool) -> (Vec<u8>, u32) {
        let crc = crc32_digest::compute(payload);
        let mut tree = Vec::new();
        tree.extend(vw("\u{0101}"));
        tree.extend(vw("\u{0120}"));
        tree.extend(vw("\u{0102}"));
        tree.extend_from_slice(&crc.to_le_bytes());
        tree.extend_from_slice(&0u16.to_le_bytes());
        tree.extend_from_slice(&id.to_le_bytes());
        tree.extend_from_slice(&0u32.to_le_bytes());
        tree.extend_from_slice(&(payload.len() as u32).to_le_bytes());
        tree.extend_from_slice(&0xFFFFu16.to_le_bytes());
        tree.extend(vw(""));
        tree.extend(vw(""));
        tree.extend(vw(""));
        let treeSize = tree.len() as u32;
        let mut out = Vec::new();
        out.extend_from_slice(&MAGIC.to_le_bytes());
        out.extend_from_slice(&version.to_le_bytes());
        out.extend_from_slice(&treeSize.to_le_bytes());
        out.extend(tree);
        if id == 0x7FFF { out.extend_from_slice(payload); }
        let _ = binEndsDir;
        (out, treeSize)
    }

    #[test]
    fn fileMaskStripsSource2Suffixes() {
        assert_eq!(vpkFileMask("dir/a.vtex_c"), "a.tex");
        assert_eq!(vpkFileMask("a.vpk"), "a.pk");
        assert_eq!(vpkFileMask("a.txt"), "a.txt");
        assert_eq!(vpkFileMask("a.VTEX_c"), "a.VTEX");
    }

    #[test]
    fn v1ReadsTheUtf16TreeAndTheEmbeddedBytes() {
        let payload = b"hi";
        let (bytes, _) = vpk(1, 0x7FFF, payload, false);
        let arc = archive("pak.vpk", None);
        let binary = Binary_Vpk::current();
        let mut cursor = Cursor::new(bytes);
        getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files[0].path, "\u{0120}/\u{0102}.\u{0101}");
        assert!(matches!(files[0].tag, Tag::Int(_)));
        assert_eq!(arc.fileMask.lock().unwrap().unwrap()("z.vmat_c"), "z.mat");
        cursor.set_position(0);
        let mut data = getResult(binary.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
        let mut got = Vec::new();
        data.read_to_end(&mut got).unwrap();
        assert_eq!(got, payload);
    }

    #[test]
    fn aBadCrcIsRejected() {
        let (mut bytes, _) = vpk(1, 0x7FFF, b"hi", false);
        // CRC sits after the three names. Flip the first crc byte by rewriting the entry hash to 0.
        // Easier: read, then patch hash via a second built file.
        let _ = &mut bytes;
        let (mut bytes, _) = vpk(1, 0x7FFF, b"hi", false);
        // names: 01 01 00, 20 01 00, 02 01 00, then crc u32. Find crc by rebuilding without payload match: set crc bytes to 0.
        let crcAt = 12 + vw("\u{0101}").len() + vw("\u{0120}").len() + vw("\u{0102}").len();
        bytes[crcAt..crcAt + 4].fill(0);
        let arc = archive("pak.vpk", None);
        let mut cursor = Cursor::new(bytes);
        getResult(Binary_Vpk.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        cursor.set_position(0);
        let err = getResult(Binary_Vpk.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)).err().unwrap();
        assert!(err.to_string().contains("CRC32 mismatch"), "{err}");
    }

    #[test]
    fn anExternalEntryRequiresADirVpk() {
        let (bytes, _) = vpk(1, 1, b"", false);
        let arc = archive("pak.vpk", None);
        let mut cursor = Cursor::new(bytes);
        let err = getResult(Binary_Vpk.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("not a _dir"), "{err}");
        let (bytes, _) = vpk(1, 1, b"", true);
        let arc = archive("pak_dir.vpk", Some("07x"));
        let mut cursor = Cursor::new(bytes);
        getResult(Binary_Vpk.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files[0].tag, Tag::Str("pak_001.vpk".into()));
        assert_eq!(files[0].fileSize, 0);
    }

    #[test]
    fn badMagicApexAndVersion3Fail() {
        let arc = archive("pak.vpk", None);
        let mut cursor = Cursor::new(vec![0u8; 16]);
        let err = getResult(Binary_Vpk.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("BAD MAGIC"), "{err}");
        assert!(arc.fileMask.lock().unwrap().is_some());
        let mut bytes = Vec::new();
        bytes.extend_from_slice(&MAGIC.to_le_bytes());
        bytes.extend_from_slice(&0x00030002u32.to_le_bytes());
        bytes.extend_from_slice(&0u32.to_le_bytes());
        let mut cursor = Cursor::new(bytes);
        let err = getResult(Binary_Vpk.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("Apex Legends"), "{err}");
        let mut bytes = Vec::new();
        bytes.extend_from_slice(&MAGIC.to_le_bytes());
        bytes.extend_from_slice(&3u32.to_le_bytes());
        bytes.extend_from_slice(&0u32.to_le_bytes());
        let mut cursor = Cursor::new(bytes);
        let err = getResult(Binary_Vpk.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("Bad VPK version"), "{err}");
    }

    #[test]
    fn version2SkipsHashesWhenTheEngineContainsXAndNullsThemOtherwise() {
        let (mut bytes, treeSize) = vpk(2, 0x7FFF, b"hi", false);
        // Insert a zero V2 header after the 12-byte prefix. treeSize in the header still describes the tree,
        // and the embedded base is headerPosition + treeSize, which moves by 16. Rebuild properly.
        let _ = (bytes, treeSize);
        let payload = b"hi";
        let crc = crc32_digest::compute(payload);
        let mut tree = Vec::new();
        tree.extend(vw("\u{0101}"));
        tree.extend(vw("\u{0120}"));
        tree.extend(vw("\u{0102}"));
        tree.extend_from_slice(&crc.to_le_bytes());
        tree.extend_from_slice(&0u16.to_le_bytes());
        tree.extend_from_slice(&0x7FFFu16.to_le_bytes());
        tree.extend_from_slice(&0u32.to_le_bytes());
        tree.extend_from_slice(&(payload.len() as u32).to_le_bytes());
        tree.extend_from_slice(&0xFFFFu16.to_le_bytes());
        tree.extend(vw(""));
        tree.extend(vw(""));
        tree.extend(vw(""));
        let mut out = Vec::new();
        out.extend_from_slice(&MAGIC.to_le_bytes());
        out.extend_from_slice(&2u32.to_le_bytes());
        out.extend_from_slice(&(tree.len() as u32).to_le_bytes());
        out.extend_from_slice(&[0u8; 16]);
        out.extend(tree);
        out.extend_from_slice(payload);
        let arc = archive("pak_dir.vpk", Some("07x"));
        let mut cursor = Cursor::new(out.clone());
        getResult(Binary_Vpk.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        let plain = archive("pak.vpk", Some("07"));
        let mut cursor = Cursor::new(out);
        let err = getResult(Binary_Vpk.read(&plain, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("NullReferenceException: TreeChecksum"), "{err}");
    }

    #[test]
    fn aSignatureSectionFailsClosed() {
        let mut tree = vw("");
        let mut out = Vec::new();
        out.extend_from_slice(&MAGIC.to_le_bytes());
        out.extend_from_slice(&2u32.to_le_bytes());
        out.extend_from_slice(&(tree.len() as u32).to_le_bytes());
        // FileData 0, ArchiveMd5 0, OtherMd5 0, Signature 8 (not the CS2 20).
        out.extend_from_slice(&0u32.to_le_bytes());
        out.extend_from_slice(&0u32.to_le_bytes());
        out.extend_from_slice(&0u32.to_le_bytes());
        out.extend_from_slice(&8u32.to_le_bytes());
        out.append(&mut tree);
        out.extend_from_slice(&1i32.to_le_bytes()); // public key size
        out.push(0x11);
        out.extend_from_slice(&1i32.to_le_bytes()); // signature size
        out.push(0x22);
        let arc = archive("pak.vpk", Some("07x"));
        let mut cursor = Cursor::new(out);
        let err = getResult(Binary_Vpk.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("RSA.VerifyData"), "{err}");
    }
}
