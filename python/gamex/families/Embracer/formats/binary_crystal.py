from __future__ import annotations
import os
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource, IHaveMetaInfo, MetaInfo, MetaContent

# Raw Mode 2/2352. The 2048 user bytes start at offset 24. ISO9660 names are stored without the ;version.
# FileSource.offset is the logical block, and readData copies each sector's user bytes.

#region Binary_Car

# Binary_Car
class Binary_Car(ArcBinaryT):
    Sector = 2352
    User = 2048
    UserAt = 24

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        length = r.length
        if length < 16 * self.Sector + self.UserAt + self.User: raise Exception('Binary_Car: no sample')
        r.seek(0)
        head = r.readBytes(16)
        if len(head) != 16 or head[0] != 0 or head[1] != 0xFF or head[15] != 2: raise Exception(f'Binary_Car: unknown magic {int.from_bytes(head[0:4], "little"):08X}')
        pvd = self.userOf(r, length, 16)
        if pvd[1:6] != b'CD001': raise Exception(f'Binary_Car: unknown magic {int.from_bytes(pvd[1:5], "little"):08X}')
        if int.from_bytes(pvd[128:130], 'little') != self.User: raise Exception(f'Binary_Car: unknown magic {int.from_bytes(pvd[128:132], "little"):08X}')
        files = []
        self.walk(r, length, int.from_bytes(pvd[158:162], 'little'), int.from_bytes(pvd[166:170], 'little'), '', files)
        source.files = files

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        length = r.length
        lba = file.offset
        left = file.fileSize
        body = bytearray()
        while left > 0:
            user = self.userOf(r, length, lba)
            n = self.User if left > self.User else left
            body += user[:n]
            left -= n
            lba += 1
        return BytesIO(body)

    def walk(self, r: BinaryReader, length: int, lba: int, size: int, prefix: str, files: list) -> None:
        if size == 0: return
        data = self.extent(r, length, lba, size)
        i = 0
        while i < len(data):
            record = data[i]
            if record == 0:
                aligned = (i + 2047) & ~2047
                i = i + 2048 if aligned == i else aligned
                continue
            if i + record > len(data) or record < 33: break
            nameLen = data[i + 32]
            if i + 33 + nameLen > len(data): break
            flags = data[i + 25]
            extent = int.from_bytes(data[i + 2:i + 6], 'little')
            child = int.from_bytes(data[i + 10:i + 14], 'little')
            if nameLen == 1 and data[i + 33] in (0, 1):
                i += record
                continue
            name = self.nameOf(data, i + 33, nameLen)
            if name:
                path = prefix + name
                if flags & 2: self.walk(r, length, extent, child, path + '/', files)
                else: files.append(FileSource(path=path, offset=extent, fileSize=child))
            i += record

    def extent(self, r: BinaryReader, length: int, lba: int, size: int) -> bytearray:
        data = bytearray()
        at = lba
        while len(data) < size:
            user = self.userOf(r, length, at)
            data += user[:size - len(data)]
            at += 1
        return data

    def userOf(self, r: BinaryReader, length: int, lba: int) -> bytes:
        pos = lba * self.Sector + self.UserAt
        if lba < 0 or pos + self.User > length: raise Exception('Binary_Car: no sample')
        r.seek(pos)
        buf = r.readBytes(self.User)
        if len(buf) != self.User: raise Exception('Binary_Car: no sample')
        return buf

    @staticmethod
    def nameOf(rec, at: int, nameLen: int) -> str:
        n = 0
        while n < nameLen and rec[at + n] != ord(';'): n += 1
        while n > 0 and rec[at + n - 1] == ord(' '): n -= 1
        return bytes(rec[at:at + n]).decode('ascii', 'replace')

#endregion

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
