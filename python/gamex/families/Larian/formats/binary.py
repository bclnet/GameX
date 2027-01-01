from __future__ import annotations
import os
import zlib
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

# LSPK, Norbyte's layout. 7 and 9 are Original Sin. 10 and 13 are Original Sin 2. 15, 16, and 18 are Baldur's Gate 3.
# After version 10 the file list is one LZ4 block. A solid archive is an LZ4 frame and is not read. A part above 0 is the sibling {name}_{part}.pak.

#region Binary_Larian

Signature = 0x4B50534C

class Loc:
    def __init__(self, part: int, solid: bool):
        self.part = part
        self.solid = solid

class Head:
    def __init__(self, version: int = 0, listAt: int = 0, listSize: int = 0, count: int = 0, dataOffset: int = 0, flags: int = 0):
        self.version = version
        self.listAt = listAt
        self.listSize = listSize
        self.count = count
        self.dataOffset = dataOffset
        self.flags = flags

# Binary_Larian
class Binary_Larian(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        if r is None or r.length < 4: raise Exception('Binary_Larian: bad magic')
        try: source.files = self.list(r)
        except Exception as e:
            msg = 'Binary_Larian: bad magic'
            if str(e) != msg or not self.skipPayload(source, r): raise
            source.files = []

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        loc = file.tag if isinstance(file.tag, Loc) else None
        if loc is not None and loc.solid: raise Exception('NotSupportedException: Binary_Larian: solid')
        part = loc.part if loc is not None else 0
        packed = self.readHere(r, file.offset, file.packedSize) if part == 0 else self.readAt(source, self.partPath(source.binPath, part), file.offset, file.packedSize)
        method = file.compressed or 0
        if method == 0: body = packed
        elif method == 1: body = zlib.decompress(packed)
        elif method == 2: body = self.lz4(packed, self.fit(file.fileSize))
        elif method == 3: raise Exception('NotSupportedException: Binary_Larian: zstd')
        else: raise Exception(f'NotSupportedException: Binary_Larian: method {method}')
        return BytesIO(body)

    def list(self, r: BinaryReader) -> list:
        length = r.length
        head = self.try13(r, length)
        if head is not None: return self.rows(r, head)
        r.seek(0)
        sig = self.u32(r)
        if sig == Signature:
            version = self.u32(r)
            r.seek(4)
            if version == 10: head = self.read10(r)
            elif version == 15: head = self.read15(r)
            elif version == 16: head = self.read16(r)
            elif version == 18: head = self.read16(r)
            else: raise Exception(f'Binary_Larian: version {version}')
            return self.rows(r, head)
        r.seek(0)
        ver = self.u32(r)
        if ver == 7 or ver == 9:
            r.seek(0)
            return self.rows(r, self.read7(r))
        raise Exception('Binary_Larian: bad magic')

    def try13(self, r: BinaryReader, length: int):
        if length < 8: return None
        r.seek(length - 8)
        headerSize = self.i32(r)
        if self.u32(r) != Signature or headerSize < 32 or headerSize > length: return None
        at = length - headerSize
        r.seek(at)
        if self.u32(r) != 13: return None
        r.seek(at)
        return self.read13(r)

    def read7(self, r: BinaryReader) -> Head:
        self.need(r, 21)
        version = self.u32(r)
        data = self.u32(r)
        self.u32(r)
        listSize = self.u32(r)
        self.u8(r)
        count = self.u32(r)
        return Head(version=version, listSize=listSize, count=count, dataOffset=data)

    def read10(self, r: BinaryReader) -> Head:
        self.need(r, 20)
        version = self.u32(r)
        data = self.u32(r)
        listSize = self.u32(r)
        self.u16(r)
        flags = self.u8(r)
        self.u8(r)
        count = self.u32(r)
        return Head(version=version, listSize=listSize, count=count, dataOffset=data, flags=flags)

    def read13(self, r: BinaryReader) -> Head:
        self.need(r, 32)
        version = self.u32(r)
        listAt = self.u32(r)
        listSize = self.u32(r)
        self.u16(r)
        flags = self.u8(r)
        self.u8(r)
        self.readExact(r, 16)
        return Head(version=version, listAt=listAt, listSize=listSize, flags=flags)

    def read15(self, r: BinaryReader) -> Head:
        self.need(r, 34)
        version = self.u32(r)
        listAt = self.u64(r)
        listSize = self.u32(r)
        flags = self.u8(r)
        self.u8(r)
        self.readExact(r, 16)
        return Head(version=version, listAt=self.asLong(listAt), listSize=listSize, flags=flags)

    def read16(self, r: BinaryReader) -> Head:
        self.need(r, 36)
        version = self.u32(r)
        listAt = self.u64(r)
        listSize = self.u32(r)
        flags = self.u8(r)
        self.u8(r)
        self.readExact(r, 16)
        self.u16(r)
        return Head(version=version, listAt=self.asLong(listAt), listSize=listSize, flags=flags)

    def rows(self, r: BinaryReader, h: Head) -> list:
        if h.version <= 10:
            count = self.fit(h.count)
            table = self.readExact(r, self.fit(count * self.entrySize(h.version)))
        else:
            r.seek(h.listAt)
            self.need(r, 4)
            count = self.i32(r)
            if count < 0: raise Exception('Binary_Larian: truncated')
            if h.version > 13:
                self.need(r, 4)
                packed = self.i32(r)
            else: packed = self.fit(h.listSize - 4)
            if packed < 0: raise Exception('Binary_Larian: truncated')
            if count == 0:
                if r.length - r.f.tell() < packed: raise Exception('Binary_Larian: truncated')
                r.seek(r.f.tell() + packed)
                table = b''
            else: table = self.lz4(self.readExact(r, packed), self.fit(count * self.entrySize(h.version)))
        solid = (h.flags & 4) != 0
        files = []
        br = BinaryReader(BytesIO(table))
        for i in range(count): files.append(self.entry(br, h, i, solid))
        if br.f.tell() != len(table): raise Exception('Binary_Larian: truncated')
        return files

    def entry(self, r: BinaryReader, h: Head, index: int, solid: bool) -> FileSource:
        name = self.nameOf(r)
        if h.version <= 9:
            offset = self.u32(r)
            packed = self.u32(r)
            size = self.u32(r)
            part = self.fit(self.u32(r))
            method = 1 if size > 0 else 0
            crc = 0
            if method == 0: size = packed
        elif h.version <= 13:
            offset = self.u32(r)
            packed = self.u32(r)
            size = self.u32(r)
            part = self.fit(self.u32(r))
            flags = self.u32(r)
            crc = self.u32(r)
            method = flags & 0x0F
            if method == 0: size = packed
        elif h.version <= 16:
            offset = self.asLong(self.u64(r))
            packed = self.asLong(self.u64(r))
            size = self.asLong(self.u64(r))
            part = self.fit(self.u32(r))
            flags = self.u32(r)
            crc = self.u32(r)
            self.u32(r)
            method = flags & 0x0F
            if method == 0: size = packed
        else:
            low = self.u32(r)
            high = self.u16(r)
            part = self.u8(r)
            flags = self.u8(r)
            packed = self.u32(r)
            size = self.u32(r)
            offset = low | (high << 32)
            method = flags & 0x0F
            crc = 0
            if method == 0: size = packed
        if h.version <= 10 and part == 0: offset += h.dataOffset
        return FileSource(id=index, path=name, offset=offset, packedSize=packed, fileSize=size, compressed=method, hash=crc, tag=Loc(part, solid))

    def entrySize(self, version: int) -> int:
        if version in (7, 9, 18): return 272
        if version in (10, 13): return 280
        if version in (15, 16): return 296
        raise Exception(f'Binary_Larian: version {version}')

    def nameOf(self, r: BinaryReader) -> str:
        raw = r.readBytes(256)
        if len(raw) != 256: raise Exception('Binary_Larian: truncated')
        n = raw.find(0)
        if n < 0: n = len(raw)
        return raw[:n].decode('utf-8', 'replace').replace('\\', '/')

    def lz4(self, src: bytes, size: int) -> bytes:
        if size < 0: raise Exception('Binary_Larian: truncated')
        if size == 0: return b''
        dst = bytearray(size)
        ip = 0
        op = 0
        src = bytes(src)
        while op < size:
            if ip >= len(src): raise Exception('Binary_Larian: lz4')
            token = src[ip]
            ip += 1
            lit = token >> 4
            if lit == 15:
                while True:
                    if ip >= len(src): raise Exception('Binary_Larian: lz4')
                    s = src[ip]
                    ip += 1
                    if lit > size or s > size - lit: raise Exception('Binary_Larian: lz4')
                    lit += s
                    if s != 255: break
            if lit > size - op or ip + lit > len(src): raise Exception('Binary_Larian: lz4')
            dst[op:op + lit] = src[ip:ip + lit]
            ip += lit
            op += lit
            if op == size: break
            if ip + 2 > len(src): raise Exception('Binary_Larian: lz4')
            offset = src[ip] | (src[ip + 1] << 8)
            ip += 2
            if offset == 0 or offset > op: raise Exception('Binary_Larian: lz4')
            match = token & 0x0F
            if match == 15:
                while True:
                    if ip >= len(src): raise Exception('Binary_Larian: lz4')
                    s = src[ip]
                    ip += 1
                    if match > size or s > size - match: raise Exception('Binary_Larian: lz4')
                    match += s
                    if s != 255: break
            match += 4
            if match > size - op: raise Exception('Binary_Larian: lz4')
            m = op - offset
            for _ in range(match):
                dst[op] = dst[m]
                op += 1
                m += 1
        return bytes(dst)

    def readHere(self, r: BinaryReader, offset: int, size: int) -> bytes:
        if r is None: raise Exception('Binary_Larian: truncated')
        n = self.fit(size)
        if offset < 0 or offset > r.length or r.length - offset < n: raise Exception('Binary_Larian: truncated')
        r.seek(offset)
        buf = r.readBytes(n)
        if len(buf) != n: raise Exception('Binary_Larian: truncated')
        return bytes(buf)

    def readAt(self, source: BinaryArchive, path: str, offset: int, size: int) -> bytes:
        stream = open(path, 'rb') if os.path.isfile(path) else (source.vfx.open(path) if source.vfx is not None else None)
        if stream is None: raise FileNotFoundError(f'Binary_Larian: {path}')
        try:
            return self.readHere(BinaryReader(stream), offset, size)
        finally:
            stream.close()

    def partPath(self, path: str, part: int) -> str:
        directory = os.path.dirname(path) or ''
        stem, ext = os.path.splitext(os.path.basename(path))
        return os.path.join(directory, f'{stem}_{part}{ext}')

    def skipPayload(self, source, r) -> bool:
        if self.numberedSibling(source, source.binPath): return True
        r.seek(0)
        ver = int.from_bytes(r.readBytes(4), 'little')
        return self.chromiumPak(source.binPath, ver)

    def numberedSibling(self, source, path) -> bool:
        if not path: return False
        stem, ext = os.path.splitext(os.path.basename(path))
        us = stem.rfind('_')
        if us <= 0 or us == len(stem) - 1: return False
        for c in stem[us + 1:]:
            if c < '0' or c > '9': return False
        parent = os.path.join(os.path.dirname(path) or '', stem[:us] + ext)
        return (source.vfx.fileExists(parent) if source.vfx is not None else False) or os.path.isfile(parent)

    def chromiumPak(self, path, ver) -> bool:
        if ver != 4 and ver != 5: return False
        if not path: return False
        if 'locales' in path.lower(): return True
        name = os.path.basename(path)
        low = name.lower()
        if 'cef' in low: return True
        if low.startswith('chrome_'): return True
        return low == 'resources.pak' or low == 'devtools_resources.pak'

    def need(self, r: BinaryReader, n: int) -> None:
        if n < 0 or r.length - r.f.tell() < n: raise Exception('Binary_Larian: truncated')

    def readExact(self, r: BinaryReader, n: int) -> bytes:
        if n < 0: raise Exception('Binary_Larian: truncated')
        self.need(r, n)
        buf = r.readBytes(n)
        if len(buf) != n: raise Exception('Binary_Larian: truncated')
        return bytes(buf)

    def fit(self, n: int) -> int:
        if n < 0 or n > 2147483647: raise Exception('Binary_Larian: truncated')
        return int(n)

    def asLong(self, n: int) -> int:
        return n - 2**64 if n >= 2**63 else n

    def u8(self, r: BinaryReader) -> int:
        self.need(r, 1)
        b = r.readBytes(1)
        if len(b) != 1: raise Exception('Binary_Larian: truncated')
        return b[0]

    def u16(self, r: BinaryReader) -> int:
        b = self.readExact(r, 2)
        return int.from_bytes(b, 'little', signed=False)

    def u32(self, r: BinaryReader) -> int:
        b = self.readExact(r, 4)
        return int.from_bytes(b, 'little', signed=False)

    def i32(self, r: BinaryReader) -> int:
        b = self.readExact(r, 4)
        return int.from_bytes(b, 'little', signed=True)

    def u64(self, r: BinaryReader) -> int:
        b = self.readExact(r, 8)
        return int.from_bytes(b, 'little', signed=False)

#endregion
