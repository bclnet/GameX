// PORT-SOURCE: Families/GameX.EA/Formats/Criterion+RenderWare/Binary_Train.cs
// PORT-STATUS: partial
//
// Binary_Train reads train.dat and train2.dat. Each line is comma-separated numbers.
// The first data line sets how many numbers a line has. An empty line is skipped.
// A line whose first non-whitespace character is ; is a comment.
// A line with a different count throws.
// Binary_Path reads flight.dat, flight2.dat, flight3.dat, and spath0.dat.
// The first line is an integer count. Each following line is three floats, x y z.

use std::io::{self, Error, ErrorKind, Read};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};
use glam::Vec3;

// #region Binary_Train

#[derive(Clone, Debug)]
pub struct Binary_Train {
    pub Numbers: i32,
    pub Lines: Vec<Vec<f32>>,
}

impl Binary_Train {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut lines = Vec::new();
        let mut numbers = 0i32;
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            let word = line.trim();
            if word.is_empty() || word.starts_with(';') { continue; }
            let tokens: Vec<&str> = word.split(',').map(|s| s.trim()).filter(|s| !s.is_empty()).collect();
            if tokens.is_empty() { continue; }
            if numbers == 0 { numbers = tokens.len() as i32; }
            else if tokens.len() as i32 != numbers { return Err(trainLine()); }
            let mut values = Vec::with_capacity(tokens.len());
            for token in tokens { values.push(trainF(token)?); }
            lines.push(values);
        }
        Ok(Self { Numbers: numbers, Lines: lines })
    }
}

impl IHaveMetaInfo for Binary_Train {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Lines: {}", self.Lines.len())), metaLine(format!("Numbers: {}", self.Numbers))];
        if let Some(line) = self.Lines.first() {
            if let Some(x) = line.first() { items.push(metaLine(format!("X: {x}"))); }
        }
        vec![MetaInfo::new(Some("Train".into()), Tag::None, items, false)]
    }
}

fn trainF(s: &str) -> io::Result<f32> { s.parse::<f32>().map_err(|_| trainLine()) }
fn trainLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Train: line") }

// #endregion

// flight.dat, flight2.dat, flight3.dat, and spath0.dat start with an integer count.
// Each following line is three floats, x y z. The stored points must match that count.

// #region Binary_Path

#[derive(Clone, Debug)]
pub struct Binary_Path {
    pub Points: Vec<Vec3>,
}

impl Binary_Path {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut points = Vec::new();
        let mut count: Option<i32> = None;
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            let word = line.trim();
            if word.is_empty() { continue; }
            let tokens: Vec<&str> = word.split([' ', '\t']).filter(|s| !s.is_empty()).collect();
            if count.is_none() {
                if tokens.len() != 1 { return Err(pathLine()); }
                count = Some(pathI(tokens[0])?);
                continue;
            }
            if tokens.len() != 3 { return Err(pathLine()); }
            points.push(Vec3::new(pathF(tokens[0])?, pathF(tokens[1])?, pathF(tokens[2])?));
        }
        let Some(count) = count else { return Err(pathTrunc()); };
        if points.len() as i32 != count { return Err(pathTrunc()); }
        Ok(Self { Points: points })
    }
}

impl IHaveMetaInfo for Binary_Path {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Points: {}", self.Points.len()))];
        if let Some(point) = self.Points.first() {
            items.push(metaLine(format!("Point: {} {} {}", point.x, point.y, point.z)));
        }
        vec![MetaInfo::new(Some("Path".into()), Tag::None, items, false)]
    }
}

fn pathF(s: &str) -> io::Result<f32> { s.parse::<f32>().map_err(|_| pathLine()) }
fn pathI(s: &str) -> io::Result<i32> { s.parse::<i32>().map_err(|_| pathLine()) }
fn pathTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Path: truncated") }
fn pathLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Path: line") }
fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::Path;

    fn retail(rel: &str) -> Option<Vec<u8>> {
        let path = Path::new(r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City").join(rel);
        if !path.is_file() { return None; }
        Some(std::fs::read(path).unwrap())
    }

    fn fileName(path: &str) -> &str { path.rsplit(['\\', '/']).next().unwrap_or(path) }

    fn kind(path: &str) -> &'static str {
        let name = fileName(path);
        if name.eq_ignore_ascii_case("train.dat") || name.eq_ignore_ascii_case("train2.dat") { "Binary_Train" }
        else if name.eq_ignore_ascii_case("flight.dat") || name.eq_ignore_ascii_case("flight2.dat") || name.eq_ignore_ascii_case("flight3.dat") || name.eq_ignore_ascii_case("spath0.dat") { "Binary_Path" }
        else { "" }
    }

    #[test]
    fn trainKeepsTheWidthAndSkipsTheSemicolon() {
        let text = b"1.5,2,3,\n\n4,5,6,\n;\n";
        let train = Binary_Train::read(text).unwrap();
        assert_eq!(train.Numbers, 3);
        assert_eq!(train.Lines.len(), 2);
        assert_eq!(train.Lines[0][0], "1.5".parse::<f32>().unwrap());
        assert!(Binary_Train::read(b"1,2,3,\n4,5,\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn pathKeepsThePoints() {
        let text = b"2\n1 2 3\n4 5 6\n";
        let path = Binary_Path::read(text).unwrap();
        assert_eq!(path.Points.len(), 2);
        assert_eq!(path.Points[0].x, 1.0);
        assert!(Binary_Path::read(b"2\n1 2 3\n").unwrap_err().to_string().contains("truncated"));
        assert!(Binary_Path::read(b"1\n1 2\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn fileNamesSelectTheReader() {
        assert_eq!(kind("train.dat"), "Binary_Train");
        assert_eq!(kind(r"data\train.dat"), "Binary_Train");
        assert_eq!(kind("train2.dat"), "Binary_Train");
        assert_eq!(kind(r"data/TRAIN2.DAT"), "Binary_Train");
        assert_eq!(kind("flight.dat"), "Binary_Path");
        assert_eq!(kind(r"data\paths\flight.dat"), "Binary_Path");
        assert_eq!(kind("flight2.dat"), "Binary_Path");
        assert_eq!(kind("flight3.dat"), "Binary_Path");
        assert_eq!(kind(r"data\paths\spath0.dat"), "Binary_Path");
        assert_eq!(kind("weapon.dat"), "");
        assert_eq!(kind("flight4.dat"), "");
    }

    #[test]
    fn trainDatReadsTheRetailFile() {
        let Some(data) = retail(r"data\train.dat") else { return; };
        let train = Binary_Train::read(&data).unwrap();
        assert_eq!(train.Lines.len(), 25);
        assert_eq!(train.Numbers, 14);
        assert_eq!(train.Lines[0][0], "828.765".parse::<f32>().unwrap());
        assert_eq!(train.Lines[0][1], "-397.226".parse::<f32>().unwrap());
        assert_eq!(train.Lines[0][2], "20.411".parse::<f32>().unwrap());
    }

    #[test]
    fn train2DatReadsTheRetailFile() {
        let Some(data) = retail(r"data\train2.dat") else { return; };
        let train = Binary_Train::read(&data).unwrap();
        assert_eq!(train.Lines.len(), 38);
        assert_eq!(train.Numbers, 14);
        assert_eq!(train.Lines[0][0], "-617.376".parse::<f32>().unwrap());
        assert_eq!(train.Lines[0][1], "-462.214".parse::<f32>().unwrap());
        assert_eq!(train.Lines[0][2], "-8.29223".parse::<f32>().unwrap());
    }

    #[test]
    fn flightDatReadsTheRetailFile() {
        let Some(data) = retail(r"data\paths\flight.dat") else { return; };
        let path = Binary_Path::read(&data).unwrap();
        assert_eq!(path.Points.len(), 336);
        assert_eq!(path.Points[0].x, "-1660.49".parse::<f32>().unwrap());
        assert_eq!(path.Points[0].y, "-1022.6".parse::<f32>().unwrap());
        assert_eq!(path.Points[0].z, "-5.11059".parse::<f32>().unwrap());
    }

    #[test]
    fn flight2DatReadsTheRetailFile() {
        let Some(data) = retail(r"data\paths\flight2.dat") else { return; };
        let path = Binary_Path::read(&data).unwrap();
        assert_eq!(path.Points.len(), 158);
        assert_eq!(path.Points[0].x, "275.163".parse::<f32>().unwrap());
        assert_eq!(path.Points[0].y, "1544.91".parse::<f32>().unwrap());
        assert_eq!(path.Points[0].z, "80.0".parse::<f32>().unwrap());
    }

    #[test]
    fn flight3DatReadsTheRetailFile() {
        let Some(data) = retail(r"data\paths\flight3.dat") else { return; };
        let path = Binary_Path::read(&data).unwrap();
        assert_eq!(path.Points.len(), 485);
        assert_eq!(path.Points[0].x, "-732.181".parse::<f32>().unwrap());
        assert_eq!(path.Points[0].y, "-1033.31".parse::<f32>().unwrap());
        assert_eq!(path.Points[0].z, "69.1056".parse::<f32>().unwrap());
    }

    #[test]
    fn spath0DatReadsTheRetailFile() {
        let Some(data) = retail(r"data\paths\spath0.dat") else { return; };
        let path = Binary_Path::read(&data).unwrap();
        assert_eq!(path.Points.len(), 79);
        assert_eq!(path.Points[0].x, "-375.499".parse::<f32>().unwrap());
        assert_eq!(path.Points[0].y, "-1345.18".parse::<f32>().unwrap());
        assert_eq!(path.Points[0].z, "9.811".parse::<f32>().unwrap());
    }
}
