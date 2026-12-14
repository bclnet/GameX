// PORT-SOURCE: Families/GameX.EA/Formats/Criterion+RenderWare/Binary_Carcols.cs
// PORT-STATUS: partial
//
// carcols.dat is text. A line whose first character is # is a comment. Blank lines are skipped.
// col and car introduce sections. end closes a section and is not required.
// A col row is r, g, b, then # index and a name, then the radio chat name.
// A car row is a model name and colour indices. PORT-SHA is not stamped.

use std::io::{self, Error, ErrorKind, Read};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};

// #region Binary_Carcols

#[derive(Clone, Debug)]
pub struct Colour {
    pub Index: i32,
    pub R: i32,
    pub G: i32,
    pub B: i32,
    pub Name: String,
    pub Radio: String,
}

#[derive(Clone, Debug)]
pub struct Car {
    pub Name: String,
    pub Colours: Vec<i32>,
}

#[derive(Clone, Debug)]
pub struct Binary_Carcols {
    pub Colours: Vec<Colour>,
    pub Cars: Vec<Car>,
}

impl Binary_Carcols {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut colours = Vec::new();
        let mut cars = Vec::new();
        let mut section: Option<&str> = None;
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            if line.is_empty() || line.starts_with('#') { continue; }
            let word = line.trim();
            if word.is_empty() { continue; }
            if word.eq_ignore_ascii_case("col") { section = Some("col"); continue; }
            if word.eq_ignore_ascii_case("car") { section = Some("car"); continue; }
            if word.eq_ignore_ascii_case("end") { section = None; continue; }
            if section == Some("col") { colours.push(colourOf(word)?); }
            else if section == Some("car") { cars.push(carOf(word)?); }
            else { return Err(carcolsLine()); }
        }
        Ok(Self { Colours: colours, Cars: cars })
    }
}

impl IHaveMetaInfo for Binary_Carcols {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Colours: {}", self.Colours.len())), metaLine(format!("Cars: {}", self.Cars.len()))];
        if let Some(colour) = self.Colours.first() {
            items.push(metaLine(format!("Colour: {}", colour.Name)));
            items.push(metaLine(format!("Index: {}", colour.Index)));
            items.push(metaLine(format!("Radio: {}", colour.Radio)));
        }
        if let Some(car) = self.Cars.first() { items.push(metaLine(format!("Car: {}", car.Name))); }
        vec![MetaInfo::new(Some("Carcols".into()), Tag::None, items, false)]
    }
}

fn colourOf(line: &str) -> io::Result<Colour> {
    let fields = fields(line);
    if fields.len() != 3 { return Err(carcolsLine()); }
    let rgb: Vec<&str> = fields[0].split(',').map(|s| s.trim()).collect();
    if rgb.len() != 3 { return Err(carcolsLine()); }
    let hash = fields[1];
    let Some(rest) = hash.strip_prefix('#') else { return Err(carcolsLine()); };
    let rest = rest.trim();
    let Some((index, name)) = splitIndex(rest) else { return Err(carcolsLine()); };
    if name.is_empty() || fields[2].is_empty() { return Err(carcolsLine()); }
    Ok(Colour { Index: carcolsI(index)?, R: carcolsI(rgb[0])?, G: carcolsI(rgb[1])?, B: carcolsI(rgb[2])?, Name: name.to_string(), Radio: fields[2].to_string() })
}

fn carOf(line: &str) -> io::Result<Car> {
    let tokens: Vec<&str> = line.split([',', ' ', '\t']).filter(|s| !s.is_empty()).collect();
    if tokens.len() < 3 || (tokens.len() - 1) % 2 != 0 { return Err(carcolsLine()); }
    let mut colours = Vec::with_capacity(tokens.len() - 1);
    for token in &tokens[1..] { colours.push(carcolsI(token)?); }
    Ok(Car { Name: tokens[0].to_string(), Colours: colours })
}

fn fields(line: &str) -> Vec<&str> {
    line.split('\t').map(|s| s.trim()).filter(|s| !s.is_empty()).collect()
}

fn splitIndex(rest: &str) -> Option<(&str, &str)> {
    let pos = rest.bytes().position(|b| b == b' ' || b == b'\t')?;
    if pos == 0 { return None; }
    let name = rest[pos + 1..].trim();
    Some((&rest[..pos], name))
}

fn carcolsI(s: &str) -> io::Result<i32> { s.trim().parse::<i32>().map_err(|_| carcolsLine()) }
fn carcolsLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Carcols: line") }
fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::Path;

    #[test]
    fn carcolsKeepsBothSectionsWithoutEnd() {
        let text = b"# comment\n\ncol\n5,5,5\t# 0 black\tblack\n42,119,161\t# 2 police car blue\tblue\nend\ncar\nadmiral, 37,37, 42,42\nbanshee,  1,1, 3,3\n";
        let carcols = Binary_Carcols::read(text).unwrap();
        assert_eq!(carcols.Colours.len(), 2);
        assert_eq!(carcols.Cars.len(), 2);
        assert_eq!(carcols.Colours[0].Index, 0);
        assert_eq!(carcols.Colours[0].R, 5);
        assert_eq!(carcols.Colours[0].G, 5);
        assert_eq!(carcols.Colours[0].B, 5);
        assert_eq!(carcols.Colours[0].Name, "black");
        assert_eq!(carcols.Colours[0].Radio, "black");
        assert_eq!(carcols.Colours[1].Index, 2);
        assert_eq!(carcols.Colours[1].Name, "police car blue");
        assert_eq!(carcols.Colours[1].Radio, "blue");
        assert_eq!(carcols.Cars[0].Name, "admiral");
        assert_eq!(carcols.Cars[0].Colours, vec![37, 37, 42, 42]);
        assert_eq!(carcols.Cars[1].Name, "banshee");
        assert_eq!(carcols.Cars[1].Colours, vec![1, 1, 3, 3]);
        assert!(Binary_Carcols::read(b"# only\n").unwrap().Colours.is_empty());
        assert!(Binary_Carcols::read(b"col\nnot,a,row\n").unwrap_err().to_string().contains("line"));
        assert!(Binary_Carcols::read(b"admiral, 1,1\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn carcolsDatReadsTheRetailFile() {
        let path = [
            r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City",
            r"C:\Users\smorey01\Games\Grand Theft Auto Vice City",
            r"C:\_GITHUB\Grand Theft Auto Vice City",
        ].into_iter().map(|root| Path::new(root).join(r"data\carcols.dat")).find(|p| p.is_file());
        let Some(path) = path else { return; };
        let data = std::fs::read(&path).unwrap();
        let carcols = Binary_Carcols::read(&data).unwrap();
        assert_eq!(carcols.Colours.len(), 95);
        assert_eq!(carcols.Cars.len(), 103);
        assert_eq!(carcols.Colours[0].Index, 0);
        assert_eq!(carcols.Colours[0].R, 5);
        assert_eq!(carcols.Colours[0].G, 5);
        assert_eq!(carcols.Colours[0].B, 5);
        assert_eq!(carcols.Colours[0].Name, "black");
        assert_eq!(carcols.Colours[0].Radio, "black");
        assert_eq!(carcols.Colours[2].Index, 2);
        assert_eq!(carcols.Colours[2].R, 42);
        assert_eq!(carcols.Colours[2].G, 119);
        assert_eq!(carcols.Colours[2].B, 161);
        assert_eq!(carcols.Colours[2].Name, "police car blue");
        assert_eq!(carcols.Colours[2].Radio, "blue");
        assert_eq!(carcols.Colours[8].Name, "light blue grey");
        assert_eq!(carcols.Colours[8].Radio, "light blue grey");
        assert_eq!(carcols.Colours[94].Index, 94);
        assert_eq!(carcols.Colours[94].Name, "dark5");
        assert_eq!(carcols.Colours[94].Radio, "dark");
        assert_eq!(carcols.Cars[0].Name, "admiral");
        assert_eq!(carcols.Cars[0].Colours, vec![37, 37, 42, 42, 53, 53, 62, 62, 7, 7, 10, 10, 11, 11, 15, 15]);
        assert_eq!(carcols.Cars[102].Name, "zebra");
        assert_eq!(carcols.Cars[102].Colours, vec![12, 73]);
    }
}
