// PORT-SOURCE: Families/GameX.EA/Formats/Criterion+RenderWare/Binary_Load.cs
// PORT-STATUS: partial
//
// A load list is whitespace-separated text. A line whose first character is # is a comment.
// A row is a keyword and a path. COLFILE is a keyword, a level, and a path.
// Any other line that is not two tokens throws. Level is -1 when the line has no level.
// This lists paths. It does not read IDE sections.

use std::any::Any;
use std::io::{self, Error, ErrorKind, Read};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};

// #region Binary_Load

#[derive(Clone, Debug, PartialEq)]
pub struct Entry {
    pub Keyword: String,
    pub Path: String,
    pub Level: i32,
}

#[derive(Clone, Debug, PartialEq)]
pub struct Binary_Load {
    pub Entries: Vec<Entry>,
}

impl Binary_Load {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut entries = Vec::new();
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            if line.is_empty() || line.starts_with('#') { continue; }
            let word = line.trim();
            if word.is_empty() { continue; }
            let tokens: Vec<&str> = word.split([' ', '\t']).filter(|s| !s.is_empty()).collect();
            if tokens.len() == 2 {
                entries.push(Entry { Keyword: tokens[0].to_string(), Path: tokens[1].to_string(), Level: -1 });
            } else if tokens.len() == 3 && tokens[0].eq_ignore_ascii_case("COLFILE") {
                entries.push(Entry { Keyword: tokens[0].to_string(), Path: tokens[2].to_string(), Level: loadI(tokens[1])? });
            } else {
                return Err(loadLine());
            }
        }
        Ok(Self { Entries: entries })
    }
}

impl IHaveMetaInfo for Binary_Load {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![loadMeta(format!("Loads: {}", self.Entries.len()))];
        if let Some(entry) = self.Entries.first() {
            items.push(loadMeta(format!("Load: {}", entry.Keyword)));
            items.push(loadMeta(format!("Path: {}", entry.Path)));
        }
        vec![MetaInfo::new(Some("Loads".into()), Tag::None, items, false)]
    }
}

fn loadI(s: &str) -> io::Result<i32> { s.parse::<i32>().map_err(|_| loadLine()) }
fn loadMeta(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }
fn loadLine() -> Error { Error::new(ErrorKind::InvalidData, "Binary_Load: line") }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::any::Any;
    use std::io::Cursor;
    use std::path::Path;
    use gamex::binary::{getResult, Archive, Stream};
    use gamex::meta::{FileSource, IHaveMetaInfo, Tag};

    fn viceCityRoot() -> Option<std::path::PathBuf> {
        for root in [r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City", r"C:\Users\smorey01\Games\Grand Theft Auto Vice City", r"C:\_GITHUB\Grand Theft Auto Vice City"] {
            let path = Path::new(root);
            if path.join(r"models\gta3.img").is_file() { return Some(path.to_path_buf()); }
        }
        None
    }

    fn factoryOf(name: &str, data: Vec<u8>) -> Binary_Load {
        let mut r: Stream = Box::new(Cursor::new(data));
        let file = Arc::new(FileSource { path: name.into(), ..Default::default() });
        let archive = <dyn Archive>::empty();
        let tag = getResult(Binary_Load::factory(&mut r, file, archive.as_ref())).unwrap();
        let Tag::Info(info) = tag else { panic!("Binary_Load: factory"); };
        (info.as_ref() as &dyn Any).downcast_ref::<Binary_Load>().unwrap().clone()
    }

    #[test]
    fn loadLineKeepsTheKeywordAndPath() {
        let text = b"# comment\n\nIDE DATA\\DEFAULT.IDE\nTEXDICTION MODELS\\GENERIC.TXD\nCOLFILE 0 MODELS\\COLL\\VEHICLES.COL\n";
        let load = Binary_Load::read(text).unwrap();
        assert_eq!(load.Entries.len(), 3);
        assert_eq!(load.Entries[0].Keyword, "IDE");
        assert_eq!(load.Entries[0].Path, r"DATA\DEFAULT.IDE");
        assert_eq!(load.Entries[0].Level, -1);
        assert_eq!(load.Entries[2].Keyword, "COLFILE");
        assert_eq!(load.Entries[2].Level, 0);
        assert_eq!(load.Entries[2].Path, r"MODELS\COLL\VEHICLES.COL");
        assert_eq!(Binary_Load::read(b"# only\n\n").unwrap().Entries.len(), 0);
        assert!(Binary_Load::read(b"ONLY\n").unwrap_err().to_string().contains("line"));
        assert!(Binary_Load::read(b"IDE A B\n").unwrap_err().to_string().contains("line"));
        assert!(Binary_Load::read(b"COLFILE X MODELS\\COLL\\VEHICLES.COL\n").unwrap_err().to_string().contains("line"));
        let viaFactory = factoryOf("default.dat", text.to_vec());
        assert_eq!(viaFactory, load);
    }

    #[test]
    fn loadListsReadTheRetailFiles() {
        let Some(root) = viceCityRoot() else { return; };
        let data = root.join("data");
        if let Some(load) = retail(&data, "default.dat") {
            assert_eq!(load.Entries.len(), 7);
            assert_eq!(load.Entries[0].Keyword, "IDE");
            assert_eq!(load.Entries[0].Path, r"DATA\DEFAULT.IDE");
            assert!(load.Entries.iter().any(|e| e.Keyword == "TEXDICTION" && e.Path == r"MODELS\GENERIC\WHEELS.TXD"));
            assert!(load.Entries.iter().any(|e| e.Keyword == "MODELFILE" && e.Path == r"MODELS\GENERIC\WHEELS.DFF"));
            assert!(load.Entries.iter().any(|e| e.Keyword == "COLFILE" && e.Level == 0 && e.Path == r"MODELS\COLL\VEHICLES.COL"));
        }
        if let Some(load) = retail(&data, "gta_vc.dat") {
            assert_eq!(load.Entries.len(), 71);
            assert_eq!(load.Entries[0].Keyword, "IDE");
            assert_eq!(load.Entries[0].Path, r"DATA\MAPS\generic.IDE");
            assert_eq!(load.Entries[1].Keyword, "IDE");
            assert_eq!(load.Entries[1].Path, r"DATA\MAPS\littleha\littleha.IDE");
        }
        if let Some(load) = retail(&data, "animviewer.dat") {
            assert_eq!(load.Entries.len(), 32);
            assert_eq!(load.Entries[0].Keyword, "IDE");
            assert_eq!(load.Entries[0].Path, r"DATA\MAPS\generic.IDE");
            assert!(load.Entries.iter().any(|e| e.Keyword == "COLFILE" && e.Level == 0 && e.Path == r"MODELS\COLL\GENERIC.COL"));
        }
    }

    fn retail(root: &Path, name: &str) -> Option<Binary_Load> {
        let path = root.join(name);
        if !path.is_file() { return None; }
        let bytes = std::fs::read(&path).unwrap();
        let viaRead = Binary_Load::read(&bytes).unwrap();
        let viaFactory = factoryOf(name, bytes);
        assert_eq!(viaFactory, viaRead);
        Some(viaFactory)
    }
}
