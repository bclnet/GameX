from __future__ import annotations
import os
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
