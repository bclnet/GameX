// PORT-SOURCE: Families/GameX.Crytek/Formats/CryEngine/Binary.cs
// PORT-STATUS: partial
//
// Moved from `Formats/Binary.cs`. Ported: `Binary_Cry3`'s constructors,
// `current`, and `read` (ZipArchiveX ZipKind.Cry3 central-directory names),
// and `Binary_CryXml`. `readData` still fails: entry bodies are not ported.
// `Binary_CryFile` is a factory slot. Commented `Write` / `WriteData` stay
// commented.
// A file that already starts with `<` is kept as text. There is no XML
// document type in this crate.

use std::collections::HashMap;
use std::fmt;
use std::io::{Error, ErrorKind, Read, Seek, SeekFrom};
use std::sync::atomic::Ordering;
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, Archive, BinaryArchive, Stream, Task};
use gamex::meta::{fileName, FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};
use gamex_uncore::vendor::system_io_compression::{ZipArchiveX, ZipKind};
use openx_poly::prelude::BinaryReaderExt;
use openx_vfx::vfx::VfsRead;

fn fromResult<'a>(value: std::io::Result<Tag>) -> Task<'a, Tag> { Box::pin(std::future::ready(value)) }

macro_rules! unportedFactory {
    ($name:ident) => {
        pub struct $name;
        impl $name {
            pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
                Box::pin(async { Err(Error::new(ErrorKind::Unsupported, concat!(stringify!($name), " isn't ported"))) })
            }
        }
    };
}

unportedFactory!(Binary_CryFile);

/// Binary_Cry3
pub struct Binary_Cry3 {
    key: Option<Vec<u8>>,
}

impl Binary_Cry3 {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Cry3 { key: None }));
        CURRENT.clone()
    }

    /// C# `Binary_Cry3(byte[] key = null)`.
    pub fn new(key: Option<Vec<u8>>) -> Self { Self { key } }
}

impl ArcBinary for Binary_Cry3 {
    fn read<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            source.useReader.store(false, Ordering::Relaxed);
            source.setFiles(Some(Vec::new()));
            let Some(r) = r else { return Err(Error::new(ErrorKind::InvalidData, "ZipArchiveX: no reader")); };
            let entries = ZipArchiveX::list(r, &source.base.binPath, self.key.as_deref(), ZipKind::Cry3)?;
            let mut files = Vec::new();
            let mut parentByPath: HashMap<String, usize> = HashMap::new();
            let mut partByPath: HashMap<String, Vec<Arc<FileSource>>> = HashMap::new();
            for s in entries {
                if s.name.ends_with('/') { continue; }
                let path = s.name.replace('\\', "/");
                let metadata = Arc::new(FileSource { path: path.clone(), packedSize: s.packedSize, fileSize: s.fileSize, ..Default::default() });
                if path.len() >= 4 && path[path.len() - 4..].eq_ignore_ascii_case(".dds") {
                    parentByPath.insert(path, files.len());
                    files.push(metadata);
                } else if path.len() > 8 && path[path.len() - 8..].to_ascii_lowercase().contains(".dds.") {
                    let idx = path.to_ascii_lowercase().find(".dds").unwrap_or(0);
                    let parentPath = path[..idx + 4].to_string();
                    partByPath.entry(parentPath).or_default().push(metadata);
                } else {
                    files.push(metadata);
                }
            }
            for (parent, parts) in partByPath {
                if let Some(&i) = parentByPath.get(&parent) {
                    let mut row = (*files[i]).clone();
                    row.parts = Some(parts);
                    files[i] = Arc::new(row);
                }
            }
            source.setFiles(Some(files));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, source: &'a BinaryArchive, r: Option<&'a mut dyn VfsRead>, file: &'a Arc<FileSource>, option: &'a Tag) -> Task<'a, Option<gamex::binary::Stream>> {
        let _ = (source, r, file, option);
        Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "ZipArchiveX ZipKind.Cry3 isn't ported")) })
    }
}

// #region Binary_CryXml

struct CryXmlNode {
    nodeId: i32,
    nodeNameOffset: i32,
    attributeCount: i16,
    parentNodeId: i32,
}

/// One element of a `Binary_CryXml` document.
#[derive(Clone, Debug, Default)]
pub struct CryXmlElement {
    pub name: String,
    pub attributes: Vec<(String, String)>,
    pub children: Vec<CryXmlElement>,
}

/// Binary_CryXml
pub struct Binary_CryXml {
    pub documentElement: Option<CryXmlElement>,
    text: Option<String>,
}

impl Binary_CryXml {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Self::new(r, false).map(|s| Tag::Info(Arc::new(s))))
    }

    pub fn new(r: &mut Stream, writeLog: bool) -> std::io::Result<Self> {
        let peek = peekChar(r)?;
        if peek == Some('<') {
            let mut bytes = Vec::new();
            r.read_to_end(&mut bytes)?;
            return Ok(Self { documentElement: None, text: Some(String::from_utf8_lossy(&bytes).into_owned()) });
        }
        if peek != Some('C') { return Err(Error::new(ErrorKind::InvalidData, "Unknown File Format")); }

        let header = r.readFWString(7)?.unwrap_or_default();
        if header == "CryXml" || header == "CryXmlB" { r.readVAString(usize::MAX, 0, None)?; }
        else if header == "CRY3SDK" { r.readBytes(2)?; }
        else { return Err(Error::new(ErrorKind::InvalidData, "Unknown File Format")); }

        let fileLength = r.readInt32()?;
        let position = r.stream_position()?;
        let length = r.seek(SeekFrom::End(0))? as i32;
        r.seek(SeekFrom::Start(position))?;
        if fileLength != length { return Err(Error::new(ErrorKind::InvalidData, "Invalid byte order")); }

        let nodeTableOffset = r.readInt32()?;
        let nodeTableCount = r.readInt32()?;
        let nodeTableSize = 28;

        let attributeTableOffset = r.readInt32()?;
        let attributeTableCount = r.readInt32()?;
        let attributeTableSize = 8;

        let childTableOffset = r.readInt32()?;
        let childTableCount = r.readInt32()?;
        let childTableSize = 4;

        let stringTableOffset = r.readInt32()?;
        let stringTableCount = r.readInt32()?;
        let _ = stringTableCount;

        if writeLog {
            println!("Header");
            println!("header {header}");
            println!("fileLength {fileLength}");
            println!("nodeTable {nodeTableOffset} {nodeTableCount}");
            println!("attributeTable {attributeTableOffset} {attributeTableCount}");
            println!("childTable {childTableOffset} {childTableCount}");
            println!("stringTable {stringTableOffset} {stringTableCount}");
        }

        let mut nodeTable = Vec::new();
        r.seek(SeekFrom::Start(nodeTableOffset as u64))?;
        let mut nodeId = 0;
        while (r.stream_position()? as i32) < nodeTableOffset + nodeTableCount * nodeTableSize {
            let nodeNameOffset = r.readInt32()?;
            let _itemType = r.readInt32()?;
            let attributeCount = r.readInt16()?;
            let _childCount = r.readInt16()?;
            let parentNodeId = r.readInt32()?;
            let _firstAttributeIndex = r.readInt32()?;
            let _firstChildIndex = r.readInt32()?;
            let _reserved = r.readInt32()?;
            let _ = (_itemType, _childCount, _firstAttributeIndex, _firstChildIndex, _reserved);
            nodeTable.push(CryXmlNode { nodeId, nodeNameOffset, attributeCount, parentNodeId });
            nodeId += 1;
        }

        let mut attributeTable = Vec::new();
        r.seek(SeekFrom::Start(attributeTableOffset as u64))?;
        while (r.stream_position()? as i32) < attributeTableOffset + attributeTableCount * attributeTableSize {
            attributeTable.push((r.readInt32()?, r.readInt32()?));
        }

        r.seek(SeekFrom::Start(childTableOffset as u64))?;
        while (r.stream_position()? as i32) < childTableOffset + childTableCount * childTableSize {
            r.readInt32()?;
        }

        let mut dataTable = Vec::new();
        r.seek(SeekFrom::Start(stringTableOffset as u64))?;
        while (r.stream_position()? as i32) < length {
            let position = r.stream_position()? as i32;
            dataTable.push((position - stringTableOffset, r.readVAString(usize::MAX, 0, None)?));
        }

        let dataMap: HashMap<i32, String> = dataTable.into_iter().collect();
        let mut attributeIndex = 0usize;
        let mut built: HashMap<i32, CryXmlElement> = HashMap::new();
        let mut childIds: HashMap<i32, Vec<i32>> = HashMap::new();
        let mut roots = Vec::new();
        for node in &nodeTable {
            let mut element = CryXmlElement { name: dataMap[&node.nodeNameOffset].clone(), attributes: Vec::new(), children: Vec::new() };
            for _ in 0..node.attributeCount {
                let (nameOffset, valueOffset) = attributeTable[attributeIndex];
                let value = dataMap.get(&valueOffset).cloned().unwrap_or_else(|| "BUGGED".into());
                element.attributes.push((dataMap[&nameOffset].clone(), value));
                attributeIndex += 1;
            }
            built.insert(node.nodeId, element);
            if built.contains_key(&node.parentNodeId) { childIds.entry(node.parentNodeId).or_default().push(node.nodeId); }
            else { roots.push(node.nodeId); }
        }
        let documentElement = roots.first().map(|id| materialize(*id, &built, &childIds));
        Ok(Self { documentElement, text: None })
    }
}

fn materialize(id: i32, built: &HashMap<i32, CryXmlElement>, childIds: &HashMap<i32, Vec<i32>>) -> CryXmlElement {
    let mut element = built[&id].clone();
    if let Some(children) = childIds.get(&id) {
        element.children = children.iter().map(|child| materialize(*child, built, childIds)).collect();
    }
    element
}

fn peekChar(r: &mut Stream) -> std::io::Result<Option<char>> {
    let position = r.stream_position()?;
    let mut byte = [0u8; 1];
    let read = r.read(&mut byte)?;
    r.seek(SeekFrom::Start(position))?;
    Ok(if read == 0 { None } else { Some(byte[0] as char) })
}

impl fmt::Display for Binary_CryXml {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        if let Some(text) = &self.text { return write!(f, "{text}"); }
        if let Some(root) = &self.documentElement { writeElement(f, root, 0) } else { Ok(()) }
    }
}

fn writeElement(f: &mut fmt::Formatter<'_>, element: &CryXmlElement, depth: usize) -> fmt::Result {
    write!(f, "{:indent$}<{}", "", element.name, indent = depth * 2)?;
    for (name, value) in &element.attributes { write!(f, " {name}=\"{value}\"")?; }
    if element.children.is_empty() { return writeln!(f, " />"); }
    writeln!(f, ">")?;
    for child in &element.children { writeElement(f, child, depth + 1)?; }
    writeln!(f, "{:indent$}</{}>", "", element.name, indent = depth * 2)
}

impl IHaveMetaInfo for Binary_CryXml {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "Text".into(),
            name: file.map(|f| fileName(&f.path)).unwrap_or_default(),
            value: Tag::Str(self.to_string()),
            ..Default::default()
        })), vec![], false)]
    }
}

// #endregion

#[cfg(test)]
mod tests {
    use super::*;
    use gamex::binary::{getResult, BinaryArchive, BinaryState};
    use gamex::family::FamilyGame;
    use openx_vfx::vfx::{DirectoryFileSystem, VfsRead};
    use std::io::Cursor;
    use std::sync::atomic::Ordering;

    #[test]
    fn cry3ClearsUseReaderAndFailsOnZipArchiveX() {
        let state = BinaryState::new(Arc::new(DirectoryFileSystem::new("", None)), FamilyGame::empty(), None, Some("a.pak"), Tag::None);
        let arc = BinaryArchive::new(None, state, Some(Binary_Cry3::current()));
        assert!(arc.useReader.load(Ordering::Relaxed));
        let binary = Binary_Cry3::new(Some(vec![1, 2, 3]));
        let mut cursor = Cursor::new(Vec::<u8>::new());
        let err = getResult(binary.read(&arc, Some(&mut cursor as &mut dyn VfsRead), &Tag::None)).unwrap_err();
        assert!(err.to_string().contains("ZipArchiveX"), "{err}");
        assert!(!arc.useReader.load(Ordering::Relaxed));
        assert!(arc.files().unwrap().is_empty());
    }
}
