// PORT-SOURCE: Families/GameX.EA/Formats/Criterion+RenderWare/Binary_Object.cs
// PORT-STATUS: partial
//
// object.dat is text. A line whose first non-whitespace character is ; is a comment.
// The comment header names the columns. A comma is a separator, the same as whitespace.
// A line whose first non-whitespace character is * stops the file. A short data row throws.
// object.dat -> Binary_Object.factory. PORT-SHA is not stamped.

use std::io::{self, Error, ErrorKind, Read};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};

// #region Binary_Object

#[derive(Clone, Debug, Default)]
pub struct Object {
    pub Name: String,
    pub Mass: f32,
    pub TurnMass: f32,
    pub AirResistance: f32,
    pub Elasticity: f32,
    pub PercentSubmerged: f32,
    pub UprootLimit: f32,
    pub CollisionDamageMultiplier: f32,
    pub CollisionDamageEffect: i32,
    pub SpecialCollisionResponse: i32,
    pub CameraAvoid: i32,
    pub Further: Vec<f32>,
}

#[derive(Clone, Debug, Default)]
pub struct Binary_Object {
    pub Columns: Vec<String>,
    pub Objects: Vec<Object>,
}

impl Binary_Object {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut columns = Vec::new();
        let mut objects = Vec::new();
        let mut ended = false;
        let mut width = 0usize;
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            let word = line.trim_start();
            if word.is_empty() { continue; }
            if word.starts_with(';') {
                if width == 0 { noteColumn(word, &mut columns)?; }
                continue;
            }
            if word.starts_with('*') { ended = true; break; }
            if width == 0 {
                if !columnsReady(&columns) { return Err(objectLine()); }
                width = columns.len();
            }
            let tokens: Vec<&str> = line.split([' ', '\t', ',']).filter(|s| !s.is_empty()).collect();
            if tokens.len() < width { return Err(objectLine()); }
            objects.push(objectOf(&tokens, width)?);
        }
        if !ended { return Err(objectTrunc()); }
        Ok(Self { Columns: columns, Objects: objects })
    }
}

impl IHaveMetaInfo for Binary_Object {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Objects: {}", self.Objects.len()))];
        if let Some(row) = self.Objects.first() {
            items.push(metaLine(format!("Object: {}", row.Name)));
            items.push(metaLine(format!("Mass: {}", row.Mass)));
        }
        items.push(metaLine(format!("Columns: {}", self.Columns.len())));
        vec![MetaInfo::new(Some("Objects".into()), Tag::None, items, false)]
    }
}

fn objectOf(p: &[&str], width: usize) -> io::Result<Object> {
    let mut row = Object { Name: p[0].to_string(), ..Default::default() };
    let mut further = Vec::new();
    for i in 1..p.len() {
        if i < width && i <= 10 {
            match i {
                1 => row.Mass = objectF(p[i])?,
                2 => row.TurnMass = objectF(p[i])?,
                3 => row.AirResistance = objectF(p[i])?,
                4 => row.Elasticity = objectF(p[i])?,
                5 => row.PercentSubmerged = objectF(p[i])?,
                6 => row.UprootLimit = objectF(p[i])?,
                7 => row.CollisionDamageMultiplier = objectF(p[i])?,
                8 => row.CollisionDamageEffect = objectI(p[i])?,
                9 => row.SpecialCollisionResponse = objectI(p[i])?,
                10 => row.CameraAvoid = objectI(p[i])?,
                _ => {}
            }
        } else { further.push(objectF(p[i])?); }
    }
    row.Further = further;
    Ok(row)
}

fn noteColumn(word: &str, columns: &mut Vec<String>) -> io::Result<()> {
    let body = if word.len() > 1 { word[1..].trim_start() } else { "" };
    let bytes = body.as_bytes();
    if bytes.len() < 3 || bytes[0] != b'(' || bytes[2] != b')' { return Ok(()); }
    let letter = bytes[1];
    if !letter.is_ascii_uppercase() { return Ok(()); }
    let index = (letter - b'A') as usize;
    let mut rest = if body.len() > 3 { body[3..].trim() } else { "" };
    if let Some(cut) = rest.find('[') { rest = rest[..cut].trim(); }
    if rest.is_empty() { return Err(objectLine()); }
    if columns.len() <= index { columns.resize(index + 1, String::new()); }
    if columns[index].is_empty() { columns[index] = rest.to_string(); }
    Ok(())
}

fn columnsReady(columns: &[String]) -> bool {
    !columns.is_empty() && columns.iter().all(|column| !column.is_empty())
}

fn objectF(s: &str) -> io::Result<f32> { s.parse::<f32>().map_err(|_| objectLine()) }
fn objectI(s: &str) -> io::Result<i32> { s.parse::<i32>().map_err(|_| objectLine()) }
fn objectLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Object: line") }
fn objectTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Object: truncated") }
fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::Path;

    #[test]
    fn objectKeepsTheHeaderAndRejectsAShortLine() {
        let text = b"; (A) Object Name [max]\n; (B) Mass [kg]\n  ; skip\n\nadrenaline 99999.0, 2.5\n* ;end of file\n";
        let obj = Binary_Object::read(text).unwrap();
        assert_eq!(obj.Columns.len(), 2);
        assert_eq!(obj.Columns[0], "Object Name");
        assert_eq!(obj.Columns[1], "Mass");
        assert_eq!(obj.Objects.len(), 1);
        assert_eq!(obj.Objects[0].Name, "adrenaline");
        assert_eq!(obj.Objects[0].Mass, "99999.0".parse::<f32>().unwrap());
        assert_eq!(obj.Objects[0].Further, vec!["2.5".parse::<f32>().unwrap()]);
        assert!(Binary_Object::read(b"; (A) Object Name\n; (B) Mass\nadrenaline\n* ;end\n").unwrap_err().to_string().contains("line"));
        assert!(Binary_Object::read(b"; (A) Object Name\n; (B) Mass\nadrenaline 1.0\n").unwrap_err().to_string().contains("truncated"));
    }

    #[test]
    fn objectDatReadsTheRetailFile() {
        let path = [
            r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City",
            r"C:\Users\smorey01\Games\Grand Theft Auto Vice City",
            r"C:\_GITHUB\Grand Theft Auto Vice City",
        ].into_iter().map(|root| Path::new(root).join(r"data\object.dat")).find(|p| p.is_file());
        let Some(path) = path else { return; };
        let data = std::fs::read(&path).unwrap();
        let obj = Binary_Object::read(&data).unwrap();
        assert_eq!(obj.Objects.len(), 326);
        assert_eq!(obj.Columns.len(), 11);
        assert_eq!(obj.Columns[0], "Object Name");
        assert_eq!(obj.Columns[1], "Mass");
        assert_eq!(obj.Columns[7], "Collision Damage Multiplier");
        assert_eq!(obj.Columns[8], "Collision Damage Effect");
        assert!(obj.Columns[10].starts_with("Camera to avoid"));
        assert_eq!(obj.Objects[0].Name, "adrenaline");
        assert_eq!(obj.Objects[0].Mass, "99999.0".parse::<f32>().unwrap());
        assert_eq!(obj.Objects[0].TurnMass, "99999.0".parse::<f32>().unwrap());
        assert_eq!(obj.Objects[0].AirResistance, "0.99".parse::<f32>().unwrap());
        assert_eq!(obj.Objects[0].Elasticity, "0.1".parse::<f32>().unwrap());
        assert_eq!(obj.Objects[0].PercentSubmerged, "50.0".parse::<f32>().unwrap());
        assert_eq!(obj.Objects[0].UprootLimit, "125.0".parse::<f32>().unwrap());
        assert_eq!(obj.Objects[0].CollisionDamageMultiplier, "1.0".parse::<f32>().unwrap());
        assert_eq!(obj.Objects[0].CollisionDamageEffect, 0);
        assert_eq!(obj.Objects[0].SpecialCollisionResponse, 0);
        assert_eq!(obj.Objects[0].CameraAvoid, 0);
        assert!(obj.Objects[0].Further.is_empty());
        let meter = obj.Objects.iter().find(|row| row.Name == "parkingmeter").unwrap();
        assert_eq!(meter.Mass, "60.0".parse::<f32>().unwrap());
        assert_eq!(meter.Further.len(), 12);
        assert_eq!(obj.Objects.last().unwrap().Name, "shovel");
    }
}
