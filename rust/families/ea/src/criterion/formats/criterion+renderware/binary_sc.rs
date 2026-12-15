// PORT-SOURCE: Families/GameX.EA/Formats/Criterion+RenderWare/Binary_Sc.cs
// PORT-STATUS: partial
//
// main.sc and debug.sc are Vice City mission script source, not compiled scm.
// A line whose first non-whitespace characters are // is a comment. Blank lines are skipped.
// Every other line is one statement: the first whitespace-separated token is the command,
// and the remainder of the line is the text. Unknown commands are kept. There is no end marker.
// PORT-SHA is not stamped.

use std::io::{self, Read};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};

// #region Binary_Sc

#[derive(Clone, Debug)]
pub struct Statement {
    pub Command: String,
    pub Text: String,
}

#[derive(Clone, Debug)]
pub struct Binary_Sc {
    pub Statements: Vec<Statement>,
}

impl Binary_Sc {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            let mut data = Vec::new();
            r.read_to_end(&mut data)?;
            Ok(Tag::Info(Arc::new(Self::read(&data)?)))
        })
    }

    pub fn read(data: &[u8]) -> io::Result<Self> {
        let text: String = data.iter().map(|b| *b as char).collect();
        let mut statements = Vec::new();
        for raw in text.split('\n') {
            let line = raw.strip_suffix('\r').unwrap_or(raw);
            let chars: Vec<char> = line.chars().collect();
            let mut start = 0;
            while start < chars.len() && (chars[start] == ' ' || chars[start] == '\t') { start += 1; }
            if start == chars.len() { continue; }
            if start + 1 < chars.len() && chars[start] == '/' && chars[start + 1] == '/' { continue; }
            let mut end = start;
            while end < chars.len() && chars[end] != ' ' && chars[end] != '\t' { end += 1; }
            let command: String = chars[start..end].iter().collect();
            let body: String = chars[end..].iter().collect::<String>().trim().to_string();
            statements.push(Statement { Command: command, Text: body });
        }
        Ok(Self { Statements: statements })
    }
}

impl IHaveMetaInfo for Binary_Sc {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        let mut items = vec![metaLine(format!("Statements: {}", self.Statements.len()))];
        if let Some(statement) = self.Statements.first() {
            items.push(metaLine(format!("Command: {}", statement.Command)));
            items.push(metaLine(format!("Text: {}", statement.Text)));
        }
        vec![MetaInfo::new(Some("Script".into()), Tag::None, items, false)]
    }
}

fn metaLine(name: String) -> MetaInfo { MetaInfo::new(Some(name), Tag::None, vec![], false) }

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::Path;

    #[test]
    fn scKeepsTheStatementAndSkipsAComment() {
        let text = b"// comment\n\n\t// indented\nVAR_INT\tplayer\nx = 1 // note\nMainLoop:\n++car_colour\n++ counter\nNOT_A_COMMAND stuff\n";
        let script = Binary_Sc::read(text).unwrap();
        assert_eq!(script.Statements.len(), 6);
        assert_eq!(script.Statements[0].Command, "VAR_INT");
        assert_eq!(script.Statements[0].Text, "player");
        assert_eq!(script.Statements[1].Command, "x");
        assert_eq!(script.Statements[1].Text, "= 1 // note");
        assert_eq!(script.Statements[2].Command, "MainLoop:");
        assert_eq!(script.Statements[2].Text, "");
        assert_eq!(script.Statements[3].Command, "++car_colour");
        assert_eq!(script.Statements[3].Text, "");
        assert_eq!(script.Statements[4].Command, "++");
        assert_eq!(script.Statements[4].Text, "counter");
        assert_eq!(script.Statements[5].Command, "NOT_A_COMMAND");
        assert_eq!(script.Statements[5].Text, "stuff");
        assert!(Binary_Sc::read(b"// only\n\n").unwrap().Statements.is_empty());
    }

    #[test]
    fn mainScReadsTheRetailFile() {
        let path = [
            r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City",
            r"C:\Users\smorey01\Games\Grand Theft Auto Vice City",
            r"C:\_GITHUB\Grand Theft Auto Vice City",
        ].into_iter().map(|root| Path::new(root).join(r"data\main.sc")).find(|p| p.is_file());
        let Some(path) = path else { return; };
        let data = std::fs::read(&path).unwrap();
        let script = Binary_Sc::read(&data).unwrap();
        assert_eq!(script.Statements.len(), 185);
        assert_eq!(script.Statements[0].Command, "VAR_INT");
        assert_eq!(script.Statements[0].Text, "player");
        assert_eq!(script.Statements[184].Command, "TERMINATE_THIS_SCRIPT");
        assert_eq!(script.Statements[184].Text, "");
        assert!(script.Statements.iter().any(|s| s.Command == "counter_create_car" && s.Text == "= 151 //CAR_CHEETAH"));
        assert!(script.Statements.iter().any(|s| s.Command == "GET_GROUND_Z_FOR_3D_COORD" && s.Text == "x_float_m y_float_m z_float_m\tz_float_m"));
        assert!(script.Statements.iter().any(|s| s.Command == "++car_colour" && s.Text.is_empty()));
        assert!(script.Statements.iter().all(|s| s.Command != "LAUNCH_MISSION"));
    }

    #[test]
    fn debugScReadsTheRetailFile() {
        let path = [
            r"C:\Program Files\Rockstar Games\Grand Theft Auto Vice City",
            r"C:\Users\smorey01\Games\Grand Theft Auto Vice City",
            r"C:\_GITHUB\Grand Theft Auto Vice City",
        ].into_iter().map(|root| Path::new(root).join(r"data\debug.sc")).find(|p| p.is_file());
        let Some(path) = path else { return; };
        let data = std::fs::read(&path).unwrap();
        let script = Binary_Sc::read(&data).unwrap();
        assert_eq!(script.Statements.len(), 174);
        assert_eq!(script.Statements[0].Command, "MISSION_START");
        assert_eq!(script.Statements[0].Text, "");
        assert_eq!(script.Statements[173].Command, "MISSION_END");
        assert_eq!(script.Statements[173].Text, "");
        assert!(script.Statements.iter().any(|s| s.Command == "SCRIPT_NAME" && s.Text == "debug"));
        assert!(script.Statements.iter().any(|s| s.Command == "counter_create_car" && s.Text == "= 105 //CAR_CHEETAH"));
    }
}
