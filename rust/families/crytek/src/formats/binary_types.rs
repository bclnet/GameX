// PORT-SOURCE: Families/GameX.Crytek/Formats/BinaryTypes.cs
// PORT-STATUS: partial
//
// Every type BinaryTypes.cs declares is here, including the commented FRGB,
// AABB, and PhysicsData blocks and the `#if false` WORLDTOBONE / BONETOWORLD /
// CompiledBone block, which stay commented.
// `#pragma warning disable CS0169` has no Rust twin; unused private fields stay.
// `GameX.Crytek.csproj` defines LOG, so the `#if LOG` methods are ported.
//
// C# enums are `: uint` (XmlFileType is the untyped int enum). A file can store
// a value the enum does not name, so each enum is a newtype over that integer
// with associated consts, matching `model.rs`.
//
// `gamex-crytek` does not depend on glam. `openx_poly::poly::Float3` is
// `glam::Vec3` with fields `x`/`y`/`z`, which do not match C# `Vector3.X/Y/Z`.
// Vector3, Quaternion, and Matrix3x3 are local structs with C#'s field names.
// C# `default(Quaternion)` is (0,0,0,0).
//
// C# `IRGBA` overlays `value` on `r,g,b,a` at offset 0. This port keeps `value`
// as its own field so a caller can write `IRGBA { r, g, b, a, value }`.
// `SizeOf` stays 4.
//
// `ReadPhysicsGeometry` and `ReadCompiledPhysicalBone` take any `Read + Seek`.
// `ReadChars(32)` is the default BinaryReader UTF-8 decode, 32 chars.
// `ReadVector3` / `ReadMatrix3x3` read the same float order as OpenX.

use std::io::{Read, Seek};

use openx_poly::log::Log;
use openx_poly::prelude::BinaryReaderExt;

/// C# `System.Numerics.Vector3`. Local stand-in; see the file header.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Vector3 { pub X: f32, pub Y: f32, pub Z: f32 }

/// C# `System.Numerics.Quaternion`. Default is (0,0,0,0).
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Quaternion { pub X: f32, pub Y: f32, pub Z: f32, pub W: f32 }

/// C# `System.Numerics.Matrix3x3`.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Matrix3x3 {
    pub M11: f32, pub M12: f32, pub M13: f32,
    pub M21: f32, pub M22: f32, pub M23: f32,
    pub M31: f32, pub M32: f32, pub M33: f32,
}

fn readChar<R: Read + Seek + ?Sized>(r: &mut R) -> char {
    let b0 = r.readByte().unwrap();
    if b0 < 0x80 { return b0 as char; }
    let width = match b0 {
        0xC0..=0xDF => 2,
        0xE0..=0xEF => 3,
        0xF0..=0xF7 => 4,
        _ => return '\u{FFFD}',
    };
    let mut buf = [0u8; 4];
    buf[0] = b0;
    for slot in &mut buf[1..width] { *slot = r.readByte().unwrap(); }
    std::str::from_utf8(&buf[..width]).ok().and_then(|s| s.chars().next()).unwrap_or('\u{FFFD}')
}

fn readChars<R: Read + Seek + ?Sized>(r: &mut R, count: usize) -> Vec<char> {
    let mut chars = Vec::with_capacity(count);
    for _ in 0..count { chars.push(readChar(r)); }
    chars
}

fn readVector3<R: Read + Seek>(r: &mut R) -> Vector3 {
    Vector3 { X: r.readSingle().unwrap(), Y: r.readSingle().unwrap(), Z: r.readSingle().unwrap() }
}

fn readMatrix3x3<R: Read + Seek>(r: &mut R) -> Matrix3x3 {
    Matrix3x3 {
        M11: r.readSingle().unwrap(), M12: r.readSingle().unwrap(), M13: r.readSingle().unwrap(),
        M21: r.readSingle().unwrap(), M22: r.readSingle().unwrap(), M23: r.readSingle().unwrap(),
        M31: r.readSingle().unwrap(), M32: r.readSingle().unwrap(), M33: r.readSingle().unwrap(),
    }
}

fn logVector3(s: Vector3) {
    Log::info("*** WriteVector3 *** - ");
    Log::info(&format!("{:.7}  {:.7}  {:.7}", s.X, s.Y, s.Z));
    Log::info("");
}

//#region Enums

/// C# `enum FileVersion : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct FileVersion(pub u32);
impl FileVersion {
    pub const CryTek_3_4: Self = Self(0x744);
    pub const CryTek_3_5: Self = Self(0x745);
    pub const CryTek_3_6: Self = Self(0x746);
}

/// C# `enum FileType : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct FileType(pub u32);
impl FileType {
    pub const GEOM: Self = Self(0xFFFF0000);
    pub const ANIM: Self = Self(0xFFFF0001);
}

/// C# `enum MtlNameType : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct MtlNameType(pub u32);
impl MtlNameType {
    // It looks like there is a 0x04 type now as well, for mech parts.  Not sure what that is.
    // Also a 0x0B type now as well.
    pub const Library: Self = Self(0x01);
    pub const MwoChild: Self = Self(0x02);
    pub const Single: Self = Self(0x10);
    pub const Child: Self = Self(0x12);
    pub const Unknown1: Self = Self(0x0B); // Collision materials? In MWO, these are the torsos, arms, legs from body/<mech>.mtl
    pub const Unknown2: Self = Self(0x04);
}

/// C# `enum ChunkType : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct ChunkType(pub u32);
impl ChunkType {
    pub const Any: Self = Self(0x0);
    pub const Mesh: Self = Self(0xCCCC0000);
    pub const Helper: Self = Self(0xCCCC0001);
    pub const VertAnim: Self = Self(0xCCCC0002);
    pub const BoneAnim: Self = Self(0xCCCC0003);
    pub const GeomNameList: Self = Self(0xCCCC0004);
    pub const BoneNameList: Self = Self(0xCCCC0005);
    pub const MtlList: Self = Self(0xCCCC0006);
    pub const MRM: Self = Self(0xCCCC0007);               // obsolete
    pub const SceneProps: Self = Self(0xCCCC0008);
    pub const Light: Self = Self(0xCCCC0009);
    pub const PatchMesh: Self = Self(0xCCCC000A);
    pub const Node: Self = Self(0xCCCC000B);
    pub const Mtl: Self = Self(0xCCCC000C);
    pub const Controller: Self = Self(0xCCCC000D);
    pub const Timing: Self = Self(0xCCCC000E);
    pub const BoneMesh: Self = Self(0xCCCC000F);
    pub const BoneLightBinding: Self = Self(0xCCCC0010);
    pub const MeshMorphTarget: Self = Self(0xCCCC0011);
    pub const BoneInitialPos: Self = Self(0xCCCC0012);
    pub const SourceInfo: Self = Self(0xCCCC0013);        // Describes the source from which the cgf was exported: source max file, machine and user.
    pub const MtlName: Self = Self(0xCCCC0014);           // provides material name as used in the material.xml file
    pub const ExportFlags: Self = Self(0xCCCC0015);       // Describes export information.
    pub const DataStream: Self = Self(0xCCCC0016);        // A data Stream
    pub const MeshSubsets: Self = Self(0xCCCC0017);       // Describes an array of mesh subsets
    pub const MeshPhysicsData: Self = Self(0xCCCC0018);   // Physicalized mesh data
    pub const CompiledBones: Self = Self(0xACDC0000);
    pub const CompiledPhysicalBones: Self = Self(0xACDC0001);
    pub const CompiledMorphTargets: Self = Self(0xACDC0002);
    pub const CompiledPhysicalProxies: Self = Self(0xACDC0003);
    pub const CompiledIntFaces: Self = Self(0xACDC0004);
    pub const CompiledIntSkinVertices: Self = Self(0xACDC0005);
    pub const CompiledExt2IntMap: Self = Self(0xACDC0006);
    pub const BreakablePhysics: Self = Self(0xACDC0007);
    pub const FaceMap: Self = Self(0xAAFC0000);           // unknown chunk
    pub const SpeedInfo: Self = Self(0xAAFC0002);         // Speed and distnace info
    pub const FootPlantInfo: Self = Self(0xAAFC0003);     // Footplant info
    pub const BonesBoxes: Self = Self(0xAAFC0004);        // unknown chunk
    pub const FoliageInfo: Self = Self(0xAAFC0005);       // unknown chunk
    // Star Citizen versions
    pub const NodeSC: Self = Self(0xCCCC100B);
    pub const CompiledBonesSC: Self = Self(0xCCCC1000);
    pub const CompiledPhysicalBonesSC: Self = Self(0xCCCC1001);
    pub const CompiledMorphTargetsSC: Self = Self(0xCCCC1002);
    pub const CompiledPhysicalProxiesSC: Self = Self(0xCCCC1003);
    pub const CompiledIntFacesSC: Self = Self(0xCCCC1004);
    pub const CompiledIntSkinVerticesSC: Self = Self(0xCCCC1005);
    pub const CompiledExt2IntMapSC: Self = Self(0xCCCC1006);
    pub const UnknownSC1: Self = Self(0xCCCC2004);
    pub const BoneBoxesSC: Self = Self(0x08013004);
    // Star Citizen #ivo file chunks
    pub const MtlNameIvo: Self = Self(0x8335674E);
    pub const CompiledBonesIvo: Self = Self(0xC201973C);  // Skeleton
    pub const CompiledPhysicalBonesIvo: Self = Self(0x90C687DC); // Physics
    pub const MeshIvo: Self = Self(0x9293B9D8);           // SkinInfo
    pub const IvoSkin: Self = Self(0xB875B2D9);           // SkinMesh
    pub const BShapesGPU: Self = Self(0x57A3BEFD);
    pub const BShapes: Self = Self(0x875CCB28);
    pub const BinaryXmlDataSC: Self = Self(0xCCCBF004);
    // Star Citizen
    pub const NotSureUkn1SC: Self = Self(0xCCCBF002);
}

/// C# `enum ChunkVersion : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct ChunkVersion(pub u32);
impl ChunkVersion {
    pub const ChkVersion: Self = Self(0);
}

/// C# `enum HelperType : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct HelperType(pub u32);
impl HelperType {
    pub const POINT: Self = Self(0);
    pub const DUMMY: Self = Self(1);
    pub const XREF: Self = Self(2);
    pub const CAMERA: Self = Self(3);
    pub const GEOMETRY: Self = Self(4);
}

/// C# `enum MtlType : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct MtlType(pub u32);
impl MtlType {
    pub const UNKNOWN: Self = Self(0);
    pub const STANDARD: Self = Self(1);
    pub const MULTI: Self = Self(2);
    pub const TWOSIDED: Self = Self(3);
}

/// C# `enum MtlNamePhysicsType : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct MtlNamePhysicsType(pub u32);
impl MtlNamePhysicsType {
    pub const NONE: Self = Self(0xFFFFFFFF);
    pub const DEFAULT: Self = Self(0x00000000);
    pub const NOCOLLIDE: Self = Self(0x00000001);
    pub const OBSTRUCT: Self = Self(0x00000002);
    pub const DEFAULTPROXY: Self = Self(0x000000FF);  // this needs to be checked. cgf.xml says 256; not sure if hex or dec
    pub const UNKNOWN: Self = Self(0x00001100);       // collision mesh?
    pub const UNKNOWN2: Self = Self(0x00001000);
}

/// C# `enum LightType : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct LightType(pub u32);
impl LightType {
    pub const OMNI: Self = Self(0);
    pub const SPOT: Self = Self(1);
    pub const DIRECT: Self = Self(2);
    pub const AMBIENT: Self = Self(3);
}

/// C# `enum CtrlType : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct CtrlType(pub u32);
impl CtrlType {
    pub const NONE: Self = Self(0);
    pub const CRYBONE: Self = Self(1);
    pub const LINEAR1: Self = Self(2);
    pub const LINEAR3: Self = Self(3);
    pub const LINEARQ: Self = Self(4);
    pub const BEZIER1: Self = Self(5);
    pub const BEZIER3: Self = Self(6);
    pub const BEZIERQ: Self = Self(7);
    pub const TBC1: Self = Self(8);
    pub const TBC3: Self = Self(9);
    pub const TBCQ: Self = Self(10);
    pub const BSPLINE2O: Self = Self(11);
    pub const BSPLINE1O: Self = Self(12);
    pub const BSPLINE2C: Self = Self(13);
    pub const BSPLINE1C: Self = Self(14);
    pub const CONST: Self = Self(15);               // this was given a value of 11, which is the same as BSPLINE2o.
}

/// C# `enum TextureMapping : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct TextureMapping(pub u32);
impl TextureMapping {
    pub const NORMAL: Self = Self(0);
    pub const ENVIRONMENT: Self = Self(1);
    pub const SCREENENVIRONMENT: Self = Self(2);
    pub const CUBIC: Self = Self(3);
    pub const AUTOCUBIC: Self = Self(4);
}

/// C# `enum DataStreamType : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct DataStreamType(pub u32);
impl DataStreamType {
    pub const VERTICES: Self = Self(0);
    pub const NORMALS: Self = Self(1);
    pub const UVS: Self = Self(2);
    pub const COLORS: Self = Self(3);
    pub const COLORS2: Self = Self(4);
    pub const INDICES: Self = Self(5);    // 0x05
    pub const TANGENTS: Self = Self(6);
    pub const SHCOEFFS: Self = Self(7);
    pub const SHAPEDEFORMATION: Self = Self(8);
    pub const BONEMAP: Self = Self(9);    // 0x09
    pub const FACEMAP: Self = Self(10);
    pub const VERTMATS: Self = Self(11);
    pub const QTANGENTS: Self = Self(12);   // Prey Normals?
    pub const UNKNOWN2: Self = Self(13);
    pub const UNKNOWN3: Self = Self(14);
    pub const VERTSUVS: Self = Self(15);   // 0x0F
    pub const UNKNOWN5: Self = Self(16);
    pub const UNKNOWN6: Self = Self(17);
    pub const IVONORMALS: Self = Self(0x9CF3F615);
    pub const IVONORMALS2: Self = Self(0x38A581FE);           // ResourceFiles\SC\ivo\new_skin_format\Avenger_Landing_Gear\AEGS_Vanguard_LandingGear_Front.skinm
    pub const IVONORMALS3: Self = Self(0xD9EED421);           // Objects\Characters\Human\male_v7\armor\ccc\m_ccc_vanduul_helmet_01.skinm
    pub const IVOINDICES: Self = Self(0xEECDC168);
    pub const IVOTANGENTS: Self = Self(0xB95E9A1B);
    pub const IVOBONEMAP: Self = Self(0x677C7B23);
    pub const IVOVERTSUVS: Self = Self(0x91329AE9);
    pub const IVOUNKNOWN2: Self = Self(0x6ECA3708);           // Objects\Characters\Human\heads\male\npc\male01\male01_t2_head.skinm
}

/// C# `enum PhysicsPrimitiveType : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct PhysicsPrimitiveType(pub u32);
impl PhysicsPrimitiveType {
    pub const CUBE: Self = Self(0x0);
    pub const POLYHEDRON: Self = Self(0x1);
    pub const CYLINDER: Self = Self(0x5);
    pub const UNKNOWN6: Self = Self(0x6);   // nothing between 2-4, no idea what unknown is.
}

/// C# `enum ECgfStreamType : uint`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct ECgfStreamType(pub u32);
impl ECgfStreamType {
    pub const CGF_STREAM_POSITIONS: Self = Self(0);
    pub const CGF_STREAM_NORMALS: Self = Self(1);
    pub const CGF_STREAM_TEXCOORDS: Self = Self(2);
    pub const CGF_STREAM_COLORS: Self = Self(3);
    pub const CGF_STREAM_COLORS2: Self = Self(4);
    pub const CGF_STREAM_INDICES: Self = Self(5);
    pub const CGF_STREAM_TANGENTS: Self = Self(6);
    pub const CGF_STREAM_DUMMY0_: Self = Self(7);  // used to be CGF_STREAM_SHCOEFFS, dummy is needed to keep existing assets loadable
    pub const CGF_STREAM_DUMMY1_: Self = Self(8);  // used to be CGF_STREAM_SHAPEDEFORMATION, dummy is needed to keep existing assets loadable
    pub const CGF_STREAM_BONEMAPPING: Self = Self(9);
    pub const CGF_STREAM_FACEMAP: Self = Self(10);
    pub const CGF_STREAM_VERT_MATS: Self = Self(11);
    pub const CGF_STREAM_QTANGENTS: Self = Self(12);
    pub const CGF_STREAM_SKINDATA: Self = Self(13);
    pub const CGF_STREAM_DUMMY2_: Self = Self(14);  // used to be CGF_STREAM_PS3EDGEDATA, dummy is needed to keep existing assets loadable
    pub const CGF_STREAM_P3S_C4B_T2S: Self = Self(15);
    pub const CGF_STREAM_NUM_TYPES: Self = Self(16);
}

/// C# `enum XmlFileType`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct XmlFileType(pub i32);
impl XmlFileType {
    pub const MATERIAL: Self = Self(0);
    pub const PREFAB: Self = Self(1);
    pub const CHRPARAMS: Self = Self(2);
}

//#endregion

/// <summary>
/// String32 Name, int Start, int End
/// </summary>
#[derive(Clone, Debug, Default)]
pub struct RangeEntity {
    pub Name: Option<String>,         // String32! 32 byte char array.
    pub Start: i32,
    pub End: i32,
}

/// <summary>
/// Vertex with position p(Vector3) and normal n(Vector3)
/// </summary>
#[derive(Clone, Copy, Debug, Default)]
pub struct Vertex {
    pub p: Vector3,           // position
    pub n: Vector3,           // normal
}

/// <summary>
/// mesh face (3 vertex, Material index, smoothing group.  All ints)
/// </summary>
#[derive(Clone, Copy, Debug, Default)]
pub struct Face {
    pub v0: i32,              // first vertex
    pub v1: i32,              // second vertex
    pub v2: i32,              // third vertex
    pub Material: i32,        // Material Index
    pub SmGroup: i32,         // smoothing group
}

/// <summary>
/// Contains data about the parts of a mesh, such as vertices, radius and center.
/// </summary>
#[derive(Clone, Copy, Debug, Default)]
pub struct MeshSubset {
    pub FirstIndex: i32,
    pub NumIndices: i32,
    pub FirstVertex: i32,
    pub NumVertices: i32,
    pub MatID: u32,
    pub Radius: f32,
    pub Center: Vector3,
}

impl MeshSubset {
    //#region Log
    //#if LOG
    /// C# `LogMeshSubset`. Compiled because the project defines `LOG`.
    pub fn logMeshSubset(&self) {
        Log::info("*** Mesh Subset ***");
        Log::info(&format!("    First Index:  {}", self.FirstIndex));
        Log::info(&format!("    Num Indices:  {}", self.NumIndices));
        Log::info(&format!("    First Vertex: {}", self.FirstVertex));
        Log::info(&format!("    Num Vertices: {}", self.NumVertices));
        Log::info(&format!("    Mat ID:       {}", self.MatID));
        Log::info(&format!("    Radius:       {:.7}", self.Radius));
        Log::info("    Center:");
        logVector3(self.Center);
    }
    //#endif
    //#endregion
}

#[derive(Clone, Debug, Default)]
pub struct Key {
    pub Time: i32,            // Time in ticks
    pub AbsPos: Vector3,      // absolute position
    pub RelPos: Vector3,      // relative position
    pub RelQuat: Quaternion,  // Relative Quaternion if ARG==1?
    pub Unknown1: Vector3,    // If ARG==6 or 10?
    pub Unknown2: Option<Vec<f32>>,    // If ARG==9?  array length = 2
}

#[derive(Clone, Copy, Debug, Default)]
pub struct UVFace {
    pub T0: i32,              // first vertex index
    pub T1: i32,              // second vertex index
    pub T2: i32,              // third vertex index
}

#[derive(Clone, Copy, Debug, Default)]
pub struct ControllerInfo {
    pub ControllerID: u32,
    pub PosKeyTimeTrack: u32,
    pub PosTrack: u32,
    pub RotKeyTimeTrack: u32,
    pub RotTrack: u32,
}

/// <summary>
/// May also be known as ColorB.
/// </summary>
#[derive(Clone, Copy, Debug, Default)]
pub struct IRGBA {
    pub r: u8,              // red
    pub g: u8,              // green
    pub b: u8,              // blue
    pub a: u8,              // alpha
    pub value: i32,
}

impl IRGBA {
    pub const SizeOf: i32 = 4;
    /// C# primary constructor `IRGBA(byte r, byte g, byte b, byte a)`. `value` stays 0.
    pub fn new(r: u8, g: u8, b: u8, a: u8) -> Self { Self { r, g, b, a, value: 0 } }
}

//pub struct FRGB
//{
//    pub float r;           // float Red
//    public float g;           // float green
//    public float b;           // float blue
//}

//public struct AABB
//{
//    Vector3 min;
//    Vector3 max;
//}

#[derive(Clone, Copy, Debug, Default)]
pub struct Tangent {
    // Tangents. Divide each component by 32767 to get the actual value
    pub X: f32,
    pub Y: f32,
    pub Z: f32,
    pub W: f32,             // Handness?  Either 32767 (+1.0) or -32767 (-1.0)
}

impl Tangent {
    pub const SizeOf: i32 = 16;
}

#[derive(Clone, Debug, Default)]
pub struct SkinVertex {
    pub Volumetric: i32,
    pub Index: Option<Vec<i32>>,         // Array of 4 ints
    pub W: Option<Vec<f32>>,           // Array of 4 floats
    pub M: Matrix3x3,
}

#[derive(Clone, Copy, Debug, Default)]
pub struct PhysicsGeometry {
    pub physicsGeom: u32,
    pub flags: u32,          // 0x0C ?
    pub min: Vector3,
    pub max: Vector3,
    pub spring_angle: Vector3,
    pub spring_tension: Vector3,
    pub damping: Vector3,
    pub framemtx: Matrix3x3,
}

impl PhysicsGeometry {
    /// <summary>
    /// Read a PhysicsGeometry structure
    /// </summary>
    /// <param name="r">The b.</param>
    pub fn readPhysicsGeometry<R: Read + Seek>(&mut self, r: &mut R) {
        self.physicsGeom = r.readUInt32().unwrap();
        self.flags = r.readUInt32().unwrap();
        self.min = readVector3(r);
        self.max = readVector3(r);
        self.spring_angle = readVector3(r);
        self.spring_tension = readVector3(r);
        self.damping = readVector3(r);
        self.framemtx = readMatrix3x3(r);
    }

    //#region Log
    //#if LOG
    /// C# `LogPhysicsGeometry`. Compiled because the project defines `LOG`.
    pub fn logPhysicsGeometry(&self) { Log::info("WritePhysicsGeometry"); }
    //#endif
    //#endregion
}

/// C# `class CompiledPhysicalBone`.
#[derive(Clone, Debug)]
pub struct CompiledPhysicalBone {
    pub BoneIndex: u32,
    pub ParentOffset: u32,
    pub NumChildren: i32,
    pub ControllerID: u32,
    pub prop: Option<Vec<char>>,
    pub PhysicsGeometry: PhysicsGeometry,

    // Calculated values
    pub offset: i64,
    pub parentID: u32,                           // ControllerID of parent
    pub childIDs: Vec<u32>,  // Not part of read struct.  Contains the controllerIDs of the children to this bone.
}

impl Default for CompiledPhysicalBone {
    fn default() -> Self {
        Self {
            BoneIndex: 0,
            ParentOffset: 0,
            NumChildren: 0,
            ControllerID: 0,
            prop: None,
            PhysicsGeometry: PhysicsGeometry::default(),
            offset: 0,
            parentID: 0,
            childIDs: Vec::new(),
        }
    }
}

impl CompiledPhysicalBone {
    pub fn readCompiledPhysicalBone<R: Read + Seek>(&mut self, r: &mut R) {
        // Reads just a single 584 byte entry of a bone. At the end the seek position will be advanced, so keep that in mind.
        self.BoneIndex = r.readUInt32().unwrap();                 // unique id of bone (generated from bone name)
        self.ParentOffset = r.readUInt32().unwrap();
        self.NumChildren = r.readUInt32().unwrap() as i32;
        self.ControllerID = r.readUInt32().unwrap();
        self.prop = Some(readChars(r, 32));                     // Not sure what this is used for.
        self.PhysicsGeometry.readPhysicsGeometry(r);
    }

    //#region Log
    //#if LOG
    /// C# `LogCompiledPhysicalBone`. Compiled because the project defines `LOG`.
    pub fn logCompiledPhysicalBone(&self) {
        // Output the bone to the console
        Log::info(&format!("*** Compiled bone ID {}", self.BoneIndex));
        Log::info(&format!("    Parent Offset: {}", self.ParentOffset));
        Log::info(&format!("    Controller ID: {}", self.ControllerID));
        Log::info(&format!("*** End Bone {}", self.BoneIndex));
    }
    //#endif
    //#endregion
}

/// <summary>
/// A bone initial position matrix.
/// </summary>
#[derive(Clone, Copy, Debug, Default)]
pub struct InitialPosMatrix {
    Rotation: Matrix3x3,         // type="Matrix33">
    Position: Vector3,           // type="Vector3">
}

#[derive(Clone, Copy, Debug, Default)]
pub struct BoneLink {
    pub BoneID: i32,
    pub offset: Vector3,
    pub Blending: f32,
}

/// C# `class DirectionalBlends`.
#[derive(Clone, Debug)]
pub struct DirectionalBlends {
    pub AnimToken: String,
    pub AnimTokenCRC32: u32,
    pub ParaJointName: String,
    pub ParaJointIndex: i16,
    pub RotParaJointIndex: i16,
    pub StartJointName: String,
    pub StartJointIndex: i16,
    pub RotStartJointIndex: i16,
    pub ReferenceJointName: String,
    pub ReferenceJointIndex: i16, // by default we use the Pelvis
}

impl Default for DirectionalBlends {
    fn default() -> Self {
        Self {
            AnimToken: String::new(),
            AnimTokenCRC32: 0,
            ParaJointName: String::new(),
            ParaJointIndex: -1,
            RotParaJointIndex: -1,
            StartJointName: String::new(),
            StartJointIndex: -1,
            RotStartJointIndex: -1,
            ReferenceJointName: String::new(),
            ReferenceJointIndex: -1,
        }
    }
}

//#region Skinning Structures

#[derive(Clone, Debug, Default)]
pub struct BoneEntity {
    Bone_Id: i32,                //" type="int">Bone identifier.</add>
    Parent_Id: i32,              //" type="int">Parent identifier.</add>
    Num_Children: i32,           //" type="uint" />
    Bone_Name_CRC32: u32,       //" type="uint">CRC32 of bone name as listed in the BoneNameListChunk.  In python this can be calculated using zlib.crc32(name)</add>
    Properties: Option<String>,          //" type="String32" />
    Physics: BonePhysics,        //" type="BonePhysics" />
}

#[derive(Clone, Copy, Debug, Default)]
pub struct BonePhysics {       // 26 total words = 104 total bytes
    Geometry: u32,              //" type="Ref" template="BoneMeshChunk">Geometry of a separate mesh for this bone.</add>
    Flags: u32,                 //" type="uint" />
    Min: Vector3,                //" type="Vector3" />
    Max: Vector3,                //" type="Vector3" />
    Spring_Angle: Vector3,       //" type="Vector3" />
    Spring_Tension: Vector3,     //" type="Vector3" />
    Damping: Vector3,            //" type="Vector3" />
    Frame_Matrix: Matrix3x3,     //" type="Matrix33" />
}

/// <summary>
/// 4 bones, 4 weights for each vertex mapping.
/// </summary>
#[derive(Clone, Debug, Default)]
pub struct MeshBoneMapping {
    pub BoneIndex: Option<Vec<i32>>,
    pub Weight: Option<Vec<i32>>,        // Byte / 256?
}

#[derive(Clone, Copy, Debug, Default)]
pub struct MeshPhysicalStreamHeader {
    pub ChunkID: u32,
    pub NumPoints: i32,
    pub NumIndices: i32,
    pub NumMaterials: i32,
}

#[derive(Clone, Copy, Debug, Default)]
pub struct MeshMorphTargetHeader {
    pub MeshID: u32,
    pub NameLength: i32,
    pub NumIntVertices: i32,
    pub NumExtVertices: i32,
}

#[derive(Clone, Copy, Debug, Default)]
pub struct MeshMorphTargetVertex {
    //public const int SizeOf = sizeof(uint) + MathX.SizeOfVector3;
    pub VertexID: u32,
    pub Vertex: Vector3,
}

#[derive(Clone, Debug, Default)]
pub struct MorphTargets {
    MeshID: u32,
    Name: Option<String>,
    IntMorph: Option<Vec<MeshMorphTargetVertex>>,
    ExtMorph: Option<Vec<MeshMorphTargetVertex>>,
}

#[derive(Clone, Copy, Debug, Default)]
pub struct TFace {
    //public const int SizeOf = sizeof(ushort) * 3;
    pub I0: u16,
    pub I1: u16,
    pub I2: u16,

    //public static bool operator =(TFace face)
    //{
    //    if (face.i0 == i0 && face.i1 == i1 && face.i2 == i2) return true;
    //    else return false;
    //}
}

/// C# `class MeshCollisionInfo`.
#[derive(Clone, Debug, Default)]
pub struct MeshCollisionInfo {
    // AABB AABB;               // Bounding box structures?
    // OBB OBB;                 // Has an M44, h and c value.
    pub Position: Vector3,
    pub Indices: Option<Vec<i16>>,
    pub BoneID: i32,
}

#[derive(Clone, Debug, Default)]
pub struct IntSkinVertex {
    pub Obsolete0: Vector3,
    pub Position: Vector3,
    pub Obsolete2: Vector3,
    pub BoneIDs: Option<Vec<u16>>,    // 4 bone IDs
    pub Weights: Option<Vec<f32>>,     // Should be 4 of these
    pub Color: IRGBA,
}

#[derive(Clone, Debug, Default)]
pub struct SpeedChunk {
    pub Speed: f32,
    pub Distance: f32,
    pub Slope: f32,
    pub AnimFlags: i32,
    pub MoveDir: Option<Vec<f32>>,
    pub StartPosition: Quaternion,
}

#[derive(Clone, Debug, Default)]
pub struct PhysicalProxy {
    pub ID: u32,             // Chunk ID (although not technically a chunk
    pub FirstIndex: u32,
    pub NumIndices: i32,
    pub FirstVertex: u32,
    pub NumVertices: i32,
    pub Material: u32,       // Size of the weird data at the end of the hitbox structure.
    pub Vertices: Option<Vec<Vector3>>,  // Array of vertices (x,y,z) length NumVertices
    pub Indices: Option<Vec<u16>>,    // Array of indices
}

impl PhysicalProxy {
    //#region Log
    //#if LOG
    /// C# `LogHitBox`. Compiled because the project defines `LOG`.
    /// C# `{value:Center}` is not a numeric format; print uppercase hex.
    pub fn logHitBox(&self) {
        Log::info("     ** Hitbox **");
        Log::info(&format!("        ID: {:X}", self.ID));
        Log::info(&format!("        Num Vertices: {:X}", self.NumVertices));
        Log::info(&format!("        Num Indices:  {:X}", self.NumIndices));
        Log::info(&format!("        B_Material Index: {:X}", self.Material));
    }
    //#endif
    //#endregion
}

#[derive(Clone, Debug, Default)]
pub struct PhysicalProxyStub {
    ChunkID: u32,
    Points: Option<Vec<Vector3>>,
    Indices: Option<Vec<i16>>,
    Materials: Option<Vec<String>>,
}

//#endregion

/// <summary>
/// Collision or hitbox info. Part of the MeshPhysicsData chunk
/// </summary>
//public struct PhysicsData
//{
//    public int Unknown4;
//    public int Unknown5;
//    public float[] Unknown6;  // array length 3, Inertia?
//    public Quaternion Rot;  // Most definitely a quaternion. Probably describes rotation of the physics object.
//    public Vector3 Center;  // Center, or position. Probably describes translation of the physics object. Often corresponds to the center of the mesh data as described in the submesh chunk.
//    public float Unknown10; // Mass?
//    public int Unknown11;
//    public int Unknown12;
//    public float Unknown13;
//    public float Unknown14;
//    public PhysicsPrimitiveType PrimitiveType;
//    public PhysicsCube Cube;  // Primitive Type 0
//    public PhysicsPolyhedron PolyHedron;  // Primitive Type 1
//    public PhysicsCylinder Cylinder; // Primitive Type 5
//    public PhysicsShape6 UnknownShape6;  // Primitive Type 6
//}

#[derive(Clone, Debug, Default)]
pub struct PhysicsCube {
    pub Unknown14: PhysicsStruct1,
    pub Unknown15: PhysicsStruct1,
    pub Unknown16: i32,
}

#[derive(Clone, Debug, Default)]
pub struct PhysicsPolyhedron {
    pub NumVertices: u32,
    pub NumTriangles: u32,
    pub Unknown17: i32,
    pub Unknown18: i32,
    pub HasVertexMap: u8,
    pub VertexMap: Option<Vec<u16>>,  // Array length NumVertices.  If the (non-physics) mesh has say 200 vertices, then the first 200 entries of this map give a mapping identifying the unique vertices. The meaning of the extra entries is unknown.
    pub UseDatasStream: u8,
    pub Vertices: Option<Vec<Vector3>>,  // Array Length NumVertices
    pub Triangles: Option<Vec<u16>>,  // Array length NumTriangles
    pub Unknown210: u8,
    pub TriangleFlags: Option<Vec<u8>>, // Array length NumTriangles
    pub TriangleMap: Option<Vec<u16>>, // Array length NumTriangles
    pub Unknown45: Option<Vec<u8>>,    // Array length 16
    pub Unknown461: i32,      // 0
    pub Unknown462: i32,      // 0
    pub Unknown463: f32,    // 0.02
    pub Unknown464: f32,
    // There is more. See cgf.xml for the rest, but probably not really needed
}

#[derive(Clone, Debug, Default)]
pub struct PhysicsCylinder {
    pub Unknown1: Option<Vec<f32>>,    // array length 8
    pub Unknown2: i32,
    pub Unknown3: PhysicsDataType2,
}

#[derive(Clone, Debug, Default)]
pub struct PhysicsShape6 {
    pub Unknown1: Option<Vec<f32>>,    // array length 8
    pub Unknown2: i32,
    pub Unknown3: PhysicsDataType2,
}

#[derive(Clone, Debug, Default)]
pub struct PhysicsDataType0 {
    pub NumData: i32,
    pub Data: Option<Vec<PhysicsStruct2>>, // Array length NumData
    pub Unknown33: Option<Vec<i32>>,     // array length 3
    pub Unknown80: f32,
}

#[derive(Clone, Debug, Default)]
pub struct PhysicsDataType1 {
    pub NumData1: u32,       // usually 4294967295
    pub Data1: Option<Vec<PhysicsStruct50>>, // Array length NumData1
    pub NumData2: i32,
    pub Data2: Option<Vec<PhysicsStruct50>>, // Array length NumData2
    pub Unknown60: Option<Vec<f32>>,   // array length 6
    pub Unknown61: Matrix3x3, // Rotation matrix?
    pub Unknown70: Option<Vec<i32>>,     // Array length 3
    pub Unknown80: f32,
}

#[derive(Clone, Debug, Default)]
pub struct PhysicsDataType2 {
    pub Unknown1: Matrix3x3,
    pub Unknown: i32,
    pub Unknown3: Option<Vec<f32>>,    // array length 6
    pub Unknown4: i32,
}

#[derive(Clone, Debug, Default)]
pub struct PhysicsStruct1 {
    pub Unknown1: Matrix3x3,
    pub Unknown2: i32,
    pub Unknown3: Option<Vec<f32>>,    // array length 6
}

#[derive(Clone, Debug, Default)]
pub struct PhysicsStruct2 {
    pub Unknown1: Matrix3x3,
    pub Unknown2: Option<Vec<f32>>,    // array length 6
    pub Unknown3: Option<Vec<i32>>,      // array length 3
}

#[derive(Clone, Copy, Debug, Default)]
pub struct PhysicsStruct50 {
    pub Unknown11: i16,
    pub Unknown12: i16,
    pub Unknown21: i16,
    pub Unknown22: i16,
    pub Unknown23: i16,
    pub Unknown24: i16,
}

//#if false
///// <summary>
///// WORLDTOBONE is also the Bind Pose Matrix (BPM)
///// </summary>
//public struct WORLDTOBONE
//{
//public float[,] worldToBone;   //  4x3 structure
//
//public void GetWorldToBone(BinaryReader r)
//{
//    worldToBone = new float[3, 4];
//    for (var i = 0; i < 3; i++) for (var j = 0; j < 4; j++) worldToBone[i, j] = r.ReadSingle();
//    //Log.Info($"worldToBone: {worldToBone[i, j]:F7}");
//    return;
//}
//
//public Matrix4x4 GetMatrix44() => new Matrix4x4
//{
//    M11 = worldToBone[0, 0],
//    M12 = worldToBone[0, 1],
//    M13 = worldToBone[0, 2],
//    M14 = worldToBone[0, 3],
//    M21 = worldToBone[1, 0],
//    M22 = worldToBone[1, 1],
//    M23 = worldToBone[1, 2],
//    M24 = worldToBone[1, 3],
//    M31 = worldToBone[2, 0],
//    M32 = worldToBone[2, 1],
//    M33 = worldToBone[2, 2],
//    M34 = worldToBone[2, 3],
//    M41 = 0,
//    M42 = 0,
//    M43 = 0,
//    M44 = 1
//};
//
//public void LogWorldToBone()
//{
//    //Log.Info("     *** World to Bone ***");
//    Log.Info($"     {worldToBone[0, 0]:F7}  {worldToBone[0, 1]:F7}  {worldToBone[0, 2]:F7}  {worldToBone[0, 3]:F7}");
//    Log.Info($"     {worldToBone[1, 0]:F7}  {worldToBone[1, 1]:F7}  {worldToBone[1, 2]:F7}  {worldToBone[1, 3]:F7}");
//    Log.Info($"     {worldToBone[2, 0]:F7}  {worldToBone[2, 1]:F7}  {worldToBone[2, 2]:F7}  {worldToBone[2, 3]:F7}");
//}
//
//internal Matrix3x3 GetWorldToBoneRotationMatrix() => new Matrix3x3
//{
//    M11 = worldToBone[0, 0],
//    M12 = worldToBone[0, 1],
//    M13 = worldToBone[0, 2],
//    M21 = worldToBone[1, 0],
//    M22 = worldToBone[1, 1],
//    M23 = worldToBone[1, 2],
//    M31 = worldToBone[2, 0],
//    M32 = worldToBone[2, 1],
//    M33 = worldToBone[2, 2]
//};
//
//internal Vector3 GetWorldToBoneTranslationVector() => new Vector3
//{
//    X = worldToBone[0, 3],
//    Y = worldToBone[1, 3],
//    Z = worldToBone[2, 3]
//};
//}
//
//
///// <summary>
///// BONETOWORLD contains the world space location/rotation of a bone.
///// </summary>
//public struct BONETOWORLD
//{
//public float[,] boneToWorld;   //  4x3 structure
//
//public void ReadBoneToWorld(BinaryReader r)
//{
//    boneToWorld = new float[3, 4];
//    for (var i = 0; i < 3; i++) for (var j = 0; j < 4; j++) boneToWorld[i, j] = r.ReadSingle();
//    //Log.Info($"boneToWorld: {boneToWorld[i, j]:F7}");
//    return;
//}
//
///// <summary>
///// Returns the world space rotational matrix in a Math.net 3x3 matrix.
///// </summary>
///// <returns>Matrix33</returns>
//public Matrix3x3 GetBoneToWorldRotationMatrix() => new Matrix3x3
//{
//    M11 = boneToWorld[0, 0],
//    M12 = boneToWorld[0, 1],
//    M13 = boneToWorld[0, 2],
//    M21 = boneToWorld[1, 0],
//    M22 = boneToWorld[1, 1],
//    M23 = boneToWorld[1, 2],
//    M31 = boneToWorld[2, 0],
//    M32 = boneToWorld[2, 1],
//    M33 = boneToWorld[2, 2]
//};
//
//public Vector3 GetBoneToWorldTranslationVector() => new Vector3
//{
//    X = boneToWorld[0, 3],
//    Y = boneToWorld[1, 3],
//    Z = boneToWorld[2, 3]
//};
//
//public void LogBoneToWorld()
//{
//    Log.Info($"*** Bone to World ***");
//    Log.Info($"{boneToWorld[0, 0]:F6}  {boneToWorld[0, 1]:F6}  {boneToWorld[0, 2]:F6} {boneToWorld[0, 3]:F6}");
//    Log.Info($"{boneToWorld[1, 0]:F6}  {boneToWorld[1, 1]:F6}  {boneToWorld[1, 2]:F6} {boneToWorld[1, 3]:F6}");
//    Log.Info($"{boneToWorld[2, 0]:F6}  {boneToWorld[2, 1]:F6}  {boneToWorld[2, 2]:F6} {boneToWorld[2, 3]:F6}");
//}
//}
//
///// < summary >
///// This is the same as BoneDescData
///// </ summary >
//public class CompiledBone
//{
//public uint ControllerID { get; set; }
//public PhysicsGeometry[] physicsGeometry;   // 2 of these.  One for live objects, other for dead (ragdoll?)
//public float mass;                         // 0xD8 ?
//public WORLDTOBONE worldToBone;             // 4x3 matrix
//public BONETOWORLD boneToWorld;             // 4x3 matrix of world translations/rotations of the bones.
//public string boneName;                     // String256 in old terms; convert to a real null terminated string.
//public uint limbID;                         // ID of this limb... usually just 0xFFFFFFFF
//public int offsetParent;                    // offset to the parent in number of CompiledBone structs (584 bytes)
//public int offsetChild;                     // Offset to the first child to this bone in number of CompiledBone structs
//public uint numChildren;                    // Number of children to this bone
//
//public uint parentID;                       // Not part of the read structure, but the controllerID of the parent bone put into the Bone Dictionary (the key)
//public long offset;                        // Not part of the structure, but the position in the file where this bone started.
//public List<uint> childIDs;                 // Not part of read struct.  Contains the controllerIDs of the children to this bone.
//public Matrix4x4 LocalTransform = new Matrix4x4();            // Because Cryengine tends to store transform relative to world, we have to add all the transforms from the node to the root.  Calculated, row major.
//public Vector3 LocalTranslation = new Vector3();            // To hold the local rotation vector
//public Matrix3x3 LocalRotation = new Matrix3x3();             // to hold the local rotation matrix
//
//public CompiledBone ParentBone { get; set; }
//
//public void ReadCompiledBone(BinaryReader r)
//{
//    // Reads just a single 584 byte entry of a bone. At the end the seek position will be advanced, so keep that in mind.
//    ControllerID = r.ReadUInt32(); // unique id of bone (generated from bone name)
//    physicsGeometry = new PhysicsGeometry[2];
//    physicsGeometry[0].ReadPhysicsGeometry(r); // lod 0 is the physics of alive body, 
//    physicsGeometry[1].ReadPhysicsGeometry(r); // lod 1 is the physics of a dead body
//    mass = r.ReadSingle();
//    worldToBone = new WORLDTOBONE();
//    worldToBone.GetWorldToBone(r);
//    boneToWorld = new BONETOWORLD();
//    boneToWorld.ReadBoneToWorld(r);
//    boneName = r.ReadFString(256);
//    limbID = r.ReadUInt32();
//    offsetParent = r.ReadInt32();
//    numChildren = r.ReadUInt32();
//    offsetChild = r.ReadInt32();
//    childIDs = new List<uint>(); // Calculated
//}
//
//public Matrix4x4 ToMatrix44(float[,] boneToWorld) => new Matrix4x4
//{
//    M11 = boneToWorld[0, 0],
//    M12 = boneToWorld[0, 1],
//    M13 = boneToWorld[0, 2],
//    M14 = boneToWorld[0, 3],
//    M21 = boneToWorld[1, 0],
//    M22 = boneToWorld[1, 1],
//    M23 = boneToWorld[1, 2],
//    M24 = boneToWorld[1, 3],
//    M31 = boneToWorld[2, 0],
//    M32 = boneToWorld[2, 1],
//    M33 = boneToWorld[2, 2],
//    M34 = boneToWorld[2, 3],
//    M41 = 0,
//    M42 = 0,
//    M43 = 0,
//    M44 = 1
//};
//
//public void LogCompiledBone()
//{
//    // Output the bone to the console
//    Log.Info($"*** Compiled bone {boneName}");
//    Log.Info($"    Parent Name: {parentID}");
//    Log.Info($"    Offset in file: {offset:X}");
//    Log.Info($"    Controller ID: {ControllerID}");
//    Log.Info($"    World To Bone:");
//    boneToWorld.LogBoneToWorld();
//    Log.Info($"    Limb ID: {limbID}");
//    Log.Info($"    Parent Offset: {offsetParent}");
//    Log.Info($"    Child Offset:  {offsetChild}");
//    Log.Info($"    Number of Children:  {numChildren}");
//    Log.Info($"*** End Bone {boneName}");
//}
//}
//#endif
