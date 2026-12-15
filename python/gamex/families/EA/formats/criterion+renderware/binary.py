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

# Vice City sound bank. sfx.SDT is 20-byte records and the PCM is the sibling .RAW.
# A record is offset, size, sample rate, loop start, and loop end. Loop end 0xFFFFFFFF is no loop.
# A loop end past the sample is stored. Each sound is named 0000.wav and returned as 16-bit mono PCM.

#region Binary_Sdt

class Binary_Sdt(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        r.seek(0)
        data = bytes(r.readBytes(r.length))
        if len(data) != r.length: raise Exception('Binary_Sdt: truncated')
        source.files = self.files(data, self.rawLength(source))

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        tag = file.tag if isinstance(file.tag, (bytes, bytearray)) else None
        if tag is None or len(tag) < 12: raise Exception('Binary_Sdt: truncated')
        rate = int.from_bytes(tag[0:4], 'little')
        size = 0 if file.packedSize is None else file.packedSize
        offset = 0 if file.offset is None else file.offset
        if offset < 0 or size <= 0 or size > 2147483647: raise Exception('Binary_Sdt: truncated')
        stream = self.openRaw(source)
        try:
            stream.seek(offset)
            pcm = stream.read(size)
            if pcm is None or len(pcm) != size: raise Exception('Binary_Sdt: truncated')
            return BytesIO(self.wav(bytes(pcm), rate))
        finally:
            close = getattr(stream, 'close', None)
            if close: close()

    @staticmethod
    def files(data: bytes, rawLength: int) -> list:
        if data is None or len(data) == 0 or len(data) % 20 != 0 or len(data) // 20 > 2147483647:
            raise Exception('Binary_Sdt: truncated')
        files = []
        for i in range(len(data) // 20):
            o = i * 20
            offset = int.from_bytes(data[o:o + 4], 'little')
            size = int.from_bytes(data[o + 4:o + 8], 'little')
            rate = int.from_bytes(data[o + 8:o + 12], 'little')
            loopStart = int.from_bytes(data[o + 12:o + 16], 'little')
            loopEnd = int.from_bytes(data[o + 16:o + 20], 'little')
            if size == 0 or size % 2 != 0 or rate == 0 or size > 2147483647:
                raise Exception('Binary_Sdt: truncated')
            if rawLength < 0 or offset > rawLength or size > rawLength - offset:
                raise Exception('Binary_Sdt: truncated')
            tag = rate.to_bytes(4, 'little') + loopStart.to_bytes(4, 'little') + loopEnd.to_bytes(4, 'little')
            files.append(FileSource(id=i, path=f'{i:04d}.wav', offset=offset, fileSize=44 + size, packedSize=size, tag=tag))
        return files

    @staticmethod
    def wav(pcm: bytes, rate: int) -> bytes:
        if pcm is None or rate <= 0 or rate > 0x7FFFFFFF or len(pcm) > 2147483647 - 44:
            raise Exception('Binary_Sdt: truncated')
        n = len(pcm)
        return b''.join((
            b'RIFF', (36 + n).to_bytes(4, 'little'), b'WAVE', b'fmt ',
            (16).to_bytes(4, 'little'), (1).to_bytes(2, 'little'), (1).to_bytes(2, 'little'),
            int(rate).to_bytes(4, 'little'), (int(rate) * 2).to_bytes(4, 'little'),
            (2).to_bytes(2, 'little'), (16).to_bytes(2, 'little'),
            b'data', n.to_bytes(4, 'little'), pcm,
        ))

    def rawLength(self, source: BinaryArchive) -> int:
        stream = self.openRaw(source)
        try:
            stream.seek(0, 2)
            return stream.tell()
        finally:
            close = getattr(stream, 'close', None)
            if close: close()

    def openRaw(self, source: BinaryArchive):
        path = self.rawOf(source.binPath)
        if not path: raise Exception('Binary_Sdt: truncated')
        if os.path.isfile(path): return open(path, 'rb')
        if source.vfx is not None and source.vfx.fileExists(path):
            stream = source.vfx.open(path)
            if stream is not None: return stream
        raise Exception('Binary_Sdt: truncated')

    def rawOf(self, path: str):
        if not path: return None
        return os.path.splitext(path)[0] + '.RAW'

#endregion

# Vice City radio. Each byte is XOR 0x22. The result is an MP3. A short file is truncated.
# A header that is not an MPEG frame is bad magic. KCHAT and VCPR keep a 128-byte ID3v1 tag.

#region Binary_Adf

class Binary_Adf(IHaveMetaInfo):
    Rate1L1 = (0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448, 0)
    Rate1L2 = (0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384, 0)
    Rate1L3 = (0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0)
    Rate2L1 = (0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256, 0)
    Rate2 = (0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0)
    Sr1 = (44100, 48000, 32000)
    Sr2 = (22050, 24000, 16000)
    Sr25 = (11025, 12000, 8000)

    def __init__(self):
        self.data = b''
        self.version = 0
        self.layer = 0
        self.bitRate = 0
        self.sampleRate = 0
        self.channels = 0

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Adf: truncated')
        return Binary_Adf.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Adf':
        if data is None or len(data) < 4: raise Exception('Binary_Adf: truncated')
        raw = bytearray(data)
        for i in range(len(raw)): raw[i] ^= 0x22
        adf = Binary_Adf.header(raw)
        adf.data = bytes(raw)
        return adf

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        name = os.path.basename(file.path) if file is not None and file.path else ''
        return [
            MetaInfo(None, MetaContent(type='AudioPlayer', name=name, value=self.data, tag='.mp3')),
            MetaInfo('Mpeg', items=[
                MetaInfo(f'Version: {self.version}'),
                MetaInfo(f'Layer: {self.layer}'),
                MetaInfo(f'BitRate: {self.bitRate}'),
                MetaInfo(f'SampleRate: {self.sampleRate}'),
                MetaInfo(f'Channels: {self.channels}'),
            ]),
        ]

    @staticmethod
    def header(data: bytearray) -> 'Binary_Adf':
        verBits = (data[1] >> 3) & 3
        layerBits = (data[1] >> 1) & 3
        if data[0] != 0xFF or (data[1] & 0xE0) != 0xE0 or verBits == 1 or layerBits == 0: raise Exception('Binary_Adf: bad magic')
        version = 1 if verBits == 3 else 2 if verBits == 2 else 25
        layer = 1 if layerBits == 3 else 2 if layerBits == 2 else 3
        index = (data[2] >> 4) & 15
        sr = (data[2] >> 2) & 3
        if index == 0 or index == 15 or sr == 3: raise Exception('Binary_Adf: bad magic')
        table = (Binary_Adf.Rate1L1 if layer == 1 else Binary_Adf.Rate1L2 if layer == 2 else Binary_Adf.Rate1L3) if version == 1 else (Binary_Adf.Rate2L1 if layer == 1 else Binary_Adf.Rate2)
        rates = Binary_Adf.Sr1 if version == 1 else Binary_Adf.Sr2 if version == 2 else Binary_Adf.Sr25
        adf = Binary_Adf()
        adf.version = version
        adf.layer = layer
        adf.bitRate = table[index]
        adf.sampleRate = rates[sr]
        adf.channels = 1 if ((data[3] >> 6) & 3) == 3 else 2
        return adf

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

    def tryFace(self, name: str) -> int:
        if not name: return -1
        key = name.lower()
        for i, face in enumerate(self.faces):
            if face.name.lower() == key: return i
        return -1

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
        self.binPath = ''

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Dff: truncated')
        dff = Binary_Dff.read(data)
        dff.binPath = f.path if f is not None and f.path else ''
        return dff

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

# ANPK is version 1. A NAME chunk is padded to 4 bytes. Each keyframe ends with its time.
# KR00 is rotation, KRT0 adds position, and KRTS adds scale. ANP3 is rejected.

#region Binary_Ifp

class Binary_Ifp(IHaveMetaInfo):
    class Anim:
        def __init__(self):
            self.name = ''
            self.unknown = 0
            self.bones = []

    class Bone:
        def __init__(self):
            self.name = ''
            self.unknown = 0
            self.next = 0
            self.prev = 0
            self.kind = ''
            self.frames = []

    class Frame:
        def __init__(self):
            self.rot = (0.0, 0.0, 0.0, 1.0)
            self.pos = (0.0, 0.0, 0.0)
            self.scale = (1.0, 1.0, 1.0)
            self.time = 0.0

    def __init__(self):
        self.name = ''
        self.anims = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Ifp: truncated')
        return Binary_Ifp.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Ifp':
        if data is None or len(data) < 8: raise Exception('Binary_Ifp: truncated')
        magic = data[:4].decode('ascii')
        if magic == 'ANP3': raise Exception('Binary_Ifp: version')
        if magic != 'ANPK': raise Exception('Binary_Ifp: bad magic')
        size = Binary_Ifp.u32(data, 4)
        if 8 + size != len(data): raise Exception('Binary_Ifp: truncated')
        o = 8
        info, o = Binary_Ifp.chunk(data, o, len(data), 'INFO')
        if len(info) < 4: raise Exception('Binary_Ifp: truncated')
        count = Binary_Ifp.u32(info, 0)
        ifp = Binary_Ifp()
        ifp.name = Binary_Ifp.cstring(info, 4)
        for _ in range(count):
            named, o = Binary_Ifp.chunk(data, o, len(data), 'NAME')
            dgan, o = Binary_Ifp.chunk(data, o, len(data), 'DGAN')
            ifp.anims.append(Binary_Ifp.readAnim(dgan, Binary_Ifp.cstring(named, 0)))
        if o != len(data): raise Exception('Binary_Ifp: truncated')
        return ifp

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        bones = sum(len(anim.bones) for anim in self.anims)
        frames = sum(len(bone.frames) for anim in self.anims for bone in anim.bones)
        return [
            MetaInfo('Animation', items=[
                MetaInfo(f'Name: {self.name}'),
                MetaInfo(f'Anims: {len(self.anims)}'),
                MetaInfo(f'Bones: {bones}'),
                MetaInfo(f'Frames: {frames}'),
            ]),
        ]

    @staticmethod
    def readAnim(data: bytes, name: str):
        o = 0
        info, o = Binary_Ifp.chunk(data, o, len(data), 'INFO')
        if len(info) < 8: raise Exception('Binary_Ifp: truncated')
        bones = Binary_Ifp.u32(info, 0)
        anim = Binary_Ifp.Anim()
        anim.name = name
        anim.unknown = Binary_Ifp.i32(info, 4)
        for _ in range(bones):
            cpan, o = Binary_Ifp.chunk(data, o, len(data), 'CPAN')
            anim.bones.append(Binary_Ifp.readBone(cpan))
        if o != len(data): raise Exception('Binary_Ifp: truncated')
        return anim

    @staticmethod
    def readBone(data: bytes):
        o = 0
        anim, o = Binary_Ifp.chunk(data, o, len(data), 'ANIM')
        if len(anim) < 44: raise Exception('Binary_Ifp: truncated')
        kind, raw, o = Binary_Ifp.take(data, o, len(data))
        stride = 20 if kind == 'KR00' else 32 if kind == 'KRT0' else 44 if kind == 'KRTS' else 0
        frames = Binary_Ifp.i32(anim, 28)
        if stride == 0 or frames < 0 or frames * stride != len(raw) or o != len(data): raise Exception('Binary_Ifp: frame')
        bone = Binary_Ifp.Bone()
        bone.name = Binary_Ifp.cstring(anim, 0)
        bone.unknown = Binary_Ifp.i32(anim, 32)
        bone.next = Binary_Ifp.i32(anim, 36)
        bone.prev = Binary_Ifp.i32(anim, 40)
        bone.kind = kind
        for i in range(frames):
            at = i * stride
            frame = Binary_Ifp.Frame()
            frame.rot = (Binary_Ifp.f32(raw, at), Binary_Ifp.f32(raw, at + 4), Binary_Ifp.f32(raw, at + 8), Binary_Ifp.f32(raw, at + 12))
            frame.pos = Binary_Ifp.v3(raw, at + 16) if stride >= 32 else (0.0, 0.0, 0.0)
            frame.scale = Binary_Ifp.v3(raw, at + 28) if stride >= 44 else (1.0, 1.0, 1.0)
            frame.time = Binary_Ifp.f32(raw, at + stride - 4)
            bone.frames.append(frame)
        return bone

    @staticmethod
    def chunk(data: bytes, o: int, end: int, expect: str):
        kind, payload, o = Binary_Ifp.take(data, o, end)
        if kind != expect: raise Exception('Binary_Ifp: bad magic')
        return payload, o

    @staticmethod
    def take(data: bytes, o: int, end: int):
        if o < 0 or end - o < 8 or len(data) - o < 8: raise Exception('Binary_Ifp: truncated')
        kind = data[o:o + 4].decode('ascii')
        size = Binary_Ifp.u32(data, o + 4)
        if o + 8 + size > end: raise Exception('Binary_Ifp: truncated')
        payload = data[o + 8:o + 8 + size]
        o += 8 + size
        if o & 3:
            aligned = (o + 3) & ~3
            if aligned > end:
                if o != end: raise Exception('Binary_Ifp: truncated')
            else: o = aligned
        return kind, payload, o

    @staticmethod
    def u32(data: bytes, at: int) -> int:
        if at < 0 or len(data) - at < 4: raise Exception('Binary_Ifp: truncated')
        return int.from_bytes(data[at:at + 4], 'little')
    @staticmethod
    def i32(data: bytes, at: int) -> int:
        v = Binary_Ifp.u32(data, at)
        return v - 0x100000000 if v >= 0x80000000 else v
    @staticmethod
    def f32(data: bytes, at: int) -> float:
        return struct.unpack_from('<f', data, at)[0]
    @staticmethod
    def v3(data: bytes, at: int):
        return (Binary_Ifp.f32(data, at), Binary_Ifp.f32(data, at + 4), Binary_Ifp.f32(data, at + 8))
    @staticmethod
    def cstring(data: bytes, at: int) -> str:
        end = at
        while end < len(data) and data[end] != 0: end += 1
        return data[at:end].decode('ascii')

#endregion

# A TABL file is Vice City. MAIN points at TKEY. Every other table is an 8-byte name, then TKEY. Strings are UTF-16.

#region Binary_Gxt

class Binary_Gxt(IHaveMetaInfo):
    class Table:
        def __init__(self):
            self.name = ''
            self.entries = []

    class Entry:
        def __init__(self):
            self.key = ''
            self.text = ''
            self.offset = 0

    def __init__(self):
        self.tables = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Gxt: truncated')
        return Binary_Gxt.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Gxt':
        if data is None or len(data) < 8 or data[:4] != b'TABL': raise Exception('Binary_Gxt: bad magic')
        size = Binary_Gxt.u32(data, 4)
        if size % 12 != 0 or 8 + size > len(data): raise Exception('Binary_Gxt: truncated')
        gxt = Binary_Gxt()
        count = size // 12
        for i in range(count):
            at = 8 + i * 12
            name = Binary_Gxt.name8(data, at)
            offset = Binary_Gxt.u32(data, at + 8)
            if offset > len(data): raise Exception('Binary_Gxt: truncated')
            pos = offset
            if name != 'MAIN':
                if pos > len(data) - 8 or Binary_Gxt.name8(data, pos) != name: raise Exception('Binary_Gxt: table')
                pos += 8
            if pos > len(data) - 8 or data[pos:pos + 4] != b'TKEY': raise Exception('Binary_Gxt: bad magic')
            keySize = Binary_Gxt.u32(data, pos + 4)
            if keySize % 12 != 0 or pos + 8 + keySize > len(data): raise Exception('Binary_Gxt: truncated')
            table = Binary_Gxt.Table()
            table.name = name
            keys = keySize // 12
            for k in range(keys):
                row = pos + 8 + k * 12
                entry = Binary_Gxt.Entry()
                entry.offset = Binary_Gxt.u32(data, row)
                entry.key = Binary_Gxt.name8(data, row + 4)
                table.entries.append(entry)
            dataAt = pos + 8 + keySize
            if dataAt > len(data) - 8 or data[dataAt:dataAt + 4] != b'TDAT': raise Exception('Binary_Gxt: bad magic')
            dataSize = Binary_Gxt.u32(data, dataAt + 4)
            textAt = dataAt + 8
            if textAt + dataSize > len(data): raise Exception('Binary_Gxt: truncated')
            for entry in table.entries: entry.text = Binary_Gxt.utf16(data, textAt, textAt + dataSize, entry.offset)
            end = textAt + dataSize
            if i + 1 < count:
                nxt = Binary_Gxt.u32(data, 8 + (i + 1) * 12 + 8)
                if nxt < end or nxt - end > 3: raise Exception('Binary_Gxt: truncated')
            elif end != len(data): raise Exception('Binary_Gxt: truncated')
            gxt.tables.append(table)
        return gxt

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        entries = sum(len(table.entries) for table in self.tables)
        return [
            MetaInfo('Text', items=[
                MetaInfo(f'Tables: {len(self.tables)}'),
                MetaInfo(f'Entries: {entries}'),
            ]),
        ]

    @staticmethod
    def utf16(data: bytes, start: int, end: int, offset: int) -> str:
        o = start + offset
        if offset < 0 or o > end: raise Exception('Binary_Gxt: truncated')
        chars = []
        while o + 1 < end:
            c = int.from_bytes(data[o:o + 2], 'little')
            o += 2
            if c == 0: return ''.join(chars)
            chars.append(chr(c))
        raise Exception('Binary_Gxt: truncated')

    @staticmethod
    def name8(data: bytes, at: int) -> str:
        n = 0
        while n < 8 and data[at + n] != 0: n += 1
        return data[at:at + n].decode('ascii')

    @staticmethod
    def u32(data: bytes, at: int) -> int:
        if at < 0 or len(data) - at < 4: raise Exception('Binary_Gxt: truncated')
        return int.from_bytes(data[at:at + 4], 'little')

#endregion

# IDE and IPL are the text sections of a level. A line that starts a block is the section name, and end closes it.

#region Binary_Ide

class Binary_Ide(IHaveMetaInfo):
    class Section:
        def __init__(self):
            self.name = ''
            self.rows = []
            self.comments = []

    class Obj:
        def __init__(self):
            self.id = 0
            self.model = ''
            self.texture = ''
            self.drawDistances = []
            self.flags = 0

    class Tobj:
        def __init__(self):
            self.id = 0
            self.model = ''
            self.texture = ''
            self.drawDistances = []
            self.flags = 0
            self.timeOn = 0
            self.timeOff = 0

    class Weap:
        def __init__(self):
            self.id = 0
            self.model = ''
            self.texture = ''
            self.anim = ''
            self.count = 0
            self.drawDistance = 0
            self.flags = 0

    class Hier:
        def __init__(self):
            self.id = 0
            self.model = ''
            self.texture = ''

    class Ped:
        def __init__(self):
            self.id = 0
            self.model = ''
            self.texture = ''
            self.pedType = ''
            self.stat = ''
            self.anim = ''
            self.mask = ''
            self.animFile = ''
            self.radio1 = 0
            self.radio2 = 0

    class Car:
        def __init__(self):
            self.id = 0
            self.model = ''
            self.texture = ''
            self.type = ''
            self.handling = ''
            self.game = ''
            self.anim = ''
            self.class_ = ''
            self.frq = 0
            self.lvl = 0
            self.comprules = ''
            self.wheelId = None
            self.wheelScale = None
            self.lodId = None

    class Fx:
        def __init__(self):
            self.id = 0
            self.x = 0.0
            self.y = 0.0
            self.z = 0.0
            self.n4 = 0
            self.n5 = 0
            self.n6 = 0
            self.n7 = 0
            self.kind = 0
            self.text = []
            self.values = []

    def __init__(self):
        self.sections = []
        self.objs = []
        self.tobjs = []
        self.weaps = []
        self.hiers = []
        self.peds = []
        self.cars = []
        self.fxs = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Ide: truncated')
        return Binary_Ide.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Ide':
        ide = Binary_Ide()
        ide.sections = Binary_Ide.sectionsOf(data, 'Binary_Ide: truncated')
        for section in ide.sections:
            name = section.name.lower()
            if name == 'objs':
                for row in section.rows:
                    obj = Binary_Ide.tryObj(row)
                    if obj is not None: ide.objs.append(obj)
            elif name == 'tobj':
                for row in section.rows:
                    tobj = Binary_Ide.tryTobj(row)
                    if tobj is not None: ide.tobjs.append(tobj)
            elif name == 'weap':
                for row in section.rows:
                    weap = Binary_Ide.tryWeap(row)
                    if weap is not None: ide.weaps.append(weap)
            elif name == 'hier':
                for row in section.rows:
                    hier = Binary_Ide.tryHier(row)
                    if hier is not None: ide.hiers.append(hier)
            elif name == 'peds':
                got = []
                ok = True
                for row in section.rows:
                    ped = Binary_Ide.tryPed(row)
                    if ped is None:
                        ok = False
                        break
                    got.append(ped)
                if ok: ide.peds.extend(got)
            elif name == 'cars':
                if not Binary_Ide.carsComment(section.comments): continue
                for row in section.rows:
                    car = Binary_Ide.tryCar(row)
                    if car is not None: ide.cars.append(car)
            elif name == '2dfx':
                got = []
                ok = True
                for row in section.rows:
                    fx = Binary_Ide.tryFx(row)
                    if fx is None:
                        ok = False
                        break
                    got.append(fx)
                if ok: ide.fxs.extend(got)
        return ide

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Objs: {len(self.objs)}'), MetaInfo(f'Tobjs: {len(self.tobjs)}'), MetaInfo(f'Weaps: {len(self.weaps)}'), MetaInfo(f'Hiers: {len(self.hiers)}'), MetaInfo(f'Peds: {len(self.peds)}'), MetaInfo(f'Cars: {len(self.cars)}'), MetaInfo(f'Fxs: {len(self.fxs)}')]
        items.extend(MetaInfo(f'{section.name}: {len(section.rows)}') for section in self.sections)
        return [MetaInfo('Definitions', items=items)]

    @staticmethod
    def sectionsOf(data: bytes, error: str):
        if data is None: raise Exception(error)
        text = data.decode('latin1')
        sections = []
        cur = None
        rows = []
        comments = []
        for raw in text.split('\n'):
            line = raw.strip()
            if len(line) == 0: continue
            if line[0] == '#':
                if cur is not None: comments.append(line)
                continue
            if cur is None:
                cur = Binary_Ide.Section()
                cur.name = line
                rows = []
                comments = []
            elif line.lower() == 'end':
                cur.rows = rows
                cur.comments = comments
                sections.append(cur)
                cur = None
                comments = []
            else:
                rows.append([part.strip() for part in line.split(',')])
        if cur is not None: raise Exception(error)
        return sections

    # objs is id, model, texture, the count of draw distances, those distances, and flags. tobj adds time on and time off.

    @staticmethod
    def tryObj(row):
        body = Binary_Ide.tryBody(row, 1)
        if body is None: return None
        obj = Binary_Ide.Obj()
        obj.id, obj.model, obj.texture, obj.drawDistances, obj.flags = body[0], body[1], body[2], body[3], body[4]
        return obj

    @staticmethod
    def tryTobj(row):
        body = Binary_Ide.tryBody(row, 3)
        if body is None: return None
        tobj = Binary_Ide.Tobj()
        tobj.id, tobj.model, tobj.texture, tobj.drawDistances, tobj.flags = body[0], body[1], body[2], body[3], body[4]
        tobj.timeOn, tobj.timeOff = body[5][1], body[5][2]
        return tobj

    # weap is id, model, texture, an animation name, a count, one draw distance, and flags.

    @staticmethod
    def tryWeap(row):
        if len(row) != 7: return None
        try:
            weap = Binary_Ide.Weap()
            weap.id = int(row[0], 10)
            weap.model = row[1]
            weap.texture = row[2]
            weap.anim = row[3]
            weap.count = int(row[4], 10)
            weap.drawDistance = int(row[5], 10)
            weap.flags = int(row[6], 10)
            return weap
        except ValueError:
            return None

    # hier is id, model, and texture.

    @staticmethod
    def tryHier(row):
        if len(row) != 3: return None
        try:
            hier = Binary_Ide.Hier()
            hier.id = int(row[0], 10)
            hier.model = row[1]
            hier.texture = row[2]
            return hier
        except ValueError:
            return None

    @staticmethod
    def tryBody(row, tail):
        if tail < 1 or len(row) < 5 + tail: return None
        try:
            count = int(row[3], 10)
            if count < 1 or len(row) != 4 + count + tail: return None
            distances = [float(row[4 + i]) for i in range(count)]
            rest = [int(row[4 + count + i], 10) for i in range(tail)]
            return int(row[0], 10), row[1], row[2], distances, rest[0], rest
        except (ValueError, IndexError):
            return None

    # peds is ten columns. Column 7 stays text. One row that is not those ten columns leaves the section raw.

    @staticmethod
    def tryPed(row):
        if len(row) != 10: return None
        try:
            ped = Binary_Ide.Ped()
            ped.id = int(row[0], 10)
            ped.model = row[1]
            ped.texture = row[2]
            ped.pedType = row[3]
            ped.stat = row[4]
            ped.anim = row[5]
            ped.mask = row[6]
            ped.animFile = row[7]
            ped.radio1 = int(row[8], 10)
            ped.radio2 = int(row[9], 10)
            return ped
        except ValueError:
            return None

    # cars is the eleven names in the cars comment. Type car and bike add wheel id and wheel scale. Type plane adds a lod model id. Without that comment the section stays raw.

    @staticmethod
    def carsComment(comments):
        wheels = False
        plane = False
        for line in comments:
            if 'wheelmodelId' in line and 'wheel scale' in line: wheels = True
            if 'one extra field' in line and 'low level of detail' in line: plane = True
        return wheels and plane

    @staticmethod
    def tryCar(row):
        if len(row) < 11: return None
        try:
            car = Binary_Ide.Car()
            car.id = int(row[0], 10)
            car.model = row[1]
            car.texture = row[2]
            car.type = row[3]
            car.handling = row[4]
            car.game = row[5]
            car.anim = row[6]
            car.class_ = row[7]
            car.frq = int(row[8], 10)
            car.lvl = int(row[9], 10)
            car.comprules = row[10]
            kind = row[3].lower()
            if kind == 'car' or kind == 'bike':
                if len(row) != 13: return None
                car.wheelId = int(row[11], 10)
                car.wheelScale = float(row[12])
            elif kind == 'plane':
                if len(row) != 12: return None
                car.lodId = int(row[11], 10)
            elif len(row) != 11: return None
            return car
        except ValueError:
            return None

    # 2dfx kind is the ninth column. Kind 0 has 20 columns, 1 has 14, 3 has 16, and 4 has 10. One row that breaks that leaves the section raw.

    @staticmethod
    def fxWidth(kind):
        if kind == 0: return 20
        if kind == 1: return 14
        if kind == 3: return 16
        if kind == 4: return 10
        return -1

    @staticmethod
    def tryFx(row):
        if len(row) < 9: return None
        try:
            kind = int(row[8], 10)
            if len(row) != Binary_Ide.fxWidth(kind): return None
            fx = Binary_Ide.Fx()
            fx.id = int(row[0], 10)
            fx.x = float(row[1])
            fx.y = float(row[2])
            fx.z = float(row[3])
            fx.n4 = int(row[4], 10)
            fx.n5 = int(row[5], 10)
            fx.n6 = int(row[6], 10)
            fx.n7 = int(row[7], 10)
            fx.kind = kind
            text = []
            values = []
            for i in range(9, len(row)):
                cell = row[i]
                if len(cell) == 0:
                    if i != len(row) - 1: return None
                    continue
                if len(cell) >= 2 and cell[0] == '"' and cell[-1] == '"':
                    text.append(cell[1:-1])
                    continue
                values.append(float(cell))
            fx.text = text
            fx.values = values
            return fx
        except ValueError:
            return None

#endregion

#region Binary_Ipl

class Binary_Ipl(IHaveMetaInfo):
    class Inst:
        def __init__(self):
            self.id = 0
            self.interior = 0
            self.model = ''
            self.position = (0.0, 0.0, 0.0)
            self.scale = (1.0, 1.0, 1.0)
            self.rotation = (0.0, 0.0, 0.0, 1.0)

    class Cull:
        def __init__(self):
            self.center = (0.0, 0.0, 0.0)
            self.min = (0.0, 0.0, 0.0)
            self.max = (0.0, 0.0, 0.0)
            self.flags = 0

    class Occl:
        def __init__(self):
            self.position = (0.0, 0.0, 0.0)
            self.size = (0.0, 0.0, 0.0)
            self.rotation = 0.0

    class PathGroup:
        def __init__(self):
            self.a = 0
            self.b = 0
            self.points = []

    class PathPoint:
        def __init__(self):
            self.n0 = 0
            self.n1 = 0
            self.n2 = 0
            self.n3 = 0.0
            self.n4 = 0.0
            self.n5 = 0.0
            self.n6 = 0.0
            self.n7 = 0
            self.n8 = 0
            self.n9 = 0
            self.n10 = 0
            self.n11 = 0.0

    def __init__(self):
        self.sections = []
        self.instances = []
        self.culls = []
        self.occls = []
        self.paths = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Ipl: truncated')
        return Binary_Ipl.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Ipl':
        ipl = Binary_Ipl()
        ipl.sections = Binary_Ide.sectionsOf(data, 'Binary_Ipl: truncated')
        for section in ipl.sections:
            name = section.name.lower()
            if name == 'inst':
                for row in section.rows:
                    inst = Binary_Ipl.tryInst(row)
                    if inst is not None: ipl.instances.append(inst)
            elif name == 'cull':
                for row in section.rows:
                    cull = Binary_Ipl.tryCull(row)
                    if cull is not None: ipl.culls.append(cull)
            elif name == 'occl':
                for row in section.rows:
                    occl = Binary_Ipl.tryOccl(row)
                    if occl is not None: ipl.occls.append(occl)
            elif name == 'path':
                groups = Binary_Ipl.tryPaths(section.rows)
                if groups is not None: ipl.paths.extend(groups)
        return ipl

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Instances: {len(self.instances)}'), MetaInfo(f'Culls: {len(self.culls)}'), MetaInfo(f'Occls: {len(self.occls)}'), MetaInfo(f'Paths: {len(self.paths)}')]
        items.extend(MetaInfo(f'{section.name}: {len(section.rows)}') for section in self.sections)
        name = os.path.basename(file.path) if file is not None and file.path else 'ipl'
        return [
            MetaInfo(None, MetaContent(type='Level', name=name, value=self)),
            MetaInfo('Level', items=items),
        ]

    @staticmethod
    def tryInst(row):
        if len(row) < 13: return None
        try:
            inst = Binary_Ipl.Inst()
            inst.id = int(row[0], 10)
            inst.model = row[1]
            inst.interior = int(row[2], 10)
            inst.position = (float(row[3]), float(row[4]), float(row[5]))
            inst.scale = (float(row[6]), float(row[7]), float(row[8]))
            inst.rotation = (float(row[9]), float(row[10]), float(row[11]), float(row[12]))
            return inst
        except ValueError:
            return None

    # cull is a center, a lower corner, an upper corner, flags, and one trailing integer.

    @staticmethod
    def tryCull(row):
        if len(row) != 11: return None
        try:
            int(row[10], 10)
            cull = Binary_Ipl.Cull()
            cull.center = (float(row[0]), float(row[1]), float(row[2]))
            cull.min = (float(row[3]), float(row[4]), float(row[5]))
            cull.max = (float(row[6]), float(row[7]), float(row[8]))
            cull.flags = int(row[9], 10)
            return cull
        except ValueError:
            return None

    # occl is a position, three positive sizes, and a rotation.

    @staticmethod
    def tryOccl(row):
        if len(row) != 7: return None
        try:
            occl = Binary_Ipl.Occl()
            occl.position = (float(row[0]), float(row[1]), float(row[2]))
            occl.size = (float(row[3]), float(row[4]), float(row[5]))
            occl.rotation = float(row[6])
            return occl
        except ValueError:
            return None

    # path is one two-column header and the twelve point rows after it. A two-column row in those twelve leaves the section raw.

    @staticmethod
    def tryPaths(rows):
        if len(rows) % 13 != 0: return None
        groups = []
        for i in range(0, len(rows), 13):
            head = rows[i]
            if len(head) != 2: return None
            try:
                a = int(head[0], 10)
                b = int(head[1], 10)
            except ValueError:
                return None
            points = []
            for row in rows[i + 1:i + 13]:
                point = Binary_Ipl.tryPoint(row)
                if point is None: return None
                points.append(point)
            group = Binary_Ipl.PathGroup()
            group.a = a
            group.b = b
            group.points = points
            groups.append(group)
        return groups

    @staticmethod
    def tryPoint(row):
        if len(row) != 12: return None
        try:
            point = Binary_Ipl.PathPoint()
            point.n0 = int(row[0], 10)
            point.n1 = int(row[1], 10)
            point.n2 = int(row[2], 10)
            point.n3 = float(row[3])
            point.n4 = float(row[4])
            point.n5 = float(row[5])
            point.n6 = float(row[6])
            point.n7 = int(row[7], 10)
            point.n8 = int(row[8], 10)
            point.n9 = int(row[9], 10)
            point.n10 = int(row[10], 10)
            point.n11 = float(row[11])
            return point
        except ValueError:
            return None

#endregion

#region Binary_Scm

class Binary_Scm(IHaveMetaInfo):
    def __init__(self):
        self.game = 0
        self.globals = 0
        self.models = []
        self.main = 0
        self.largest = 0
        self.exclusive = 0
        self.offsets = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Scm: truncated')
        return Binary_Scm.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Scm':
        if data is None or len(data) < 8 or data[0] != 0x02 or data[1] != 0x00 or data[2] != 0x01: raise Exception('Binary_Scm: bad magic')
        target1 = Binary_Scm.u32(data, 3)
        if target1 < 8 or target1 > len(data): raise Exception('Binary_Scm: truncated')
        if not Binary_Scm.isGoto(data, target1):
            raise Exception('Binary_Scm: truncated' if target1 + 7 > len(data) else 'Binary_Scm: bad magic')
        if target1 > len(data) - 12: raise Exception('Binary_Scm: truncated')
        target2 = Binary_Scm.u32(data, target1 + 3)
        if data[target1 + 7] != 0: raise Exception('Binary_Scm: version')
        modelCount = Binary_Scm.u32(data, target1 + 8)
        namesAt = target1 + 12
        namesEnd = namesAt + modelCount * 24
        if namesEnd > len(data): raise Exception('Binary_Scm: truncated')
        if namesEnd != target2: raise Exception('Binary_Scm: version')
        scm = Binary_Scm()
        scm.game = data[7]
        scm.globals = target1 - 8
        scm.models = [Binary_Scm.name24(data, namesAt + i * 24) for i in range(modelCount)]
        if not Binary_Scm.isGoto(data, target2):
            raise Exception('Binary_Scm: truncated' if target2 + 7 > len(data) else 'Binary_Scm: bad magic')
        if target2 > len(data) - 20: raise Exception('Binary_Scm: truncated')
        target3 = Binary_Scm.u32(data, target2 + 3)
        if data[target2 + 7] != 0: raise Exception('Binary_Scm: version')
        main = Binary_Scm.u32(data, target2 + 8)
        largest = Binary_Scm.u32(data, target2 + 12)
        missionCount = Binary_Scm.u16(data, target2 + 16)
        exclusive = Binary_Scm.u16(data, target2 + 18)
        tableEnd = target2 + 20 + missionCount * 4
        if tableEnd > len(data): raise Exception('Binary_Scm: truncated')
        if tableEnd != target3: raise Exception('Binary_Scm: version')
        if target3 + main > len(data): raise Exception('Binary_Scm: truncated')
        offsets = []
        for i in range(missionCount):
            off = Binary_Scm.u32(data, target2 + 20 + i * 4)
            if off >= len(data): raise Exception('Binary_Scm: truncated')
            offsets.append(off)
        scm.main = main
        scm.largest = largest
        scm.exclusive = exclusive
        scm.offsets = offsets
        return scm

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [
            MetaInfo(f'Game: {Binary_Scm.gameText(self.game)}'),
            MetaInfo(f'Globals: {self.globals}'),
            MetaInfo(f'Models: {len(self.models)}'),
        ]
        for name in self.models:
            if len(name) != 0:
                items.append(MetaInfo(f'Model: {name}'))
                break
        items.append(MetaInfo(f'Missions: {len(self.offsets)}'))
        items.append(MetaInfo(f'Exclusive: {self.exclusive}'))
        items.append(MetaInfo(f'Main: {self.main}'))
        items.append(MetaInfo(f'Largest: {self.largest}'))
        return [MetaInfo('Script', items=items)]

    @staticmethod
    def isGoto(data: bytes, at: int) -> bool:
        return at >= 0 and at + 7 <= len(data) and data[at] == 0x02 and data[at + 1] == 0x00 and data[at + 2] == 0x01

    @staticmethod
    def name24(data: bytes, at: int) -> str:
        raw = data[at:at + 24]
        return raw.split(b'\x00', 1)[0].decode('latin1')

    @staticmethod
    def gameText(b: int) -> str:
        return chr(b) if 32 <= b < 127 else str(b)

    @staticmethod
    def u32(data: bytes, at: int) -> int:
        if at < 0 or at > len(data) - 4: raise Exception('Binary_Scm: truncated')
        return int.from_bytes(data[at:at + 4], 'little')

    @staticmethod
    def u16(data: bytes, at: int) -> int:
        if at < 0 or at > len(data) - 2: raise Exception('Binary_Scm: truncated')
        return int.from_bytes(data[at:at + 2], 'little')

#endregion

# handling.cfg is space-separated text. A line whose first character is ; is a comment. ;the end stops the file.

#region Binary_Handling

class Binary_Handling(IHaveMetaInfo):
    class Vehicle:
        def __init__(self):
            self.id = ''
            self.mass = 0.0
            self.dimensions = (0.0, 0.0, 0.0)
            self.centreOfMass = (0.0, 0.0, 0.0)
            self.percentSubmerged = 0
            self.tractionMultiplier = 0.0
            self.tractionLoss = 0.0
            self.tractionBias = 0.0
            self.gears = 0
            self.maxVelocity = 0.0
            self.engineAcceleration = 0.0
            self.drive = ''
            self.engine = ''
            self.brakeDeceleration = 0.0
            self.brakeBias = 0.0
            self.abs = 0
            self.steeringLock = 0.0
            self.suspensionForce = 0.0
            self.suspensionDamping = 0.0
            self.seatOffset = 0.0
            self.collisionDamage = 0.0
            self.monetary = 0
            self.suspensionUpper = 0.0
            self.suspensionLower = 0.0
            self.suspensionBias = 0.0
            self.antiDive = 0.0
            self.flags = 0
            self.frontLights = 0
            self.rearLights = 0

    class Boat:
        def __init__(self):
            self.id = ''
            self.thrustY = 0.0
            self.thrustZ = 0.0
            self.thrustAppZ = 0.0
            self.aqPlaneForce = 0.0
            self.aqPlaneLimit = 0.0
            self.aqPlaneOffset = 0.0
            self.waveAudioMult = 0.0
            self.moveRes = (0.0, 0.0, 0.0)
            self.turnRes = (0.0, 0.0, 0.0)
            self.lookLRBehindCamHeight = 0.0

    class Bike:
        def __init__(self):
            self.id = ''
            self.leanFwdCOM = 0.0
            self.leanFwdForce = 0.0
            self.leanBakCOM = 0.0
            self.leanBackForce = 0.0
            self.maxLean = 0.0
            self.fullAnimLean = 0.0
            self.desLean = 0.0
            self.speedSteer = 0.0
            self.slipSteer = 0.0
            self.noPlayerCOMz = 0.0
            self.wheelieAng = 0.0
            self.stoppieAng = 0.0
            self.wheelieSteer = 0.0
            self.wheelieStabMult = 0.0
            self.stoppieStabMult = 0.0

    class Flying:
        def __init__(self):
            self.id = ''
            self.thrust = 0.0
            self.thrustFallOff = 0.0
            self.yaw = 0.0
            self.yawStab = 0.0
            self.sideSlip = 0.0
            self.roll = 0.0
            self.rollStab = 0.0
            self.pitch = 0.0
            self.pitchStab = 0.0
            self.formLift = 0.0
            self.attackLift = 0.0
            self.moveRes = 0.0
            self.turnRes = (0.0, 0.0, 0.0)
            self.speedRes = (0.0, 0.0, 0.0)

    def __init__(self):
        self.vehicles = []
        self.boats = []
        self.bikes = []
        self.aircraft = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Handling: truncated')
        return Binary_Handling.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Handling':
        if data is None: raise Exception('Binary_Handling: truncated')
        handling = Binary_Handling()
        ended = False
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            if line == ';the end':
                ended = True
                break
            if len(line) == 0 or line[0] == ';': continue
            parts = line.split()
            if len(parts) == 0: continue
            mark = parts[0]
            if mark == '%' or mark == '!' or mark == '$':
                if mark == '%' and len(parts) == 16: handling.boats.append(Binary_Handling.boatOf(parts))
                elif mark == '!' and len(parts) == 17: handling.bikes.append(Binary_Handling.bikeOf(parts))
                elif mark == '$' and len(parts) == 20: handling.aircraft.append(Binary_Handling.aircraftOf(parts))
                else: raise Exception('Binary_Handling: line')
            elif len(parts) == 33: handling.vehicles.append(Binary_Handling.vehicleOf(parts))
            else: raise Exception('Binary_Handling: line')
        if not ended: raise Exception('Binary_Handling: truncated')
        return handling

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [
            MetaInfo(f'Vehicles: {len(self.vehicles)}'),
            MetaInfo(f'Boats: {len(self.boats)}'),
            MetaInfo(f'Bikes: {len(self.bikes)}'),
            MetaInfo(f'Aircraft: {len(self.aircraft)}'),
        ]
        if len(self.vehicles) != 0:
            items.append(MetaInfo(f'Vehicle: {self.vehicles[0].id}'))
            items.append(MetaInfo(f'Mass: {format(self.vehicles[0].mass, "g")}'))
        return [MetaInfo('Handling', items=items)]

    @staticmethod
    def vehicleOf(p):
        v = Binary_Handling.Vehicle()
        v.id = p[0]
        v.mass = Binary_Handling.num(p[1])
        v.dimensions = (Binary_Handling.num(p[2]), Binary_Handling.num(p[3]), Binary_Handling.num(p[4]))
        v.centreOfMass = (Binary_Handling.num(p[5]), Binary_Handling.num(p[6]), Binary_Handling.num(p[7]))
        v.percentSubmerged = Binary_Handling.whole(p[8])
        v.tractionMultiplier = Binary_Handling.num(p[9])
        v.tractionLoss = Binary_Handling.num(p[10])
        v.tractionBias = Binary_Handling.num(p[11])
        v.gears = Binary_Handling.whole(p[12])
        v.maxVelocity = Binary_Handling.num(p[13])
        v.engineAcceleration = Binary_Handling.num(p[14])
        v.drive = p[15]
        v.engine = p[16]
        v.brakeDeceleration = Binary_Handling.num(p[17])
        v.brakeBias = Binary_Handling.num(p[18])
        v.abs = Binary_Handling.whole(p[19])
        v.steeringLock = Binary_Handling.num(p[20])
        v.suspensionForce = Binary_Handling.num(p[21])
        v.suspensionDamping = Binary_Handling.num(p[22])
        v.seatOffset = Binary_Handling.num(p[23])
        v.collisionDamage = Binary_Handling.num(p[24])
        v.monetary = Binary_Handling.whole(p[25])
        v.suspensionUpper = Binary_Handling.num(p[26])
        v.suspensionLower = Binary_Handling.num(p[27])
        v.suspensionBias = Binary_Handling.num(p[28])
        v.antiDive = Binary_Handling.num(p[29])
        v.flags = Binary_Handling.hex(p[30])
        v.frontLights = Binary_Handling.whole(p[31])
        v.rearLights = Binary_Handling.whole(p[32])
        return v

    @staticmethod
    def boatOf(p):
        b = Binary_Handling.Boat()
        b.id = p[1]
        b.thrustY = Binary_Handling.num(p[2])
        b.thrustZ = Binary_Handling.num(p[3])
        b.thrustAppZ = Binary_Handling.num(p[4])
        b.aqPlaneForce = Binary_Handling.num(p[5])
        b.aqPlaneLimit = Binary_Handling.num(p[6])
        b.aqPlaneOffset = Binary_Handling.num(p[7])
        b.waveAudioMult = Binary_Handling.num(p[8])
        b.moveRes = (Binary_Handling.num(p[9]), Binary_Handling.num(p[10]), Binary_Handling.num(p[11]))
        b.turnRes = (Binary_Handling.num(p[12]), Binary_Handling.num(p[13]), Binary_Handling.num(p[14]))
        b.lookLRBehindCamHeight = Binary_Handling.num(p[15])
        return b

    @staticmethod
    def bikeOf(p):
        b = Binary_Handling.Bike()
        b.id = p[1]
        b.leanFwdCOM = Binary_Handling.num(p[2])
        b.leanFwdForce = Binary_Handling.num(p[3])
        b.leanBakCOM = Binary_Handling.num(p[4])
        b.leanBackForce = Binary_Handling.num(p[5])
        b.maxLean = Binary_Handling.num(p[6])
        b.fullAnimLean = Binary_Handling.num(p[7])
        b.desLean = Binary_Handling.num(p[8])
        b.speedSteer = Binary_Handling.num(p[9])
        b.slipSteer = Binary_Handling.num(p[10])
        b.noPlayerCOMz = Binary_Handling.num(p[11])
        b.wheelieAng = Binary_Handling.num(p[12])
        b.stoppieAng = Binary_Handling.num(p[13])
        b.wheelieSteer = Binary_Handling.num(p[14])
        b.wheelieStabMult = Binary_Handling.num(p[15])
        b.stoppieStabMult = Binary_Handling.num(p[16])
        return b

    @staticmethod
    def aircraftOf(p):
        a = Binary_Handling.Flying()
        a.id = p[1]
        a.thrust = Binary_Handling.num(p[2])
        a.thrustFallOff = Binary_Handling.num(p[3])
        a.yaw = Binary_Handling.num(p[4])
        a.yawStab = Binary_Handling.num(p[5])
        a.sideSlip = Binary_Handling.num(p[6])
        a.roll = Binary_Handling.num(p[7])
        a.rollStab = Binary_Handling.num(p[8])
        a.pitch = Binary_Handling.num(p[9])
        a.pitchStab = Binary_Handling.num(p[10])
        a.formLift = Binary_Handling.num(p[11])
        a.attackLift = Binary_Handling.num(p[12])
        a.moveRes = Binary_Handling.num(p[13])
        a.turnRes = (Binary_Handling.num(p[14]), Binary_Handling.num(p[15]), Binary_Handling.num(p[16]))
        a.speedRes = (Binary_Handling.num(p[17]), Binary_Handling.num(p[18]), Binary_Handling.num(p[19]))
        return a

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_Handling: line')

    @staticmethod
    def whole(s: str) -> int:
        try: return int(s, 10)
        except ValueError: raise Exception('Binary_Handling: line')

    @staticmethod
    def hex(s: str) -> int:
        if len(s) == 0 or len(s) > 8 or any(c not in '0123456789ABCDEFabcdef' for c in s): raise Exception('Binary_Handling: line')
        v = int(s, 16)
        if v > 0x7FFFFFFF: raise Exception('Binary_Handling: line')
        return v

#endregion

# water.dat is comma-separated text. A line whose first character is ; is a comment. A line whose first character is * stops the file.

#region Binary_Water

class Binary_Water(IHaveMetaInfo):
    class WaterPlane:
        def __init__(self):
            self.level = 0.0
            self.xLeft = 0.0
            self.yBottom = 0.0
            self.xRight = 0.0
            self.yTop = 0.0

    def __init__(self):
        self.planes = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Water: truncated')
        return Binary_Water.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Water':
        if data is None: raise Exception('Binary_Water: truncated')
        water = Binary_Water()
        ended = False
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            if len(line) == 0 or line[0] == ';': continue
            if line[0] == '*':
                ended = True
                break
            tokens = [part.strip() for part in line.split(',') if part.strip()]
            if len(tokens) == 0: continue
            if len(tokens) != 5: raise Exception('Binary_Water: line')
            plane = Binary_Water.WaterPlane()
            plane.level = Binary_Water.num(tokens[0])
            plane.xLeft = Binary_Water.num(tokens[1])
            plane.yBottom = Binary_Water.num(tokens[2])
            plane.xRight = Binary_Water.num(tokens[3])
            plane.yTop = Binary_Water.num(tokens[4])
            water.planes.append(plane)
        if not ended: raise Exception('Binary_Water: truncated')
        return water

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Rects: {len(self.planes)}')]
        if len(self.planes) != 0: items.append(MetaInfo(f'Level: {format(self.planes[0].level, "g")}'))
        return [MetaInfo('Water', items=items)]

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_Water: line')

#endregion

# weapon.dat is whitespace-separated text. A line whose first character is # is a comment. ENDWEAPONDATA stops the file.
# A row is a name, a fire type, twelve numbers, an animation, nine numbers, a hex flag, and a slot.

#region Binary_Weapon

class Binary_Weapon(IHaveMetaInfo):
    class Weapon:
        def __init__(self):
            self.name = ''
            self.fireType = ''
            self.anim = ''
            self.range = 0.0
            self.speed = 0.0
            self.radius = 0.0
            self.lifeSpan = 0.0
            self.spread = 0.0
            self.firingRate = 0
            self.reload = 0
            self.ammo = 0
            self.damage = 0
            self.fireOffset = (0.0, 0.0, 0.0)
            self.animLoopStart = 0
            self.animLoopEnd = 0
            self.animFire = 0
            self.anim2LoopStart = 0
            self.anim2LoopEnd = 0
            self.anim2Fire = 0
            self.breakout = 0
            self.modelId = 0
            self.model2Id = 0
            self.flags = 0
            self.slot = 0

    def __init__(self):
        self.weapons = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Weapon: truncated')
        return Binary_Weapon.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Weapon':
        if data is None: raise Exception('Binary_Weapon: truncated')
        weapon = Binary_Weapon()
        ended = False
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            if len(line) == 0 or line[0] == '#': continue
            word = line.strip()
            if len(word) == 0: continue
            if word.lower() == 'endweapondata':
                ended = True
                break
            tokens = [part for part in word.replace('\t', ' ').split(' ') if part]
            if len(tokens) != 26: raise Exception('Binary_Weapon: line')
            weapon.weapons.append(Binary_Weapon.weaponOf(tokens))
        if not ended: raise Exception('Binary_Weapon: truncated')
        return weapon

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Weapons: {len(self.weapons)}')]
        if len(self.weapons) != 0:
            items.append(MetaInfo(f'Weapon: {self.weapons[0].name}'))
            items.append(MetaInfo(f'Fire: {self.weapons[0].fireType}'))
            items.append(MetaInfo(f'Slot: {self.weapons[0].slot}'))
        return [MetaInfo('Weapons', items=items)]

    @staticmethod
    def weaponOf(p: list) -> Weapon:
        w = Binary_Weapon.Weapon()
        w.name = p[0]
        w.fireType = p[1]
        w.range = Binary_Weapon.num(p[2])
        w.firingRate = Binary_Weapon.whole(p[3])
        w.reload = Binary_Weapon.whole(p[4])
        w.ammo = Binary_Weapon.whole(p[5])
        w.damage = Binary_Weapon.whole(p[6])
        w.speed = Binary_Weapon.num(p[7])
        w.radius = Binary_Weapon.num(p[8])
        w.lifeSpan = Binary_Weapon.num(p[9])
        w.spread = Binary_Weapon.num(p[10])
        w.fireOffset = (Binary_Weapon.num(p[11]), Binary_Weapon.num(p[12]), Binary_Weapon.num(p[13]))
        w.anim = p[14]
        w.animLoopStart = Binary_Weapon.whole(p[15])
        w.animLoopEnd = Binary_Weapon.whole(p[16])
        w.animFire = Binary_Weapon.whole(p[17])
        w.anim2LoopStart = Binary_Weapon.whole(p[18])
        w.anim2LoopEnd = Binary_Weapon.whole(p[19])
        w.anim2Fire = Binary_Weapon.whole(p[20])
        w.breakout = Binary_Weapon.whole(p[21])
        w.modelId = Binary_Weapon.whole(p[22])
        w.model2Id = Binary_Weapon.whole(p[23])
        w.flags = Binary_Weapon.hex(p[24])
        w.slot = Binary_Weapon.whole(p[25])
        return w

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_Weapon: line')

    @staticmethod
    def whole(s: str) -> int:
        try: return int(s, 10)
        except ValueError: raise Exception('Binary_Weapon: line')

    @staticmethod
    def hex(s: str) -> int:
        try: return int(s, 16)
        except ValueError: raise Exception('Binary_Weapon: line')

#endregion

# A .zon file is one zone section. A row is a name, a type, two corners, and a level. end closes it.

#region Binary_Zone

class Binary_Zone(IHaveMetaInfo):
    class Zone:
        def __init__(self):
            self.name = ''
            self.type = 0
            self.min = (0.0, 0.0, 0.0)
            self.max = (0.0, 0.0, 0.0)
            self.level = 0

    def __init__(self):
        self.zones = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Zone: truncated')
        return Binary_Zone.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Zone':
        if data is None: raise Exception('Binary_Zone: truncated')
        zone = Binary_Zone()
        opened = False
        ended = False
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            if len(line) == 0 or line[0] == '#' or line[0] == ';': continue
            word = line.strip()
            if len(word) == 0: continue
            if not opened:
                if word.lower() == 'zone':
                    opened = True
                    continue
                raise Exception('Binary_Zone: bad magic')
            if word.lower() == 'end':
                ended = True
                break
            parts = [part.strip() for part in word.split(',')]
            if len(parts) != 9 or any(part == '' for part in parts): raise Exception('Binary_Zone: line')
            row = Binary_Zone.Zone()
            row.name = parts[0]
            row.type = Binary_Zone.whole(parts[1])
            row.min = (Binary_Zone.num(parts[2]), Binary_Zone.num(parts[3]), Binary_Zone.num(parts[4]))
            row.max = (Binary_Zone.num(parts[5]), Binary_Zone.num(parts[6]), Binary_Zone.num(parts[7]))
            row.level = Binary_Zone.whole(parts[8])
            zone.zones.append(row)
        if not opened: raise Exception('Binary_Zone: bad magic')
        if not ended: raise Exception('Binary_Zone: truncated')
        return zone

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Zones: {len(self.zones)}')]
        if len(self.zones) != 0:
            items.append(MetaInfo(f'Zone: {self.zones[0].name}'))
            items.append(MetaInfo(f'Type: {self.zones[0].type}'))
        return [MetaInfo('Zones', items=items)]

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_Zone: line')

    @staticmethod
    def whole(s: str) -> int:
        try: return int(s, 10)
        except ValueError: raise Exception('Binary_Zone: line')

#endregion
