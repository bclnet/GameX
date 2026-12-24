// PORT-SOURCE: Families/GameX.EA/Engines/TxdLookup.cs
// PORT-SHA: 29ebd60c19a6a565
// PORT-STATUS: partial
//
// Names the texture dictionary for a model. IDE column 2 is the dictionary.
// A missing row uses the model name. open reports that a dictionary was found.
// There is no GL upload here. Cargo is not on this machine, so this file was not compiled.

use std::any::Any;
use std::collections::HashMap;

use gamex::binary::{getResult, Archive};
use gamex::meta::{IHaveMetaInfo, Tag};

use crate::criterion::engines::dff_object_builder::DffMesh;
use crate::criterion::formats::renderware::binary::{Binary_Ide, Binary_Txd};

const SECTIONS: [&str; 7] = ["objs", "tobj", "anim", "cars", "weap", "hier", "peds"];

fn isModel(name: &str) -> bool {
    !name.is_empty() && SECTIONS.iter().any(|section| name.eq_ignore_ascii_case(section))
}

fn endsIde(path: &str) -> bool {
    path.len() >= 4 && path[path.len() - 4..].eq_ignore_ascii_case(".ide")
}

/// C# `Models`. The first IDE row wins. A source that is not a binary archive is empty.
pub fn models(source: &dyn Archive) -> HashMap<String, String> {
    let mut map = HashMap::new();
    let Some(arc) = source.asBinaryArchive() else { return map };
    let paths: Vec<String> = {
        let guard = arc.files.read().unwrap_or_else(|e| e.into_inner());
        let Some(files) = guard.as_ref() else { return map };
        files.iter().filter(|file| endsIde(&file.path)).map(|file| file.path.clone()).collect()
    };
    for path in paths {
        let tag = Tag::Str(path);
        if !source.contains(&tag).unwrap_or(false) { continue; }
        let Ok(asset) = getResult(source.getAsset(&tag, &Tag::None, false)) else { continue };
        let Tag::Info(info) = asset else { continue };
        let Some(ide) = (info.as_ref() as &dyn Any).downcast_ref::<Binary_Ide>() else { continue };
        for section in &ide.Sections {
            if !isModel(&section.Name) { continue; }
            for row in &section.Rows {
                if row.len() < 3 { continue; }
                let model = &row[1];
                let txd = &row[2];
                if model.is_empty() || txd.is_empty() { continue; }
                map.entry(model.to_lowercase()).or_insert_with(|| txd.clone());
            }
        }
    }
    map
}

/// C# `Open`. The first path that contains the dictionary wins. A miss is false.
pub fn open(source: &dyn Archive, name: &str) -> bool {
    if name.is_empty() { return false; }
    let paths = [
        format!("models/gta3.img:{name}.txd"),
        format!("models/{name}.txd"),
        format!("models/generic/{name}.txd"),
        format!("txd/{name}.txd"),
    ];
    for path in paths {
        let tag = Tag::Str(path);
        if !source.contains(&tag).unwrap_or(false) { continue; }
        let Ok(asset) = getResult(source.getAsset(&tag, &Tag::None, false)) else { continue };
        let Tag::Info(info) = asset else { continue };
        if (info.as_ref() as &dyn Any).downcast_ref::<Binary_Txd>().is_some() { return true; }
    }
    false
}

/// C# `ForModel`. The IDE dictionary, or the model name when the row is missing.
pub fn forModel(map: &HashMap<String, String>, name: &str) -> String {
    if name.is_empty() { return String::new(); }
    if let Some(txd) = map.get(&name.to_lowercase()) {
        if !txd.is_empty() { return txd.clone(); }
    }
    name.to_string()
}

/// C# `Stem`. The file stem after the last archive colon.
pub fn stem(path: &str) -> String {
    if path.is_empty() { return String::new(); }
    let name = path.replace('\\', "/");
    let name = match name.rfind(':') {
        Some(colon) => &name[colon + 1..],
        None => name.as_str(),
    };
    let file = name.rsplit('/').next().unwrap_or(name);
    match file.rfind('.') {
        Some(dot) if dot > 0 => file[..dot].to_string(),
        _ => file.to_string(),
    }
}

/// C# `Stamp`. Fills an empty dictionary name. A name that is already set stays.
pub fn stamp(mesh: &mut DffMesh, txd: &str) {
    if txd.is_empty() { return; }
    for sub in &mut mesh.Submeshes {
        if sub.Txd.is_empty() { sub.Txd = txd.to_string(); }
    }
}
