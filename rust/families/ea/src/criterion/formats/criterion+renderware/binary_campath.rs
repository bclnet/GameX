// PORT-SOURCE: Families/GameX.EA/Formats/Criterion+RenderWare/Binary_CamPath.cs
// PORT-STATUS: partial
//
// A cuts.img .dat is the camera path CCamera::LoadPathSplines reads. The text ends at the first 0 byte.
// The file is four semicolon-terminated splines and a closing semicolon: field of view, up angle,
// camera source, and camera front. A spline is an integer frame count, then key lines, then a semicolon.
// A key is a time with an f suffix, then three comma-separated values on the first two splines or nine
// on the last two, and a trailing comma. The number of key lines is the frame count, or one more.
// PORT-SHA is not stamped.

use std::io::{self, Error, ErrorKind, Read};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};

// #region Binary_CamPath

#[derive(Clone, Debug)]
pub struct CamKey {
    pub Time: f32,
    pub Values: Vec<f32>,
}

#[derive(Clone, Debug)]
pub struct CamSpline {
    pub Frames: i32,
    pub Keys: Vec<CamKey>,
}

#[derive(Clone, Debug)]
pub struct Binary_CamPath {
    pub Fov: CamSpline,
    pub Up: CamSpline,
    pub Source: CamSpline,
    pub Front: CamSpline,
}

impl Binary_CamPath {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let n = data.iter().position(|b| *b == 0).unwrap_or(data.len());
        let text: String = data[..n].iter().map(|b| *b as char).collect();
        let rows: Vec<String> = text.split('\n').filter_map(|raw| {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            let word = line.trim();
            if word.is_empty() { None } else { Some(word.to_string()) }
        }).collect();
        let mut i = 0usize;
        let path = Self {
            Fov: take(&rows, &mut i, 3)?, Up: take(&rows, &mut i, 3)?, Source: take(&rows, &mut i, 9)?, Front: take(&rows, &mut i, 9)?,
        };
        let close = at(&rows, &mut i);
        if close.is_none() { return Err(camTrunc()); }
        if close != Some(";") { return Err(camLine()); }
        if at(&rows, &mut i).is_some() { return Err(camLine()); }
        Ok(path)
    }
}

impl IHaveMetaInfo for Binary_CamPath {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![
            metaLine(format!("Fov: {}", self.Fov.Frames)), metaLine(format!("Up: {}", self.Up.Frames)),
            metaLine(format!("Source: {}", self.Source.Frames)), metaLine(format!("Front: {}", self.Front.Frames)),
        ];
        if let Some(key) = self.Fov.Keys.first() {
            items.push(metaLine(format!("Time: {}", key.Time)));
            if let Some(lane) = key.Values.first() { items.push(metaLine(format!("Lane: {lane}"))); }
        }
        vec![MetaInfo::new(Some("CamPath".into()), Tag::None, items, false)]
    }
}

fn take(rows: &[String], i: &mut usize, width: usize) -> io::Result<CamSpline> {
    let head = at(rows, i).ok_or_else(camTrunc)?;
    let frames = count(head).ok_or_else(camLine)?;
    let mut keys = Vec::new();
    loop {
        let line = at(rows, i).ok_or_else(camTrunc)?;
        if line == ";" { break; }
        keys.push(key(line, width)?);
    }
    if keys.len() != frames as usize && keys.len() != frames as usize + 1 { return Err(camLine()); }
    Ok(CamSpline { Frames: frames, Keys: keys })
}

fn at<'a>(rows: &'a [String], i: &mut usize) -> Option<&'a str> {
    if *i >= rows.len() { return None; }
    let row = rows[*i].as_str();
    *i += 1;
    Some(row)
}

fn key(line: &str, width: usize) -> io::Result<CamKey> {
    if line.len() < 2 || !line.ends_with(',') { return Err(camLine()); }
    let parts: Vec<&str> = line[..line.len() - 1].split(',').collect();
    if parts.len() != width + 1 { return Err(camLine()); }
    let token = parts[0];
    if token.len() < 2 || !token.ends_with('f') { return Err(camLine()); }
    let mut values = Vec::with_capacity(width);
    for part in &parts[1..] { values.push(camF(part)?); }
    Ok(CamKey { Time: camF(&token[..token.len() - 1])?, Values: values })
}

fn count(line: &str) -> Option<i32> {
    if line.len() < 2 || !line.ends_with(',') { return None; }
    let body = &line[..line.len() - 1];
    if body.is_empty() || !body.bytes().all(|b| b.is_ascii_digit()) { return None; }
    body.parse::<i32>().ok()
}

fn camF(s: &str) -> io::Result<f32> { s.parse::<f32>().map_err(|_| camLine()) }
fn camLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_CamPath: line") }
fn camTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_CamPath: truncated") }
fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::Path;

    fn sample() -> &'static [u8] {
        b"1,\r\n0f,1.5,1.5,1.5,\r\n;\r\n1,\r\n0f,0,0,0,\r\n0f,0,0,0,\r\n;\r\n1,\r\n0f,1,2,3,1,2,3,1,2,3,\r\n;\r\n1,\r\n0f,4,5,6,4,5,6,4,5,6,\r\n;\r\n;\r\n"
    }

    #[test]
    fn camPathKeepsTheSplinesAndARepeatedTime() {
        let path = Binary_CamPath::read(sample()).unwrap();
        assert_eq!(path.Fov.Frames, 1);
        assert_eq!(path.Fov.Keys.len(), 1);
        assert_eq!(path.Fov.Keys[0].Time, "0".parse::<f32>().unwrap());
        assert_eq!(path.Fov.Keys[0].Values, vec!["1.5".parse::<f32>().unwrap(); 3]);
        assert_eq!(path.Up.Frames, 1);
        assert_eq!(path.Up.Keys.len(), 2);
        assert_eq!(path.Source.Frames, 1);
        assert_eq!(path.Source.Keys[0].Values.len(), 9);
        assert_eq!(path.Front.Keys[0].Values[0], "4".parse::<f32>().unwrap());
        assert!(Binary_CamPath::read(b"1,\n0f,1,1,\n;\n").unwrap_err().to_string().contains("line"));
        assert!(Binary_CamPath::read(b"2,\n0f,1,1,1,\n;\n1,\n0f,0,0,0,\n;\n1,\n0f,1,2,3,1,2,3,1,2,3,\n;\n1,\n0f,4,5,6,4,5,6,4,5,6,\n;\n;\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn camPathReadsTheRetailCuts() {
        let root = [
            r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City",
            r"C:\Users\smorey01\Games\Grand Theft Auto Vice City",
            r"C:\_GITHUB\Grand Theft Auto Vice City",
        ].into_iter().map(Path::new).find(|p| p.join(r"anim\cuts.img").is_file());
        let Some(root) = root else { return; };
        let dir = std::fs::read(root.join(r"anim\cuts.dir")).unwrap();
        let img = std::fs::read(root.join(r"anim\cuts.img")).unwrap();
        let mut n = 0usize;
        let mut ass = None;
        let mut cnt = None;
        for rec in dir.chunks(32) {
            let end = rec[8..32].iter().position(|b| *b == 0).unwrap_or(24);
            let name: String = rec[8..8 + end].iter().map(|b| *b as char).collect();
            if !name.ends_with(".dat") { continue; }
            let off = u32::from_le_bytes(rec[0..4].try_into().unwrap()) as usize * 2048;
            let size = u32::from_le_bytes(rec[4..8].try_into().unwrap()) as usize * 2048;
            let body = &img[off..off + size];
            let path = Binary_CamPath::read(body).unwrap();
            n += 1;
            if name == "ass_1.dat" { ass = Some(path); }
            if name == "cnt_1a.dat" { cnt = Some(path); }
        }
        assert_eq!(n, 72);
        let ass = ass.unwrap();
        assert_eq!(ass.Fov.Frames, 2);
        assert_eq!(ass.Fov.Keys.len(), 2);
        assert_eq!(ass.Fov.Keys[0].Time, "0".parse::<f32>().unwrap());
        assert_eq!(ass.Fov.Keys[0].Values[0], "83.9744".parse::<f32>().unwrap());
        assert_eq!(ass.Up.Frames, 2);
        assert_eq!(ass.Source.Frames, 2);
        assert_eq!(ass.Source.Keys[0].Values[0], "1.45081".parse::<f32>().unwrap());
        assert_eq!(ass.Front.Frames, 2);
        let cnt = cnt.unwrap();
        assert_eq!(cnt.Up.Frames, 3);
        assert_eq!(cnt.Up.Keys.len(), 4);
    }
}
