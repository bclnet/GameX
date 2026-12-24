// PORT-SOURCE: Families/GameX.Capcom/Formats/Binary.cs
// PORT-STATUS: partial
//
// Ported: Binary_Arc (ARC magic, zlib file table, zlib bodies), Binary_Big and
// Binary_Bundle (empty file list, ReadData throws), Binary_Kpka (KPKA v2/v4,
// feature 8 table decrypt, zlib and raw bodies), Binary_Abc, Binary_Tex.
//
// Not ported:
// - Binary_Kpka names stay `_unknown/{hash}`: `RE.GetHashLookup` lives in
//   `gamex_resource::capcom::re`, which is still a todo stub, and MurmurHash3
//   is todo. C# loads `{resource}.list` when `Game.Resource` is set.
// - Binary_Kpka `'S'` bodies: Uncore's Rust compression has no Zstd.
// - `gamex::_guessExtension` returns None where C# fabricates `.{ascii3}` on
//   the default fast path. This file uses C# Util's fast path so `.arc` and
//   `.kpka` names keep that suffix.
// - ITransformAsset is not wired.

use std::collections::HashMap;
use std::io::{self, Cursor, Error, ErrorKind, Seek, SeekFrom};
use std::sync::{Arc, LazyLock};
use bytemuck::{Pod, Zeroable};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};
use gamex_uncore::formats::compression::Compression;
use openx_poly::prelude::{BinaryReaderExt, IStruct};
use openx_vfx::vfx::VfsRead;

/// C# `Util._guessExtension(buf)` default `fast: true`.
fn _guessExtension(buf: &[u8]) -> String {
    if buf.len() < 4 { return String::new(); }
    let magic = u32::from_le_bytes(buf[0..4].try_into().unwrap());
    if magic == 0x75B22630 { return ".asf".into(); }
    let mut s = String::from(".");
    for &c in &buf[0..3] { s.push(if c < 0x80 { (c as char).to_ascii_lowercase() } else { '?' }); }
    s
}

// #region Binary_Arc

const ARC_MAGIC: u32 = 0x00435241;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct X_Header {
    version: u16,
    numFiles: u16,
}
impl IStruct for X_Header { const Struct: (&'static str, usize) = ("<HH", 4); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct X_File {
    path: [u8; 0x40],
    compressed: u32,
    packedSize: u32,
    fileSize: u32,
    offset: u32,
}
impl IStruct for X_File { const Struct: (&'static str, usize) = ("<64sIIII", 80); }

pub struct Binary_Arc;

impl Binary_Arc {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Arc));
        CURRENT.clone()
    }

    fn getExtension(r: &mut dyn VfsRead, position: i64) -> io::Result<String> {
        r.seek(SeekFrom::Start(position as u64))?;
        Ok(_guessExtension(&r.decompressZlib(150, 0, false)?))
    }
}

impl ArcBinary for Binary_Arc {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let magic = r.readUInt32()? & 0x00FFFFFF;
            if magic != ARC_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }

            // get header
            let header = r.readS::<X_Header>()?;

            // get files
            let rows = r.readSArray::<X_File>(header.numFiles as usize, std::mem::size_of::<X_File>() as i32)?;
            let mut files = Vec::with_capacity(rows.len());
            for x in rows {
                let pathBytes = x.path;
                let path = format!("{}{}", String::from_utf8_lossy(&pathBytes).trim_end_matches('\0'), Self::getExtension(r, x.offset as i64)?).replace('\\', "/");
                files.push(Arc::new(FileSource {
                    path,
                    compressed: x.compressed as i32,
                    packedSize: x.packedSize as i64,
                    fileSize: x.fileSize as i64,
                    offset: x.offset as i64,
                    ..Default::default()
                }));
            }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            r.seek(SeekFrom::Start(file.offset as u64))?;
            Ok(Some(Box::new(Cursor::new(r.decompressZlib(file.packedSize as i32, file.fileSize as i32, false)?)) as Stream))
        })
    }
}

// #endregion

// #region Binary_Big

pub struct Binary_Big;

impl Binary_Big {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Big));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Big {
    fn read<'a>(&'a self, source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            source.setFiles(Some(Vec::new()));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "NotImplementedException")) })
    }
}

// #endregion

// #region Binary_Bundle

pub struct Binary_Bundle;

impl Binary_Bundle {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Bundle));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Bundle {
    fn read<'a>(&'a self, source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            source.setFiles(Some(Vec::new()));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "NotImplementedException")) })
    }
}

// #endregion

// #region Binary_Kpka

const KPKA_MAGIC: u32 = 0x414b504b;

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct K_Header {
    majorVersion: u8,
    minorVersion: u8,
    feature: i16,
    numFiles: i32,
    hash: u32,
}
impl IStruct for K_Header { const Struct: (&'static str, usize) = ("<BBhiI", 12); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct K_FileV2 {
    offset: i64,
    fileSize: i64,
    hashName: u64,
}
impl IStruct for K_FileV2 { const Struct: (&'static str, usize) = ("<qqQ", 24); }

#[repr(C, packed)]
#[derive(Clone, Copy, Pod, Zeroable)]
struct K_FileV4 {
    hashName: u64,
    offset: i64,
    packedSize: i64,
    fileSize: i64,
    flag: i64,
    checksum: u64,
}
impl IStruct for K_FileV4 { const Struct: (&'static str, usize) = ("<QqqqqQ", 48); }

/// Little-endian limbs for C# `BigInteger.ModPow` in `DecryptKey`.
#[derive(Clone)]
struct Big { d: Vec<u32> }

impl Big {
    fn fromLe(b: &[u8]) -> Self {
        let mut d = Vec::new();
        let mut i = 0;
        while i < b.len() {
            let mut w = 0u32;
            for k in 0..4 { if i + k < b.len() { w |= (b[i + k] as u32) << (8 * k); } }
            d.push(w);
            i += 4;
        }
        let mut s = Self { d };
        s.trim();
        s
    }
    fn trim(&mut self) { while self.d.last() == Some(&0) { self.d.pop(); } }
    fn isZero(&self) -> bool { self.d.is_empty() }
    fn toLe(&self) -> Vec<u8> {
        if self.d.is_empty() { return vec![0]; }
        let mut o = Vec::new();
        for w in &self.d { o.extend_from_slice(&w.to_le_bytes()); }
        while o.len() > 1 && *o.last().unwrap() == 0 { o.pop(); }
        if o.last().unwrap() & 0x80 != 0 { o.push(0); }
        o
    }
    fn cmp(&self, o: &Self) -> std::cmp::Ordering {
        if self.d.len() != o.d.len() { return self.d.len().cmp(&o.d.len()); }
        for i in (0..self.d.len()).rev() {
            if self.d[i] != o.d[i] { return self.d[i].cmp(&o.d[i]); }
        }
        std::cmp::Ordering::Equal
    }
    fn sub(&mut self, o: &Self) {
        let mut borrow = 0i64;
        for i in 0..self.d.len() {
            let ov = if i < o.d.len() { o.d[i] as i64 } else { 0 };
            let mut v = self.d[i] as i64 - ov - borrow;
            if v < 0 { v += 1i64 << 32; borrow = 1; } else { borrow = 0; }
            self.d[i] = v as u32;
        }
        self.trim();
    }
    fn mul(&self, o: &Self) -> Self {
        if self.isZero() || o.isZero() { return Self { d: vec![] }; }
        let mut d = vec![0u32; self.d.len() + o.d.len()];
        for i in 0..self.d.len() {
            let mut carry = 0u64;
            for j in 0..o.d.len() {
                let v = d[i + j] as u64 + self.d[i] as u64 * o.d[j] as u64 + carry;
                d[i + j] = v as u32;
                carry = v >> 32;
            }
            let mut k = i + o.d.len();
            while carry > 0 {
                if k == d.len() { d.push(0); }
                let v = d[k] as u64 + carry;
                d[k] = v as u32;
                carry = v >> 32;
                k += 1;
            }
        }
        let mut s = Self { d };
        s.trim();
        s
    }
    fn bit(&self, i: usize) -> bool {
        let w = i / 32;
        w < self.d.len() && (self.d[w] >> (i % 32)) & 1 != 0
    }
    fn bits(&self) -> usize {
        if self.d.is_empty() { 0 } else { (self.d.len() - 1) * 32 + (32 - self.d.last().unwrap().leading_zeros() as usize) }
    }
    fn shl1(&mut self) {
        let mut carry = 0u32;
        for w in &mut self.d {
            let n = (*w << 1) | carry;
            carry = *w >> 31;
            *w = n;
        }
        if carry != 0 { self.d.push(carry); }
    }
    fn setBit0(&mut self) {
        if self.d.is_empty() { self.d.push(1); } else { self.d[0] |= 1; }
    }
    fn modulo(&self, m: &Self) -> Self {
        let mut r = Self { d: vec![] };
        for i in (0..self.bits()).rev() {
            r.shl1();
            if self.bit(i) { r.setBit0(); }
            if r.cmp(m) != std::cmp::Ordering::Less { r.sub(m); }
        }
        r
    }
    fn modPow(&self, exp: &Self, m: &Self) -> Self {
        let mut result = Big::fromLe(&[1]);
        let mut base = self.modulo(m);
        for i in 0..exp.bits() {
            if exp.bit(i) { result = result.mul(&base).modulo(m); }
            base = base.mul(&base).modulo(m);
        }
        result
    }
}

const KPKA_MODULUS: &[u8] = &[
    0x7D, 0x0B, 0xF8, 0xC1, 0x7C, 0x23, 0xFD, 0x3B, 0xD4, 0x75, 0x16, 0xD2, 0x33, 0x21, 0xD8, 0x10,
    0x71, 0xF9, 0x7C, 0xD1, 0x34, 0x93, 0xBA, 0x77, 0x26, 0xFC, 0xAB, 0x2C, 0xEE, 0xDA, 0xD9, 0x1C,
    0x89, 0xE7, 0x29, 0x7B, 0xDD, 0x8A, 0xAE, 0x50, 0x39, 0xB6, 0x01, 0x6D, 0x21, 0x89, 0x5D, 0xA5,
    0xA1, 0x3E, 0xA2, 0xC0, 0x8C, 0x93, 0x13, 0x36, 0x65, 0xEB, 0xE8, 0xDF, 0x06, 0x17, 0x67, 0x96,
    0x06, 0x2B, 0xAC, 0x23, 0xED, 0x8C, 0xB7, 0x8B, 0x90, 0xAD, 0xEA, 0x71, 0xC4, 0x40, 0x44, 0x9D,
    0x1C, 0x7B, 0xBA, 0xC4, 0xB6, 0x2D, 0xD6, 0xD2, 0x4B, 0x62, 0xD6, 0x26, 0xFC, 0x74, 0x20, 0x07,
    0xEC, 0xE3, 0x59, 0x9A, 0xE6, 0xAF, 0xB9, 0xA8, 0x35, 0x8B, 0xE0, 0xE8, 0xD3, 0xCD, 0x45, 0x65,
    0xB0, 0x91, 0xC4, 0x95, 0x1B, 0xF3, 0x23, 0x1E, 0xC6, 0x71, 0xCF, 0x3E, 0x35, 0x2D, 0x6B, 0xE3,
    0x00,
];

const KPKA_EXPONENT: &[u8] = &[0x01, 0x00, 0x01, 0x00];

pub struct Binary_Kpka;

impl Binary_Kpka {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Kpka));
        CURRENT.clone()
    }

    fn decompress(r: &mut dyn VfsRead, compressed: i32, length: i32, newLength: i32) -> io::Result<Vec<u8>> {
        if compressed == 0 { r.readBytes(length as usize) }
        else if compressed == 'Z' as i32 { r.decompressZlib(length, newLength, true) }
        else if compressed == 'S' as i32 { Err(Error::new(ErrorKind::Unsupported, "NotSupportedException: ZSTD")) }
        else { Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException: compressed")) }
    }

    fn getCompressed(f: i64) -> i32 {
        if (f & 0xF) == 1 { if f >> 16 > 0 { 0 } else { 'Z' as i32 } }
        else if (f & 0xF) == 2 { if f >> 16 > 0 { 0 } else { 'S' as i32 } }
        else { 0 }
    }

    fn getExtension(r: &mut dyn VfsRead, offset: i64, compressed: i32) -> io::Result<String> {
        r.seek(SeekFrom::Start(offset as u64))?;
        Ok(_guessExtension(&Self::decompress(r, compressed, 150, 0)?))
    }

    fn decryptKey(key: &[u8]) -> Vec<u8> {
        let mut key = key.to_vec();
        key.resize(129, 0);
        Big::fromLe(&key).modPow(&Big::fromLe(KPKA_EXPONENT), &Big::fromLe(KPKA_MODULUS)).toLe()
    }

    fn decryptTable(buf: &mut [u8], key: &[u8]) {
        if key.is_empty() { return; }
        for i in 0..buf.len() {
            buf[i] ^= (i + key[i % 32] as usize * key[i % 29] as usize) as u8;
        }
    }

    fn pathOf(hashLookup: Option<&HashMap<u64, String>>, hashName: u64, r: &mut dyn VfsRead, offset: i64, compressed: i32) -> io::Result<String> {
        if let Some(z) = hashLookup.and_then(|h| h.get(&hashName)) { Ok(z.replace('\\', "/")) }
        else { Ok(format!("_unknown/{hashName:016x}{}", Self::getExtension(r, offset, compressed)?)) }
    }
}

impl ArcBinary for Binary_Kpka {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let magic = r.readUInt32()?;
            if magic != KPKA_MAGIC { return Err(Error::new(ErrorKind::InvalidData, "BAD MAGIC")); }

            // get hashlookup. RE.GetHashLookup is not ported; names stay `_unknown`.
            let hashLookup: Option<HashMap<u64, String>> = None;
            let _ = source.base.game.resource.as_ref();

            // get header
            let header = r.readS::<K_Header>()?;
            if header.majorVersion != 2 && header.majorVersion != 4 || header.minorVersion != 0 {
                return Err(Error::new(ErrorKind::InvalidData, "BAD VERSION"));
            }

            // decrypt table
            let mut decrypted = None;
            if header.feature == 8 {
                let entrySize = if header.majorVersion == 2 { std::mem::size_of::<K_FileV2>() } else { std::mem::size_of::<K_FileV4>() };
                let mut table = r.readBytes(header.numFiles as usize * entrySize)?;
                let key = r.readBytes(128)?;
                Self::decryptTable(&mut table, &Self::decryptKey(&key));
                decrypted = Some(table);
            }

            // get files
            let mut files = Vec::new();
            if header.majorVersion == 2 {
                let rows = if let Some(table) = decrypted.as_ref() {
                    Cursor::new(table.as_slice()).readSArray::<K_FileV2>(header.numFiles as usize, std::mem::size_of::<K_FileV2>() as i32)?
                } else {
                    r.readSArray::<K_FileV2>(header.numFiles as usize, std::mem::size_of::<K_FileV2>() as i32)?
                };
                for x in rows {
                    files.push(Arc::new(FileSource {
                        path: Self::pathOf(hashLookup.as_ref(), x.hashName, r, x.offset, 0)?,
                        offset: x.offset,
                        fileSize: x.fileSize,
                        ..Default::default()
                    }));
                }
            }
            else if header.majorVersion == 4 {
                let rows = if let Some(table) = decrypted.as_ref() {
                    Cursor::new(table.as_slice()).readSArray::<K_FileV4>(header.numFiles as usize, std::mem::size_of::<K_FileV4>() as i32)?
                } else {
                    r.readSArray::<K_FileV4>(header.numFiles as usize, std::mem::size_of::<K_FileV4>() as i32)?
                };
                for x in rows {
                    let compressed = Self::getCompressed(x.flag);
                    files.push(Arc::new(FileSource {
                        compressed,
                        path: Self::pathOf(hashLookup.as_ref(), x.hashName, r, x.offset, compressed)?,
                        offset: x.offset,
                        packedSize: x.packedSize,
                        fileSize: x.fileSize,
                        ..Default::default()
                    }));
                }
            }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            r.seek(SeekFrom::Start(file.offset as u64))?;
            Ok(Some(Box::new(Cursor::new(Self::decompress(r, file.compressed, file.packedSize as i32, file.fileSize as i32)?)) as Stream))
        })
    }
}

// #endregion

// #region Binary_Abc

pub struct Binary_Abc;

impl Binary_Abc {
    pub fn new(_r: &mut dyn VfsRead) -> Self { Self }
}

impl IHaveMetaInfo for Binary_Abc {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![MetaInfo::new(Some("BinaryPak".into()), Tag::None, vec![], false)]
    }
}

// #endregion

// #region Binary_Tex

pub struct Binary_Tex;

impl Binary_Tex {
    pub fn new(_r: &mut dyn VfsRead) -> Self { Self }
}

impl IHaveMetaInfo for Binary_Tex {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![MetaInfo::new(Some("BinaryPak".into()), Tag::None, vec![], false)]
    }
}

// #endregion
