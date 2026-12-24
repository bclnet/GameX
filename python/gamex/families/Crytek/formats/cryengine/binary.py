import io, os
from xml.etree import ElementTree
from numpy import array
from openx.core import log, BinaryReader
from gamex import FileSource, ArcBinaryT, MetaManager, MetaInfo, MetaContent, IHaveMetaInfo
from gamex.families.Uncore._lib.compression import ZipFileX, ZipKind
from gamex.families.Crytek.formats.binaryTypes import ChunkType, MtlNameType

# typedefs
class BinaryArchive: pass

# Binary_Cry3
class Binary_Cry3(ArcBinaryT):
    def __init__(self, key: bytes):
        self.key = key

    # read - tag::Binary_Cry3.read[]
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.useReader = False
        files = source.files = []
        r.leaveOpen = True

        arc = source.tag = ZipFileX(r.f, path=source.binPath, key=self.key, kind=ZipKind.Cry3)
        parentByPath: dict[str, FileSource] = {}
        partsByPath: dict[str, list[FileSource]] = {}

        for s in arc.infolist():
            if s.is_dir(): continue
            metadata = FileSource(
                path = s.filename.replace('\\', '/'),
                #flags = s.flags,
                packedSize = s.compress_size,
                fileSize = s.file_size,
                tag = s)
            metadataPath = metadata.path.lower()
            if metadataPath.endswith('.dds'): parentByPath[metadataPath] = metadata
            elif len(metadataPath) > 8 and '.dds.' in metadataPath[-8:]:
                parentPath = metadataPath[:(metadataPath.index('.dds') + 4)]
                if metadataPath.endswith('a'): parentPath += '.a'
                parts = partsByPath.get(parentPath)
                if not parts: parts = {}; partsByPath[parentPath] = parts
                parts[metadataPath] = metadata
                continue
            files.append(metadata)

        # process links
        if len(partsByPath) > 0:
            for kv in partsByPath.items():
                if parent := parentByPath.get(kv[0]): parent.parts = list(kv[1].values())
    # end::Binary_Cry3.read[]

    # readData - tag::Binary_Cry3.readData[]
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> io.BytesIO:
        arc: ZipFileX = source.tag
        entry = file.tag
        with arc.open(entry) as input:
            return io.BytesIO(input.read())
    # end::Binary_Cry3.readData[]

# Binary_CryXml
class Binary_CryXml(IHaveMetaInfo):
    class Node:
        def __init__(self):
            self.nodeId = 0
            self.nodeNameOffset = 0
            self.itemType = 0
            self.attributeCount = 0
            self.childCount = 0
            self.parentNodeId = 0
            self.firstAttributeIndex = 0
            self.firstChildIndex = 0
            self.reserved = 0

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: object): return Binary_CryXml(r, False)

    def __init__(self, r: BinaryReader, writeLog: bool = False):
        self.document = ElementTree.ElementTree()
        peek = r.peek(lambda z: z.readChar())
        if peek == '<':
            self.document = ElementTree.parse(r.f)
            return
        if peek != 'C': raise Exception('Unknown File Format')

        header = ''.join(r.readChars(7)).rstrip('\x00')
        if header == 'CryXml' or header == 'CryXmlB': r.readVAString()
        elif header == 'CRY3SDK': r.readBytes(2)
        else: raise Exception('Unknown File Format')

        fileLength = r.readInt32()
        if fileLength != r.length: raise Exception('Invalid byte order')

        nodeTableOffset = r.readInt32()
        nodeTableCount = r.readInt32()
        nodeTableSize = 28

        attributeTableOffset = r.readInt32()
        attributeTableCount = r.readInt32()
        attributeTableSize = 8

        childTableOffset = r.readInt32()
        childTableCount = r.readInt32()
        childTableSize = 4

        stringTableOffset = r.readInt32()
        stringTableCount = r.readInt32()

        if writeLog:
            print('Header')
            print(f'header {header}')
            print(f'fileLength {fileLength}')
            print(f'nodeTable {nodeTableOffset} {nodeTableCount}')
            print(f'attributeTable {attributeTableOffset} {attributeTableCount}')
            print(f'childTable {childTableOffset} {childTableCount}')
            print(f'stringTable {stringTableOffset} {stringTableCount}')

        nodeTable = []
        r.seek(nodeTableOffset)
        nodeId = 0
        while r.tell() < nodeTableOffset + nodeTableCount * nodeTableSize:
            value = Binary_CryXml.Node()
            value.nodeId = nodeId
            nodeId += 1
            value.nodeNameOffset = r.readInt32()
            value.itemType = r.readInt32()
            value.attributeCount = r.readInt16()
            value.childCount = r.readInt16()
            value.parentNodeId = r.readInt32()
            value.firstAttributeIndex = r.readInt32()
            value.firstChildIndex = r.readInt32()
            value.reserved = r.readInt32()
            nodeTable.append(value)

        attributeTable = []
        r.seek(attributeTableOffset)
        while r.tell() < attributeTableOffset + attributeTableCount * attributeTableSize:
            attributeTable.append((r.readInt32(), r.readInt32()))

        r.seek(childTableOffset)
        while r.tell() < childTableOffset + childTableCount * childTableSize:
            r.readInt32()

        dataTable = []
        r.seek(stringTableOffset)
        while r.tell() < r.length:
            position = r.tell()
            dataTable.append((position - stringTableOffset, r.readVAString()))

        dataMap = dict(dataTable)
        attributeIndex = 0
        xmlMap = {}
        root = None
        for node in nodeTable:
            element = ElementTree.Element(dataMap[node.nodeNameOffset])
            for i in range(node.attributeCount):
                nameOffset, valueOffset = attributeTable[attributeIndex]
                element.set(dataMap[nameOffset], dataMap[valueOffset] if valueOffset in dataMap else 'BUGGED')
                attributeIndex += 1
            xmlMap[node.nodeId] = element
            if node.parentNodeId in xmlMap: xmlMap[node.parentNodeId].append(element)
            else:
                if root is None: root = element
        self.document = ElementTree.ElementTree(root)

    @property
    def documentElement(self): return self.document.getroot()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
    ]

    def __str__(self) -> str:
        root = self.document.getroot()
        return ElementTree.tostring(root, encoding='unicode') if root is not None else ''

# Binary_CryFile
_validExtensions = {'.soc', '.cgf', '.cga', '.chr', '.skin', '.anim'}
_invalidFileNameChars = set('<>:"/\\|?*' + ''.join(chr(i) for i in range(32)))

class _Range:
    def __init__(self, start, stop):
        self.start = start
        self.stop = stop

class _NodeMap(dict):
    def __contains__(self, key): return dict.__contains__(self, key.lower())
    def __getitem__(self, key): return dict.__getitem__(self, key.lower())
    def __setitem__(self, key, value): dict.__setitem__(self, key.lower(), value)
    def get(self, key, default=None): return dict.get(self, key.lower(), default)

def _changeExtension(path: str, extension: str) -> str:
    root, ext = os.path.splitext(path)
    if not extension.startswith('.'): extension = '.' + extension
    return root + extension

def _streamOf(data):
    if isinstance(data, (bytes, bytearray, memoryview)): return io.BytesIO(data)
    return data

def _getData(arc, path):
    data = arc.getData(path)
    while hasattr(data, '__await__'):
        from openx.core import runSync
        data = runSync(data)
    return _streamOf(data)

class Binary_CryFile:
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: object):
        file = Binary_CryFile(f.path)
        file.loadFromPak(r.f, f, s)
        return file

    def __init__(self, fileName: str):
        if os.path.splitext(fileName)[1] not in _validExtensions:
            raise Exception(f'Warning: Unsupported file extension - please use a cga, cgf, chr, skin or anim file: {fileName}')
        self.InputFile = fileName
        self.Models = None
        self.Materials = None
        self.RootNode = None
        self.Bones = None
        self.SkinningInfo = None
        self._chunks = None
        self._nodeMap = None

    @property
    def Name(self): return os.path.basename(self.InputFile)

    @property
    def Chunks(self):
        if self._chunks is None: self._chunks = [c for m in self.Models for c in m.ChunkMap.values()]
        return self._chunks

    @property
    def NodeMap(self):
        if self._nodeMap is None:
            self._nodeMap = _NodeMap()
            rootNode = None
            for model in self.Models:
                if rootNode is None: rootNode = model.RootNode
                model.RootNode = rootNode
                for node in model.ChunkMap.values():
                    if node.ChunkType != ChunkType.Node: continue
                    if node.Name in self._nodeMap:
                        parentNode = self._nodeMap[node.Name].ParentNode
                        if parentNode is not None: parentNode = self._nodeMap[parentNode.Name]
                        node.ParentNode = parentNode
                    self._nodeMap[node.Name] = node
        return self._nodeMap

    def loadFromFile(self) -> None:
        files = [(self.InputFile, open(self.InputFile, 'rb'))]
        ext = os.path.splitext(self.InputFile)[1]
        mFilePath = _changeExtension(self.InputFile, ext + 'm')
        if os.path.exists(mFilePath):
            log.info(f'Found geometry file {os.path.basename(mFilePath)}')
            files.append((mFilePath, open(mFilePath, 'rb')))
        try: self.loadAsync(None, files, Binary_CryFile.findMaterialFromFile, lambda path: (path, open(path, 'rb')))
        finally:
            for _, stream in files: stream.close()

    def loadFromPak(self, stream, metadata, arc) -> None:
        files = [(self.InputFile, stream)]
        ext = os.path.splitext(self.InputFile)[1]
        mFilePath = _changeExtension(self.InputFile, ext + 'm')
        if arc.contains(mFilePath):
            log.info(f'Found geometry file {os.path.basename(mFilePath)}')
            files.append((mFilePath, _getData(arc, mFilePath)))
        self.loadAsync(arc, files, Binary_CryFile.findMaterialFromPak, lambda path: (path, _getData(arc, path)))

    @staticmethod
    def findMaterialFromFile(arc, materialPath, fileName, cleanName):
        if os.path.splitext(materialPath)[1] != '.mtl': materialPath = _changeExtension(materialPath, 'mtl')
        if not os.path.exists(materialPath): materialPath = os.path.join(os.path.dirname(fileName), os.path.basename(cleanName))
        if os.path.splitext(materialPath)[1] != '.mtl': materialPath = _changeExtension(materialPath, 'mtl')
        if not os.path.exists(materialPath): materialPath = os.path.join('Sbi', cleanName)
        if os.path.splitext(materialPath)[1] != '.mtl': materialPath = _changeExtension(materialPath, 'mtl')
        if not os.path.exists(materialPath): materialPath = fileName
        if os.path.splitext(materialPath)[1] != '.mtl': materialPath = _changeExtension(materialPath, 'mtl')
        return materialPath if os.path.exists(materialPath) else None

    @staticmethod
    def findMaterialFromPak(arc, materialPath, fileName, cleanName):
        if os.path.splitext(materialPath)[1] != '.mtl': materialPath = _changeExtension(materialPath, 'mtl')
        if not arc.contains(materialPath): materialPath = os.path.join(os.path.dirname(fileName), os.path.basename(cleanName))
        if os.path.splitext(materialPath)[1] != '.mtl': materialPath = _changeExtension(materialPath, 'mtl')
        if not arc.contains(materialPath): materialPath = os.path.join('Sbi', cleanName)
        if os.path.splitext(materialPath)[1] != '.mtl': materialPath = _changeExtension(materialPath, 'mtl')
        if not arc.contains(materialPath): materialPath = fileName
        if os.path.splitext(materialPath)[1] != '.mtl': materialPath = _changeExtension(materialPath, 'mtl')
        return materialPath if arc.contains(materialPath) else None

    def loadAsync(self, arc, files, getMaterialPath, getFileAsync) -> None:
        try:
            from gamex.families.Crytek.formats.core.model import Model
            from gamex.families.Crytek.formats.core.material import Material
            from gamex.families.Crytek.formats.core.chunks import ChunkMtlName
            self.Models = []
            for file in files:
                model = Model(file)
                if self.RootNode is None: self.RootNode = model.RootNode
                if self.Bones is None: self.Bones = model.Bones
                self.Models.append(model)
            self.SkinningInfo = self.consolidateSkinningInfo()
            self.consolidateGeometryInfo()
            fileName = files[0][0]
            for mtlChunk in [c for model in self.Models for c in model.ChunkMap.values() if c.ChunkType == ChunkType.MtlName]:
                if mtlChunk.MatType == MtlNameType.Child or mtlChunk.MatType == MtlNameType.Unknown1: continue
                cleanName = mtlChunk.Name.replace('_core', '')
                if 'default_body' in mtlChunk.Name:
                    charsToClean = [c for c in cleanName if c in _invalidFileNameChars]
                    if len(charsToClean) > 0:
                        for character in charsToClean: cleanName = cleanName.replace(character, '')
                    materialFilePath = os.path.join(os.path.dirname(fileName), cleanName)
                elif '/' in mtlChunk.Name or '\\' in mtlChunk.Name:
                    materialFilePath = os.path.join('Sbi', mtlChunk.Name)
                else:
                    charsToClean = [c for c in cleanName if c in _invalidFileNameChars]
                    if len(charsToClean) > 0:
                        for character in charsToClean: cleanName = cleanName.replace(character, '')
                    materialFilePath = os.path.join(os.path.dirname(fileName), cleanName)
                materialPath = getMaterialPath(arc, materialFilePath, fileName, cleanName)
                got = getFileAsync(materialPath) if materialPath is not None else None
                material = Material.fromFile(got) if materialPath is not None else None
                if material is not None:
                    log.info(f'Located material file {os.path.basename(materialPath)}')
                    self.Materials = [m for m in Binary_CryFile.flattenMaterials(material) if m.Textures is not None]
                    if len(self.Materials) == 1: self.Materials[0].Name = self.RootNode.Name
                    return
                else: log.info(f'Unable to locate material file {mtlChunk.Name}.mtl')
            log.info('Unable to locate any material file')
            self.Materials = []
        except Exception:
            raise

    def consolidateGeometryInfo(self) -> None:
        pass

    def consolidateSkinningInfo(self):
        from gamex.families.Crytek.formats.core.skinningInfo import SkinningInfo
        skin = SkinningInfo()
        for model in self.Models:
            skin.HasSkinningInfo = any(a.SkinningInfo.HasSkinningInfo for a in self.Models)
            skin.HasBoneMapDatastream = any(a.SkinningInfo.HasBoneMapDatastream for a in self.Models)
            if model.SkinningInfo.IntFaces is not None: skin.IntFaces = model.SkinningInfo.IntFaces
            if model.SkinningInfo.IntVertices is not None: skin.IntVertices = model.SkinningInfo.IntVertices
            if model.SkinningInfo.LookDirectionBlends is not None: skin.LookDirectionBlends = model.SkinningInfo.LookDirectionBlends
            if model.SkinningInfo.MorphTargets is not None: skin.MorphTargets = model.SkinningInfo.MorphTargets
            if model.SkinningInfo.PhysicalBoneMeshes is not None: skin.PhysicalBoneMeshes = model.SkinningInfo.PhysicalBoneMeshes
            if model.SkinningInfo.BoneEntities is not None: skin.BoneEntities = model.SkinningInfo.BoneEntities
            if model.SkinningInfo.BoneMapping is not None: skin.BoneMapping = model.SkinningInfo.BoneMapping
            if model.SkinningInfo.Collisions is not None: skin.Collisions = model.SkinningInfo.Collisions
            if model.SkinningInfo.CompiledBones is not None: skin.CompiledBones = model.SkinningInfo.CompiledBones
            if model.SkinningInfo.Ext2IntMap is not None: skin.Ext2IntMap = model.SkinningInfo.Ext2IntMap
        return skin

    @staticmethod
    def flattenMaterials(material):
        if material is not None:
            yield material
            if material.SubMaterials is not None:
                for subMaterial in material.SubMaterials:
                    yield from Binary_CryFile.flattenMaterials(subMaterial)

    def getTexturePaths(self):
        for texture in [t for m in self.Materials for t in m.Textures]:
            if texture.File: yield f'Sbi\\{texture.File}'

    @property
    def meshes(self):
        from gamex.families.Crytek.formats.core.chunks import ChunkMesh, ChunkMtlName, ChunkMeshSubsets, ChunkDataStream
        for node in self.NodeMap.values():
            if node.ObjectChunk is None:
                log.info(f'Skipped node with missing B_Object {node.Name}'); continue
            if node.ObjectChunk.ChunkType == ChunkType.Helper: continue
            if node.ObjectChunk.ChunkType != ChunkType.Mesh:
                log.info(f'Skipped a {node.ObjectChunk.ChunkType} chunk'); continue
            if not isinstance(node.ObjectChunk, ChunkMesh):
                log.info(f'Invalid ChunkMesh in {node.Name}'); continue
            chunk = node.ObjectChunk
            if node.ParentNode is not None and node.ParentNode.ChunkType != ChunkType.Node:
                log.info(f'Rendering {node.Name} to parent {node.ParentNode.Name}')
            if chunk.MeshSubsetsData == 0:
                log.info(f'*******Found a Mesh chunk with no Submesh ID (ID: {chunk.ID:X}, Name: {node.Name}).  Skipping...'); continue
            if chunk.VerticesData == 0 and chunk.VertsUVsData == 0:
                log.info(f'*******Found a Mesh chunk with no Vertex info (ID: {chunk.ID:X}, Name: {node.Name}).  Skipping...'); continue
            chunkMap = node._model.ChunkMap
            mtlName = chunkMap.get(node.MatID) if isinstance(chunkMap.get(node.MatID), ChunkMtlName) else None
            meshSubsets = chunkMap.get(chunk.MeshSubsetsData) if isinstance(chunkMap.get(chunk.MeshSubsetsData), ChunkMeshSubsets) else None
            indexs = chunkMap.get(chunk.IndicesData) if isinstance(chunkMap.get(chunk.IndicesData), ChunkDataStream) else None
            vertexes = chunkMap.get(chunk.VerticesData) if isinstance(chunkMap.get(chunk.VerticesData), ChunkDataStream) else None
            normals = chunkMap.get(chunk.NormalsData) if isinstance(chunkMap.get(chunk.NormalsData), ChunkDataStream) else None
            uvs = chunkMap.get(chunk.UVsData) if isinstance(chunkMap.get(chunk.UVsData), ChunkDataStream) else None
            vertsUVs = chunkMap.get(chunk.VertsUVsData) if isinstance(chunkMap.get(chunk.VertsUVsData), ChunkDataStream) else None
            mesh = _Mesh()
            mesh.name = node.Name
            mesh.maxBound = chunk.MaxBound
            mesh.minBound = chunk.MinBound
            mesh.subsets = [_Subset(
                vertexs=_Range(s.FirstVertex, s.NumVertices + s.FirstVertex),
                indexs=_Range(s.FirstVertex, s.NumIndices + s.FirstVertex),
                matId=int(s.MatID),
            ) for s in meshSubsets.MeshSubsets]
            mesh.vertexs = vertsUVs.Vertices if chunk.VerticesData == 0 else (vertexes.Vertices if vertexes is not None else None)
            mesh.uvs = vertsUVs.UVs if chunk.VerticesData == 0 else uvs.UVs
            mesh.normals = normals.Normals if chunk.NormalsData != 0 else None
            mesh.indexs = [int(i) for i in indexs.Indices]
            if chunk.VerticesData == 0:
                scaleX = abs(chunk.MinBound[0] - chunk.MaxBound[0]) / 2
                if scaleX < 1: scaleX = 1
                scaleY = abs(chunk.MinBound[1] - chunk.MaxBound[1]) / 2
                if scaleY < 1: scaleY = 1
                scaleZ = abs(chunk.MinBound[2] - chunk.MaxBound[2]) / 2
                if scaleZ < 1: scaleZ = 1
                offsetX = (chunk.MinBound[0] + chunk.MaxBound[0]) / 2
                offsetY = (chunk.MinBound[1] + chunk.MaxBound[1]) / 2
                offsetZ = (chunk.MinBound[2] + chunk.MaxBound[2]) / 2
                mesh.effects = 1
                mesh.scaleOffset3 = (array([scaleX, scaleY, scaleZ]), array([offsetX, offsetY, offsetZ]))
                mesh.scaleOffset4 = (array([scaleX, scaleY, scaleZ, 1]), array([offsetX, offsetY, offsetZ, 0]))
            yield mesh

class _Subset:
    def __init__(self, vertexs=None, indexs=None, matId: int = 0):
        self.vertexs = vertexs
        self.indexs = indexs
        self.matId = matId

class _Mesh:
    def __init__(self):
        self.name = None
        self.minBound = None
        self.maxBound = None
        self.subsets = None
        self.vertexs = None
        self.uvs = None
        self.normals = None
        self.indexs = None
        self.effects = 0
        self.scaleOffset3 = None
        self.scaleOffset4 = None
