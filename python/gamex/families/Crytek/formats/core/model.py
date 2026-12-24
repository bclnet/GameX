from __future__ import annotations
import os
from openx.core import BinaryReader
from gamex.families.Crytek.formats.binaryTypes import FileType, FileVersion, ChunkType, enumOr
from gamex.families.Crytek.formats.core.skinningInfo import SkinningInfo

def readFWString(r, length: int):
    if length == 0: return None
    return ''.join(r.readChars(length)).rstrip('\0')

# Model
class Model:
    def __init__(self, file):
        from gamex.families.Crytek.formats.core import chunks
        fileName, stream = file
        self.RootNode = None
        self.ChunkHeaders = []
        self.ChunkMap = {}
        self.FileName = os.path.basename(fileName)
        self.FileSignature = None
        self.FileType = 0
        self.FileVersion = 0
        self.ChunkTableOffset = 0
        self.SkinningInfo = SkinningInfo()
        self.Bones = None
        self.NumChunks = 0
        self._nodeMap = None
        r = BinaryReader(stream, leaveOpen=True)
        try:
            self.readFileHeader(r)
            self.readChunkHeaders(r)
            self.readChunks(r)
        finally:
            r.dispose()

    @property
    def nodeMap(self):
        if self._nodeMap is not None: return self._nodeMap
        self._nodeMap = {}
        rootNode = None
        self.RootNode = rootNode if rootNode is not None else self.RootNode
        nodes = [c for c in self.ChunkMap.values() if c.ChunkType == ChunkType.Node]
        nodes.sort(key=lambda c: c.ID)
        for node in nodes:
            if node.ID in self._nodeMap:
                knownNode = self._nodeMap[node.ID]
                parentNode = knownNode.ParentNode
                if parentNode is not None: parentNode = self._nodeMap[parentNode.ID]
                node.ParentNode = parentNode
            self._nodeMap[node.ID] = node
        return self._nodeMap

    @property
    def hasBones(self) -> bool: return self.Bones is not None

    @property
    def hasGeometry(self) -> bool:
        return any(n.ChunkType == ChunkType.Mesh or n.ChunkType == ChunkType.MeshIvo for n in self.ChunkMap.values())

    def readFileHeader(self, r) -> None:
        from gamex.families.Crytek.formats.core import chunks
        r.seek(0)
        self.FileSignature = readFWString(r, 4)
        if self.FileSignature == 'CrCh':
            self.FileVersion = enumOr(FileVersion, r.readUInt32())
            self.NumChunks = r.readUInt32()
            self.ChunkTableOffset = r.readInt32()
            return
        elif self.FileSignature == '#ivo':
            self.FileVersion = r.readUInt32()
            self.NumChunks = r.readUInt32()
            self.ChunkTableOffset = r.readInt32()
            self.createDummyRootNode()
            return
        r.seek(0)
        self.FileSignature = readFWString(r, 8)
        if self.FileSignature == 'CryTek':
            self.FileType = enumOr(FileType, r.readUInt32())
            self.FileVersion = enumOr(FileVersion, r.readUInt32())
            self.ChunkTableOffset = r.readInt32() + 4
            self.NumChunks = r.readUInt32()
            return
        else: raise Exception(f'Unsupported FileSignature {self.FileSignature}')

    def createDummyRootNode(self) -> None:
        from gamex.families.Crytek.formats.core.chunks import ChunkNode_823
        from numpy import eye
        rootNode = ChunkNode_823()
        rootNode.Name = self.FileName
        rootNode.ObjectNodeID = 2
        rootNode.ParentNodeID = ~0
        rootNode.__NumChildren = 0
        rootNode.MatID = 0
        rootNode.Transform = eye(4)
        rootNode.ChunkType = ChunkType.Node
        rootNode.ID = 1
        self.RootNode = rootNode
        rootNode._model = self
        self.ChunkMap[1] = rootNode

    def readChunkHeaders(self, r) -> None:
        from gamex.families.Crytek.formats.core.chunks import Chunk, ChunkHeader
        r.seek(self.ChunkTableOffset)
        for i in range(self.NumChunks):
            header = Chunk.newT(ChunkHeader, int(self.FileVersion))
            header.read(r)
            self.ChunkHeaders.append(header)

    def readChunks(self, r) -> None:
        from gamex.families.Crytek.formats.core.chunks import Chunk, ChunkNode, ChunkCompiledBones
        for chunkHeaderItem in self.ChunkHeaders:
            chunk = Chunk.new(chunkHeaderItem.ChunkType, chunkHeaderItem.Version)
            self.ChunkMap[chunkHeaderItem.ID] = chunk
            chunk.load(self, chunkHeaderItem)
            chunk.read(r)
            chunk.skipBytesRemaining(r)
            if chunkHeaderItem.ChunkType == ChunkType.Node and self.RootNode is None: self.RootNode = chunk if isinstance(chunk, ChunkNode) else None
            if chunkHeaderItem.ChunkType == ChunkType.CompiledBones or chunkHeaderItem.ChunkType == ChunkType.CompiledBonesSC or chunkHeaderItem.ChunkType == ChunkType.CompiledBonesIvo:
                self.Bones = chunk if isinstance(chunk, ChunkCompiledBones) else None
