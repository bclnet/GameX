// PORT-SOURCE: Families/GameX.TakeTwo/Formats/Rockstar+Rage/Binary_Rpf.cs
// PORT-STATUS: partial
//
// RPF7. The table of contents starts at byte 16 and is entries * 16 plus the name bytes.
// encryption 0x4E45504F is OPEN, 0x0FFFFFF9 is AES, and 0x0FEFFFFF is NG.
// The retail archives are NG. The table is not read.

use std::io::{self, Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::atomic::Ordering;
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;

pub struct Binary_Rpf;

impl Binary_Rpf {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Rpf));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Rpf {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            let r = r.ok_or_else(|| Error::new(ErrorKind::InvalidInput, "NullReferenceException: r"))?;
            let length = streamLen(r)?;
            if length < 16 { return Err(bad()); }
            let b = take(r, 16)?;
            let magic = u32::from_le_bytes([b[0], b[1], b[2], b[3]]);
            let entries = u32::from_le_bytes([b[4], b[5], b[6], b[7]]);
            let names = u32::from_le_bytes([b[8], b[9], b[10], b[11]]);
            let encryption = u32::from_le_bytes([b[12], b[13], b[14], b[15]]);
            if magic != 0x52504637 { return Err(bad()); }
            let toc = 16u64 + entries as u64 * 16 + names as u64;
            if entries > i32::MAX as u32 || toc > length { return Err(short()); }
            source.magic.store(magic, Ordering::Relaxed);
            source.version.store(encryption, Ordering::Relaxed);
            {
                let mut params = source.params.lock().unwrap();
                params.insert("entries".into(), entries.to_string());
                params.insert("names".into(), names.to_string());
            }
            source.setFiles(Some(Vec::new()));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "NotImplementedException")) })
    }

    fn writeData<'a>(&'a self, _source: &'a BinaryArchive, _w: Option<&'a mut dyn std::io::Write>, _file: &'a Arc<FileSource>, _data: Stream, _option: &'a Tag) -> Task<'a, ()> {
        Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "NotImplementedException")) })
    }
}

fn streamLen(r: &mut dyn VfsRead) -> io::Result<u64> {
    let pos = r.stream_position()?;
    let end = r.seek(SeekFrom::End(0))?;
    r.seek(SeekFrom::Start(pos))?;
    Ok(end)
}

fn take(r: &mut dyn VfsRead, n: usize) -> io::Result<Vec<u8>> {
    let mut buf = vec![0u8; n];
    r.read_exact(&mut buf).map_err(|_| bad())?;
    Ok(buf)
}

fn bad() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Rpf: bad magic") }
fn short() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Rpf: short") }
