from __future__ import annotations
from enum import IntEnum
from numpy import array

# enums
class FileVersion(IntEnum):
    CryTek_3_4 = 0x744
    CryTek_3_5 = 0x745
    CryTek_3_6 = 0x746

class FileType(IntEnum):
    GEOM = 0xFFFF0000
    ANIM = 0xFFFF0001

class MtlNameType(IntEnum):
    Library = 0x01
    MwoChild = 0x02
    Single = 0x10
    Child = 0x12
    Unknown1 = 0x0B
    Unknown2 = 0x04

class ChunkType(IntEnum):
    Any = 0x0
    Mesh = 0xCCCC0000
    Helper = 0xCCCC0001
    VertAnim = 0xCCCC0002
    BoneAnim = 0xCCCC0003
    GeomNameList = 0xCCCC0004
    BoneNameList = 0xCCCC0005
    MtlList = 0xCCCC0006
    MRM = 0xCCCC0007
    SceneProps = 0xCCCC0008
    Light = 0xCCCC0009
    PatchMesh = 0xCCCC000A
    Node = 0xCCCC000B
    Mtl = 0xCCCC000C
    Controller = 0xCCCC000D
    Timing = 0xCCCC000E
    BoneMesh = 0xCCCC000F
    BoneLightBinding = 0xCCCC0010
    MeshMorphTarget = 0xCCCC0011
    BoneInitialPos = 0xCCCC0012
    SourceInfo = 0xCCCC0013
    MtlName = 0xCCCC0014
    ExportFlags = 0xCCCC0015
    DataStream = 0xCCCC0016
    MeshSubsets = 0xCCCC0017
    MeshPhysicsData = 0xCCCC0018
    CompiledBones = 0xACDC0000
    CompiledPhysicalBones = 0xACDC0001
    CompiledMorphTargets = 0xACDC0002
    CompiledPhysicalProxies = 0xACDC0003
    CompiledIntFaces = 0xACDC0004
    CompiledIntSkinVertices = 0xACDC0005
    CompiledExt2IntMap = 0xACDC0006
    BreakablePhysics = 0xACDC0007
    FaceMap = 0xAAFC0000
    SpeedInfo = 0xAAFC0002
    FootPlantInfo = 0xAAFC0003
    BonesBoxes = 0xAAFC0004
    FoliageInfo = 0xAAFC0005
    NodeSC = 0xCCCC100B
    CompiledBonesSC = 0xCCCC1000
    CompiledPhysicalBonesSC = 0xCCCC1001
    CompiledMorphTargetsSC = 0xCCCC1002
    CompiledPhysicalProxiesSC = 0xCCCC1003
    CompiledIntFacesSC = 0xCCCC1004
    CompiledIntSkinVerticesSC = 0xCCCC1005
    CompiledExt2IntMapSC = 0xCCCC1006
    UnknownSC1 = 0xCCCC2004
    BoneBoxesSC = 0x08013004
    MtlNameIvo = 0x8335674E
    CompiledBonesIvo = 0xC201973C
    CompiledPhysicalBonesIvo = 0x90C687DC
    MeshIvo = 0x9293B9D8
    IvoSkin = 0xB875B2D9
    BShapesGPU = 0x57A3BEFD
    BShapes = 0x875CCB28
    BinaryXmlDataSC = 0xCCCBF004
    NotSureUkn1SC = 0xCCCBF002

class HelperType(IntEnum):
    POINT = 0
    DUMMY = 1
    XREF = 2
    CAMERA = 3
    GEOMETRY = 4

class MtlNamePhysicsType(IntEnum):
    NONE = 0xFFFFFFFF
    DEFAULT = 0x00000000
    NOCOLLIDE = 0x00000001
    OBSTRUCT = 0x00000002
    DEFAULTPROXY = 0x000000FF
    UNKNOWN = 0x00001100
    UNKNOWN2 = 0x00001000

class CtrlType(IntEnum):
    NONE = 0
    CRYBONE = 1
    LINEAR1 = 2
    LINEAR3 = 3
    LINEARQ = 4
    BEZIER1 = 5
    BEZIER3 = 6
    BEZIERQ = 7
    TBC1 = 8
    TBC3 = 9
    TBCQ = 10
    BSPLINE2O = 11
    BSPLINE1O = 12
    BSPLINE2C = 13
    BSPLINE1C = 14
    CONST = 15

class DataStreamType(IntEnum):
    VERTICES = 0
    NORMALS = 1
    UVS = 2
    COLORS = 3
    COLORS2 = 4
    INDICES = 5
    TANGENTS = 6
    SHCOEFFS = 7
    SHAPEDEFORMATION = 8
    BONEMAP = 9
    FACEMAP = 10
    VERTMATS = 11
    QTANGENTS = 12
    UNKNOWN2 = 13
    UNKNOWN3 = 14
    VERTSUVS = 15
    UNKNOWN5 = 16
    UNKNOWN6 = 17
    IVONORMALS = 0x9CF3F615
    IVONORMALS2 = 0x38A581FE
    IVONORMALS3 = 0xD9EED421
    IVOINDICES = 0xEECDC168
    IVOTANGENTS = 0xB95E9A1B
    IVOBONEMAP = 0x677C7B23
    IVOVERTSUVS = 0x91329AE9
    IVOUNKNOWN2 = 0x6ECA3708

class PhysicsPrimitiveType(IntEnum):
    CUBE = 0x0
    POLYHEDRON = 0x1
    CYLINDER = 0x5
    UNKNOWN6 = 0x6

def enumOr(enum, value):
    try: return enum(value)
    except ValueError: return value

# structs
class RangeEntity:
    def __init__(self):
        self.Name = None
        self.Start = 0
        self.End = 0

class MeshSubset:
    def __init__(self):
        self.FirstIndex = 0
        self.NumIndices = 0
        self.FirstVertex = 0
        self.NumVertices = 0
        self.MatID = 0
        self.Radius = 0.0
        self.Center = array([0.0, 0.0, 0.0])

class Key:
    def __init__(self):
        self.Time = 0
        self.AbsPos = array([0.0, 0.0, 0.0])
        self.RelPos = array([0.0, 0.0, 0.0])
        self.RelQuat = None
        self.Unknown1 = None
        self.Unknown2 = None

class IRGBA:
    SizeOf = 4
    def __init__(self, r=0, g=0, b=0, a=0):
        self.r = r; self.g = g; self.b = b; self.a = a
        self.value = r | (g << 8) | (b << 16) | (a << 24)

class Tangent:
    SizeOf = 16
    def __init__(self):
        self.X = 0.0; self.Y = 0.0; self.Z = 0.0; self.W = 0.0

class PhysicsGeometry:
    def __init__(self):
        self.physicsGeom = 0
        self.flags = 0
        self.min = None
        self.max = None
        self.spring_angle = None
        self.spring_tension = None
        self.damping = None
        self.framemtx = None
    def readPhysicsGeometry(self, r) -> None:
        self.physicsGeom = r.readUInt32()
        self.flags = r.readUInt32()
        self.min = r.readVector3()
        self.max = r.readVector3()
        self.spring_angle = r.readVector3()
        self.spring_tension = r.readVector3()
        self.damping = r.readVector3()
        self.framemtx = r.readMatrix3x3()

class CompiledPhysicalBone:
    def __init__(self):
        self.BoneIndex = 0
        self.ParentOffset = 0
        self.NumChildren = 0
        self.ControllerID = 0
        self.prop = None
        self.PhysicsGeometry = PhysicsGeometry()
        self.offset = 0
        self.parentID = 0
        self.childIDs = []
    def readCompiledPhysicalBone(self, r) -> None:
        self.BoneIndex = r.readUInt32()
        self.ParentOffset = r.readUInt32()
        self.NumChildren = r.readUInt32()
        self.ControllerID = r.readUInt32()
        self.prop = r.readChars(32)
        self.PhysicsGeometry.readPhysicsGeometry(r)

class MeshBoneMapping:
    def __init__(self):
        self.BoneIndex = None
        self.Weight = None

class MeshMorphTargetVertex:
    _struct = ('<I3f', 16)
    def __init__(self, t=None):
        if t is None: self.VertexID = 0; self.Vertex = None; return
        self.VertexID = t[0]
        self.Vertex = array(t[1:4])

class TFace:
    _struct = ('<3H', 6)
    def __init__(self, t):
        self.I0, self.I1, self.I2 = t

class IntSkinVertex:
    def __init__(self):
        self.Obsolete0 = None
        self.Position = None
        self.Obsolete2 = None
        self.BoneIDs = None
        self.Weights = None
        self.Color = IRGBA()

class PhysicalProxy:
    def __init__(self):
        self.ID = 0
        self.FirstIndex = 0
        self.NumIndices = 0
        self.FirstVertex = 0
        self.NumVertices = 0
        self.Material = 0
        self.Vertices = None
        self.Indices = None

class DirectionalBlends:
    def __init__(self):
        self.AnimToken = ''
        self.AnimTokenCRC32 = 0
        self.ParaJointName = ''
        self.ParaJointIndex = -1
        self.RotParaJointIndex = -1
        self.StartJointName = ''
        self.StartJointIndex = -1
        self.RotStartJointIndex = -1
        self.ReferenceJointName = ''
        self.ReferenceJointIndex = -1

class BoneEntity:
    def __init__(self):
        self.Bone_Id = 0
        self.Parent_Id = 0
        self.Num_Children = 0
        self.Bone_Name_CRC32 = 0
        self.Properties = None
        self.Physics = None
