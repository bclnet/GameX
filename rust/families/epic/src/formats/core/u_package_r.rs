// PORT-SOURCE: Families/GameX.Epic/Formats/Core/UPackage+r.cs
// PORT-SHA: 20f60e80854f90b8
// PORT-STATUS: todo (430 live LOC in C#)
//
// AesStream, decrypt, and tryReadPak are ported. The other streams in this file are not.
// PORT-SHA stays the pre-port hash. PORT_MAP stays todo.

use std::io::{Error, ErrorKind, Read, Seek, SeekFrom};
use aes::Aes256;
use aes::cipher::{BlockDecrypt, KeyInit, generic_array::GenericArray};
use gamex::family::FamilyGame;
use openx_poly::io::reader::BinaryReaderExt;
use openx_poly::system::math_x;
use openx_vfx::vfx::VfsRead;
use sha1::{Digest, Sha1};

/// The fields `Binary_Pck` copies onto a `FileSource`. `ObjectName` is the pak path.
#[derive(Clone, Debug)]
pub struct FObjectExport {
    pub objectName: String,
    pub serialOffset: i32,
    pub serialSize: i32,
    pub packedSize: i64,
    pub compressed: i32,
    pub flags: i32,
    pub method: Option<String>,
}

/// AES-256-ECB, no padding. The key is Game.Key.
pub struct AesStream<R> {
    b: R,
    cipher: Aes256,
}

impl<R: Read> AesStream<R> {
    pub fn new(inner: R, game: &FamilyGame) -> std::io::Result<Self> {
        let key = game.key.asBytes().ok_or_else(|| Error::new(ErrorKind::InvalidData, "NullReferenceException: Key"))?;
        if key.len() != 32 { return Err(Error::new(ErrorKind::InvalidData, "key")); }
        Ok(Self { b: inner, cipher: Aes256::new(GenericArray::from_slice(key)) })
    }
}

impl<R: Read> Read for AesStream<R> {
    fn read(&mut self, buf: &mut [u8]) -> std::io::Result<usize> {
        let n = self.b.read(buf)?;
        if n == 0 { return Ok(0); }
        if n % 16 != 0 { return Err(Error::new(ErrorKind::InvalidData, "key")); }
        for chunk in buf[..n].chunks_mut(16) { self.cipher.decrypt_block(GenericArray::from_mut_slice(chunk)); }
        Ok(n)
    }
}

pub fn decrypt(game: &FamilyGame, data: &[u8]) -> std::io::Result<Vec<u8>> {
    let mut stream = AesStream::new(std::io::Cursor::new(data), game)?;
    let mut plain = vec![0u8; data.len()];
    stream.read_exact(&mut plain)?;
    Ok(plain)
}

/// UnrealPak v11. bEncryptedIndex is the byte before magic 0x5A6F12E1.
/// A file with no footer is not a pak.
pub fn tryReadPak(game: &FamilyGame, r: &mut dyn VfsRead) -> std::io::Result<Option<Vec<FObjectExport>>> {
    let length = streamLen(r)?;
    if length < 4 { return Ok(None); }
    let tail = std::cmp::min(300, length) as usize;
    r.seek(SeekFrom::Start(length - tail as u64))?;
    let buf = r.readBytes(tail)?;
    let mut at = None;
    let mut i = buf.len() as isize - 4;
    while i >= 0 {
        let u = i as usize;
        if buf[u] == 0xE1 && buf[u + 1] == 0x12 && buf[u + 2] == 0x6F && buf[u + 3] == 0x5A { at = Some(u); break; }
        i -= 1;
    }
    let Some(at) = at else { return Ok(None) };
    let off = length - tail as u64 + at as u64;
    if off < 1 || off + 204 > length { return Ok(None) };
    r.seek(SeekFrom::Start(off - 1))?;
    let encrypted = r.readByte()? != 0;
    r.seek(SeekFrom::Start(off + 4))?;
    let version = r.readInt32()?;
    if version != 11 { return Ok(None); }
    let indexOffset = r.readInt64()?;
    let indexSize = r.readInt64()?;
    let indexHash = r.readBytes(20)?;
    let mut methods = Vec::new();
    for _ in 0..5 {
        let raw = r.readBytes(32)?;
        let n = raw.iter().position(|b| *b == 0).unwrap_or(raw.len());
        methods.push(raw[..n].iter().map(|c| if *c < 0x80 { *c as char } else { '?' }).collect::<String>());
    }
    if indexOffset < 0 || indexSize <= 0 || indexOffset as u64 > length || indexSize as u64 > length - indexOffset as u64 {
        return Err(Error::new(ErrorKind::InvalidData, "pak index"));
    }
    r.seek(SeekFrom::Start(indexOffset as u64))?;
    let mut index = r.readBytes(indexSize as usize)?;
    if encrypted { index = decrypt(game, &index)?; }
    if Sha1::digest(&index).as_slice() != indexHash.as_slice() { return Err(Error::new(ErrorKind::InvalidData, "pak index hash")); }
    let mut ir = std::io::Cursor::new(&index);
    let _mount = ir.readL32VString()?;
    let numEntries = ir.readInt32()?;
    let _seed = ir.readUInt64()?;
    if ir.readInt32()? != 0 { ir.readInt64()?; ir.readInt64()?; ir.readBytes(20)?; }
    let hasDir = ir.readInt32()? != 0;
    let dirOff = if hasDir { ir.readInt64()? } else { 0 };
    let dirSize = if hasDir { ir.readInt64()? } else { 0 };
    let dirHash = if hasDir { ir.readBytes(20)? } else { Vec::new() };
    if !hasDir {
        if numEntries != 0 { return Err(Error::new(ErrorKind::InvalidData, "pak directory")); }
        return Ok(Some(Vec::new()));
    }
    let encodedSize = ir.readInt32()?;
    if encodedSize < 0 { return Err(Error::new(ErrorKind::InvalidData, "pak index")); }
    let encoded = ir.readBytes(encodedSize as usize)?;
    if ir.readInt32()? != 0 { return Err(Error::new(ErrorKind::InvalidData, "non-encoded pak entries")); }
    if dirOff < 0 || dirSize <= 0 || dirOff as u64 > length || dirSize as u64 > length - dirOff as u64 {
        return Err(Error::new(ErrorKind::InvalidData, "pak directory"));
    }
    r.seek(SeekFrom::Start(dirOff as u64))?;
    let mut dir = r.readBytes(dirSize as usize)?;
    if encrypted { dir = decrypt(game, &dir)?; }
    if Sha1::digest(&dir).as_slice() != dirHash.as_slice() { return Err(Error::new(ErrorKind::InvalidData, "pak directory hash")); }
    let mut dr = std::io::Cursor::new(&dir);
    let dirCount = dr.readInt32()?;
    let mut list = Vec::new();
    for _ in 0..dirCount {
        let dirName = dr.readL32VString()?;
        let fileCount = dr.readInt32()?;
        for _ in 0..fileCount {
            let leaf = dr.readL32VString()?;
            let loc = dr.readInt32()?;
            if loc < 0 { return Err(Error::new(ErrorKind::InvalidData, "negative pak entry")); }
            let mut path = dirName.clone() + &leaf;
            if path.starts_with('/') { path.remove(0); }
            let e = decode(&encoded, loc as usize)?;
            let header = 53 + if e.cmi != 0 { 4 + 16 * e.blocks as i64 } else { 0 };
            let method = if e.cmi > 0 { methods.get(e.cmi as usize - 1).filter(|s| !s.is_empty()).cloned() } else { None };
            list.push(FObjectExport {
                objectName: path,
                serialOffset: math_x::fit(e.offset + header)?,
                serialSize: math_x::fit(e.uSize)?,
                packedSize: e.size,
                compressed: e.cmi,
                flags: if e.enc { 1 } else { 0 },
                method,
            });
        }
    }
    if list.len() as i32 != numEntries { return Err(Error::new(ErrorKind::InvalidData, "pak index")); }
    Ok(Some(list))
}

struct PakEntry { offset: i64, uSize: i64, size: i64, cmi: i32, blocks: i32, enc: bool }

fn streamLen(r: &mut dyn VfsRead) -> std::io::Result<u64> {
    let pos = r.stream_position()?;
    let n = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(n)
}

fn decode(blob: &[u8], loc: usize) -> std::io::Result<PakEntry> {
    let mut r = std::io::Cursor::new(&blob[loc..]);
    let flags = r.readUInt32()?;
    if flags & 0x3F == 0x3F { r.readUInt32()?; }
    let offset = if flags & 0x80000000 != 0 { r.readUInt32()? as i64 } else { r.readInt64()? };
    let uSize = if flags & 0x40000000 != 0 { r.readUInt32()? as i64 } else { r.readInt64()? };
    let cmi = ((flags >> 23) & 0x3F) as i32;
    let size = if cmi == 0 { uSize } else if flags & 0x20000000 != 0 { r.readUInt32()? as i64 } else { r.readInt64()? };
    let blocks = ((flags >> 6) & 0xFFFF) as i32;
    let enc = flags & 0x00400000 != 0;
    if blocks > 0 && (blocks > 1 || enc) { r.readBytes(blocks as usize * 4)?; }
    Ok(PakEntry { offset, uSize, size, cmi, blocks, enc })
}
