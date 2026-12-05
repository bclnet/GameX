// PORT-SOURCE: Families/GameX.RenderWare/Formats/RenderWare/Binary.cs
// PORT-SHA: fdf742996ae9f35e
// PORT-STATUS: done
//
// GTA III / Vice City version 1 is the directory-at-end form: the sibling .dir has no header and is read to its last byte.
// San Andreas version 2 starts with VER2, then the count, then the entries. A sector is 2048 bytes.
// Bad magic or a short directory throws. readData returns one entry and does not read the rest of the img.

use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::path::Path;
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;

const SECTOR: u64 = 2048;

// #region Binary_RenderWare

pub struct Binary_RenderWare;

impl Binary_RenderWare {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_RenderWare));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_RenderWare {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            if length < 4 { return Err(badMagic()); }
            let magic = take(r, 4).map_err(|_| badMagic())?;
            let files = if magic.as_slice() == b"VER2" { readVer2(r, length)? } else { readDir(source, length)? };
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            let size = file.packedSize;
            if file.offset < 0 || size < 0 || size > i32::MAX as i64 || file.offset as u64 > length || size as u64 > length - file.offset as u64 {
                return Err(shortDirectory());
            }
            r.seek(SeekFrom::Start(file.offset as u64))?;
            let buf = take(r, size as usize)?;
            Ok(Some(Box::new(Cursor::new(buf)) as Stream))
        })
    }
}

fn readVer2(r: &mut dyn VfsRead, length: u64) -> io::Result<Vec<Arc<FileSource>>> {
    if length < 8 { return Err(shortDirectory()); }
    let count = readU32(r)?;
    if count > i32::MAX as u32 || 8 + count as u64 * 32 > length { return Err(shortDirectory()); }
    let mut files = Vec::with_capacity(count as usize);
    for i in 0..count {
        let offset = readU32(r)?;
        let streaming = readU16(r)?;
        let stored = readU16(r)?;
        let name = take(r, 24)?;
        let storedSectors = if stored != 0 { stored } else { streaming };
        let logicalSectors = if streaming != 0 { streaming } else { stored };
        files.push(entry(i as i32, &name, offset, logicalSectors, storedSectors, length)?);
    }
    Ok(files)
}

fn readDir(source: &BinaryArchive, imgLength: u64) -> io::Result<Vec<Arc<FileSource>>> {
    let path = dirOf(&source.base.binPath).ok_or_else(badMagic)?;
    let bytes = if Path::new(&path).is_file() {
        std::fs::read(&path)?
    } else if source.base.vfx.fileExists(&path) {
        let mut s = source.base.vfx.open(&path).ok_or_else(badMagic)?;
        let mut buf = Vec::new();
        s.read_to_end(&mut buf)?;
        buf
    } else {
        return Err(badMagic());
    };
    let length = bytes.len() as u64;
    if length == 0 || length % 32 != 0 || length / 32 > i32::MAX as u64 { return Err(shortDirectory()); }
    let count = (length / 32) as usize;
    let mut r = Cursor::new(bytes);
    let mut files = Vec::with_capacity(count);
    for i in 0..count {
        let offset = readU32(&mut r)?;
        let size = readU32(&mut r)?;
        let name = take(&mut r, 24)?;
        files.push(entry(i as i32, &name, offset, size, size, imgLength)?);
    }
    Ok(files)
}

fn entry(id: i32, name: &[u8], sector: u32, logical: u32, stored: u32, imgLength: u64) -> io::Result<Arc<FileSource>> {
    let offset = sector as u64 * SECTOR;
    let packed = stored as u64 * SECTOR;
    if offset > imgLength || packed > imgLength - offset { return Err(shortDirectory()); }
    Ok(Arc::new(FileSource {
        id,
        path: nameOf(name),
        offset: offset as i64,
        fileSize: logical as u64 as i64 * SECTOR as i64,
        packedSize: packed as i64,
        ..Default::default()
    }))
}

fn nameOf(raw: &[u8]) -> String {
    let n = raw.iter().position(|b| *b == 0).unwrap_or(raw.len());
    raw[..n].iter().map(|b| if *b < 128 { *b as char } else { '?' }).collect()
}

fn dirOf(path: &str) -> Option<String> {
    if path.is_empty() { return None; }
    let sep = path.rfind(['/', '\\']).map(|i| i + 1).unwrap_or(0);
    let name = &path[sep..];
    let stem = match name.rfind('.') { Some(dot) => &name[..dot], None => name };
    Some(format!("{}{stem}.dir", &path[..sep]))
}

fn readU16(r: &mut dyn VfsRead) -> io::Result<u32> {
    let b = take(r, 2)?;
    Ok(u16::from_le_bytes([b[0], b[1]]) as u32)
}

fn readU32(r: &mut dyn VfsRead) -> io::Result<u32> {
    let b = take(r, 4)?;
    Ok(u32::from_le_bytes([b[0], b[1], b[2], b[3]]))
}

fn take(r: &mut dyn VfsRead, n: usize) -> io::Result<Vec<u8>> {
    let mut buf = vec![0u8; n];
    r.read_exact(&mut buf).map_err(|_| shortDirectory())?;
    Ok(buf)
}

fn streamLen(r: &mut dyn VfsRead) -> io::Result<u64> {
    let pos = r.stream_position()?;
    let end = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(end)
}

fn badMagic() -> Error { Error::new(ErrorKind::InvalidData, "Binary_RenderWare: bad magic") }
fn shortDirectory() -> Error { Error::new(ErrorKind::InvalidData, "Binary_RenderWare: short directory") }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::cell::Cell;
    use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
    use std::path::Path;
    use std::rc::Rc;
    use gamex::binary::{getResult, BinaryState};
    use gamex::family::FamilyGame;
    use gamex::meta::Tag;
    use openx_vfx::vfx::{DirectoryFileSystem, FileSystem, VirtualFileSystem};

    fn archive(path: &str) -> BinaryArchive {
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), FamilyGame::empty(), None, Some(path), Tag::None);
        BinaryArchive::new(None, state, Some(Binary_RenderWare::current()))
    }

    fn readArchive(arc: &BinaryArchive, img: &mut dyn VfsRead) -> io::Result<()> {
        getResult(Binary_RenderWare.read(arc, Some(img), &Tag::None))
    }

    struct Limited {
        len: u64,
        pos: u64,
        head: Vec<u8>,
        reads: Rc<Cell<u64>>,
    }

    impl Read for Limited {
        fn read(&mut self, buf: &mut [u8]) -> io::Result<usize> {
            if self.pos >= self.head.len() as u64 { return Err(Error::new(ErrorKind::InvalidData, "img body")); }
            let n = std::cmp::min(buf.len(), self.head.len() - self.pos as usize);
            buf[..n].copy_from_slice(&self.head[self.pos as usize..self.pos as usize + n]);
            self.pos += n as u64;
            self.reads.set(self.reads.get() + n as u64);
            Ok(n)
        }
    }

    impl Seek for Limited {
        fn seek(&mut self, pos: SeekFrom) -> io::Result<u64> {
            let next = match pos {
                SeekFrom::Start(n) => n as i64,
                SeekFrom::End(n) => self.len as i64 + n,
                SeekFrom::Current(n) => self.pos as i64 + n,
            };
            if next < 0 { return Err(Error::new(ErrorKind::InvalidInput, "seek")); }
            self.pos = next as u64;
            Ok(self.pos)
        }
    }

    fn dirRecord(sector: u32, size: u32, name: &str) -> Vec<u8> {
        let mut raw = vec![0u8; 32];
        raw[0..4].copy_from_slice(&sector.to_le_bytes());
        raw[4..8].copy_from_slice(&size.to_le_bytes());
        raw[8..8 + name.len()].copy_from_slice(name.as_bytes());
        raw
    }

    #[test]
    fn ver2ListsTheDirectoryAndReadsOneEntry() {
        let mut img = vec![0u8; 3 * 2048];
        img[0..4].copy_from_slice(b"VER2");
        img[4..8].copy_from_slice(&2u32.to_le_bytes());
        let mut e0 = dirRecord(1, 1, "a.dff");
        // version 2 stores two uint16 sizes after the offset. Rewrite bytes 4..8.
        e0[4..6].copy_from_slice(&1u16.to_le_bytes());
        e0[6..8].copy_from_slice(&1u16.to_le_bytes());
        let mut e1 = dirRecord(2, 0, "b.txd");
        e1[4..6].copy_from_slice(&2u16.to_le_bytes());
        e1[6..8].copy_from_slice(&1u16.to_le_bytes());
        img[8..40].copy_from_slice(&e0);
        img[40..72].copy_from_slice(&e1);
        img[2048..2052].copy_from_slice(b"AAAA");
        img[4096..4100].copy_from_slice(b"BBBB");
        let reads = Rc::new(Cell::new(0u64));
        let mut cursor = Count { inner: Cursor::new(img), reads: reads.clone() };
        let arc = archive("ver2.img");
        readArchive(&arc, &mut cursor).unwrap();
        assert_eq!(cursor.stream_position().unwrap(), 72);
        assert_eq!(reads.get(), 72);
        let files = arc.files().unwrap();
        assert_eq!(files.len(), 2);
        assert_eq!(files[0].path, "a.dff");
        assert_eq!(files[0].offset, 2048);
        assert_eq!(files[0].fileSize, 2048);
        assert_eq!(files[0].packedSize, 2048);
        assert_eq!(files[1].path, "b.txd");
        assert_eq!(files[1].fileSize, 4096);
        assert_eq!(files[1].packedSize, 2048);
        let mut body = getResult(Binary_RenderWare.readData(&arc, Some(&mut cursor as &mut dyn VfsRead), &files[1], &Tag::None)).unwrap().unwrap();
        let mut got = Vec::new();
        body.read_to_end(&mut got).unwrap();
        assert_eq!(got.len(), 2048);
        assert_eq!(&got[..4], b"BBBB");
        assert!(reads.get() < 72 + 2048 + 64);
    }

    #[test]
    fn ver2ZeroCountIsEmpty() {
        let img = b"VER2\0\0\0\0".to_vec();
        let arc = archive("empty.img");
        let mut cursor = Cursor::new(img);
        readArchive(&arc, &mut cursor).unwrap();
        assert!(arc.files().unwrap().is_empty());
    }

    #[test]
    fn version1ReadsTheSiblingDirAndNotTheImgBody() {
        let dir = std::env::temp_dir().join("gamex-renderware-v1");
        let _ = std::fs::create_dir_all(&dir);
        let imgPath = dir.join("pack.img");
        let dirPath = dir.join("pack.dir");
        std::fs::write(&dirPath, dirRecord(0, 1, "radar.txd")).unwrap();
        let reads = Rc::new(Cell::new(0u64));
        let mut img = Limited { len: 327487488, pos: 0, head: b"XXXX".to_vec(), reads: reads.clone() };
        let arc = archive(&imgPath.to_string_lossy());
        readArchive(&arc, &mut img).unwrap();
        assert_eq!(reads.get(), 4);
        assert_eq!(img.pos, 4);
        let files = arc.files().unwrap();
        assert_eq!(files.len(), 1);
        assert_eq!(files[0].path, "radar.txd");
        assert_eq!(files[0].offset, 0);
        assert_eq!(files[0].packedSize, 2048);
        let _ = std::fs::remove_file(&dirPath);
        let _ = std::fs::remove_file(&imgPath);
    }

    #[test]
    fn version1OpensTheDirThroughTheVfs() {
        let mut record = dirRecord(0, 1, "x.dff");
        record[8] = 0xE9;
        let mut files = std::collections::HashMap::new();
        files.insert("C:/no/such/models/gta3.dir".to_string(), record);
        let mut arc = archive("C:/no/such/models/gta3.img");
        arc.base.vfx = Arc::new(VirtualFileSystem::new(files));
        let mut img = Cursor::new(vec![b'X'; 2048]);
        readArchive(&arc, &mut img).unwrap();
        assert_eq!(arc.files().unwrap()[0].path, "?.dff");
        assert_eq!(img.stream_position().unwrap(), 4);
    }

    #[test]
    fn badMagicAndAShortDirectoryThrow() {
        let arc = archive("C:/no/missing.img");
        let mut short = Cursor::new(vec![1u8, 2, 3]);
        let err = readArchive(&arc, &mut short).unwrap_err();
        assert!(err.to_string().contains("bad magic"), "{err}");
        let mut bare = Cursor::new(b"XXXX".to_vec());
        let err = readArchive(&arc, &mut bare).unwrap_err();
        assert!(err.to_string().contains("bad magic"), "{err}");
        let mut ver2 = Cursor::new(b"VER2".to_vec());
        let err = readArchive(&arc, &mut ver2).unwrap_err();
        assert!(err.to_string().contains("short directory"), "{err}");
        let mut cut = b"VER2".to_vec();
        cut.extend(&1u32.to_le_bytes());
        cut.extend(std::iter::repeat(0u8).take(16));
        let mut cut = Cursor::new(cut);
        let err = readArchive(&arc, &mut cut).unwrap_err();
        assert!(err.to_string().contains("short directory"), "{err}");
        let dir = std::env::temp_dir().join("gamex-renderware-short");
        let _ = std::fs::create_dir_all(&dir);
        let imgPath = dir.join("bad.img");
        let dirPath = dir.join("bad.dir");
        std::fs::write(&dirPath, vec![0u8; 31]).unwrap();
        let mut img = Cursor::new(vec![b'Z'; 64]);
        let arc = archive(&imgPath.to_string_lossy());
        let err = readArchive(&arc, &mut img).unwrap_err();
        assert!(err.to_string().contains("short directory"), "{err}");
        std::fs::write(&dirPath, dirRecord(9, 1, "past.dff")).unwrap();
        let mut img = Cursor::new(vec![b'Z'; 2048]);
        let err = readArchive(&arc, &mut img).unwrap_err();
        assert!(err.to_string().contains("short directory"), "{err}");
        let _ = std::fs::remove_file(&dirPath);
    }

    #[test]
    fn viceCityListsTheDirectory() {
        let root = Path::new(r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City");
        if !root.join(r"models\gta3.img").is_file() { return; }
        let cuts = root.join(r"anim\cuts.img");
        let mut file = std::fs::File::open(&cuts).unwrap();
        let reads = Rc::new(Cell::new(0u64));
        let mut img = Count { inner: &mut file, reads: reads.clone() };
        let arc = archive(&cuts.to_string_lossy());
        readArchive(&arc, &mut img).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files.len(), 148);
        assert_eq!(files[0].path, "ass_1.ifp");
        assert_eq!(files[0].packedSize, 130 * 2048);
        assert_eq!(img.stream_position().unwrap(), 4);
        assert_eq!(reads.get(), 4);
        let mut body = getResult(Binary_RenderWare.readData(&arc, Some(&mut img as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
        let mut got = [0u8; 4];
        body.read_exact(&mut got).unwrap();
        assert_eq!(&got, b"ANPK");
        let gta = root.join(r"models\gta3.img");
        let mut file = std::fs::File::open(&gta).unwrap();
        let reads = Rc::new(Cell::new(0u64));
        let mut img = Count { inner: &mut file, reads: reads.clone() };
        let arc = archive(&gta.to_string_lossy());
        readArchive(&arc, &mut img).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files.len(), 6043);
        assert_eq!(files[0].path, "radar00.txd");
        assert_eq!(files[0].packedSize, 5 * 2048);
        assert_eq!(reads.get(), 4);
        let mut body = getResult(Binary_RenderWare.readData(&arc, Some(&mut img as &mut dyn VfsRead), &files[0], &Tag::None)).unwrap().unwrap();
        let mut got = [0u8; 4];
        body.read_exact(&mut got).unwrap();
        assert_eq!(got[0], 0x16);
        assert!(reads.get() < 4 + 5 * 2048 + 64);
    }

    struct Count<R> {
        inner: R,
        reads: Rc<Cell<u64>>,
    }

    impl<R: Read> Read for Count<R> {
        fn read(&mut self, buf: &mut [u8]) -> io::Result<usize> {
            let n = self.inner.read(buf)?;
            self.reads.set(self.reads.get() + n as u64);
            Ok(n)
        }
    }

    impl<R: Seek> Seek for Count<R> {
        fn seek(&mut self, pos: SeekFrom) -> io::Result<u64> { self.inner.seek(pos) }
    }

    #[test]
    fn aHighByteBecomesAQuestionMark() {
        let mut img = b"VER2".to_vec();
        img.extend(&1u32.to_le_bytes());
        let mut rec = dirRecord(0, 1, "a.dff");
        rec[9] = 0x80;
        img.extend(&rec);
        img.resize(2048, 0);
        let arc = archive("one.img");
        let mut cursor = Cursor::new(img);
        readArchive(&arc, &mut cursor).unwrap();
        assert_eq!(arc.files().unwrap()[0].path, "a?dff");
    }
}
