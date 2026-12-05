from __future__ import annotations
import os
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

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
