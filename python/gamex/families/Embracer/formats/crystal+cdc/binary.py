from __future__ import annotations
import os
import zlib
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource, IHaveMetaInfo, MetaInfo

# https://cdcengine.re/docs/files/bigfile and https://cdcengine.re/docs/files/tiger
# Legend and later store a sector, position = offset << 11. Legend and Anniversary split on 0x9600000.
# Underworld and later split on 0x7FF00000. A 0 alignment in the Deus Ex header uses that later value.
# Soul Reaver 2 and Defiance store a byte position in the one file. The uint16 pad may be nonzero.
# The 2024 Defiance remaster stores sorted hashes, then 24-byte records: size, byte offset, and a zero field.
# Tiger magic is TAFS. This Temple of Osiris install is version 4, so the version field picks the entry.
# Names are hashes. A repeated hash is another specialisation. compressedLength > 0 is zlib and is not decoded.

LegendAlign = 0x9600000
LaterAlign = 0x7FF00000

def u32(b, o) -> int: return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)
def u64(b, o) -> int:
    return u32(b, o) | (u32(b, o + 4) << 32)
def i32(b, o) -> int:
    v = u32(b, o)
    return v - 0x100000000 if v & 0x80000000 else v

def readExact(r: BinaryReader, n: int, name: str) -> bytes:
    buf = r.readBytes(n)
    if len(buf) != n: raise Exception(f'{name}: truncated')
    return buf

def partFile(indexPath: str, part: int) -> str:
    file = os.path.basename(indexPath)
    tiger = file.lower().endswith('.tiger')
    body = file[:-6] if tiger else file
    dot = body.rfind('.')
    prefix = body if dot < 0 else body[:dot]
    return f'{prefix}.{part:03d}' + ('.tiger' if tiger else '')

def openPart(source: BinaryArchive, part: str):
    directory = os.path.dirname(source.binPath or '')
    side = part if not directory else os.path.join(directory, part)
    if os.path.isfile(side): return open(side, 'rb')
    if source.vfx is not None and source.vfx.fileExists(side):
        opened = source.vfx.open(side)
        if opened is not None: return opened
    if source.vfx is not None and source.vfx.fileExists(part):
        opened = source.vfx.open(part)
        if opened is not None: return opened
    raise FileNotFoundError(part)

def readData(source: BinaryArchive, file: FileSource, name: str) -> BytesIO:
    part = file.tag
    if not isinstance(part, str): raise Exception(f'{name}: truncated')
    if file.compressed: raise Exception(f'{name}: zlib')
    if file.fileSize < 0 or file.fileSize > 0x7FFFFFFF or file.offset < 0: raise Exception(f'{name}: truncated')
    stream = openPart(source, part)
    try:
        end = stream.seek(0, 2)
        if file.offset + file.fileSize > end: raise Exception(f'{name}: truncated')
        stream.seek(file.offset)
        buf = stream.read(file.fileSize)
        if len(buf) != file.fileSize: raise Exception(f'{name}: truncated')
    finally:
        stream.close()
    return BytesIO(buf)

def add(source: BinaryArchive, files: list, seen: set, i: int, name: str, hash: int, size: int, pos: int, align: int, compressed: int) -> None:
    if name in seen: name = f'{name}~{i}'
    else: seen.add(name)
    part = pos // align
    if part < 0 or part > 9999: raise Exception('Binary_Bigfile: truncated')
    packed = compressed if compressed > 0 else size
    files.append(FileSource(
        id=i, path=name, offset=pos % align, fileSize=size, packedSize=packed,
        compressed=1 if compressed > 0 else 0, hash=hash, tag=partFile(source.binPath, part),
    ))

def deus(head: bytes) -> bool:
    n = 0
    while n < 64 and head[4 + n] != 0: n += 1
    if n < 4: return False
    for i in range(n):
        if head[4 + i] < 0x20 or head[4 + i] > 0x7E: return False
    for i in range(n, 64):
        if head[4 + i] != 0: return False
    return True

#region Binary_Bigfile

class Binary_Bigfile(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        length = r.length
        if length < 4: raise Exception('Binary_Bigfile: unknown magic')
        ext = os.path.splitext(source.binPath or '')[1].lower()
        if length >= 68:
            head = readExact(r, 68, 'Binary_Bigfile')
            if deus(head):
                self.readDeus(source, r, length, u32(head, 0))
                return
            r.seek(0)
        if ext == '.dat':
            if not self.readRemaster(source, r, length): self.readSr2(source, r, length)
        else: self.readLegend(source, r, length)

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        return readData(source, file, 'Binary_Bigfile')

    def readLegend(self, source: BinaryArchive, r: BinaryReader, length: int) -> None:
        count = r.readUInt32()
        if count == 0 or count > 5_000_000: raise Exception(f'Binary_Bigfile: unknown magic {count:08X}')
        index = 4 + count * 20
        if index > length or count * 16 > 0x7FFFFFFF: raise Exception(f'Binary_Bigfile: unknown magic {count:08X}')
        hashes = readExact(r, count * 4, 'Binary_Bigfile')
        raw = readExact(r, count * 16, 'Binary_Bigfile')
        align = LegendAlign if source.game.id in ('TR:L', 'TR:A') else LaterAlign
        files = []
        seen = set()
        for i in range(count):
            o = i * 16
            compressed = i32(raw, o + 12)
            add(source, files, seen, i, f'{u32(hashes, i * 4):08X}.{u32(raw, o + 8):08X}', u32(hashes, i * 4), u32(raw, o), u32(raw, o + 4) << 11, align, compressed if compressed > 0 else 0)
        source.files = files

    def readDeus(self, source: BinaryArchive, r: BinaryReader, length: int, headerAlign: int) -> None:
        count = r.readUInt32()
        if count == 0 or count > 5_000_000: raise Exception(f'Binary_Bigfile: unknown magic {count:08X}')
        index = 72 + count * 20
        if index > length or count * 16 > 0x7FFFFFFF: raise Exception(f'Binary_Bigfile: unknown magic {count:08X}')
        hashes = readExact(r, count * 4, 'Binary_Bigfile')
        raw = readExact(r, count * 16, 'Binary_Bigfile')
        align = LaterAlign if headerAlign == 0 else headerAlign
        files = []
        seen = set()
        for i in range(count):
            o = i * 16
            compressed = i32(raw, o + 12)
            add(source, files, seen, i, f'{u32(hashes, i * 4):08X}.{u32(raw, o + 8):08X}', u32(hashes, i * 4), u32(raw, o), u32(raw, o + 4) << 11, align, compressed if compressed > 0 else 0)
        source.files = files

    def readRemaster(self, source: BinaryArchive, r: BinaryReader, length: int) -> bool:
        r.seek(0)
        count = r.readUInt32()
        if count == 0 or count > 500_000:
            r.seek(0)
            return False
        index = 4 + count * 28
        if index > length or count * 24 > 0x7FFFFFFF:
            r.seek(0)
            return False
        hashes = readExact(r, count * 4, 'Binary_Bigfile')
        for i in range(1, count):
            if u32(hashes, i * 4) < u32(hashes, (i - 1) * 4):
                r.seek(0)
                return False
        raw = readExact(r, count * 24, 'Binary_Bigfile')
        anyBody = False
        for i in range(count):
            size = u64(raw, i * 24)
            pos = u64(raw, i * 24 + 8)
            reserved = u64(raw, i * 24 + 16)
            if reserved != 0 or pos > length or size > length or pos + size > length or (size > 0 and pos < index):
                r.seek(0)
                return False
            if size > 0: anyBody = True
        if not anyBody:
            r.seek(0)
            return False
        part = os.path.basename(source.binPath or '')
        files = []
        seen = set()
        for i in range(count):
            name = f'{u32(hashes, i * 4):08X}'
            if name in seen: name = f'{name}~{i}'
            else: seen.add(name)
            size = u64(raw, i * 24)
            files.append(FileSource(
                id=i, path=name, offset=u64(raw, i * 24 + 8), fileSize=size, packedSize=size,
                compressed=0, hash=u32(hashes, i * 4), tag=part,
            ))
        source.files = files
        return True

    def readSr2(self, source: BinaryArchive, r: BinaryReader, length: int) -> None:
        num = r.readUInt16()
        r.readUInt16()
        if num == 0 or num > 500_000: raise Exception(f'Binary_Bigfile: unknown magic {num:04X}')
        index = 4 + num * 16
        if index > length: raise Exception(f'Binary_Bigfile: unknown magic {num:04X}')
        hashes = readExact(r, num * 4, 'Binary_Bigfile')
        raw = readExact(r, num * 12, 'Binary_Bigfile')
        pos0 = span0 = 0
        seenBody = False
        for i in range(num):
            size = u32(raw, i * 12)
            compressed = u32(raw, i * 12 + 8)
            if size == 0 and compressed == 0: continue
            pos0 = u32(raw, i * 12 + 4)
            span0 = compressed if compressed > 0 else size
            seenBody = True
            break
        if seenBody and (pos0 < index or pos0 > length or span0 > length): raise Exception(f'Binary_Bigfile: unknown magic {num:04X}')
        part = os.path.basename(source.binPath or '')
        files = []
        seen = set()
        for i in range(num):
            size = u32(raw, i * 12)
            pos = u32(raw, i * 12 + 4)
            compressed = u32(raw, i * 12 + 8)
            name = f'{u32(hashes, i * 4):08X}'
            if name in seen: name = f'{name}~{i}'
            else: seen.add(name)
            packed = compressed if compressed > 0 else size
            files.append(FileSource(
                id=i, path=name, offset=pos, fileSize=size, packedSize=packed,
                compressed=1 if compressed > 0 else 0, hash=u32(hashes, i * 4), tag=part,
            ))
        source.files = files

#endregion

#region Binary_Tiger

class Binary_Tiger(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        length = r.length
        if length < 20: raise Exception('Binary_Tiger: unknown magic')
        magic = r.readUInt32()
        if magic != 0x53464154: raise Exception(f'Binary_Tiger: unknown magic {magic:08X}')
        ver = r.readUInt32()
        r.readUInt32()
        count = r.readUInt32()
        r.readUInt32()
        if ver == 5: r.readUInt32()
        elif ver != 3 and ver != 4: raise Exception(f'Binary_Tiger: unknown magic {ver:08X}')
        readExact(r, 32, 'Binary_Tiger')
        esize = 16 if ver == 3 else 24 if ver == 4 else 32
        if count == 0 or count > 5_000_000: raise Exception(f'Binary_Tiger: unknown magic {count:08X}')
        if r.tell() + count * esize > length or count * esize > 0x7FFFFFFF: raise Exception(f'Binary_Tiger: unknown magic {count:08X}')
        raw = readExact(r, count * esize, 'Binary_Tiger')
        files = []
        seen = set()
        for i in range(count):
            o = i * esize
            if ver == 3:
                hash, spec, size, packed = u32(raw, o), u32(raw, o + 4), u32(raw, o + 8), u32(raw, o + 12)
                big, off = packed & 0xF, packed & 0xFFFFF800
            elif ver == 4:
                hash, spec, size, packed = u32(raw, o), u32(raw, o + 4), u32(raw, o + 8), u64(raw, o + 16)
                big, off = packed & 0xFFFF, (packed >> 32) & 0xFFFFFFFF
            else:
                hash, spec, size, packed = u64(raw, o), u64(raw, o + 8), u32(raw, o + 16), u64(raw, o + 24)
                big, off = packed & 0xFFFF, (packed >> 32) & 0xFFFFFFFF
            name = f'{hash:016X}.{spec:016X}' if ver == 5 else f'{hash:08X}.{spec:08X}'
            if name in seen: name = f'{name}~{i}'
            else: seen.add(name)
            files.append(FileSource(
                id=i, path=name, offset=off, fileSize=size, packedSize=size, compressed=0, hash=hash,
                tag=partFile(source.binPath, big),
            ))
        source.files = files

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        return readData(source, file, 'Binary_Tiger')

#endregion

# Tomb Raider Legend and Anniversary DRM is version 14. Relocations sit in front of
# each section and are not applied. Underworld is version 19, bare or inside CDRM.
# A CDRM block flag of 2 is zlib. Guardian of Light is version 21.
# Temple of Osiris is version 22. Each section is a 20-byte header plus a 24-byte record.
# The section size is not the on-disk span. The section bytes are not decoded.
# https://cdcengine.re/docs/files/drm/

_CDRM = 0x4D524443
_MAX_BLOCK = 262144
_TYPES = ['General', 'Empty', 'Animation', 'PushbufferWc', 'Pushbuffer', 'Texture', 'Wave', 'DTPData', 'Script', 'ShaderLib']
_LATER = _TYPES + ['Material', 'Obj', 'Mesh', 'UNK13']

def _typeName(type: int, version: int) -> str:
    names = _LATER if version >= 19 else _TYPES
    return names[type] if type < len(names) else str(type)

def _align16(pos: int) -> int:
    return (pos + 15) & ~15

def _unwrapCdrm(data: bytes) -> bytes:
    if len(data) < 16: raise Exception('Binary_Drm: unknown magic')
    blocks = i32(data, 8)
    if u32(data, 0) != _CDRM or blocks < 1 or blocks > 100000 or 16 + blocks * 8 > len(data): raise Exception('Binary_Drm: unknown magic')
    pos = _align16(16 + blocks * 8)
    if pos > len(data): raise Exception('Binary_Drm: truncated')
    out = bytearray()
    for i in range(blocks):
        at = 16 + i * 8
        usize, csize = u32(data, at), i32(data, at + 4)
        flag, rawSize = usize & 0xFF, usize >> 8
        if csize < 0 or rawSize > _MAX_BLOCK or pos + csize > len(data): raise Exception('Binary_Drm: unknown magic')
        blob = data[pos:pos + csize]
        if flag == 1:
            if csize != rawSize: raise Exception('Binary_Drm: unknown magic')
            piece = blob
        elif flag == 2:
            try: piece = zlib.decompress(blob)
            except Exception: raise Exception('Binary_Drm: unknown magic')
            if len(piece) != rawSize: raise Exception('Binary_Drm: unknown magic')
        else: raise Exception('Binary_Drm: unknown magic')
        out += piece
        end = pos + csize
        pos = _align16(end)
        if i + 1 < blocks and pos > len(data): raise Exception('Binary_Drm: truncated')
        if i + 1 == blocks and end != len(data): raise Exception('Binary_Drm: unknown magic')
    return bytes(out)

def _read19(data: bytes):
    if len(data) < 24: raise Exception('Binary_Drm: unknown magic')
    version, nameSize, padSize, count = i32(data, 0), u32(data, 4), u32(data, 8), i32(data, 20)
    if version != 19 or count < 1 or count > 100000: raise Exception('Binary_Drm: unknown magic')
    table = 24 + count * 20
    if table > len(data): raise Exception('Binary_Drm: unknown magic')
    cursor = table + nameSize + padSize
    if cursor > len(data): raise Exception('Binary_Drm: truncated')
    sections = []
    for i in range(count):
        at = 24 + i * 20
        size, skip = u32(data, at), u32(data, at + 8) >> 8
        if size > 0x7FFFFFFF: raise Exception('Binary_Drm: unknown magic')
        span = skip + size
        if cursor + span > len(data): raise Exception('Binary_Drm: truncated')
        cursor += span
        sections.append((data[at + 4], size, u32(data, at + 12), u32(data, at + 16)))
    if cursor != len(data): raise Exception('Binary_Drm: unknown magic')
    return version, sections

def _read21(data: bytes):
    if len(data) < 32: raise Exception('Binary_Drm: unknown magic')
    version, nameSize, padSize, third, count = i32(data, 0), u32(data, 4), u32(data, 8), u32(data, 12), i32(data, 24)
    if version != 21 or count < 1 or count > 100000: raise Exception('Binary_Drm: unknown magic')
    table = 32 + count * 20
    if table > len(data): raise Exception('Binary_Drm: unknown magic')
    cursor = table + nameSize + padSize + third
    if cursor > len(data): raise Exception('Binary_Drm: truncated')
    sections = []
    for i in range(count):
        at = 32 + i * 20
        size, skip = u32(data, at), u32(data, at + 8) >> 8
        if size > 0x7FFFFFFF: raise Exception('Binary_Drm: unknown magic')
        span = skip + size
        if cursor + span > len(data): raise Exception('Binary_Drm: truncated')
        cursor += span
        sections.append((data[at + 4], size, u32(data, at + 12), u32(data, at + 16)))
    if cursor != len(data): raise Exception('Binary_Drm: unknown magic')
    return version, sections

def _read22(data: bytes):
    if len(data) < 32: raise Exception('Binary_Drm: unknown magic')
    version, nameSize, padSize, third, count = i32(data, 0), u32(data, 4), u32(data, 8), u32(data, 12), i32(data, 24)
    if version != 22 or count < 0 or count > 100000: raise Exception('Binary_Drm: unknown magic')
    table = 32 + count * 20
    if table > len(data): raise Exception('Binary_Drm: unknown magic')
    cursor = table + nameSize + padSize + third
    if cursor > len(data): raise Exception('Binary_Drm: truncated')
    sections = []
    for i in range(count):
        at = 32 + i * 20
        size = u32(data, at)
        if size > 0x7FFFFFFF: raise Exception('Binary_Drm: unknown magic')
        cursor += 24
        if cursor > len(data): raise Exception('Binary_Drm: truncated')
        sections.append((data[at + 4], size, u32(data, at + 12), u32(data, at + 16)))
    if cursor != len(data): raise Exception('Binary_Drm: unknown magic')
    return version, sections

#region Binary_Drm

# Binary_Drm
class Binary_Drm(IHaveMetaInfo):
    def __init__(self, r: BinaryReader, fileSize: int):
        if fileSize < 8 or fileSize > 0x7FFFFFFF: raise Exception('Binary_Drm: unknown magic')
        version = r.readInt32()
        count = r.readInt32()
        if version != 14 or count < 1 or count > 100000 or 8 + count * 20 > fileSize: raise Exception('Binary_Drm: unknown magic')
        raw = readExact(r, count * 20, 'Binary_Drm')
        sections = []
        cursor = 8 + count * 20
        for i in range(count):
            at = i * 20
            size = i32(raw, at)
            typ = raw[at + 4]
            rel = u32(raw, at + 8) >> 8
            if size < 0 or rel > 1_000_000: raise Exception('Binary_Drm: unknown magic')
            span = rel * 8 + size
            if cursor + span > fileSize: raise Exception('Binary_Drm: truncated')
            cursor += span
            sections.append((typ, size, u32(raw, at + 12), u32(raw, at + 16)))
        if cursor != fileSize: raise Exception('Binary_Drm: unknown magic')
        self.version = version
        self.sections = sections

    @classmethod
    def fromParts(cls, version: int, sections):
        drm = cls.__new__(cls)
        drm.version = version
        drm.sections = sections
        return drm

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s):
        if r.length >= 4:
            ver = r.readUInt32()
            r.seek(0)
            if ver == 14: return Binary_Drm(r, f.fileSize)
            if ver == 19 or ver == _CDRM:
                raw = readExact(r, f.fileSize, 'Binary_Drm')
                version, sections = _read19(raw if ver == 19 else _unwrapCdrm(raw))
                return Binary_Drm.fromParts(version, sections)
            if ver == 21:
                raw = readExact(r, f.fileSize, 'Binary_Drm')
                version, sections = _read21(raw)
                return Binary_Drm.fromParts(version, sections)
            if ver == 22:
                raw = readExact(r, f.fileSize, 'Binary_Drm')
                version, sections = _read22(raw)
                return Binary_Drm.fromParts(version, sections)
        r.seek(0)
        return r.f

    def getInfoNodes(self, resource=None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        counts = [0] * 256
        for section in self.sections: counts[section[0]] += 1
        items = [MetaInfo(f'Version: {self.version}'), MetaInfo(f'Sections: {len(self.sections)}')]
        for i, n in enumerate(counts):
            if n: items.append(MetaInfo(f'{_typeName(i, self.version)}: {n}'))
        if self.sections: items.append(MetaInfo(f'First: {_typeName(self.sections[0][0], self.version)} {self.sections[0][2]:08X}'))
        return [MetaInfo('Binary_Drm', items=items)]

#endregion
