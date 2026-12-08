from __future__ import annotations
import os
import struct
from io import BytesIO
from openx.core import BinaryReader
from openx.gfx import TextureAsBytes, ITextureSelect, TextureFlags, TextureFormat, TexturePixel
from gamex import ArcBinaryT, BinaryArchive, FileSource, MetaInfo, MetaContent, IHaveMetaInfo

# GTA III / Vice City version 1 is the directory-at-end form: the sibling .dir has no header and is read to its last byte.
# San Andreas version 2 starts with VER2, then the count, then the entries. A sector is 2048 bytes.
# Bad magic or a short directory throws. readData returns one entry and does not read the rest of the img.

#region Binary_RenderWare

# Binary_RenderWare
class Binary_RenderWare(ArcBinaryT):
    Sector = 2048

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        if r.length < 4: raise Exception('Binary_RenderWare: bad magic')
        magic = bytes(r.readBytes(4))
        if len(magic) < 4: raise Exception('Binary_RenderWare: bad magic')
        source.files = self.readVer2(r) if magic == b'VER2' else self.readDir(source, r.length)

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        size = 0 if file.packedSize is None else file.packedSize
        if file.offset < 0 or size < 0 or size > 2147483647 or file.offset > r.length or size > r.length - file.offset:
            raise Exception('Binary_RenderWare: short directory')
        r.seek(file.offset)
        buf = bytes(r.readBytes(size))
        if len(buf) != size: raise Exception('Binary_RenderWare: short directory')
        return BytesIO(buf)

    def readVer2(self, r: BinaryReader) -> list:
        length = r.length
        if length < 8: raise Exception('Binary_RenderWare: short directory')
        count = self.u32(r)
        if count > 2147483647 or 8 + count * 32 > length: raise Exception('Binary_RenderWare: short directory')
        files = []
        for i in range(count):
            offset = self.u32(r)
            streaming = self.u16(r)
            stored = self.u16(r)
            name = self.take(r, 24)
            storedSectors = stored if stored != 0 else streaming
            logicalSectors = streaming if streaming != 0 else stored
            files.append(self.entry(i, name, offset, logicalSectors, storedSectors, length))
        return files

    def readDir(self, source: BinaryArchive, imgLength: int) -> list:
        path = self.dirOf(source.binPath)
        if not path: raise Exception('Binary_RenderWare: bad magic')
        if os.path.isfile(path): stream = open(path, 'rb')
        elif source.vfx is not None and source.vfx.fileExists(path):
            stream = source.vfx.open(path)
            if stream is None: raise Exception('Binary_RenderWare: bad magic')
        else: raise Exception('Binary_RenderWare: bad magic')
        try:
            r = BinaryReader(stream, leaveOpen=True)
            length = r.length
            if length == 0 or length % 32 != 0 or length // 32 > 2147483647: raise Exception('Binary_RenderWare: short directory')
            files = []
            for i in range(length // 32):
                offset = self.u32(r)
                size = self.u32(r)
                name = self.take(r, 24)
                files.append(self.entry(i, name, offset, size, size, imgLength))
            return files
        finally:
            close = getattr(stream, 'close', None)
            if close: close()

    def entry(self, id: int, name: bytes, sector: int, logical: int, stored: int, imgLength: int) -> FileSource:
        offset = sector * self.Sector
        packed = stored * self.Sector
        if offset < 0 or packed < 0 or offset > imgLength or packed > imgLength - offset: raise Exception('Binary_RenderWare: short directory')
        return FileSource(id=id, path=self.nameOf(name), offset=offset, fileSize=logical * self.Sector, packedSize=packed)

    def nameOf(self, raw: bytes) -> str:
        raw = bytes(raw)
        n = raw.find(0)
        if n < 0: n = len(raw)
        return ''.join(chr(b) if b < 128 else '?' for b in raw[:n])

    def dirOf(self, path: str):
        if not path: return None
        return os.path.splitext(path)[0] + '.dir'

    def u16(self, r: BinaryReader) -> int: return self.num(r, 2)
    def u32(self, r: BinaryReader) -> int: return self.num(r, 4)

    def num(self, r: BinaryReader, n: int) -> int:
        b = self.take(r, n)
        return int.from_bytes(b, 'little')

    def take(self, r: BinaryReader, n: int) -> bytes:
        b = bytes(r.readBytes(n))
        if len(b) != n: raise Exception('Binary_RenderWare: short directory')
        return b

#endregion

# Vice City texture dictionary. A chunk is type, size, library id. Type 22 is the dictionary
# and type 21 is one texture. Platform 8 is D3D8. Compression 1 is DXT1, and 1555 is DXT1A.
# 3 is DXT3 and 5 is DXT5. An 8-bit palette is 1024 bytes of RwRGBA (R, G, B, A).
# Only mip 0 is kept. Any other platform throws.

#region Binary_Txd

class _Face:
    def __init__(self, name: str, width: int, height: int, format: tuple, bytes: bytes):
        self.name = name
        self.width = width
        self.height = height
        self.format = format
        self.bytes = bytes

# Binary_Txd
class Binary_Txd(ITextureSelect, IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Txd: truncated')
        return Binary_Txd.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Txd':
        if data is None or len(data) < 12: raise Exception('Binary_Txd: truncated')
        type = Binary_Txd.u32(data, 0)
        size = Binary_Txd.u32(data, 4)
        if type != 22: raise Exception('Binary_Txd: bad magic')
        if size > 2147483647 or 12 + size > len(data): raise Exception('Binary_Txd: truncated')
        end = 12 + size
        at = 12
        step = Binary_Txd.next(data, at, end)
        if step is None or step[0] != 1 or step[2] - step[1] < 4: raise Exception('Binary_Txd: truncated')
        at = step[3]
        count = Binary_Txd.u32(data, step[1])
        if count == 0 or count > 2147483647 or count * 12 > end - at: raise Exception('Binary_Txd: format' if count == 0 else 'Binary_Txd: truncated')
        faces = []
        while len(faces) < count:
            step = Binary_Txd.next(data, at, end)
            if step is None: raise Exception('Binary_Txd: truncated')
            at = step[3]
            if step[0] == 21: faces.append(Binary_Txd.readNative(data, step[1], step[2]))
        return Binary_Txd(faces)

    def __init__(self, faces: list):
        self.faces = faces
        self.selectNames = [f.name for f in faces]
        self.index = 0
        self.depth = 0
        self.mipMaps = 1
        self.texFlags = 0

    @property
    def maxId(self) -> int: return len(self.faces)
    @property
    def width(self) -> int: return self.faces[self.index].width
    @property
    def height(self) -> int: return self.faces[self.index].height

    def select(self, id: int) -> None:
        if 0 <= id < len(self.faces): self.index = id

    def create(self, platform: str, func):
        face = self.faces[self.index]
        return func(TextureAsBytes(face.bytes, face.format, [range(len(face.bytes))]))

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        face = self.faces[self.index]
        return [
            MetaInfo(None, MetaContent(type='Texture', name=os.path.basename(file.path), value=self)),
            MetaInfo('Texture', items=[
                MetaInfo(f'Count: {len(self.faces)}'),
                MetaInfo(f'Name: {face.name}'),
                MetaInfo(f'Format: {self.formatName(face.format[0])}'),
                MetaInfo(f'Width: {self.width}'),
                MetaInfo(f'Height: {self.height}'),
            ]),
        ]

    @staticmethod
    def readNative(data: bytes, at: int, end: int) -> _Face:
        native = None
        while True:
            step = Binary_Txd.next(data, at, end)
            if step is None: break
            at = step[3]
            if step[0] == 1 and native is None: native = data[step[1]:step[2]]
        if native is None or len(native) < 88: raise Exception('Binary_Txd: truncated')
        if Binary_Txd.u32(native, 0) != 8: raise Exception('Binary_Txd: platform')
        name = Binary_Txd.cString(native, 8, 32)
        raster = Binary_Txd.u32(native, 72)
        width = Binary_Txd.u16(native, 80)
        height = Binary_Txd.u16(native, 82)
        levels = native[85]
        compression = native[87]
        if width == 0 or height == 0 or levels == 0: raise Exception('Binary_Txd: format')
        cursor = 88
        palette = None
        if raster & 0x2000: palette, cursor = Binary_Txd.take(native, cursor, 1024)
        elif raster & 0x4000: palette, cursor = Binary_Txd.take(native, cursor, 64)
        level0 = None
        for i in range(levels):
            if len(native) - cursor < 4: raise Exception('Binary_Txd: truncated')
            n = Binary_Txd.u32(native, cursor)
            cursor += 4
            level, cursor = Binary_Txd.take(native, cursor, -1 if n > 2147483647 else n)
            if i == 0: level0 = level
        format, bytes_ = Binary_Txd.decode(raster, compression, width, height, palette, level0)
        return _Face(name, width, height, format, bytes_)

    @staticmethod
    def decode(raster: int, compression: int, width: int, height: int, palette: bytes, level0: bytes):
        blocks = ((width + 3) // 4) * ((height + 3) // 4)
        count = width * height
        if count <= 0 or count > 2147483647 // 4: raise Exception('Binary_Txd: format')
        if compression == 1: format = TextureFormat.DXT1A if (raster & 0x0F00) == 0x0100 else TextureFormat.DXT1
        elif compression == 3: format = TextureFormat.DXT3
        elif compression == 5: format = TextureFormat.DXT5
        elif compression == 0: format = TextureFormat.RGBA32
        else: raise Exception('Binary_Txd: format')
        if compression != 0:
            expect = blocks * (8 if compression == 1 else 16)
            if expect > 2147483647 or len(level0) != expect: raise Exception('Binary_Txd: format')
            return (format, TexturePixel.Unknown), level0
        if palette is not None:
            pal8 = (raster & 0x2000) != 0
            expect = count if pal8 else (count + 1) // 2
            if len(level0) != expect: raise Exception('Binary_Txd: format')
            return (format, TexturePixel.Unknown), Binary_Txd.expandPalette(palette, level0, count, pal8)
        return (format, TexturePixel.Unknown), Binary_Txd.expandRaw(raster, level0, count)

    @staticmethod
    def expandPalette(palette: bytes, indices: bytes, count: int, pal8: bool) -> bytes:
        px = bytearray(count * 4)
        for i in range(count):
            index = indices[i] if pal8 else ((indices[i // 2] & 0xF) if (i & 1) == 0 else (indices[i // 2] >> 4))
            p = index * 4
            if p + 4 > len(palette): raise Exception('Binary_Txd: format')
            d = i * 4
            px[d] = palette[p]
            px[d + 1] = palette[p + 1]
            px[d + 2] = palette[p + 2]
            px[d + 3] = palette[p + 3]
        return bytes(px)

    @staticmethod
    def expandRaw(raster: int, src: bytes, count: int) -> bytes:
        px = bytearray(count * 4)
        format = raster & 0x0F00
        if format == 0x0500:
            if len(src) != count * 4: raise Exception('Binary_Txd: format')
            for i in range(count):
                s = i * 4
                px[s] = src[s + 2]; px[s + 1] = src[s + 1]; px[s + 2] = src[s]; px[s + 3] = src[s + 3]
        elif format == 0x0600:
            if len(src) != count * 3: raise Exception('Binary_Txd: format')
            for i in range(count):
                s = i * 3; d = i * 4
                px[d] = src[s + 2]; px[d + 1] = src[s + 1]; px[d + 2] = src[s]; px[d + 3] = 255
        elif format == 0x0200 or format == 0x0100 or format == 0x0300:
            if len(src) != count * 2: raise Exception('Binary_Txd: format')
            for i in range(count):
                c = src[i * 2] | (src[i * 2 + 1] << 8)
                d = i * 4
                if format == 0x0200:
                    px[d] = Binary_Txd.scale5((c >> 11) & 31); px[d + 1] = Binary_Txd.scale6((c >> 5) & 63); px[d + 2] = Binary_Txd.scale5(c & 31); px[d + 3] = 255
                elif format == 0x0100:
                    px[d] = Binary_Txd.scale5((c >> 10) & 31); px[d + 1] = Binary_Txd.scale5((c >> 5) & 31); px[d + 2] = Binary_Txd.scale5(c & 31); px[d + 3] = ((c >> 15) & 1) * 255
                else:
                    px[d] = ((c >> 8) & 15) * 17; px[d + 1] = ((c >> 4) & 15) * 17; px[d + 2] = (c & 15) * 17; px[d + 3] = ((c >> 12) & 15) * 17
        else: raise Exception('Binary_Txd: format')
        return bytes(px)

    @staticmethod
    def scale5(v: int) -> int: return ((v << 3) | (v >> 2)) & 255
    @staticmethod
    def scale6(v: int) -> int: return ((v << 2) | (v >> 4)) & 255
    @staticmethod
    def formatName(type) -> str:
        if type == TextureFormat.DXT1: return 'DXT1'
        if type == TextureFormat.DXT1A: return 'DXT1A'
        if type == TextureFormat.DXT3: return 'DXT3'
        if type == TextureFormat.DXT5: return 'DXT5'
        if type == TextureFormat.RGBA32: return 'RGBA32'
        return 'Texture'
    @staticmethod
    def cString(raw: bytes, at: int, n: int) -> str:
        end = raw.find(0, at, at + n)
        if end < 0: end = at + n
        return ''.join(chr(b) if b < 128 else '?' for b in raw[at:end])
    @staticmethod
    def next(data: bytes, at: int, end: int):
        if end - at < 12: return None
        type = Binary_Txd.u32(data, at)
        size = Binary_Txd.u32(data, at + 4)
        if size > 2147483647 or at + 12 + size > end: raise Exception('Binary_Txd: truncated')
        body = at + 12
        bodyEnd = body + size
        return (type, body, bodyEnd, bodyEnd)
    @staticmethod
    def take(data: bytes, at: int, n: int):
        if n < 0 or at < 0 or len(data) - at < n: raise Exception('Binary_Txd: truncated')
        return data[at:at + n], at + n
    @staticmethod
    def u32(data: bytes, at: int) -> int:
        if at < 0 or len(data) - at < 4: raise Exception('Binary_Txd: truncated')
        return int.from_bytes(data[at:at + 4], 'little')
    @staticmethod
    def u16(data: bytes, at: int) -> int:
        if at < 0 or len(data) - at < 2: raise Exception('Binary_Txd: truncated')
        return int.from_bytes(data[at:at + 2], 'little')

#endregion

# A clump is type 16. A frame is 56 bytes: right, up, at, pos, parent, flags.
# Geometry below 0x34000 stores 12 bytes of surface color, then prelit colors, uvs, and triangles.
# Every morph, including 3.1 and 3.3, then stores a sphere and hasVertices, hasNormals.
# Triangles are uint16 v2, v1, material, v3. A native geometry is left empty.

#region Binary_Dff

class Binary_Dff(IHaveMetaInfo):
    class Frame:
        def __init__(self):
            self.right = (0.0, 0.0, 0.0)
            self.up = (0.0, 0.0, 0.0)
            self.at = (0.0, 0.0, 0.0)
            self.pos = (0.0, 0.0, 0.0)
            self.parent = -1
            self.flags = 0

    class Material:
        def __init__(self):
            self.texture = ''
            self.color = 0

    class Geom:
        def __init__(self):
            self.flags = 0
            self.version = 0
            self.positions = []
            self.normals = []
            self.uvs = []
            self.indices = []
            self.matIds = []
            self.materials = []

    class Atomic:
        def __init__(self):
            self.frame = 0
            self.geom = 0
            self.flags = 0

    def __init__(self):
        self.version = 0
        self.frames = []
        self.geoms = []
        self.atomics = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Dff: truncated')
        return Binary_Dff.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Dff':
        if data is None or len(data) < 12: raise Exception('Binary_Dff: truncated')
        step = Binary_Dff.next(data, 0, len(data))
        if step is None: raise Exception('Binary_Dff: truncated')
        if step[0] != 16: raise Exception('Binary_Dff: bad magic')
        dff = Binary_Dff()
        dff.version = Binary_Dff.versionOf(step[4])
        at = step[1]
        while True:
            child = Binary_Dff.next(data, at, step[2])
            if child is None: break
            at = child[3]
            if child[0] == 14: dff.frames.extend(Binary_Dff.readFrames(data, child[1], child[2]))
            elif child[0] == 26: dff.geoms.extend(Binary_Dff.readGeomList(data, child[1], child[2]))
            elif child[0] == 20: dff.atomics.append(Binary_Dff.readAtomic(data, child[1], child[2]))
        return dff

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        verts = sum(len(g.positions) for g in self.geoms)
        tris = sum(len(g.indices) // 3 for g in self.geoms)
        name = os.path.basename(file.path) if file is not None and file.path else 'dff'
        return [
            MetaInfo(None, MetaContent(type='Object', name=name, value=self)),
            MetaInfo('Model', items=[
                MetaInfo(f'Geometries: {len(self.geoms)}'),
                MetaInfo(f'Frames: {len(self.frames)}'),
                MetaInfo(f'Atomics: {len(self.atomics)}'),
                MetaInfo(f'Vertices: {verts}'),
                MetaInfo(f'Triangles: {tris}'),
            ]),
        ]

    @staticmethod
    def readFrames(data: bytes, body: int, end: int) -> list:
        step = Binary_Dff.next(data, body, end)
        if step is None or step[0] != 1: raise Exception('Binary_Dff: truncated')
        count = Binary_Dff.u32(data, step[1])
        if count < 0 or count * 56 + 4 > step[2] - step[1]: raise Exception('Binary_Dff: truncated')
        frames = []
        for i in range(count):
            o = step[1] + 4 + i * 56
            frame = Binary_Dff.Frame()
            frame.right = Binary_Dff.v3(data, o)
            frame.up = Binary_Dff.v3(data, o + 12)
            frame.at = Binary_Dff.v3(data, o + 24)
            frame.pos = Binary_Dff.v3(data, o + 36)
            frame.parent = Binary_Dff.i32(data, o + 48)
            frame.flags = Binary_Dff.u32(data, o + 52)
            frames.append(frame)
        return frames

    @staticmethod
    def readGeomList(data: bytes, body: int, end: int) -> list:
        geoms = []
        at = body
        while True:
            step = Binary_Dff.next(data, at, end)
            if step is None: break
            at = step[3]
            if step[0] == 15: geoms.append(Binary_Dff.readGeom(data, step[1], step[2], Binary_Dff.versionOf(step[4])))
        return geoms

    @staticmethod
    def readGeom(data: bytes, body: int, end: int, version: int):
        structured = None
        structVer = version
        mats = []
        at = body
        while True:
            step = Binary_Dff.next(data, at, end)
            if step is None: break
            at = step[3]
            if step[0] == 1 and structured is None:
                structured = data[step[1]:step[2]]
                structVer = Binary_Dff.versionOf(step[4])
            elif step[0] == 8:
                mats.extend(Binary_Dff.readMaterials(data, step[1], step[2]))
        if structured is None: raise Exception('Binary_Dff: truncated')
        geom = Binary_Dff.readGeomStruct(structured, structVer)
        geom.materials = mats
        return geom

    @staticmethod
    def readGeomStruct(st: bytes, version: int):
        if len(st) < 16: raise Exception('Binary_Dff: geometry')
        flags = Binary_Dff.u32(st, 0)
        numTri = Binary_Dff.u32(st, 4)
        numVert = Binary_Dff.u32(st, 8)
        numMorph = Binary_Dff.u32(st, 12)
        geom = Binary_Dff.Geom()
        geom.flags = flags
        geom.version = version
        if (flags & 0x01000000) != 0 or numTri < 0 or numVert < 0 or numMorph < 0:
            if (flags & 0x01000000) != 0: return geom
            raise Exception('Binary_Dff: geometry')
        o = 16
        if version < 0x34000: o = Binary_Dff.skip(st, o, 12)
        if (flags & 8) != 0: o = Binary_Dff.skip(st, o, numVert * 4)
        if (flags & 4) != 0:
            o = Binary_Dff.skip(st, o, numVert * 8)
            u = o - numVert * 8
            geom.uvs = [(Binary_Dff.f32(st, u + i * 8), Binary_Dff.f32(st, u + i * 8 + 4)) for i in range(numVert)]
        if (flags & 0x80) != 0: o = Binary_Dff.skip(st, o, numVert * 8)
        o = Binary_Dff.skip(st, o, numTri * 8)
        tri = o - numTri * 8
        indices = []
        matIds = []
        for i in range(numTri):
            v2 = Binary_Dff.u16(st, tri)
            v1 = Binary_Dff.u16(st, tri + 2)
            mat = Binary_Dff.u16(st, tri + 4)
            v3 = Binary_Dff.u16(st, tri + 6)
            tri += 8
            if v1 >= numVert or v2 >= numVert or v3 >= numVert: raise Exception('Binary_Dff: geometry')
            indices.extend((v2, v1, v3))
            matIds.append(mat)
        geom.indices = indices
        geom.matIds = matIds
        pos = []
        nrm = []
        for m in range(numMorph):
            o = Binary_Dff.skip(st, o, 16)
            o = Binary_Dff.skip(st, o, 8)
            hasV = Binary_Dff.i32(st, o - 8)
            hasN = Binary_Dff.i32(st, o - 4)
            if hasV not in (0, 1) or hasN not in (0, 1): raise Exception('Binary_Dff: geometry')
            if hasV != 0:
                o = Binary_Dff.skip(st, o, numVert * 12)
                if m == 0:
                    p = o - numVert * 12
                    pos = [Binary_Dff.v3(st, p + i * 12) for i in range(numVert)]
            if hasN != 0:
                o = Binary_Dff.skip(st, o, numVert * 12)
                if m == 0:
                    p = o - numVert * 12
                    nrm = [Binary_Dff.v3(st, p + i * 12) for i in range(numVert)]
        if o != len(st): raise Exception('Binary_Dff: geometry')
        geom.positions = pos
        geom.normals = nrm
        return geom

    @staticmethod
    def readMaterials(data: bytes, body: int, end: int) -> list:
        mats = []
        at = body
        while True:
            step = Binary_Dff.next(data, at, end)
            if step is None: break
            at = step[3]
            if step[0] == 7: mats.append(Binary_Dff.readMaterial(data, step[1], step[2], Binary_Dff.versionOf(step[4])))
        return mats

    @staticmethod
    def readMaterial(data: bytes, body: int, end: int, version: int):
        st = None
        texBody = -1
        texEnd = 0
        at = body
        while True:
            step = Binary_Dff.next(data, at, end)
            if step is None: break
            at = step[3]
            if step[0] == 1 and st is None: st = data[step[1]:step[2]]
            elif step[0] == 6 and texBody < 0:
                texBody = step[1]
                texEnd = step[2]
        if st is None or len(st) < 16 or (version >= 0x30400 and len(st) < 28): raise Exception('Binary_Dff: truncated')
        name = ''
        if Binary_Dff.i32(st, 12) != 0 and texBody >= 0: name = Binary_Dff.firstString(data, texBody, texEnd)
        mat = Binary_Dff.Material()
        mat.texture = name
        mat.color = Binary_Dff.u32(st, 4)
        return mat

    @staticmethod
    def firstString(data: bytes, body: int, end: int) -> str:
        at = body
        while True:
            step = Binary_Dff.next(data, at, end)
            if step is None: break
            at = step[3]
            if step[0] == 2: return Binary_Dff.cString(data, step[1], step[2] - step[1])
        return ''

    @staticmethod
    def readAtomic(data: bytes, body: int, end: int):
        step = Binary_Dff.next(data, body, end)
        if step is None or step[0] != 1 or step[2] - step[1] < 16: raise Exception('Binary_Dff: truncated')
        atomic = Binary_Dff.Atomic()
        atomic.frame = Binary_Dff.u32(data, step[1])
        atomic.geom = Binary_Dff.u32(data, step[1] + 4)
        atomic.flags = Binary_Dff.u32(data, step[1] + 8)
        return atomic

    @staticmethod
    def versionOf(lib: int) -> int:
        if (lib & 0xFFFF0000) != 0: return (((lib >> 14) & 0x3FF00) + 0x30000) | ((lib >> 16) & 0x3F)
        return (lib << 8) & 0xFFFFFFFF

    @staticmethod
    def skip(st: bytes, o: int, n: int) -> int:
        if n < 0 or o < 0 or n > len(st) - o: raise Exception('Binary_Dff: geometry')
        return o + n

    @staticmethod
    def next(data: bytes, at: int, end: int):
        if end - at < 12: return None
        type = Binary_Dff.u32(data, at)
        size = Binary_Dff.u32(data, at + 4)
        lib = Binary_Dff.u32(data, at + 8)
        if size > 2147483647 or at + 12 + size > end: raise Exception('Binary_Dff: truncated')
        body = at + 12
        bodyEnd = body + size
        return (type, body, bodyEnd, bodyEnd, lib)

    @staticmethod
    def u32(data: bytes, at: int) -> int:
        if at < 0 or len(data) - at < 4: raise Exception('Binary_Dff: truncated')
        return int.from_bytes(data[at:at + 4], 'little')
    @staticmethod
    def i32(data: bytes, at: int) -> int:
        v = Binary_Dff.u32(data, at)
        return v - 0x100000000 if v >= 0x80000000 else v
    @staticmethod
    def u16(data: bytes, at: int) -> int:
        if at < 0 or len(data) - at < 2: raise Exception('Binary_Dff: truncated')
        return int.from_bytes(data[at:at + 2], 'little')
    @staticmethod
    def f32(data: bytes, at: int) -> float:
        return struct.unpack_from('<f', data, at)[0]
    @staticmethod
    def v3(data: bytes, at: int):
        return (Binary_Dff.f32(data, at), Binary_Dff.f32(data, at + 4), Binary_Dff.f32(data, at + 8))
    @staticmethod
    def cString(raw: bytes, at: int, n: int) -> str:
        end = raw.find(0, at, at + n)
        if end < 0: end = at + n
        return raw[at:end].decode('latin1', 'replace')

#endregion

# COLL is version 1, packed back to back. Three Vice City peds are one byte short, so the counts sit at 71.
# cop's box count does not fit in the model; the vertices and faces after that count do. COL2, COL3, and COL4 are rejected.

#region Binary_Col

class Binary_Col(IHaveMetaInfo):
    class Model:
        def __init__(self):
            self.name = ''
            self.modelId = 0
            self.radius = 0.0
            self.center = (0.0, 0.0, 0.0)
            self.min = (0.0, 0.0, 0.0)
            self.max = (0.0, 0.0, 0.0)
            self.spheres = []
            self.boxes = []
            self.lines = []
            self.vertices = []
            self.faces = []

    class Sphere:
        def __init__(self):
            self.radius = 0.0
            self.center = (0.0, 0.0, 0.0)
            self.surface = 0

    class Box:
        def __init__(self):
            self.min = (0.0, 0.0, 0.0)
            self.max = (0.0, 0.0, 0.0)
            self.surface = 0

    class Line:
        def __init__(self):
            self.a = (0.0, 0.0, 0.0)
            self.b = (0.0, 0.0, 0.0)

    class Face:
        def __init__(self):
            self.a = 0
            self.b = 0
            self.c = 0
            self.surface = 0

    def __init__(self):
        self.models = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Col: truncated')
        return Binary_Col.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Col':
        if data is None or len(data) < 8: raise Exception('Binary_Col: truncated')
        offs = []
        for i in range(len(data) - 3):
            if data[i:i + 3] != b'COL': continue
            if data[i + 3] in (ord('L'), ord('2'), ord('3'), ord('4')): offs.append(i)
        if len(offs) == 0 or offs[0] != 0: raise Exception('Binary_Col: bad magic')
        col = Binary_Col()
        for n, at in enumerate(offs):
            end = offs[n + 1] if n + 1 < len(offs) else len(data)
            if data[at + 3] != ord('L'): raise Exception('Binary_Col: version')
            col.models.append(Binary_Col.readModel(data, at, end))
        return col

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        spheres = sum(len(m.spheres) for m in self.models)
        boxes = sum(len(m.boxes) for m in self.models)
        lines = sum(len(m.lines) for m in self.models)
        verts = sum(len(m.vertices) for m in self.models)
        faces = sum(len(m.faces) for m in self.models)
        return [
            MetaInfo('Collision', items=[
                MetaInfo(f'Models: {len(self.models)}'),
                MetaInfo(f'Spheres: {spheres}'),
                MetaInfo(f'Boxes: {boxes}'),
                MetaInfo(f'Lines: {lines}'),
                MetaInfo(f'Vertices: {verts}'),
                MetaInfo(f'Faces: {faces}'),
            ]),
        ]

    @staticmethod
    def readModel(data: bytes, at: int, end: int):
        model = Binary_Col.tryModel(data, at, end, 72)
        if model is None: model = Binary_Col.tryModel(data, at, end, 71)
        if model is None: raise Exception('Binary_Col: truncated')
        return model

    @staticmethod
    def tryModel(data: bytes, at: int, end: int, countsAt: int):
        if end - at < countsAt: return None
        body = Binary_Col.readBody(data, at + countsAt, end)
        if body is None: return None
        bounds = at + countsAt - 40
        model = Binary_Col.Model()
        model.name = Binary_Col.name(data, at + 8)
        model.modelId = Binary_Col.i16(data, at + countsAt - 42)
        model.radius = Binary_Col.f32(data, bounds)
        model.center = Binary_Col.v3(data, bounds + 4)
        model.min = Binary_Col.v3(data, bounds + 16)
        model.max = Binary_Col.v3(data, bounds + 28)
        model.spheres, model.lines, model.boxes, model.vertices, model.faces = body
        return model

    @staticmethod
    def readBody(data: bytes, o: int, end: int):
        step = Binary_Col.tryU32(data, o, end)
        if step is None or not Binary_Col.fit(step[1], end, step[0], 20): return None
        ns, o = step
        spheres = []
        for _ in range(ns):
            sphere = Binary_Col.Sphere()
            sphere.radius = Binary_Col.f32(data, o)
            sphere.center = Binary_Col.v3(data, o + 4)
            sphere.surface = Binary_Col.u32(data, o + 16)
            spheres.append(sphere)
            o += 20
        step = Binary_Col.tryU32(data, o, end)
        if step is None or not Binary_Col.fit(step[1], end, step[0], 24): return None
        nl, o = step
        lines = []
        for _ in range(nl):
            line = Binary_Col.Line()
            line.a = Binary_Col.v3(data, o)
            line.b = Binary_Col.v3(data, o + 12)
            lines.append(line)
            o += 24
        step = Binary_Col.tryU32(data, o, end)
        if step is None: return None
        nb, o = step
        boxes = []
        if Binary_Col.fit(o, end, nb, 28):
            for _ in range(nb):
                box = Binary_Col.Box()
                box.min = Binary_Col.v3(data, o)
                box.max = Binary_Col.v3(data, o + 12)
                box.surface = Binary_Col.u32(data, o + 24)
                boxes.append(box)
                o += 28
        step = Binary_Col.tryU32(data, o, end)
        if step is None or not Binary_Col.fit(step[1], end, step[0], 12): return None
        nv, o = step
        vertices = []
        for _ in range(nv):
            vertices.append(Binary_Col.v3(data, o))
            o += 12
        step = Binary_Col.tryU32(data, o, end)
        if step is None or not Binary_Col.fit(step[1], end, step[0], 16): return None
        nf, o = step
        faces = []
        for _ in range(nf):
            face = Binary_Col.Face()
            face.a = Binary_Col.u32(data, o)
            face.b = Binary_Col.u32(data, o + 4)
            face.c = Binary_Col.u32(data, o + 8)
            face.surface = Binary_Col.u32(data, o + 12)
            faces.append(face)
            o += 16
        if o != end: return None
        return spheres, lines, boxes, vertices, faces

    @staticmethod
    def fit(o: int, end: int, count: int, stride: int) -> bool:
        return o <= end and count * stride <= end - o
    @staticmethod
    def tryU32(data: bytes, o: int, end: int):
        if o < 0 or end - o < 4 or len(data) - o < 4: return None
        return Binary_Col.u32(data, o), o + 4
    @staticmethod
    def u32(data: bytes, at: int) -> int:
        if at < 0 or len(data) - at < 4: raise Exception('Binary_Col: truncated')
        return int.from_bytes(data[at:at + 4], 'little')
    @staticmethod
    def i16(data: bytes, at: int) -> int:
        if at < 0 or len(data) - at < 2: raise Exception('Binary_Col: truncated')
        v = int.from_bytes(data[at:at + 2], 'little')
        return v - 0x10000 if v >= 0x8000 else v
    @staticmethod
    def f32(data: bytes, at: int) -> float:
        return struct.unpack_from('<f', data, at)[0]
    @staticmethod
    def v3(data: bytes, at: int):
        return (Binary_Col.f32(data, at), Binary_Col.f32(data, at + 4), Binary_Col.f32(data, at + 8))
    @staticmethod
    def name(data: bytes, at: int) -> str:
        end = at
        while end < at + 22 and end < len(data) and Binary_Col.nameByte(data[end]): end += 1
        return data[at:end].decode('ascii')
    @staticmethod
    def nameByte(c: int) -> bool:
        return 48 <= c <= 57 or 65 <= c <= 90 or 97 <= c <= 122 or c == 95

#endregion
