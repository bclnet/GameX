from __future__ import annotations
import os
import struct
from io import BytesIO
from openx.core import BinaryReader
from openx.gfx import ITexture, TextureAsBytes, TextureFormat, TexturePixel
from gamex import ArcBinaryT, BinaryArchive, FileSource, IHaveMetaInfo, MetaInfo, MetaContent

# Pandemonium PKG. Pairs are little-endian (offset, size). 0xFFFFFFFF is unused.
# A root entry is a folder when the next offset is 0, and those child offsets are relative to the folder.
# The first root offset is 0x800-aligned and ends the directory. The ASCII tail is not a name table.

#region Binary_Pkg

Unused = 0xFFFFFFFF

# Binary_Pkg
class Binary_Pkg(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        length = r.length
        if length < 16: raise Exception('Binary_Pkg: unknown magic')
        r.seek(0)
        first = r.readUInt32()
        if first < 8 or first > length or (first & 0x7FF) != 0: raise Exception(f'Binary_Pkg: unknown magic {first:08X}')
        r.seek(0)
        dir = r.readBytes(first)
        pairs = self.pairs(dir, length)
        files = []
        index = 0
        k = 0
        while k < len(pairs):
            off, size = pairs[k]
            if off == Unused:
                k += 1
                continue
            if k + 1 < len(pairs) and pairs[k + 1][0] == 0:
                folder = index
                index += 1
                folderOff = off
                k += 1
                while k < len(pairs):
                    co, cs = pairs[k]
                    if co == Unused:
                        k += 1
                        continue
                    if co > size: break
                    child = index
                    index += 1
                    self.add(r, length, files, f'{folder:04d}/{child:04d}', folderOff + co, cs)
                    k += 1
                    if co + cs == size or self.align(co + cs, 4) == size: break
                continue
            file = index
            index += 1
            self.add(r, length, files, f'{file:04d}', off, size)
            k += 1
        source.files = files

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        size = file.fileSize
        if size < 0 or file.offset < 0 or file.offset + size > r.length: raise Exception('Binary_Pkg: no sample')
        r.seek(file.offset)
        buf = r.readBytes(size)
        if len(buf) != size: raise Exception('Binary_Pkg: no sample')
        return BytesIO(buf)

    def pairs(self, dir, length: int) -> list:
        pairs = []
        parentSize = 0
        parent = False
        i = 0
        first = len(dir)
        while i + 8 <= first:
            off = int.from_bytes(dir[i:i + 4], 'little')
            size = int.from_bytes(dir[i + 4:i + 8], 'little')
            if parent:
                if (off == Unused and size == Unused) or (off <= parentSize and off + size <= parentSize):
                    pairs.append((off, size))
                    i += 8
                    if off != Unused and (off + size == parentSize or self.align(off + size, 4) == parentSize): parent = False
                    continue
                parent = False
            if off == Unused and size == Unused:
                pairs.append((off, size))
                i += 8
                continue
            if (off & 0x7FF) != 0 or off > length or size > length or off + size > length: break
            if pairs:
                prev = next((p[0] for p in reversed(pairs) if p[0] not in (0, Unused)), None)
                if prev is not None and off < prev: break
            pairs.append((off, size))
            i += 8
            if i + 8 <= first:
                noff = int.from_bytes(dir[i:i + 4], 'little')
                nsz = int.from_bytes(dir[i + 4:i + 8], 'little')
                if noff == 0 and (nsz != 0 or (i + 16 <= first and int.from_bytes(dir[i + 8:i + 12], 'little') != 0)):
                    parent = True
                    parentSize = size
        return pairs

    def add(self, r: BinaryReader, length: int, files: list, path: str, offset: int, size: int) -> None:
        files.append(FileSource(path=path + self.extOf(r, length, offset, size), offset=offset, fileSize=size))

    def extOf(self, r: BinaryReader, length: int, offset: int, size: int) -> str:
        if size < 2 or offset < 0 or offset + 2 > length: return ''
        n = 12 if size > 12 else size
        r.seek(offset)
        b = r.readBytes(n)
        if len(b) >= 12 and b[0:4] == b'RIFF':
            if b[8:12] == b'WAVE': return '.wav'
            if b[8:12] == b'AVI ': return '.avi'
        if len(b) >= 2 and b[0:2] == b'BM': return '.bmp'
        if len(b) >= 4 and b[0:4] == b'OggS': return '.ogg'
        if len(b) >= 4 and b[0:4] == b'JAM\x00': return '.jam'
        if len(b) >= 4 and b[0:4] == b'SLAG': return '.sag'
        if len(b) >= 3 and b[0:3] == b'TFB': return '.tfb'
        return ''

    @staticmethod
    def align(n: int, a: int) -> int: return (n + a - 1) & ~(a - 1)

#endregion

# Pandemonium 2 SLAG. The fmt chunk says PCM. The payload is IMA ADPCM, low nibble first.
# Stereo is one byte per frame: low nibble left, high nibble right. Mono is two samples per byte.

#region Binary_Sag

_Index = [-1, -1, -1, -1, 2, 4, 6, 8, -1, -1, -1, -1, 2, 4, 6, 8]
_Steps = [
    7, 8, 9, 10, 11, 12, 13, 14, 16, 17,
    19, 21, 23, 25, 28, 31, 34, 37, 41, 45,
    50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
    130, 143, 157, 173, 190, 209, 230, 253, 279, 307,
    337, 371, 408, 449, 494, 544, 598, 658, 724, 796,
    876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066,
    2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358,
    5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899,
    15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767,
]

# Binary_Sag
class Binary_Sag(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Sag(r, f.fileSize)

    def __init__(self, r: BinaryReader, fileSize: int):
        if fileSize < 44: raise Exception('Binary_Sag: unknown magic')
        raw = r.readBytes(fileSize)
        if len(raw) < 44: raise Exception('Binary_Sag: unknown magic')
        magic = int.from_bytes(raw[0:4], 'little')
        if magic != 0x47414C53: raise Exception(f'Binary_Sag: unknown magic {magic:08X}')
        if raw[8:12] != b'WAVE' or raw[12:16] != b'fmt ' or raw[36:40] != b'data': raise Exception('Binary_Sag: unknown magic')
        channels = int.from_bytes(raw[22:24], 'little')
        rate = int.from_bytes(raw[24:28], 'little')
        if channels != 1 and channels != 2: raise Exception('Binary_Sag: unknown magic')
        self.data = self.wav(self.decode(raw, 44, len(raw) - 44, channels), channels, rate)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='AudioPlayer', name=os.path.basename(file.path), value=self.data, tag='.wav')),
    ]

    @staticmethod
    def decode(raw, at: int, count: int, channels: int) -> bytes:
        pcm = bytearray(count * 4)
        o = 0
        if channels == 2:
            predL = idxL = predR = idxR = 0
            for i in range(count):
                b = raw[at + i]
                predL, idxL = Binary_Sag.step(predL, idxL, b & 0xF)
                predR, idxR = Binary_Sag.step(predR, idxR, b >> 4)
                o = Binary_Sag.put(pcm, o, predL)
                o = Binary_Sag.put(pcm, o, predR)
        else:
            pred = idx = 0
            for i in range(count):
                b = raw[at + i]
                pred, idx = Binary_Sag.step(pred, idx, b & 0xF)
                o = Binary_Sag.put(pcm, o, pred)
                pred, idx = Binary_Sag.step(pred, idx, b >> 4)
                o = Binary_Sag.put(pcm, o, pred)
        return bytes(pcm)

    @staticmethod
    def step(pred: int, index: int, nibble: int) -> tuple[int, int]:
        step = _Steps[index]
        diff = step >> 3
        if nibble & 1: diff += step >> 2
        if nibble & 2: diff += step >> 1
        if nibble & 4: diff += step
        pred = pred - diff if nibble & 8 else pred + diff
        if pred > 32767: pred = 32767
        elif pred < -32768: pred = -32768
        index += _Index[nibble]
        if index < 0: index = 0
        elif index > 88: index = 88
        return pred, index

    @staticmethod
    def put(pcm: bytearray, o: int, pred: int) -> int:
        pcm[o] = pred & 0xFF
        pcm[o + 1] = (pred >> 8) & 0xFF
        return o + 2

    @staticmethod
    def wav(pcm: bytes, channels: int, rate: int) -> bytes:
        wav = bytearray(44 + len(pcm))
        wav[0:4] = b'RIFF'
        wav[4:8] = (36 + len(pcm)).to_bytes(4, 'little')
        wav[8:12] = b'WAVE'
        wav[12:16] = b'fmt '
        wav[16:20] = (16).to_bytes(4, 'little')
        wav[20:22] = (1).to_bytes(2, 'little')
        wav[22:24] = channels.to_bytes(2, 'little')
        wav[24:28] = rate.to_bytes(4, 'little')
        wav[28:32] = (rate * channels * 2).to_bytes(4, 'little')
        wav[32:34] = (channels * 2).to_bytes(2, 'little')
        wav[34:36] = (16).to_bytes(2, 'little')
        wav[36:40] = b'data'
        wav[40:44] = len(pcm).to_bytes(4, 'little')
        wav[44:] = pcm
        return bytes(wav)

#endregion

# Pandemonium 2 JAM. The body is not decoded.

#region Binary_Jam

# Binary_Jam
class Binary_Jam(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Jam(r, f.fileSize)

    def __init__(self, r: BinaryReader, fileSize: int):
        if fileSize < 24: raise Exception('Binary_Jam: unknown magic')
        magic = r.readUInt32()
        if magic != 0x004D414A: raise Exception(f'Binary_Jam: unknown magic {magic:08X}')
        self.width = r.readUInt32()
        self.height = r.readUInt32()
        self.a = r.readUInt32()
        self.b = r.readUInt32()
        self.c = r.readUInt32()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo('Binary_Jam', items=[
            MetaInfo(f'Width: {self.width}'),
            MetaInfo(f'Height: {self.height}'),
            MetaInfo(f'A: {self.a}'),
            MetaInfo(f'B: {self.b}'),
            MetaInfo(f'C: {self.c}'),
        ]),
    ]

#endregion

# Pandemonium TFB TILER 1.01. The index chunk is skipped. The picture is 256-wide RGB after the 10 00 marker.

#region Binary_Tfb

# Binary_Tfb
class Binary_Tfb(ITexture, IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Tfb(r, f.fileSize)

    format: tuple = (TextureFormat.RGBA32, TexturePixel.Unknown)
    width: int = 256
    depth: int = 0
    mipMaps: int = 1
    texFlags: int = 0

    def __init__(self, r: BinaryReader, fileSize: int):
        if fileSize < 31: raise Exception('Binary_Tfb: unknown magic')
        raw = r.readBytes(fileSize)
        if len(raw) != fileSize: raise Exception('Binary_Tfb: unknown magic')
        self.height, self.pixels = self.imageAt(raw)

    def create(self, platform: str, func: callable): return func(TextureAsBytes(self.pixels, self.format, None))

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='Texture', name=os.path.basename(file.path), value=self)),
        MetaInfo('Binary_Tfb', items=[
            MetaInfo(f'Width: {self.width}'),
            MetaInfo(f'Height: {self.height}'),
        ]),
    ]

    @staticmethod
    def imageAt(raw: bytes) -> tuple[int, bytes]:
        if len(raw) < 23 or raw[0:14] != b'TFB TILER 1.01': raise Exception('Binary_Tfb: unknown magic')
        chunk = int.from_bytes(raw[19:23], 'little')
        if chunk < 4 or chunk > len(raw): raise Exception('Binary_Tfb: unknown magic')
        found = -1
        limit = len(raw) - chunk - 4
        if limit > 23 + 4096: limit = 23 + 4096
        p = 23
        while p <= limit:
            mark = p + chunk
            if raw[mark] == 0x10 and raw[mark + 1] == 0x00:
                h = int.from_bytes(raw[mark + 2:mark + 4], 'little')
                pix = h * 256 * 3
                if h > 0 and mark + 4 + pix == len(raw):
                    if found >= 0: raise Exception('Binary_Tfb: unknown magic')
                    found = mark
            p += 1
        if found < 0: raise Exception('Binary_Tfb: unknown magic')
        height = int.from_bytes(raw[found + 2:found + 4], 'little')
        n = height * 256 * 3
        pixels = bytearray(height * 256 * 4)
        s = found + 4
        d = 0
        i = 0
        while i < n:
            pixels[d] = raw[s + i]
            pixels[d + 1] = raw[s + i + 1]
            pixels[d + 2] = raw[s + i + 2]
            pixels[d + 3] = 255
            d += 4
            i += 3
        return height, bytes(pixels)

#endregion

# Soul Reaver BIGFILE.DAT. A count, then 16-byte records (hash, size, offset, name[4]).
# An offset inside the directory is not this table.

#region Binary_SrDat

# Binary_SrDat
class Binary_SrDat(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        length = r.length
        if length < 20: raise Exception('Binary_SrDat: unknown magic')
        r.seek(0)
        count = r.readUInt32()
        if count < 1 or count > 100000: raise Exception(f'Binary_SrDat: unknown magic {count:08X}')
        dirEnd = 4 + count * 16
        if dirEnd > length: raise Exception('Binary_SrDat: unknown magic')
        files = []
        for i in range(count):
            hash = r.readUInt32()
            size = r.readUInt32()
            offset = r.readUInt32()
            name = _recordName(r.readBytes(4))
            if offset < dirEnd or offset + size > length: raise Exception('Binary_SrDat: unknown magic')
            label = name if name else f'{hash:08X}'
            files.append(FileSource(path=f'{i:04}.{label}', offset=offset, fileSize=size))
        source.files = files

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        size = file.fileSize
        if size < 0 or file.offset < 0 or file.offset + size > r.length: raise Exception('Binary_SrDat: truncated')
        r.seek(file.offset)
        buf = r.readBytes(size)
        if len(buf) != size: raise Exception('Binary_SrDat: truncated')
        return BytesIO(buf)

def _recordName(b) -> str:
    n = 0
    raw = bytes(b)
    while n < len(raw) and raw[n] != 0:
        if raw[n] < 32 or raw[n] > 126: return ''
        n += 1
    return raw[:n].decode('ascii')

#endregion

# Blood Omen 2 goefile. Magic goefile and version 1. A block size includes its 12-byte header.
# The name is 8 bytes, stopped at the first 0. Blocks tile the file from offset 16.

#region Binary_Goe

# Binary_Goe
class Binary_Goe(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        length = r.length
        if length < 16 or length > 0xFFFFFFFF: raise Exception('Binary_Goe: unknown magic')
        r.seek(0)
        magic = r.readBytes(8)
        if bytes(magic) != b'goefile\x00': raise Exception('Binary_Goe: unknown magic')
        declared = r.readUInt32()
        version = r.readUInt32()
        if declared != length or version != 1: raise Exception('Binary_Goe: unknown magic')
        files = []
        pos = 16
        while pos < length:
            if len(files) >= 1000000: raise Exception('Binary_Goe: unknown magic')
            if pos + 12 > length: raise Exception('Binary_Goe: unknown magic')
            r.seek(pos)
            nameBytes = r.readBytes(8)
            if len(nameBytes) != 8: raise Exception('Binary_Goe: unknown magic')
            block = r.readUInt32()
            if block < 12 or pos + block > length: raise Exception('Binary_Goe: unknown magic')
            name = _goeName(nameBytes)
            path = f'{len(files):04}.{name}' if name else f'{len(files):04}'
            files.append(FileSource(path=path, offset=pos, fileSize=block))
            pos += block
        if pos != length: raise Exception('Binary_Goe: unknown magic')
        source.files = files

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        size = file.fileSize
        if size < 0 or file.offset < 0 or file.offset + size > r.length: raise Exception('Binary_Goe: truncated')
        r.seek(file.offset)
        buf = r.readBytes(size)
        if len(buf) != size: raise Exception('Binary_Goe: truncated')
        return BytesIO(buf)

def _goeName(b) -> str:
    raw = bytes(b)
    n = 0
    while n < len(raw) and raw[n] != 0:
        if raw[n] < 32 or raw[n] > 126: raise Exception('Binary_Goe: unknown magic')
        n += 1
    return raw[:n].decode('ascii')

#endregion

# Blood Omen 2 rkv. Version 1. A language name, then group names, then the file table.
# A payload starts at dataOffset plus sector*2048.
# The next sector is the previous sector plus the 2048-byte span of the previous size.

#region Binary_Rkv

# Binary_Rkv
class Binary_Rkv(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        length = r.length
        if length < 12: raise Exception('Binary_Rkv: unknown magic')
        r.seek(0)
        version = r.readUInt32()
        dataOffset = r.readUInt32()
        langCount = r.readUInt32()
        if version != 1 or dataOffset > length or dataOffset < 12 or langCount < 1 or langCount > 32: raise Exception('Binary_Rkv: unknown magic')
        for _ in range(langCount):
            nlen = _needU32(r, dataOffset)
            if nlen < 1 or nlen > 64: raise Exception('Binary_Rkv: unknown magic')
            _rkvName(_needBytes(r, dataOffset, nlen))
            groupCount = _needU32(r, dataOffset)
            if groupCount < 1 or groupCount > 32: raise Exception('Binary_Rkv: unknown magic')
            for _ in range(groupCount):
                nlen = _needU32(r, dataOffset)
                if nlen < 1 or nlen > 64: raise Exception('Binary_Rkv: unknown magic')
                _rkvName(_needBytes(r, dataOffset, nlen))
        fileCount = _needU32(r, dataOffset)
        _needU32(r, dataOffset)
        if fileCount < 1 or fileCount > 1000000: raise Exception('Binary_Rkv: unknown magic')
        files = []
        seen = set()
        prevSector = prevSize = 0
        havePrev = False
        for _ in range(fileCount):
            nlen = _needU32(r, dataOffset)
            if nlen < 1 or nlen > 1024: raise Exception('Binary_Rkv: unknown magic')
            name = _rkvName(_needBytes(r, dataOffset, nlen))
            flags = _needU32(r, dataOffset)
            sector = _needU32(r, dataOffset)
            size = _needU32(r, dataOffset)
            tail = _needU32(r, dataOffset)
            if flags != 1 or size < 1 or tail != 0: raise Exception('Binary_Rkv: unknown magic')
            if havePrev:
                expect = prevSector + (prevSize + 2047) // 2048
                if sector != expect: raise Exception('Binary_Rkv: unknown magic')
            offset = dataOffset + sector * 2048
            if offset > length or size > length - offset: raise Exception('Binary_Rkv: unknown magic')
            path = name if name else str(sector)
            if path in seen:
                path = f'{path}~{sector}'
                if path in seen: raise Exception('Binary_Rkv: unknown magic')
            seen.add(path)
            files.append(FileSource(path=path, offset=offset, fileSize=size))
            prevSector = sector
            prevSize = size
            havePrev = True
        if r.tell() > dataOffset: raise Exception('Binary_Rkv: unknown magic')
        source.files = files

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        size = file.fileSize
        if size < 0 or file.offset < 0 or file.offset + size > r.length: raise Exception('Binary_Rkv: truncated')
        r.seek(file.offset)
        buf = r.readBytes(size)
        if len(buf) != size: raise Exception('Binary_Rkv: truncated')
        return BytesIO(buf)

def _needU32(r: BinaryReader, dataOffset: int) -> int:
    if r.tell() + 4 > dataOffset: raise Exception('Binary_Rkv: unknown magic')
    return r.readUInt32()

def _needBytes(r: BinaryReader, dataOffset: int, n: int):
    if n < 0 or r.tell() + n > dataOffset: raise Exception('Binary_Rkv: unknown magic')
    b = r.readBytes(n)
    if len(b) != n: raise Exception('Binary_Rkv: unknown magic')
    return b

def _rkvName(b) -> str:
    raw = bytes(b)
    for c in raw:
        if c < 32 or c > 126: raise Exception('Binary_Rkv: unknown magic')
    return raw.decode('ascii')

#endregion

# Blood Omen 2 !WAR. A 128-byte header, version 3, then width*height tightly packed
# 32-bit pixels. The masks are R, G, B, A. LoK:BO2 .raw only.

#region Binary_War

# Binary_War
class Binary_War(ITexture, IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_War(r, f.fileSize)

    format: tuple = (TextureFormat.RGBA32, TexturePixel.Unknown)
    depth: int = 0
    mipMaps: int = 1
    texFlags: int = 0
    _zeroAt = (68, 72, 84, 88, 92, 96, 100, 104, 108, 120, 124)

    def __init__(self, r: BinaryReader, fileSize: int):
        if fileSize < 128: raise Exception('Binary_War: unknown magic')
        raw = r.readBytes(fileSize)
        if len(raw) != fileSize or raw[0:4] != b'!WAR': raise Exception('Binary_War: unknown magic')
        header = self._u(raw, 4)
        pixels = self._u(raw, 8)
        version = self._u(raw, 12)
        flags = self._u(raw, 16)
        width = self._u(raw, 20)
        height = self._u(raw, 24)
        stride = self._u(raw, 28)
        bpp = self._u(raw, 32)
        count = width * height * 4
        if header != 128 or version != 3 or flags != 0x20000 or bpp != 32 or self._u(raw, 36) != 8 or self._u(raw, 40) != 8 or self._u(raw, 44) != 8 or self._u(raw, 48) != 8 or self._u(raw, 52) != 0xFF000000 or self._u(raw, 56) != 0xFF or self._u(raw, 60) != 0xFF00 or self._u(raw, 64) != 0xFF0000 or self._u(raw, 112) != 1 or self._u(raw, 116) != 1 or width < 1 or height < 1 or stride != width * 4 or pixels != count or fileSize != 128 + count: raise Exception('Binary_War: unknown magic')
        for at in self._zeroAt:
            if self._u(raw, at) != 0: raise Exception('Binary_War: unknown magic')
        self.width = width
        self.height = height
        self.pixels = raw[128:]

    def create(self, platform: str, func: callable): return func(TextureAsBytes(self.pixels, self.format, None))

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='Texture', name=os.path.basename(file.path), value=self)),
        MetaInfo('Binary_War', items=[
            MetaInfo(f'Width: {self.width}'),
            MetaInfo(f'Height: {self.height}'),
        ]),
    ]

    @staticmethod
    def _u(raw: bytes, at: int) -> int: return int.from_bytes(raw[at:at + 4], 'little')

#endregion

# Blood Omen 2 san. Version 1. A slice count, a track count, and a stride.
# (tracks - 1) 16-byte records follow the 32-byte header. Each record offset
# is inside that stride. The rest of the file is slices of the stride, and those bytes are not decoded.

#region Binary_San

# Binary_San
class Binary_San(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_San(r, f.fileSize)

    def __init__(self, r: BinaryReader, fileSize: int):
        if fileSize < 32: raise Exception('Binary_San: unknown magic')
        version = r.readUInt32()
        frames = r.readUInt32()
        tracks = r.readUInt32()
        stride = r.readUInt32()
        if version != 1 or frames < 1 or frames > 1000000 or tracks < 1 or tracks > 1000000 or stride < 1 or stride > 1000000 or r.readUInt32() != 0 or r.readUInt32() != 0 or r.readUInt32() != 0: raise Exception('Binary_San: unknown magic')
        r.readUInt32()
        recs = tracks - 1
        body = 32 + recs * 16 + frames * stride
        if body != fileSize: raise Exception('Binary_San: unknown magic')
        raw = r.readBytes(recs * 16)
        if len(raw) != recs * 16: raise Exception('Binary_San: unknown magic')
        prev = -1
        i = 0
        while i < recs:
            at = i * 16
            offset = int.from_bytes(raw[at:at + 4], 'little')
            flag = int.from_bytes(raw[at + 4:at + 8], 'little')
            zero = int.from_bytes(raw[at + 8:at + 12], 'little')
            if offset >= stride or offset <= prev or (flag != 0 and flag != 0x800000) or zero != 0: raise Exception('Binary_San: unknown magic')
            prev = offset
            i += 1
        self.frames = frames
        self.tracks = tracks
        self.stride = stride

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo('Binary_San', items=[
            MetaInfo(f'Frames: {self.frames}'),
            MetaInfo(f'Tracks: {self.tracks}'),
            MetaInfo(f'Stride: {self.stride}'),
        ]),
    ]

#endregion

# Soul Reaver remaster SRM. Magic SRM and version 1. A material byte is 1-based.
# UV is u/255 and 1-(v/255). Faces are stored reversed. Positions stay as stored.

#region Binary_Srm

# Binary_Srm
class Binary_Srm(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        srm = Binary_Srm(r, f.fileSize)
        srm.fixTexturePaths(s, f.path if f is not None else None)
        return srm

    def __init__(self, r: BinaryReader, fileSize: int):
        if fileSize is None or fileSize < 8: raise Exception('Binary_Srm: unknown magic')
        raw = bytes(r.readBytes(fileSize))
        if len(raw) != fileSize: raise Exception('Binary_Srm: unknown magic')
        if raw[0:3] != b'SRM': raise Exception('Binary_Srm: unknown magic')
        if raw[3] != 1: raise Exception(f'Binary_Srm: version {raw[3]}')
        p = 4
        def need(n):
            if n < 0 or p + n > len(raw): raise Exception('Binary_Srm: truncated')
        def takeU32():
            nonlocal p
            need(4)
            v = int.from_bytes(raw[p:p + 4], 'little')
            p += 4
            return v
        shaders = takeU32()
        need(shaders * 44)
        p += shaders * 44
        nTex = takeU32()
        if nTex > 100000: raise Exception('Binary_Srm: truncated')
        self.materials = []
        self.textures = []
        for _ in range(nTex):
            need(32)
            self.materials.append(_texName(raw, p))
            self.textures.append('')
            p += 32
        extra = takeU32()
        bones = 32 + extra
        need(bones * 48)
        p += bones * 48
        need(4)
        if int.from_bytes(raw[p:p + 4], 'little') == 0x80000000: p += 4
        need(128)
        p += 128
        nVert = takeU32()
        faceCount = takeU32()
        if faceCount % 3 != 0: raise Exception('Binary_Srm: truncated')
        body = nVert * 32 + faceCount * 2
        if p + body != len(raw): raise Exception('Binary_Srm: truncated')
        self.positions = []
        self.uvs = []
        mats = []
        for _ in range(nVert):
            x, y, z = struct.unpack_from('<fff', raw, p)
            self.positions.append((x, y, z))
            mats.append(raw[p + 19])
            self.uvs.append((raw[p + 23] / 255.0, 1.0 - raw[p + 27] / 255.0))
            p += 32
        groups = [[] for _ in range(nTex)]
        for _ in range(faceCount // 3):
            a = int.from_bytes(raw[p:p + 2], 'little')
            b = int.from_bytes(raw[p + 2:p + 4], 'little')
            c = int.from_bytes(raw[p + 4:p + 6], 'little')
            p += 6
            if a >= nVert or b >= nVert or c >= nVert: raise Exception('Binary_Srm: index')
            mat = mats[a]
            if mat < 1 or mat > nTex: raise Exception('Binary_Srm: material')
            groups[mat - 1].extend((c, b, a))
        self.indices = []
        self.ranges = []
        for g in groups:
            self.ranges.append((len(self.indices), len(g)))
            self.indices.extend(g)

    def fixTexturePaths(self, source, modelPath):
        if self.materials is None: return
        disc = _disc(modelPath)
        arcName = getattr(source, 'name', None) or '' if source is not None else ''
        for i, stem in enumerate(self.materials):
            stem = stem or ''
            hit = None
            if stem and not _digits(stem) and source is not None:
                for candidate in _srmCandidates(disc, stem):
                    if source.contains(candidate):
                        hit = candidate
                        break
            fallback = _tex(disc, stem, '_D.DDS') if stem and not _digits(stem) else ''
            if hit and arcName: self.textures[i] = arcName + ':' + hit
            elif hit: self.textures[i] = hit
            else: self.textures[i] = fallback

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        name = os.path.splitext(os.path.basename(file.path))[0] if file is not None else 'srm'
        return [
            MetaInfo(None, MetaContent(type='Object', name=name, value=self)),
            MetaInfo('Binary_Srm', items=[
                MetaInfo(f'Vertices: {len(self.positions)}'),
                MetaInfo(f'Triangles: {len(self.indices) // 3}'),
                MetaInfo(f'Textures: {len(self.materials)}'),
            ]),
        ]

def _disc(path) -> str:
    if not path: return ''
    norm = path.replace('\\', '/')
    slash = norm.rfind('/')
    directory = norm[:slash] if slash >= 0 else ''
    up = directory.rfind('/')
    return directory[:up] if up >= 0 else ''

def _tex(disc: str, stem: str, suffix: str) -> str:
    name = 'TEX/' + stem + suffix
    return disc + '/' + name if disc else name

def _srmCandidates(disc: str, stem: str):
    yield _tex(disc, stem, '_D.DDS')
    yield _tex(disc, stem, '_D.dds')
    yield _tex(disc, stem, '.DDS')
    yield _tex(disc, stem, '.dds')

def _digits(s: str) -> bool:
    return len(s) > 0 and all('0' <= c <= '9' for c in s)

def _texName(raw: bytes, p: int) -> str:
    n = 0
    while n < 31 and raw[p + n] != 0 and raw[p + n] < 128: n += 1
    return raw[p:p + n].decode('ascii')

#endregion
