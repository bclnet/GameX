// PORT-SOURCE: Families/GameX.Crytek/Formats/Core/Model.cs
// PORT-SHA: c3e74b3547047b88
// PORT-STATUS: partial
//
// Ported: `Model` fields, constructor, `ReadFileHeader`, `CreateDummyRootNode`,
// `ReadChunkHeaders`, `ReadChunks`, `NodeMap`, `HasBones`, `HasGeometry`, and
// the `#if LOG` methods. `GameX.Crytek.csproj` defines `LOG`.
// `Console.Title` has no equivalent in this tree, so the constructor skips it.
// `FileType`, `FileVersion`, and `ChunkType` live in `binary_types.rs`.
// Chunk types are named from `chunks.rs`: `Chunk`, `ChunkHeader`, `ChunkNode`,
// `ChunkNode_823`, `ChunkCompiledBones`. `Model.cs` does not name `ChunkMesh`;
// `HasGeometry` compares `ChunkType.Mesh` and `ChunkType.MeshIvo`.
// `chunks.rs` declares the chunk classes. This file calls `Chunk::New`,
// `Chunk::NewChunkHeader` (C# `Chunk.New<ChunkHeader>`), `ChunkHeader.Read`,
// `Chunk.Load`, `Chunk.Read`, `Chunk.SkipBytesRemaining`, `Chunk.asChunkNode`,
// `Chunk.asChunkCompiledBones`, and `Chunk::fromNode`.
// C# `Dictionary` is `HashMap`. `RootNode`, `Bones`, and node parents are
// `Rc<RefCell<...>>` because C# shares those objects.

use std::cell::RefCell;
use std::collections::HashMap;
use std::io::{Seek, SeekFrom};
use std::path::Path;
use std::rc::Rc;
use gamex::binary::Stream;
use openx_poly::io::reader::BinaryReaderExt;
use openx_poly::log::Log;
use super::chunks::{Chunk, ChunkCompiledBones, ChunkHeader, ChunkNode, ChunkNode_823};
use super::models::compiled_bone::Matrix4x4;
use super::skinning_info::SkinningInfo;
pub use crate::formats::binary_types::{ChunkType, FileType, FileVersion};

/// C# `class Model`.
pub struct Model {
    pub RootNode: Option<Rc<RefCell<ChunkNode>>>,
    ChunkHeaders: Vec<ChunkHeader>,
    pub ChunkMap: HashMap<i32, Chunk>,
    pub FileName: Option<String>,
    pub FileSignature: Option<String>,
    pub FileType: FileType,
    pub FileVersion: FileVersion,
    pub ChunkTableOffset: i32,
    pub SkinningInfo: SkinningInfo,
    pub Bones: Option<ChunkCompiledBones>,
    pub NumChunks: u32,
    _nodeMap: Option<HashMap<i32, Rc<RefCell<ChunkNode>>>>,
}

impl Model {
    /// C# `Model((string fileName, Stream stream) file)`.
    pub fn new(fileName: &str, stream: &mut Stream) -> Self {
        let mut model = Self {
            RootNode: None,
            ChunkHeaders: Vec::new(),
            ChunkMap: HashMap::new(),
            FileName: Path::new(fileName).file_name().map(|n| n.to_string_lossy().into_owned()),
            FileSignature: None,
            FileType: FileType::default(),
            FileVersion: FileVersion::default(),
            ChunkTableOffset: 0,
            SkinningInfo: SkinningInfo::default(),
            Bones: None,
            NumChunks: 0,
            _nodeMap: None,
        };
        // C# `Console.Title = $"Processing {FileName}..."`. No console title API exists here.
        model.ReadFileHeader(stream);
        model.ReadChunkHeaders(stream);
        model.ReadChunks(stream);
        model
    }

    /// C# `NodeMap`.
    pub fn NodeMap(&mut self) -> &HashMap<i32, Rc<RefCell<ChunkNode>>> {
        if self._nodeMap.is_some() { return self._nodeMap.as_ref().unwrap(); }
        let mut nodeMap: HashMap<i32, Rc<RefCell<ChunkNode>>> = HashMap::new();
        let rootNode = self.RootNode.clone();
        self.RootNode = rootNode.or_else(|| self.RootNode.clone());
        let mut nodes: Vec<Rc<RefCell<ChunkNode>>> = self.ChunkMap.values()
            .filter(|c| c.ChunkType == ChunkType::Node)
            .map(|c| c.asChunkNode().expect("ChunkNode"))
            .collect();
        nodes.sort_by_key(|c| c.borrow().ID);
        for node in nodes {
            let id = node.borrow().ID;
            if let Some(knownNode) = nodeMap.get(&id).cloned() {
                let parentNode = knownNode.borrow().ParentNode.clone();
                let parentNode = parentNode.map(|parent| {
                    let parentId = parent.borrow().ID;
                    nodeMap.get(&parentId).cloned().expect("parent")
                });
                node.borrow_mut().ParentNode = parentNode;
            }
            nodeMap.insert(id, node);
        }
        self._nodeMap = Some(nodeMap);
        self._nodeMap.as_ref().unwrap()
    }

    /// C# `HasBones`.
    pub fn HasBones(&self) -> bool { self.Bones.is_some() }

    /// C# `HasGeometry`.
    pub fn HasGeometry(&self) -> bool {
        self.ChunkMap.values().any(|n| n.ChunkType == ChunkType::Mesh || n.ChunkType == ChunkType::MeshIvo)
    }

    /// C# `ReadFileHeader`.
    fn ReadFileHeader(&mut self, r: &mut Stream) {
        r.seek(SeekFrom::Start(0)).unwrap();
        self.FileSignature = r.readFWString(4).unwrap();
        if self.FileSignature.as_deref() == Some("CrCh") {
            self.FileVersion = FileVersion(r.readUInt32().unwrap());
            self.NumChunks = r.readUInt32().unwrap();
            self.ChunkTableOffset = r.readInt32().unwrap();
            return;
        } else if self.FileSignature.as_deref() == Some("#ivo") {
            self.FileVersion = FileVersion(r.readUInt32().unwrap());
            self.NumChunks = r.readUInt32().unwrap();
            self.ChunkTableOffset = r.readInt32().unwrap();
            self.CreateDummyRootNode();
            return;
        }

        r.seek(SeekFrom::Start(0)).unwrap();
        self.FileSignature = r.readFWString(8).unwrap();
        if self.FileSignature.as_deref() == Some("CryTek") {
            self.FileType = FileType(r.readUInt32().unwrap());
            self.FileVersion = FileVersion(r.readUInt32().unwrap());
            self.ChunkTableOffset = r.readInt32().unwrap() + 4;
            self.NumChunks = r.readUInt32().unwrap();
            return;
        } else { panic!("Unsupported FileSignature {}", self.FileSignature.as_deref().unwrap_or("")); }
    }

    /// C# `CreateDummyRootNode`.
    fn CreateDummyRootNode(&mut self) {
        let mut rootNode = ChunkNode_823::default();
        rootNode.Name = self.FileName.clone();
        rootNode.ObjectNodeID = 2;
        rootNode.ParentNodeID = !0;
        rootNode.__NumChildren = 0;
        rootNode.MatID = 0;
        rootNode.Transform = Matrix4x4::Identity();
        rootNode.ChunkType = ChunkType::Node;
        rootNode.ID = 1;
        let node = Rc::new(RefCell::new(rootNode.intoChunkNode()));
        self.RootNode = Some(node.clone());
        // C# `rootNode._model = this`. Chunk loads store `_model` as `Option<*mut Model>`.
        let model = self as *mut Model;
        {
            let mut root = node.borrow_mut();
            root._model = Some(model);
            root.Chunk._model = Some(model);
        }
        self.ChunkMap.insert(1, Chunk::fromNode(node));
    }

    /// C# `ReadChunkHeaders`.
    fn ReadChunkHeaders(&mut self, r: &mut Stream) {
        r.seek(SeekFrom::Start(self.ChunkTableOffset as u64)).unwrap();
        for _ in 0..self.NumChunks {
            let mut header = Chunk::NewChunkHeader(self.FileVersion.0);
            header.Read(r);
            self.ChunkHeaders.push(header);
        }
    }

    /// C# `ReadChunks`.
    fn ReadChunks(&mut self, r: &mut Stream) {
        let headers = self.ChunkHeaders.clone();
        for chunkHeaderItem in headers {
            let mut chunk = Chunk::New(chunkHeaderItem.ChunkType, chunkHeaderItem.Version);
            self.ChunkMap.insert(chunkHeaderItem.ID, chunk);
            let mut chunk = self.ChunkMap.remove(&chunkHeaderItem.ID).unwrap();
            chunk.Load(self, &chunkHeaderItem);
            chunk.Read(r);
            chunk.SkipBytesRemaining(r);

            if chunkHeaderItem.ChunkType == ChunkType::Node && self.RootNode.is_none() {
                self.RootNode = chunk.asChunkNode();
            }

            if chunkHeaderItem.ChunkType == ChunkType::CompiledBones
                || chunkHeaderItem.ChunkType == ChunkType::CompiledBonesSC
                || chunkHeaderItem.ChunkType == ChunkType::CompiledBonesIvo
            {
                self.Bones = chunk.asChunkCompiledBones();
            }
            self.ChunkMap.insert(chunkHeaderItem.ID, chunk);
        }
    }

    /// C# `LogFileHeader`. Compiled because the project defines `LOG`.
    pub fn LogFileHeader(&self) {
        Log::info("*** HEADER ***");
        Log::info(&format!("    Header Filesignature: {}", self.FileSignature.as_deref().unwrap_or("")));
        Log::info(&format!("    FileType:             {}", self.FileType.0));
        Log::info(&format!("    ChunkVersion:         {}", self.FileVersion.0));
        Log::info(&format!("    ChunkTableOffset:     {}", self.ChunkTableOffset));
        Log::info(&format!("    NumChunks:            {}", self.NumChunks));
        Log::info("*** END HEADER ***");
    }

    /// C# `LogChunkTable`. Compiled because the project defines `LOG`.
    pub fn LogChunkTable(&self) {
        Log::info("*** Chunk Header Table***");
        Log::info("Chunk Type              Version   ID        Size      Offset    ");
        for chkHdr in &self.ChunkHeaders {
            Log::info(&format!("{:<24}{:<10}{:<10}{:<10}{:<10}", chkHdr.ChunkType.0, chkHdr.Version, chkHdr.ID, chkHdr.Size, chkHdr.Offset));
        }
        println!("*** Chunk Header Table***");
        println!("Chunk Type              Version   ID        Size      Offset    ");
        for chkHdr in &self.ChunkHeaders {
            println!("{:<24}{:<10}{:<10}{:<10}{:<10}", chkHdr.ChunkType.0, chkHdr.Version, chkHdr.ID, chkHdr.Size, chkHdr.Offset);
        }
    }
}