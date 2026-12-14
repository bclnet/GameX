// PORT-SOURCE: Families/GameX.EA/Formats/Criterion+RenderWare/Binary_Particle.cs
// PORT-STATUS: partial
//
// particle.cfg is whitespace-separated text. A line whose first non-whitespace character is ; is a comment.
// The header comment names the columns. ;the end stops the file.
// The reader is selected by the file name particle.cfg, not by the .cfg extension.
// PORT-SHA is not stamped.

use std::io::{self, Error, ErrorKind, Read};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};

// #region Binary_Particle

#[derive(Clone, Debug)]
pub struct Particle {
    pub Name: String,
    pub Values: Vec<String>,
}

#[derive(Clone, Debug)]
pub struct Binary_Particle {
    pub Columns: Vec<String>,
    pub Systems: Vec<Particle>,
}

impl Binary_Particle {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut columns: Option<Vec<String>> = None;
        let mut systems = Vec::new();
        let mut ended = false;
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            let trimmed = line.trim_start_matches(|c: char| c == ' ' || c == '\t');
            if trimmed.is_empty() { continue; }
            if let Some(body) = trimmed.strip_prefix(';') {
                let body = body.trim();
                if body.eq_ignore_ascii_case("the end") { ended = true; break; }
                if columns.is_none() {
                    if let Some(found) = particleHeader(body) { columns = Some(found); }
                }
                continue;
            }
            let Some(cols) = columns.as_ref() else { return Err(particleLine()); };
            let tokens = particleTokens(line);
            if tokens.is_empty() { continue; }
            if tokens.len() != cols.len() { return Err(particleLine()); }
            let name = tokens[particleNameAt(cols)].clone();
            systems.push(Particle { Name: name, Values: tokens });
        }
        if !ended { return Err(particleTrunc()); }
        Ok(Self { Columns: columns.unwrap_or_default(), Systems: systems })
    }
}

impl IHaveMetaInfo for Binary_Particle {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![
            metaLine(format!("Systems: {}", self.Systems.len())),
            metaLine(format!("Columns: {}", self.Columns.len())),
        ];
        if let Some(system) = self.Systems.first() {
            items.push(metaLine(format!("Particle: {}", system.Name)));
        }
        vec![MetaInfo::new(Some("Particles".into()), Tag::None, items, false)]
    }
}

fn particleHeader(body: &str) -> Option<Vec<String>> {
    let columns = particleTokens(body);
    if columns.len() < 9 || columns.iter().any(|column| !particleIdent(column)) { return None; }
    let need = ["A", "B", "C", "D", "CV", "B2", "C2", "D2", "FT"];
    if need.iter().any(|name| !columns.iter().any(|column| column.eq_ignore_ascii_case(name))) { return None; }
    Some(columns)
}

fn particleNameAt(columns: &[String]) -> usize {
    columns.iter().position(|column| column.eq_ignore_ascii_case("A")).unwrap_or(0)
}

fn particleTokens(line: &str) -> Vec<String> {
    line.split([' ', '\t']).filter(|part| !part.is_empty()).map(|part| part.to_string()).collect()
}

fn particleIdent(s: &str) -> bool {
    let mut chars = s.chars();
    let Some(c0) = chars.next() else { return false; };
    if !c0.is_ascii_alphabetic() { return false; }
    chars.all(|c| c.is_ascii_alphanumeric())
}

fn particleTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Particle: truncated") }
fn particleLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Particle: line") }
fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::Path;

    #[test]
    fn particleStopsAtTheEndAndKeepsTheRow() {
        let text = b"; note\n;;SPLASH 1 2 3 4 5 6 7 8 9\n; A B C D CV B2 C2 D2 FT E\nSPARK 255 128 64 0 0 0 0 0 0.005\n ;The End\n";
        let particle = Binary_Particle::read(text).unwrap();
        assert_eq!(particle.Systems.len(), 1);
        assert_eq!(particle.Columns.len(), 10);
        assert_eq!(particle.Columns[0], "A");
        assert_eq!(particle.Systems[0].Name, "SPARK");
        assert_eq!(particle.Systems[0].Values.len(), 10);
        assert_eq!(particle.Systems[0].Values[1], "255");
        assert!(Binary_Particle::read(b"; A B C D CV B2 C2 D2 FT E\nSPARK 255 128 64 0 0 0 0 0 0.005\n").unwrap_err().to_string().contains("truncated"));
        assert!(Binary_Particle::read(b"; A B C D CV B2 C2 D2 FT E\nSPARK 1\n;the end\n").unwrap_err().to_string().contains("line"));
        assert!(Binary_Particle::read(b"SPARK 1\n;the end\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn particleCfgReadsTheRetailFile() {
        let path = [
            r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City",
            r"C:\Users\smorey01\Games\Grand Theft Auto Vice City",
            r"C:\_GITHUB\Grand Theft Auto Vice City",
        ].into_iter().map(|root| Path::new(root).join(r"data\particle.cfg")).find(|path| path.is_file());
        let Some(path) = path else { return; };
        let data = std::fs::read(&path).unwrap();
        let particle = Binary_Particle::read(&data).unwrap();
        assert_eq!(particle.Systems.len(), 83);
        assert_eq!(particle.Systems[0].Name, "SPARK");
        assert_eq!(particle.Columns.len(), 41);
        assert_eq!(particle.Columns[0], "A");
        assert_eq!(particle.Columns[4], "CV");
        assert_eq!(particle.Columns[40], "Z");
        assert_eq!(particle.Systems[0].Values.len(), 41);
        assert_eq!(particle.Systems[0].Values[0], "SPARK");
        assert_eq!(particle.Systems[0].Values[1], "255");
        assert_eq!(particle.Systems[0].Values[40], "48");
        assert_eq!(particle.Systems[82].Name, "HEATHAZE_IN_DIST");
    }
}
