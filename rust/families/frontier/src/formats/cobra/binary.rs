// PORT-SOURCE: Families/GameX.Frontier/Formats/Cobra/Binary.cs
// PORT-SHA: c9842029410cd083
// PORT-STATUS: partial
//
// Cobra OVL. Magic FRES, 144-byte header, then names, mimes, file entries, and archive streams.
// user_version selects the codec. STATIC follows the tables. Any other archive is a sibling .ovs.

use std::collections::HashMap;
use std::io::{self, Cursor, Error, ErrorKind, Read, Seek, SeekFrom, Write};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;

const SIG_A: u32 = 1065336831;
const SIG_B: u32 = 16909320;

// #region Binary_Frontier

/// Binary_Frontier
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
            let (files, _) = Self::load(source, r, -1)?;
            source.setFiles(Some(files.into_iter().map(Arc::new).collect()));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            if file.compressed != 0 && file.compressed != 1 {
                return Err(Error::new(ErrorKind::Unsupported, if file.compressed == 4 { "Binary_Frontier: Oodle".to_string() } else { format!("Binary_Frontier: codec {}", file.compressed) }));
            }
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let (_, bytes) = Self::load(source, r, file.id)?;
            Ok(Some(Box::new(Cursor::new(bytes)) as Stream))
        })
    }
}

impl Binary_Frontier {
    fn load(source: &BinaryArchive, r: &mut dyn VfsRead, only: i32) -> io::Result<(Vec<FileSource>, Vec<u8>)> {
        r.seek(SeekFrom::Start(0))?;
        let len = streamLen(r)?;
        if len < 4 { return Err(formatErr("Binary_Frontier: unknown magic")); }
        let mut head = vec![0u8; 144];
        let n = readAtMost(r, &mut head)?;
        head.truncate(n);
        if head.len() < 4 || head[0] != b'F' || head[1] != b'R' || head[2] != b'E' || head[3] != b'S' {
            return Err(if head.len() < 4 { formatErr("Binary_Frontier: unknown magic") } else { formatErr(&format!("Binary_Frontier: unknown magic {:08X}", u32At(&head, 0)?)) });
        }
        if head.len() < 144 { return Err(bad()); }
        let version = head[5] as i32;
        let user = u32At(&head, 8)?;
        let codec = ((user >> 7) & 7) as i32;
        let djb = ((user >> 14) & 1) != 0;
        let lenNames = fit(u32At(&head, 16)?)?;
        let numAux = u32At(&head, 24)?;
        let numIncluded = u16At(&head, 28)?;
        let numMimes = u16At(&head, 30)? as i32;
        let numFiles = fit(u32At(&head, 32)?)?;
        let numDeps = u32At(&head, 40)?;
        let numArchives = fit(u32At(&head, 44)?)?;
        let numStreams = u32At(&head, 64)?;
        let lenArchiveNames = fit(u32At(&head, 80)?)?;
        let numTriplets = u32At(&head, 92)?;

        let names = take(r, lenNames)?;
        let mimeBytes = if version < 15 { 16 } else if version < 20 { 24 } else { 32 };
        let mut exts = vec![String::new(); numMimes as usize];
        for i in 0..numMimes as usize {
            let off = readU32(r)?;
            skip(r, (mimeBytes - 4) as i64)?;
            exts[i] = ext(&z(&names, off));
        }
        if version >= 20 {
            let n = numTriplets as i64 * 3;
            skip(r, n + (4 - n % 4) % 4)?;
        }
        let mut files = Vec::with_capacity(numFiles as usize);
        let mut extHash = vec![0u32; numFiles as usize];
        let mut map: Option<HashMap<u64, i32>> = if djb { Some(HashMap::with_capacity(numFiles as usize)) } else { None };
        for i in 0..numFiles {
            let nameOff = readU32(r)?;
            let hash = readU32(r)?;
            readByte(r)?;
            readByte(r)?;
            let extIndex = readU16(r)?;
            if extIndex as usize >= exts.len() { return Err(bad()); }
            let extName = &exts[extIndex as usize];
            let mut path = if extName.is_empty() { z(&names, nameOff) } else { z(&names, nameOff) + "." + extName };
            path = path.replace('"', "");
            extHash[i as usize] = djbHash(extName);
            files.push(FileSource { id: i, path, hash: hash as u64, compressed: codec, fileSize: 0, ..Default::default() });
            if djb {
                let key = ((hash as u64) << 32) | extHash[i as usize] as u64;
                map.as_mut().unwrap().entry(key).or_insert(i);
            }
        }
        let archiveNames = take(r, lenArchiveNames)?;
        let mut arcs = Vec::with_capacity(numArchives as usize);
        for _ in 0..numArchives {
            let b = take(r, 68)?;
            let name = z(&archiveNames, u32At(&b, 0)?);
            arcs.push(ArcRec {
                isStatic: name == "STATIC",
                name,
                pools: fit(u32At(&b, 12)?)?,
                datas: u16At(&b, 16)? as i32,
                poolGroups: u16At(&b, 18)? as i32,
                bufferGroups: fit(u32At(&b, 20)?)?,
                buffers: fit(u32At(&b, 24)?)?,
                fragments: fit(u32At(&b, 28)?)?,
                roots: fit(u32At(&b, 32)?)?,
                readStart: u32At(&b, 36)?,
                comp: fit(u32At(&b, 44)?)?,
            });
        }
        let mut tail = numIncluded as i64 * 4 + numAux as i64 * 12 + numDeps as i64 * 20 + numStreams as i64 * 12;
        if version >= 15 { tail += numArchives as i64 * 8; }
        skip(r, tail)?;
        let eof = r.stream_position()?;
        if codec != 0 && codec != 1 { return Ok((files, Vec::new())); }

        let mut claimed = vec![false; numFiles as usize];
        let mut bodies: Vec<Option<Body>> = (0..numArchives).map(|_| None).collect();
        for a in 0..numArchives as usize {
            let arc = &arcs[a];
            if arc.comp == 0 { continue; }
            let packed = if arc.isStatic {
                r.seek(SeekFrom::Start(eof))?;
                take(r, arc.comp)?
            } else {
                let stem = changeExtension(&source.base.binPath);
                let side = if djb { format!("{stem}.ovs.{}", arc.name.to_lowercase()) } else { format!("{stem}.ovs") };
                let mut stream = source.base.vfx.open(&side).ok_or_else(|| Error::new(ErrorKind::NotFound, side.clone()))?;
                let length = streamLen(&mut *stream)?;
                if arc.readStart as u64 > length { return Err(bad()); }
                stream.seek(SeekFrom::Start(arc.readStart as u64))?;
                readAll(&mut *stream, arc.comp)?
            };
            let raw = if codec == 1 { inflate(&packed)? } else { packed };
            bodies[a] = Some(walk(&raw, version, arc, &files, djb, map.as_ref(), &mut claimed)?);
        }
        let mut ms = if only >= 0 { Some(Vec::new()) } else { None };
        for a in 0..numArchives as usize {
            if let Some(body) = bodies[a].as_ref() { body.write(&mut files, only, ms.as_mut(), true, &claimed)?; }
        }
        for a in 0..numArchives as usize {
            if let Some(body) = bodies[a].as_ref() { body.write(&mut files, only, ms.as_mut(), false, &claimed)?; }
        }
        Ok((files, ms.unwrap_or_default()))
    }
}

fn index(files: &[FileSource], djb: bool, map: Option<&HashMap<u64, i32>>, hash: u32, ext: u32) -> i32 {
    if !djb { return if hash < files.len() as u32 { hash as i32 } else { -1 }; }
    map.and_then(|m| m.get(&(((hash as u64) << 32) | ext as u64)).copied()).unwrap_or(-1)
}

fn walk(raw: &[u8], version: i32, arc: &ArcRec, files: &[FileSource], djb: bool, map: Option<&HashMap<u64, i32>>, claimed: &mut [bool]) -> io::Result<Body> {
    let mut cur = Cur { b: raw, p: 0 };
    cur.skip(arc.poolGroups * 4)?;
    let poolBytes = if version >= 19 { 32 } else if version >= 17 { 24 } else if version >= 15 { 24 } else { 20 };
    let sizeAt = if version >= 17 { 8 } else { 0 };
    let mut poolSize = vec![0u32; arc.pools as usize];
    let mut poolOff = vec![0u32; arc.pools as usize];
    let mut acc = 0u32;
    for i in 0..arc.pools as usize {
        poolSize[i] = u32At(raw, cur.p as usize + sizeAt)?;
        poolOff[i] = acc;
        acc = acc.wrapping_add(poolSize[i]);
        cur.skip(poolBytes)?;
    }
    let dataBytes = if version >= 19 { 32 } else { 24 };
    let bufAt = if version >= 19 { 10 } else { 6 };
    let mut datas = vec![Data::default(); arc.datas as usize];
    for i in 0..arc.datas as usize {
        datas[i].hash = cur.u32()?;
        datas[i].ext = if version >= 19 { cur.u32()? } else { 0 };
        cur.skip(bufAt - if version >= 19 { 8 } else { 4 })?;
        datas[i].count = cur.u16()? as i32;
        cur.skip(dataBytes - (bufAt + 2))?;
        datas[i].first = -1;
    }
    let mut buffers = vec![Buf::default(); arc.buffers as usize];
    for i in 0..arc.buffers as usize {
        if version >= 20 { buffers[i].size = fit(cur.u32()?)?; buffers[i].hash = cur.u32()?; }
        else { cur.u32()?; buffers[i].size = fit(cur.u32()?)?; }
    }
    let mut groups = vec![Group::default(); arc.bufferGroups as usize];
    for i in 0..arc.bufferGroups as usize {
        groups[i].bufferOffset = fit(cur.u32()?)?;
        groups[i].bufferCount = fit(cur.u32()?)?;
        cur.u32()?;
        cur.u32()?;
        cur.skip(8)?;
        groups[i].dataOffset = fit(cur.u32()?)?;
        groups[i].dataCount = fit(cur.u32()?)?;
    }
    let mut roots = vec![Root::default(); arc.roots as usize];
    for i in 0..arc.roots as usize {
        roots[i].hash = cur.u32()?;
        roots[i].ext = if version >= 19 { cur.u32()? } else { 0 };
        roots[i].pool = cur.i32()?;
        roots[i].offset = cur.u32()?;
        roots[i].file = index(files, djb, map, roots[i].hash, roots[i].ext);
    }
    cur.skip(arc.fragments * 16)?;
    let setCount = fit(u32At(raw, cur.p as usize)?)?;
    let assetCount = fit(u32At(raw, cur.p as usize + 4)?)?;
    if u32At(raw, cur.p as usize + 8)? != SIG_A || u32At(raw, cur.p as usize + 12)? != SIG_B { return Err(bad()); }
    cur.skip(16)?;
    cur.skip(setCount * if version >= 19 { 12 } else { 8 })?;
    cur.skip(assetCount * if version >= 19 { 24 } else { 16 })?;
    let poolStart = cur.p;
    let payload = poolStart as i64 + acc as i64;
    if payload > raw.len() as i64 { return Err(bad()); }
    let mut chunks: Vec<Option<Vec<(i32, i32)>>> = vec![None; files.len()];
    if version >= 20 {
        let mut cursor = payload;
        for i in 0..buffers.len() {
            buffers[i].at = cursor as i32;
            cursor += buffers[i].size as i64;
            if cursor > raw.len() as i64 { return Err(bad()); }
        }
        if groups.is_empty() {
            for i in 0..buffers.len() { push(&mut chunks, claimed, indexHash(files, djb, buffers[i].hash), buffers[i].at, buffers[i].size); }
        } else {
            for g in &groups {
                if g.bufferOffset + g.bufferCount > buffers.len() as i32 || g.dataOffset + g.dataCount > datas.len() as i32 { return Err(bad()); }
                for b in 0..g.bufferCount {
                    let buf = buffers[(g.bufferOffset + b) as usize];
                    let mut found = false;
                    for d in 0..g.dataCount {
                        let data = datas[(g.dataOffset + d) as usize];
                        if buf.hash != data.hash { continue; }
                        push(&mut chunks, claimed, index(files, djb, map, data.hash, data.ext), buf.at, buf.size);
                        found = true;
                        break;
                    }
                    if !found { return Err(bad()); }
                }
            }
        }
    } else {
        let mut attached = 0i32;
        let mut max = 0i32;
        for i in 0..datas.len() {
            datas[i].first = attached;
            attached += datas[i].count;
            if datas[i].count > max { max = datas[i].count; }
        }
        if attached != buffers.len() as i32 { return Err(bad()); }
        let mut cursor = payload;
        for k in 0..max {
            for d in 0..datas.len() {
                if k >= datas[d].count { continue; }
                let b = (datas[d].first + k) as usize;
                buffers[b].at = cursor as i32;
                cursor += buffers[b].size as i64;
                if cursor > raw.len() as i64 { return Err(bad()); }
            }
        }
        for d in 0..datas.len() {
            let index = index(files, djb, map, datas[d].hash, datas[d].ext);
            if index < 0 { continue; }
            claimed[index as usize] = true;
            for k in 0..datas[d].count {
                let b = buffers[(datas[d].first + k) as usize];
                chunks[index as usize].get_or_insert_with(Vec::new).push((b.at, b.size));
            }
        }
    }
    Ok(Body { raw: raw.to_vec(), poolStart, poolOff, poolSize, roots, chunks })
}

fn indexHash(files: &[FileSource], djb: bool, hash: u32) -> i32 {
    if !djb { return if hash < files.len() as u32 { hash as i32 } else { -1 }; }
    for i in 0..files.len() { if files[i].hash == hash as u64 { return i as i32; } }
    -1
}

fn push(chunks: &mut [Option<Vec<(i32, i32)>>], claimed: &mut [bool], index: i32, at: i32, size: i32) {
    if (index as u32) >= claimed.len() as u32 { return; }
    claimed[index as usize] = true;
    if size <= 0 { return; }
    chunks[index as usize].get_or_insert_with(Vec::new).push((at, size));
}

fn inflate(packed: &[u8]) -> io::Result<Vec<u8>> {
    let mut out = Vec::new();
    flate2::read::ZlibDecoder::new(packed).read_to_end(&mut out)?;
    Ok(out)
}

fn readAll(s: &mut dyn VfsRead, n: i32) -> io::Result<Vec<u8>> {
    let mut b = vec![0u8; n as usize];
    let mut o = 0usize;
    while o < n as usize {
        let k = s.read(&mut b[o..])?;
        if k == 0 { return Err(bad()); }
        o += k;
    }
    Ok(b)
}

fn z(buf: &[u8], off: u32) -> String {
    if off >= buf.len() as u32 { return String::new(); }
    let i = off as usize;
    let mut n = i;
    while n < buf.len() && buf[n] != 0 { n += 1; }
    buf[i..n].iter().map(|&c| if c < 128 { c as char } else { '?' }).collect()
}

fn ext(mime: &str) -> String {
    if mime.is_empty() { return String::new(); }
    match mime.rfind(':') {
        None => mime.to_string(),
        Some(i) => mime[i + 1..].to_string(),
    }
}

fn djbHash(s: &str) -> u32 {
    let mut h = 5381u32;
    for c in s.chars() { h = h.wrapping_mul(33).wrapping_add(c as u32); }
    h
}

fn u32At(b: &[u8], o: usize) -> io::Result<u32> {
    if o > b.len().saturating_sub(4) || o + 4 > b.len() { return Err(bad()); }
    Ok(b[o] as u32 | (b[o + 1] as u32) << 8 | (b[o + 2] as u32) << 16 | (b[o + 3] as u32) << 24)
}

fn u16At(b: &[u8], o: usize) -> io::Result<u16> {
    if o + 2 > b.len() { return Err(bad()); }
    Ok(b[o] as u16 | (b[o + 1] as u16) << 8)
}

fn fit(n: u32) -> io::Result<i32> {
    if n > i32::MAX as u32 { return Err(bad()); }
    Ok(n as i32)
}

fn skip(r: &mut dyn VfsRead, n: i64) -> io::Result<()> {
    let pos = r.stream_position()? as i64;
    let len = streamLen(r)? as i64;
    if n < 0 || n > len - pos { return Err(bad()); }
    r.seek(SeekFrom::Start((pos + n) as u64))?;
    Ok(())
}

fn take(r: &mut dyn VfsRead, n: i32) -> io::Result<Vec<u8>> {
    if n < 0 { return Err(bad()); }
    let mut b = vec![0u8; n as usize];
    let mut o = 0usize;
    while o < b.len() {
        let k = r.read(&mut b[o..])?;
        if k == 0 { return Err(bad()); }
        o += k;
    }
    Ok(b)
}

fn bad() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Frontier: bad archive") }
fn formatErr(s: &str) -> Error { Error::new(ErrorKind::InvalidData, s.to_string()) }

fn emit(files: &mut [FileSource], only: i32, ms: Option<&mut Vec<u8>>, index: i32, src: &[u8], at: i32, len: i32) -> io::Result<()> {
    if (index as u32) >= files.len() as u32 || len <= 0 { return Ok(()); }
    if at < 0 || at as usize > src.len().saturating_sub(len as usize) { return Err(bad()); }
    if only < 0 { files[index as usize].fileSize += len as i64; }
    else if index == only {
        if let Some(ms) = ms { ms.write_all(&src[at as usize..at as usize + len as usize])?; }
    }
    Ok(())
}

fn streamLen(r: &mut dyn VfsRead) -> io::Result<u64> {
    let pos = r.stream_position()?;
    let len = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(len)
}

fn readAtMost(r: &mut dyn VfsRead, buf: &mut [u8]) -> io::Result<usize> {
    let mut o = 0usize;
    while o < buf.len() {
        let k = r.read(&mut buf[o..])?;
        if k == 0 { break; }
        o += k;
    }
    Ok(o)
}

fn readU32(r: &mut dyn VfsRead) -> io::Result<u32> {
    let b = take(r, 4)?;
    u32At(&b, 0)
}

fn readU16(r: &mut dyn VfsRead) -> io::Result<u16> {
    let b = take(r, 2)?;
    u16At(&b, 0)
}

fn readByte(r: &mut dyn VfsRead) -> io::Result<u8> {
    let b = take(r, 1)?;
    Ok(b[0])
}

fn changeExtension(path: &str) -> String {
    match path.rfind('.') {
        Some(i) if !path[i..].contains('/') && !path[i..].contains('\\') => path[..i].to_string(),
        _ => path.to_string(),
    }
}

#[derive(Clone)]
struct ArcRec {
    name: String,
    isStatic: bool,
    pools: i32,
    poolGroups: i32,
    datas: i32,
    buffers: i32,
    bufferGroups: i32,
    fragments: i32,
    roots: i32,
    comp: i32,
    readStart: u32,
}

#[derive(Clone, Copy, Default)]
struct Data { hash: u32, ext: u32, count: i32, first: i32 }
#[derive(Clone, Copy, Default)]
struct Buf { size: i32, at: i32, hash: u32 }
#[derive(Clone, Copy, Default)]
struct Group { bufferOffset: i32, bufferCount: i32, dataOffset: i32, dataCount: i32 }
#[derive(Clone, Copy, Default)]
struct Root { hash: u32, ext: u32, offset: u32, pool: i32, file: i32 }

struct Cur<'a> { b: &'a [u8], p: i32 }
impl Cur<'_> {
    fn u32(&mut self) -> io::Result<u32> {
        let v = u32At(self.b, self.p as usize)?;
        self.p += 4;
        Ok(v)
    }
    fn u16(&mut self) -> io::Result<u16> {
        if self.p < 0 || self.p as usize > self.b.len().saturating_sub(2) { return Err(bad()); }
        let v = self.b[self.p as usize] as u16 | (self.b[self.p as usize + 1] as u16) << 8;
        self.p += 2;
        Ok(v)
    }
    fn i32(&mut self) -> io::Result<i32> { Ok(self.u32()? as i32) }
    fn skip(&mut self, n: i32) -> io::Result<()> {
        if n < 0 || self.p as usize > self.b.len().saturating_sub(n as usize) { return Err(bad()); }
        self.p += n;
        Ok(())
    }
}

struct Body {
    raw: Vec<u8>,
    poolStart: i32,
    poolOff: Vec<u32>,
    poolSize: Vec<u32>,
    roots: Vec<Root>,
    chunks: Vec<Option<Vec<(i32, i32)>>>,
}

impl Body {
    fn write(&self, files: &mut [FileSource], only: i32, mut ms: Option<&mut Vec<u8>>, buffers: bool, claimed: &[bool]) -> io::Result<()> {
        if buffers {
            for i in 0..self.chunks.len() {
                let Some(list) = self.chunks[i].as_ref() else { continue };
                for c in list { emit(files, only, ms.as_deref_mut(), i as i32, &self.raw, c.0, c.1)?; }
            }
            return Ok(());
        }
        for i in 0..self.roots.len() {
            let root = self.roots[i];
            if root.pool < 0 || root.file < 0 || claimed[root.file as usize] { continue; }
            if (root.pool as u32) >= self.poolSize.len() as u32 { return Err(bad()); }
            let mut end = self.poolSize[root.pool as usize];
            for j in 0..self.roots.len() {
                let other = self.roots[j];
                if other.pool == root.pool && other.offset > root.offset && other.offset < end { end = other.offset; }
            }
            if root.offset > end { return Err(bad()); }
            let len = (end - root.offset) as i32;
            let at = self.poolStart as i64 + self.poolOff[root.pool as usize] as i64 + root.offset as i64;
            if at > i32::MAX as i64 { return Err(bad()); }
            emit(files, only, ms.as_deref_mut(), root.file, &self.raw, at as i32, len)?;
        }
        Ok(())
    }
}

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use gamex::binary::{getResult, newArchive, BinaryArchive, BinaryState};
    use gamex::family::FamilyGame;
    use gamex::meta::Tag;
    use openx_vfx::vfx::DirectoryFileSystem;

    fn archive() -> Arc<BinaryArchive> {
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), FamilyGame::empty(), None, Some("a.ovl"), Tag::None);
        newArchive(BinaryArchive::new(None, state, Some(Binary_Frontier::current())))
    }

    #[test]
    fn badMagicThrows() {
        let binary = Binary_Frontier::current();
        let arc = archive();
        let mut cursor = Cursor::new(vec![0u8; 144]);
        let err = getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("unknown magic"), "{err}");
        cursor = Cursor::new({ let mut b = vec![0u8; 144]; b[0..4].copy_from_slice(b"FREA"); b });
        let err = getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("unknown magic"), "{err}");
    }
}
