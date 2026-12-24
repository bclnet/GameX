// PORT-SOURCE: Families/GameX.Crytek/Formats/Core/Chunks.cs
// PORT-SHA: 98476f7e63154ec6
// PORT-STATUS: partial
//
// Every chunk class and versioned subclass in Chunks.cs is declared here.
// `Chunk.New<T>` has no reflection: each base type matches `{T}_{version:X}`
// (uppercase hex, no 0x) and a miss panics with
// `Version {version:X} of {T} is not supported`.
// `ChunkMeshMorphTargets_800` is abstract, so version 800 of
// `ChunkMeshMorphTargets` is that miss.
// `ChunkDataStream_900` and `ChunkMeshSubsets_900` have no parameterless
// constructor, so `Chunk.New` of those versions panics the way
// `Activator.CreateInstance` does.
//
// Rust has no class inheritance. Each subclass stores its C# base.
// `Chunk` is the value `Chunk.New` returns. `model.rs` stores that value in
// `ChunkMap` and calls `Chunk::New`, `Chunk::NewChunkHeader`, `Load`, `Read`,
// `SkipBytesRemaining`, `asChunkNode`, `asChunkCompiledBones`, and `fromNode`.
// `Chunk.Load` keeps a raw pointer to the `Model` because C# stores the
// reference and `Read` mutates `SkinningInfo` and `ChunkMap`.
//
// Assumed module paths:
// - `super::model::Model` — `FileVersion` and `ChunkType` are re-exported
//   from `crate::formats::binary_types`.
// - `super::skinning_info::SkinningInfo` — `IRGBA`, `TFace`, `IntSkinVertex`,
//   `MeshMorphTargetVertex`, `PhysicalProxy`, `MeshBoneMapping`, and
//   `Matrix3x3` are re-exported from `crate::formats::binary_types`.
// - `super::i_binary_chunk::IBinaryChunk` — `Read` and `Write` return `()`.
// - `super::models::compiled_bone::{CompiledBone, Matrix4x4}` —
//   `PhysicsGeometry` is re-exported from `crate::formats::binary_types`.
// - `super::models::physics_data::PhysicsData` — `Quaternion` is re-exported
//   from `crate::formats::binary_types`.
// - `crate::formats::cryengine::binary::Binary_CryXml`
// - `crate::formats::binary_types` — `Vector3`, `DataStreamType`, `CtrlType`,
//   `HelperType`, `MtlNameType`, `MtlNamePhysicsType`, `CompiledPhysicalBone`,
//   `Key`, `Tangent`, `MeshSubset`, `RangeEntity`.
//
// Vector2/Vector4 are local structs with C#'s field names. `binary_types.rs`
// does not declare them.
// `MathX.SwapEndian` is parked; byte swaps use `swap_bytes`.
// C# `{value:Center}` is not a numeric format. Log and ToString print the
// uppercase hex `{value:X}` would print, which is what the `0x` prefixes expect.
// `#if LOG` bodies are ported: GameX.Crytek defines LOG. The `#if false` node
// transform block stays commented. Prefab.cs is out of scope.
// `Random.Next` is not .NET's sequence.
// Still incomplete:
// - `IBinaryChunk::Read` panics. The trait reader is generic, and `Binary_CryXml::new` needs `Stream`. `Model` calls `Chunk::Read`.
// - `ChunkNode.ObjectChunk` returns the `ChunkMap` entry. `Chunk` is not `Clone`, so the getter keeps the map pointer.
// - `GetSkinningInfo` returns a clone. Mutations go through `withSkinningInfo`.
// - `LogMatrices` does not call Inverse, Conjugate, or ConjugateTranspose. Those extensions are not on the Rust `Matrix3x3` stand-in.
// - `ChunkHeader` stores the header fields `Model` reads. It does not embed `ChunkBase`, because `ChunkBase` stores a header.

use std::cell::RefCell;
use std::collections::{HashMap, HashSet};
use std::fmt;
use std::io::{Read, Seek, SeekFrom, Write};
use std::rc::Rc;

use gamex::binary::Stream;
use openx_poly::log::Log;
use openx_poly::poly::Float3;
use openx_poly::prelude::BinaryReaderExt;

use super::i_binary_chunk::IBinaryChunk;
use super::model::Model;
use super::models::compiled_bone::{CompiledBone, Matrix4x4};
use super::models::physics_data::PhysicsData;
use super::skinning_info::SkinningInfo;
use crate::formats::binary_types::{
    ChunkType, CompiledPhysicalBone, CtrlType, DataStreamType, FileVersion, HelperType, IRGBA,
    IntSkinVertex, Key, Matrix3x3, MeshBoneMapping, MeshMorphTargetVertex, MeshSubset,
    MtlNamePhysicsType, MtlNameType, PhysicalProxy, Quaternion, RangeEntity, TFace, Tangent, Vector3,
};
use crate::formats::cryengine::binary::Binary_CryXml;

#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Vector2 { pub X: f32, pub Y: f32 }
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Vector4 { pub X: f32, pub Y: f32, pub Z: f32, pub W: f32 }

impl Vector3 {
    pub fn scale(self, s: f32) -> Self { Self { X: self.X * s, Y: self.Y * s, Z: self.Z * s } }
}
impl Matrix4x4 {
    pub fn Transpose(self) -> Self {
        Self {
            M11: self.M11, M12: self.M21, M13: self.M31, M14: self.M41,
            M21: self.M12, M22: self.M22, M23: self.M32, M24: self.M42,
            M31: self.M13, M32: self.M23, M33: self.M33, M34: self.M43,
            M41: self.M14, M42: self.M24, M43: self.M34, M44: self.M44,
        }
    }
}

impl fmt::Display for DataStreamType {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result { write!(f, "{}", self.0) }
}

fn fromFloat3(v: Float3) -> Vector3 { Vector3 { X: v.x, Y: v.y, Z: v.z } }
fn takeVec3<R: Read + Seek>(r: &mut R) -> Vector3 { fromFloat3(r.readVector3().unwrap()) }
fn takeVec2<R: Read + Seek>(r: &mut R) -> Vector2 { let v = r.readVector2().unwrap(); Vector2 { X: v.x, Y: v.y } }
fn takeHalfVec3<R: Read + Seek>(r: &mut R) -> Vector3 { fromFloat3(r.readHalfVector3().unwrap()) }
fn takeHalf16Vec3<R: Read + Seek>(r: &mut R) -> Vector3 { fromFloat3(r.readHalf16Vector3().unwrap()) }
fn takeHalfVec2<R: Read + Seek>(r: &mut R) -> Vector2 { let v = r.readHalfVector2().unwrap(); Vector2 { X: v.x, Y: v.y } }
fn takeQuat<R: Read + Seek>(r: &mut R) -> Quaternion { let v = r.readQuaternion().unwrap(); Quaternion { X: v.x, Y: v.y, Z: v.z, W: v.w } }
fn streamLen<R: Read + Seek>(r: &mut R) -> u64 {
    let pos = r.stream_position().unwrap();
    let len = r.seek(SeekFrom::End(0)).unwrap();
    r.seek(SeekFrom::Start(pos)).unwrap();
    len
}
fn formatCenter(value: u32) -> String { format!("{value:X}") }
fn formatCenterI(value: i32) -> String { format!("{value:X}") }
fn readFW<R: Read + Seek>(r: &mut R, length: i32) -> String { r.readFWString(length).unwrap().unwrap_or_default() }
fn readVW<R: Read + Seek>(r: &mut R) -> String { r.readVWString(usize::MAX, 0, None).unwrap() }
fn readL32W<R: Read + Seek>(r: &mut R) -> String { r.readL32WString(0, false).unwrap().unwrap_or_default() }
fn notSupported(version: u32, name: &str) -> ! { panic!("Version {version:X} of {name} is not supported") }
fn readChars<R: Read + Seek>(r: &mut R, count: usize) -> Vec<char> {
    let mut chars = Vec::with_capacity(count);
    for _ in 0..count {
        let unit = r.readUInt16().unwrap();
        chars.push(char::from_u32(unit as u32).unwrap_or('\u{FFFD}'));
    }
    chars
}
fn readIRGBA<R: Read + Seek>(r: &mut R) -> IRGBA {
    IRGBA { r: r.readByte().unwrap(), g: r.readByte().unwrap(), b: r.readByte().unwrap(), a: r.readByte().unwrap(), value: 0 }
}
fn readIRGBAArray<R: Read + Seek>(r: &mut R, count: i32, sizeOf: i32) -> Vec<IRGBA> {
    if count <= 0 { return Vec::new(); }
    if sizeOf > 0 && sizeOf != 4 { panic!("Sizes are different: {sizeOf}|4"); }
    let mut colors = Vec::with_capacity(count as usize);
    for _ in 0..count { colors.push(readIRGBA(r)); }
    colors
}
fn readVec3Array<R: Read + Seek>(r: &mut R, count: i32) -> Vec<Vector3> {
    let mut v = Vec::new();
    for _ in 0..count.max(0) { v.push(takeVec3(r)); }
    v
}
fn readVec2Array<R: Read + Seek>(r: &mut R, count: i32) -> Vec<Vector2> {
    let mut v = Vec::new();
    for _ in 0..count.max(0) { v.push(takeVec2(r)); }
    v
}
fn readU32Array<R: Read + Seek>(r: &mut R, count: i32) -> Vec<u32> {
    let mut v = Vec::new();
    for _ in 0..count.max(0) { v.push(r.readUInt32().unwrap()); }
    v
}
fn readU16Array<R: Read + Seek>(r: &mut R, count: i32) -> Vec<u16> {
    let mut v = Vec::new();
    for _ in 0..count.max(0) { v.push(r.readUInt16().unwrap()); }
    v
}
fn readF32Array<R: Read + Seek>(r: &mut R, count: i32) -> Vec<f32> {
    let mut v = Vec::new();
    for _ in 0..count.max(0) { v.push(r.readSingle().unwrap()); }
    v
}
fn readTFaceArray<R: Read + Seek>(r: &mut R, count: i32) -> Vec<TFace> {
    let mut faces = Vec::new();
    for _ in 0..count.max(0) {
        faces.push(TFace { I0: r.readUInt16().unwrap(), I1: r.readUInt16().unwrap(), I2: r.readUInt16().unwrap() });
    }
    faces
}
fn readMorphArray<R: Read + Seek>(r: &mut R, count: i32) -> Vec<MeshMorphTargetVertex> {
    let mut verts = Vec::new();
    for _ in 0..count.max(0) {
        verts.push(MeshMorphTargetVertex { VertexID: r.readUInt32().unwrap(), Vertex: fromFloat3(r.readVector3().unwrap()) });
    }
    verts
}
fn swapU32(v: u32) -> u32 { v.swap_bytes() }
fn swapI32(v: i32) -> i32 { v.swap_bytes() }
fn swapU16(v: u16) -> u16 { v.swap_bytes() }
fn swapI16(v: i16) -> i16 { v.swap_bytes() }
fn swapF32(v: f32) -> f32 { f32::from_bits(v.to_bits().swap_bytes()) }
fn colorFromValue(value: i32) -> IRGBA {
    let b = value.to_le_bytes();
    IRGBA { r: b[0], g: b[1], b: b[2], a: b[3], value: 0 }
}

static RND: std::sync::Mutex<u64> = std::sync::Mutex::new(0);
static ALREADY: std::sync::Mutex<Option<HashSet<i32>>> = std::sync::Mutex::new(None);

fn nextRandomRaw() -> i32 {
    let mut state = RND.lock().unwrap_or_else(|p| p.into_inner());
    if *state == 0 {
        *state = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_nanos() as u64).unwrap_or(1);
    }
    *state = state.wrapping_mul(6364136223846793005).wrapping_add(1);
    ((*state >> 33) % 100000) as i32
}

/// C# `abstract class ChunkHeader : Chunk`.
/// `Model` reads `ChunkType`, `Version`, `ID`, `Size`, and `Offset`, and calls `Read`.
#[derive(Clone, Default)]
pub struct ChunkHeader {
    pub Chunk: ChunkHeaderBase,
    pub headerKind: u32,
    pub ChunkType: ChunkType,
    pub Version: u32,
    pub ID: i32,
    pub Size: u32,
    pub Offset: u32,
}
/// Chunk fields stored on a header. A header cannot embed `ChunkBase`, because `ChunkBase` stores a header.
#[derive(Clone, Default)]
pub struct ChunkHeaderBase {
    pub ChunkType: ChunkType,
    pub Version: u32,
    pub ID: i32,
    pub Size: u32,
    pub Offset: u32,
}
impl ChunkHeader {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        match self.headerKind {
            0x744 => ChunkHeader_744 { ChunkHeader: self.clone() }.Read(r, self),
            0x745 => ChunkHeader_745 { ChunkHeader: self.clone() }.Read(r, self),
            0x746 => ChunkHeader_746 { ChunkHeader: self.clone() }.Read(r, self),
            0x900 => ChunkHeader_900 { ChunkHeader: self.clone() }.Read(r, self),
            _ => notSupported(self.headerKind, "ChunkHeader"),
        }
        self.Chunk.ChunkType = self.ChunkType;
        self.Chunk.Version = self.Version;
        self.Chunk.ID = self.ID;
        self.Chunk.Size = self.Size;
        self.Chunk.Offset = self.Offset;
    }
    pub fn ToString(&self) -> String {
        format!("*** CHUNK HEADER ***    ChunkType: {}    ChunkVersion: {}    Offset: {}    ID: {}    Size: {}*** END CHUNK HEADER ***", self.ChunkType.0, formatCenter(self.Version), formatCenter(self.Offset), formatCenterI(self.ID), formatCenter(self.Size))
    }
}
#[derive(Clone, Default)]
pub struct ChunkHeader_744 { pub ChunkHeader: ChunkHeader }
impl ChunkHeader_744 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R, header: &mut ChunkHeader) {
        header.ChunkType = ChunkType(r.readUInt32().unwrap());
        header.Version = r.readUInt32().unwrap();
        header.Offset = r.readUInt32().unwrap();
        header.ID = r.readInt32().unwrap();
        header.Size = 0; // TODO: Figure out how to return a size - postprocess header table maybe?
    }
}
#[derive(Clone, Default)]
pub struct ChunkHeader_745 { pub ChunkHeader: ChunkHeader }
impl ChunkHeader_745 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R, header: &mut ChunkHeader) {
        header.ChunkType = ChunkType(r.readUInt32().unwrap());
        header.Version = r.readUInt32().unwrap();
        header.Offset = r.readUInt32().unwrap();
        header.ID = r.readInt32().unwrap();
        header.Size = r.readUInt32().unwrap();
    }
}
#[derive(Clone, Default)]
pub struct ChunkHeader_746 { pub ChunkHeader: ChunkHeader }
impl ChunkHeader_746 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R, header: &mut ChunkHeader) {
        header.ChunkType = ChunkType(r.readUInt16().unwrap() as u32 + 0xCCCBF000);
        header.Version = r.readUInt16().unwrap() as u32;
        header.ID = r.readInt32().unwrap();
        header.Size = r.readUInt32().unwrap();
        header.Offset = r.readUInt32().unwrap();
    }
}
#[derive(Clone, Default)]
pub struct ChunkHeader_900 { pub ChunkHeader: ChunkHeader }
impl ChunkHeader_900 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R, header: &mut ChunkHeader) {
        header.ChunkType = ChunkType(r.readUInt32().unwrap());
        header.Version = r.readUInt32().unwrap();
        header.Offset = r.readUInt64().unwrap() as u32; // All other versions use uint. No idea why uint64 is needed.
        // 0x900 version chunks no longer have chunk IDs. Use a randon mumber for now.
        header.ID = ChunkBase::GetNextRandom();
    }
}

/// C# `class Chunk` fields. Subclasses embed this.
#[derive(Clone)]
pub struct ChunkBase {
    pub _header: ChunkHeader,
    pub _model: Option<*mut Model>,
    pub Offset: u32,
    pub ChunkType: ChunkType,
    pub Version: u32,
    pub ID: i32,
    pub Size: u32,
    pub DataSize: u32,
    pub SkippedBytes: HashMap<i64, u8>,
}
impl Default for ChunkBase {
    fn default() -> Self {
        Self {
            _header: ChunkHeader::default(),
            _model: None,
            Offset: 0,
            ChunkType: ChunkType::Any,
            Version: 0,
            ID: 0,
            Size: 0,
            DataSize: 0,
            SkippedBytes: HashMap::new(),
        }
    }
}
impl ChunkBase {
    pub fn Load(&mut self, model: &mut Model, header: &ChunkHeader) {
        self._model = Some(model as *mut Model);
        self._header = header.clone();
    }
    pub fn SkipBytes<R: Read + Seek>(&mut self, r: &mut R, bytesToSkip: i64) {
        if bytesToSkip == 0 { return; }
        let pos = r.stream_position().unwrap();
        if pos > self.Offset as u64 + self.Size as u64 && self.Size > 0 {
            Log::info(&format!("Buffer Overflow in chunk 0x{} ({} bytes)", formatCenterI(self.ID), pos - self.Offset as u64 - self.Size as u64));
        }
        if streamLen(r) < self.Offset as u64 + self.Size as u64 {
            Log::info(&format!("Corrupt Headers in chunk 0x{}", formatCenterI(self.ID)));
        }
        for _ in 0..bytesToSkip {
            let at = r.stream_position().unwrap() as i64 - self.Offset as i64;
            self.SkippedBytes.insert(at, r.readByte().unwrap());
        }
    }
    pub fn SkipBytesRemaining<R: Read + Seek>(&mut self, r: &mut R) {
        let pos = r.stream_position().unwrap() as i64;
        let skip = self.Size as i64 - (pos - self.Offset as i64).max(0);
        self.SkipBytes(r, skip);
    }
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkType = self._header.ChunkType;
        self.Version = self._header.Version;
        self.Offset = self._header.Offset;
        self.ID = self._header.ID;
        self.Size = self._header.Size;
        self.DataSize = self.Size;
        r.seek(SeekFrom::Start(self._header.Offset as u64)).unwrap();
        let fileVersion = unsafe { (*self._model.expect("_model")).FileVersion };
        if fileVersion == FileVersion::CryTek_3_4 || fileVersion == FileVersion::CryTek_3_5 {
            self.ChunkType = ChunkType(r.readUInt32().unwrap());
            self.Version = r.readUInt32().unwrap();
            self.Offset = r.readUInt32().unwrap();
            self.ID = r.readInt32().unwrap();
            self.DataSize = self.Size - 16;
        }
        if self.Offset != self._header.Offset || self.Size != self._header.Size {
            Log::info("Conflict in chunk definition");
            Log::info(&format!("{}+{}", formatCenter(self._header.Offset), formatCenter(self._header.Size)));
            Log::info(&format!("{}+{}", formatCenter(self.Offset), formatCenter(self.Size)));
        }
    }
    pub fn GetSkinningInfo(&self) -> SkinningInfo {
        let model = unsafe { &mut *self._model.expect("_model") };
        model.SkinningInfo.clone()
    }
    pub fn withSkinningInfo<F: FnOnce(&mut SkinningInfo)>(&self, f: F) {
        let model = unsafe { &mut *self._model.expect("_model") };
        f(&mut model.SkinningInfo);
    }
    pub fn fileVersion(&self) -> FileVersion {
        unsafe { (*self._model.expect("_model")).FileVersion }
    }
    pub fn Write<W: Write>(&mut self, _w: &mut W) { panic!("The method or operation is not implemented."); }
    pub fn ToString(&self) -> String {
        format!("Chunk Type: {}, Ver: {}, Offset: {}, ID: {}, Size: {}", self.ChunkType.0, formatCenter(self.Version), formatCenter(self.Offset), formatCenterI(self.ID), self.Size)
    }
    pub fn GetNextRandom() -> i32 {
        let mut available = false;
        let mut rand = 0;
        while !available {
            rand = nextRandomRaw();
            let mut already = ALREADY.lock().unwrap_or_else(|p| p.into_inner());
            let set = already.get_or_insert_with(HashSet::new);
            if !set.contains(&rand) { set.insert(rand); available = true; }
        }
        rand
    }
    pub fn LogChunk(&self) {
        Log::info("*** CHUNK ***");
        Log::info(&format!("    ChunkType: {}", self.ChunkType.0));
        Log::info(&format!("    ChunkVersion: {}", formatCenter(self.Version)));
        Log::info(&format!("    Offset: {}", formatCenter(self.Offset)));
        Log::info(&format!("    ID: {}", formatCenterI(self.ID)));
        Log::info(&format!("    Size: {}", formatCenter(self.Size)));
        Log::info("*** END CHUNK ***");
    }
}

/// C# `Chunk.New` result. `model.rs` reads `ChunkType` and `ID` as fields.
pub struct Chunk {
    pub ChunkType: ChunkType,
    pub ID: i32,
    pub body: ChunkBody,
}

/// One variant per concrete chunk class.
pub enum ChunkBody {
    ChunkBinaryXmlData_3(ChunkBinaryXmlData_3),
    ChunkBoneAnim_290(ChunkBoneAnim_290),
    ChunkBoneNameList_745(ChunkBoneNameList_745),
    ChunkCompiledBones_800(ChunkCompiledBones_800),
    ChunkCompiledBones_801(ChunkCompiledBones_801),
    ChunkCompiledBones_900(ChunkCompiledBones_900),
    ChunkCompiledExtToIntMap_800(ChunkCompiledExtToIntMap_800),
    ChunkCompiledIntFaces_800(ChunkCompiledIntFaces_800),
    ChunkCompiledIntSkinVertices_800(ChunkCompiledIntSkinVertices_800),
    ChunkCompiledIntSkinVertices_801(ChunkCompiledIntSkinVertices_801),
    ChunkCompiledMorphTargets_800(ChunkCompiledMorphTargets_800),
    ChunkCompiledMorphTargets_801(ChunkCompiledMorphTargets_801),
    ChunkCompiledPhysicalBones_800(ChunkCompiledPhysicalBones_800),
    ChunkCompiledPhysicalProxies_800(ChunkCompiledPhysicalProxies_800),
    ChunkController_826(ChunkController_826),
    ChunkDataStream_800(ChunkDataStream_800),
    ChunkDataStream_80000800(ChunkDataStream_80000800),
    ChunkDataStream_801(ChunkDataStream_801),
    ChunkDataStream_900(ChunkDataStream_900),
    ChunkExportFlags_1(ChunkExportFlags_1),
    ChunkHelper_744(ChunkHelper_744),
    ChunkIvoSkin(ChunkIvoSkin),
    ChunkIvoSkin_900(ChunkIvoSkin_900),
    ChunkMesh_800(ChunkMesh_800),
    ChunkMesh_80000800(ChunkMesh_80000800),
    ChunkMesh_801(ChunkMesh_801),
    ChunkMesh_802(ChunkMesh_802),
    ChunkMesh_900(ChunkMesh_900),
    ChunkMeshPhysicsData_800(ChunkMeshPhysicsData_800),
    ChunkMeshPhysicsData_80000800(ChunkMeshPhysicsData_80000800),
    ChunkMeshSubsets_800(ChunkMeshSubsets_800),
    ChunkMeshSubsets_800000800(ChunkMeshSubsets_800000800),
    ChunkMeshSubsets_900(ChunkMeshSubsets_900),
    ChunkMtlName_744(ChunkMtlName_744),
    ChunkMtlName_800(ChunkMtlName_800),
    ChunkMtlName_80000800(ChunkMtlName_80000800),
    ChunkMtlName_802(ChunkMtlName_802),
    ChunkMtlName_900(ChunkMtlName_900),
    ChunkNode_80000823(Rc<RefCell<ChunkNode_80000823>>),
    ChunkNode_823(Rc<RefCell<ChunkNode_823>>),
    ChunkNode_824(Rc<RefCell<ChunkNode_824>>),
    ChunkNodeShared(Rc<RefCell<ChunkNode>>),
    ChunkSceneProp_744(ChunkSceneProp_744),
    ChunkSourceInfo_0(ChunkSourceInfo_0),
    ChunkTimingFormat_918(ChunkTimingFormat_918),
    ChunkTimingFormat_919(ChunkTimingFormat_919),
    ChunkUnknown(ChunkUnknown),
}

impl Chunk {
    fn wrap(body: ChunkBody) -> Chunk { Chunk { ChunkType: ChunkType::Any, ID: 0, body } }
    pub fn New(chunkType: ChunkType, version: u32) -> Chunk {
        match chunkType {
            ChunkType::SourceInfo => Self::NewSourceInfo(version),
            ChunkType::Timing => Self::NewTiming(version),
            ChunkType::ExportFlags => Self::NewExportFlags(version),
            ChunkType::MtlName => Self::NewMtlName(version),
            ChunkType::DataStream => Self::NewDataStream(version),
            ChunkType::Mesh => Self::NewMesh(version),
            ChunkType::MeshSubsets => Self::NewMeshSubsets(version),
            ChunkType::Node => Self::NewNode(version),
            ChunkType::Helper => Self::NewHelper(version),
            ChunkType::Controller => Self::NewController(version),
            ChunkType::SceneProps => Self::NewSceneProp(version),
            ChunkType::MeshPhysicsData => Self::NewMeshPhysicsData(version),
            ChunkType::BoneAnim => Self::NewBoneAnim(version),
            ChunkType::CompiledBones | ChunkType::CompiledBonesSC | ChunkType::CompiledBonesIvo => Self::NewCompiledBones(version),
            ChunkType::CompiledPhysicalProxies | ChunkType::CompiledPhysicalProxiesSC => Self::NewCompiledPhysicalProxies(version),
            ChunkType::CompiledPhysicalBones | ChunkType::CompiledPhysicalBonesSC => Self::NewCompiledPhysicalBones(version),
            ChunkType::CompiledIntSkinVertices | ChunkType::CompiledIntSkinVerticesSC => Self::NewCompiledIntSkinVertices(version),
            ChunkType::CompiledMorphTargets | ChunkType::CompiledMorphTargetsSC => Self::NewCompiledMorphTargets(version),
            ChunkType::CompiledExt2IntMap | ChunkType::CompiledExt2IntMapSC => Self::NewCompiledExtToIntMap(version),
            ChunkType::CompiledIntFaces | ChunkType::CompiledIntFacesSC => Self::NewCompiledIntFaces(version),
            ChunkType::MtlNameIvo => Self::NewMtlName(version),
            ChunkType::MeshIvo => Self::NewMesh(version),
            ChunkType::IvoSkin => Self::NewIvoSkin(version),
            ChunkType::BinaryXmlDataSC => Self::NewBinaryXmlData(version),
            ChunkType::BoneNameList => Self::NewBoneNameList(version),
            ChunkType::MeshMorphTarget => Self::NewMeshMorphTargets(version),
            ChunkType::Mtl => Self::wrap(ChunkBody::ChunkUnknown(ChunkUnknown::default())),
            _ => Self::wrap(ChunkBody::ChunkUnknown(ChunkUnknown::default())),
        }
    }
    pub fn NewChunkHeader(version: u32) -> ChunkHeader {
        match version {
            0x744 => ChunkHeader { headerKind: 0x744, ..ChunkHeader::default() },
            0x745 => ChunkHeader { headerKind: 0x745, ..ChunkHeader::default() },
            0x746 => ChunkHeader { headerKind: 0x746, ..ChunkHeader::default() },
            0x900 => ChunkHeader { headerKind: 0x900, ..ChunkHeader::default() },
            _ => notSupported(version, "ChunkHeader"),
        }
    }
    fn NewSourceInfo(version: u32) -> Chunk { match version { 0x0 => Self::wrap(ChunkBody::ChunkSourceInfo_0(Default::default())), _ => notSupported(version, "ChunkSourceInfo") } }
    fn NewTiming(version: u32) -> Chunk { match version { 0x918 => Self::wrap(ChunkBody::ChunkTimingFormat_918(Default::default())), 0x919 => Self::wrap(ChunkBody::ChunkTimingFormat_919(Default::default())), _ => notSupported(version, "ChunkTimingFormat") } }
    fn NewExportFlags(version: u32) -> Chunk { match version { 0x1 => Self::wrap(ChunkBody::ChunkExportFlags_1(Default::default())), _ => notSupported(version, "ChunkExportFlags") } }
    fn NewMtlName(version: u32) -> Chunk {
        match version {
            0x744 => Self::wrap(ChunkBody::ChunkMtlName_744(Default::default())),
            0x800 => Self::wrap(ChunkBody::ChunkMtlName_800(Default::default())),
            0x80000800 => Self::wrap(ChunkBody::ChunkMtlName_80000800(Default::default())),
            0x802 => Self::wrap(ChunkBody::ChunkMtlName_802(Default::default())),
            0x900 => Self::wrap(ChunkBody::ChunkMtlName_900(Default::default())),
            _ => notSupported(version, "ChunkMtlName"),
        }
    }
    fn NewDataStream(version: u32) -> Chunk {
        match version {
            0x800 => Self::wrap(ChunkBody::ChunkDataStream_800(Default::default())),
            0x80000800 => Self::wrap(ChunkBody::ChunkDataStream_80000800(Default::default())),
            0x801 => Self::wrap(ChunkBody::ChunkDataStream_801(Default::default())),
            0x900 => panic!("Constructor on type 'ChunkDataStream_900' not found."),
            _ => notSupported(version, "ChunkDataStream"),
        }
    }
    fn NewMesh(version: u32) -> Chunk {
        match version {
            0x800 => Self::wrap(ChunkBody::ChunkMesh_800(Default::default())),
            0x80000800 => Self::wrap(ChunkBody::ChunkMesh_80000800(Default::default())),
            0x801 => Self::wrap(ChunkBody::ChunkMesh_801(Default::default())),
            0x802 => Self::wrap(ChunkBody::ChunkMesh_802(Default::default())),
            0x900 => Self::wrap(ChunkBody::ChunkMesh_900(Default::default())),
            _ => notSupported(version, "ChunkMesh"),
        }
    }
    fn NewMeshSubsets(version: u32) -> Chunk {
        match version {
            0x800 => Self::wrap(ChunkBody::ChunkMeshSubsets_800(Default::default())),
            0x900 => panic!("Constructor on type 'ChunkMeshSubsets_900' not found."),
            _ => notSupported(version, "ChunkMeshSubsets"),
        }
    }
    fn NewNode(version: u32) -> Chunk {
        match version {
            0x80000823 => Self::wrap(ChunkBody::ChunkNode_80000823(Rc::new(RefCell::new(Default::default())))),
            0x823 => Self::wrap(ChunkBody::ChunkNode_823(Rc::new(RefCell::new(Default::default())))),
            0x824 => Self::wrap(ChunkBody::ChunkNode_824(Rc::new(RefCell::new(Default::default())))),
            _ => notSupported(version, "ChunkNode"),
        }
    }
    fn NewHelper(version: u32) -> Chunk { match version { 0x744 => Self::wrap(ChunkBody::ChunkHelper_744(Default::default())), _ => notSupported(version, "ChunkHelper") } }
    fn NewController(version: u32) -> Chunk { match version { 0x826 => Self::wrap(ChunkBody::ChunkController_826(Default::default())), _ => notSupported(version, "ChunkController") } }
    fn NewSceneProp(version: u32) -> Chunk { match version { 0x744 => Self::wrap(ChunkBody::ChunkSceneProp_744(Default::default())), _ => notSupported(version, "ChunkSceneProp") } }
    fn NewMeshPhysicsData(version: u32) -> Chunk {
        match version {
            0x800 => Self::wrap(ChunkBody::ChunkMeshPhysicsData_800(Default::default())),
            0x80000800 => Self::wrap(ChunkBody::ChunkMeshPhysicsData_80000800(Default::default())),
            _ => notSupported(version, "ChunkMeshPhysicsData"),
        }
    }
    fn NewBoneAnim(version: u32) -> Chunk { match version { 0x290 => Self::wrap(ChunkBody::ChunkBoneAnim_290(Default::default())), _ => notSupported(version, "ChunkBoneAnim") } }
    fn NewCompiledBones(version: u32) -> Chunk {
        match version {
            0x800 => Self::wrap(ChunkBody::ChunkCompiledBones_800(Default::default())),
            0x801 => Self::wrap(ChunkBody::ChunkCompiledBones_801(Default::default())),
            0x900 => Self::wrap(ChunkBody::ChunkCompiledBones_900(Default::default())),
            _ => notSupported(version, "ChunkCompiledBones"),
        }
    }
    fn NewCompiledPhysicalProxies(version: u32) -> Chunk { match version { 0x800 => Self::wrap(ChunkBody::ChunkCompiledPhysicalProxies_800(Default::default())), _ => notSupported(version, "ChunkCompiledPhysicalProxies") } }
    fn NewCompiledPhysicalBones(version: u32) -> Chunk { match version { 0x800 => Self::wrap(ChunkBody::ChunkCompiledPhysicalBones_800(Default::default())), _ => notSupported(version, "ChunkCompiledPhysicalBones") } }
    fn NewCompiledIntSkinVertices(version: u32) -> Chunk {
        match version {
            0x800 => Self::wrap(ChunkBody::ChunkCompiledIntSkinVertices_800(Default::default())),
            0x801 => Self::wrap(ChunkBody::ChunkCompiledIntSkinVertices_801(Default::default())),
            _ => notSupported(version, "ChunkCompiledIntSkinVertices"),
        }
    }
    fn NewCompiledMorphTargets(version: u32) -> Chunk {
        match version {
            0x800 => Self::wrap(ChunkBody::ChunkCompiledMorphTargets_800(Default::default())),
            0x801 => Self::wrap(ChunkBody::ChunkCompiledMorphTargets_801(Default::default())),
            _ => notSupported(version, "ChunkCompiledMorphTargets"),
        }
    }
    fn NewCompiledExtToIntMap(version: u32) -> Chunk { match version { 0x800 => Self::wrap(ChunkBody::ChunkCompiledExtToIntMap_800(Default::default())), _ => notSupported(version, "ChunkCompiledExtToIntMap") } }
    fn NewCompiledIntFaces(version: u32) -> Chunk { match version { 0x800 => Self::wrap(ChunkBody::ChunkCompiledIntFaces_800(Default::default())), _ => notSupported(version, "ChunkCompiledIntFaces") } }
    fn NewIvoSkin(version: u32) -> Chunk { match version { 0x900 => Self::wrap(ChunkBody::ChunkIvoSkin_900(Default::default())), _ => notSupported(version, "ChunkIvoSkin") } }
    fn NewBinaryXmlData(version: u32) -> Chunk { match version { 0x3 => Self::wrap(ChunkBody::ChunkBinaryXmlData_3(Default::default())), _ => notSupported(version, "ChunkBinaryXmlData") } }
    fn NewBoneNameList(version: u32) -> Chunk { match version { 0x745 => Self::wrap(ChunkBody::ChunkBoneNameList_745(Default::default())), _ => notSupported(version, "ChunkBoneNameList") } }
    fn NewMeshMorphTargets(version: u32) -> Chunk { notSupported(version, "ChunkMeshMorphTargets") }

    pub fn fromNode(node: Rc<RefCell<ChunkNode>>) -> Chunk {
        let id = node.borrow().Chunk.ID;
        let chunkType = node.borrow().Chunk.ChunkType;
        Chunk { ChunkType: chunkType, ID: id, body: ChunkBody::ChunkNodeShared(node) }
    }

    pub fn base(&self) -> ChunkBase {
        match &self.body {
            ChunkBody::ChunkBinaryXmlData_3(c) => c.ChunkBinaryXmlData.Chunk.clone(),
            ChunkBody::ChunkBoneAnim_290(c) => c.ChunkBoneAnim.Chunk.clone(),
            ChunkBody::ChunkBoneNameList_745(c) => c.ChunkBoneNameList.Chunk.clone(),
            ChunkBody::ChunkCompiledBones_800(c) => c.ChunkCompiledBones.Chunk.clone(),
            ChunkBody::ChunkCompiledBones_801(c) => c.ChunkCompiledBones.Chunk.clone(),
            ChunkBody::ChunkCompiledBones_900(c) => c.ChunkCompiledBones.Chunk.clone(),
            ChunkBody::ChunkCompiledExtToIntMap_800(c) => c.ChunkCompiledExtToIntMap.Chunk.clone(),
            ChunkBody::ChunkCompiledIntFaces_800(c) => c.ChunkCompiledIntFaces.Chunk.clone(),
            ChunkBody::ChunkCompiledIntSkinVertices_800(c) => c.ChunkCompiledIntSkinVertices.Chunk.clone(),
            ChunkBody::ChunkCompiledIntSkinVertices_801(c) => c.ChunkCompiledIntSkinVertices.Chunk.clone(),
            ChunkBody::ChunkCompiledMorphTargets_800(c) => c.ChunkCompiledMorphTargets.Chunk.clone(),
            ChunkBody::ChunkCompiledMorphTargets_801(c) => c.ChunkCompiledMorphTargets.Chunk.clone(),
            ChunkBody::ChunkCompiledPhysicalBones_800(c) => c.ChunkCompiledPhysicalBones.Chunk.clone(),
            ChunkBody::ChunkCompiledPhysicalProxies_800(c) => c.ChunkCompiledPhysicalProxies.Chunk.clone(),
            ChunkBody::ChunkController_826(c) => c.ChunkController.Chunk.clone(),
            ChunkBody::ChunkDataStream_800(c) => c.ChunkDataStream.Chunk.clone(),
            ChunkBody::ChunkDataStream_80000800(c) => c.ChunkDataStream.Chunk.clone(),
            ChunkBody::ChunkDataStream_801(c) => c.ChunkDataStream.Chunk.clone(),
            ChunkBody::ChunkDataStream_900(c) => c.ChunkDataStream.Chunk.clone(),
            ChunkBody::ChunkExportFlags_1(c) => c.ChunkExportFlags.Chunk.clone(),
            ChunkBody::ChunkHelper_744(c) => c.ChunkHelper.Chunk.clone(),
            ChunkBody::ChunkIvoSkin(c) => c.Chunk.clone(),
            ChunkBody::ChunkIvoSkin_900(c) => c.ChunkIvoSkin.Chunk.clone(),
            ChunkBody::ChunkMesh_800(c) => c.ChunkMesh.Chunk.clone(),
            ChunkBody::ChunkMesh_80000800(c) => c.ChunkMesh.Chunk.clone(),
            ChunkBody::ChunkMesh_801(c) => c.ChunkMesh.Chunk.clone(),
            ChunkBody::ChunkMesh_802(c) => c.ChunkMesh.Chunk.clone(),
            ChunkBody::ChunkMesh_900(c) => c.ChunkMesh.Chunk.clone(),
            ChunkBody::ChunkMeshPhysicsData_800(c) => c.ChunkMeshPhysicsData.Chunk.clone(),
            ChunkBody::ChunkMeshPhysicsData_80000800(c) => c.ChunkMeshPhysicsData.Chunk.clone(),
            ChunkBody::ChunkMeshSubsets_800(c) => c.ChunkMeshSubsets.Chunk.clone(),
            ChunkBody::ChunkMeshSubsets_800000800(c) => c.ChunkMeshSubsets.Chunk.clone(),
            ChunkBody::ChunkMeshSubsets_900(c) => c.ChunkMeshSubsets.Chunk.clone(),
            ChunkBody::ChunkMtlName_744(c) => c.ChunkMtlName.Chunk.clone(),
            ChunkBody::ChunkMtlName_800(c) => c.ChunkMtlName.Chunk.clone(),
            ChunkBody::ChunkMtlName_80000800(c) => c.ChunkMtlName.Chunk.clone(),
            ChunkBody::ChunkMtlName_802(c) => c.ChunkMtlName.Chunk.clone(),
            ChunkBody::ChunkMtlName_900(c) => c.ChunkMtlName.Chunk.clone(),
            ChunkBody::ChunkNode_80000823(c) => c.borrow().ChunkNode.Chunk.clone(),
            ChunkBody::ChunkNode_823(c) => c.borrow().ChunkNode.Chunk.clone(),
            ChunkBody::ChunkNode_824(c) => c.borrow().ChunkNode.Chunk.clone(),
            ChunkBody::ChunkNodeShared(c) => c.borrow().Chunk.clone(),
            ChunkBody::ChunkSceneProp_744(c) => c.ChunkSceneProp.Chunk.clone(),
            ChunkBody::ChunkSourceInfo_0(c) => c.ChunkSourceInfo.Chunk.clone(),
            ChunkBody::ChunkTimingFormat_918(c) => c.ChunkTimingFormat.Chunk.clone(),
            ChunkBody::ChunkTimingFormat_919(c) => c.ChunkTimingFormat.Chunk.clone(),
            ChunkBody::ChunkUnknown(c) => c.Chunk.clone(),
        }
    }

    pub fn Load(&mut self, model: &mut Model, header: &ChunkHeader) {
        match &mut self.body {
            ChunkBody::ChunkBinaryXmlData_3(c) => c.ChunkBinaryXmlData.Chunk.Load(model, header),
            ChunkBody::ChunkBoneAnim_290(c) => c.ChunkBoneAnim.Chunk.Load(model, header),
            ChunkBody::ChunkBoneNameList_745(c) => c.ChunkBoneNameList.Chunk.Load(model, header),
            ChunkBody::ChunkCompiledBones_800(c) => c.ChunkCompiledBones.Chunk.Load(model, header),
            ChunkBody::ChunkCompiledBones_801(c) => c.ChunkCompiledBones.Chunk.Load(model, header),
            ChunkBody::ChunkCompiledBones_900(c) => c.ChunkCompiledBones.Chunk.Load(model, header),
            ChunkBody::ChunkCompiledExtToIntMap_800(c) => c.ChunkCompiledExtToIntMap.Chunk.Load(model, header),
            ChunkBody::ChunkCompiledIntFaces_800(c) => c.ChunkCompiledIntFaces.Chunk.Load(model, header),
            ChunkBody::ChunkCompiledIntSkinVertices_800(c) => c.ChunkCompiledIntSkinVertices.Chunk.Load(model, header),
            ChunkBody::ChunkCompiledIntSkinVertices_801(c) => c.ChunkCompiledIntSkinVertices.Chunk.Load(model, header),
            ChunkBody::ChunkCompiledMorphTargets_800(c) => c.ChunkCompiledMorphTargets.Chunk.Load(model, header),
            ChunkBody::ChunkCompiledMorphTargets_801(c) => c.ChunkCompiledMorphTargets.Chunk.Load(model, header),
            ChunkBody::ChunkCompiledPhysicalBones_800(c) => c.ChunkCompiledPhysicalBones.Chunk.Load(model, header),
            ChunkBody::ChunkCompiledPhysicalProxies_800(c) => c.ChunkCompiledPhysicalProxies.Chunk.Load(model, header),
            ChunkBody::ChunkController_826(c) => c.ChunkController.Chunk.Load(model, header),
            ChunkBody::ChunkDataStream_800(c) => c.ChunkDataStream.Chunk.Load(model, header),
            ChunkBody::ChunkDataStream_80000800(c) => c.ChunkDataStream.Chunk.Load(model, header),
            ChunkBody::ChunkDataStream_801(c) => c.ChunkDataStream.Chunk.Load(model, header),
            ChunkBody::ChunkDataStream_900(c) => c.ChunkDataStream.Chunk.Load(model, header),
            ChunkBody::ChunkExportFlags_1(c) => c.ChunkExportFlags.Chunk.Load(model, header),
            ChunkBody::ChunkHelper_744(c) => c.ChunkHelper.Chunk.Load(model, header),
            ChunkBody::ChunkIvoSkin(c) => c.Chunk.Load(model, header),
            ChunkBody::ChunkIvoSkin_900(c) => c.ChunkIvoSkin.Chunk.Load(model, header),
            ChunkBody::ChunkMesh_800(c) => c.ChunkMesh.Chunk.Load(model, header),
            ChunkBody::ChunkMesh_80000800(c) => c.ChunkMesh.Chunk.Load(model, header),
            ChunkBody::ChunkMesh_801(c) => c.ChunkMesh.Chunk.Load(model, header),
            ChunkBody::ChunkMesh_802(c) => c.ChunkMesh.Chunk.Load(model, header),
            ChunkBody::ChunkMesh_900(c) => c.ChunkMesh.Chunk.Load(model, header),
            ChunkBody::ChunkMeshPhysicsData_800(c) => c.ChunkMeshPhysicsData.Chunk.Load(model, header),
            ChunkBody::ChunkMeshPhysicsData_80000800(c) => c.ChunkMeshPhysicsData.Chunk.Load(model, header),
            ChunkBody::ChunkMeshSubsets_800(c) => c.ChunkMeshSubsets.Chunk.Load(model, header),
            ChunkBody::ChunkMeshSubsets_800000800(c) => c.ChunkMeshSubsets.Chunk.Load(model, header),
            ChunkBody::ChunkMeshSubsets_900(c) => c.ChunkMeshSubsets.Chunk.Load(model, header),
            ChunkBody::ChunkMtlName_744(c) => c.ChunkMtlName.Chunk.Load(model, header),
            ChunkBody::ChunkMtlName_800(c) => c.ChunkMtlName.Chunk.Load(model, header),
            ChunkBody::ChunkMtlName_80000800(c) => c.ChunkMtlName.Chunk.Load(model, header),
            ChunkBody::ChunkMtlName_802(c) => c.ChunkMtlName.Chunk.Load(model, header),
            ChunkBody::ChunkMtlName_900(c) => c.ChunkMtlName.Chunk.Load(model, header),
            ChunkBody::ChunkNode_80000823(c) => { let mut n = c.borrow_mut(); n.ChunkNode.Chunk.Load(model, header); n.ChunkNode._model = Some(model as *mut Model); let node = n.ChunkNode.clone(); *n.shared.borrow_mut() = node; }
            ChunkBody::ChunkNode_823(c) => { let mut n = c.borrow_mut(); n.ChunkNode.Chunk.Load(model, header); n.ChunkNode._model = Some(model as *mut Model); let node = n.ChunkNode.clone(); *n.shared.borrow_mut() = node; }
            ChunkBody::ChunkNode_824(c) => { let mut n = c.borrow_mut(); n.ChunkNode.Chunk.Load(model, header); n.ChunkNode._model = Some(model as *mut Model); let node = n.ChunkNode.clone(); *n.shared.borrow_mut() = node; }
            ChunkBody::ChunkNodeShared(c) => { let mut n = c.borrow_mut(); n.Chunk.Load(model, header); n._model = Some(model as *mut Model); }
            ChunkBody::ChunkSceneProp_744(c) => c.ChunkSceneProp.Chunk.Load(model, header),
            ChunkBody::ChunkSourceInfo_0(c) => c.ChunkSourceInfo.Chunk.Load(model, header),
            ChunkBody::ChunkTimingFormat_918(c) => c.ChunkTimingFormat.Chunk.Load(model, header),
            ChunkBody::ChunkTimingFormat_919(c) => c.ChunkTimingFormat.Chunk.Load(model, header),
            ChunkBody::ChunkUnknown(c) => c.Chunk.Load(model, header),
        }
        self.syncType();
    }
    fn syncType(&mut self) {
        let base = self.base();
        self.ChunkType = base.ChunkType;
        self.ID = base.ID;
    }
    pub fn Read(&mut self, r: &mut Stream) {
        match &mut self.body {
            ChunkBody::ChunkBinaryXmlData_3(c) => c.Read(r),
            ChunkBody::ChunkBoneAnim_290(c) => c.Read(r),
            ChunkBody::ChunkBoneNameList_745(c) => c.Read(r),
            ChunkBody::ChunkCompiledBones_800(c) => c.Read(r),
            ChunkBody::ChunkCompiledBones_801(c) => c.Read(r),
            ChunkBody::ChunkCompiledBones_900(c) => c.Read(r),
            ChunkBody::ChunkCompiledExtToIntMap_800(c) => c.Read(r),
            ChunkBody::ChunkCompiledIntFaces_800(c) => c.Read(r),
            ChunkBody::ChunkCompiledIntSkinVertices_800(c) => c.Read(r),
            ChunkBody::ChunkCompiledIntSkinVertices_801(c) => c.Read(r),
            ChunkBody::ChunkCompiledMorphTargets_800(c) => c.Read(r),
            ChunkBody::ChunkCompiledMorphTargets_801(c) => c.Read(r),
            ChunkBody::ChunkCompiledPhysicalBones_800(c) => c.Read(r),
            ChunkBody::ChunkCompiledPhysicalProxies_800(c) => c.Read(r),
            ChunkBody::ChunkController_826(c) => c.Read(r),
            ChunkBody::ChunkDataStream_800(c) => c.Read(r),
            ChunkBody::ChunkDataStream_80000800(c) => c.Read(r),
            ChunkBody::ChunkDataStream_801(c) => c.Read(r),
            ChunkBody::ChunkDataStream_900(c) => c.Read(r),
            ChunkBody::ChunkExportFlags_1(c) => c.Read(r),
            ChunkBody::ChunkHelper_744(c) => c.Read(r),
            ChunkBody::ChunkIvoSkin(c) => c.Read(r),
            ChunkBody::ChunkIvoSkin_900(c) => c.Read(r),
            ChunkBody::ChunkMesh_800(c) => c.Read(r),
            ChunkBody::ChunkMesh_80000800(c) => c.Read(r),
            ChunkBody::ChunkMesh_801(c) => c.Read(r),
            ChunkBody::ChunkMesh_802(c) => c.Read(r),
            ChunkBody::ChunkMesh_900(c) => c.Read(r),
            ChunkBody::ChunkMeshPhysicsData_800(c) => c.Read(r),
            ChunkBody::ChunkMeshPhysicsData_80000800(c) => c.Read(r),
            ChunkBody::ChunkMeshSubsets_800(c) => c.Read(r),
            ChunkBody::ChunkMeshSubsets_800000800(c) => c.Read(r),
            ChunkBody::ChunkMeshSubsets_900(c) => c.Read(r),
            ChunkBody::ChunkMtlName_744(c) => c.Read(r),
            ChunkBody::ChunkMtlName_800(c) => c.Read(r),
            ChunkBody::ChunkMtlName_80000800(c) => c.Read(r),
            ChunkBody::ChunkMtlName_802(c) => c.Read(r),
            ChunkBody::ChunkMtlName_900(c) => c.Read(r),
            ChunkBody::ChunkNode_80000823(c) => { c.borrow_mut().Read(r); let node = c.borrow().ChunkNode.clone(); *c.borrow().shared.borrow_mut() = node; }
            ChunkBody::ChunkNode_823(c) => { c.borrow_mut().Read(r); let node = c.borrow().ChunkNode.clone(); *c.borrow().shared.borrow_mut() = node; }
            ChunkBody::ChunkNode_824(c) => { c.borrow_mut().Read(r); let node = c.borrow().ChunkNode.clone(); *c.borrow().shared.borrow_mut() = node; }
            ChunkBody::ChunkNodeShared(c) => c.borrow_mut().Chunk.Read(r),
            ChunkBody::ChunkSceneProp_744(c) => c.Read(r),
            ChunkBody::ChunkSourceInfo_0(c) => c.Read(r),
            ChunkBody::ChunkTimingFormat_918(c) => c.Read(r),
            ChunkBody::ChunkTimingFormat_919(c) => c.Read(r),
            ChunkBody::ChunkUnknown(c) => c.Chunk.Read(r),
        }
        self.syncType();
    }
    pub fn SkipBytesRemaining<R: Read + Seek>(&mut self, r: &mut R) {
        match &mut self.body {
            ChunkBody::ChunkBinaryXmlData_3(c) => c.ChunkBinaryXmlData.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkBoneAnim_290(c) => c.ChunkBoneAnim.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkBoneNameList_745(c) => c.ChunkBoneNameList.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkCompiledBones_800(c) => c.ChunkCompiledBones.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkCompiledBones_801(c) => c.ChunkCompiledBones.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkCompiledBones_900(c) => c.ChunkCompiledBones.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkCompiledExtToIntMap_800(c) => c.ChunkCompiledExtToIntMap.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkCompiledIntFaces_800(c) => c.ChunkCompiledIntFaces.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkCompiledIntSkinVertices_800(c) => c.ChunkCompiledIntSkinVertices.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkCompiledIntSkinVertices_801(c) => c.ChunkCompiledIntSkinVertices.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkCompiledMorphTargets_800(c) => c.ChunkCompiledMorphTargets.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkCompiledMorphTargets_801(c) => c.ChunkCompiledMorphTargets.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkCompiledPhysicalBones_800(c) => c.ChunkCompiledPhysicalBones.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkCompiledPhysicalProxies_800(c) => c.ChunkCompiledPhysicalProxies.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkController_826(c) => c.ChunkController.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkDataStream_800(c) => c.ChunkDataStream.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkDataStream_80000800(c) => c.ChunkDataStream.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkDataStream_801(c) => c.ChunkDataStream.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkDataStream_900(c) => c.ChunkDataStream.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkExportFlags_1(c) => c.ChunkExportFlags.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkHelper_744(c) => c.ChunkHelper.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkIvoSkin(c) => c.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkIvoSkin_900(c) => c.ChunkIvoSkin.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMesh_800(c) => c.ChunkMesh.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMesh_80000800(c) => c.ChunkMesh.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMesh_801(c) => c.ChunkMesh.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMesh_802(c) => c.ChunkMesh.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMesh_900(c) => c.ChunkMesh.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMeshPhysicsData_800(c) => c.ChunkMeshPhysicsData.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMeshPhysicsData_80000800(c) => c.ChunkMeshPhysicsData.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMeshSubsets_800(c) => c.ChunkMeshSubsets.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMeshSubsets_800000800(c) => c.ChunkMeshSubsets.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMeshSubsets_900(c) => c.ChunkMeshSubsets.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMtlName_744(c) => c.ChunkMtlName.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMtlName_800(c) => c.ChunkMtlName.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMtlName_80000800(c) => c.ChunkMtlName.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMtlName_802(c) => c.ChunkMtlName.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkMtlName_900(c) => c.ChunkMtlName.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkNode_80000823(c) => c.borrow_mut().ChunkNode.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkNode_823(c) => c.borrow_mut().ChunkNode.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkNode_824(c) => c.borrow_mut().ChunkNode.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkNodeShared(c) => c.borrow_mut().Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkSceneProp_744(c) => c.ChunkSceneProp.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkSourceInfo_0(c) => c.ChunkSourceInfo.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkTimingFormat_918(c) => c.ChunkTimingFormat.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkTimingFormat_919(c) => c.ChunkTimingFormat.Chunk.SkipBytesRemaining(r),
            ChunkBody::ChunkUnknown(c) => c.Chunk.SkipBytesRemaining(r),
        }
    }
    pub fn asChunkNode(&self) -> Option<Rc<RefCell<ChunkNode>>> {
        match &self.body {
            ChunkBody::ChunkNode_80000823(c) => Some(c.borrow().shared.clone()),
            ChunkBody::ChunkNode_823(c) => Some(c.borrow().shared.clone()),
            ChunkBody::ChunkNode_824(c) => Some(c.borrow().shared.clone()),
            ChunkBody::ChunkNodeShared(c) => Some(c.clone()),
            _ => None,
        }
    }
    pub fn asChunkCompiledBones(&self) -> Option<ChunkCompiledBones> {
        match &self.body {
            ChunkBody::ChunkCompiledBones_800(c) => Some(c.ChunkCompiledBones.clone()),
            ChunkBody::ChunkCompiledBones_801(c) => Some(c.ChunkCompiledBones.clone()),
            ChunkBody::ChunkCompiledBones_900(c) => Some(c.ChunkCompiledBones.clone()),
            _ => None,
        }
    }
}

#[derive(Clone, Default)]
pub struct ChunkBinaryXmlData { pub Chunk: ChunkBase }
#[derive(Default)]
pub struct ChunkBinaryXmlData_3 { pub ChunkBinaryXmlData: ChunkBinaryXmlData, pub Data: Option<Binary_CryXml> }
impl ChunkBinaryXmlData_3 {
    pub fn Read(&mut self, r: &mut Stream) {
        self.ChunkBinaryXmlData.Chunk.Read(r);
        //var bytesToRead = (int)(Size - Math.Max(r.BaseStream.Position - Offset, 0));
        //var buffer = r.ReadBytes(bytesToRead);
        //using var memoryStream = new MemoryStream(buffer);
        //Data = new CryXmlFile(memoryStream);
        self.Data = Some(Binary_CryXml::new(r, true).unwrap());
    }
}

#[derive(Clone, Default)]
pub struct ChunkBoneAnim { pub Chunk: ChunkBase, pub NumBones: i32 }
impl ChunkBoneAnim {
    pub fn LogChunk(&self) {
        Log::info("*** START MorphTargets Chunk ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    Number of Targets:   {}", formatCenterI(self.NumBones)));
    }
}
#[derive(Clone, Default)]
pub struct ChunkBoneAnim_290 { pub ChunkBoneAnim: ChunkBoneAnim }
impl ChunkBoneAnim_290 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) { self.ChunkBoneAnim.Chunk.Read(r); }
}

#[derive(Clone, Default)]
pub struct ChunkBoneNameList { pub Chunk: ChunkBase, pub NumEntities: i32, pub BoneNames: Option<Vec<String>> }
impl ChunkBoneNameList {
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}, Number of Targets: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID), self.NumEntities) }
    pub fn LogChunk(&self) {
        Log::info("*** START MorphTargets Chunk ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    Number of Targets:   {}", formatCenterI(self.NumEntities)));
        for name in self.BoneNames.as_ref().expect("BoneNames") { Log::info(&format!("    Bone Name:       {name}")); }
    }
}
#[derive(Clone, Default)]
pub struct ChunkBoneNameList_745 { pub ChunkBoneNameList: ChunkBoneNameList }
impl ChunkBoneNameList_745 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkBoneNameList.Chunk.Read(r);
        self.ChunkBoneNameList.BoneNames = Some(readVW(r).split(' ').map(|s| s.to_string()).collect());
    }
}

#[derive(Clone, Default)]
pub struct ChunkCompiledBones {
    pub Chunk: ChunkBase,
    pub RootBoneName: Option<String>,
    pub RootBone: Option<CompiledBone>,
    pub NumBones: i32,
    pub BoneList: Vec<CompiledBone>,
}
impl ChunkCompiledBones {
    pub fn GetAllChildBones(&self, bone: &CompiledBone) -> Option<Vec<CompiledBone>> {
        if bone.numChildren > 0 { Some(self.BoneList.iter().filter(|a| bone.childIDs.contains(&a.ControllerID)).cloned().collect()) } else { None }
    }
    pub fn GetBoneNames(&self) -> Vec<String> { self.BoneList.iter().map(|a| a.boneName.clone().unwrap_or_default()).collect() }
    pub fn AddChildIDToParent(&mut self, parentID: u32, controllerID: u32) {
        if parentID != 0 {
            if let Some(parent) = self.BoneList.iter_mut().find(|a| a.ControllerID == parentID) { parent.childIDs.push(controllerID); }
        }
    }
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID)) }
    pub fn LogChunk(&self) {
        Log::info("*** START CompiledBone Chunk ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
    }
    fn LogMatrices(&self, _localRotation: Matrix3x3) {
        // C# calls Inverse, Conjugate, ConjugateTranspose, and LogMatrix3x3.
        // Those extensions are not on the Rust Matrix3x3 stand-in.
    }
    fn linkParents800(&mut self) {
        // C# looks up the parent in BoneList before Add, so the current bone is not in the list yet.
        let links: Vec<(u32, u32)> = self.BoneList.iter().map(|b| (b.parentID, b.ControllerID)).collect();
        for (parentID, controllerID) in links { self.AddChildIDToParent(parentID, controllerID); }
        let bones = self.BoneList.clone();
        self.Chunk.withSkinningInfo(|skin| { skin.HasSkinningInfo = true; skin.CompiledBones = Some(bones); });
    }
}

#[derive(Clone, Default)]
pub struct ChunkCompiledBones_800 { pub ChunkCompiledBones: ChunkCompiledBones }
impl ChunkCompiledBones_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkCompiledBones.Chunk.Read(r);
        self.ChunkCompiledBones.Chunk.SkipBytes(r, 32);
        self.ChunkCompiledBones.NumBones = ((self.ChunkCompiledBones.Chunk.Size - 32) / 584) as i32;
        for i in 0..self.ChunkCompiledBones.NumBones {
            let mut bone = CompiledBone::default();
            bone.ReadCompiledBone_800(r);
            if self.ChunkCompiledBones.RootBone.is_none() { self.ChunkCompiledBones.RootBone = Some(bone.clone()); }
            if bone.offsetParent != 0 {
                let parent = self.ChunkCompiledBones.BoneList[(i + bone.offsetParent) as usize].clone();
                bone.ParentBone = Some(Rc::new(parent));
            }
            bone.parentID = bone.ParentBone.as_ref().map(|p| p.ControllerID).unwrap_or(0);
            self.ChunkCompiledBones.BoneList.push(bone);
        }
        self.ChunkCompiledBones.linkParents800();
    }
}
#[derive(Clone, Default)]
pub struct ChunkCompiledBones_801 { pub ChunkCompiledBones: ChunkCompiledBones }
impl ChunkCompiledBones_801 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkCompiledBones.Chunk.Read(r);
        self.ChunkCompiledBones.Chunk.SkipBytes(r, 32);
        self.ChunkCompiledBones.NumBones = ((self.ChunkCompiledBones.Chunk.Size as i32 - 48) / 324) as i32;
        for i in 0..self.ChunkCompiledBones.NumBones {
            let mut bone = CompiledBone::default();
            bone.ReadCompiledBone_801(r);
            if self.ChunkCompiledBones.RootBone.is_none() { self.ChunkCompiledBones.RootBone = Some(bone.clone()); }
            if bone.offsetParent != 0 {
                let parent = self.ChunkCompiledBones.BoneList[(i + bone.offsetParent) as usize].clone();
                bone.ParentBone = Some(Rc::new(parent));
            }
            bone.parentID = bone.ParentBone.as_ref().map(|p| p.ControllerID).unwrap_or(0);
            self.ChunkCompiledBones.BoneList.push(bone);
        }
        self.ChunkCompiledBones.linkParents800();
    }
}
#[derive(Clone, Default)]
pub struct ChunkCompiledBones_900 { pub ChunkCompiledBones: ChunkCompiledBones }
impl ChunkCompiledBones_900 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkCompiledBones.Chunk.Read(r);
        self.ChunkCompiledBones.NumBones = r.readInt32().unwrap();
        for _ in 0..self.ChunkCompiledBones.NumBones {
            let mut bone = CompiledBone::default();
            bone.ReadCompiledBone_900(r);
            if self.ChunkCompiledBones.RootBone.is_none() { self.ChunkCompiledBones.RootBone = Some(bone.clone()); }
            self.ChunkCompiledBones.BoneList.push(bone);
        }
        let boneNames = r.readCStringArray(self.ChunkCompiledBones.NumBones).unwrap();
        for i in 0..self.ChunkCompiledBones.NumBones as usize {
            self.ChunkCompiledBones.BoneList[i].boneName = Some(boneNames[i].clone());
            self.SetParentBone(i);
            let parentID = self.ChunkCompiledBones.BoneList[i].parentID;
            let controllerID = self.ChunkCompiledBones.BoneList[i].ControllerID;
            self.ChunkCompiledBones.AddChildIDToParent(parentID, controllerID);
        }
        let bones = self.ChunkCompiledBones.BoneList.clone();
        self.ChunkCompiledBones.Chunk.withSkinningInfo(|skin| {
            skin.CompiledBones = Some(Vec::new());
            skin.HasSkinningInfo = true;
            skin.CompiledBones = Some(bones);
        });
    }
    fn SetParentBone(&mut self, i: usize) {
        let offsetParent = self.ChunkCompiledBones.BoneList[i].offsetParent;
        if offsetParent != -1 {
            let parent = self.ChunkCompiledBones.BoneList[offsetParent as usize].clone();
            self.ChunkCompiledBones.BoneList[i].parentID = parent.ControllerID;
            self.ChunkCompiledBones.BoneList[i].ParentBone = Some(Rc::new(parent));
        }
    }
}

#[derive(Clone, Default)]
pub struct ChunkCompiledExtToIntMap { pub Chunk: ChunkBase, pub Reserved: i32, pub NumExtVertices: i32, pub Source: Option<Vec<u16>> }
impl ChunkCompiledExtToIntMap {
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID)) }
    pub fn LogChunk(&self) {
        Log::info("*** START MorphTargets Chunk ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
    }
}
#[derive(Clone, Default)]
pub struct ChunkCompiledExtToIntMap_800 { pub ChunkCompiledExtToIntMap: ChunkCompiledExtToIntMap }
impl ChunkCompiledExtToIntMap_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkCompiledExtToIntMap.Chunk.Read(r);
        self.ChunkCompiledExtToIntMap.NumExtVertices = (self.ChunkCompiledExtToIntMap.Chunk.DataSize / 2) as i32;
        let source = readU16Array(r, self.ChunkCompiledExtToIntMap.NumExtVertices);
        self.ChunkCompiledExtToIntMap.Source = Some(source.clone());
        self.ChunkCompiledExtToIntMap.Chunk.withSkinningInfo(|skin| { skin.Ext2IntMap = Some(source); skin.HasIntToExtMapping = true; });
    }
}

#[derive(Clone, Default)]
pub struct ChunkCompiledIntFaces { pub Chunk: ChunkBase, pub Reserved: i32, pub NumIntFaces: i32, pub Faces: Option<Vec<TFace>> }
impl ChunkCompiledIntFaces {
    pub fn LogChunk(&self) {
        Log::info("*** START MorphTargets Chunk ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
    }
}
#[derive(Clone, Default)]
pub struct ChunkCompiledIntFaces_800 { pub ChunkCompiledIntFaces: ChunkCompiledIntFaces }
impl ChunkCompiledIntFaces_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkCompiledIntFaces.Chunk.Read(r);
        self.ChunkCompiledIntFaces.NumIntFaces = (self.ChunkCompiledIntFaces.Chunk.DataSize / 6) as i32;
        let faces = readTFaceArray(r, self.ChunkCompiledIntFaces.NumIntFaces);
        self.ChunkCompiledIntFaces.Faces = Some(faces.clone());
        self.ChunkCompiledIntFaces.Chunk.withSkinningInfo(|skin| skin.IntFaces = Some(faces));
    }
}

#[derive(Clone, Default)]
pub struct ChunkCompiledIntSkinVertices { pub Chunk: ChunkBase, pub Reserved: i32, pub NumIntVertices: i32, pub IntSkinVertices: Option<Vec<IntSkinVertex>> }
impl ChunkCompiledIntSkinVertices {
    pub fn LogChunk(&self) {
        Log::info("*** START MorphTargets Chunk ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
    }
}
#[derive(Clone, Default)]
pub struct ChunkCompiledIntSkinVertices_800 { pub ChunkCompiledIntSkinVertices: ChunkCompiledIntSkinVertices }
impl ChunkCompiledIntSkinVertices_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkCompiledIntSkinVertices.Chunk.Read(r);
        self.ChunkCompiledIntSkinVertices.Chunk.SkipBytes(r, 32);
        self.ChunkCompiledIntSkinVertices.NumIntVertices = ((self.ChunkCompiledIntSkinVertices.Chunk.Size - 32) / 64) as i32;
        let mut verts = vec![IntSkinVertex::default(); self.ChunkCompiledIntSkinVertices.NumIntVertices.max(0) as usize];
        for i in 0..verts.len() {
            verts[i].Obsolete0 = fromFloat3(r.readVector3().unwrap());
            verts[i].Position = fromFloat3(r.readVector3().unwrap());
            verts[i].Obsolete2 = fromFloat3(r.readVector3().unwrap());
            verts[i].BoneIDs = Some(readU16Array(r, 4));
            verts[i].Weights = Some(readF32Array(r, 4));
            verts[i].Color = colorFromValue(r.readInt32().unwrap());
        }
        self.ChunkCompiledIntSkinVertices.IntSkinVertices = Some(verts.clone());
        self.ChunkCompiledIntSkinVertices.Chunk.withSkinningInfo(|skin| skin.IntVertices = Some(verts));
    }
}
#[derive(Clone, Default)]
pub struct ChunkCompiledIntSkinVertices_801 { pub ChunkCompiledIntSkinVertices: ChunkCompiledIntSkinVertices }
impl ChunkCompiledIntSkinVertices_801 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkCompiledIntSkinVertices.Chunk.Read(r);
        self.ChunkCompiledIntSkinVertices.Chunk.SkipBytes(r, 32);
        self.ChunkCompiledIntSkinVertices.NumIntVertices = ((self.ChunkCompiledIntSkinVertices.Chunk.Size - 32) / 40) as i32;
        let mut verts = vec![IntSkinVertex::default(); self.ChunkCompiledIntSkinVertices.NumIntVertices.max(0) as usize];
        for i in 0..verts.len() {
            verts[i].Position = fromFloat3(r.readVector3().unwrap());
            verts[i].BoneIDs = Some(readU16Array(r, 4));
            verts[i].Weights = Some(readF32Array(r, 4));
            verts[i].Color = colorFromValue(r.readInt32().unwrap());
        }
        self.ChunkCompiledIntSkinVertices.IntSkinVertices = Some(verts.clone());
        self.ChunkCompiledIntSkinVertices.Chunk.withSkinningInfo(|skin| skin.IntVertices = Some(verts));
    }
}

#[derive(Clone, Default)]
pub struct ChunkCompiledMorphTargets { pub Chunk: ChunkBase, pub NumberOfMorphTargets: i32, pub MorphTargetVertices: Option<Vec<MeshMorphTargetVertex>> }
impl ChunkCompiledMorphTargets {
    pub fn LogChunk(&self) {
        Log::info("*** START MorphTargets Chunk ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    Number of Targets:   {}", formatCenterI(self.NumberOfMorphTargets)));
    }
}
#[derive(Clone, Default)]
pub struct ChunkCompiledMorphTargets_800 { pub ChunkCompiledMorphTargets: ChunkCompiledMorphTargets }
impl ChunkCompiledMorphTargets_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkCompiledMorphTargets.Chunk.Read(r);
        self.ChunkCompiledMorphTargets.NumberOfMorphTargets = r.readUInt32().unwrap() as i32;
        self.ChunkCompiledMorphTargets.MorphTargetVertices = Some(readMorphArray(r, self.ChunkCompiledMorphTargets.NumberOfMorphTargets));
        let _skin = self.ChunkCompiledMorphTargets.Chunk.GetSkinningInfo();
    }
}
#[derive(Clone, Default)]
pub struct ChunkCompiledMorphTargets_801 { pub ChunkCompiledMorphTargets: ChunkCompiledMorphTargets }
impl ChunkCompiledMorphTargets_801 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkCompiledMorphTargets.Chunk.Read(r);
        let _skin = self.ChunkCompiledMorphTargets.Chunk.GetSkinningInfo();
    }
}

#[derive(Clone, Default)]
pub struct ChunkCompiledPhysicalBones {
    pub Chunk: ChunkBase,
    pub Reserved: Option<Vec<char>>,
    pub RootPhysicalBone: Option<CompiledPhysicalBone>,
    pub NumBones: i32,
    pub PhysicalBoneDictionary: HashMap<u32, CompiledPhysicalBone>,
    pub PhysicalBoneList: Vec<CompiledPhysicalBone>,
}
impl ChunkCompiledPhysicalBones {
    pub fn AddChildIDToParent(&mut self, parentID: u32, controllerID: u32) {
        if parentID != 0 {
            if let Some(parent) = self.PhysicalBoneList.iter_mut().find(|a| a.ControllerID == parentID) { parent.childIDs.push(controllerID); }
        }
    }
    pub fn GetAllChildBones(&self, bone: &CompiledPhysicalBone) -> Option<Vec<CompiledPhysicalBone>> {
        if bone.NumChildren > 0 { Some(self.PhysicalBoneList.iter().filter(|a| bone.childIDs.contains(&a.ControllerID)).cloned().collect()) } else { None }
    }
    pub fn GetTransformFromParts(&self, localTranslation: Vector3, localRotation: Matrix3x3) -> Matrix4x4 {
        Matrix4x4 {
            M14: localTranslation.X, M24: localTranslation.Y, M34: localTranslation.Z,
            M11: localRotation.M11, M12: localRotation.M12, M13: localRotation.M13,
            M21: localRotation.M21, M22: localRotation.M22, M23: localRotation.M23,
            M31: localRotation.M31, M32: localRotation.M32, M33: localRotation.M33,
            M41: 0.0, M42: 0.0, M43: 0.0, M44: 1.0,
            ..Default::default()
        }
    }
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID)) }
    pub fn LogChunk(&self) {
        Log::info("*** START CompiledBone Chunk ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
    }
}
#[derive(Clone, Default)]
pub struct ChunkCompiledPhysicalBones_800 { pub ChunkCompiledPhysicalBones: ChunkCompiledPhysicalBones }
impl ChunkCompiledPhysicalBones_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkCompiledPhysicalBones.Chunk.Read(r);
        self.ChunkCompiledPhysicalBones.Chunk.SkipBytes(r, 32);
        self.ChunkCompiledPhysicalBones.NumBones = ((self.ChunkCompiledPhysicalBones.Chunk.Size - 32) / 152) as i32;
        for i in 0..self.ChunkCompiledPhysicalBones.NumBones as u32 {
            let mut bone = CompiledPhysicalBone::default();
            bone.readCompiledPhysicalBone(r);
            if self.ChunkCompiledPhysicalBones.RootPhysicalBone.is_some() { self.ChunkCompiledPhysicalBones.RootPhysicalBone = Some(bone.clone()); }
            self.ChunkCompiledPhysicalBones.PhysicalBoneList.push(bone.clone());
            self.ChunkCompiledPhysicalBones.PhysicalBoneDictionary.insert(i, bone);
        }
        let links: Vec<(u32, u32)> = self.ChunkCompiledPhysicalBones.PhysicalBoneList.iter().map(|b| (b.parentID, b.ControllerID)).collect();
        for (parentID, controllerID) in links { self.ChunkCompiledPhysicalBones.AddChildIDToParent(parentID, controllerID); }
        let _skin = self.ChunkCompiledPhysicalBones.Chunk.GetSkinningInfo();
    }
}

#[derive(Clone, Default)]
pub struct ChunkCompiledPhysicalProxies {
    pub Chunk: ChunkBase,
    pub Flags2: u32,
    pub NumPhysicalProxies: i32,
    pub BytesPerElement: i32,
    pub PhysicalProxies: Option<Vec<PhysicalProxy>>,
}
impl ChunkCompiledPhysicalProxies {
    pub fn LogChunk(&self) {
        Log::info("*** START CompiledPhysicalProxies Chunk ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    Number of Targets:   {}", formatCenterI(self.NumPhysicalProxies)));
    }
}
#[derive(Clone, Default)]
pub struct ChunkCompiledPhysicalProxies_800 { pub ChunkCompiledPhysicalProxies: ChunkCompiledPhysicalProxies }
impl ChunkCompiledPhysicalProxies_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkCompiledPhysicalProxies.Chunk.Read(r);
        self.ChunkCompiledPhysicalProxies.NumPhysicalProxies = r.readUInt32().unwrap() as i32;
        let mut proxies = vec![PhysicalProxy::default(); self.ChunkCompiledPhysicalProxies.NumPhysicalProxies.max(0) as usize];
        for i in 0..proxies.len() {
            proxies[i].ID = r.readUInt32().unwrap();
            proxies[i].NumVertices = r.readUInt32().unwrap() as i32;
            proxies[i].NumIndices = r.readUInt32().unwrap() as i32;
            proxies[i].Material = r.readUInt32().unwrap();
            let verts = readVec3Array(r, proxies[i].NumVertices);
            proxies[i].Vertices = Some(verts);
            proxies[i].Indices = Some(readU16Array(r, proxies[i].NumIndices));
            self.ChunkCompiledPhysicalProxies.Chunk.SkipBytes(r, proxies[i].Material as i64);
        }
        self.ChunkCompiledPhysicalProxies.PhysicalProxies = Some(proxies.clone());
        self.ChunkCompiledPhysicalProxies.Chunk.withSkinningInfo(|skin| skin.PhysicalBoneMeshes = Some(proxies));
    }
}

#[derive(Clone, Default)]
pub struct ChunkController {
    pub Chunk: ChunkBase,
    pub ControllerType: CtrlType,
    pub NumKeys: i32,
    pub ControllerFlags: u32,
    pub ControllerID: u32,
    pub Keys: Option<Vec<Key>>,
}
impl ChunkController {
    pub fn ToString(&self) -> String {
        format!("Chunk Type: {}, ID: {}, Number of Keys: {}, Controller ID: {}, Controller Type: {}, Controller Flags: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID), self.NumKeys, formatCenter(self.ControllerID), self.ControllerType.0, self.ControllerFlags)
    }
    pub fn LogChunk(&self) {
        Log::info("*** Controller Chunk ***");
        Log::info(&format!("Version:                 {}", formatCenter(self.Chunk.Version)));
        Log::info(&format!("ID:                      {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("Number of Keys:          {}", self.NumKeys));
        Log::info(&format!("Controller Type:         {}", self.ControllerType.0));
        Log::info(&format!("Conttroller Flags:       {}", self.ControllerFlags));
        Log::info(&format!("Controller ID:           {}", self.ControllerID));
        let keys = self.Keys.as_ref().expect("Keys");
        for i in 0..self.NumKeys as usize {
            Log::info(&format!("        Key {i}:       Time: {}", keys[i].Time));
            Log::info(&format!("        AbsPos {i}:    {:.7}, {:.7}, {:.7}", keys[i].AbsPos.X, keys[i].AbsPos.Y, keys[i].AbsPos.Z));
            Log::info(&format!("        RelPos {i}:    {:.7}, {:.7}, {:.7}", keys[i].RelPos.X, keys[i].RelPos.Y, keys[i].RelPos.Z));
        }
    }
}
#[derive(Clone, Default)]
pub struct ChunkController_826 { pub ChunkController: ChunkController }
impl ChunkController_826 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkController.Chunk.Read(r);
        self.ChunkController.ControllerType = CtrlType(r.readUInt32().unwrap());
        self.ChunkController.NumKeys = r.readUInt32().unwrap() as i32;
        self.ChunkController.ControllerFlags = r.readUInt32().unwrap();
        self.ChunkController.ControllerID = r.readUInt32().unwrap();
        let mut keys = vec![Key::default(); self.ChunkController.NumKeys.max(0) as usize];
        for i in 0..keys.len() {
            keys[i].Time = r.readInt32().unwrap();
            keys[i].AbsPos = takeVec3(r);
            keys[i].RelPos = takeVec3(r);
        }
        self.ChunkController.Keys = Some(keys);
    }
}


fn takeSByte<R: Read + Seek>(r: &mut R) -> i8 { r.readSByte().unwrap() }
fn takeHalf<R: Read + Seek>(r: &mut R) -> f32 { r.readHalf().unwrap() }
fn crossNormal(t0: Tangent, t1: Tangent) -> Vector3 {
    Vector3 {
        X: t0.Y * t1.Z - t0.Z * t1.Y,
        Y: 0.0 - (t0.X * t1.Z - t0.Z * t1.X),
        Z: t0.X * t1.Y - t0.Y * t1.X,
    }
}

#[derive(Clone, Default)]
pub struct ChunkDataStream {
    pub Chunk: ChunkBase,
    pub Flags: u32,
    pub Flags1: u32,
    pub Flags2: u32,
    pub DataStreamType: DataStreamType,
    pub NumElements: i32,
    pub BytesPerElement: i32,
    pub Reserved1: u32,
    pub Reserved2: u32,
    pub Vertices: Option<Vec<Vector3>>,
    pub Normals: Option<Vec<Vector3>>,
    pub UVs: Option<Vec<Vector2>>,
    pub Indices: Option<Vec<u32>>,
    pub Colors: Option<Vec<IRGBA>>,
    pub Tangents: Option<Vec<Vec<Tangent>>>,
    pub ShCoeffs: Option<Vec<Vec<u8>>>,
    pub ShapeDeformation: Option<Vec<Vec<u8>>>,
    pub BoneMap: Option<Vec<Vec<u8>>>,
    pub FaceMap: Option<Vec<Vec<u8>>>,
    pub VertMats: Option<Vec<Vec<u8>>>,
}
impl ChunkDataStream {
    pub fn LogChunk(&self) {
        Log::info("*** START DATASTREAM ***");
        Log::info(&format!("    ChunkType:                       {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Version:                         {}", formatCenter(self.Chunk.Version)));
        Log::info(&format!("    DataStream chunk starting point: {}", formatCenter(self.Flags)));
        Log::info(&format!("    Chunk ID:                        {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    DataStreamType:                  {}", self.DataStreamType.0));
        Log::info(&format!("    Number of Elements:              {}", self.NumElements));
        Log::info(&format!("    Bytes per Element:               {}", self.BytesPerElement));
        Log::info("*** END DATASTREAM ***");
    }
}

#[derive(Clone, Default)]
pub struct ChunkDataStream_800 { pub ChunkDataStream: ChunkDataStream, starCitizenFlag: i16 }
impl ChunkDataStream_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkDataStream.Chunk.Read(r);
        self.ChunkDataStream.Flags2 = r.readUInt32().unwrap();
        self.ChunkDataStream.DataStreamType = DataStreamType(r.readUInt32().unwrap());
        self.ChunkDataStream.NumElements = r.readUInt32().unwrap() as i32;
        let fileVersion = self.ChunkDataStream.Chunk.fileVersion();
        if fileVersion == FileVersion::CryTek_3_5 || fileVersion == FileVersion::CryTek_3_4 { self.ChunkDataStream.BytesPerElement = r.readUInt32().unwrap() as i32; }
        else if fileVersion == FileVersion::CryTek_3_6 { self.ChunkDataStream.BytesPerElement = r.readInt16().unwrap() as i32; let _ = r.readInt16().unwrap(); }
        self.ChunkDataStream.Chunk.SkipBytes(r, 8);
        let n = self.ChunkDataStream.NumElements;
        let bpe = self.ChunkDataStream.BytesPerElement;
        match self.ChunkDataStream.DataStreamType {
            DataStreamType::VERTICES => match bpe {
                12 => self.ChunkDataStream.Vertices = Some(readVec3Array(r, n)),
                8 => {
                    let mut vertices = vec![Vector3::default(); n.max(0) as usize];
                    for i in 0..vertices.len() { vertices[i] = takeHalfVec3(r); let _ = r.readUInt16().unwrap(); }
                    self.ChunkDataStream.Vertices = Some(vertices);
                }
                16 => {
                    let mut vertices = vec![Vector3::default(); n.max(0) as usize];
                    for i in 0..vertices.len() { vertices[i] = takeVec3(r); self.ChunkDataStream.Chunk.SkipBytes(r, 4); }
                    self.ChunkDataStream.Vertices = Some(vertices);
                }
                _ => {}
            },
            DataStreamType::INDICES => {
                if bpe == 2 {
                    let mut indices = vec![0u32; n.max(0) as usize];
                    for i in 0..indices.len() { indices[i] = r.readUInt16().unwrap() as u32; }
                    self.ChunkDataStream.Indices = Some(indices);
                } else if bpe == 4 { self.ChunkDataStream.Indices = Some(readU32Array(r, n)); }
            }
            DataStreamType::NORMALS => self.ChunkDataStream.Normals = Some(readVec3Array(r, n)),
            DataStreamType::UVS => self.ChunkDataStream.UVs = Some(readVec2Array(r, n)),
            DataStreamType::TANGENTS => {
                let mut tangents = vec![vec![Tangent::default(); 2]; n.max(0) as usize];
                let mut normals = vec![Vector3::default(); n.max(0) as usize];
                for i in 0..tangents.len() {
                    match bpe {
                        0x10 => {
                            tangents[i][0].X = r.readInt16().unwrap() as f32;
                            tangents[i][0].Y = r.readInt16().unwrap() as f32;
                            tangents[i][0].Z = r.readInt16().unwrap() as f32;
                            tangents[i][0].W = r.readInt16().unwrap() as f32;
                            tangents[i][1].X = r.readInt16().unwrap() as f32;
                            tangents[i][1].Y = r.readInt16().unwrap() as f32;
                            tangents[i][1].Z = r.readInt16().unwrap() as f32;
                            tangents[i][1].W = r.readInt16().unwrap() as f32;
                        }
                        0x08 => {
                            tangents[i][0].W = takeSByte(r) as f32 / 127.0;
                            tangents[i][0].X = takeSByte(r) as f32 / 127.0;
                            tangents[i][0].Y = takeSByte(r) as f32 / 127.0;
                            tangents[i][0].Z = takeSByte(r) as f32 / 127.0;
                            tangents[i][1].W = takeSByte(r) as f32 / 127.0;
                            tangents[i][1].X = takeSByte(r) as f32 / 127.0;
                            tangents[i][1].Y = takeSByte(r) as f32 / 127.0;
                            tangents[i][1].Z = takeSByte(r) as f32 / 127.0;
                            normals[i] = crossNormal(tangents[i][0], tangents[i][1]);
                        }
                        _ => panic!("Need to add new Tangent Size"),
                    }
                }
                self.ChunkDataStream.Tangents = Some(tangents);
                self.ChunkDataStream.Normals = Some(normals);
            }
            DataStreamType::COLORS => match bpe {
                3 => {
                    let mut colors = vec![IRGBA::default(); n.max(0) as usize];
                    for i in 0..colors.len() { colors[i] = IRGBA { r: r.readByte().unwrap(), g: r.readByte().unwrap(), b: r.readByte().unwrap(), a: 255, value: 0 }; }
                    self.ChunkDataStream.Colors = Some(colors);
                }
                4 => self.ChunkDataStream.Colors = Some(readIRGBAArray(r, n, 4)),
                _ => { Log::info("Unknown Color Depth"); self.ChunkDataStream.Chunk.SkipBytes(r, (n * bpe) as i64); }
            },
            DataStreamType::VERTSUVS => {
                let mut vertices = vec![Vector3::default(); n.max(0) as usize];
                let mut normals = vec![Vector3::default(); n.max(0) as usize];
                let mut colors = vec![IRGBA::default(); n.max(0) as usize];
                let mut uvs = vec![Vector2::default(); n.max(0) as usize];
                match bpe {
                    20 => {
                        for i in 0..vertices.len() {
                            vertices[i] = takeVec3(r);
                            normals[i].X = takeSByte(r) as f32 / 127.0;
                            normals[i].Y = takeSByte(r) as f32 / 127.0;
                            normals[i].Z = takeSByte(r) as f32 / 127.0;
                            let _ = takeSByte(r);
                            uvs[i].X = takeHalf(r);
                            uvs[i].Y = takeHalf(r);
                        }
                    }
                    16 if self.starCitizenFlag == 257 => {
                        for i in 0..vertices.len() {
                            vertices[i] = takeHalf16Vec3(r);
                            self.ChunkDataStream.Chunk.SkipBytes(r, 2);
                            colors[i] = IRGBA { b: r.readByte().unwrap(), g: r.readByte().unwrap(), r: r.readByte().unwrap(), a: r.readByte().unwrap(), value: 0 };
                            let a = colors[i].a; let g = colors[i].g; colors[i].a = g; colors[i].g = a;
                            uvs[i].X = takeHalf(r);
                            uvs[i].Y = takeHalf(r);
                        }
                    }
                    16 if self.starCitizenFlag != 257 => {
                        normals = vec![Vector3::default(); n.max(0) as usize];
                        for i in 0..vertices.len() {
                            vertices[i] = takeHalfVec3(r);
                            normals[i] = takeHalfVec3(r);
                            uvs[i] = takeHalfVec2(r);
                        }
                    }
                    _ => { Log::info("Unknown VertUV structure"); self.ChunkDataStream.Chunk.SkipBytes(r, (n * bpe) as i64); }
                }
                self.ChunkDataStream.Vertices = Some(vertices);
                self.ChunkDataStream.Normals = Some(normals);
                self.ChunkDataStream.Colors = Some(colors);
                self.ChunkDataStream.UVs = Some(uvs);
            }
            DataStreamType::BONEMAP => {
                let mut maps = Vec::new();
                for _ in 0..n.max(0) {
                    let mut map = MeshBoneMapping::default();
                    match bpe {
                        8 => {
                            map.BoneIndex = Some(vec![0; 4]);
                            map.Weight = Some(vec![0; 4]);
                            for j in 0..4 { map.BoneIndex.as_mut().unwrap()[j] = r.readByte().unwrap() as i32; }
                            for j in 0..4 { map.Weight.as_mut().unwrap()[j] = r.readByte().unwrap() as i32; }
                            maps.push(map);
                        }
                        12 => {
                            map.BoneIndex = Some(vec![0; 4]);
                            map.Weight = Some(vec![0; 4]);
                            for j in 0..4 { map.BoneIndex.as_mut().unwrap()[j] = r.readUInt16().unwrap() as i32; }
                            for j in 0..4 { map.Weight.as_mut().unwrap()[j] = r.readByte().unwrap() as i32; }
                            maps.push(map);
                        }
                        _ => Log::info("Unknown BoneMapping structure"),
                    }
                }
                self.ChunkDataStream.Chunk.withSkinningInfo(|skin| { skin.HasBoneMapDatastream = true; skin.BoneMapping = Some(maps); });
            }
            DataStreamType::QTANGENTS => {
                let mut tangents = vec![vec![Tangent::default(); 2]; n.max(0) as usize];
                let mut normals = vec![Vector3::default(); n.max(0) as usize];
                for i in 0..tangents.len() {
                    tangents[i][0].W = takeSByte(r) as f32 / 127.0;
                    tangents[i][0].X = takeSByte(r) as f32 / 127.0;
                    tangents[i][0].Y = takeSByte(r) as f32 / 127.0;
                    tangents[i][0].Z = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].W = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].X = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].Y = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].Z = takeSByte(r) as f32 / 127.0;
                    normals[i] = crossNormal(tangents[i][0], tangents[i][1]);
                }
                self.ChunkDataStream.Tangents = Some(tangents);
                self.ChunkDataStream.Normals = Some(normals);
            }
            _ => Log::info("***** Unknown DataStream Type *****"),
        }
    }
}


#[derive(Clone, Default)]
pub struct ChunkDataStream_80000800 { pub ChunkDataStream: ChunkDataStream }
impl ChunkDataStream_80000800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkDataStream.Chunk.Read(r);
        self.ChunkDataStream.Flags2 = swapU32(r.readUInt32().unwrap());
        self.ChunkDataStream.DataStreamType = DataStreamType(swapU32(r.readUInt32().unwrap()));
        self.ChunkDataStream.NumElements = swapU32(r.readUInt32().unwrap()) as i32;
        self.ChunkDataStream.BytesPerElement = swapU32(r.readUInt32().unwrap()) as i32;
        self.ChunkDataStream.Chunk.SkipBytes(r, 8);
        let n = self.ChunkDataStream.NumElements;
        let bpe = self.ChunkDataStream.BytesPerElement;
        match self.ChunkDataStream.DataStreamType {
            DataStreamType::VERTICES => {
                let mut vertices = vec![Vector3::default(); n.max(0) as usize];
                match bpe {
                    12 => {
                        for i in 0..vertices.len() {
                            vertices[i].X = swapF32(r.readSingle().unwrap());
                            vertices[i].Y = swapF32(r.readSingle().unwrap());
                            vertices[i].Z = swapF32(r.readSingle().unwrap());
                        }
                    }
                    _ => {}
                }
                self.ChunkDataStream.Vertices = Some(vertices);
            }
            DataStreamType::INDICES => {
                let mut indices = vec![0u32; n.max(0) as usize];
                if bpe == 2 { for i in 0..indices.len() { indices[i] = swapU16(r.readUInt16().unwrap()) as u32; } }
                else if bpe == 4 { for i in 0..indices.len() { indices[i] = swapU32(r.readUInt32().unwrap()); } }
                self.ChunkDataStream.Indices = Some(indices);
            }
            DataStreamType::NORMALS => {
                let mut normals = vec![Vector3::default(); n.max(0) as usize];
                for i in 0..normals.len() {
                    normals[i].X = swapF32(r.readSingle().unwrap());
                    normals[i].Y = swapF32(r.readSingle().unwrap());
                    normals[i].Z = swapF32(r.readSingle().unwrap());
                }
                self.ChunkDataStream.Normals = Some(normals);
            }
            DataStreamType::UVS => {
                let mut uvs = vec![Vector2::default(); n.max(0) as usize];
                for i in 0..uvs.len() {
                    // C# writes Normals, which is still null.
                    self.ChunkDataStream.Normals.as_mut().expect("Normals")[i].X = swapF32(r.readSingle().unwrap());
                    self.ChunkDataStream.Normals.as_mut().expect("Normals")[i].Y = swapF32(r.readSingle().unwrap());
                }
                self.ChunkDataStream.UVs = Some(uvs);
            }
            DataStreamType::TANGENTS => {
                let mut tangents = vec![vec![Tangent::default(); 2]; n.max(0) as usize];
                let normals = vec![Vector3::default(); n.max(0) as usize];
                for i in 0..tangents.len() {
                    match bpe {
                        0x10 => {
                            tangents[i][0].X = swapI16(r.readInt16().unwrap()) as f32;
                            tangents[i][0].Y = swapI16(r.readInt16().unwrap()) as f32;
                            tangents[i][0].Z = swapI16(r.readInt16().unwrap()) as f32;
                            tangents[i][0].W = swapI16(r.readInt16().unwrap()) as f32;
                            tangents[i][1].X = swapI16(r.readInt16().unwrap()) as f32;
                            tangents[i][1].Y = swapI16(r.readInt16().unwrap()) as f32;
                            tangents[i][1].Z = swapI16(r.readInt16().unwrap()) as f32;
                            tangents[i][1].W = swapI16(r.readInt16().unwrap()) as f32;
                        }
                        0x08 => {
                            tangents[i][0].W = takeSByte(r) as f32 / 127.0;
                            tangents[i][0].X = takeSByte(r) as f32 / 127.0;
                            tangents[i][0].Y = takeSByte(r) as f32 / 127.0;
                            tangents[i][0].Z = takeSByte(r) as f32 / 127.0;
                            tangents[i][1].W = takeSByte(r) as f32 / 127.0;
                            tangents[i][1].X = takeSByte(r) as f32 / 127.0;
                            tangents[i][1].Y = takeSByte(r) as f32 / 127.0;
                            tangents[i][1].Z = takeSByte(r) as f32 / 127.0;
                        }
                        _ => panic!("Need to add new Tangent Size"),
                    }
                }
                self.ChunkDataStream.Tangents = Some(tangents);
                self.ChunkDataStream.Normals = Some(normals);
            }
            DataStreamType::COLORS => match bpe {
                3 => {
                    let mut colors = vec![IRGBA::default(); n.max(0) as usize];
                    for i in 0..colors.len() { colors[i] = IRGBA { r: r.readByte().unwrap(), g: r.readByte().unwrap(), b: r.readByte().unwrap(), a: 255, value: 0 }; }
                    self.ChunkDataStream.Colors = Some(colors);
                }
                4 => self.ChunkDataStream.Colors = Some(readIRGBAArray(r, 4, n)),
                _ => { Log::info("Unknown Color Depth"); self.ChunkDataStream.Chunk.SkipBytes(r, (n * bpe) as i64); }
            },
            DataStreamType::BONEMAP => {
                let mut maps = Vec::new();
                for _ in 0..n.max(0) {
                    let mut map = MeshBoneMapping::default();
                    match bpe {
                        8 => {
                            map.BoneIndex = Some(vec![0; 4]);
                            map.Weight = Some(vec![0; 4]);
                            for j in 0..4 { map.BoneIndex.as_mut().unwrap()[j] = r.readByte().unwrap() as i32; }
                            for j in 0..4 { map.Weight.as_mut().unwrap()[j] = r.readByte().unwrap() as i32; }
                            maps.push(map);
                        }
                        12 => {
                            map.BoneIndex = Some(vec![0; 4]);
                            map.Weight = Some(vec![0; 4]);
                            for j in 0..4 { map.BoneIndex.as_mut().unwrap()[j] = swapU16(r.readUInt16().unwrap()) as i32; }
                            for j in 0..4 { map.Weight.as_mut().unwrap()[j] = r.readByte().unwrap() as i32; }
                            maps.push(map);
                        }
                        _ => Log::info("Unknown BoneMapping structure"),
                    }
                }
                self.ChunkDataStream.Chunk.withSkinningInfo(|skin| { skin.HasBoneMapDatastream = true; skin.BoneMapping = Some(maps); });
            }
            DataStreamType::QTANGENTS => {
                let mut tangents = vec![vec![Tangent::default(); 2]; n.max(0) as usize];
                let mut normals = vec![Vector3::default(); n.max(0) as usize];
                for i in 0..tangents.len() {
                    tangents[i][0].W = takeSByte(r) as f32 / 127.0;
                    tangents[i][0].X = takeSByte(r) as f32 / 127.0;
                    tangents[i][0].Y = takeSByte(r) as f32 / 127.0;
                    tangents[i][0].Z = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].W = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].X = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].Y = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].Z = takeSByte(r) as f32 / 127.0;
                    normals[i] = crossNormal(tangents[i][0], tangents[i][1]);
                }
                self.ChunkDataStream.Tangents = Some(tangents);
                self.ChunkDataStream.Normals = Some(normals);
            }
            _ => Log::info("***** Unknown DataStream Type *****"),
        }
    }
}


#[derive(Clone, Default)]
pub struct ChunkDataStream_801 { pub ChunkDataStream: ChunkDataStream }
impl ChunkDataStream_801 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkDataStream.Chunk.Read(r);
        self.ChunkDataStream.Flags2 = r.readUInt32().unwrap();
        self.ChunkDataStream.DataStreamType = DataStreamType(r.readUInt32().unwrap());
        self.ChunkDataStream.Chunk.SkipBytes(r, 4);
        self.ChunkDataStream.NumElements = r.readUInt32().unwrap() as i32;
        self.ChunkDataStream.BytesPerElement = r.readUInt32().unwrap() as i32;
        self.ChunkDataStream.Chunk.SkipBytes(r, 8);
        let n = self.ChunkDataStream.NumElements;
        let bpe = self.ChunkDataStream.BytesPerElement;
        match self.ChunkDataStream.DataStreamType {
            DataStreamType::VERTICES => match bpe {
                12 => self.ChunkDataStream.Vertices = Some(readVec3Array(r, n)),
                8 => {
                    let mut vertices = vec![Vector3::default(); n.max(0) as usize];
                    for i in 0..vertices.len() { vertices[i] = takeHalfVec3(r); let _ = r.readUInt16().unwrap(); }
                    self.ChunkDataStream.Vertices = Some(vertices);
                }
                16 => {
                    let mut vertices = vec![Vector3::default(); n.max(0) as usize];
                    for i in 0..vertices.len() { vertices[i] = takeVec3(r); self.ChunkDataStream.Chunk.SkipBytes(r, 4); }
                    self.ChunkDataStream.Vertices = Some(vertices);
                }
                _ => {}
            },
            DataStreamType::INDICES => {
                if bpe == 2 {
                    let mut indices = vec![0u32; n.max(0) as usize];
                    for i in 0..indices.len() { indices[i] = r.readUInt16().unwrap() as u32; }
                    self.ChunkDataStream.Indices = Some(indices);
                } else if bpe == 4 { self.ChunkDataStream.Indices = Some(readU32Array(r, n)); }
            }
            DataStreamType::NORMALS => self.ChunkDataStream.Normals = Some(readVec3Array(r, n)),
            DataStreamType::UVS => self.ChunkDataStream.UVs = Some(readVec2Array(r, n)),
            DataStreamType::TANGENTS => {
                let mut tangents = vec![vec![Tangent::default(); 2]; n.max(0) as usize];
                let normals = vec![Vector3::default(); n.max(0) as usize];
                for i in 0..tangents.len() {
                    match bpe {
                        0x10 => {
                            tangents[i][0].X = r.readInt16().unwrap() as f32;
                            tangents[i][0].Y = r.readInt16().unwrap() as f32;
                            tangents[i][0].Z = r.readInt16().unwrap() as f32;
                            tangents[i][0].W = r.readInt16().unwrap() as f32;
                            tangents[i][1].X = r.readInt16().unwrap() as f32;
                            tangents[i][1].Y = r.readInt16().unwrap() as f32;
                            tangents[i][1].Z = r.readInt16().unwrap() as f32;
                            tangents[i][1].W = r.readInt16().unwrap() as f32;
                        }
                        0x08 => {
                            tangents[i][0].W = takeSByte(r) as f32 / 127.0;
                            tangents[i][0].X = takeSByte(r) as f32 / 127.0;
                            tangents[i][0].Y = takeSByte(r) as f32 / 127.0;
                            tangents[i][0].Z = takeSByte(r) as f32 / 127.0;
                            tangents[i][1].W = takeSByte(r) as f32 / 127.0;
                            tangents[i][1].X = takeSByte(r) as f32 / 127.0;
                            tangents[i][1].Y = takeSByte(r) as f32 / 127.0;
                            tangents[i][1].Z = takeSByte(r) as f32 / 127.0;
                            //Normals[i].X = (Tangents[i, 0].Y * Tangents[i, 1].Z - Tangents[i, 0].Z * Tangents[i, 1].Y);
                            //Normals[i].Y = 0 - (Tangents[i, 0].X * Tangents[i, 1].Z - Tangents[i, 0].Z * Tangents[i, 1].X);
                            //Normals[i].Z = (Tangents[i, 0].X * Tangents[i, 1].Y - Tangents[i, 0].Y * Tangents[i, 1].X);
                        }
                        _ => panic!("Need to add new Tangent Size"),
                    }
                }
                self.ChunkDataStream.Tangents = Some(tangents);
                self.ChunkDataStream.Normals = Some(normals);
            }
            DataStreamType::COLORS => match bpe {
                3 => {
                    let mut colors = vec![IRGBA::default(); n.max(0) as usize];
                    for i in 0..colors.len() { colors[i] = IRGBA { r: r.readByte().unwrap(), g: r.readByte().unwrap(), b: r.readByte().unwrap(), a: 255, value: 0 }; }
                    self.ChunkDataStream.Colors = Some(colors);
                }
                4 => self.ChunkDataStream.Colors = Some(readIRGBAArray(r, 4, n)),
                _ => { Log::info("Unknown Color Depth"); self.ChunkDataStream.Chunk.SkipBytes(r, (n * bpe) as i64); }
            },
            DataStreamType::VERTSUVS => {
                let mut vertices = vec![Vector3::default(); n.max(0) as usize];
                let mut normals = vec![Vector3::default(); n.max(0) as usize];
                let colors = vec![IRGBA::default(); n.max(0) as usize];
                let mut uvs = vec![Vector2::default(); n.max(0) as usize];
                match bpe {
                    20 => {
                        for i in 0..vertices.len() {
                            vertices[i] = takeVec3(r);
                            normals[i].X = takeSByte(r) as f32 / 127.0;
                            normals[i].Y = takeSByte(r) as f32 / 127.0;
                            normals[i].Z = takeSByte(r) as f32 / 127.0;
                            let _ = takeSByte(r);
                            uvs[i].X = takeHalf(r);
                            uvs[i].Y = takeHalf(r);
                        }
                    }
                    16 => {
                        for i in 0..vertices.len() {
                            vertices[i] = takeHalf16Vec3(r);
                            self.ChunkDataStream.Chunk.SkipBytes(r, 2);
                            let quat = Vector4 {
                                X: (r.readByte().unwrap() as f32 - 128.0) / 127.5,
                                Y: (r.readByte().unwrap() as f32 - 128.0) / 127.5,
                                Z: (r.readByte().unwrap() as f32 - 128.0) / 127.5,
                                W: (r.readByte().unwrap() as f32 - 128.0) / 127.5,
                            };
                            normals[i].X = 2.0 * (quat.X * quat.Z + quat.Y * quat.W);
                            normals[i].Y = 2.0 * (quat.Y * quat.Z - quat.X * quat.W);
                            normals[i].Z = (2.0 * (quat.Z * quat.Z + quat.W * quat.W)) - 1.0;
                            uvs[i].X = takeHalf(r);
                            uvs[i].Y = takeHalf(r);
                        }
                    }
                    _ => { Log::info("Unknown VertUV structure"); self.ChunkDataStream.Chunk.SkipBytes(r, (n * bpe) as i64); }
                }
                self.ChunkDataStream.Vertices = Some(vertices);
                self.ChunkDataStream.Normals = Some(normals);
                self.ChunkDataStream.Colors = Some(colors);
                self.ChunkDataStream.UVs = Some(uvs);
            }
            DataStreamType::BONEMAP => {
                let mut maps = Vec::new();
                for _ in 0..n.max(0) {
                    let mut map = MeshBoneMapping::default();
                    match bpe {
                        8 => {
                            map.BoneIndex = Some(vec![0; 4]);
                            map.Weight = Some(vec![0; 4]);
                            for j in 0..4 { map.BoneIndex.as_mut().unwrap()[j] = r.readByte().unwrap() as i32; }
                            for j in 0..4 { map.Weight.as_mut().unwrap()[j] = r.readByte().unwrap() as i32; }
                            maps.push(map);
                        }
                        12 => {
                            map.BoneIndex = Some(vec![0; 4]);
                            map.Weight = Some(vec![0; 4]);
                            for j in 0..4 { map.BoneIndex.as_mut().unwrap()[j] = r.readUInt16().unwrap() as i32; }
                            for j in 0..4 { map.Weight.as_mut().unwrap()[j] = r.readByte().unwrap() as i32; }
                            maps.push(map);
                        }
                        _ => Log::info("Unknown BoneMapping structure"),
                    }
                }
                self.ChunkDataStream.Chunk.withSkinningInfo(|skin| { skin.HasBoneMapDatastream = true; skin.BoneMapping = Some(maps); });
            }
            DataStreamType::QTANGENTS => {
                let mut tangents = vec![vec![Tangent::default(); 2]; n.max(0) as usize];
                let mut normals = vec![Vector3::default(); n.max(0) as usize];
                for i in 0..tangents.len() {
                    tangents[i][0].W = takeSByte(r) as f32 / 127.0;
                    tangents[i][0].X = takeSByte(r) as f32 / 127.0;
                    tangents[i][0].Y = takeSByte(r) as f32 / 127.0;
                    tangents[i][0].Z = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].W = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].X = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].Y = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].Z = takeSByte(r) as f32 / 127.0;
                    normals[i] = crossNormal(tangents[i][0], tangents[i][1]);
                }
                self.ChunkDataStream.Tangents = Some(tangents);
                self.ChunkDataStream.Normals = Some(normals);
            }
            _ => Log::info("***** Unknown DataStream Type *****"),
        }
    }
}

#[derive(Clone)]
pub struct ChunkDataStream_900 { pub ChunkDataStream: ChunkDataStream }
impl Default for ChunkDataStream_900 {
    fn default() -> Self { Self { ChunkDataStream: ChunkDataStream::default() } }
}
impl ChunkDataStream_900 {
    pub fn new(numElements: i32) -> Self {
        let mut chunk = Self::default();
        chunk.ChunkDataStream.NumElements = numElements;
        chunk
    }
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkDataStream.Chunk.Read(r);
        self.ChunkDataStream.DataStreamType = DataStreamType(r.readUInt32().unwrap());
        self.ChunkDataStream.Chunk.SkipBytes(r, 4);
        self.ChunkDataStream.BytesPerElement = r.readUInt32().unwrap() as i32;
        let n = self.ChunkDataStream.NumElements;
        let bpe = self.ChunkDataStream.BytesPerElement;
        match self.ChunkDataStream.DataStreamType {
            DataStreamType::IVOINDICES => {
                if bpe == 2 {
                    let mut indices = vec![0u32; n.max(0) as usize];
                    for i in 0..indices.len() { indices[i] = r.readUInt16().unwrap() as u32; }
                    self.ChunkDataStream.Indices = Some(indices);
                    if n % 2 == 1 { self.ChunkDataStream.Chunk.SkipBytes(r, 2); }
                    else {
                        let peek = r.readByte().unwrap() as char;
                        let pos = r.stream_position().unwrap();
                        r.seek(SeekFrom::Start(pos - 1)).unwrap();
                        if peek == '\0' { self.ChunkDataStream.Chunk.SkipBytes(r, 4); }
                    }
                } else if bpe == 4 { self.ChunkDataStream.Indices = Some(readU32Array(r, n)); }
            }
            DataStreamType::IVOVERTSUVS => {
                let mut vertices = vec![Vector3::default(); n.max(0) as usize];
                let normals = vec![Vector3::default(); n.max(0) as usize];
                let mut colors = vec![IRGBA::default(); n.max(0) as usize];
                let mut uvs = vec![Vector2::default(); n.max(0) as usize];
                match bpe {
                    20 => {
                        for i in 0..vertices.len() {
                            vertices[i] = takeVec3(r);
                            colors[i] = IRGBA { b: r.readByte().unwrap(), g: r.readByte().unwrap(), r: r.readByte().unwrap(), a: r.readByte().unwrap(), value: 0 };
                            let a = colors[i].a; let g = colors[i].g; colors[i].a = g; colors[i].g = a;
                            uvs[i].X = takeHalf(r);
                            uvs[i].Y = takeHalf(r);
                        }
                        if n % 2 == 1 { self.ChunkDataStream.Chunk.SkipBytes(r, 4); }
                    }
                    _ => {}
                }
                self.ChunkDataStream.Vertices = Some(vertices);
                self.ChunkDataStream.Normals = Some(normals);
                self.ChunkDataStream.Colors = Some(colors);
                self.ChunkDataStream.UVs = Some(uvs);
            }
            DataStreamType::IVONORMALS | DataStreamType::IVONORMALS2 => match bpe {
                4 => {
                    let mut normals = vec![Vector3::default(); n.max(0) as usize];
                    for i in 0..normals.len() {
                        let x = takeSByte(r) as f32 / 128.0;
                        let y = takeSByte(r) as f32 / 128.0;
                        let z = takeSByte(r) as f32 / 128.0;
                        let w = takeSByte(r) as f32 / 128.0;
                        normals[i].X = 2.0 * (x * z + y * w);
                        normals[i].Y = 2.0 * (y * z - x * w);
                        normals[i].Z = (2.0 * (z * z + w * w)) - 1.0;
                    }
                    self.ChunkDataStream.Normals = Some(normals);
                    if n % 2 == 1 { self.ChunkDataStream.Chunk.SkipBytes(r, 4); }
                }
                _ => { Log::info("Unknown Normals Format"); self.ChunkDataStream.Chunk.SkipBytes(r, (n * bpe) as i64); }
            },
            DataStreamType::IVONORMALS3 => {}
            DataStreamType::IVOTANGENTS => {
                let mut tangents = vec![vec![Tangent::default(); 2]; n.max(0) as usize];
                let mut normals = vec![Vector3::default(); n.max(0) as usize];
                for i in 0..tangents.len() {
                    tangents[i][0].W = takeSByte(r) as f32 / 127.0;
                    tangents[i][0].X = takeSByte(r) as f32 / 127.0;
                    tangents[i][0].Y = takeSByte(r) as f32 / 127.0;
                    tangents[i][0].Z = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].W = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].X = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].Y = takeSByte(r) as f32 / 127.0;
                    tangents[i][1].Z = takeSByte(r) as f32 / 127.0;
                    normals[i] = crossNormal(tangents[i][0], tangents[i][1]);
                }
                self.ChunkDataStream.Tangents = Some(tangents);
                self.ChunkDataStream.Normals = Some(normals);
            }
            DataStreamType::IVOBONEMAP => {
                let mut maps = Vec::new();
                match bpe {
                    12 => {
                        for _ in 0..n.max(0) {
                            let mut map = MeshBoneMapping::default();
                            // C# indexes BoneIndex before it is allocated.
                            for j in 0..4 { map.BoneIndex.as_mut().expect("BoneIndex")[j] = r.readUInt16().unwrap() as i32; }
                            for j in 0..4 { map.Weight.as_mut().expect("Weight")[j] = r.readByte().unwrap() as i32; }
                            maps.push(map);
                        }
                        if n % 2 == 1 { self.ChunkDataStream.Chunk.SkipBytes(r, 4); }
                    }
                    _ => Log::info("Unknown BoneMapping structure"),
                }
                self.ChunkDataStream.Chunk.withSkinningInfo(|skin| { skin.HasBoneMapDatastream = true; skin.BoneMapping = Some(maps); });
            }
            DataStreamType::IVOUNKNOWN2 => {}
            //default: Log::info("***** Unknown DataStream Type *****"); break;
            _ => {}
        }
    }
}


#[derive(Clone, Default)]
pub struct ChunkExportFlags {
    pub Chunk: ChunkBase,
    pub ChunkOffset: u32,
    pub Flags: u32,
    pub RCVersion: Option<Vec<u32>>,
    pub RCVersionString: Option<String>,
}
impl ChunkExportFlags {
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}, Version: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID), self.Chunk.Version) }
    pub fn LogChunk(&self) {
        Log::info("*** START EXPORT FLAGS ***");
        Log::info(&format!("    Export Chunk ID: {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    ChunkType: {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Version: {}", self.Chunk.Version));
        Log::info(&format!("    Flags: {}", self.Flags));
        let mut b = String::from("    RC Version: ");
        let rc = self.RCVersion.as_ref().expect("RCVersion");
        for i in 0..4 { b.push_str(&rc[i].to_string()); }
        Log::info(&b);
        Log::info("");
        Log::info("    RCVersion String: {RCVersionString}");
        Log::info("*** END EXPORT FLAGS ***");
    }
}
#[derive(Clone, Default)]
pub struct ChunkExportFlags_1 { pub ChunkExportFlags: ChunkExportFlags }
impl ChunkExportFlags_1 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkExportFlags.Chunk.Read(r);
        self.ChunkExportFlags.Chunk.ChunkType = ChunkType(r.readUInt32().unwrap());
        self.ChunkExportFlags.Chunk.Version = r.readUInt32().unwrap();
        self.ChunkExportFlags.ChunkOffset = r.readUInt32().unwrap();
        self.ChunkExportFlags.Chunk.ID = r.readInt32().unwrap();
        self.ChunkExportFlags.Chunk.SkipBytes(r, 4);
        self.ChunkExportFlags.RCVersion = Some(readU32Array(r, 4));
        self.ChunkExportFlags.RCVersionString = Some(readFW(r, 16));
        self.ChunkExportFlags.Chunk.SkipBytesRemaining(r);
    }
}

#[derive(Clone, Default)]
pub struct ChunkHelper {
    pub Chunk: ChunkBase,
    pub Name: Option<String>,
    pub HelperType: HelperType,
    pub Pos: Vector3,
    pub Transform: Matrix4x4,
}
impl ChunkHelper {
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}, Version: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID), self.Chunk.Version) }
    pub fn LogChunk(&self) {
        Log::info("*** START Helper Chunk ***");
        Log::info(&format!("    ChunkType:   {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Version:     {}", formatCenter(self.Chunk.Version)));
        Log::info(&format!("    ID:          {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    HelperType:  {}", self.HelperType.0));
        Log::info(&format!("    Center:    {}, {}, {}", self.Pos.X, self.Pos.Y, self.Pos.Z));
        Log::info("*** END Helper Chunk ***");
    }
}
#[derive(Clone, Default)]
pub struct ChunkHelper_744 { pub ChunkHelper: ChunkHelper }
impl ChunkHelper_744 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkHelper.Chunk.Read(r);
        self.ChunkHelper.HelperType = HelperType(r.readUInt32().unwrap());
        if self.ChunkHelper.Chunk.Version == 0x744 { self.ChunkHelper.Pos = takeVec3(r); }
        else if self.ChunkHelper.Chunk.Version == 0x362 {
            let name = readChars(r, 64);
            let mut stringLength = 0;
            for i in 0..name.len() { if name[i] == '\0' { stringLength = i; break; } }
            self.ChunkHelper.Name = Some(name[..stringLength].iter().collect());
            self.ChunkHelper.HelperType = HelperType(r.readUInt32().unwrap());
            self.ChunkHelper.Pos = takeVec3(r);
        }
    }
}

#[derive(Clone, Default)]
pub struct ChunkIvoSkin {
    pub Chunk: ChunkBase,
    pub geometryInfo: Option<GeometryInfo>,
    pub meshChunk: Option<ChunkMesh>,
    pub meshSubsetsChunk: Option<ChunkMeshSubsets>,
    pub indices: Option<ChunkDataStream>,
    pub vertsUvs: Option<ChunkDataStream>,
    pub colors: Option<ChunkDataStream>,
    pub tangents: Option<ChunkDataStream>,
}
impl ChunkIvoSkin {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) { self.Chunk.Read(r); }
}

#[derive(Clone, Default)]
pub struct ChunkIvoSkin_900 { pub ChunkIvoSkin: ChunkIvoSkin, hasNormalsChunk: bool }
impl ChunkIvoSkin_900 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        let modelPtr = self.ChunkIvoSkin.Chunk._model.expect("_model");
        self.ChunkIvoSkin.Chunk.Read(r);
        self.ChunkIvoSkin.Chunk.SkipBytes(r, 4);

        self.ChunkIvoSkin.Chunk._header.Offset = r.stream_position().unwrap() as u32;
        let mut meshChunk = ChunkMesh_900::default();
        meshChunk.ChunkMesh.Chunk._model = self.ChunkIvoSkin.Chunk._model;
        meshChunk.ChunkMesh.Chunk._header = self.ChunkIvoSkin.Chunk._header.clone();
        meshChunk.ChunkMesh.Chunk.ChunkType = ChunkType::Mesh;
        meshChunk.ChunkMesh.Chunk.ID = 2;
        meshChunk.ChunkMesh.MeshSubsetsData = 3;
        meshChunk.Read(r);

        let meshFlags2 = meshChunk.ChunkMesh.Flags2;
        let numVertSubsets = meshChunk.ChunkMesh.NumVertSubsets;
        let numIndices = meshChunk.ChunkMesh.NumIndices;
        let numVertices = meshChunk.ChunkMesh.NumVertices;
        unsafe { (*modelPtr).ChunkMap.insert(meshChunk.ChunkMesh.Chunk.ID, Chunk { ChunkType: ChunkType::Mesh, ID: meshChunk.ChunkMesh.Chunk.ID, body: ChunkBody::ChunkMesh_900(meshChunk) }); }
        if meshFlags2 == 5 { self.hasNormalsChunk = true; }

        self.ChunkIvoSkin.Chunk.SkipBytes(r, 120);

        self.ChunkIvoSkin.Chunk._header.Offset = r.stream_position().unwrap() as u32;
        let mut subsetsChunk = ChunkMeshSubsets_900::new(numVertSubsets);
        subsetsChunk.ChunkMeshSubsets.Chunk._model = self.ChunkIvoSkin.Chunk._model;
        subsetsChunk.ChunkMeshSubsets.Chunk._header = self.ChunkIvoSkin.Chunk._header.clone();
        subsetsChunk.ChunkMeshSubsets.Chunk.ChunkType = ChunkType::MeshSubsets;
        subsetsChunk.ChunkMeshSubsets.Chunk.ID = 3;
        subsetsChunk.Read(r);
        unsafe { (*modelPtr).ChunkMap.insert(subsetsChunk.ChunkMeshSubsets.Chunk.ID, Chunk { ChunkType: ChunkType::MeshSubsets, ID: subsetsChunk.ChunkMeshSubsets.Chunk.ID, body: ChunkBody::ChunkMeshSubsets_900(subsetsChunk) }); }

        while r.stream_position().unwrap() != streamLen(r) {
            let chunkType = DataStreamType(r.readUInt32().unwrap());
            let pos = r.stream_position().unwrap();
            r.seek(SeekFrom::Start(pos - 4)).unwrap();
            match chunkType {
                DataStreamType::IVOINDICES => {
                    self.ChunkIvoSkin.Chunk._header.Offset = r.stream_position().unwrap() as u32;
                    let mut indicesDatastreamChunk = ChunkDataStream_900::new(numIndices);
                    indicesDatastreamChunk.ChunkDataStream.Chunk._model = self.ChunkIvoSkin.Chunk._model;
                    indicesDatastreamChunk.ChunkDataStream.Chunk._header = self.ChunkIvoSkin.Chunk._header.clone();
                    indicesDatastreamChunk.ChunkDataStream.DataStreamType = DataStreamType::INDICES;
                    indicesDatastreamChunk.ChunkDataStream.Chunk.ChunkType = ChunkType::DataStream;
                    indicesDatastreamChunk.ChunkDataStream.Chunk.ID = 4;
                    indicesDatastreamChunk.Read(r);
                    unsafe { (*modelPtr).ChunkMap.insert(indicesDatastreamChunk.ChunkDataStream.Chunk.ID, Chunk { ChunkType: ChunkType::DataStream, ID: 4, body: ChunkBody::ChunkDataStream_900(indicesDatastreamChunk) }); }
                }
                DataStreamType::IVOVERTSUVS => {
                    self.ChunkIvoSkin.Chunk._header.Offset = r.stream_position().unwrap() as u32;
                    let mut vertsUvsDatastreamChunk = ChunkDataStream_900::new(numVertices);
                    vertsUvsDatastreamChunk.ChunkDataStream.Chunk._model = self.ChunkIvoSkin.Chunk._model;
                    vertsUvsDatastreamChunk.ChunkDataStream.Chunk._header = self.ChunkIvoSkin.Chunk._header.clone();
                    vertsUvsDatastreamChunk.ChunkDataStream.DataStreamType = DataStreamType::VERTSUVS;
                    vertsUvsDatastreamChunk.ChunkDataStream.Chunk.ChunkType = ChunkType::DataStream;
                    vertsUvsDatastreamChunk.ChunkDataStream.Chunk.ID = 5;
                    vertsUvsDatastreamChunk.Read(r);
                    let colors = vertsUvsDatastreamChunk.ChunkDataStream.Colors.clone();
                    unsafe { (*modelPtr).ChunkMap.insert(5, Chunk { ChunkType: ChunkType::DataStream, ID: 5, body: ChunkBody::ChunkDataStream_900(vertsUvsDatastreamChunk) }); }

                    let mut c = ChunkDataStream_900::new(numVertices);
                    c.ChunkDataStream.Chunk._model = self.ChunkIvoSkin.Chunk._model;
                    c.ChunkDataStream.Chunk._header = self.ChunkIvoSkin.Chunk._header.clone();
                    c.ChunkDataStream.Chunk.ChunkType = ChunkType::DataStream;
                    c.ChunkDataStream.BytesPerElement = 4;
                    c.ChunkDataStream.DataStreamType = DataStreamType::COLORS;
                    c.ChunkDataStream.Colors = colors;
                    c.ChunkDataStream.Chunk.ID = 9;
                    unsafe { (*modelPtr).ChunkMap.insert(9, Chunk { ChunkType: ChunkType::DataStream, ID: 9, body: ChunkBody::ChunkDataStream_900(c) }); }
                }
                DataStreamType::IVONORMALS | DataStreamType::IVONORMALS2 | DataStreamType::IVONORMALS3 => {
                    self.ChunkIvoSkin.Chunk._header.Offset = r.stream_position().unwrap() as u32;
                    let mut normals = ChunkDataStream_900::new(numVertices);
                    normals.ChunkDataStream.Chunk._model = self.ChunkIvoSkin.Chunk._model;
                    normals.ChunkDataStream.Chunk._header = self.ChunkIvoSkin.Chunk._header.clone();
                    normals.ChunkDataStream.DataStreamType = DataStreamType::NORMALS;
                    normals.ChunkDataStream.Chunk.ChunkType = ChunkType::DataStream;
                    normals.ChunkDataStream.Chunk.ID = 6;
                    normals.Read(r);
                    unsafe { (*modelPtr).ChunkMap.insert(6, Chunk { ChunkType: ChunkType::DataStream, ID: 6, body: ChunkBody::ChunkDataStream_900(normals) }); }
                }
                DataStreamType::IVOTANGENTS => {
                    self.ChunkIvoSkin.Chunk._header.Offset = r.stream_position().unwrap() as u32;
                    let mut tangents = ChunkDataStream_900::new(numVertices);
                    tangents.ChunkDataStream.Chunk._model = self.ChunkIvoSkin.Chunk._model;
                    tangents.ChunkDataStream.Chunk._header = self.ChunkIvoSkin.Chunk._header.clone();
                    tangents.ChunkDataStream.DataStreamType = DataStreamType::TANGENTS;
                    tangents.ChunkDataStream.Chunk.ChunkType = ChunkType::DataStream;
                    tangents.ChunkDataStream.Chunk.ID = 7;
                    tangents.Read(r);
                    let tangentNormals = tangents.ChunkDataStream.Normals.clone();
                    unsafe { (*modelPtr).ChunkMap.insert(7, Chunk { ChunkType: ChunkType::DataStream, ID: 7, body: ChunkBody::ChunkDataStream_900(tangents) }); }
                    if !self.hasNormalsChunk {
                        let mut norms = ChunkDataStream_900::new(numVertices);
                        norms.ChunkDataStream.Chunk._model = self.ChunkIvoSkin.Chunk._model;
                        norms.ChunkDataStream.Chunk._header = self.ChunkIvoSkin.Chunk._header.clone();
                        norms.ChunkDataStream.Chunk.ChunkType = ChunkType::DataStream;
                        norms.ChunkDataStream.BytesPerElement = 4;
                        norms.ChunkDataStream.DataStreamType = DataStreamType::NORMALS;
                        norms.ChunkDataStream.Normals = tangentNormals;
                        norms.ChunkDataStream.Chunk.ID = 6;
                        unsafe { (*modelPtr).ChunkMap.insert(6, Chunk { ChunkType: ChunkType::DataStream, ID: 6, body: ChunkBody::ChunkDataStream_900(norms) }); }
                    }
                }
                DataStreamType::IVOBONEMAP => {
                    self.ChunkIvoSkin.Chunk._header.Offset = r.stream_position().unwrap() as u32;
                    let mut bonemap = ChunkDataStream_900::new(numVertices);
                    bonemap.ChunkDataStream.Chunk._model = self.ChunkIvoSkin.Chunk._model;
                    bonemap.ChunkDataStream.Chunk._header = self.ChunkIvoSkin.Chunk._header.clone();
                    bonemap.ChunkDataStream.DataStreamType = DataStreamType::BONEMAP;
                    bonemap.ChunkDataStream.Chunk.ChunkType = ChunkType::DataStream;
                    bonemap.ChunkDataStream.Chunk.ID = 8;
                    bonemap.Read(r);
                    unsafe { (*modelPtr).ChunkMap.insert(8, Chunk { ChunkType: ChunkType::DataStream, ID: 8, body: ChunkBody::ChunkDataStream_900(bonemap) }); }
                }
                _ => { let pos = r.stream_position().unwrap(); r.seek(SeekFrom::Start(pos + 4)).unwrap(); }
            }
        }
    }
}


#[derive(Clone)]
pub struct ChunkMesh {
    pub Chunk: ChunkBase,
    pub Flags1: i32,
    pub Flags2: i32,
    pub NumVertices: i32,
    pub NumIndices: i32,
    pub NumVertSubsets: i32,
    pub VertsAnimID: i32,
    pub MeshSubsetsData: i32,
    pub VerticesData: i32,
    pub NumBuffs: i32,
    pub NormalsData: i32,
    pub UVsData: i32,
    pub ColorsData: i32,
    pub Colors2Data: i32,
    pub IndicesData: i32,
    pub TangentsData: i32,
    pub ShCoeffsData: i32,
    pub ShapeDeformationData: i32,
    pub BoneMapData: i32,
    pub FaceMapData: i32,
    pub VertMatsData: i32,
    pub MeshPhysicsData: i32,
    pub VertsUVsData: i32,
    pub PhysicsData: [i32; 4],
    pub MinBound: Vector3,
    pub MaxBound: Vector3,
}
impl Default for ChunkMesh {
    fn default() -> Self {
        Self {
            Chunk: ChunkBase::default(),
            Flags1: 0, Flags2: 0, NumVertices: 0, NumIndices: 0, NumVertSubsets: 0, VertsAnimID: 0, MeshSubsetsData: 0,
            VerticesData: 0, NumBuffs: 0, NormalsData: 0, UVsData: 0, ColorsData: 0, Colors2Data: 0, IndicesData: 0,
            TangentsData: 0, ShCoeffsData: 0, ShapeDeformationData: 0, BoneMapData: 0, FaceMapData: 0, VertMatsData: 0,
            MeshPhysicsData: 0, VertsUVsData: 0, PhysicsData: [0; 4], MinBound: Vector3::default(), MaxBound: Vector3::default(),
        }
    }
}
impl ChunkMesh {
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}, Version: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID), self.Chunk.Version) }
    pub fn LogChunk(&self) {
        Log::info("*** START MESH CHUNK ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Chunk ID:            {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    MeshSubSetID:        {}", formatCenterI(self.MeshSubsetsData)));
        Log::info(&format!("    Vertex Datastream:   {}", formatCenterI(self.VerticesData)));
        Log::info(&format!("    Normals Datastream:  {}", formatCenterI(self.NormalsData)));
        Log::info(&format!("    UVs Datastream:      {}", formatCenterI(self.UVsData)));
        Log::info(&format!("    Indices Datastream:  {}", formatCenterI(self.IndicesData)));
        Log::info(&format!("    Tangents Datastream: {}", formatCenterI(self.TangentsData)));
        Log::info(&format!("    Mesh Physics Sbi:   {}", formatCenterI(self.MeshPhysicsData)));
        Log::info(&format!("    VertUVs:             {}", formatCenterI(self.VertsUVsData)));
        Log::info(&format!("    MinBound:            {:.7}, {:.7}, {:.7}", self.MinBound.X, self.MinBound.Y, self.MinBound.Z));
        Log::info(&format!("    MaxBound:            {:.7}, {:.7}, {:.7}", self.MaxBound.X, self.MaxBound.Y, self.MaxBound.Z));
        Log::info("*** END MESH CHUNK ***");
    }
}

#[derive(Clone, Default)]
pub struct ChunkMesh_800 { pub ChunkMesh: ChunkMesh }
impl ChunkMesh_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMesh.Chunk.Read(r);
        self.ChunkMesh.NumVertSubsets = 1;
        self.ChunkMesh.Chunk.SkipBytes(r, 8);
        self.ChunkMesh.NumVertices = r.readInt32().unwrap();
        self.ChunkMesh.NumIndices = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 4);
        self.ChunkMesh.MeshSubsetsData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 4);
        self.ChunkMesh.VerticesData = r.readInt32().unwrap();
        self.ChunkMesh.NormalsData = r.readInt32().unwrap();
        self.ChunkMesh.UVsData = r.readInt32().unwrap();
        self.ChunkMesh.ColorsData = r.readInt32().unwrap();
        self.ChunkMesh.Colors2Data = r.readInt32().unwrap();
        self.ChunkMesh.IndicesData = r.readInt32().unwrap();
        self.ChunkMesh.TangentsData = r.readInt32().unwrap();
        self.ChunkMesh.ShCoeffsData = r.readInt32().unwrap();
        self.ChunkMesh.ShapeDeformationData = r.readInt32().unwrap();
        self.ChunkMesh.BoneMapData = r.readInt32().unwrap();
        self.ChunkMesh.FaceMapData = r.readInt32().unwrap();
        self.ChunkMesh.VertMatsData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 16);
        for i in 0..4 {
            self.ChunkMesh.PhysicsData[i] = r.readInt32().unwrap();
            if self.ChunkMesh.PhysicsData[i] != 0 { self.ChunkMesh.MeshPhysicsData = self.ChunkMesh.PhysicsData[i]; }
        }
        self.ChunkMesh.MinBound = takeVec3(r);
        self.ChunkMesh.MaxBound = takeVec3(r);
    }
}

#[derive(Clone, Default)]
pub struct ChunkMesh_80000800 { pub ChunkMesh: ChunkMesh }
impl ChunkMesh_80000800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMesh.Chunk.Read(r);
        self.ChunkMesh.NumVertSubsets = 1;
        self.ChunkMesh.Chunk.SkipBytes(r, 8);
        self.ChunkMesh.NumVertices = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.NumIndices = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.Chunk.SkipBytes(r, 4);
        self.ChunkMesh.MeshSubsetsData = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.Chunk.SkipBytes(r, 4);
        self.ChunkMesh.VerticesData = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.NormalsData = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.UVsData = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.ColorsData = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.Colors2Data = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.IndicesData = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.TangentsData = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.ShCoeffsData = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.ShapeDeformationData = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.BoneMapData = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.FaceMapData = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.VertMatsData = swapI32(r.readInt32().unwrap());
        self.ChunkMesh.Chunk.SkipBytes(r, 16);
        for i in 0..4 {
            self.ChunkMesh.PhysicsData[i] = swapI32(r.readInt32().unwrap());
            if self.ChunkMesh.PhysicsData[i] != 0 { self.ChunkMesh.MeshPhysicsData = self.ChunkMesh.PhysicsData[i]; }
        }
        self.ChunkMesh.MinBound.X = swapF32(r.readSingle().unwrap());
        self.ChunkMesh.MinBound.Y = swapF32(r.readSingle().unwrap());
        self.ChunkMesh.MinBound.Z = swapF32(r.readSingle().unwrap());
        self.ChunkMesh.MaxBound.X = swapF32(r.readSingle().unwrap());
        self.ChunkMesh.MaxBound.Y = swapF32(r.readSingle().unwrap());
        self.ChunkMesh.MaxBound.Z = swapF32(r.readSingle().unwrap());
    }
}

#[derive(Clone, Default)]
pub struct ChunkMesh_801 { pub ChunkMesh: ChunkMesh }
impl ChunkMesh_801 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMesh.Chunk.Read(r);
        self.ChunkMesh.Flags1 = r.readInt32().unwrap();
        self.ChunkMesh.Flags2 = r.readInt32().unwrap();
        self.ChunkMesh.NumVertices = r.readInt32().unwrap();
        self.ChunkMesh.NumIndices = r.readInt32().unwrap();
        self.ChunkMesh.NumVertSubsets = r.readInt32().unwrap();
        self.ChunkMesh.MeshSubsetsData = r.readInt32().unwrap();
        self.ChunkMesh.VertsAnimID = r.readInt32().unwrap();
        self.ChunkMesh.VerticesData = r.readInt32().unwrap();
        self.ChunkMesh.NormalsData = r.readInt32().unwrap();
        self.ChunkMesh.UVsData = r.readInt32().unwrap();
        self.ChunkMesh.ColorsData = r.readInt32().unwrap();
        self.ChunkMesh.Colors2Data = r.readInt32().unwrap();
        self.ChunkMesh.IndicesData = r.readInt32().unwrap();
        self.ChunkMesh.TangentsData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 16);
        for i in 0..4 { self.ChunkMesh.PhysicsData[i] = r.readInt32().unwrap(); }
        self.ChunkMesh.VertsUVsData = r.readInt32().unwrap();
        self.ChunkMesh.ShCoeffsData = r.readInt32().unwrap();
        self.ChunkMesh.ShapeDeformationData = r.readInt32().unwrap();
        self.ChunkMesh.BoneMapData = r.readInt32().unwrap();
        self.ChunkMesh.FaceMapData = r.readInt32().unwrap();
        self.ChunkMesh.MinBound = takeVec3(r);
        self.ChunkMesh.MaxBound = takeVec3(r);
    }
}

#[derive(Clone, Default)]
pub struct ChunkMesh_802 { pub ChunkMesh: ChunkMesh }
impl ChunkMesh_802 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMesh.Chunk.Read(r);
        self.ChunkMesh.Flags1 = r.readInt32().unwrap();
        self.ChunkMesh.Flags2 = r.readInt32().unwrap();
        self.ChunkMesh.NumVertices = r.readInt32().unwrap();
        self.ChunkMesh.NumIndices = r.readInt32().unwrap();
        self.ChunkMesh.NumVertSubsets = r.readInt32().unwrap();
        self.ChunkMesh.MeshSubsetsData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 4);
        self.ChunkMesh.VerticesData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 28);
        self.ChunkMesh.NormalsData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 28);
        self.ChunkMesh.UVsData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 28);
        self.ChunkMesh.ColorsData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 28);
        self.ChunkMesh.Colors2Data = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 28);
        self.ChunkMesh.IndicesData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 28);
        self.ChunkMesh.TangentsData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 28);
        self.ChunkMesh.Chunk.SkipBytes(r, 16);
        for i in 0..4 { self.ChunkMesh.PhysicsData[i] = r.readInt32().unwrap(); }
        self.ChunkMesh.VertsUVsData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 28);
        self.ChunkMesh.ShCoeffsData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 28);
        self.ChunkMesh.ShapeDeformationData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 28);
        self.ChunkMesh.BoneMapData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 28);
        self.ChunkMesh.FaceMapData = r.readInt32().unwrap();
        self.ChunkMesh.Chunk.SkipBytes(r, 28);
        self.ChunkMesh.Chunk.SkipBytes(r, 16);
        self.ChunkMesh.Chunk.SkipBytes(r, 96);
        self.ChunkMesh.MinBound = takeVec3(r);
        self.ChunkMesh.MaxBound = takeVec3(r);
    }
}

#[derive(Clone, Default)]
pub struct ChunkMesh_900 { pub ChunkMesh: ChunkMesh }
impl ChunkMesh_900 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMesh.Chunk.Read(r);
        self.ChunkMesh.Flags1 = 0;
        self.ChunkMesh.Flags2 = r.readInt32().unwrap();
        self.ChunkMesh.NumVertices = r.readInt32().unwrap();
        self.ChunkMesh.NumIndices = r.readInt32().unwrap();
        self.ChunkMesh.NumVertSubsets = r.readUInt32().unwrap() as i32;
        self.ChunkMesh.Chunk.SkipBytes(r, 4);
        self.ChunkMesh.MinBound = takeVec3(r);
        self.ChunkMesh.MaxBound = takeVec3(r);
        self.ChunkMesh.Chunk.ID = 2;
        self.ChunkMesh.IndicesData = 4;
        self.ChunkMesh.VertsUVsData = 5;
        self.ChunkMesh.NormalsData = 6;
        self.ChunkMesh.TangentsData = 7;
        self.ChunkMesh.BoneMapData = 8;
        self.ChunkMesh.ColorsData = 9;
    }
}

#[derive(Clone, Default)]
pub struct ChunkMeshMorphTargets { pub Chunk: ChunkBase, pub ChunkIDMesh: u32, pub NumMorphVertices: i32 }
impl ChunkMeshMorphTargets {
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}, Version: {}, Chunk ID Mesh: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID), self.Chunk.Version, self.ChunkIDMesh) }
    pub fn LogChunk(&self) {
        Log::info("*** START MorphTargets Chunk ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    Chunk ID Mesh:       {}", formatCenter(self.ChunkIDMesh)));
    }
}
#[derive(Clone, Default)]
pub struct ChunkMeshMorphTargets_800 { pub ChunkMeshMorphTargets: ChunkMeshMorphTargets }
impl ChunkMeshMorphTargets_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMeshMorphTargets.Chunk.Read(r);
        // TODO: Implement ChunkMeshMorphTargets ver 0x801.
    }
}

#[derive(Clone, Default)]
pub struct ChunkMeshPhysicsData {
    pub Chunk: ChunkBase,
    pub PhysicsDataSize: i32,
    pub Flags: i32,
    pub TetrahedraDataSize: i32,
    pub TetrahedraID: i32,
    pub Tetrahedra: Option<ChunkDataStream>,
    pub Reserved1: u32,
    pub Reserved2: u32,
    pub physicsData: PhysicsData,
    pub TetrahedraData: Option<Vec<u8>>,
}
impl ChunkMeshPhysicsData {
    pub fn LogChunk(&self) {
        Log::info("*** START CompiledBone Chunk ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.PhysicsDataSize)));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.TetrahedraDataSize)));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.TetrahedraID)));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
    }
}
#[derive(Clone, Default)]
pub struct ChunkMeshPhysicsData_800 { pub ChunkMeshPhysicsData: ChunkMeshPhysicsData }
impl ChunkMeshPhysicsData_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMeshPhysicsData.Chunk.Read(r);
        // TODO: Implement ChunkMeshPhysicsData ver 0x800.
    }
}
#[derive(Clone, Default)]
pub struct ChunkMeshPhysicsData_80000800 { pub ChunkMeshPhysicsData: ChunkMeshPhysicsData }
impl ChunkMeshPhysicsData_80000800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMeshPhysicsData.Chunk.Read(r);
        // TODO: Implement ChunkMeshPhysicsData ver 0x800.
    }
}


#[derive(Clone, Default)]
pub struct ChunkMeshSubsets {
    pub Chunk: ChunkBase,
    pub Flags: u32,
    pub NumMeshSubset: i32,
    pub MeshSubsets: Option<Vec<MeshSubset>>,
    pub NumberOfBoneIDs: i32,
    pub BoneIDs: Option<Vec<u16>>,
}
impl ChunkMeshSubsets {
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}, Version: {}, Number of Mesh Subsets: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID), self.Chunk.Version, self.NumMeshSubset) }
    pub fn LogChunk(&self) {
        Log::info("*** START MESH SUBSET CHUNK ***");
        Log::info("    ChunkType:       {ChunkType}");
        Log::info("    Mesh SubSet ID:  {ID:Center}");
        Log::info("    Number of Mesh Subsets: {NumMeshSubset}");
        let subsets = self.MeshSubsets.as_ref().expect("MeshSubsets");
        for i in 0..self.NumMeshSubset as usize {
            Log::info(&format!("        ** Mesh Subset:          {i}"));
            Log::info(&format!("           First Index:          {}", subsets[i].FirstIndex));
            Log::info(&format!("           Number of Indices:    {}", subsets[i].NumIndices));
            Log::info(&format!("           First Vertex:         {}", subsets[i].FirstVertex));
            Log::info(&format!("           Number of Vertices:   {}  (next will be {})", subsets[i].NumVertices, subsets[i].NumVertices + subsets[i].FirstVertex));
            Log::info(&format!("           B_Material ID:          {}", subsets[i].MatID));
            Log::info(&format!("           Radius:               {}", subsets[i].Radius));
            Log::info(&format!("           Center:   {},{},{}", subsets[i].Center.X, subsets[i].Center.Y, subsets[i].Center.Z));
            Log::info(&format!("        ** Mesh Subset {i} End"));
        }
        Log::info("*** END MESH SUBSET CHUNK ***");
    }
}

#[derive(Clone, Default)]
pub struct ChunkMeshSubsets_800 { pub ChunkMeshSubsets: ChunkMeshSubsets }
impl ChunkMeshSubsets_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMeshSubsets.Chunk.Read(r);
        self.ChunkMeshSubsets.Flags = r.readUInt32().unwrap();
        self.ChunkMeshSubsets.NumMeshSubset = r.readUInt32().unwrap() as i32;
        self.ChunkMeshSubsets.Chunk.SkipBytes(r, 8);
        let mut subsets = vec![MeshSubset::default(); self.ChunkMeshSubsets.NumMeshSubset.max(0) as usize];
        for i in 0..subsets.len() {
            subsets[i].FirstIndex = r.readUInt32().unwrap() as i32;
            subsets[i].NumIndices = r.readUInt32().unwrap() as i32;
            subsets[i].FirstVertex = r.readUInt32().unwrap() as i32;
            subsets[i].NumVertices = r.readUInt32().unwrap() as i32;
            subsets[i].MatID = r.readUInt32().unwrap();
            subsets[i].Radius = r.readSingle().unwrap();
            subsets[i].Center.X = r.readSingle().unwrap();
            subsets[i].Center.Y = r.readSingle().unwrap();
            subsets[i].Center.Z = r.readSingle().unwrap();
        }
        self.ChunkMeshSubsets.MeshSubsets = Some(subsets);
    }
}

#[derive(Clone, Default)]
pub struct ChunkMeshSubsets_800000800 { pub ChunkMeshSubsets: ChunkMeshSubsets }
impl ChunkMeshSubsets_800000800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMeshSubsets.Chunk.Read(r);
        self.ChunkMeshSubsets.Flags = swapU32(r.readUInt32().unwrap());
        self.ChunkMeshSubsets.NumMeshSubset = swapU32(r.readUInt32().unwrap()) as i32;
        self.ChunkMeshSubsets.Chunk.SkipBytes(r, 8);
        let mut subsets = vec![MeshSubset::default(); self.ChunkMeshSubsets.NumMeshSubset.max(0) as usize];
        for i in 0..subsets.len() {
            subsets[i].FirstIndex = swapU32(r.readUInt32().unwrap()) as i32;
            subsets[i].NumIndices = swapU32(r.readUInt32().unwrap()) as i32;
            subsets[i].FirstVertex = swapU32(r.readUInt32().unwrap()) as i32;
            subsets[i].NumVertices = swapU32(r.readUInt32().unwrap()) as i32;
            subsets[i].MatID = swapU32(r.readUInt32().unwrap());
            subsets[i].Radius = swapF32(r.readSingle().unwrap());
            subsets[i].Center.X = swapF32(r.readSingle().unwrap());
            subsets[i].Center.Y = swapF32(r.readSingle().unwrap());
            subsets[i].Center.Z = swapF32(r.readSingle().unwrap());
        }
        self.ChunkMeshSubsets.MeshSubsets = Some(subsets);
    }
}

#[derive(Clone)]
pub struct ChunkMeshSubsets_900 { pub ChunkMeshSubsets: ChunkMeshSubsets }
impl Default for ChunkMeshSubsets_900 {
    fn default() -> Self { Self { ChunkMeshSubsets: ChunkMeshSubsets::default() } }
}
impl ChunkMeshSubsets_900 {
    pub fn new(numMeshSubset: i32) -> Self {
        let mut chunk = Self::default();
        chunk.ChunkMeshSubsets.NumMeshSubset = numMeshSubset;
        chunk
    }
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMeshSubsets.Chunk.Read(r);
        let mut subsets = vec![MeshSubset::default(); self.ChunkMeshSubsets.NumMeshSubset.max(0) as usize];
        for i in 0..subsets.len() {
            subsets[i].MatID = r.readInt32().unwrap() as u32;
            subsets[i].FirstIndex = r.readInt32().unwrap();
            subsets[i].NumIndices = r.readInt32().unwrap();
            subsets[i].FirstVertex = r.readInt32().unwrap();
            subsets[i].NumVertices = r.readInt32().unwrap();
            subsets[i].Radius = r.readSingle().unwrap();
            subsets[i].Center = takeVec3(r);
            self.ChunkMeshSubsets.Chunk.SkipBytes(r, 12);
        }
        self.ChunkMeshSubsets.MeshSubsets = Some(subsets);
    }
}

#[derive(Clone, Default)]
pub struct ChunkMtlName {
    pub Chunk: ChunkBase,
    pub MatType: MtlNameType,
    pub Name: Option<String>,
    pub PhysicsType: Option<Vec<MtlNamePhysicsType>>,
    pub NumChildren: i32,
    pub ChildIDs: Option<Vec<u32>>,
    pub NFlags2: u32,
}
impl ChunkMtlName {
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}, B_Material Name: {}, Number of Children: {}, B_Material Type: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID), self.Name.as_deref().unwrap_or(""), self.NumChildren, self.MatType.0) }
    pub fn LogChunk(&self) {
        Log::info("*** START MATERIAL NAMES ***");
        Log::info(&format!("    ChunkType:           {} ({})", self.Chunk.ChunkType.0, formatCenter(self.Chunk.ChunkType.0)));
        Log::info(&format!("    B_Material Name:       {}", self.Name.as_deref().unwrap_or("")));
        Log::info(&format!("    B_Material ID:         {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    Version:             {}", formatCenter(self.Chunk.Version)));
        Log::info(&format!("    Number of Children:  {}", self.NumChildren));
        Log::info(&format!("    B_Material Type:       {} ({})", self.MatType.0, formatCenter(self.MatType.0)));
        for physicsType in self.PhysicsType.as_ref().expect("PhysicsType") { Log::info(&format!("    Physics Type:        {} ({})", physicsType.0, formatCenter(physicsType.0))); }
        Log::info("*** END MATERIAL NAMES ***");
    }
}

#[derive(Clone, Default)]
pub struct ChunkMtlName_744 { pub ChunkMtlName: ChunkMtlName }
impl ChunkMtlName_744 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMtlName.Chunk.Read(r);
        self.ChunkMtlName.Name = Some(readFW(r, 128));
        self.ChunkMtlName.NumChildren = r.readUInt32().unwrap() as i32;
        self.ChunkMtlName.MatType = if self.ChunkMtlName.NumChildren == 0 { MtlNameType::Single } else { MtlNameType::Library };
        let mut physics = vec![MtlNamePhysicsType::default(); self.ChunkMtlName.NumChildren.max(0) as usize];
        for i in 0..physics.len() { physics[i] = MtlNamePhysicsType(r.readUInt32().unwrap()); }
        self.ChunkMtlName.PhysicsType = Some(physics);
    }
}

#[derive(Clone, Default)]
pub struct ChunkMtlName_800 { pub ChunkMtlName: ChunkMtlName }
impl ChunkMtlName_800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMtlName.Chunk.Read(r);
        self.ChunkMtlName.MatType = MtlNameType(r.readUInt32().unwrap());
        self.ChunkMtlName.NFlags2 = r.readUInt32().unwrap();
        self.ChunkMtlName.Name = Some(readFW(r, 128));
        self.ChunkMtlName.PhysicsType = Some(vec![MtlNamePhysicsType(r.readUInt32().unwrap())]);
        self.ChunkMtlName.NumChildren = r.readUInt32().unwrap() as i32;
        self.ChunkMtlName.ChildIDs = Some(readU32Array(r, self.ChunkMtlName.NumChildren));
        self.ChunkMtlName.Chunk.SkipBytes(r, 32);
    }
}

#[derive(Clone, Default)]
pub struct ChunkMtlName_80000800 { pub ChunkMtlName: ChunkMtlName }
impl ChunkMtlName_80000800 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMtlName.Chunk.Read(r);
        self.ChunkMtlName.MatType = MtlNameType(swapU32(r.readUInt32().unwrap()));
        self.ChunkMtlName.NFlags2 = swapU32(r.readUInt32().unwrap());
        self.ChunkMtlName.Name = Some(readFW(r, 128));
        self.ChunkMtlName.PhysicsType = Some(vec![MtlNamePhysicsType(swapU32(r.readUInt32().unwrap()))]);
        self.ChunkMtlName.NumChildren = swapU32(r.readUInt32().unwrap()) as i32;
        let mut childIDs = vec![0u32; self.ChunkMtlName.NumChildren.max(0) as usize];
        for i in 0..childIDs.len() { childIDs[i] = swapU32(r.readUInt32().unwrap()); }
        self.ChunkMtlName.ChildIDs = Some(childIDs);
        self.ChunkMtlName.Chunk.SkipBytes(r, 32);
    }
}

#[derive(Clone, Default)]
pub struct ChunkMtlName_802 { pub ChunkMtlName: ChunkMtlName }
impl ChunkMtlName_802 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMtlName.Chunk.Read(r);
        self.ChunkMtlName.Name = Some(readFW(r, 128));
        self.ChunkMtlName.NumChildren = r.readUInt32().unwrap() as i32;
        self.ChunkMtlName.MatType = if self.ChunkMtlName.NumChildren == 0 { MtlNameType::Single } else { MtlNameType::Library };
        let mut physics = vec![MtlNamePhysicsType::default(); self.ChunkMtlName.NumChildren.max(0) as usize];
        for i in 0..physics.len() { physics[i] = MtlNamePhysicsType(r.readUInt32().unwrap()); }
        self.ChunkMtlName.PhysicsType = Some(physics);
    }
}

#[derive(Clone, Default)]
pub struct ChunkMtlName_900 { pub ChunkMtlName: ChunkMtlName }
impl ChunkMtlName_900 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkMtlName.Chunk.Read(r);
        self.ChunkMtlName.Name = Some(readFW(r, 128));
        self.ChunkMtlName.NumChildren = 0;
    }
}


pub struct ChunkNode {
    pub Chunk: ChunkBase,
    pub _model: Option<*mut Model>,
    pub VERTEX_SCALE: f32,
    pub Name: Option<String>,
    pub ObjectNodeID: i32,
    pub ParentNodeID: i32,
    pub __NumChildren: i32,
    pub MatID: i32,
    pub IsGroupHead: bool,
    pub IsGroupMember: bool,
    pub Transform: Matrix4x4,
    pub Pos: Vector3,
    pub Rot: Quaternion,
    pub Scale: Vector3,
    pub PosCtrlID: i32,
    pub RotCtrlID: i32,
    pub SclCtrlID: i32,
    pub Properties: Option<String>,
    pub ID: i32,
    pub ChunkType: ChunkType,
    _parentNode: Option<Rc<RefCell<ChunkNode>>>,
    pub ParentNode: Option<Rc<RefCell<ChunkNode>>>,
    pub ChildNodes: Option<Vec<Rc<RefCell<ChunkNode>>>>,
    _objectChunk: Option<*const Chunk>,
}
impl Default for ChunkNode {
    fn default() -> Self {
        Self {
            Chunk: ChunkBase::default(),
            _model: None,
            VERTEX_SCALE: 1.0 / 100.0,
            Name: None,
            ObjectNodeID: 0,
            ParentNodeID: 0,
            __NumChildren: 0,
            MatID: 0,
            IsGroupHead: false,
            IsGroupMember: false,
            Transform: Matrix4x4::default(),
            Pos: Vector3::default(),
            Rot: Quaternion::default(),
            Scale: Vector3::default(),
            PosCtrlID: 0,
            RotCtrlID: 0,
            SclCtrlID: 0,
            Properties: None,
            ID: 0,
            ChunkType: ChunkType::Any,
            _parentNode: None,
            ParentNode: None,
            ChildNodes: None,
            _objectChunk: None,
        }
    }
}
impl Clone for ChunkNode {
    fn clone(&self) -> Self {
        Self {
            Chunk: self.Chunk.clone(),
            _model: self._model,
            VERTEX_SCALE: self.VERTEX_SCALE,
            Name: self.Name.clone(),
            ObjectNodeID: self.ObjectNodeID,
            ParentNodeID: self.ParentNodeID,
            __NumChildren: self.__NumChildren,
            MatID: self.MatID,
            IsGroupHead: self.IsGroupHead,
            IsGroupMember: self.IsGroupMember,
            Transform: self.Transform,
            Pos: self.Pos,
            Rot: self.Rot,
            Scale: self.Scale,
            PosCtrlID: self.PosCtrlID,
            RotCtrlID: self.RotCtrlID,
            SclCtrlID: self.SclCtrlID,
            Properties: self.Properties.clone(),
            ID: self.ID,
            ChunkType: self.ChunkType,
            _parentNode: self._parentNode.clone(),
            ParentNode: self.ParentNode.clone(),
            ChildNodes: self.ChildNodes.clone(),
            _objectChunk: self._objectChunk,
        }
    }
}
impl ChunkNode {
    pub fn LocalTransform(&self) -> Matrix4x4 { self.Transform.Transpose() }
    pub fn getParentNode(&mut self) -> Option<Rc<RefCell<ChunkNode>>> {
        if self.ParentNodeID == !0 { return None; }
        if self._parentNode.is_none() {
            let model = unsafe { &mut *self._model.expect("_model") };
            self._parentNode = model.ChunkMap.get(&self.ParentNodeID).and_then(|node| node.asChunkNode()).or_else(|| model.RootNode.clone());
        }
        self.ParentNode = self._parentNode.clone();
        self._parentNode.clone()
    }
    pub fn setParentNode(&mut self, value: Option<Rc<RefCell<ChunkNode>>>) {
        self.ParentNodeID = value.as_ref().map(|v| v.borrow().ID).unwrap_or(!0);
        self._parentNode = value.clone();
        self.ParentNode = value;
    }
    pub fn ObjectChunk(&mut self) -> Option<&Chunk> {
        if self._objectChunk.is_none() {
            let model = unsafe { &*self._model.expect("_model") };
            // C# `ChunkMap.TryGetValue(ObjectNodeID, out _objectChunk)`. `Chunk` is not `Clone`.
            self._objectChunk = model.ChunkMap.get(&self.ObjectNodeID).map(|chunk| chunk as *const Chunk);
        }
        self._objectChunk.map(|chunk| unsafe { &*chunk })
    }
    pub fn setObjectChunk(&mut self, value: Option<*const Chunk>) { self._objectChunk = value; }
    pub fn AllChildNodes(&mut self) -> Option<Vec<Rc<RefCell<ChunkNode>>>> {
        if self.__NumChildren == 0 { return None; }
        let model = unsafe { &mut *self._model.expect("_model") };
        let id = self.ID;
        Some(model.NodeMap().values().filter(|a| a.borrow().ParentNodeID == id).cloned().collect())
    }
    pub fn LogChunk(&self) {
        Log::info("*** START Node Chunk ***");
        Log::info(&format!("    ChunkType:           {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Node ID:             {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    Node Name:           {}", self.Name.as_deref().unwrap_or("")));
        Log::info(&format!("    B_Object ID:           {}", formatCenterI(self.ObjectNodeID)));
        Log::info(&format!("    Parent ID:           {}", formatCenterI(self.ParentNodeID)));
        Log::info(&format!("    Number of Children:  {}", self.__NumChildren));
        Log::info(&format!("    B_Material ID:         {}", formatCenterI(self.MatID)));
        Log::info(&format!("    Center:            {:.7}   {:.7}   {:.7}", self.Pos.X, self.Pos.Y, self.Pos.Z));
        Log::info(&format!("    Scale:               {:.7}   {:.7}   {:.7}", self.Scale.X, self.Scale.Y, self.Scale.Z));
        Log::info(&format!("    Transformation:      {:.7}  {:.7}  {:.7}  {:.7}", self.Transform.M11, self.Transform.M12, self.Transform.M13, self.Transform.M14));
        Log::info(&format!("                         {:.7}  {:.7}  {:.7}  {:.7}", self.Transform.M21, self.Transform.M22, self.Transform.M23, self.Transform.M24));
        Log::info(&format!("                         {:.7}  {:.7}  {:.7}  {:.7}", self.Transform.M31, self.Transform.M32, self.Transform.M33, self.Transform.M34));
        Log::info(&format!("                         {:.7}  {:.7}  {:.7}  {:.7}", self.Transform.M41 / 100.0, self.Transform.M42 / 100.0, self.Transform.M43 / 100.0, self.Transform.M44));
        //Log::info($"    Transform_sum:       {TransformSoFar.X:F7}  {TransformSoFar.Y:F7}  {TransformSoFar.Z:F7}");
        //Log::info($"    Rotation_sum:");
        //RotSoFar.LogMatrix3x3();
        Log::info("*** END Node Chunk ***");
    }
}

//#if false
//    public Vector3 TransformSoFar => ParentNode != null
//        ? ParentNode.TransformSoFar + Transform.GetTranslation()
//        : Transform.GetTranslation();
//
//    public Matrix3x3 RotSoFar => ParentNode != null
//        ? Transform.GetRotation() * ParentNode.RotSoFar
//        : _model.RootNode.Transform.GetRotation();
//
//    public Vector3 GetTransform(Vector3 transform)
//    {
//        var vec3 = transform;
//        vec3 = RotSoFar * vec3;
//        vec3 += TransformSoFar;
//        return vec3;
//    }
//#endif

fn readNodeTransform<R: Read + Seek>(r: &mut R, scale: f32, swap: bool) -> Matrix4x4 {
    let mut transform = if swap {
        Matrix4x4 {
            M11: swapF32(r.readSingle().unwrap()), M12: swapF32(r.readSingle().unwrap()), M13: swapF32(r.readSingle().unwrap()), M14: swapF32(r.readSingle().unwrap()),
            M21: swapF32(r.readSingle().unwrap()), M22: swapF32(r.readSingle().unwrap()), M23: swapF32(r.readSingle().unwrap()), M24: swapF32(r.readSingle().unwrap()),
            M31: swapF32(r.readSingle().unwrap()), M32: swapF32(r.readSingle().unwrap()), M33: swapF32(r.readSingle().unwrap()), M34: swapF32(r.readSingle().unwrap()),
            M41: swapF32(r.readSingle().unwrap()) * scale, M42: swapF32(r.readSingle().unwrap()) * scale, M43: swapF32(r.readSingle().unwrap()) * scale, M44: swapF32(r.readSingle().unwrap()),
        }
    } else {
        Matrix4x4 {
            M11: r.readSingle().unwrap(), M12: r.readSingle().unwrap(), M13: r.readSingle().unwrap(), M14: r.readSingle().unwrap(),
            M21: r.readSingle().unwrap(), M22: r.readSingle().unwrap(), M23: r.readSingle().unwrap(), M24: r.readSingle().unwrap(),
            M31: r.readSingle().unwrap(), M32: r.readSingle().unwrap(), M33: r.readSingle().unwrap(), M34: r.readSingle().unwrap(),
            M41: r.readSingle().unwrap() * scale, M42: r.readSingle().unwrap() * scale, M43: r.readSingle().unwrap() * scale, M44: r.readSingle().unwrap(),
        }
    };
    transform.M14 = 0.0; transform.M24 = 0.0; transform.M34 = 0.0;
    transform.M44 = 1.0;
    transform
}

fn syncNodeFields(node: &mut ChunkNode) {
    node.ID = node.Chunk.ID;
    node.ChunkType = node.Chunk.ChunkType;
    node._model = node.Chunk._model;
}

#[derive(Clone)]
pub struct ChunkNode_80000823 { pub ChunkNode: ChunkNode, pub shared: Rc<RefCell<ChunkNode>> }
impl Default for ChunkNode_80000823 {
    fn default() -> Self { Self { ChunkNode: ChunkNode::default(), shared: Rc::new(RefCell::new(ChunkNode::default())) } }
}
impl ChunkNode_80000823 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkNode.Chunk.Read(r);
        self.ChunkNode.Name = Some(readFW(r, 64));
        if self.ChunkNode.Name.as_deref().unwrap_or("").is_empty() { self.ChunkNode.Name = Some("unknown".to_string()); }
        self.ChunkNode.ObjectNodeID = swapI32(r.readInt32().unwrap());
        self.ChunkNode.ParentNodeID = swapI32(r.readInt32().unwrap());
        self.ChunkNode.__NumChildren = swapI32(r.readInt32().unwrap());
        self.ChunkNode.MatID = swapI32(r.readInt32().unwrap());
        self.ChunkNode.Chunk.SkipBytes(r, 4);
        self.ChunkNode.Transform = readNodeTransform(r, self.ChunkNode.VERTEX_SCALE, true);
        self.ChunkNode.Pos = Vector3 {
            X: swapF32(r.readSingle().unwrap()) * self.ChunkNode.VERTEX_SCALE,
            Y: swapF32(r.readSingle().unwrap()) * self.ChunkNode.VERTEX_SCALE,
            Z: swapF32(r.readSingle().unwrap()) * self.ChunkNode.VERTEX_SCALE,
        };
        self.ChunkNode.Rot = Quaternion {
            X: swapF32(r.readSingle().unwrap()),
            Y: swapF32(r.readSingle().unwrap()),
            Z: swapF32(r.readSingle().unwrap()),
            W: swapF32(r.readSingle().unwrap()),
        };
        self.ChunkNode.Scale = Vector3 {
            X: swapF32(r.readSingle().unwrap()),
            Y: swapF32(r.readSingle().unwrap()),
            Z: swapF32(r.readSingle().unwrap()),
        };
        self.ChunkNode.PosCtrlID = swapI32(r.readInt32().unwrap());
        self.ChunkNode.RotCtrlID = swapI32(r.readInt32().unwrap());
        self.ChunkNode.SclCtrlID = swapI32(r.readInt32().unwrap());
        self.ChunkNode.Properties = Some(readL32W(r));
        syncNodeFields(&mut self.ChunkNode);
    }
}

#[derive(Clone)]
pub struct ChunkNode_823 {
    pub ChunkNode: ChunkNode,
    pub shared: Rc<RefCell<ChunkNode>>,
    pub Name: Option<String>,
    pub ObjectNodeID: i32,
    pub ParentNodeID: i32,
    pub __NumChildren: i32,
    pub MatID: i32,
    pub Transform: Matrix4x4,
    pub ChunkType: ChunkType,
    pub ID: i32,
}
impl Default for ChunkNode_823 {
    fn default() -> Self {
        Self {
            ChunkNode: ChunkNode::default(),
            shared: Rc::new(RefCell::new(ChunkNode::default())),
            Name: None, ObjectNodeID: 0, ParentNodeID: 0, __NumChildren: 0, MatID: 0,
            Transform: Matrix4x4::default(), ChunkType: ChunkType::Any, ID: 0,
        }
    }
}
impl ChunkNode_823 {
    pub fn intoChunkNode(self) -> ChunkNode {
        let mut node = self.ChunkNode;
        node.Name = self.Name;
        node.ObjectNodeID = self.ObjectNodeID;
        node.ParentNodeID = self.ParentNodeID;
        node.__NumChildren = self.__NumChildren;
        node.MatID = self.MatID;
        node.Transform = self.Transform;
        node.ChunkType = self.ChunkType;
        node.ID = self.ID;
        node.Chunk.ChunkType = self.ChunkType;
        node.Chunk.ID = self.ID;
        node
    }
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkNode.Chunk.Read(r);
        self.ChunkNode.Name = Some(readFW(r, 64));
        if self.ChunkNode.Name.as_deref().unwrap_or("").is_empty() { self.ChunkNode.Name = Some("unknown".to_string()); }
        self.ChunkNode.ObjectNodeID = r.readInt32().unwrap();
        self.ChunkNode.ParentNodeID = r.readInt32().unwrap();
        self.ChunkNode.__NumChildren = r.readInt32().unwrap();
        self.ChunkNode.MatID = r.readInt32().unwrap();
        self.ChunkNode.Chunk.SkipBytes(r, 4);
        self.ChunkNode.Transform = readNodeTransform(r, self.ChunkNode.VERTEX_SCALE, false);
        self.ChunkNode.Pos = takeVec3(r).scale(self.ChunkNode.VERTEX_SCALE);
        self.ChunkNode.Rot = takeQuat(r);
        self.ChunkNode.Scale = takeVec3(r);
        self.ChunkNode.PosCtrlID = r.readInt32().unwrap();
        self.ChunkNode.RotCtrlID = r.readInt32().unwrap();
        self.ChunkNode.SclCtrlID = r.readInt32().unwrap();
        self.ChunkNode.Properties = Some(readL32W(r));
        syncNodeFields(&mut self.ChunkNode);
        self.Name = self.ChunkNode.Name.clone();
        self.ObjectNodeID = self.ChunkNode.ObjectNodeID;
        self.ParentNodeID = self.ChunkNode.ParentNodeID;
        self.__NumChildren = self.ChunkNode.__NumChildren;
        self.MatID = self.ChunkNode.MatID;
        self.Transform = self.ChunkNode.Transform;
        self.ChunkType = self.ChunkNode.ChunkType;
        self.ID = self.ChunkNode.ID;
    }
}

#[derive(Clone)]
pub struct ChunkNode_824 { pub ChunkNode: ChunkNode, pub shared: Rc<RefCell<ChunkNode>> }
impl Default for ChunkNode_824 {
    fn default() -> Self { Self { ChunkNode: ChunkNode::default(), shared: Rc::new(RefCell::new(ChunkNode::default())) } }
}
impl ChunkNode_824 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkNode.Chunk.Read(r);
        self.ChunkNode.Name = Some(readFW(r, 64));
        if self.ChunkNode.Name.as_deref().unwrap_or("").is_empty() { self.ChunkNode.Name = Some("unknown".to_string()); }
        self.ChunkNode.ObjectNodeID = r.readInt32().unwrap();
        self.ChunkNode.ParentNodeID = r.readInt32().unwrap();
        self.ChunkNode.__NumChildren = r.readInt32().unwrap();
        self.ChunkNode.MatID = r.readInt32().unwrap();
        self.ChunkNode.Chunk.SkipBytes(r, 4);
        self.ChunkNode.Transform = readNodeTransform(r, self.ChunkNode.VERTEX_SCALE, false);
        self.ChunkNode.Pos = takeVec3(r).scale(self.ChunkNode.VERTEX_SCALE);
        self.ChunkNode.Rot = takeQuat(r);
        self.ChunkNode.Scale = takeVec3(r);
        self.ChunkNode.PosCtrlID = r.readInt32().unwrap();
        self.ChunkNode.RotCtrlID = r.readInt32().unwrap();
        self.ChunkNode.SclCtrlID = r.readInt32().unwrap();
        self.ChunkNode.Properties = Some(readL32W(r));
        syncNodeFields(&mut self.ChunkNode);
    }
}


#[derive(Clone, Default)]
pub struct ChunkSceneProp {
    pub Chunk: ChunkBase,
    pub NumProps: i32,
    pub PropKey: Option<Vec<String>>,
    pub PropValue: Option<Vec<String>>,
}
impl ChunkSceneProp {
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}, Version: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID), self.Chunk.Version) }
    pub fn LogChunk(&self) {
        Log::info("*** START SceneProp Chunk ***");
        Log::info(&format!("    ChunkType:   {}", self.Chunk.ChunkType.0));
        Log::info(&format!("    Version:     {}", formatCenter(self.Chunk.Version)));
        Log::info(&format!("    ID:          {}", formatCenterI(self.Chunk.ID)));
        let keys = self.PropKey.as_ref().expect("PropKey");
        let values = self.PropValue.as_ref().expect("PropValue");
        for i in 0..self.NumProps as usize { Log::info(&format!("{:>30}{:>20}", keys[i], values[i])); }
        Log::info("*** END SceneProp Chunk ***");
    }
}
#[derive(Clone, Default)]
pub struct ChunkSceneProp_744 { pub ChunkSceneProp: ChunkSceneProp }
impl ChunkSceneProp_744 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkSceneProp.Chunk.Read(r);
        self.ChunkSceneProp.NumProps = r.readUInt32().unwrap() as i32;
        let mut keys = vec![String::new(); self.ChunkSceneProp.NumProps.max(0) as usize];
        let mut values = vec![String::new(); self.ChunkSceneProp.NumProps.max(0) as usize];
        for i in 0..keys.len() { keys[i] = readFW(r, 32); values[i] = readFW(r, 64); }
        self.ChunkSceneProp.PropKey = Some(keys);
        self.ChunkSceneProp.PropValue = Some(values);
    }
}

#[derive(Clone, Default)]
pub struct ChunkSourceInfo {
    pub Chunk: ChunkBase,
    pub SourceFile: Option<String>,
    pub Date: Option<String>,
    pub Author: Option<String>,
}
impl ChunkSourceInfo {
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}, Sourcefile: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID), self.SourceFile.as_deref().unwrap_or("")) }
    pub fn LogChunk(&self) {
        Log::info("*** SOURCE INFO CHUNK ***");
        Log::info(&format!("    ID: {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    Sourcefile: {}.", self.SourceFile.as_deref().unwrap_or("")));
        Log::info(&format!("    Date:       {}.", self.Date.as_deref().unwrap_or("")));
        Log::info(&format!("    Author:     {}.", self.Author.as_deref().unwrap_or("")));
        Log::info("*** END SOURCE INFO CHUNK ***");
    }
}
#[derive(Clone, Default)]
pub struct ChunkSourceInfo_0 { pub ChunkSourceInfo: ChunkSourceInfo }
impl ChunkSourceInfo_0 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkSourceInfo.Chunk.ChunkType = self.ChunkSourceInfo.Chunk._header.ChunkType;
        self.ChunkSourceInfo.Chunk.Version = self.ChunkSourceInfo.Chunk._header.Version;
        self.ChunkSourceInfo.Chunk.Offset = self.ChunkSourceInfo.Chunk._header.Offset;
        self.ChunkSourceInfo.Chunk.ID = self.ChunkSourceInfo.Chunk._header.ID;
        self.ChunkSourceInfo.Chunk.Size = self.ChunkSourceInfo.Chunk._header.Size;

        r.seek(SeekFrom::Start(self.ChunkSourceInfo.Chunk._header.Offset as u64)).unwrap();
        let peek = r.readUInt32().unwrap();
        if peek == ChunkType::SourceInfo.0 || peek + 0xCCCBF000 == ChunkType::SourceInfo.0 { self.ChunkSourceInfo.Chunk.SkipBytes(r, 12); }
        else { r.seek(SeekFrom::Start(self.ChunkSourceInfo.Chunk._header.Offset as u64)).unwrap(); }

        if self.ChunkSourceInfo.Chunk.Offset != self.ChunkSourceInfo.Chunk._header.Offset || self.ChunkSourceInfo.Chunk.Size != self.ChunkSourceInfo.Chunk._header.Size {
            Log::info("Conflict in chunk definition:  SourceInfo chunk");
            Log::info(&format!("{}+{}", formatCenter(self.ChunkSourceInfo.Chunk._header.Offset), formatCenter(self.ChunkSourceInfo.Chunk._header.Size)));
            Log::info(&format!("{}+{}", formatCenter(self.ChunkSourceInfo.Chunk.Offset), formatCenter(self.ChunkSourceInfo.Chunk.Size)));
            self.ChunkSourceInfo.LogChunk();
        }

        self.ChunkSourceInfo.Chunk.ChunkType = ChunkType::SourceInfo;
        self.ChunkSourceInfo.SourceFile = Some(readVW(r));
        let mut date = readVW(r).trim_end().to_string();
        if date.contains('\n') {
            let parts: Vec<&str> = date.split('\n').collect();
            self.ChunkSourceInfo.Author = Some(parts[1].to_string());
            date = parts[0].to_string();
        } else { self.ChunkSourceInfo.Author = Some(readVW(r)); }
        self.ChunkSourceInfo.Date = Some(date);
    }
}

#[derive(Clone, Default)]
pub struct ChunkTimingFormat {
    pub Chunk: ChunkBase,
    pub SecsPerTick: f32,
    pub TicksPerFrame: i32,
    pub GlobalRange: RangeEntity,
    pub NumSubRanges: i32,
}
impl ChunkTimingFormat {
    pub fn ToString(&self) -> String { format!("Chunk Type: {}, ID: {}, Version: {}, Ticks per Frame: {}, Seconds per Tick: {}", self.Chunk.ChunkType.0, formatCenterI(self.Chunk.ID), self.Chunk.Version, self.TicksPerFrame, self.SecsPerTick) }
    pub fn LogChunk(&self) {
        Log::info("*** TIMING CHUNK ***");
        Log::info(&format!("    ID: {}", formatCenterI(self.Chunk.ID)));
        Log::info(&format!("    Version: {}", formatCenter(self.Chunk.Version)));
        Log::info(&format!("    Secs Per Tick: {}", self.SecsPerTick));
        Log::info(&format!("    Ticks Per Frame: {}", self.TicksPerFrame));
        Log::info(&format!("    Global Range:  Name: {}", self.GlobalRange.Name.as_deref().unwrap_or("")));
        Log::info(&format!("    Global Range:  Start: {}", self.GlobalRange.Start));
        Log::info(&format!("    Global Range:  End:  {}", self.GlobalRange.End));
        Log::info("*** END TIMING CHUNK ***");
    }
}
#[derive(Clone, Default)]
pub struct ChunkTimingFormat_918 { pub ChunkTimingFormat: ChunkTimingFormat }
impl ChunkTimingFormat_918 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkTimingFormat.Chunk.Read(r);
        self.ChunkTimingFormat.SecsPerTick = r.readSingle().unwrap();
        self.ChunkTimingFormat.TicksPerFrame = r.readInt32().unwrap();
        self.ChunkTimingFormat.GlobalRange.Name = Some(readFW(r, 32));
        self.ChunkTimingFormat.GlobalRange.Start = r.readInt32().unwrap();
        self.ChunkTimingFormat.GlobalRange.End = r.readInt32().unwrap();
    }
}
#[derive(Clone, Default)]
pub struct ChunkTimingFormat_919 { pub ChunkTimingFormat: ChunkTimingFormat }
impl ChunkTimingFormat_919 {
    pub fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        self.ChunkTimingFormat.Chunk.Read(r);
        // TODO:  This is copied from 918 but may not be entirely accurate.  Not tested.
        self.ChunkTimingFormat.SecsPerTick = r.readSingle().unwrap();
        self.ChunkTimingFormat.TicksPerFrame = r.readInt32().unwrap();
        self.ChunkTimingFormat.GlobalRange.Name = Some(readFW(r, 32));
        self.ChunkTimingFormat.GlobalRange.Start = r.readInt32().unwrap();
        self.ChunkTimingFormat.GlobalRange.End = r.readInt32().unwrap();
    }
}

#[derive(Clone, Default)]
pub struct ChunkUnknown { pub Chunk: ChunkBase }

#[derive(Clone, Default)]
pub struct GeometryInfo {
    pub GeometrySubset: Option<ChunkMeshSubsets>,
    pub Vertices: Option<Vec<Vector3>>,
    pub Normals: Option<Vec<Vector3>>,
    pub UVs: Option<Vec<Vector2>>,
    pub Colors: Option<Vec<IRGBA>>,
    pub Indices: Option<Vec<u32>>,
    pub Tangents: Option<Vec<Vec<Tangent>>>,
    pub ShCoeffs: Option<Vec<Vec<u8>>>,
    pub ShapeDeformation: Option<Vec<Vec<u8>>>,
    pub BoneMap: Option<Vec<Vec<u8>>>,
    pub FaceMap: Option<Vec<Vec<u8>>>,
    pub VertMats: Option<Vec<Vec<u8>>>,
}

impl IBinaryChunk for Chunk {
    fn Read<R: Read + Seek>(&mut self, r: &mut R) {
        // `Chunk.Read` takes `Stream` because `Binary_CryXml::new` does. `Model` passes that stream.
        let _ = r;
        panic!("Chunk.Read expects Stream");
    }
    fn Write<W: Write>(&mut self, w: &mut W) {
        let _ = w;
        panic!("The method or operation is not implemented.");
    }
}












