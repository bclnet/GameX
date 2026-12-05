from __future__ import annotations
from openx.core import BinaryReader
from gamex import Archive, FileSource, MetaManager, MetaInfo, IHaveMetaInfo

# HPL2 mesh is version 7 and HPL3 mesh is version 8. Magic is 0x76034569. Penumbra has no .msh.
# An animation uses that magic. Version 7 is HPL2, 8 is an HPL3 clip without bounds, and 10 stores bounds.
# Map cache magic is 0xF441451F. Version 10 is HPL2. Versions 20 and 24 are HPL3 and add three header counts.

def _fail(who: str, message: str):
    raise Exception(f'{who}: {message}')

def _u32(r: BinaryReader, who: str) -> int:
    if r.length - r.tell() < 4: _fail(who, 'truncated')
    return r.readUInt32()

def _u16(r: BinaryReader, who: str) -> int:
    if r.length - r.tell() < 2: _fail(who, 'truncated')
    return r.readUInt16()

def _u8(r: BinaryReader, who: str) -> int:
    if r.tell() >= r.length: _fail(who, 'truncated')
    return r.readByte()

def _count(r: BinaryReader, who: str) -> int:
    n = _u32(r, who)
    if n > 2147483647: _fail(who, 'truncated')
    return n

def _skip(r: BinaryReader, count: int, size: int, who: str) -> None:
    n = count * size
    if count < 0 or n < 0 or r.length - r.tell() < n: _fail(who, 'truncated')
    if n: r.skip(n)

def _skipCString(r: BinaryReader, who: str) -> None:
    left = r.length - r.tell()
    for _ in range(left):
        if r.readByte() == 0: return
    _fail(who, 'truncated')

def _end(r: BinaryReader, who: str) -> None:
    left = r.length - r.tell()
    if left != 0: _fail(who, f'{left} bytes left')

def _bones(r: BinaryReader, count: int) -> int:
    n = 0
    for _ in range(count):
        _skipCString(r, 'Binary_Msh')
        _skipCString(r, 'Binary_Msh')
        _skip(r, 16, 4, 'Binary_Msh')
        n += 1 + _bones(r, _count(r, 'Binary_Msh'))
    return n

def _nodes(r: BinaryReader, count: int) -> int:
    n = 0
    for _ in range(count):
        _skipCString(r, 'Binary_Msh')
        _skip(r, 16, 4, 'Binary_Msh')
        _u32(r, 'Binary_Msh')
        n += 1 + _nodes(r, _count(r, 'Binary_Msh'))
    return n

def _submesh(r: BinaryReader, version: int) -> tuple[int, int]:
    _skipCString(r, 'Binary_Msh')
    _skipCString(r, 'Binary_Msh')
    _skip(r, 16, 4, 'Binary_Msh')
    _skip(r, 3, 4, 'Binary_Msh')
    _u8(r, 'Binary_Msh')
    for _ in range(_count(r, 'Binary_Msh')):
        _u16(r, 'Binary_Msh')
        _skip(r, 16, 4, 'Binary_Msh')
        _skip(r, 3, 4, 'Binary_Msh')
        _u8(r, 'Binary_Msh')
    _skip(r, _count(r, 'Binary_Msh'), 12, 'Binary_Msh')
    verts = _count(r, 'Binary_Msh')
    for _ in range(_count(r, 'Binary_Msh')):
        _u16(r, 'Binary_Msh')
        fmt = _u16(r, 'Binary_Msh')
        _u32(r, 'Binary_Msh')
        components = _count(r, 'Binary_Msh')
        if fmt > 2: _fail('Binary_Msh', f'unknown element format {fmt}')
        _skip(r, verts * components, 4, 'Binary_Msh')
    indices = 0
    if version > 7:
        for _ in range(_count(r, 'Binary_Msh')):
            n = _count(r, 'Binary_Msh')
            _skip(r, 1, 4, 'Binary_Msh')
            _skip(r, n, 4, 'Binary_Msh')
            indices += n
    else:
        indices = _count(r, 'Binary_Msh')
        _skip(r, indices, 4, 'Binary_Msh')
    return verts, indices

def _animation(r: BinaryReader, hasBox: bool) -> tuple[int, int, int]:
    _skipCString(r, 'Binary_Anm')
    _skip(r, 1, 4, 'Binary_Anm')
    tracks = _count(r, 'Binary_Anm')
    boxes = _count(r, 'Binary_Anm') if hasBox else 0
    frames = 0
    for _ in range(tracks):
        _skipCString(r, 'Binary_Anm')
        _u16(r, 'Binary_Anm')
        n = _count(r, 'Binary_Anm')
        _skip(r, n, 32, 'Binary_Anm')
        frames += n
    _skip(r, boxes, 28, 'Binary_Anm')
    return tracks, frames, boxes

#region Binary_Msh

# Binary_Msh
class Binary_Msh(IHaveMetaInfo):
    Magic = 0x76034569

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Msh(r)

    def __init__(self, r: BinaryReader):
        magic = _u32(r, 'Binary_Msh')
        if magic != self.Magic: _fail('Binary_Msh', f'unknown magic {magic:08X}')
        self.version = _u32(r, 'Binary_Msh')
        if self.version != 7 and self.version != 8: _fail('Binary_Msh', f'unknown version {self.version}')
        flags = _u32(r, 'Binary_Msh') if self.version > 7 else 0
        self.submeshes = _count(r, 'Binary_Msh')
        _u32(r, 'Binary_Msh')
        self.bones = _bones(r, _count(r, 'Binary_Msh')) if _u8(r, 'Binary_Msh') != 0 else 0
        self.nodes = _nodes(r, _count(r, 'Binary_Msh'))
        self.vertices = 0
        self.indices = 0
        for _ in range(self.submeshes):
            verts, indices = _submesh(r, self.version)
            self.vertices += verts
            self.indices += indices
        self.animations = _count(r, 'Binary_Msh')
        self.frames = 0
        hasBox = self.version > 7 and (flags & 3) != 0
        for _ in range(self.animations): self.frames += _animation(r, hasBox)[1]
        _end(r, 'Binary_Msh')

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo('Mesh', items = [
            MetaInfo(f'Version: {self.version}'),
            MetaInfo(f'Submeshes: {self.submeshes}'),
            MetaInfo(f'Vertices: {self.vertices}'),
            MetaInfo(f'Indices: {self.indices}'),
            MetaInfo(f'Bones: {self.bones}'),
            MetaInfo(f'Nodes: {self.nodes}'),
            MetaInfo(f'Animations: {self.animations}'),
            MetaInfo(f'Frames: {self.frames}'),
        ])
    ]

#endregion

#region Binary_Anm

# Binary_Anm
class Binary_Anm(IHaveMetaInfo):
    Magic = Binary_Msh.Magic

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Anm(r)

    def __init__(self, r: BinaryReader):
        magic = _u32(r, 'Binary_Anm')
        if magic != self.Magic: _fail('Binary_Anm', f'unknown magic {magic:08X}')
        self.version = _u32(r, 'Binary_Anm')
        if self.version != 7 and self.version != 8 and self.version != 10: _fail('Binary_Anm', f'unknown version {self.version}')
        self.tracks, self.frames, self.boundingBoxes = _animation(r, self.version == 10)
        _end(r, 'Binary_Anm')

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo('Animation', items = [
            MetaInfo(f'Version: {self.version}'),
            MetaInfo(f'Tracks: {self.tracks}'),
            MetaInfo(f'Frames: {self.frames}'),
            MetaInfo(f'BoundingBoxes: {self.boundingBoxes}'),
        ])
    ]

#endregion

#region Binary_MapCache

# Binary_MapCache
class Binary_MapCache(IHaveMetaInfo):
    Magic = 0xF441451F

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_MapCache(r)

    def __init__(self, r: BinaryReader):
        magic = _u32(r, 'Binary_MapCache')
        if magic != self.Magic: _fail('Binary_MapCache', f'unknown magic {magic:08X}')
        self.version = _u32(r, 'Binary_MapCache')
        if self.version not in (10, 11, 20, 24): _fail('Binary_MapCache', f'unknown version {self.version}')
        self.meshBodies = _count(r, 'Binary_MapCache')
        self.shapeBodies = _count(r, 'Binary_MapCache')
        self.meshEntities = _count(r, 'Binary_MapCache')
        self.materials = 0
        self.vertexBuffers = 0
        self.extra = 0
        if self.version > 11:
            self.materials = _count(r, 'Binary_MapCache')
            self.vertexBuffers = _count(r, 'Binary_MapCache')
            self.extra = _count(r, 'Binary_MapCache')

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [
            MetaInfo(f'Version: {self.version}'),
            MetaInfo(f'MeshBodies: {self.meshBodies}'),
            MetaInfo(f'ShapeBodies: {self.shapeBodies}'),
            MetaInfo(f'MeshEntities: {self.meshEntities}'),
        ]
        if self.version > 11:
            items.append(MetaInfo(f'Materials: {self.materials}'))
            items.append(MetaInfo(f'VertexBuffers: {self.vertexBuffers}'))
            items.append(MetaInfo(f'Extra: {self.extra}'))
        return [MetaInfo('MapCache', items = items)]

#endregion
