// PORT-SOURCE: Families/GameX.EA/Formats/Criterion+RenderWare/Binary_PedStats.cs
// PORT-STATUS: partial
//
// pedstats.dat is whitespace-separated text. A line whose first character is # is a comment.
// A row is a name, flee distance, heading-change rate, fear, temper, lawfulness, sexiness,
// attack strength, defend weakness, and flags. PORT-SHA is not stamped.

use std::io::{self, Error, ErrorKind, Read};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};

// #region Binary_PedStats

#[derive(Clone, Debug)]
pub struct PedStat {
    pub Name: String,
    pub FleeDistance: f32,
    pub HeadingChangeRate: f32,
    pub Fear: i32,
    pub Temper: i32,
    pub Lawfulness: i32,
    pub Sexiness: i32,
    pub AttackStrength: f32,
    pub DefendWeakness: f32,
    pub Flags: i32,
}

#[derive(Clone, Debug)]
pub struct Binary_PedStats {
    pub PedStats: Vec<PedStat>,
}

impl Binary_PedStats {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut stats = Vec::new();
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            if line.is_empty() || line.starts_with('#') { continue; }
            let word = line.trim();
            if word.is_empty() { continue; }
            let tokens: Vec<&str> = word.split([' ', '\t']).filter(|s| !s.is_empty()).collect();
            if tokens.len() != 10 { return Err(pedLine()); }
            stats.push(pedStatOf(&tokens)?);
        }
        Ok(Self { PedStats: stats })
    }
}

impl IHaveMetaInfo for Binary_PedStats {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("PedStats: {}", self.PedStats.len()))];
        if let Some(stat) = self.PedStats.first() {
            items.push(metaLine(format!("Stat: {}", stat.Name)));
            items.push(metaLine(format!("Flee: {}", stat.FleeDistance)));
            items.push(metaLine(format!("Flags: {}", stat.Flags)));
        }
        vec![MetaInfo::new(Some("PedStats".into()), Tag::None, items, false)]
    }
}

fn pedStatOf(p: &[&str]) -> io::Result<PedStat> {
    Ok(PedStat {
        Name: p[0].to_string(), FleeDistance: pedF(p[1])?, HeadingChangeRate: pedF(p[2])?, Fear: pedI(p[3])?, Temper: pedI(p[4])?,
        Lawfulness: pedI(p[5])?, Sexiness: pedI(p[6])?, AttackStrength: pedF(p[7])?, DefendWeakness: pedF(p[8])?, Flags: pedI(p[9])?,
    })
}

fn pedF(s: &str) -> io::Result<f32> { s.parse::<f32>().map_err(|_| pedLine()) }
fn pedI(s: &str) -> io::Result<i32> { s.parse::<i32>().map_err(|_| pedLine()) }
fn pedLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_PedStats: line") }
fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::Path;

    #[test]
    fn pedstatsKeepsTheRowAndRejectsAShortLine() {
        let text = b"# comment\n\nSTAT_PLAYER\t0.0\t15.0\t50\t50\t50\t50\t3.0\t0.4\t6\n";
        let stats = Binary_PedStats::read(text).unwrap();
        assert_eq!(stats.PedStats.len(), 1);
        assert_eq!(stats.PedStats[0].Name, "STAT_PLAYER");
        assert_eq!(stats.PedStats[0].FleeDistance, "0.0".parse::<f32>().unwrap());
        assert_eq!(stats.PedStats[0].HeadingChangeRate, "15.0".parse::<f32>().unwrap());
        assert_eq!(stats.PedStats[0].Fear, 50);
        assert_eq!(stats.PedStats[0].Temper, 50);
        assert_eq!(stats.PedStats[0].Lawfulness, 50);
        assert_eq!(stats.PedStats[0].Sexiness, 50);
        assert_eq!(stats.PedStats[0].AttackStrength, "3.0".parse::<f32>().unwrap());
        assert_eq!(stats.PedStats[0].DefendWeakness, "0.4".parse::<f32>().unwrap());
        assert_eq!(stats.PedStats[0].Flags, 6);
        assert!(Binary_PedStats::read(b"# only\n").unwrap().PedStats.is_empty());
        assert!(Binary_PedStats::read(b"STAT_PLAYER 0.0\n").unwrap_err().to_string().contains("line"));
    }

    #[test]
    fn pedstatsDatReadsTheRetailFile() {
        let path = [
            r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City",
            r"C:\Users\smorey01\Games\Grand Theft Auto Vice City",
            r"C:\_GITHUB\Grand Theft Auto Vice City",
        ].into_iter().map(|root| Path::new(root).join(r"data\pedstats.dat")).find(|p| p.is_file());
        let Some(path) = path else { return; };
        let data = std::fs::read(&path).unwrap();
        let stats = Binary_PedStats::read(&data).unwrap();
        assert_eq!(stats.PedStats.len(), 40);
        let player = stats.PedStats.iter().find(|s| s.Name == "STAT_PLAYER").unwrap();
        assert_eq!(player.FleeDistance, "0.0".parse::<f32>().unwrap());
        assert_eq!(player.HeadingChangeRate, "15.0".parse::<f32>().unwrap());
        assert_eq!(player.Fear, 50);
        assert_eq!(player.Temper, 50);
        assert_eq!(player.Lawfulness, 50);
        assert_eq!(player.Sexiness, 50);
        assert_eq!(player.AttackStrength, "3.0".parse::<f32>().unwrap());
        assert_eq!(player.DefendWeakness, "0.4".parse::<f32>().unwrap());
        assert_eq!(player.Flags, 6);
        assert_eq!(stats.PedStats[39].Name, "STAT_COWARD");
        assert_eq!(stats.PedStats[39].Flags, 128);
    }
}
