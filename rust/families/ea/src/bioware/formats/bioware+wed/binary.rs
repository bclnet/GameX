// PORT-SOURCE: Families/GameX.EA/Bioware/Formats/Wed/Binary.cs
// PORT-SHA: d86123ec5c768080
// PORT-STATUS: partial
//
// Bioware Infinity WED V1.3. Overlay 0 is a grid of 64px cells. An EE tileset record is
// page, x, y. The first frame of a cell is kept. A page of -1 is empty.
// A tileset whose record size is not 12 is classic and places no cells.

use std::io::{self, Error, ErrorKind, Read};
use std::sync::Arc;

use gamex::binary::{Archive, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};

pub const Tile: i32 = 64;
pub const PageSize: i32 = 1024;

#[derive(Clone, Copy)]
pub struct WedTile {
    pub Page: i32,
    pub X: i32,
    pub Y: i32,
}

#[derive(Clone)]
pub struct Binary_Wed {
    pub Width: i32,
    pub Height: i32,
    pub Tileset: String,
    pub TileSize: i32,
    pub Classic: bool,
    pub Tiles: Vec<WedTile>,
    pub Pages: Vec<Option<String>>,
    index: Vec<i32>,
}

impl Binary_Wed {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            let mut wed = parse(&data)?;
            if wed.Width > 0 && wed.Height > 0 {
                let arc = s.asBinaryArchive().ok_or_else(|| bad(&format!("Binary_Wed: {}.tis", wed.Tileset)))?;
                loadTiles(&mut wed, arc).await?;
            }
            Ok(Tag::Info(Arc::new(wed)))
        })
    }
}

impl IHaveMetaInfo for Binary_Wed {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let name = file
            .map(|f| f.path.rsplit(['\\', '/']).next().filter(|s| !s.is_empty()).unwrap_or("wed").to_string())
            .unwrap_or_else(|| "wed".into());
        vec![
            MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
                type_: "Object".into(),
                name,
                value: Tag::Info(Arc::new(self.clone())),
                ..Default::default()
            })), vec![], false),
            MetaInfo::new(Some(format!("WED {} {}x{}", self.Tileset, self.Width, self.Height)), Tag::None, vec![], false),
            MetaInfo::new(Some(format!("TileSize: {}", self.TileSize)), Tag::None, vec![], false),
            MetaInfo::new(Some(format!("Classic: {}", self.Classic)), Tag::None, vec![], false),
            MetaInfo::new(Some(format!("Pages: {}", self.Pages.len())), Tag::None, vec![], false),
        ]
    }
}

/// AR0200 page 14 is A020014.pvrz.
pub fn pageFile(tileset: &str, page: i32) -> String {
    let body = if tileset.chars().count() >= 2 {
        let mut chars = tileset.chars();
        let first = chars.next().unwrap_or('\0');
        chars.next();
        format!("{first}{}", chars.as_str())
    } else {
        tileset.to_string()
    };
    format!("{body}{page:02}.pvrz")
}

fn parse(data: &[u8]) -> io::Result<Binary_Wed> {
    if data.len() < 32 || &data[..8] != b"WED V1.3" { return Err(bad("Binary_Wed: WED")); }
    if u32At(data, 8)? < 1 { return Err(bad("Binary_Wed: WED")); }
    let ov = u32At(data, 16)? as usize;
    need(data, ov, 24)?;
    let width = u16At(data, ov)? as i32;
    let height = u16At(data, ov + 2)? as i32;
    let tileset = String::from_utf8_lossy(&data[ov + 4..ov + 12]).trim_end_matches(['\0', ' ']).to_string();
    let tilemap = u32At(data, ov + 16)? as usize;
    let lookup = u32At(data, ov + 20)? as usize;
    if width < 0 || height < 0 || tileset.is_empty() { return Err(bad("Binary_Wed: WED")); }
    let count = width as usize * height as usize;
    let mut tiles = vec![WedTile { Page: -1, X: 0, Y: 0 }; count];
    let mut index = vec![-1; count];
    if count > 0 {
        need(data, tilemap, count * 10)?;
        for i in 0..count {
            let o = tilemap + i * 10;
            let frames = u16At(data, o + 2)? as i32;
            if frames == 0 { continue; }
            let at = lookup + u16At(data, o)? as usize * 2;
            need(data, at, 2)?;
            index[i] = u16At(data, at)? as i32;
        }
    }
    Ok(Binary_Wed { Width: width, Height: height, Tileset: tileset, TileSize: 0, Classic: false, Tiles: tiles, Pages: Vec::new(), index })
}

async fn loadTiles(wed: &mut Binary_Wed, arc: &BinaryArchive) -> io::Result<()> {
    let name = format!("{}.tis", wed.Tileset);
    let hit = find(arc, &name).ok_or_else(|| bad(&format!("Binary_Wed: {name}")))?;
    let none = Tag::None;
    let mut stream = arc.readData(&hit, &none).await?.ok_or_else(|| bad("Binary_Wed: truncated"))?;
    let mut data = Vec::new();
    stream.read_to_end(&mut data)?;
    let (records, tileSize, classic) = recordsOf(&data)?;
    wed.TileSize = tileSize;
    wed.Classic = classic;
    let mut max = -1;
    for i in 0..wed.index.len() {
        wed.Tiles[i] = WedTile { Page: -1, X: 0, Y: 0 };
        if classic || records.is_none() || wed.index[i] < 0 { continue; }
        let rows = records.as_ref().unwrap();
        let index = wed.index[i] as usize;
        if index >= rows.len() { return Err(bad("Binary_Wed: tile")); }
        let rec = rows[index];
        wed.Tiles[i] = rec;
        if rec.Page > max { max = rec.Page; }
    }
    if max < 0 { wed.Pages = Vec::new(); return Ok(()); }
    let mut pages = vec![None; max as usize + 1];
    let mut used = vec![false; pages.len()];
    for tile in &wed.Tiles {
        if tile.Page >= 0 { used[tile.Page as usize] = true; }
    }
    for page in 0..pages.len() {
        if !used[page] { continue; }
        let file = pageFile(&wed.Tileset, page as i32);
        pages[page] = Some(match find(arc, &file) {
            Some(hit) => hit.path.replace('\\', "/"),
            None => file,
        });
    }
    wed.Pages = pages;
    Ok(())
}

fn recordsOf(data: &[u8]) -> io::Result<(Option<Vec<WedTile>>, i32, bool)> {
    if data.len() >= 24 && &data[..8] == b"TIS V1  " {
        let count = u32At(data, 8)? as usize;
        let tileSize = u32At(data, 12)? as i32;
        let offset = u32At(data, 20)? as usize;
        if tileSize != 12 { return Ok((None, tileSize, true)); }
        need(data, offset, count * 12)?;
        return Ok((Some(readRecords(data, offset, count)?), 12, false));
    }
    if data.len() % 12 != 0 { return Err(bad("Binary_Wed: tileset")); }
    Ok((Some(readRecords(data, 0, data.len() / 12)?), 12, false))
}

fn readRecords(data: &[u8], offset: usize, count: usize) -> io::Result<Vec<WedTile>> {
    let mut rows = Vec::with_capacity(count);
    for i in 0..count {
        let o = offset + i * 12;
        rows.push(WedTile { Page: i32At(data, o)?, X: i32At(data, o + 4)?, Y: i32At(data, o + 8)? });
    }
    Ok(rows)
}

fn find(arc: &BinaryArchive, name: &str) -> Option<Arc<FileSource>> {
    let tail = format!("/{name}");
    arc.files()?.into_iter().find(|f| {
        let path = f.path.replace('\\', "/");
        path.eq_ignore_ascii_case(name) || path.len() >= tail.len() && path[path.len() - tail.len()..].eq_ignore_ascii_case(&tail)
    })
}

fn need(data: &[u8], at: usize, n: usize) -> io::Result<()> {
    if n == 0 { return Ok(()); }
    if at.checked_add(n).map(|end| end > data.len()).unwrap_or(true) { return Err(bad("Binary_Wed: truncated")); }
    Ok(())
}

fn bad(msg: &str) -> Error { Error::new(ErrorKind::InvalidData, msg) }
fn u16At(d: &[u8], o: usize) -> io::Result<u16> { need(d, o, 2)?; Ok(u16::from_le_bytes([d[o], d[o + 1]])) }
fn u32At(d: &[u8], o: usize) -> io::Result<u32> { need(d, o, 4)?; Ok(u32::from_le_bytes(d[o..o + 4].try_into().unwrap())) }
fn i32At(d: &[u8], o: usize) -> io::Result<i32> { need(d, o, 4)?; Ok(i32::from_le_bytes(d[o..o + 4].try_into().unwrap())) }
