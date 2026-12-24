from __future__ import annotations
import random, struct
from numpy import array, float16
from openx.core import log
from gamex.families.Crytek.formats.binaryTypes import (
    ChunkType, FileVersion, DataStreamType, HelperType, MtlNameType, MtlNamePhysicsType, CtrlType,
    MeshSubset, Key, IRGBA, Tangent, RangeEntity, CompiledPhysicalBone, MeshBoneMapping,
    MeshMorphTargetVertex, TFace, IntSkinVertex, PhysicalProxy, enumOr)
from gamex.families.Crytek.formats.core.skinningInfo import SkinningInfo
from gamex.families.Crytek.formats.core.models.compiledBone import CompiledBone

def readFWString(r, length: int):
    if length == 0: return None
    return ''.join(r.readChars(length)).rstrip('\0')

def readVWString(r):
    return bytes(r.readToValue(b'\x00')).decode('utf-16-le')

def readL32WString(r, maxLength: int = 0):
    length = r.readUInt32()
    if maxLength > 0 and length > maxLength: raise Exception('string length exceeds maximum length')
    if length == 0: return None
    return ''.join(r.readChars(length)).rstrip('\0')

def readCStringArray(r, count: int):
    names = []
    for i in range(count):
        chars = []
        c = r.readChar()
        while c != '\0':
            chars.append(c)
            c = r.readChar()
        names.append(''.join(chars))
    return names

def readHalf(r) -> float:
    return float(struct.unpack('<e', struct.pack('<H', r.readUInt16()))[0])

def byte2HexIntFracToFloat2(hexString: str) -> float:
    sintPart, sfracPart = hexString[:2], hexString[2:4]
    intPart = int(sintPart, 16)
    if intPart >= 128: intPart -= 256
    num = int(sfracPart, 16)
    binaryFracPart = format(num & 0xFF, '08b')
    dec = 0.0
    for i, ch in enumerate(binaryFracPart):
        if ch == '0': continue
        dec += 2 ** ((i + 1) * -1)
    return intPart + dec

def readHalf16(r) -> float:
    return byte2HexIntFracToFloat2(format(r.readUInt16(), '04X')) / 127

def readHalfVector2(r): return array([readHalf(r), readHalf(r)])
def readHalfVector3(r): return array([readHalf(r), readHalf(r), readHalf(r)])
def readHalf16Vector3(r): return array([readHalf16(r), readHalf16(r), readHalf16(r)])

def swapEndianU32(v: int) -> int: return int.from_bytes(int(v).to_bytes(4, 'little', signed=False), 'big', signed=False)
def swapEndianI32(v: int) -> int: return int.from_bytes(int(v).to_bytes(4, 'little', signed=True), 'big', signed=True)
def swapEndianU16(v: int) -> int: return int.from_bytes(int(v).to_bytes(2, 'little', signed=False), 'big', signed=False)
def swapEndianI16(v: int) -> int: return int.from_bytes(int(v).to_bytes(2, 'little', signed=True), 'big', signed=True)
def swapEndianF32(v: float) -> float: return struct.unpack('>f', struct.pack('<f', v))[0]

def vec3(): return array([0.0, 0.0, 0.0])
def vec2(): return array([0.0, 0.0])

# Chunk
class Chunk:
    _abstract = True
    _rnd = random.Random()
    _alreadyPickedRandoms = set()
    _chunkFactoryCache = {}

    def __init__(self):
        self._header = None
        self._model = None
        self.Offset = 0
        self.ChunkType = 0
        self.Version = 0
        self.ID = 0
        self.Size = 0
        self.DataSize = 0
        self.SkippedBytes = {}

    @staticmethod
    def new(chunkType, version: int):
        match chunkType:
            case ChunkType.SourceInfo: return Chunk.newT(ChunkSourceInfo, version)
            case ChunkType.Timing: return Chunk.newT(ChunkTimingFormat, version)
            case ChunkType.ExportFlags: return Chunk.newT(ChunkExportFlags, version)
            case ChunkType.MtlName: return Chunk.newT(ChunkMtlName, version)
            case ChunkType.DataStream: return Chunk.newT(ChunkDataStream, version)
            case ChunkType.Mesh: return Chunk.newT(ChunkMesh, version)
            case ChunkType.MeshSubsets: return Chunk.newT(ChunkMeshSubsets, version)
            case ChunkType.Node: return Chunk.newT(ChunkNode, version)
            case ChunkType.Helper: return Chunk.newT(ChunkHelper, version)
            case ChunkType.Controller: return Chunk.newT(ChunkController, version)
            case ChunkType.SceneProps: return Chunk.newT(ChunkSceneProp, version)
            case ChunkType.MeshPhysicsData: return Chunk.newT(ChunkMeshPhysicsData, version)
            case ChunkType.BoneAnim: return Chunk.newT(ChunkBoneAnim, version)
            case ChunkType.CompiledBones: return Chunk.newT(ChunkCompiledBones, version)
            case ChunkType.CompiledPhysicalProxies: return Chunk.newT(ChunkCompiledPhysicalProxies, version)
            case ChunkType.CompiledPhysicalBones: return Chunk.newT(ChunkCompiledPhysicalBones, version)
            case ChunkType.CompiledIntSkinVertices: return Chunk.newT(ChunkCompiledIntSkinVertices, version)
            case ChunkType.CompiledMorphTargets: return Chunk.newT(ChunkCompiledMorphTargets, version)
            case ChunkType.CompiledExt2IntMap: return Chunk.newT(ChunkCompiledExtToIntMap, version)
            case ChunkType.CompiledIntFaces: return Chunk.newT(ChunkCompiledIntFaces, version)
            case ChunkType.CompiledBonesSC: return Chunk.newT(ChunkCompiledBones, version)
            case ChunkType.CompiledPhysicalBonesSC: return Chunk.newT(ChunkCompiledPhysicalBones, version)
            case ChunkType.CompiledExt2IntMapSC: return Chunk.newT(ChunkCompiledExtToIntMap, version)
            case ChunkType.CompiledIntFacesSC: return Chunk.newT(ChunkCompiledIntFaces, version)
            case ChunkType.CompiledIntSkinVerticesSC: return Chunk.newT(ChunkCompiledIntSkinVertices, version)
            case ChunkType.CompiledMorphTargetsSC: return Chunk.newT(ChunkCompiledMorphTargets, version)
            case ChunkType.CompiledPhysicalProxiesSC: return Chunk.newT(ChunkCompiledPhysicalProxies, version)
            case ChunkType.MtlNameIvo: return Chunk.newT(ChunkMtlName, version)
            case ChunkType.CompiledBonesIvo: return Chunk.newT(ChunkCompiledBones, version)
            case ChunkType.MeshIvo: return Chunk.newT(ChunkMesh, version)
            case ChunkType.IvoSkin: return Chunk.newT(ChunkIvoSkin, version)
            case ChunkType.BinaryXmlDataSC: return Chunk.newT(ChunkBinaryXmlData, version)
            case ChunkType.BoneNameList: return Chunk.newT(ChunkBoneNameList, version)
            case ChunkType.MeshMorphTarget: return Chunk.newT(ChunkMeshMorphTargets, version)
            case ChunkType.Mtl: return ChunkUnknown()
            case _: return ChunkUnknown()

    @staticmethod
    def newT(cls, version: int):
        versionMap = Chunk._chunkFactoryCache.get(cls)
        if versionMap is None:
            versionMap = {}
            Chunk._chunkFactoryCache[cls] = versionMap
        if version not in versionMap:
            name = f'{cls.__name__}_{format(version, "X")}'
            targetType = globals().get(name)
            factory = None
            if targetType is not None and isinstance(targetType, type) and not targetType.__dict__.get('_abstract', False) and issubclass(targetType, cls):
                factory = targetType
            versionMap[version] = factory
        factory = versionMap[version]
        if factory is None: raise Exception(f'Version {format(version, "X")} of {cls.__name__} is not supported')
        return factory()

    def load(self, model, header) -> None:
        self._model = model
        self._header = header

    def skipBytes(self, r, bytesToSkip: int) -> None:
        if bytesToSkip == 0: return
        if r.tell() > self.Offset + self.Size and self.Size > 0: log.info(f'Buffer Overflow in {type(self).__name__} 0x{self.ID:X} ({r.tell() - self.Offset - self.Size} bytes)')
        if r.length < self.Offset + self.Size: log.info(f'Corrupt Headers in {type(self).__name__} 0x{self.ID:X}')
        for i in range(int(bytesToSkip)): self.SkippedBytes[r.tell() - self.Offset] = r.readByte()

    def skipBytesRemaining(self, r) -> None:
        self.skipBytes(r, self.Size - max(r.tell() - self.Offset, 0))

    def read(self, r) -> None:
        if r is None: raise Exception('r')
        self.ChunkType = self._header.ChunkType
        self.Version = self._header.Version
        self.Offset = self._header.Offset
        self.ID = self._header.ID
        self.Size = self._header.Size
        self.DataSize = self.Size
        r.seek(self._header.Offset)
        if self._model.FileVersion == FileVersion.CryTek_3_4 or self._model.FileVersion == FileVersion.CryTek_3_5:
            self.ChunkType = enumOr(ChunkType, r.readUInt32())
            self.Version = r.readUInt32()
            self.Offset = r.readUInt32()
            self.ID = r.readInt32()
            self.DataSize = self.Size - 16
        if self.Offset != self._header.Offset or self.Size != self._header.Size:
            log.info('Conflict in chunk definition')
            log.info(f'{self._header.Offset:X}+{self._header.Size:X}')
            log.info(f'{self.Offset:X}+{self.Size:X}')

    def getSkinningInfo(self):
        if self._model.SkinningInfo is None: self._model.SkinningInfo = SkinningInfo()
        return self._model.SkinningInfo

    def write(self, w) -> None: raise NotImplementedError()

    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, Ver: {self.Version:X}, Offset: {self.Offset:X}, ID: {self.ID:X}, Size: {self.Size}'

    @staticmethod
    def getNextRandom() -> int:
        available = False
        rand = 0
        while not available:
            rand = Chunk._rnd.randrange(100000)
            if rand not in Chunk._alreadyPickedRandoms:
                Chunk._alreadyPickedRandoms.add(rand)
                available = True
        return rand

# ChunkBinaryXmlData
class ChunkBinaryXmlData(Chunk):
    _abstract = True

# ChunkBinaryXmlData_3
class ChunkBinaryXmlData_3(ChunkBinaryXmlData):
    def __init__(self):
        super().__init__()
        self.Data = None
    def read(self, r) -> None:
        super().read(r)
        from gamex.families.Crytek.formats.cryengine.binary import Binary_CryXml
        self.Data = Binary_CryXml(r, True)

# ChunkBoneAnim
class ChunkBoneAnim(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.NumBones = 0

# ChunkBoneAnim_290
class ChunkBoneAnim_290(ChunkBoneAnim):
    def read(self, r) -> None:
        super().read(r)

# ChunkBoneNameList
class ChunkBoneNameList(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.NumEntities = 0
        self.BoneNames = None
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}, Number of Targets: {self.NumEntities}'

# ChunkBoneNameList_745
class ChunkBoneNameList_745(ChunkBoneNameList):
    def read(self, r) -> None:
        super().read(r)
        self.BoneNames = readVWString(r).split(' ')

# ChunkCompiledBones
class ChunkCompiledBones(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.RootBoneName = None
        self.RootBone = None
        self.NumBones = 0
        self.BoneList = []
    def getAllChildBones(self, bone):
        return [a for a in self.BoneList if a.ControllerID in bone.childIDs] if bone.numChildren > 0 else None
    def getBoneNames(self): return [a.boneName for a in self.BoneList]
    def addChildIDToParent(self, bone) -> None:
        if bone.parentID != 0:
            parent = next((a for a in self.BoneList if a.ControllerID == bone.parentID), None)
            if parent is not None: parent.childIDs.append(bone.ControllerID)
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}'

# ChunkCompiledBones_800
class ChunkCompiledBones_800(ChunkCompiledBones):
    def read(self, r) -> None:
        super().read(r)
        self.skipBytes(r, 32)
        self.NumBones = int((self.Size - 32) / 584)
        for i in range(self.NumBones):
            bone = CompiledBone()
            bone.readCompiledBone_800(r)
            if self.RootBone is None: self.RootBone = bone
            if bone.offsetParent != 0: bone.ParentBone = self.BoneList[i + bone.offsetParent]
            bone.parentID = bone.ParentBone.ControllerID if bone.ParentBone is not None else 0
            self.BoneList.append(bone)
        for bone in self.BoneList: self.addChildIDToParent(bone)
        skin = self.getSkinningInfo()
        skin.HasSkinningInfo = True
        skin.CompiledBones = self.BoneList

# ChunkCompiledBones_801
class ChunkCompiledBones_801(ChunkCompiledBones):
    def read(self, r) -> None:
        super().read(r)
        self.skipBytes(r, 32)
        self.NumBones = int((self.Size - 48) / 324)
        for i in range(self.NumBones):
            bone = CompiledBone()
            bone.readCompiledBone_801(r)
            if self.RootBone is None: self.RootBone = bone
            if bone.offsetParent != 0: bone.ParentBone = self.BoneList[i + bone.offsetParent]
            bone.parentID = bone.ParentBone.ControllerID if bone.ParentBone is not None else 0
            self.BoneList.append(bone)
        for bone in self.BoneList: self.addChildIDToParent(bone)
        skin = self.getSkinningInfo()
        skin.HasSkinningInfo = True
        skin.CompiledBones = self.BoneList

# ChunkCompiledBones_900
class ChunkCompiledBones_900(ChunkCompiledBones):
    def read(self, r) -> None:
        super().read(r)
        self.NumBones = r.readInt32()
        for i in range(self.NumBones):
            bone = CompiledBone()
            bone.readCompiledBone_900(r)
            if self.RootBone is None: self.RootBone = bone
            self.BoneList.append(bone)
        boneNames = readCStringArray(r, self.NumBones)
        for i in range(self.NumBones):
            self.BoneList[i].boneName = boneNames[i]
            self.setParentBone(self.BoneList[i])
            self.addChildIDToParent(self.BoneList[i])
        skin = self.getSkinningInfo()
        skin.CompiledBones = []
        skin.HasSkinningInfo = True
        skin.CompiledBones = self.BoneList
    def setParentBone(self, bone) -> None:
        if bone.offsetParent != -1:
            bone.parentID = self.BoneList[bone.offsetParent].ControllerID
            bone.ParentBone = self.BoneList[bone.offsetParent]

# ChunkCompiledExtToIntMap
class ChunkCompiledExtToIntMap(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.Reserved = 0
        self.NumExtVertices = 0
        self.Source = None
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}'

# ChunkCompiledExtToIntMap_800
class ChunkCompiledExtToIntMap_800(ChunkCompiledExtToIntMap):
    def read(self, r) -> None:
        super().read(r)
        self.NumExtVertices = int(self.DataSize / 2)
        self.Source = r.readPArray(None, '<H', self.NumExtVertices)
        skin = self.getSkinningInfo()
        skin.Ext2IntMap = list(self.Source)
        skin.HasIntToExtMapping = True

# ChunkCompiledIntFaces
class ChunkCompiledIntFaces(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.Reserved = 0
        self.NumIntFaces = 0
        self.Faces = None

# ChunkCompiledIntFaces_800
class ChunkCompiledIntFaces_800(ChunkCompiledIntFaces):
    def read(self, r) -> None:
        super().read(r)
        self.NumIntFaces = int(self.DataSize / 6)
        self.Faces = r.readSArray(TFace, self.NumIntFaces)
        skin = self.getSkinningInfo()
        skin.IntFaces = list(self.Faces)

# ChunkCompiledIntSkinVertices
class ChunkCompiledIntSkinVertices(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.Reserved = 0
        self.NumIntVertices = 0
        self.IntSkinVertices = None

# ChunkCompiledIntSkinVertices_800
class ChunkCompiledIntSkinVertices_800(ChunkCompiledIntSkinVertices):
    def read(self, r) -> None:
        super().read(r)
        self.skipBytes(r, 32)
        self.NumIntVertices = int((self.Size - 32) / 64)
        self.IntSkinVertices = [IntSkinVertex() for i in range(self.NumIntVertices)]
        for i in range(self.NumIntVertices):
            self.IntSkinVertices[i].Obsolete0 = r.readVector3()
            self.IntSkinVertices[i].Position = r.readVector3()
            self.IntSkinVertices[i].Obsolete2 = r.readVector3()
            self.IntSkinVertices[i].BoneIDs = r.readPArray(None, '<H', 4)
            self.IntSkinVertices[i].Weights = r.readPArray(None, '<f', 4)
            self.IntSkinVertices[i].Color.value = r.readInt32()
        skin = self.getSkinningInfo()
        skin.IntVertices = list(self.IntSkinVertices)

# ChunkCompiledIntSkinVertices_801
class ChunkCompiledIntSkinVertices_801(ChunkCompiledIntSkinVertices):
    def read(self, r) -> None:
        super().read(r)
        self.skipBytes(r, 32)
        self.NumIntVertices = int((self.Size - 32) / 40)
        self.IntSkinVertices = [IntSkinVertex() for i in range(self.NumIntVertices)]
        for i in range(self.NumIntVertices):
            self.IntSkinVertices[i].Position = r.readVector3()
            self.IntSkinVertices[i].BoneIDs = r.readPArray(None, '<H', 4)
            self.IntSkinVertices[i].Weights = r.readPArray(None, '<f', 4)
            self.IntSkinVertices[i].Color.value = r.readInt32()
        skin = self.getSkinningInfo()
        skin.IntVertices = list(self.IntSkinVertices)

# ChunkCompiledMorphTargets
class ChunkCompiledMorphTargets(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.NumberOfMorphTargets = 0
        self.MorphTargetVertices = None

# ChunkCompiledMorphTargets_800
class ChunkCompiledMorphTargets_800(ChunkCompiledMorphTargets):
    def read(self, r) -> None:
        super().read(r)
        self.NumberOfMorphTargets = r.readUInt32()
        self.MorphTargetVertices = r.readSArray(MeshMorphTargetVertex, self.NumberOfMorphTargets)
        skin = self.getSkinningInfo()

# ChunkCompiledMorphTargets_801
class ChunkCompiledMorphTargets_801(ChunkCompiledMorphTargets):
    def read(self, r) -> None:
        super().read(r)
        skin = self.getSkinningInfo()

# ChunkCompiledPhysicalBones
class ChunkCompiledPhysicalBones(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.Reserved = None
        self.RootPhysicalBone = None
        self.NumBones = 0
        self.PhysicalBoneDictionary = {}
        self.PhysicalBoneList = []
    def addChildIDToParent(self, bone) -> None:
        if bone.parentID != 0:
            parent = next((a for a in self.PhysicalBoneList if a.ControllerID == bone.parentID), None)
            if parent is not None: parent.childIDs.append(bone.ControllerID)
    def getAllChildBones(self, bone):
        return [a for a in self.PhysicalBoneList if a.ControllerID in bone.childIDs] if bone.NumChildren > 0 else None
    def getTransformFromParts(self, localTranslation, localRotation):
        return array([
            [localRotation[0, 0], localRotation[0, 1], localRotation[0, 2], localTranslation[0]],
            [localRotation[1, 0], localRotation[1, 1], localRotation[1, 2], localTranslation[1]],
            [localRotation[2, 0], localRotation[2, 1], localRotation[2, 2], localTranslation[2]],
            [0.0, 0.0, 0.0, 1.0],
        ])
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}'

# ChunkCompiledPhysicalBones_800
class ChunkCompiledPhysicalBones_800(ChunkCompiledPhysicalBones):
    def read(self, r) -> None:
        super().read(r)
        self.skipBytes(r, 32)
        self.NumBones = int((self.Size - 32) / 152)
        for i in range(self.NumBones):
            bone = CompiledPhysicalBone()
            bone.readCompiledPhysicalBone(r)
            if self.RootPhysicalBone is not None: self.RootPhysicalBone = bone
            self.PhysicalBoneList.append(bone)
            self.PhysicalBoneDictionary[i] = bone
        for bone in self.PhysicalBoneList: self.addChildIDToParent(bone)
        skin = self.getSkinningInfo()

# ChunkCompiledPhysicalProxies
class ChunkCompiledPhysicalProxies(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.Flags2 = 0
        self.NumPhysicalProxies = 0
        self.BytesPerElement = 0
        self.PhysicalProxies = None

# ChunkCompiledPhysicalProxies_800
class ChunkCompiledPhysicalProxies_800(ChunkCompiledPhysicalProxies):
    def read(self, r) -> None:
        super().read(r)
        self.NumPhysicalProxies = r.readUInt32()
        self.PhysicalProxies = [PhysicalProxy() for i in range(self.NumPhysicalProxies)]
        for i in range(self.NumPhysicalProxies):
            proxy = self.PhysicalProxies[i]
            proxy.ID = r.readUInt32()
            proxy.NumVertices = r.readUInt32()
            proxy.NumIndices = r.readUInt32()
            proxy.Material = r.readUInt32()
            proxy.Vertices = r.readPArray(None, '<3f', proxy.NumVertices)
            proxy.Indices = r.readPArray(None, '<H', proxy.NumIndices)
            self.skipBytes(r, proxy.Material)
        skin = self.getSkinningInfo()
        skin.PhysicalBoneMeshes = list(self.PhysicalProxies)

# ChunkController
class ChunkController(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.ControllerType = 0
        self.NumKeys = 0
        self.ControllerFlags = 0
        self.ControllerID = 0
        self.Keys = None
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}, Number of Keys: {self.NumKeys}, Controller ID: {self.ControllerID:X}, Controller Type: {self.ControllerType}, Controller Flags: {self.ControllerFlags}'

# ChunkController_826
class ChunkController_826(ChunkController):
    def read(self, r) -> None:
        super().read(r)
        self.ControllerType = enumOr(CtrlType, r.readUInt32())
        self.NumKeys = r.readUInt32()
        self.ControllerFlags = r.readUInt32()
        self.ControllerID = r.readUInt32()
        self.Keys = [Key() for i in range(self.NumKeys)]
        for i in range(self.NumKeys):
            self.Keys[i].Time = r.readInt32()
            self.Keys[i].AbsPos = r.readVector3()
            self.Keys[i].RelPos = r.readVector3()

# ChunkDataStream
class ChunkDataStream(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.Flags = 0
        self.Flags1 = 0
        self.Flags2 = 0
        self.DataStreamType = 0
        self.NumElements = 0
        self.BytesPerElement = 0
        self.Reserved1 = 0
        self.Reserved2 = 0
        self.Vertices = None
        self.Normals = None
        self.UVs = None
        self.Indices = None
        self.Colors = None
        self.Tangents = None
        self.ShCoeffs = None
        self.ShapeDeformation = None
        self.BoneMap = None
        self.FaceMap = None
        self.VertMats = None

def _tangents(num):
    return [[Tangent(), Tangent()] for i in range(num)]

def _readTangent16(r, t) -> None:
    t.X = r.readInt16(); t.Y = r.readInt16(); t.Z = r.readInt16(); t.W = r.readInt16()

def _readTangent8(r, t) -> None:
    t.W = r.readSByte() / 127; t.X = r.readSByte() / 127; t.Y = r.readSByte() / 127; t.Z = r.readSByte() / 127

def _normalFromTangents(tangents):
    n = vec3()
    n[0] = tangents[0].Y * tangents[1].Z - tangents[0].Z * tangents[1].Y
    n[1] = 0 - (tangents[0].X * tangents[1].Z - tangents[0].Z * tangents[1].X)
    n[2] = tangents[0].X * tangents[1].Y - tangents[0].Y * tangents[1].X
    return n

# ChunkDataStream_800
class ChunkDataStream_800(ChunkDataStream):
    def __init__(self):
        super().__init__()
        self.starCitizenFlag = 0
    def read(self, r) -> None:
        super().read(r)
        self.Flags2 = r.readUInt32()
        self.DataStreamType = enumOr(DataStreamType, r.readUInt32())
        self.NumElements = r.readUInt32()
        if self._model.FileVersion == FileVersion.CryTek_3_5 or self._model.FileVersion == FileVersion.CryTek_3_4: self.BytesPerElement = r.readUInt32()
        elif self._model.FileVersion == FileVersion.CryTek_3_6:
            self.BytesPerElement = r.readInt16(); r.readInt16()
        self.skipBytes(r, 8)
        match self.DataStreamType:
            case DataStreamType.VERTICES:
                match self.BytesPerElement:
                    case 12: self.Vertices = r.readPArray(None, '<3f', self.NumElements)
                    case 8:
                        self.Vertices = [None] * self.NumElements
                        for i in range(self.NumElements):
                            self.Vertices[i] = readHalfVector3(r); r.readUInt16()
                    case 16:
                        self.Vertices = [None] * self.NumElements
                        for i in range(self.NumElements):
                            self.Vertices[i] = r.readVector3(); self.skipBytes(r, 4)
            case DataStreamType.INDICES:
                if self.BytesPerElement == 2:
                    self.Indices = [0] * self.NumElements
                    for i in range(self.NumElements): self.Indices[i] = r.readUInt16()
                elif self.BytesPerElement == 4: self.Indices = r.readPArray(None, '<I', self.NumElements)
            case DataStreamType.NORMALS: self.Normals = r.readPArray(None, '<3f', self.NumElements)
            case DataStreamType.UVS: self.UVs = r.readPArray(None, '<2f', self.NumElements)
            case DataStreamType.TANGENTS:
                self.Tangents = _tangents(self.NumElements)
                self.Normals = [vec3() for i in range(self.NumElements)]
                for i in range(self.NumElements):
                    match self.BytesPerElement:
                        case 0x10:
                            _readTangent16(r, self.Tangents[i][0])
                            _readTangent16(r, self.Tangents[i][1])
                        case 0x08:
                            _readTangent8(r, self.Tangents[i][0])
                            _readTangent8(r, self.Tangents[i][1])
                            self.Normals[i] = _normalFromTangents(self.Tangents[i])
                        case _: raise Exception('Need to add new Tangent Size')
            case DataStreamType.COLORS:
                match self.BytesPerElement:
                    case 3:
                        self.Colors = [None] * self.NumElements
                        for i in range(self.NumElements):
                            self.Colors[i] = IRGBA(r.readByte(), r.readByte(), r.readByte(), 255)
                    case 4:
                        self.Colors = [IRGBA(r.readByte(), r.readByte(), r.readByte(), r.readByte()) for i in range(self.NumElements)]
                    case _:
                        log.info('Unknown Color Depth'); self.skipBytes(r, self.NumElements * self.BytesPerElement)
            case DataStreamType.VERTSUVS:
                self.Vertices = [None] * self.NumElements
                self.Normals = [vec3() for i in range(self.NumElements)]
                self.Colors = [IRGBA() for i in range(self.NumElements)]
                self.UVs = [vec2() for i in range(self.NumElements)]
                match self.BytesPerElement:
                    case 20:
                        for i in range(self.NumElements):
                            self.Vertices[i] = r.readVector3()
                            self.Normals[i][0] = r.readSByte() / 127
                            self.Normals[i][1] = r.readSByte() / 127
                            self.Normals[i][2] = r.readSByte() / 127
                            r.readSByte()
                            self.UVs[i][0] = readHalf(r)
                            self.UVs[i][1] = readHalf(r)
                    case 16 if self.starCitizenFlag == 257:
                        for i in range(self.NumElements):
                            self.Vertices[i] = readHalf16Vector3(r)
                            self.skipBytes(r, 2)
                            self.Colors[i] = IRGBA(b=r.readByte(), g=r.readByte(), r=r.readByte(), a=r.readByte())
                            a, g = self.Colors[i].a, self.Colors[i].g
                            self.Colors[i].a = g; self.Colors[i].g = a
                            self.UVs[i][0] = readHalf(r)
                            self.UVs[i][1] = readHalf(r)
                    case 16 if self.starCitizenFlag != 257:
                        self.Normals = [None] * self.NumElements
                        for i in range(self.NumElements):
                            self.Vertices[i] = readHalfVector3(r)
                            self.Normals[i] = readHalfVector3(r)
                            self.UVs[i] = readHalfVector2(r)
                    case _:
                        log.info('Unknown VertUV structure')
                        self.skipBytes(r, self.NumElements * self.BytesPerElement)
            case DataStreamType.BONEMAP:
                skin = self.getSkinningInfo()
                skin.HasBoneMapDatastream = True
                skin.BoneMapping = []
                for i in range(self.NumElements):
                    mapping = MeshBoneMapping()
                    match self.BytesPerElement:
                        case 8:
                            mapping.BoneIndex = [0] * 4
                            mapping.Weight = [0] * 4
                            for j in range(4): mapping.BoneIndex[j] = r.readByte()
                            for j in range(4): mapping.Weight[j] = r.readByte()
                            skin.BoneMapping.append(mapping)
                        case 12:
                            mapping.BoneIndex = [0] * 4
                            mapping.Weight = [0] * 4
                            for j in range(4): mapping.BoneIndex[j] = r.readUInt16()
                            for j in range(4): mapping.Weight[j] = r.readByte()
                            skin.BoneMapping.append(mapping)
                        case _: log.info('Unknown BoneMapping structure')
            case DataStreamType.QTANGENTS:
                self.Tangents = _tangents(self.NumElements)
                self.Normals = [vec3() for i in range(self.NumElements)]
                for i in range(self.NumElements):
                    _readTangent8(r, self.Tangents[i][0])
                    _readTangent8(r, self.Tangents[i][1])
                    self.Normals[i] = _normalFromTangents(self.Tangents[i])
            case _: log.info('***** Unknown DataStream Type *****')

# ChunkDataStream_80000800
class ChunkDataStream_80000800(ChunkDataStream):
    def read(self, r) -> None:
        super().read(r)
        self.Flags2 = swapEndianU32(r.readUInt32())
        self.DataStreamType = enumOr(DataStreamType, swapEndianU32(r.readUInt32()))
        self.NumElements = swapEndianU32(r.readUInt32())
        self.BytesPerElement = swapEndianU32(r.readUInt32())
        self.skipBytes(r, 8)
        match self.DataStreamType:
            case DataStreamType.VERTICES:
                self.Vertices = [vec3() for i in range(self.NumElements)]
                match self.BytesPerElement:
                    case 12:
                        for i in range(self.NumElements):
                            self.Vertices[i][0] = swapEndianF32(r.readSingle())
                            self.Vertices[i][1] = swapEndianF32(r.readSingle())
                            self.Vertices[i][2] = swapEndianF32(r.readSingle())
            case DataStreamType.INDICES:
                self.Indices = [0] * self.NumElements
                if self.BytesPerElement == 2:
                    for i in range(self.NumElements): self.Indices[i] = swapEndianU16(r.readUInt16())
                elif self.BytesPerElement == 4:
                    for i in range(self.NumElements): self.Indices[i] = swapEndianU32(r.readUInt32())
            case DataStreamType.NORMALS:
                self.Normals = [vec3() for i in range(self.NumElements)]
                for i in range(self.NumElements):
                    self.Normals[i][0] = swapEndianF32(r.readSingle())
                    self.Normals[i][1] = swapEndianF32(r.readSingle())
                    self.Normals[i][2] = swapEndianF32(r.readSingle())
            case DataStreamType.UVS:
                self.UVs = [vec2() for i in range(self.NumElements)]
                for i in range(self.NumElements):
                    self.Normals[i][0] = swapEndianF32(r.readSingle())
                    self.Normals[i][1] = swapEndianF32(r.readSingle())
            case DataStreamType.TANGENTS:
                self.Tangents = _tangents(self.NumElements)
                self.Normals = [vec3() for i in range(self.NumElements)]
                for i in range(self.NumElements):
                    match self.BytesPerElement:
                        case 0x10:
                            self.Tangents[i][0].X = swapEndianI16(r.readInt16())
                            self.Tangents[i][0].Y = swapEndianI16(r.readInt16())
                            self.Tangents[i][0].Z = swapEndianI16(r.readInt16())
                            self.Tangents[i][0].W = swapEndianI16(r.readInt16())
                            self.Tangents[i][1].X = swapEndianI16(r.readInt16())
                            self.Tangents[i][1].Y = swapEndianI16(r.readInt16())
                            self.Tangents[i][1].Z = swapEndianI16(r.readInt16())
                            self.Tangents[i][1].W = swapEndianI16(r.readInt16())
                        case 0x08:
                            _readTangent8(r, self.Tangents[i][0])
                            _readTangent8(r, self.Tangents[i][1])
                        case _: raise Exception('Need to add new Tangent Size')
            case DataStreamType.COLORS:
                match self.BytesPerElement:
                    case 3:
                        self.Colors = [None] * self.NumElements
                        for i in range(self.NumElements):
                            self.Colors[i] = IRGBA(r.readByte(), r.readByte(), r.readByte(), 255)
                    case 4:
                        self.Colors = [IRGBA(r.readByte(), r.readByte(), r.readByte(), r.readByte()) for i in range(self.NumElements)]
                    case _:
                        log.info('Unknown Color Depth'); self.skipBytes(r, self.NumElements * self.BytesPerElement)
            case DataStreamType.BONEMAP:
                skin = self.getSkinningInfo()
                skin.HasBoneMapDatastream = True
                skin.BoneMapping = []
                for i in range(self.NumElements):
                    mapping = MeshBoneMapping()
                    match self.BytesPerElement:
                        case 8:
                            mapping.BoneIndex = [0] * 4
                            mapping.Weight = [0] * 4
                            for j in range(4): mapping.BoneIndex[j] = r.readByte()
                            for j in range(4): mapping.Weight[j] = r.readByte()
                            skin.BoneMapping.append(mapping)
                        case 12:
                            mapping.BoneIndex = [0] * 4
                            mapping.Weight = [0] * 4
                            for j in range(4): mapping.BoneIndex[j] = swapEndianU16(r.readUInt16())
                            for j in range(4): mapping.Weight[j] = r.readByte()
                            skin.BoneMapping.append(mapping)
                        case _: log.info('Unknown BoneMapping structure')
            case DataStreamType.QTANGENTS:
                self.Tangents = _tangents(self.NumElements)
                self.Normals = [vec3() for i in range(self.NumElements)]
                for i in range(self.NumElements):
                    _readTangent8(r, self.Tangents[i][0])
                    _readTangent8(r, self.Tangents[i][1])
                    self.Normals[i] = _normalFromTangents(self.Tangents[i])
            case _: log.info('***** Unknown DataStream Type *****')

# ChunkDataStream_801
class ChunkDataStream_801(ChunkDataStream):
    def read(self, r) -> None:
        super().read(r)
        self.Flags2 = r.readUInt32()
        self.DataStreamType = enumOr(DataStreamType, r.readUInt32())
        self.skipBytes(r, 4)
        self.NumElements = r.readUInt32()
        self.BytesPerElement = r.readUInt32()
        self.skipBytes(r, 8)
        match self.DataStreamType:
            case DataStreamType.VERTICES:
                match self.BytesPerElement:
                    case 12: self.Vertices = r.readPArray(None, '<3f', self.NumElements)
                    case 8:
                        self.Vertices = [None] * self.NumElements
                        for i in range(self.NumElements):
                            self.Vertices[i] = readHalfVector3(r); r.readUInt16()
                    case 16:
                        self.Vertices = [None] * self.NumElements
                        for i in range(self.NumElements):
                            self.Vertices[i] = r.readVector3(); self.skipBytes(r, 4)
            case DataStreamType.INDICES:
                if self.BytesPerElement == 2:
                    self.Indices = [0] * self.NumElements
                    for i in range(self.NumElements): self.Indices[i] = r.readUInt16()
                elif self.BytesPerElement == 4: self.Indices = r.readPArray(None, '<I', self.NumElements)
            case DataStreamType.NORMALS: self.Normals = r.readPArray(None, '<3f', self.NumElements)
            case DataStreamType.UVS: self.UVs = r.readPArray(None, '<2f', self.NumElements)
            case DataStreamType.TANGENTS:
                self.Tangents = _tangents(self.NumElements)
                self.Normals = [vec3() for i in range(self.NumElements)]
                for i in range(self.NumElements):
                    match self.BytesPerElement:
                        case 0x10:
                            _readTangent16(r, self.Tangents[i][0])
                            _readTangent16(r, self.Tangents[i][1])
                        case 0x08:
                            _readTangent8(r, self.Tangents[i][0])
                            _readTangent8(r, self.Tangents[i][1])
                        case _: raise Exception('Need to add new Tangent Size')
            case DataStreamType.COLORS:
                match self.BytesPerElement:
                    case 3:
                        self.Colors = [None] * self.NumElements
                        for i in range(self.NumElements):
                            self.Colors[i] = IRGBA(r.readByte(), r.readByte(), r.readByte(), 255)
                    case 4:
                        self.Colors = [IRGBA(r.readByte(), r.readByte(), r.readByte(), r.readByte()) for i in range(self.NumElements)]
                    case _:
                        log.info('Unknown Color Depth'); self.skipBytes(r, self.NumElements * self.BytesPerElement)
            case DataStreamType.VERTSUVS:
                self.Vertices = [None] * self.NumElements
                self.Normals = [vec3() for i in range(self.NumElements)]
                self.Colors = [IRGBA() for i in range(self.NumElements)]
                self.UVs = [vec2() for i in range(self.NumElements)]
                match self.BytesPerElement:
                    case 20:
                        for i in range(self.NumElements):
                            self.Vertices[i] = r.readVector3()
                            self.Normals[i][0] = r.readSByte() / 127
                            self.Normals[i][1] = r.readSByte() / 127
                            self.Normals[i][2] = r.readSByte() / 127
                            r.readSByte()
                            self.UVs[i][0] = readHalf(r)
                            self.UVs[i][1] = readHalf(r)
                    case 16:
                        for i in range(self.NumElements):
                            self.Vertices[i] = readHalf16Vector3(r)
                            self.skipBytes(r, 2)
                            quat = array([
                                (r.readByte() - 128.0) / 127.5,
                                (r.readByte() - 128.0) / 127.5,
                                (r.readByte() - 128.0) / 127.5,
                                (r.readByte() - 128.0) / 127.5])
                            self.Normals[i][0] = 2 * (quat[0] * quat[2] + quat[1] * quat[3])
                            self.Normals[i][1] = 2 * (quat[1] * quat[2] - quat[0] * quat[3])
                            self.Normals[i][2] = (2 * (quat[2] * quat[2] + quat[3] * quat[3])) - 1
                            self.UVs[i][0] = readHalf(r)
                            self.UVs[i][1] = readHalf(r)
                    case _:
                        log.info('Unknown VertUV structure')
                        self.skipBytes(r, self.NumElements * self.BytesPerElement)
            case DataStreamType.BONEMAP:
                skin = self.getSkinningInfo()
                skin.HasBoneMapDatastream = True
                skin.BoneMapping = []
                for i in range(self.NumElements):
                    mapping = MeshBoneMapping()
                    match self.BytesPerElement:
                        case 8:
                            mapping.BoneIndex = [0] * 4
                            mapping.Weight = [0] * 4
                            for j in range(4): mapping.BoneIndex[j] = r.readByte()
                            for j in range(4): mapping.Weight[j] = r.readByte()
                            skin.BoneMapping.append(mapping)
                        case 12:
                            mapping.BoneIndex = [0] * 4
                            mapping.Weight = [0] * 4
                            for j in range(4): mapping.BoneIndex[j] = r.readUInt16()
                            for j in range(4): mapping.Weight[j] = r.readByte()
                            skin.BoneMapping.append(mapping)
                        case _: log.info('Unknown BoneMapping structure')
            case DataStreamType.QTANGENTS:
                self.Tangents = _tangents(self.NumElements)
                self.Normals = [vec3() for i in range(self.NumElements)]
                for i in range(self.NumElements):
                    _readTangent8(r, self.Tangents[i][0])
                    _readTangent8(r, self.Tangents[i][1])
                    self.Normals[i] = _normalFromTangents(self.Tangents[i])
            case _: log.info('***** Unknown DataStream Type *****')

# ChunkDataStream_900
class ChunkDataStream_900(ChunkDataStream):
    def __init__(self, numElements: int):
        super().__init__()
        self.NumElements = numElements
    def read(self, r) -> None:
        super().read(r)
        self.DataStreamType = enumOr(DataStreamType, r.readUInt32())
        self.skipBytes(r, 4)
        self.BytesPerElement = r.readUInt32()
        match self.DataStreamType:
            case DataStreamType.IVOINDICES:
                if self.BytesPerElement == 2:
                    self.Indices = [0] * self.NumElements
                    for i in range(self.NumElements): self.Indices[i] = r.readUInt16()
                    if self.NumElements % 2 == 1: self.skipBytes(r, 2)
                    else:
                        peek = chr(r.readByte())
                        r.seek(r.tell() - 1)
                        if peek == '\0': self.skipBytes(r, 4)
                elif self.BytesPerElement == 4: self.Indices = r.readPArray(None, '<I', self.NumElements)
            case DataStreamType.IVOVERTSUVS:
                self.Vertices = [None] * self.NumElements
                self.Normals = [vec3() for i in range(self.NumElements)]
                self.Colors = [IRGBA() for i in range(self.NumElements)]
                self.UVs = [vec2() for i in range(self.NumElements)]
                match self.BytesPerElement:
                    case 20:
                        for i in range(self.NumElements):
                            self.Vertices[i] = r.readVector3()
                            self.Colors[i] = IRGBA(b=r.readByte(), g=r.readByte(), r=r.readByte(), a=r.readByte())
                            a, g = self.Colors[i].a, self.Colors[i].g
                            self.Colors[i].a = g; self.Colors[i].g = a
                            self.UVs[i][0] = readHalf(r)
                            self.UVs[i][1] = readHalf(r)
                        if self.NumElements % 2 == 1: self.skipBytes(r, 4)
            case DataStreamType.IVONORMALS | DataStreamType.IVONORMALS2:
                match self.BytesPerElement:
                    case 4:
                        self.Normals = [vec3() for i in range(self.NumElements)]
                        for i in range(self.NumElements):
                            x = r.readSByte() / 128
                            y = r.readSByte() / 128
                            z = r.readSByte() / 128
                            w = r.readSByte() / 128
                            self.Normals[i][0] = 2.0 * (x * z + y * w)
                            self.Normals[i][1] = 2.0 * (y * z - x * w)
                            self.Normals[i][2] = (2.0 * (z * z + w * w)) - 1.0
                        if self.NumElements % 2 == 1: self.skipBytes(r, 4)
                    case _:
                        log.info('Unknown Normals Format'); self.skipBytes(r, self.NumElements * self.BytesPerElement)
            case DataStreamType.IVONORMALS3: pass
            case DataStreamType.IVOTANGENTS:
                self.Tangents = _tangents(self.NumElements)
                self.Normals = [vec3() for i in range(self.NumElements)]
                for i in range(self.NumElements):
                    _readTangent8(r, self.Tangents[i][0])
                    _readTangent8(r, self.Tangents[i][1])
                    self.Normals[i] = _normalFromTangents(self.Tangents[i])
            case DataStreamType.IVOBONEMAP:
                skin = self.getSkinningInfo()
                skin.HasBoneMapDatastream = True
                skin.BoneMapping = []
                match self.BytesPerElement:
                    case 12:
                        for i in range(self.NumElements):
                            mapping = MeshBoneMapping()
                            for j in range(4): mapping.BoneIndex[j] = r.readUInt16()
                            for j in range(4): mapping.Weight[j] = r.readByte()
                            skin.BoneMapping.append(mapping)
                        if self.NumElements % 2 == 1: self.skipBytes(r, 4)
                    case _: log.info('Unknown BoneMapping structure')
            case DataStreamType.IVOUNKNOWN2: pass

# ChunkExportFlags
class ChunkExportFlags(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.ChunkOffset = 0
        self.Flags = 0
        self.RCVersion = None
        self.RCVersionString = None
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}, Version: {self.Version}'

# ChunkExportFlags_1
class ChunkExportFlags_1(ChunkExportFlags):
    def read(self, r) -> None:
        super().read(r)
        self.ChunkType = enumOr(ChunkType, r.readUInt32())
        self.Version = r.readUInt32()
        self.ChunkOffset = r.readUInt32()
        self.ID = r.readInt32()
        self.skipBytes(r, 4)
        self.RCVersion = r.readPArray(None, '<I', 4)
        self.RCVersionString = readFWString(r, 16)
        self.skipBytesRemaining(r)

# ChunkHeader
class ChunkHeader(Chunk):
    _abstract = True
    def __str__(self) -> str:
        return f'*** CHUNK HEADER ***    ChunkType: {self.ChunkType}    ChunkVersion: {self.Version:X}    Offset: {self.Offset:X}    ID: {self.ID:X}    Size: {self.Size:X}*** END CHUNK HEADER ***'

# ChunkHeader_744
class ChunkHeader_744(ChunkHeader):
    def read(self, r) -> None:
        self.ChunkType = enumOr(ChunkType, r.readUInt32())
        self.Version = r.readUInt32()
        self.Offset = r.readUInt32()
        self.ID = r.readInt32()
        self.Size = 0

# ChunkHeader_745
class ChunkHeader_745(ChunkHeader):
    def read(self, r) -> None:
        self.ChunkType = enumOr(ChunkType, r.readUInt32())
        self.Version = r.readUInt32()
        self.Offset = r.readUInt32()
        self.ID = r.readInt32()
        self.Size = r.readUInt32()

# ChunkHeader_746
class ChunkHeader_746(ChunkHeader):
    def read(self, r) -> None:
        self.ChunkType = enumOr(ChunkType, r.readUInt16() + 0xCCCBF000)
        self.Version = r.readUInt16()
        self.ID = r.readInt32()
        self.Size = r.readUInt32()
        self.Offset = r.readUInt32()

# ChunkHeader_900
class ChunkHeader_900(ChunkHeader):
    def read(self, r) -> None:
        self.ChunkType = enumOr(ChunkType, r.readUInt32())
        self.Version = r.readUInt32()
        self.Offset = r.readUInt64()
        self.ID = Chunk.getNextRandom()

# ChunkHelper
class ChunkHelper(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.Name = None
        self.HelperType = 0
        self.Pos = None
        self.Transform = None
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}, Version: {self.Version}'

# ChunkHelper_744
class ChunkHelper_744(ChunkHelper):
    def read(self, r) -> None:
        super().read(r)
        self.HelperType = enumOr(HelperType, r.readUInt32())
        if self.Version == 0x744: self.Pos = r.readVector3()
        elif self.Version == 0x362:
            name = r.readChars(64)
            stringLength = 0
            for i in range(len(name)):
                if name[i] == '\0': stringLength = i; break
            self.Name = ''.join(name[:stringLength])
            self.HelperType = enumOr(HelperType, r.readUInt32())
            self.Pos = r.readVector3()

# ChunkIvoSkin
class ChunkIvoSkin(Chunk):
    def __init__(self):
        super().__init__()
        self.geometryInfo = None
        self.meshChunk = None
        self.meshSubsetsChunk = None
        self.indices = None
        self.vertsUvs = None
        self.colors = None
        self.tangents = None

# ChunkIvoSkin_900
class ChunkIvoSkin_900(ChunkIvoSkin):
    def __init__(self):
        super().__init__()
        self.hasNormalsChunk = False
    def read(self, r) -> None:
        model = self._model
        super().read(r)
        self.skipBytes(r, 4)
        self._header.Offset = r.tell()
        meshChunk = ChunkMesh_900()
        meshChunk._model = self._model
        meshChunk._header = self._header
        meshChunk.ChunkType = ChunkType.Mesh
        meshChunk.ID = 2
        meshChunk.MeshSubsetsData = 3
        meshChunk.read(r)
        model.ChunkMap[meshChunk.ID] = meshChunk
        if meshChunk.Flags2 == 5: self.hasNormalsChunk = True
        self.skipBytes(r, 120)
        self._header.Offset = r.tell()
        subsetsChunk = ChunkMeshSubsets_900(meshChunk.NumVertSubsets)
        subsetsChunk._model = self._model
        subsetsChunk._header = self._header
        subsetsChunk.ChunkType = ChunkType.MeshSubsets
        subsetsChunk.ID = 3
        subsetsChunk.read(r)
        model.ChunkMap[subsetsChunk.ID] = subsetsChunk
        while r.tell() != r.length:
            chunkType = enumOr(DataStreamType, r.readUInt32())
            r.seek(r.tell() - 4)
            match chunkType:
                case DataStreamType.IVOINDICES:
                    self._header.Offset = r.tell()
                    indicesDatastreamChunk = ChunkDataStream_900(meshChunk.NumIndices)
                    indicesDatastreamChunk._model = self._model
                    indicesDatastreamChunk._header = self._header
                    indicesDatastreamChunk.DataStreamType = DataStreamType.INDICES
                    indicesDatastreamChunk.ChunkType = ChunkType.DataStream
                    indicesDatastreamChunk.ID = 4
                    indicesDatastreamChunk.read(r)
                    model.ChunkMap[indicesDatastreamChunk.ID] = indicesDatastreamChunk
                case DataStreamType.IVOVERTSUVS:
                    self._header.Offset = r.tell()
                    vertsUvsDatastreamChunk = ChunkDataStream_900(meshChunk.NumVertices)
                    vertsUvsDatastreamChunk._model = self._model
                    vertsUvsDatastreamChunk._header = self._header
                    vertsUvsDatastreamChunk.DataStreamType = DataStreamType.VERTSUVS
                    vertsUvsDatastreamChunk.ChunkType = ChunkType.DataStream
                    vertsUvsDatastreamChunk.ID = 5
                    vertsUvsDatastreamChunk.read(r)
                    model.ChunkMap[vertsUvsDatastreamChunk.ID] = vertsUvsDatastreamChunk
                    c = ChunkDataStream_900(meshChunk.NumVertices)
                    c._model = self._model
                    c._header = self._header
                    c.ChunkType = ChunkType.DataStream
                    c.BytesPerElement = 4
                    c.DataStreamType = DataStreamType.COLORS
                    c.Colors = vertsUvsDatastreamChunk.Colors
                    c.ID = 9
                    model.ChunkMap[c.ID] = c
                case DataStreamType.IVONORMALS | DataStreamType.IVONORMALS2 | DataStreamType.IVONORMALS3:
                    self._header.Offset = r.tell()
                    normals = ChunkDataStream_900(meshChunk.NumVertices)
                    normals._model = self._model
                    normals._header = self._header
                    normals.DataStreamType = DataStreamType.NORMALS
                    normals.ChunkType = ChunkType.DataStream
                    normals.ID = 6
                    normals.read(r)
                    model.ChunkMap[normals.ID] = normals
                case DataStreamType.IVOTANGENTS:
                    self._header.Offset = r.tell()
                    tangents = ChunkDataStream_900(meshChunk.NumVertices)
                    tangents._model = self._model
                    tangents._header = self._header
                    tangents.DataStreamType = DataStreamType.TANGENTS
                    tangents.ChunkType = ChunkType.DataStream
                    tangents.ID = 7
                    tangents.read(r)
                    model.ChunkMap[tangents.ID] = tangents
                    if not self.hasNormalsChunk:
                        norms = ChunkDataStream_900(meshChunk.NumVertices)
                        norms._model = self._model
                        norms._header = self._header
                        norms.ChunkType = ChunkType.DataStream
                        norms.BytesPerElement = 4
                        norms.DataStreamType = DataStreamType.NORMALS
                        norms.Normals = tangents.Normals
                        norms.ID = 6
                        model.ChunkMap[norms.ID] = norms
                case DataStreamType.IVOBONEMAP:
                    self._header.Offset = r.tell()
                    bonemap = ChunkDataStream_900(meshChunk.NumVertices)
                    bonemap._model = self._model
                    bonemap._header = self._header
                    bonemap.DataStreamType = DataStreamType.BONEMAP
                    bonemap.ChunkType = ChunkType.DataStream
                    bonemap.ID = 8
                    bonemap.read(r)
                    model.ChunkMap[bonemap.ID] = bonemap
                case _: r.seek(r.tell() + 4)

# ChunkMesh
class ChunkMesh(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.Flags1 = 0
        self.Flags2 = 0
        self.NumVertices = 0
        self.NumIndices = 0
        self.NumVertSubsets = 0
        self.VertsAnimID = 0
        self.MeshSubsetsData = 0
        self.VerticesData = 0
        self.NumBuffs = 0
        self.NormalsData = 0
        self.UVsData = 0
        self.ColorsData = 0
        self.Colors2Data = 0
        self.IndicesData = 0
        self.TangentsData = 0
        self.ShCoeffsData = 0
        self.ShapeDeformationData = 0
        self.BoneMapData = 0
        self.FaceMapData = 0
        self.VertMatsData = 0
        self.MeshPhysicsData = 0
        self.VertsUVsData = 0
        self.PhysicsData = [0, 0, 0, 0]
        self.MinBound = None
        self.MaxBound = None
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}, Version: {self.Version}'

# ChunkMesh_800
class ChunkMesh_800(ChunkMesh):
    def read(self, r) -> None:
        super().read(r)
        self.NumVertSubsets = 1
        self.skipBytes(r, 8)
        self.NumVertices = r.readInt32()
        self.NumIndices = r.readInt32()
        self.skipBytes(r, 4)
        self.MeshSubsetsData = r.readInt32()
        self.skipBytes(r, 4)
        self.VerticesData = r.readInt32()
        self.NormalsData = r.readInt32()
        self.UVsData = r.readInt32()
        self.ColorsData = r.readInt32()
        self.Colors2Data = r.readInt32()
        self.IndicesData = r.readInt32()
        self.TangentsData = r.readInt32()
        self.ShCoeffsData = r.readInt32()
        self.ShapeDeformationData = r.readInt32()
        self.BoneMapData = r.readInt32()
        self.FaceMapData = r.readInt32()
        self.VertMatsData = r.readInt32()
        self.skipBytes(r, 16)
        for i in range(4):
            self.PhysicsData[i] = r.readInt32()
            if self.PhysicsData[i] != 0: self.MeshPhysicsData = self.PhysicsData[i]
        self.MinBound = r.readVector3()
        self.MaxBound = r.readVector3()

# ChunkMesh_80000800
class ChunkMesh_80000800(ChunkMesh):
    def read(self, r) -> None:
        super().read(r)
        self.NumVertSubsets = 1
        self.skipBytes(r, 8)
        self.NumVertices = swapEndianI32(r.readInt32())
        self.NumIndices = swapEndianI32(r.readInt32())
        self.skipBytes(r, 4)
        self.MeshSubsetsData = swapEndianI32(r.readInt32())
        self.skipBytes(r, 4)
        self.VerticesData = swapEndianI32(r.readInt32())
        self.NormalsData = swapEndianI32(r.readInt32())
        self.UVsData = swapEndianI32(r.readInt32())
        self.ColorsData = swapEndianI32(r.readInt32())
        self.Colors2Data = swapEndianI32(r.readInt32())
        self.IndicesData = swapEndianI32(r.readInt32())
        self.TangentsData = swapEndianI32(r.readInt32())
        self.ShCoeffsData = swapEndianI32(r.readInt32())
        self.ShapeDeformationData = swapEndianI32(r.readInt32())
        self.BoneMapData = swapEndianI32(r.readInt32())
        self.FaceMapData = swapEndianI32(r.readInt32())
        self.VertMatsData = swapEndianI32(r.readInt32())
        self.skipBytes(r, 16)
        for i in range(4):
            self.PhysicsData[i] = swapEndianI32(r.readInt32())
            if self.PhysicsData[i] != 0: self.MeshPhysicsData = self.PhysicsData[i]
        self.MinBound = array([swapEndianF32(r.readSingle()), swapEndianF32(r.readSingle()), swapEndianF32(r.readSingle())])
        self.MaxBound = array([swapEndianF32(r.readSingle()), swapEndianF32(r.readSingle()), swapEndianF32(r.readSingle())])

# ChunkMesh_801
class ChunkMesh_801(ChunkMesh):
    def read(self, r) -> None:
        super().read(r)
        self.Flags1 = r.readInt32()
        self.Flags2 = r.readInt32()
        self.NumVertices = r.readInt32()
        self.NumIndices = r.readInt32()
        self.NumVertSubsets = r.readInt32()
        self.MeshSubsetsData = r.readInt32()
        self.VertsAnimID = r.readInt32()
        self.VerticesData = r.readInt32()
        self.NormalsData = r.readInt32()
        self.UVsData = r.readInt32()
        self.ColorsData = r.readInt32()
        self.Colors2Data = r.readInt32()
        self.IndicesData = r.readInt32()
        self.TangentsData = r.readInt32()
        self.skipBytes(r, 16)
        for i in range(4): self.PhysicsData[i] = r.readInt32()
        self.VertsUVsData = r.readInt32()
        self.ShCoeffsData = r.readInt32()
        self.ShapeDeformationData = r.readInt32()
        self.BoneMapData = r.readInt32()
        self.FaceMapData = r.readInt32()
        self.MinBound = r.readVector3()
        self.MaxBound = r.readVector3()

# ChunkMesh_802
class ChunkMesh_802(ChunkMesh):
    def read(self, r) -> None:
        super().read(r)
        self.Flags1 = r.readInt32()
        self.Flags2 = r.readInt32()
        self.NumVertices = r.readInt32()
        self.NumIndices = r.readInt32()
        self.NumVertSubsets = r.readInt32()
        self.MeshSubsetsData = r.readInt32()
        self.skipBytes(r, 4)
        self.VerticesData = r.readInt32()
        self.skipBytes(r, 28)
        self.NormalsData = r.readInt32()
        self.skipBytes(r, 28)
        self.UVsData = r.readInt32()
        self.skipBytes(r, 28)
        self.ColorsData = r.readInt32()
        self.skipBytes(r, 28)
        self.Colors2Data = r.readInt32()
        self.skipBytes(r, 28)
        self.IndicesData = r.readInt32()
        self.skipBytes(r, 28)
        self.TangentsData = r.readInt32()
        self.skipBytes(r, 28)
        self.skipBytes(r, 16)
        for i in range(4): self.PhysicsData[i] = r.readInt32()
        self.VertsUVsData = r.readInt32()
        self.skipBytes(r, 28)
        self.ShCoeffsData = r.readInt32()
        self.skipBytes(r, 28)
        self.ShapeDeformationData = r.readInt32()
        self.skipBytes(r, 28)
        self.BoneMapData = r.readInt32()
        self.skipBytes(r, 28)
        self.FaceMapData = r.readInt32()
        self.skipBytes(r, 28)
        self.skipBytes(r, 16)
        self.skipBytes(r, 96)
        self.MinBound = r.readVector3()
        self.MaxBound = r.readVector3()

# ChunkMesh_900
class ChunkMesh_900(ChunkMesh):
    def read(self, r) -> None:
        super().read(r)
        self.Flags1 = 0
        self.Flags2 = r.readInt32()
        self.NumVertices = r.readInt32()
        self.NumIndices = r.readInt32()
        self.NumVertSubsets = r.readUInt32()
        self.skipBytes(r, 4)
        self.MinBound = r.readVector3()
        self.MaxBound = r.readVector3()
        self.ID = 2
        self.IndicesData = 4
        self.VertsUVsData = 5
        self.NormalsData = 6
        self.TangentsData = 7
        self.BoneMapData = 8
        self.ColorsData = 9

# ChunkMeshMorphTargets
class ChunkMeshMorphTargets(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.ChunkIDMesh = 0
        self.NumMorphVertices = 0
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}, Version: {self.Version}, Chunk ID Mesh: {self.ChunkIDMesh}'

# ChunkMeshMorphTargets_800
class ChunkMeshMorphTargets_800(ChunkMeshMorphTargets):
    _abstract = True
    def read(self, r) -> None:
        super().read(r)

# ChunkMeshPhysicsData
class ChunkMeshPhysicsData(Chunk):
    def __init__(self):
        super().__init__()
        self.PhysicsDataSize = 0
        self.Flags = 0
        self.TetrahedraDataSize = 0
        self.TetrahedraID = 0
        self.Tetrahedra = None
        self.Reserved1 = 0
        self.Reserved2 = 0
        self.physicsData = None
        self.TetrahedraData = None

# ChunkMeshPhysicsData_800
class ChunkMeshPhysicsData_800(ChunkMeshPhysicsData):
    def read(self, r) -> None:
        super().read(r)

# ChunkMeshPhysicsData_80000800
class ChunkMeshPhysicsData_80000800(ChunkMeshPhysicsData):
    def read(self, r) -> None:
        super().read(r)

# ChunkMeshSubsets
class ChunkMeshSubsets(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.Flags = 0
        self.NumMeshSubset = 0
        self.MeshSubsets = None
        self.NumberOfBoneIDs = 0
        self.BoneIDs = None
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}, Version: {self.Version}, Number of Mesh Subsets: {self.NumMeshSubset}'

def _readSubset(r, subset, swap=False) -> None:
    if not swap:
        subset.FirstIndex = r.readUInt32()
        subset.NumIndices = r.readUInt32()
        subset.FirstVertex = r.readUInt32()
        subset.NumVertices = r.readUInt32()
        subset.MatID = r.readUInt32()
        subset.Radius = r.readSingle()
        subset.Center[0] = r.readSingle()
        subset.Center[1] = r.readSingle()
        subset.Center[2] = r.readSingle()
    else:
        subset.FirstIndex = swapEndianU32(r.readUInt32())
        subset.NumIndices = swapEndianU32(r.readUInt32())
        subset.FirstVertex = swapEndianU32(r.readUInt32())
        subset.NumVertices = swapEndianU32(r.readUInt32())
        subset.MatID = swapEndianU32(r.readUInt32())
        subset.Radius = swapEndianF32(r.readSingle())
        subset.Center[0] = swapEndianF32(r.readSingle())
        subset.Center[1] = swapEndianF32(r.readSingle())
        subset.Center[2] = swapEndianF32(r.readSingle())

# ChunkMeshSubsets_800
class ChunkMeshSubsets_800(ChunkMeshSubsets):
    def read(self, r) -> None:
        super().read(r)
        self.Flags = r.readUInt32()
        self.NumMeshSubset = r.readUInt32()
        self.skipBytes(r, 8)
        self.MeshSubsets = [MeshSubset() for i in range(self.NumMeshSubset)]
        for i in range(self.NumMeshSubset): _readSubset(r, self.MeshSubsets[i])

# ChunkMeshSubsets_800000800
class ChunkMeshSubsets_800000800(ChunkMeshSubsets):
    def read(self, r) -> None:
        super().read(r)
        self.Flags = swapEndianU32(r.readUInt32())
        self.NumMeshSubset = swapEndianU32(r.readUInt32())
        self.skipBytes(r, 8)
        self.MeshSubsets = [MeshSubset() for i in range(self.NumMeshSubset)]
        for i in range(self.NumMeshSubset): _readSubset(r, self.MeshSubsets[i], True)

# ChunkMeshSubsets_900
class ChunkMeshSubsets_900(ChunkMeshSubsets):
    def __init__(self, numMeshSubset: int):
        super().__init__()
        self.NumMeshSubset = numMeshSubset
    def read(self, r) -> None:
        super().read(r)
        self.MeshSubsets = [MeshSubset() for i in range(self.NumMeshSubset)]
        for i in range(self.NumMeshSubset):
            self.MeshSubsets[i].MatID = r.readInt32()
            self.MeshSubsets[i].FirstIndex = r.readInt32()
            self.MeshSubsets[i].NumIndices = r.readInt32()
            self.MeshSubsets[i].FirstVertex = r.readInt32()
            self.MeshSubsets[i].NumVertices = r.readInt32()
            self.MeshSubsets[i].Radius = r.readSingle()
            self.MeshSubsets[i].Center = r.readVector3()
            self.skipBytes(r, 12)

# ChunkMtlName
class ChunkMtlName(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.MatType = 0
        self.Name = None
        self.PhysicsType = None
        self.NumChildren = 0
        self.ChildIDs = None
        self.NFlags2 = 0
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}, B_Material Name: {self.Name}, Number of Children: {self.NumChildren}, B_Material Type: {self.MatType}'

# ChunkMtlName_744
class ChunkMtlName_744(ChunkMtlName):
    def read(self, r) -> None:
        super().read(r)
        self.Name = readFWString(r, 128)
        self.NumChildren = r.readUInt32()
        self.MatType = MtlNameType.Single if self.NumChildren == 0 else MtlNameType.Library
        self.PhysicsType = [enumOr(MtlNamePhysicsType, r.readUInt32()) for i in range(self.NumChildren)]

# ChunkMtlName_800
class ChunkMtlName_800(ChunkMtlName):
    def read(self, r) -> None:
        super().read(r)
        self.MatType = enumOr(MtlNameType, r.readUInt32())
        self.NFlags2 = r.readUInt32()
        self.Name = readFWString(r, 128)
        self.PhysicsType = [enumOr(MtlNamePhysicsType, r.readUInt32())]
        self.NumChildren = r.readUInt32()
        self.ChildIDs = r.readPArray(None, '<I', self.NumChildren)
        self.skipBytes(r, 32)

# ChunkMtlName_80000800
class ChunkMtlName_80000800(ChunkMtlName):
    def read(self, r) -> None:
        super().read(r)
        self.MatType = enumOr(MtlNameType, swapEndianU32(r.readUInt32()))
        self.NFlags2 = swapEndianU32(r.readUInt32())
        self.Name = readFWString(r, 128)
        self.PhysicsType = [enumOr(MtlNamePhysicsType, swapEndianU32(r.readUInt32()))]
        self.NumChildren = swapEndianU32(r.readUInt32())
        self.ChildIDs = [swapEndianU32(r.readUInt32()) for i in range(self.NumChildren)]
        self.skipBytes(r, 32)

# ChunkMtlName_802
class ChunkMtlName_802(ChunkMtlName):
    def read(self, r) -> None:
        super().read(r)
        self.Name = readFWString(r, 128)
        self.NumChildren = r.readUInt32()
        self.MatType = MtlNameType.Single if self.NumChildren == 0 else MtlNameType.Library
        self.PhysicsType = [enumOr(MtlNamePhysicsType, r.readUInt32()) for i in range(self.NumChildren)]

# ChunkMtlName_900
class ChunkMtlName_900(ChunkMtlName):
    def read(self, r) -> None:
        super().read(r)
        self.Name = readFWString(r, 128)
        self.NumChildren = 0

# ChunkNode
class ChunkNode(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.VERTEX_SCALE = 1 / 100
        self.Name = None
        self.ObjectNodeID = 0
        self.ParentNodeID = 0
        self.__NumChildren = 0
        self.MatID = 0
        self.IsGroupHead = False
        self.IsGroupMember = False
        self.Transform = None
        self.Pos = None
        self.Rot = None
        self.Scale = None
        self.PosCtrlID = 0
        self.RotCtrlID = 0
        self.SclCtrlID = 0
        self.Properties = None
        self._parentNode = None
        self._objectChunk = None
        self.ChildNodes = None
    @property
    def localTransform(self):
        return self.Transform.T
    @property
    def ParentNode(self):
        if self.ParentNodeID == ~0: return None
        if self._parentNode is None:
            node = self._model.ChunkMap.get(self.ParentNodeID)
            self._parentNode = node if isinstance(node, ChunkNode) else self._model.RootNode
        return self._parentNode
    @ParentNode.setter
    def ParentNode(self, value) -> None:
        self.ParentNodeID = ~0 if value is None else value.ID
        self._parentNode = value
    @property
    def ObjectChunk(self):
        if self._objectChunk is None: self._objectChunk = self._model.ChunkMap.get(self.ObjectNodeID)
        return self._objectChunk
    @ObjectChunk.setter
    def ObjectChunk(self, value) -> None:
        self._objectChunk = value
    @property
    def AllChildNodes(self):
        return None if self.__NumChildren == 0 else [a for a in self._model.nodeMap.values() if a.ParentNodeID == self.ID]

def _readNodeBody(node, r, swap=False) -> None:
    node.Name = readFWString(r, 64)
    if not node.Name: node.Name = 'unknown'
    if not swap:
        node.ObjectNodeID = r.readInt32()
        node.ParentNodeID = r.readInt32()
        node.__NumChildren = r.readInt32()
        node.MatID = r.readInt32()
        node.skipBytes(r, 4)
        m = [r.readSingle() for i in range(16)]
    else:
        node.ObjectNodeID = swapEndianI32(r.readInt32())
        node.ParentNodeID = swapEndianI32(r.readInt32())
        node.__NumChildren = swapEndianI32(r.readInt32())
        node.MatID = swapEndianI32(r.readInt32())
        node.skipBytes(r, 4)
        m = [swapEndianF32(r.readSingle()) for i in range(16)]
    m[12] *= node.VERTEX_SCALE
    m[13] *= node.VERTEX_SCALE
    m[14] *= node.VERTEX_SCALE
    m[3] = m[7] = m[11] = 0.0
    m[15] = 1.0
    node.Transform = array(m).reshape(4, 4)
    if not swap:
        node.Pos = r.readVector3() * node.VERTEX_SCALE
        node.Rot = r.readQuaternion()
        node.Scale = r.readVector3()
        node.PosCtrlID = r.readInt32()
        node.RotCtrlID = r.readInt32()
        node.SclCtrlID = r.readInt32()
    else:
        node.Pos = array([
            swapEndianF32(r.readSingle()) * node.VERTEX_SCALE,
            swapEndianF32(r.readSingle()) * node.VERTEX_SCALE,
            swapEndianF32(r.readSingle()) * node.VERTEX_SCALE])
        from quaternion import quaternion
        qx = swapEndianF32(r.readSingle())
        qy = swapEndianF32(r.readSingle())
        qz = swapEndianF32(r.readSingle())
        qw = swapEndianF32(r.readSingle())
        node.Rot = quaternion(qw, qx, qy, qz)
        node.Scale = array([swapEndianF32(r.readSingle()), swapEndianF32(r.readSingle()), swapEndianF32(r.readSingle())])
        node.PosCtrlID = swapEndianI32(r.readInt32())
        node.RotCtrlID = swapEndianI32(r.readInt32())
        node.SclCtrlID = swapEndianI32(r.readInt32())
    node.Properties = readL32WString(r)

# ChunkNode_80000823
class ChunkNode_80000823(ChunkNode):
    def read(self, r) -> None:
        super().read(r)
        _readNodeBody(self, r, True)

# ChunkNode_823
class ChunkNode_823(ChunkNode):
    def read(self, r) -> None:
        super().read(r)
        _readNodeBody(self, r, False)

# ChunkNode_824
class ChunkNode_824(ChunkNode):
    def read(self, r) -> None:
        super().read(r)
        _readNodeBody(self, r, False)

# ChunkSceneProp
class ChunkSceneProp(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.NumProps = 0
        self.PropKey = None
        self.PropValue = None
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}, Version: {self.Version}'

# ChunkSceneProp_744
class ChunkSceneProp_744(ChunkSceneProp):
    def read(self, r) -> None:
        super().read(r)
        self.NumProps = r.readUInt32()
        self.PropKey = [None] * self.NumProps
        self.PropValue = [None] * self.NumProps
        for i in range(self.NumProps):
            self.PropKey[i] = readFWString(r, 32)
            self.PropValue[i] = readFWString(r, 64)

# ChunkSourceInfo
class ChunkSourceInfo(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.SourceFile = None
        self.Date = None
        self.Author = None
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}, Sourcefile: {self.SourceFile}'

# ChunkSourceInfo_0
class ChunkSourceInfo_0(ChunkSourceInfo):
    def read(self, r) -> None:
        self.ChunkType = self._header.ChunkType
        self.Version = self._header.Version
        self.Offset = self._header.Offset
        self.ID = self._header.ID
        self.Size = self._header.Size
        r.seek(self._header.Offset)
        peek = r.readUInt32()
        if peek == int(ChunkType.SourceInfo) or peek + 0xCCCBF000 == int(ChunkType.SourceInfo): self.skipBytes(r, 12)
        else: r.seek(self._header.Offset)
        if self.Offset != self._header.Offset or self.Size != self._header.Size:
            log.info('Conflict in chunk definition:  SourceInfo chunk')
            log.info(f'{self._header.Offset:X}+{self._header.Size:X}')
            log.info(f'{self.Offset:X}+{self.Size:X}')
        self.ChunkType = ChunkType.SourceInfo
        self.SourceFile = readVWString(r)
        self.Date = readVWString(r).rstrip()
        if '\n' in self.Date:
            parts = self.Date.split('\n')
            self.Author = parts[1]
            self.Date = parts[0]
        else: self.Author = readVWString(r)

# ChunkTimingFormat
class ChunkTimingFormat(Chunk):
    _abstract = True
    def __init__(self):
        super().__init__()
        self.SecsPerTick = 0.0
        self.TicksPerFrame = 0
        self.GlobalRange = RangeEntity()
        self.NumSubRanges = 0
    def __str__(self) -> str:
        return f'Chunk Type: {self.ChunkType}, ID: {self.ID:X}, Version: {self.Version}, Ticks per Frame: {self.TicksPerFrame}, Seconds per Tick: {self.SecsPerTick}'

# ChunkTimingFormat_918
class ChunkTimingFormat_918(ChunkTimingFormat):
    def read(self, r) -> None:
        super().read(r)
        self.SecsPerTick = r.readSingle()
        self.TicksPerFrame = r.readInt32()
        self.GlobalRange.Name = readFWString(r, 32)
        self.GlobalRange.Start = r.readInt32()
        self.GlobalRange.End = r.readInt32()

# ChunkTimingFormat_919
class ChunkTimingFormat_919(ChunkTimingFormat):
    def read(self, r) -> None:
        super().read(r)
        self.SecsPerTick = r.readSingle()
        self.TicksPerFrame = r.readInt32()
        self.GlobalRange.Name = readFWString(r, 32)
        self.GlobalRange.Start = r.readInt32()
        self.GlobalRange.End = r.readInt32()

# ChunkUnknown
class ChunkUnknown(Chunk):
    pass

# GeometryInfo
class GeometryInfo:
    def __init__(self):
        self.GeometrySubset = None
        self.Vertices = None
        self.Normals = None
        self.UVs = None
        self.Colors = None
        self.Indices = None
        self.Tangents = None
        self.ShCoeffs = None
        self.ShapeDeformation = None
        self.BoneMap = None
        self.FaceMap = None
        self.VertMats = None
