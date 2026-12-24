// PORT-SOURCE: Families/GameX.EA/Formats/Criterion+RenderWare/Binary_Ped.cs
// PORT-STATUS: partial
//
// ped.dat is a name and five floats: walk, run, sprint, flee, and heading.
// An indented line that starts with Threat or Avoid lists names. A ped with a bad number count throws.
// pedgrp.dat is 16 ped names separated by commas, then // and a zone name.
// A line whose first character is # is a comment. A line that is not 16 names throws.
// The hash stays unstamped.

use std::io::{self, Error, ErrorKind, Read};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};

// #region Binary_Ped

#[derive(Clone, Debug)]
pub struct Ped {
    pub Name: String,
    pub Walk: f32,
    pub Run: f32,
    pub Sprint: f32,
    pub Flee: f32,
    pub Heading: f32,
    pub Threat: Vec<String>,
    pub Avoid: Vec<String>,
}

#[derive(Clone, Debug)]
pub struct Binary_Ped {
    pub Peds: Vec<Ped>,
}

impl Binary_Ped {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data: Vec<u8> = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut peds: Vec<Ped> = Vec::new();
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            if line.is_empty() || line.starts_with('#') { continue; }
            let word = line.trim();
            if word.is_empty() { continue; }
            let tokens: Vec<&str> = word.split([' ', '\t']).filter(|s| !s.is_empty()).collect();
            let threat = tokens[0].eq_ignore_ascii_case("Threat");
            let avoid = tokens[0].eq_ignore_ascii_case("Avoid");
            if threat || avoid {
                let Some(current) = peds.last_mut() else { return Err(pedLine()); };
                let names: Vec<String> = tokens[1..].iter().map(|s| (*s).to_string()).collect();
                if threat { current.Threat = names; } else { current.Avoid = names; }
                continue;
            }
            if tokens.len() != 6 { return Err(pedLine()); }
            peds.push(pedOf(&tokens)?);
        }
        Ok(Self { Peds: peds })
    }
}

impl IHaveMetaInfo for Binary_Ped {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Peds: {}", self.Peds.len()))];
        if let Some(ped) = self.Peds.first() {
            items.push(metaLine(format!("Ped: {}", ped.Name)));
            items.push(metaLine(format!("Walk: {}", ped.Walk)));
        }
        vec![MetaInfo::new(Some("Peds".into()), Tag::None, items, false)]
    }
}

fn pedOf(p: &[&str]) -> io::Result<Ped> {
    Ok(Ped {
        Name: p[0].to_string(), Walk: pedF(p[1])?, Run: pedF(p[2])?, Sprint: pedF(p[3])?, Flee: pedF(p[4])?, Heading: pedF(p[5])?,
        Threat: Vec::new(), Avoid: Vec::new(),
    })
}

fn pedF(s: &str) -> io::Result<f32> { s.parse::<f32>().map_err(|_| pedLine()) }
fn pedLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Ped: line") }

// #endregion

// #region Binary_PedGrp

#[derive(Clone, Debug)]
pub struct Group {
    pub Zone: String,
    pub Names: Vec<String>,
}

#[derive(Clone, Debug)]
pub struct Binary_PedGrp {
    pub Groups: Vec<Group>,
}

impl Binary_PedGrp {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data: Vec<u8> = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut groups = Vec::new();
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            if line.is_empty() || line.starts_with('#') { continue; }
            let word = line.trim();
            if word.is_empty() { continue; }
            let Some((body, zoneRaw)) = word.split_once("//") else { return Err(pedGrpLine()); };
            let zone = zoneRaw.trim();
            if zone.is_empty() { return Err(pedGrpLine()); }
            let names: Vec<String> = body.split(',').map(|s| s.trim().to_string()).collect();
            if names.len() != 16 || names.iter().any(|s| s.is_empty()) { return Err(pedGrpLine()); }
            groups.push(Group { Zone: zone.to_string(), Names: names });
        }
        Ok(Self { Groups: groups })
    }
}

impl IHaveMetaInfo for Binary_PedGrp {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Groups: {}", self.Groups.len()))];
        if let Some(group) = self.Groups.first() {
            items.push(metaLine(format!("Zone: {}", group.Zone)));
            if let Some(name) = group.Names.first() { items.push(metaLine(format!("Ped: {name}"))); }
        }
        vec![MetaInfo::new(Some("Groups".into()), Tag::None, items, false)]
    }
}

fn pedGrpLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_PedGrp: line") }
fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::Path;

    fn viceCityFile(name: &str) -> Option<std::path::PathBuf> {
        for root in [r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City", r"C:\Users\smorey01\Games\Grand Theft Auto Vice City", r"C:\_GITHUB\Grand Theft Auto Vice City"] {
            let path = Path::new(root).join(name);
            if path.is_file() { return Some(path); }
        }
        None
    }

    #[test]
    fn pedKeepsTheRowAndTheLists() {
        let text = b"# comment\nPLAYER1 \t2.0 6.0 6.0 0.0 15.0\r\n    Threat GUN EXPLOSION\r\n\tAvoid COP\r\n";
        let p = Binary_Ped::read(text).unwrap();
        assert_eq!(p.Peds.len(), 1);
        assert_eq!(p.Peds[0].Name, "PLAYER1");
        assert_eq!(p.Peds[0].Walk, "2.0".parse::<f32>().unwrap());
        assert_eq!(p.Peds[0].Run, "6.0".parse::<f32>().unwrap());
        assert_eq!(p.Peds[0].Sprint, "6.0".parse::<f32>().unwrap());
        assert_eq!(p.Peds[0].Flee, "0.0".parse::<f32>().unwrap());
        assert_eq!(p.Peds[0].Heading, "15.0".parse::<f32>().unwrap());
        assert_eq!(p.Peds[0].Threat, vec!["GUN".to_string(), "EXPLOSION".to_string()]);
        assert_eq!(p.Peds[0].Avoid, vec!["COP".to_string()]);
        assert!(Binary_Ped::read(b"PLAYER1 2.0 6.0\n").unwrap_err().to_string().contains("line"));
        assert!(Binary_Ped::read(b"\tThreat GUN\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn pedGrpKeepsSixteenNames() {
        let text = b"# comment\nA, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P // default\n";
        let g = Binary_PedGrp::read(text).unwrap();
        assert_eq!(g.Groups.len(), 1);
        assert_eq!(g.Groups[0].Zone, "default");
        assert_eq!(g.Groups[0].Names[0], "A");
        assert_eq!(g.Groups[0].Names.len(), 16);
        assert!(Binary_PedGrp::read(b"A, B // default\n").unwrap_err().to_string().contains("line"));
        assert!(Binary_PedGrp::read(b"A,B,C,D,E,F,G,H,I,J,K,L,M,N,O,P\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn pedDatReadsTheRetailFile() {
        let Some(path) = viceCityFile(r"data\ped.dat") else { return; };
        let data = std::fs::read(&path).unwrap();
        let p = Binary_Ped::read(&data).unwrap();
        assert_eq!(p.Peds.len(), 20);
        assert_eq!(p.Peds[0].Name, "PLAYER1");
        assert_eq!(p.Peds[0].Walk, "2.0".parse::<f32>().unwrap());
        assert_eq!(p.Peds[0].Run, "6.0".parse::<f32>().unwrap());
        assert_eq!(p.Peds[0].Sprint, "6.0".parse::<f32>().unwrap());
        assert_eq!(p.Peds[0].Flee, "0.0".parse::<f32>().unwrap());
        assert_eq!(p.Peds[0].Heading, "15.0".parse::<f32>().unwrap());
        assert!(p.Peds[0].Threat.is_empty());
        assert_eq!(p.Peds[5].Name, "CIVMALE");
        assert_eq!(p.Peds[5].Threat, vec!["GUN".to_string(), "EXPLOSION".to_string(), "DEADPEDS".to_string()]);
        assert_eq!(p.Peds[19].Name, "PROSTITUTE");
    }

    #[test]
    fn pedGrpReadsTheRetailFile() {
        let Some(path) = viceCityFile(r"data\pedgrp.dat") else { return; };
        let data = std::fs::read(&path).unwrap();
        let g = Binary_PedGrp::read(&data).unwrap();
        assert_eq!(g.Groups.len(), 67);
        assert_eq!(g.Groups[0].Zone, "default");
        assert_eq!(g.Groups[0].Names[0], "Hfyst");
        assert_eq!(g.Groups[0].Names.len(), 16);
        assert_eq!(g.Groups[66].Zone, "oceand2 night");
    }
}
