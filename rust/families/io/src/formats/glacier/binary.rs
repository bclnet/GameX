// PORT-SOURCE: Families/GameX.IO/Formats/Glacier/Binary.cs
// PORT-SHA: b23f10e00f15bf5f
// PORT-STATUS: done
//
// Glacier 2 header library. Magic BILH. A chunk names a resource id.
// The body is runtime/{folder}/{md5}.ext and is not read while listing.

use std::io::{self, Error, ErrorKind, Read, Seek, SeekFrom};
use std::path::Path;
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{directoryName, fileName, FileSource, Tag};
use md5::{Digest, Md5};
use openx_vfx::vfx::VfsRead;

// #region Binary_IO

pub struct Binary_IO;

impl Binary_IO {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_IO));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_IO {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            source.setFiles(Some(load(source, r)?));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let path = file.tag.asStr().unwrap_or("");
            if path.is_empty() { return Err(Error::new(ErrorKind::NotFound, "Binary_IO: missing")); }
            if Path::new(path).is_file() {
                return Ok(Some(Box::new(std::fs::File::open(path)?) as Stream));
            }
            if let Some(stream) = source.base.vfx.openOwned(path) { return Ok(Some(stream)); }
            Err(Error::new(ErrorKind::NotFound, format!("Binary_IO: {path}")))
        })
    }
}

fn load(source: &BinaryArchive, r: &mut dyn VfsRead) -> io::Result<Vec<Arc<FileSource>>> {
    let length = streamLen(r)?;
    if length < 4 { return Err(bad("Binary_IO: bad magic")); }
    let magic = readAt(r, 0, 4)?;
    if magic.as_slice() != b"BILH" {
        let hex = u32::from_le_bytes(magic[0..4].try_into().unwrap());
        return Err(bad(format!("Binary_IO: bad magic {hex:08X}")));
    }
    if length < 24 { return Err(bad("Binary_IO: bad magic")); }
    let head = readAt(r, 4, 20)?;
    let refSize = u32::from_le_bytes(head[0..4].try_into().unwrap()) as u64;
    if refSize > length { return Err(bad("Binary_IO: bad magic")); }
    let table = 24u64 + refSize + 0x30;
    if table + 4 > length { return Err(bad("Binary_IO: bad magic")); }
    let count = i32::from_le_bytes(readAt(r, table, 4)?.try_into().unwrap());
    if count < 0 { return Err(bad("Binary_IO: bad magic")); }
    let rows = table + 4;
    let span = (count as u64).checked_mul(0x50).ok_or_else(|| bad("Binary_IO: bad magic"))?;
    if rows + span > length { return Err(bad("Binary_IO: bad magic")); }
    let root = runtimeRoot(&source.base.binPath);
    let mut files = Vec::with_capacity(count as usize);
    for i in 0..count {
        let pos = rows + (i as u64) * 0x50 + 4;
        let rel = u32::from_le_bytes(readAt(r, pos, 4)?.try_into().unwrap());
        let at = pos + rel as u64;
        if at < 4 || at > length { return Err(bad("Binary_IO: bad magic")); }
        let len = i32::from_le_bytes(readAt(r, at - 4, 4)?.try_into().unwrap());
        if len < 1 { return Err(bad("Binary_IO: bad magic")); }
        let n = (len as u64) - 1;
        if at + n > length { return Err(bad("Binary_IO: bad magic")); }
        let raw = readAt(r, at, n as usize)?;
        if raw.len() as u64 != n { return Err(bad("Binary_IO: bad magic")); }
        let name = String::from_utf8(raw).map_err(|_| bad("Binary_IO: bad magic"))?;
        let body = bodyPath(&root, &source.base.binPath, &name);
        let size = if Path::new(&body).is_file() { std::fs::metadata(&body).map(|m| m.len() as i64).unwrap_or(0) } else { 0 };
        files.push(Arc::new(FileSource { id: i, path: name, fileSize: size, packedSize: size, tag: Tag::Str(body), ..Default::default() }));
    }
    Ok(files)
}

fn runtimeRoot(binPath: &str) -> String {
    let mut dir = directoryName(binPath).to_string();
    loop {
        if fileName(&dir).eq_ignore_ascii_case("runtime") { return dir; }
        let parent = directoryName(&dir);
        if parent.is_empty() || parent == dir { break; }
        dir = parent.to_string();
    }
    directoryName(binPath).to_string()
}

fn bodyPath(runtime: &str, binPath: &str, name: &str) -> String {
    let id = name.to_ascii_lowercase();
    let dot = id.rfind('.');
    let colon = id.find(':');
    let (Some(dot), Some(colon)) = (dot, colon) else { return join(directoryName(binPath), name); };
    let ext = &id[dot + 1..];
    let q = id.find('?');
    let bracket = id.find(']');
    let folder = if q.is_some_and(|q| colon < q) { &id[colon + 1..q.unwrap()] }
        else if bracket.is_some_and(|b| b > colon) { &id[colon + 1..bracket.unwrap()] }
        else { "" };
    let stem = &id[..=dot];
    let mut path = std::path::PathBuf::from(runtime);
    for part in folder.split(['/', '\\']) {
        if !part.is_empty() { path.push(part); }
    }
    path.push(format!("{}.{}", md5Hex(stem), ext));
    path.to_string_lossy().into_owned()
}

fn md5Hex(text: &str) -> String {
    Md5::digest(text.as_bytes()).iter().map(|b| format!("{b:02X}")).collect()
}

fn join(dir: &str, name: &str) -> String {
    if dir.is_empty() { return name.to_string(); }
    let sep = if dir.contains('\\') { '\\' } else { '/' };
    format!("{dir}{sep}{name}")
}

fn bad(msg: impl Into<String>) -> Error { Error::new(ErrorKind::InvalidData, msg.into()) }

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
    use std::io::Cursor;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::FamilyGame;
    use openx_vfx::vfx::DirectoryFileSystem;

    fn archive(path: &str) -> Arc<BinaryArchive> {
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), FamilyGame::empty(), None, Some(path), Tag::None);
        newArchive(BinaryArchive::new(None, state, Some(Binary_IO::current())))
    }

    fn putU32(buf: &mut Vec<u8>, v: u32) { buf.extend_from_slice(&v.to_le_bytes()); }

    fn synthetic(name: &str) -> Vec<u8> {
        let mut out = Vec::new();
        out.extend_from_slice(b"BILH");
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        putU32(&mut out, 0);
        out.extend_from_slice(&[0u8; 0x30]);
        putU32(&mut out, 1);
        let pos = out.len() as u32 + 4;
        putU32(&mut out, 0);
        let stringAt = out.len() as u32 + 0x50;
        putU32(&mut out, stringAt - pos);
        out.extend_from_slice(&[0u8; 0x48]);
        putU32(&mut out, name.len() as u32 + 1);
        out.extend_from_slice(name.as_bytes());
        out.push(0);
        out
    }

    fn openBytes(path: &str, bytes: Vec<u8>) -> io::Result<(Arc<BinaryArchive>, Vec<Arc<FileSource>>)> {
        let binary = Binary_IO::current();
        let arc = archive(path);
        let mut cursor = Cursor::new(bytes);
        getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None))?;
        let files = arc.files().unwrap_or_default();
        Ok((arc, files))
    }

    #[test]
    fn badMagicThrows() {
        let binary = Binary_IO::current();
        let arc = archive("a.pc_headerlib");
        let mut cursor = Cursor::new(b"PK\x03\x04".to_vec());
        let err = getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("bad magic"), "{err}");
        cursor = Cursor::new(vec![0u8; 2]);
        let err = getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("bad magic"), "{err}");
    }

    #[test]
    fn listsOneNameAndReadsFourBodyBytes() {
        let name = "[[assembly:/x/y.z].pc_foo](0001).pc_resourcelib";
        let dir = std::env::temp_dir().join("gamex-io-header");
        let _ = std::fs::remove_dir_all(&dir);
        let header = dir.join("h.pc_headerlib");
        let headerPath = header.to_string_lossy().into_owned();
        let body = bodyPath(&runtimeRoot(&headerPath), &headerPath, name);
        std::fs::create_dir_all(Path::new(&body).parent().unwrap()).unwrap();
        std::fs::write(&body, b"BILRbody-not-the-whole-archive").unwrap();
        let (arc, files) = openBytes(&headerPath, synthetic(name)).unwrap();
        assert_eq!(files.len(), 1);
        assert_eq!(files[0].path, name);
        assert_eq!(files[0].fileSize, b"BILRbody-not-the-whole-archive".len() as i64);
        let binary = Binary_IO::current();
        let mut cursor = Cursor::new(Vec::<u8>::new());
        let mut data = getResult(binary.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
        let mut got = [0u8; 4];
        data.read_exact(&mut got).unwrap();
        assert_eq!(&got, b"BILR");
        let _ = std::fs::remove_dir_all(&dir);
    }

    #[test]
    fn absolutionHeaderListsAndDoesNotReadTheBody() {
        let small = r"G:\GogLibrary\Hitman Absolution\runtime\common\globalresources.ini\3133BD95C91CCB418964E1B8BA3BB23D.pc_headerlib";
        let layout = r"G:\GogLibrary\Hitman Absolution\runtime\common\pc.layoutconfig\00817307E7410CF9A5DBD7D8625F1B32.pc_headerlib";
        if Path::new(small).is_file() {
            let binary = Binary_IO::current();
            let arc = archive(small);
            let mut file = std::fs::File::open(small).unwrap();
            getResult(binary.read(&arc, Some(&mut file as &mut dyn VfsRead), &Tag::None)).unwrap();
            let files = arc.files().unwrap_or_default();
            assert_eq!(files.len(), 1);
            assert!(files[0].path.starts_with("[[assembly:/common/globalresources.ini]"), "{}", files[0].path);
            assert!(files[0].fileSize > 1_000_000, "{}", files[0].fileSize);
            let mut body = getResult(binary.readData(&arc, Some(&mut file as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
            let mut got = [0u8; 4];
            body.read_exact(&mut got).unwrap();
            assert_eq!(&got, b"BILR");
        }
        if Path::new(layout).is_file() {
            let binary = Binary_IO::current();
            let arc = archive(layout);
            let mut file = std::fs::File::open(layout).unwrap();
            getResult(binary.read(&arc, Some(&mut file as &mut dyn VfsRead), &Tag::None)).unwrap();
            let files = arc.files().unwrap_or_default();
            assert_eq!(files.len(), 2478);
            assert!(files[0].path.contains("pc.layoutconfig"), "{}", files[0].path);
            assert!(files.iter().all(|f| f.fileSize > 0));
        }
    }
}
