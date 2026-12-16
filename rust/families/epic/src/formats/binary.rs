// PORT-SOURCE: Families/GameX.Epic/Formats/Binary.cs
// PORT-SHA: d88dfb8a790847ac
// PORT-STATUS: partial
//
// UnrealPak v11 is read by `UPackage::createLoader` when `Game.Key` is set.
// `decrypt` and `tryReadPak` live in `UPackage+r`. A file with no
// pak footer assigns the empty file list and fails with "UPackage isn't ported".
// `WriteData` throws `NotImplementedException`.
// Oodle payloads throw; there is no Oodle binding in this tree.
// Zlib uses `Compression::decompressZlib`. One block is the whole buffer.
// A multi-block header (int64 start, int64 end, relative to the entry) is inflated one record at a time.
// PORT_MAP stays `todo` until `UPackage` is ported.

use std::io::{Error, ErrorKind, Read, Seek, SeekFrom, Write};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use gamex_uncore::formats::compression::Compression;
use openx_poly::io::reader::BinaryReaderExt;
use openx_vfx::vfx::VfsRead;
use super::core::u_package::UPackage;
use super::core::u_package_r::decrypt;

pub struct Binary_Pck;

// int64 start, int64 end, relative to the entry. The uint32 before the payload is the chunk size.
// One block returns None so the caller keeps the single-buffer decompress.
fn pakBlocks(r: &mut dyn VfsRead, file: &FileSource) -> std::io::Result<Option<Vec<(usize, usize, usize)>>> {
    if file.offset < 4 || file.fileSize <= 0 || file.packedSize <= 0 { return Ok(None); }
    r.seek(SeekFrom::Start((file.offset - 4) as u64))?;
    let cbsb = r.readBytes(4)?;
    let cbs = u32::from_le_bytes([cbsb[0], cbsb[1], cbsb[2], cbsb[3]]) as i64;
    if cbs <= 0 { return Ok(None); }
    let n = if file.fileSize <= cbs { 1 } else { (file.fileSize + cbs - 1) / cbs };
    if n <= 1 || n > 0xFFFF { return Ok(None); }
    let headerSize = 53 + 4 + 16 * n;
    if file.offset < headerSize { return Ok(None); }
    r.seek(SeekFrom::Start((file.offset - headerSize) as u64))?;
    let hdr = r.readBytes(headerSize as usize)?;
    let hSize = i64::from_le_bytes(hdr[8..16].try_into().unwrap());
    let hUSize = i64::from_le_bytes(hdr[16..24].try_into().unwrap());
    let hCmi = u32::from_le_bytes(hdr[24..28].try_into().unwrap());
    let count = i32::from_le_bytes(hdr[48..52].try_into().unwrap()) as i64;
    if hSize != file.packedSize || hUSize != file.fileSize || hCmi != file.compressed as u32 || count != n { return Ok(None); }
    let mut blocks = Vec::with_capacity(n as usize);
    let mut prev = headerSize;
    let mut remain = file.fileSize;
    for i in 0..n {
        let at = 52 + 16 * (i as usize);
        let a = i64::from_le_bytes(hdr[at..at + 8].try_into().unwrap());
        let b = i64::from_le_bytes(hdr[at + 8..at + 16].try_into().unwrap());
        if a != prev || b <= a { return Ok(None); }
        let start = a - headerSize;
        let end = b - headerSize;
        if start < 0 || end > file.packedSize { return Ok(None); }
        let chunk = if remain > cbs { cbs } else { remain };
        blocks.push((start as usize, (end - start) as usize, chunk as usize));
        prev = b;
        remain -= chunk;
    }
    if prev != headerSize + file.packedSize || remain != 0 { return Ok(None); }
    Ok(Some(blocks))
}

impl Binary_Pck {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Pck));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Pck {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            source.setFiles(Some(Vec::new()));
            let Some(r) = r else { return Err(Error::new(ErrorKind::Unsupported, "UPackage isn't ported")); };
            let exports = UPackage::createLoader(r, &source.base.game)?;
            let files = exports.into_iter().map(|item| Arc::new(FileSource {
                path: item.objectName,
                offset: item.serialOffset,
                fileSize: item.serialSize,
                packedSize: item.packedSize,
                compressed: item.compressed,
                flags: item.flags,
                tag: match item.method { Some(s) => Tag::Str(s), None => Tag::None },
                ..Default::default()
            })).collect();
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let Some(r) = r else { return Err(Error::new(ErrorKind::Unsupported, "UPackage isn't ported")); };
            if file.packedSize < 0 { return Err(Error::new(ErrorKind::InvalidData, "pak index")); }
            r.seek(SeekFrom::Start(file.offset as u64))?;
            let mut data = r.readBytes(file.packedSize as usize)?;
            if file.flags & 1 != 0 { data = decrypt(&source.base.game, &data)?; }
            let method = if let Tag::Str(s) = &file.tag { if s.is_empty() { None } else { Some(s.as_str()) } } else { None };
            if method.is_none() {
                if file.compressed != 0 { return Err(Error::new(ErrorKind::Unsupported, "NotImplementedException")); }
                return Ok(Some(Box::new(std::io::Cursor::new(data)) as Stream));
            }
            let method = method.unwrap();
            if method == "Zlib" {
                if let Some(blocks) = pakBlocks(r, file)? {
                    let mut output = vec![0u8; file.fileSize as usize];
                    let mut pos = 0usize;
                    for (start, len, chunk) in blocks {
                        let mut c = std::io::Cursor::new(&data[start..start + len]);
                        let part = c.decompressZlib(len as i32, chunk as i32, false)?;
                        if part.len() != chunk { return Err(Error::new(ErrorKind::InvalidData, "pak block")); }
                        output[pos..pos + chunk].copy_from_slice(&part);
                        pos += chunk;
                    }
                    return Ok(Some(Box::new(std::io::Cursor::new(output)) as Stream));
                }
                let mut c = std::io::Cursor::new(data);
                let out = c.decompressZlib(file.packedSize as i32, file.fileSize as i32, false)?;
                return Ok(Some(Box::new(std::io::Cursor::new(out)) as Stream));
            }
            Err(Error::new(ErrorKind::Unsupported, "NotImplementedException"))
        })
    }

    fn writeData<'a>(&'a self, _source: &'a BinaryArchive, _w: Option<&'a mut dyn Write>, _file: &'a Arc<FileSource>, _data: Stream, _option: &'a Tag) -> Task<'a, ()> {
        Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "NotImplementedException")) })
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use sha1::{Digest, Sha1};
    use aes::Aes256;
    use aes::cipher::{BlockEncrypt, KeyInit, generic_array::GenericArray};
    use gamex::binary::{getResult, BinaryArchive, BinaryState};
    use gamex::family::FamilyGame;
    use openx_vfx::vfx::DirectoryFileSystem;
    use std::io::Cursor;

    fn fstring(s: &str) -> Vec<u8> {
        let mut v = Vec::new();
        v.extend_from_slice(&((s.len() + 1) as i32).to_le_bytes());
        v.extend_from_slice(s.as_bytes());
        v.push(0);
        v
    }
    fn stored(offset: u32, size: u32, enc: bool) -> Vec<u8> {
        let mut flags = 0xE0000000u32;
        if enc { flags |= 0x00400000; }
        let mut v = Vec::new();
        v.extend_from_slice(&flags.to_le_bytes());
        v.extend_from_slice(&offset.to_le_bytes());
        v.extend_from_slice(&size.to_le_bytes());
        v
    }
    fn pad16(mut v: Vec<u8>) -> Vec<u8> { while v.len() % 16 != 0 { v.push(0); } v }
    fn sha(data: &[u8]) -> [u8; 20] { let d = Sha1::digest(data); let mut o = [0u8; 20]; o.copy_from_slice(d.as_slice()); o }
    fn encrypt(key: &[u8], data: &[u8]) -> Vec<u8> {
        let cipher = Aes256::new(GenericArray::from_slice(key));
        let mut buf = data.to_vec();
        for chunk in buf.chunks_mut(16) { cipher.encrypt_block(GenericArray::from_mut_slice(chunk)); }
        buf
    }
    fn makeIndex(dirOff: i64, dirSize: i64, dirHash: &[u8], encoded: &[u8]) -> Vec<u8> {
        let mut v = Vec::new();
        v.extend(fstring("../../../"));
        v.extend_from_slice(&2i32.to_le_bytes());
        v.extend_from_slice(&0u64.to_le_bytes());
        v.extend_from_slice(&0i32.to_le_bytes());
        v.extend_from_slice(&1i32.to_le_bytes());
        v.extend_from_slice(&dirOff.to_le_bytes());
        v.extend_from_slice(&dirSize.to_le_bytes());
        v.extend_from_slice(dirHash);
        v.extend_from_slice(&(encoded.len() as i32).to_le_bytes());
        v.extend_from_slice(encoded);
        v.extend_from_slice(&0i32.to_le_bytes());
        pad16(v)
    }
    fn archive(key: &[u8]) -> BinaryArchive {
        let mut game = FamilyGame::default();
        game.key = Tag::Bytes(key.to_vec());
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), Arc::new(game), None, Some("a.pak"), Tag::None);
        BinaryArchive::new(None, state, Some(Binary_Pck::current()))
    }
    fn samplePak(key: &[u8]) -> Vec<u8> {
        let plain = b"hello";
        let secret = b"secret-message!!";
        let mut body = vec![0u8; 53];
        body.extend_from_slice(plain);
        let off1 = body.len() as u32;
        body.extend_from_slice(&[0u8; 53]);
        body.extend(encrypt(key, secret));
        let mut encoded = stored(0, plain.len() as u32, false);
        let loc2 = encoded.len() as i32;
        encoded.extend(stored(off1, secret.len() as u32, true));
        let mut dir = Vec::new();
        dir.extend_from_slice(&1i32.to_le_bytes());
        dir.extend(fstring("/"));
        dir.extend_from_slice(&2i32.to_le_bytes());
        dir.extend(fstring("plain.txt"));
        dir.extend_from_slice(&0i32.to_le_bytes());
        dir.extend(fstring("secret.txt"));
        dir.extend_from_slice(&loc2.to_le_bytes());
        let dir = pad16(dir);
        let dirHash = sha(&dir);
        let indexLen = makeIndex(0, dir.len() as i64, &dirHash, &encoded).len();
        let indexOff = body.len() as i64;
        let dirOff = indexOff + indexLen as i64;
        let index = makeIndex(dirOff, dir.len() as i64, &dirHash, &encoded);
        let indexHash = sha(&index);
        let mut file = body;
        file.extend(encrypt(key, &index));
        file.extend(encrypt(key, &dir));
        file.extend_from_slice(&[0u8; 16]);
        file.push(1);
        file.extend_from_slice(&0x5A6F12E1u32.to_le_bytes());
        file.extend_from_slice(&11i32.to_le_bytes());
        file.extend_from_slice(&indexOff.to_le_bytes());
        file.extend_from_slice(&(index.len() as i64).to_le_bytes());
        file.extend_from_slice(&indexHash);
        file.extend_from_slice(&[0u8; 160]);
        file
    }
    fn readAll(stream: &mut Stream) -> Vec<u8> { let mut v = Vec::new(); stream.read_to_end(&mut v).unwrap(); v }

    #[test]
    fn pckAssignsNoFilesAndFailsOnUPackage() {
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), FamilyGame::empty(), None, Some("a.pck"), Tag::None);
        let arc = BinaryArchive::new(None, state, Some(Binary_Pck::current()));
        let err = getResult(Binary_Pck.read(&arc, None, &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("UPackage"), "{err}");
        assert!(arc.files().unwrap().is_empty());
        let err = getResult(Binary_Pck.writeData(&arc, None, &Arc::new(FileSource::default()), Box::new(std::io::Cursor::new(Vec::<u8>::new())), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("NotImplementedException"), "{err}");
    }

    #[test]
    fn shortBufferStillSaysUPackage() {
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), FamilyGame::empty(), None, Some("a.pak"), Tag::None);
        let arc = BinaryArchive::new(None, state, Some(Binary_Pck::current()));
        let mut cursor = Cursor::new(vec![0u8; 16]);
        let err = getResult(Binary_Pck.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("UPackage"), "{err}");
        assert!(arc.files().unwrap().is_empty());
    }

    #[test]
    fn encryptedPakUsesGameKey() {
        let key = [0x3Fu8; 32];
        let pak = samplePak(&key);
        let arc = archive(&key);
        let mut cursor = Cursor::new(pak.clone());
        getResult(Binary_Pck.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files.len(), 2);
        assert_eq!(files[0].path, "plain.txt");
        assert_eq!(files[0].offset, 53);
        assert_eq!(files[0].fileSize, 5);
        assert_eq!(files[0].flags, 0);
        assert_eq!(files[1].path, "secret.txt");
        assert_eq!(files[1].offset, 111);
        assert_eq!(files[1].fileSize, 16);
        assert_eq!(files[1].flags, 1);
        let mut plain = getResult(Binary_Pck.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
        assert_eq!(readAll(&mut plain), b"hello");
        let mut secret = getResult(Binary_Pck.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[1], &Tag::None)).unwrap().unwrap();
        assert_eq!(readAll(&mut secret), b"secret-message!!");

        let wrong = archive(&[0u8; 32]);
        let mut cursor = Cursor::new(pak);
        let err = getResult(Binary_Pck.read(&wrong, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("pak index hash"), "{err}");
    }

    #[test]
    fn mythforcePakListsTheUproject() {
        let path = r"G:\SteamLibrary\steamapps\common\MythForce\MythForce\Content\Paks\pakchunk0-Windows.pak";
        if !std::path::Path::new(path).is_file() { return; }
        let key = [0x3F, 0xF0, 0xE5, 0x8E, 0x1A, 0xD2, 0xB7, 0x27, 0xA3, 0xB0, 0xD7, 0x4A, 0xA6, 0xE1, 0x48, 0x44, 0xDE, 0xD2, 0xB2, 0x13, 0xF3, 0x5B, 0xE6, 0x01, 0x6F, 0x96, 0xDD, 0x43, 0xFD, 0x7D, 0x14, 0x21];
        let arc = archive(&key);
        let mut file = std::fs::File::open(path).unwrap();
        getResult(Binary_Pck.read(&arc, Some(&mut file as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files.len(), 4359);
        let up = files.iter().find(|f| f.path == "MythForce/MythForce.uproject").unwrap();
        assert_eq!(up.offset, 73);
        assert_eq!(up.fileSize, 6757);
        assert_eq!(up.packedSize, 1624);
        assert_eq!(up.flags, 0);
        assert_eq!(up.tag, Tag::Str("Oodle".into()));
        let mut hdr = [0u8; 73];
        file.seek(SeekFrom::Start(0)).unwrap();
        file.read_exact(&mut hdr).unwrap();
        assert_eq!(i64::from_le_bytes(hdr[0..8].try_into().unwrap()), 0);
        assert_eq!(i64::from_le_bytes(hdr[8..16].try_into().unwrap()), 1624);
        assert_eq!(i64::from_le_bytes(hdr[16..24].try_into().unwrap()), 6757);
        assert_eq!(u32::from_le_bytes(hdr[24..28].try_into().unwrap()), 1);
        assert_eq!(i32::from_le_bytes(hdr[48..52].try_into().unwrap()), 1);
        assert_eq!(i64::from_le_bytes(hdr[52..60].try_into().unwrap()), 73);
        assert_eq!(i64::from_le_bytes(hdr[60..68].try_into().unwrap()), 1697);
        assert_eq!(hdr[68], 0);
        assert_eq!(u32::from_le_bytes(hdr[69..73].try_into().unwrap()), 6757);
    }
}
