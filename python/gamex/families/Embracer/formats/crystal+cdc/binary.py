from __future__ import annotations
import os
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

# https://cdcengine.re/docs/files/bigfile and https://cdcengine.re/docs/files/tiger
# Legend and later store a sector, position = offset << 11. Legend and Anniversary split on 0x9600000.
# Underworld and later split on 0x7FF00000. A 0 alignment in the Deus Ex header uses that later value.
# Soul Reaver 2 and Defiance store a byte position in the one file. The uint16 pad may be nonzero.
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
        if ext == '.dat': self.readSr2(source, r, length)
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
