// PORT-SOURCE: Families/GameX.EA/Formats/Criterion+RenderWare/Binary_Surface.cs
// PORT-STATUS: partial
//
// surface.dat is a lower triangle. A line whose first non-whitespace character is ; is a comment.
// Row names are Rubber, Hard, Road, Loose, Sand, Wet. A row stores one pair for each surface so far, including itself.
// fistfite.dat is whitespace-separated text. A line whose first character is # is a comment. ENDWEAPONDATA stops the file.
// A move is a name, three ints, two floats, a hit level, an animation, and two ints.
// The hash stays until these readers match C# and cargo has compiled this file.

use std::io::{self, Error, ErrorKind, Read};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};

// #region Binary_Surface

#[derive(Clone, Debug)]
pub struct Pair {
    pub Row: String,
    pub Col: String,
    pub Friction: f32,
}

#[derive(Clone, Debug)]
pub struct Binary_Surface {
    pub Pairs: Vec<Pair>,
}

impl Binary_Surface {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut pairs = Vec::new();
        let mut rows: Vec<&'static str> = Vec::new();
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            let word = line.trim();
            if word.is_empty() || word.starts_with(';') { continue; }
            let tokens: Vec<&str> = word.split([' ', '\t']).filter(|s| !s.is_empty()).collect();
            let Some(name) = surfaceName(tokens[0]) else { return Err(surfaceLine()); };
            let count = tokens.len() - 1;
            if count != rows.len() + 1 { return Err(surfaceLine()); }
            for j in 0..count {
                let col = if j < rows.len() { rows[j] } else { name };
                pairs.push(Pair { Row: name.to_string(), Col: col.to_string(), Friction: surfaceF(tokens[j + 1])? });
            }
            rows.push(name);
        }
        Ok(Self { Pairs: pairs })
    }
}

impl IHaveMetaInfo for Binary_Surface {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Pairs: {}", self.Pairs.len()))];
        if let Some(pair) = self.Pairs.first() {
            items.push(metaLine(format!("Pair: {}/{}", pair.Row, pair.Col)));
            items.push(metaLine(format!("Friction: {}", pair.Friction)));
        }
        vec![MetaInfo::new(Some("Surface".into()), Tag::None, items, false)]
    }
}

fn surfaceName(s: &str) -> Option<&'static str> {
    const Names: [&str; 6] = ["Rubber", "Hard", "Road", "Loose", "Sand", "Wet"];
    Names.iter().copied().find(|name| name.eq_ignore_ascii_case(s))
}

fn surfaceF(s: &str) -> io::Result<f32> { s.parse::<f32>().map_err(|_| surfaceLine()) }
fn surfaceLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Surface: line") }

// #endregion

// #region Binary_Fist

#[derive(Clone, Debug)]
pub struct Move {
    pub Name: String,
    pub HitLevel: String,
    pub Anim: String,
    pub StartFire: i32,
    pub EndFire: i32,
    pub Combo: i32,
    pub Damage: i32,
    pub Flags: i32,
    pub StrikeRadius: f32,
    pub ExtendReach: f32,
}

#[derive(Clone, Debug)]
pub struct Binary_Fist {
    pub Moves: Vec<Move>,
}

impl Binary_Fist {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut moves = Vec::new();
        let mut ended = false;
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            if line.is_empty() || line.starts_with('#') { continue; }
            let word = line.trim();
            if word.is_empty() { continue; }
            if word.eq_ignore_ascii_case("ENDWEAPONDATA") { ended = true; break; }
            let tokens: Vec<&str> = word.split([' ', '\t']).filter(|s| !s.is_empty()).collect();
            if tokens.len() != 10 { return Err(fistLine()); }
            moves.push(fistOf(&tokens)?);
        }
        if !ended { return Err(fistTrunc()); }
        Ok(Self { Moves: moves })
    }
}

impl IHaveMetaInfo for Binary_Fist {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Moves: {}", self.Moves.len()))];
        if let Some(mv) = self.Moves.first() {
            items.push(metaLine(format!("Move: {}", mv.Name)));
            items.push(metaLine(format!("Hit: {}", mv.HitLevel)));
        }
        vec![MetaInfo::new(Some("Fist".into()), Tag::None, items, false)]
    }
}

fn fistOf(p: &[&str]) -> io::Result<Move> {
    Ok(Move {
        Name: p[0].to_string(), StartFire: fistI(p[1])?, EndFire: fistI(p[2])?, Combo: fistI(p[3])?, StrikeRadius: fistF(p[4])?, ExtendReach: fistF(p[5])?,
        HitLevel: p[6].to_string(), Anim: p[7].to_string(), Damage: fistI(p[8])?, Flags: fistI(p[9])?,
    })
}

fn fistF(s: &str) -> io::Result<f32> { s.parse::<f32>().map_err(|_| fistLine()) }
fn fistI(s: &str) -> io::Result<i32> { s.parse::<i32>().map_err(|_| fistLine()) }
fn fistTrunc() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Fist: truncated") }
fn fistLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Fist: line") }

fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::Path;

    fn retail(name: &str) -> Option<std::path::PathBuf> {
        for root in [r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City", r"C:\Users\smorey01\Games\Grand Theft Auto Vice City", r"C:\_GITHUB\Grand Theft Auto Vice City"] {
            let path = Path::new(root).join("data").join(name);
            if path.is_file() { return Some(path); }
        }
        None
    }

    #[test]
    fn surfaceTriangleStoresRubberOnRubber() {
        let text = b"  ; comment\nRubber 6.0\nHard 3.6 2.0\n";
        let surface = Binary_Surface::read(text).unwrap();
        assert_eq!(surface.Pairs.len(), 3);
        assert_eq!(surface.Pairs[0].Row, "Rubber");
        assert_eq!(surface.Pairs[0].Col, "Rubber");
        assert_eq!(surface.Pairs[0].Friction, 6.0);
        assert_eq!(surface.Pairs[1].Row, "Hard");
        assert_eq!(surface.Pairs[1].Col, "Rubber");
        assert_eq!(surface.Pairs[1].Friction, "3.6".parse::<f32>().unwrap());
        assert!(Binary_Surface::read(b"Grass 1.0\n").unwrap_err().to_string().contains("line"));
        assert!(Binary_Surface::read(b"Rubber 6.0 1.0\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn surfaceDatReadsTheRetailTable() {
        let Some(path) = retail("surface.dat") else { return; };
        let data = std::fs::read(&path).unwrap();
        let surface = Binary_Surface::read(&data).unwrap();
        assert_eq!(surface.Pairs.len(), 21);
        let rubber = surface.Pairs.iter().find(|pair| pair.Row == "Rubber" && pair.Col == "Rubber").unwrap();
        assert_eq!(rubber.Friction, 6.0);
    }

    #[test]
    fn fistSkipsBannersAndRequiresTenTokens() {
        let text = b"#\n##### frontal attacks ####\nNull 0 0 0 0.0 1.0 N null 0 0\nENDWEAPONDATA\n";
        let fist = Binary_Fist::read(text).unwrap();
        assert_eq!(fist.Moves.len(), 1);
        assert_eq!(fist.Moves[0].Name, "Null");
        assert_eq!(fist.Moves[0].HitLevel, "N");
        assert_eq!(fist.Moves[0].StartFire, 0);
        assert_eq!(fist.Moves[0].ExtendReach, 1.0);
        assert_eq!(fist.Moves[0].Anim, "null");
        assert!(Binary_Fist::read(b"#\nNull 0 0 0 0.0 1.0 N null\nENDWEAPONDATA\n").unwrap_err().to_string().contains("line"));
        assert!(Binary_Fist::read(b"Null 0 0 0 0.0 1.0 N null 0 0\n").unwrap_err().to_string().contains("truncated"));
    }

    #[test]
    fn fistfiteDatReadsTheRetailMoves() {
        let Some(path) = retail("fistfite.dat") else { return; };
        let data = std::fs::read(&path).unwrap();
        let fist = Binary_Fist::read(&data).unwrap();
        assert_eq!(fist.Moves.len(), 32);
        assert_eq!(fist.Moves[0].Name, "Null");
        assert_eq!(fist.Moves[0].HitLevel, "N");
        assert_eq!(fist.Moves[0].StrikeRadius, 0.0);
        assert_eq!(fist.Moves[0].ExtendReach, 1.0);
        assert_eq!(fist.Moves[0].Anim, "null");
    }
}
