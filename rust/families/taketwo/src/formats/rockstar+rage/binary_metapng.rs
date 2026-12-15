// PORT-SOURCE: Families/GameX.TakeTwo/Formats/Rockstar+Rage/Binary_MetaPng.cs
// PORT-STATUS: partial
//
// metadata.dat stores a PNG directory in front of the packed images. The pairs after the META timestamp are not this directory.
// Five big-endian uint32s: the image count, that count again, zero, the offset-table size, and the packed size.
// The table is that many big-endian cumulative ends, relative to the first PNG.
// Image i starts at the previous end, or at the first PNG for i = 0. Those starts are the file offsets. Pixels are not decoded.

use std::io::{self, Error, ErrorKind, Read};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};

const SIG: [u8; 8] = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

// #region Binary_MetaPng

#[derive(Clone, Debug)]
pub struct PngRange {
    pub Offset: i32,
    pub Size: i32,
}

#[derive(Clone, Debug)]
pub struct Binary_MetaPng {
    pub Ranges: Vec<PngRange>,
}

impl Binary_MetaPng {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        if data.len() < 8 || u32At(data, 0) != Some(2) || &data[4..8] != b"META" { return Err(metaBad("Binary_MetaPng: meta")); }
        let mut at = 0usize;
        while let Some(rel) = data[at..].windows(8).position(|w| w == SIG) {
            let baseAt = at + rel;
            if let Some(ranges) = tryDirectory(data, baseAt) { return Ok(Self { Ranges: ranges }); }
            at = baseAt + 1;
        }
        Err(metaBad("Binary_MetaPng: png"))
    }
}

impl IHaveMetaInfo for Binary_MetaPng {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Count: {}", self.Ranges.len()))];
        for range in &self.Ranges { items.push(metaLine(format!("Offset: {} Size: {}", range.Offset, range.Size))); }
        vec![MetaInfo::new(Some("MetaPng".into()), Tag::None, items, false)]
    }
}

fn tryDirectory(data: &[u8], baseAt: usize) -> Option<Vec<PngRange>> {
    let mut ends = Vec::new();
    let mut prev = i32::MAX;
    let mut pos = baseAt as isize - 4;
    while pos >= 0 {
        let Some(v) = u32At(data, pos as usize) else { break; };
        if v <= 0 || v >= prev { break; }
        ends.push(v);
        prev = v;
        pos -= 4;
    }
    ends.reverse();
    let n = ends.len();
    if n == 0 || n.saturating_mul(4).saturating_add(20) > baseAt { return None; }
    let header = baseAt - n * 4 - 20;
    let count = u32At(data, header)?;
    let repeat = u32At(data, header + 4)?;
    let zero = u32At(data, header + 8)?;
    let tableBytes = u32At(data, header + 12)?;
    let payload = u32At(data, header + 16)?;
    if count != n as i32 || repeat != n as i32 || zero != 0 || tableBytes != (n * 4) as i32 || payload != ends[n - 1] { return None; }
    if payload < 0 || payload as usize > data.len() - baseAt { return None; }
    let mut ranges = Vec::with_capacity(n);
    let mut rel = 0i32;
    for end in ends {
        let absS = baseAt as i32 + rel;
        let absE = baseAt as i32 + end;
        if absS < 0 || absE < absS || !pngEnds(data, absS as usize, absE as usize) { return None; }
        ranges.push(PngRange { Offset: absS, Size: end - rel });
        rel = end;
    }
    Some(ranges)
}

fn pngEnds(data: &[u8], start: usize, end: usize) -> bool {
    if end < start + 20 || end > data.len() || data[start..start + 8] != SIG { return false; }
    let mut pos = start + 8;
    let mut seen = false;
    let mut ln = -1i32;
    while pos + 8 <= end {
        let Some(n) = u32At(data, pos) else { return false; };
        ln = n;
        let iend = &data[pos + 4..pos + 8] == b"IEND";
        if ln < 0 || end - pos < 12 || ln as usize > (end - pos) - 12 { return false; }
        pos += 12 + ln as usize;
        if iend { seen = true; break; }
    }
    seen && pos == end && ln == 0
}

fn u32At(data: &[u8], o: usize) -> Option<i32> {
    let bytes: [u8; 4] = data.get(o..o + 4)?.try_into().ok()?;
    i32::try_from(u32::from_be_bytes(bytes)).ok()
}

fn metaBad(msg: &str) -> Error { Error::new(ErrorKind::InvalidData, msg) }
fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

// #endregion
