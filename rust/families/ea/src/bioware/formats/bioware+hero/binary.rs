use std::collections::HashMap;
use std::io::{self, Cursor, Error, ErrorKind, Read};
use std::sync::atomic::Ordering;
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use gamex_uncore::formats::compression::Compression;
use openx_vfx::vfx::VfsRead;
use crate::bioware::formats::binary::{
    bad, readI32, readI64, readSome, readU16, readU32, readU64, seekToI,
};

// #region Binary_Myp

pub struct Binary_Myp;

impl Binary_Myp {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Myp));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Myp {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let mut files = Vec::new();
            source.setFiles(Some(Vec::new()));
            let hashLookup = mypHashes(&source.base.game.id);
            let magic = readU32(r)?;
            let version = readU32(r)?;
            let bom = readU32(r)?;
            let mut tableOffset = readU64(r)? as i64;
            _ = readU32(r)?;
            _ = readU32(r)?;
            _ = readU32(r)?;
            _ = readU32(r)?;
            if magic != 0x0050594d { return Err(bad("Not a .tor file (Wrong file header)")); }
            if version != 5 && version != 6 { return Err(bad(&format!("Only versions 5 and 6 are supported, file has {version}"))); }
            if bom != 0xfd23ec43 { return Err(bad("Unexpected byte order")); }
            if tableOffset == 0 { return Err(bad("File is empty")); }
            source.version.store(version, Ordering::Relaxed);
            while tableOffset != 0 {
                seekToI(r, tableOffset)?;
                let numFiles = readI32(r)?;
                if numFiles == 0 { break; }
                if numFiles < 0 { return Err(bad("numFiles")); }
                tableOffset = readI64(r)?;
                for i in 0..numFiles {
                    let offset = readU64(r)?;
                    let headerSize = readU32(r)?;
                    let packedSize = readU32(r)?;
                    let fileSize = readU32(r)?;
                    let hash = readU64(r)?;
                    _ = readU32(r)?;
                    let compressed = readU16(r)?;
                    if offset == 0 { continue; }
                    let path = if let Some(z) = hashLookup.get(&hash) { z.replace('\\', "/") } else { format!("{hash:02X}.bin") };
                    let path = if path.starts_with('/') { path[1..].to_string() } else { path };
                    files.push(Arc::new(FileSource {
                        id: i,
                        path,
                        fileSize: fileSize as i64,
                        packedSize: packedSize as i64,
                        offset: offset.wrapping_add(headerSize as u64) as i64,
                        hash,
                        compressed: compressed as i32,
                        ..Default::default()
                    }));
                }
            }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move {
            if file.fileSize == 0 { return Ok(Some(Box::new(Cursor::new(Vec::new())) as Stream)); }
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            seekToI(r, file.offset)?;
            if file.packedSize < 0 || file.fileSize < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
            let bytes = if file.compressed == 0 {
                readSome(r, file.packedSize as usize)?
            }
            else if source.version.load(Ordering::Relaxed) == 6 {
                let packed = readSome(r, file.packedSize as usize)?;
                mypZstd(&packed, file.fileSize)?
            }
            else { r.decompressZlib(file.packedSize as i32, file.fileSize as i32, false)? };
            Ok(Some(Box::new(Cursor::new(bytes)) as Stream))
        })
    }
}

fn mypHashes(gameId: &str) -> &'static HashMap<u64, String> {
    match gameId {
        "SWTOR" => gamex_resource::bioware::tor::hashLookup(),
        "WAR" => gamex_resource::bioware::war::hashLookup(),
        _ => {
            static EMPTY: LazyLock<HashMap<u64, String>> = LazyLock::new(HashMap::new);
            &EMPTY
        }
    }
}

fn mypZstd(packed: &[u8], fileSize: i64) -> io::Result<Vec<u8>> {
    let mut decoder = ruzstd::StreamingDecoder::new(Cursor::new(packed))
        .map_err(|e| bad(&format!("zstd {e:?}")))?;
    let mut out = Vec::new();
    let mut left = fileSize as usize;
    let mut buf = [0u8; 8192];
    let cap = buf.len();
    while left > 0 {
        let n = Read::read(&mut decoder, &mut buf[..left.min(cap)])?;
        if n == 0 { break; }
        out.extend_from_slice(&buf[..n]);
        left -= n;
    }
    Ok(out)
}

// #endregion
