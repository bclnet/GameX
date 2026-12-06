// PORT-SOURCE: Families/GameX.Embracer/X4A/Formats/4A/Binary.cs
// PORT-SHA: 846cf8cd3b24ddc0
// PORT-STATUS: done
//
// Metro Exodus .vfx, version 3. Compression 1 is a run of LZ4 blocks: uint32 size (including
// this 8-byte header), uint32 raw size, then that many compressed bytes. A later block may
// match back into the bytes already written. Bit 8 marks a folder. A node nobody claims is a root.
// readData reads one entry from the sibling pak. It does not load the pak.

use std::fs::File;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom};
use std::path::{Path, PathBuf};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{directoryName, FileSource, Tag};
use openx_vfx::vfx::VfsRead;

// #region Binary_Vfx

pub struct Binary_Vfx;

impl Binary_Vfx {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Vfx));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Vfx {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            source.setFiles(Some(list(r)?));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let pak = file.tag.asStr().ok_or_else(|| bad("Binary_Vfx: truncated"))?.to_string();
            if file.offset < 0 || file.fileSize < 0 || file.packedSize < 0 || file.fileSize > i32::MAX as i64 || file.packedSize > i32::MAX as i64 {
                return Err(bad("Binary_Vfx: truncated"));
            }
            let fileSize = file.fileSize as usize;
            let packedSize = file.packedSize as usize;
            let mut pakStream = openPak(source, &pak)?;
            let len = streamLen(&mut *pakStream)?;
            if file.offset as u64 > len { return Err(bad("Binary_Vfx: truncated")); }
            pakStream.seek(SeekFrom::Start(file.offset as u64)).map_err(|_| bad("Binary_Vfx: truncated"))?;
            let packed = readExact(&mut *pakStream, packedSize)?;
            let body = if fileSize == packedSize { packed } else { decode(&packed, fileSize)? };
            Ok(Some(Box::new(Cursor::new(body)) as Stream))
        })
    }
}

struct Node {
    folder: bool,
    pak: usize,
    count: usize,
    first: usize,
    offset: i64,
    sizeU: i64,
    sizeC: i64,
    name: String,
}

fn list(r: &mut dyn VfsRead) -> io::Result<Vec<Arc<FileSource>>> {
    r.seek(SeekFrom::Start(0)).map_err(|_| bad("Binary_Vfx: truncated"))?;
    let version = u32(r)?;
    if version != 3 { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Vfx: unknown magic {version:08X}"))); }
    let compression = u32(r)?;
    if compression != 1 { return Err(Error::new(ErrorKind::InvalidData, format!("Binary_Vfx: unknown compression {compression}"))); }
    readCString(r)?;
    readExact(r, 16)?;
    let numPaks = fit(u32(r)?)?;
    let numNodes = fit(u32(r)?)?;
    u32(r)?;
    let mut paks = Vec::with_capacity(numPaks);
    for _ in 0..numPaks {
        paks.push(readCString(r)?);
        let levels = fit(u32(r)?)?;
        for _ in 0..levels { readCString(r)?; }
        u32(r)?;
    }
    let mut nodes = Vec::with_capacity(numNodes);
    for _ in 0..numNodes {
        let flags = u16(r)?;
        if flags & 8 == 0 {
            nodes.push(Node {
                folder: false,
                pak: u16(r)? as usize,
                count: 0,
                first: 0,
                offset: u32(r)? as i64,
                sizeU: u32(r)? as i64,
                sizeC: u32(r)? as i64,
                name: readXor(r)?,
            });
        }
        else {
            nodes.push(Node {
                folder: true,
                pak: 0,
                count: u16(r)? as usize,
                first: fit(u32(r)?)?,
                offset: 0,
                sizeU: 0,
                sizeC: 0,
                name: readXor(r)?,
            });
        }
    }
    let mut child = vec![false; nodes.len()];
    for node in &nodes {
        if !node.folder { continue; }
        if node.first + node.count > nodes.len() { return Err(bad("Binary_Vfx: truncated")); }
        for n in 0..node.count { child[node.first + n] = true; }
    }
    let mut files = Vec::new();
    let mut seen = vec![false; nodes.len()];
    for i in 0..nodes.len() {
        if !child[i] { walk(&nodes, &paks, i, "", &mut seen, &mut files)?; }
    }
    Ok(files)
}

fn walk(nodes: &[Node], paks: &[String], index: usize, prefix: &str, seen: &mut [bool], files: &mut Vec<Arc<FileSource>>) -> io::Result<()> {
    if index >= nodes.len() { return Err(bad("Binary_Vfx: truncated")); }
    if seen[index] { return Ok(()); }
    seen[index] = true;
    let folder = nodes[index].folder;
    let name = nodes[index].name.clone();
    let count = nodes[index].count;
    let first = nodes[index].first;
    let pak = nodes[index].pak;
    let offset = nodes[index].offset;
    let sizeU = nodes[index].sizeU;
    let sizeC = nodes[index].sizeC;
    if folder {
        let replaced = name.replace('\\', "/");
        let seg = replaced.trim_matches('/').to_string();
        let next = if seg.is_empty() { prefix.to_string() } else if prefix.is_empty() { format!("{seg}/") } else { format!("{prefix}{seg}/") };
        for n in 0..count { walk(nodes, paks, first + n, &next, seen, files)?; }
    }
    else {
        if pak >= paks.len() { return Err(bad("Binary_Vfx: truncated")); }
        files.push(Arc::new(FileSource {
            id: index as i32,
            path: format!("{prefix}{}", name.replace('\\', "/")),
            offset,
            fileSize: sizeU,
            packedSize: sizeC,
            compressed: if sizeU == sizeC { 0 } else { 1 },
            tag: Tag::Str(paks[pak].clone()),
            ..Default::default()
        }));
    }
    Ok(())
}

// The pak sits beside the index. An absolute path is opened as a file. The archive filesystem is the fallback.
fn openPak<'a>(source: &'a BinaryArchive, pak: &str) -> io::Result<Box<dyn VfsRead + 'a>> {
    let dir = directoryName(&source.base.binPath);
    let side = if dir.is_empty() { PathBuf::from(pak) } else { Path::new(dir).join(pak) };
    if side.is_file() { return Ok(Box::new(File::open(&side)?)); }
    let sideText = side.to_string_lossy();
    if let Some(opened) = source.base.vfx.open(sideText.as_ref()) { return Ok(opened); }
    if let Some(opened) = source.base.vfx.open(pak) { return Ok(opened); }
    Err(Error::new(ErrorKind::NotFound, pak.to_string()))
}

fn fit(value: u32) -> io::Result<usize> {
    if value > i32::MAX as u32 { return Err(bad("Binary_Vfx: truncated")); }
    Ok(value as usize)
}

fn u16(r: &mut dyn VfsRead) -> io::Result<u16> {
    let buf = readExact(r, 2)?;
    Ok(u16::from_le_bytes([buf[0], buf[1]]))
}

fn u32(r: &mut dyn VfsRead) -> io::Result<u32> {
    let buf = readExact(r, 4)?;
    Ok(u32::from_le_bytes([buf[0], buf[1], buf[2], buf[3]]))
}

fn readExact(r: &mut dyn VfsRead, n: usize) -> io::Result<Vec<u8>> {
    let mut buf = vec![0u8; n];
    r.read_exact(&mut buf).map_err(|_| bad("Binary_Vfx: truncated"))?;
    Ok(buf)
}

fn readCString(r: &mut dyn VfsRead) -> io::Result<String> {
    let mut raw = Vec::new();
    loop {
        let b = readExact(r, 1)?[0];
        if b == 0 { break; }
        raw.push(b);
    }
    Ok(ascii(&raw))
}

fn readXor(r: &mut dyn VfsRead) -> io::Result<String> {
    let header = u16(r)?;
    let len = (header & 0xFF) as usize;
    let mask = (header >> 8) as u8;
    if len == 0 { return Err(bad("Binary_Vfx: truncated")); }
    let mut raw = readExact(r, len)?;
    let n = len - 1;
    for i in 0..n { raw[i] ^= mask; }
    Ok(ascii(&raw[..n]))
}

fn ascii(raw: &[u8]) -> String {
    raw.iter().map(|&c| if c < 128 { c as char } else { '?' }).collect()
}

fn decode(packed: &[u8], fileSize: usize) -> io::Result<Vec<u8>> {
    let mut dst = vec![0u8; fileSize];
    let mut p = 0usize;
    let mut filled = 0usize;
    while filled < fileSize {
        if p + 8 > packed.len() { return Err(bad("Binary_Vfx: truncated")); }
        let blockSize = u32::from_le_bytes(packed[p..p + 4].try_into().unwrap()) as usize;
        let raw = u32::from_le_bytes(packed[p + 4..p + 8].try_into().unwrap()) as usize;
        if blockSize < 8 || blockSize > i32::MAX as usize || raw > i32::MAX as usize || filled + raw > fileSize { return Err(bad("Binary_Vfx: lz4")); }
        let payload = blockSize - 8;
        if p + blockSize > packed.len() { return Err(bad("Binary_Vfx: truncated")); }
        let used = lz4(&packed[p + 8..p + blockSize], &mut dst, filled, raw)?;
        if used != payload { return Err(bad("Binary_Vfx: lz4")); }
        filled += raw;
        p += blockSize;
    }
    if filled != fileSize || p != packed.len() { return Err(bad("Binary_Vfx: lz4")); }
    Ok(dst)
}

fn lz4(src: &[u8], dst: &mut [u8], dstAt: usize, raw: usize) -> io::Result<usize> {
    let mut i = 0usize;
    let mut o = dstAt;
    let end = dstAt + raw;
    while o < end {
        if i >= src.len() { return Err(bad("Binary_Vfx: lz4")); }
        let token = src[i];
        i += 1;
        let mut lit = (token >> 4) as usize;
        if lit == 15 {
            loop {
                if i >= src.len() { return Err(bad("Binary_Vfx: lz4")); }
                let s = src[i] as usize;
                i += 1;
                lit += s;
                if s != 255 { break; }
            }
        }
        if i + lit > src.len() || o + lit > end { return Err(bad("Binary_Vfx: lz4")); }
        dst[o..o + lit].copy_from_slice(&src[i..i + lit]);
        i += lit;
        o += lit;
        if o == end { break; }
        if i + 2 > src.len() { return Err(bad("Binary_Vfx: lz4")); }
        let offset = u16::from_le_bytes([src[i], src[i + 1]]) as usize;
        i += 2;
        if offset == 0 || offset > o { return Err(bad("Binary_Vfx: lz4")); }
        let mut matchLen = (token & 0x0F) as usize + 4;
        if token & 0x0F == 15 {
            loop {
                if i >= src.len() { return Err(bad("Binary_Vfx: lz4")); }
                let s = src[i] as usize;
                i += 1;
                matchLen += s;
                if s != 255 { break; }
            }
        }
        if o + matchLen > end { return Err(bad("Binary_Vfx: lz4")); }
        for _ in 0..matchLen {
            let b = dst[o - offset];
            dst[o] = b;
            o += 1;
        }
    }
    if o != end { return Err(bad("Binary_Vfx: lz4")); }
    Ok(i)
}

fn streamLen(r: &mut dyn VfsRead) -> io::Result<u64> {
    let pos = r.stream_position().map_err(|_| bad("Binary_Vfx: truncated"))?;
    let end = r.seek(SeekFrom::End(0)).map_err(|_| bad("Binary_Vfx: truncated"))?;
    r.seek(SeekFrom::Start(pos)).map_err(|_| bad("Binary_Vfx: truncated"))?;
    Ok(end)
}

fn bad(msg: impl Into<String>) -> Error { Error::new(ErrorKind::InvalidData, msg.into()) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use gamex::binary::{getResult, ArcBinary, BinaryArchive, BinaryState};
    use gamex::family::FamilyGame;
    use openx_vfx::vfx::{DirectoryFileSystem, FileSystem, VfsRead};

    fn archive(path: &str) -> BinaryArchive {
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), FamilyGame::empty(), None, Some(path), Tag::None);
        BinaryArchive::new(None, state, Some(Binary_Vfx::current()))
    }

    fn readAll(stream: &mut Stream) -> Vec<u8> {
        let mut v = Vec::new();
        stream.read_to_end(&mut v).unwrap();
        v
    }

    fn cstr(s: &str) -> Vec<u8> {
        let mut o = s.as_bytes().to_vec();
        o.push(0);
        o
    }

    fn xorName(name: &str) -> Vec<u8> {
        let mask = 0xA9u8;
        let bytes = name.as_bytes();
        let len = bytes.len() + 1;
        let mut o = Vec::new();
        o.extend_from_slice(&(((mask as u16) << 8) | len as u16).to_le_bytes());
        for &c in bytes { o.push(c ^ mask); }
        o.push(mask);
        o
    }

    fn helloPacked() -> Vec<u8> {
        let src = [0x50u8, b'h', b'e', b'l', b'l', b'o'];
        let mut o = Vec::new();
        o.extend_from_slice(&14u32.to_le_bytes());
        o.extend_from_slice(&5u32.to_le_bytes());
        o.extend_from_slice(&src);
        o
    }

    fn sampleIndex() -> Vec<u8> {
        let mut o = Vec::new();
        o.extend_from_slice(&3u32.to_le_bytes());
        o.extend_from_slice(&1u32.to_le_bytes());
        o.extend(cstr("0"));
        o.extend_from_slice(&[0u8; 16]);
        o.extend_from_slice(&1u32.to_le_bytes());
        o.extend_from_slice(&4u32.to_le_bytes());
        o.extend_from_slice(&0u32.to_le_bytes());
        o.extend(cstr("data.vfs0"));
        o.extend_from_slice(&0u32.to_le_bytes());
        o.extend_from_slice(&0u32.to_le_bytes());
        o.extend_from_slice(&8u16.to_le_bytes());
        o.extend_from_slice(&1u16.to_le_bytes());
        o.extend_from_slice(&2u32.to_le_bytes());
        o.extend(xorName("content"));
        o.extend_from_slice(&0x000Cu16.to_le_bytes());
        o.extend_from_slice(&1u16.to_le_bytes());
        o.extend_from_slice(&3u32.to_le_bytes());
        o.extend(xorName("content\\sounds"));
        o.extend_from_slice(&0u16.to_le_bytes());
        o.extend_from_slice(&0u16.to_le_bytes());
        o.extend_from_slice(&0u32.to_le_bytes());
        o.extend_from_slice(&2u32.to_le_bytes());
        o.extend_from_slice(&2u32.to_le_bytes());
        o.extend(xorName("vs.txt"));
        o.extend_from_slice(&0u16.to_le_bytes());
        o.extend_from_slice(&0u16.to_le_bytes());
        o.extend_from_slice(&2u32.to_le_bytes());
        o.extend_from_slice(&5u32.to_le_bytes());
        o.extend_from_slice(&14u32.to_le_bytes());
        o.extend(xorName("credits.vba"));
        o.extend_from_slice(&[0u8; 8]);
        o
    }

    #[test]
    fn unknownMagicAndCompressionThrow() {
        let mut magic = Cursor::new(vec![1u8, 0, 0, 0]);
        let arc = archive("bad.vfx");
        let err = getResult(Binary_Vfx.read(&arc, Some(&mut magic as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("unknown magic"), "{err}");
        let mut compression = Cursor::new(vec![3u8, 0, 0, 0, 2, 0, 0, 0]);
        let err = getResult(Binary_Vfx.read(&arc, Some(&mut compression as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("unknown compression"), "{err}");
    }

    #[test]
    fn vfxListsBothRootsAndReadsStoredAndLz4() {
        let dir = std::env::temp_dir().join("gamex-x4a-sample");
        std::fs::create_dir_all(&dir).unwrap();
        let hello = helloPacked();
        let mut body = b"hi".to_vec();
        body.extend_from_slice(&hello);
        std::fs::write(dir.join("data.vfs0"), &body).unwrap();
        let vfx = dir.join("sample.vfx");
        std::fs::write(&vfx, sampleIndex()).unwrap();
        let mut file = File::open(&vfx).unwrap();
        let arc = archive(&vfx.to_string_lossy());
        getResult(Binary_Vfx.read(&arc, Some(&mut file as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        assert_eq!(files.len(), 2);
        assert_eq!(files[0].path, "content/vs.txt");
        assert_eq!(files[0].id, 2);
        assert_eq!(files[0].compressed, 0);
        assert_eq!(files[0].offset, 0);
        assert_eq!(files[0].fileSize, 2);
        assert_eq!(files[0].tag.asStr(), Some("data.vfs0"));
        assert_eq!(files[1].path, "content/sounds/credits.vba");
        assert_eq!(files[1].id, 3);
        assert_eq!(files[1].compressed, 1);
        assert_eq!(files[1].packedSize, 14);
        assert_eq!(files[1].fileSize, 5);
        let mut stored = getResult(Binary_Vfx.readData(&arc, None, &files[0], &Tag::None)).unwrap().unwrap();
        assert_eq!(readAll(&mut stored), b"hi");
        let mut text = getResult(Binary_Vfx.readData(&arc, None, &files[1], &Tag::None)).unwrap().unwrap();
        assert_eq!(readAll(&mut text), b"hello");
    }

    #[test]
    fn exodusListsTheNavMapWithoutReadingTheVfs() {
        let path = r"G:\SteamLibrary\steamapps\common\Metro Exodus\content.vfx";
        if !Path::new(path).is_file() { return; }
        let mut file = File::open(path).unwrap();
        let arc = archive(path);
        getResult(Binary_Vfx.read(&arc, Some(&mut file as &mut dyn VfsRead), &Tag::None)).unwrap();
        let files = arc.files().unwrap();
        assert!(files.len() > 100_000, "{}", files.len());
        let nav = files.iter().find(|f| f.path == "content/maps/m3/000/nav_map.connections").expect("nav");
        assert_eq!(nav.fileSize, 8);
        assert_eq!(nav.packedSize, 8);
        assert_eq!(nav.compressed, 0);
        assert_eq!(nav.tag.asStr(), Some("content_03.vfs0"));
        let mut body = getResult(Binary_Vfx.readData(&arc, None, nav, &Tag::None)).unwrap().unwrap();
        assert_eq!(readAll(&mut body), [5, 0, 0, 0, 0, 0, 0, 0]);
        let dds = files.iter().find(|f| f.path == "content/textures/light/light_fonar.dds").expect("dds");
        assert_eq!(dds.compressed, 1);
        assert!(dds.packedSize < dds.fileSize);
        let mut picture = getResult(Binary_Vfx.readData(&arc, None, dds, &Tag::None)).unwrap().unwrap();
        let picture = readAll(&mut picture);
        assert_eq!(&picture[..4], b"DDS ");
        assert_eq!(picture.len() as i64, dds.fileSize);
    }
}
