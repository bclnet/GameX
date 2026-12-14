// PORT-SOURCE: Families/GameX.EA/Formats/Criterion+RenderWare/Binary_Timecyc.cs
// PORT-STATUS: partial
//
// timecyc.dat is whitespace-separated text. A line whose first two characters are // is a comment.
// More than two slashes and a name is a weather banner. Each weather has 24 data lines.
// The first column comment names the fields. Nine unmarked columns are RGB, later unmarked columns are one number,
// a name ending in RGB is three numbers, and RGBA is four. Sky top and Sky bot stay one column.
// PORT-SHA is not stamped.

use std::io::{self, Error, ErrorKind, Read};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};

// #region Binary_Timecyc

#[derive(Clone, Debug)]
pub struct Weather {
    pub Name: String,
    pub Hours: Vec<Hour>,
}

#[derive(Clone, Debug)]
pub struct Hour {
    pub Values: Vec<Vec<f32>>,
}

#[derive(Clone, Debug)]
pub struct Binary_Timecyc {
    pub Columns: Vec<String>,
    pub Weathers: Vec<Weather>,
}

impl Binary_Timecyc {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut weathers = Vec::new();
        let mut columns: Option<Vec<String>> = None;
        let mut widths: Option<Vec<usize>> = None;
        let mut weather: Option<String> = None;
        let mut hours: Vec<Hour> = Vec::new();
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            if line.is_empty() { continue; }
            if line.len() >= 2 && line.as_bytes()[0] == b'/' && line.as_bytes()[1] == b'/' {
                if let Some(name) = banner(line) {
                    if let Some(open) = weather.take() {
                        if hours.len() != 24 { return Err(timecycTrunc()); }
                        weathers.push(Weather { Name: open, Hours: hours });
                    }
                    weather = Some(name);
                    hours = Vec::new();
                    continue;
                }
                if columns.is_none() {
                    let names = headerNames(&commentText(line));
                    if names.len() > 1 {
                        widths = Some(columnWidths(&names));
                        columns = Some(names);
                    }
                }
                continue;
            }
            let word = line.trim();
            if word.is_empty() { continue; }
            let Some(widths) = widths.as_ref() else { return Err(timecycLine()); };
            if weather.is_none() { return Err(timecycLine()); }
            let tokens: Vec<&str> = word.split([' ', '\t']).filter(|s| !s.is_empty()).collect();
            let count: usize = widths.iter().sum();
            if tokens.len() != count { return Err(timecycLine()); }
            let mut cells = Vec::with_capacity(widths.len());
            let mut at = 0;
            for width in widths {
                let mut cell = Vec::with_capacity(*width);
                for _ in 0..*width {
                    cell.push(timecycF(tokens[at])?);
                    at += 1;
                }
                cells.push(cell);
            }
            hours.push(Hour { Values: cells });
        }
        let Some(name) = weather else { return Err(timecycTrunc()); };
        if hours.len() != 24 { return Err(timecycTrunc()); }
        weathers.push(Weather { Name: name, Hours: hours });
        let Some(columns) = columns else { return Err(timecycLine()); };
        Ok(Self { Columns: columns, Weathers: weathers })
    }
}

impl IHaveMetaInfo for Binary_Timecyc {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Weathers: {}", self.Weathers.len()))];
        if let Some(weather) = self.Weathers.first() {
            items.push(metaLine(format!("Weather: {}", weather.Name)));
            items.push(metaLine(format!("Hours: {}", weather.Hours.len())));
        }
        vec![MetaInfo::new(Some("Timecyc".into()), Tag::None, items, false)]
    }
}

fn banner(line: &str) -> Option<String> {
    let n = line.chars().take_while(|c| *c == '/').count();
    if n <= 2 { return None; }
    let name = line[n..].trim();
    if name.is_empty() { None } else { Some(name.to_string()) }
}

fn commentText(line: &str) -> String {
    let n = line.chars().take_while(|c| *c == '/').count();
    line[n..].trim().to_string()
}

fn headerNames(text: &str) -> Vec<String> {
    let tokens: Vec<&str> = text.split([' ', '\t']).filter(|s| !s.is_empty()).collect();
    let mut names = Vec::new();
    let mut i = 0;
    while i < tokens.len() {
        if i + 1 < tokens.len() && tokens[i].eq_ignore_ascii_case("Sky") && (tokens[i + 1].eq_ignore_ascii_case("top") || tokens[i + 1].eq_ignore_ascii_case("bot")) {
            names.push(format!("{} {}", tokens[i], tokens[i + 1]));
            i += 2;
        } else {
            names.push(tokens[i].to_string());
            i += 1;
        }
    }
    names
}

fn columnWidths(names: &[String]) -> Vec<usize> {
    let mut plain = 0i32;
    names.iter().map(|name| columnWidth(name, &mut plain)).collect()
}

fn columnWidth(name: &str, plain: &mut i32) -> usize {
    let lower = name.to_ascii_lowercase();
    if lower.ends_with("rgba") { return 4; }
    if lower.ends_with("rgb") { return 3; }
    if *plain < 9 { *plain += 1; return 3; }
    1
}

fn timecycF(s: &str) -> io::Result<f32> { s.parse::<f32>().map_err(|_| timecycLine()) }
fn timecycTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Timecyc: truncated") }
fn timecycLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Timecyc: line") }
fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::Path;

    fn header() -> &'static str {
        "// Amb Amb_Obj Amb_bl Amb_Obj_bl Dir Sky top Sky bot SunCore SunCorona SunSz SprSz SprBght Shdw LightShd PoleShd FarClp FogSt LightOnGround LowCloudsRGB TopCloudRGB BottomCloudRGB BlurRGB WaterRGBA\n"
    }

    fn row() -> String {
        let mut tokens = vec!["1"; 52];
        tokens[0] = "55";
        tokens[1] = "55";
        tokens[2] = "45";
        tokens[18] = "05";
        tokens[19] = "05";
        tokens[20] = "05";
        tokens[34] = "-22.0";
        tokens[45] = "056";
        tokens[46] = "038";
        tokens[47] = "000";
        tokens[48] = "85";
        tokens[49] = "85";
        tokens[50] = "65";
        tokens[51] = "192";
        format!("{}\n", tokens.join(" "))
    }

    #[test]
    fn timecycKeepsTwentyFourHours() {
        let mut text = String::from("////// SUNNY\n");
        text.push_str(header());
        text.push_str("// Midnight\n");
        let line = row();
        for _ in 0..24 { text.push_str(&line); }
        let t = Binary_Timecyc::read(text.as_bytes()).unwrap();
        assert_eq!(t.Columns[0], "Amb");
        assert_eq!(t.Columns[5], "Sky top");
        assert_eq!(t.Columns[6], "Sky bot");
        assert_eq!(t.Columns.last().unwrap(), "WaterRGBA");
        assert_eq!(t.Weathers.len(), 1);
        assert_eq!(t.Weathers[0].Name, "SUNNY");
        assert_eq!(t.Weathers[0].Hours.len(), 24);
        assert_eq!(t.Weathers[0].Hours[0].Values[0], vec![55.0, 55.0, 45.0]);
        assert_eq!(t.Weathers[0].Hours[0].Values[6], vec![5.0, 5.0, 5.0]);
        assert_eq!(t.Weathers[0].Hours[0].Values[16], vec!["-22.0".parse::<f32>().unwrap()]);
        assert_eq!(t.Weathers[0].Hours[0].Values[21], vec![56.0, 38.0, 0.0]);
        assert_eq!(t.Weathers[0].Hours[0].Values[22], vec![85.0, 85.0, 65.0, 192.0]);
        assert!(Binary_Timecyc::read(b"////// SUNNY\n// Amb Amb_Obj\n1 2\n").unwrap_err().to_string().contains("line"));
        assert!(Binary_Timecyc::read(format!("////// SUNNY\n{}{}", header(), line).as_bytes()).unwrap_err().to_string().contains("truncated"));
        assert!(Binary_Timecyc::read(b"// only\n").unwrap_err().to_string().contains("truncated"));
    }

    #[test]
    fn timecycDatReadsTheRetailFile() {
        let path = [
            r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City",
            r"C:\Users\smorey01\Games\Grand Theft Auto Vice City",
            r"C:\_GITHUB\Grand Theft Auto Vice City",
        ].into_iter().map(|root| Path::new(root).join(r"data\timecyc.dat")).find(|p| p.is_file());
        let Some(path) = path else { return; };
        let data = std::fs::read(&path).unwrap();
        let t = Binary_Timecyc::read(&data).unwrap();
        assert_eq!(t.Weathers.len(), 7);
        assert!(t.Weathers.iter().all(|w| w.Hours.len() == 24));
        assert_eq!(t.Weathers[0].Name, "SUNNY");
        assert_eq!(t.Weathers[0].Hours[0].Values[0], vec![55.0, 55.0, 45.0]);
    }
}
