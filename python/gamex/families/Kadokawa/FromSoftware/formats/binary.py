from __future__ import annotations
import zlib
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

# BND4, raw or inside a zlib DCX/DCP (DFLT). Flag bits are reversed unless bitBigEndian is set.

#region Binary_FromSoftware

# Binary_FromSoftware
class Binary_FromSoftware(ArcBinaryT):
    Ids = 0x02
    Names1 = 0x04
    Names2 = 0x08
    LongOffsets = 0x10
    Compression = 0x20
    FileCompressed = 0x01

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        if r.length < 4: raise Exception('Binary_FromSoftware: truncated')
        magic = bytes(r.readBytes(4))
        r.seek(0)
        if magic in (b'DCX\x00', b'DCP\x00') or self.isZlib(magic):
            body = self.decompressDcx(bytes(r.readBytes(r.length)))
            source.params['body'] = body
            source.files = self.listBnd4(BinaryReader(BytesIO(body)))
        elif magic == b'BND4':
            source.params['body'] = None
            source.files = self.listBnd4(r)
        else: raise Exception(f'Binary_FromSoftware: unknown magic {magic[:4]!r}')

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        size = file.packedSize or 0
        if size < 0: raise Exception('Binary_FromSoftware: truncated')
        body = source.params.get('body')
        if body is not None:
            end = file.offset + size
            if file.offset < 0 or end > len(body): raise Exception('Binary_FromSoftware: truncated')
            chunk = bytes(body[file.offset:end])
        else:
            if file.offset < 0 or file.offset + size > r.length: raise Exception('Binary_FromSoftware: truncated')
            r.seek(file.offset)
            chunk = bytes(r.readBytes(size))
            if len(chunk) != size: raise Exception('Binary_FromSoftware: truncated')
        if file.compressed: chunk = self.decompressDcx(chunk)
        return BytesIO(chunk)

    def listBnd4(self, r: BinaryReader) -> list:
        if bytes(r.readBytes(4)) != b'BND4': raise Exception('Binary_FromSoftware: unknown magic')
        r.readByte(); r.readByte()
        self.exact(r, 0); self.exact(r, 0)
        self.exact(r, 0)
        big = r.readBoolean()
        bitBig = not r.readBoolean()
        self.exact(r, 0)
        fileCount = self.take(r, 4, big, True)
        if fileCount < 0 or self.take(r, 8, big, True) != 0x40: raise Exception('Binary_FromSoftware: unknown magic')
        r.readBytes(8)
        fileHeaderSize = self.take(r, 8, big, True)
        self.take(r, 8, big, True)
        unicode = r.readBoolean()
        fmt = self.readFormat(r.readByte(), bitBig)
        extended = r.readByte()
        if extended not in (0, 1, 4, 0x80): raise Exception(f'Binary_FromSoftware: unknown magic {extended:02X}')
        self.exact(r, 0)
        if self.take(r, 4, big, True) != 0: raise Exception('Binary_FromSoftware: unknown magic')
        hashOffset = self.take(r, 8, big, True)
        if extended == 4:
            if hashOffset <= 0 or hashOffset >= r.length: raise Exception('Binary_FromSoftware: truncated')
        elif hashOffset != 0: raise Exception('Binary_FromSoftware: unknown magic')
        expect = self.headerSizeOf(fmt)
        if fileHeaderSize != expect: raise Exception(f'Binary_FromSoftware: unknown magic {fileHeaderSize:X}')
        files = []
        for i in range(fileCount):
            files.append(self.readHeader(r, fmt, bitBig, unicode, big, i))
        return files

    def readHeader(self, r: BinaryReader, fmt: int, bitBig: bool, unicode: bool, big: bool, index: int) -> FileSource:
        rawFlags = r.readByte()
        flags = rawFlags if bitBig else self.reverseBits(rawFlags)
        self.exact(r, 0); self.exact(r, 0); self.exact(r, 0)
        if self.take(r, 4, big, True) != -1: raise Exception('Binary_FromSoftware: unknown magic')
        packed = self.take(r, 8, big, True)
        logical = self.take(r, 8, big, True) if fmt & self.Compression else -1
        offset = self.take(r, 8, big, True) if fmt & self.LongOffsets else self.take(r, 4, big, False)
        fileId = self.take(r, 4, big, True) if fmt & self.Ids else -1
        name = None
        if fmt & (self.Names1 | self.Names2): name = self.readName(r, self.take(r, 4, big, False), unicode, big)
        if fmt == self.Names1:
            fileId = self.take(r, 4, big, True)
            if self.take(r, 4, big, True) != 0: raise Exception('Binary_FromSoftware: unknown magic')
        if packed < 0 or offset < 0: raise Exception('Binary_FromSoftware: truncated')
        path = (name or '').replace('\\', '/')
        if not path: path = f'{fileId}' if fileId != -1 else f'{index:04d}'
        return FileSource(id=fileId, path=path, offset=offset, fileSize=logical if logical >= 0 else packed, packedSize=packed, compressed=1 if flags & self.FileCompressed else 0, flags=flags)

    def readName(self, r: BinaryReader, offset: int, unicode: bool, big: bool) -> str:
        if offset < 0 or offset >= r.length: raise Exception('Binary_FromSoftware: truncated')
        pos = r.tell()
        r.seek(offset)
        if unicode:
            raw = bytearray()
            while True:
                pair = r.readBytes(2)
                if len(pair) < 2 or pair == b'\x00\x00': break
                raw += pair
            name = bytes(raw).decode('utf-16-be' if big else 'utf-16-le', 'replace')
        else:
            raw = bytearray()
            while r.tell() < r.length:
                b = r.readByte()
                if b == 0: break
                raw.append(b)
            name = bytes(raw).decode('shift_jis', 'replace')
        r.seek(pos)
        return name

    def decompressDcx(self, data: bytes) -> bytes:
        if len(data) >= 4 and data[:4] == b'DCX\x00': return self.decompressDcxDflt(data)
        if len(data) >= 4 and data[:4] == b'DCP\x00': return self.decompressDcpDflt(data)
        if self.isZlib(data): return self.inflateZlib(data)
        raise Exception(f'Binary_FromSoftware: unknown magic {data[:4]!r}')

    def decompressDcxDflt(self, data: bytes) -> bytes:
        if len(data) < 0x4C: raise Exception('Binary_FromSoftware: truncated')
        kind = data[0x28:0x2C]
        if kind != b'DFLT': raise Exception(f'Binary_FromSoftware: unimplemented dcx {kind!r}')
        unk04 = self.i32(data, 4)
        if self.i32(data, 8) != 0x18 or self.i32(data, 0x0C) != 0x24: raise Exception('Binary_FromSoftware: unknown magic')
        unk10 = self.i32(data, 0x10)
        if self.i32(data, 0x14) != (0x2C if unk10 == 0x24 else 0x4C): raise Exception('Binary_FromSoftware: unknown magic')
        if data[0x18:0x1C] != b'DCS\x00' or data[0x24:0x28] != b'DCP\x00': raise Exception('Binary_FromSoftware: unknown magic')
        compressed = self.i32(data, 0x20)
        if self.i32(data, 0x2C) != 0x20: raise Exception('Binary_FromSoftware: unknown magic')
        level = data[0x30]
        if data[0x31:0x34] != b'\x00\x00\x00' or self.i32(data, 0x34) != 0: raise Exception('Binary_FromSoftware: unknown magic')
        unk38 = data[0x38]
        if data[0x39:0x3C] != b'\x00\x00\x00' or self.i32(data, 0x3C) != 0 or self.i32(data, 0x40) != 0x00010100: raise Exception('Binary_FromSoftware: unknown magic')
        if data[0x44:0x48] != b'DCA\x00': raise Exception('Binary_FromSoftware: unknown magic')
        if not ((unk04 == 0x10000 and unk10 == 0x24 and level == 9 and unk38 == 0)
            or (unk04 == 0x10000 and unk10 == 0x44 and level == 9 and unk38 == 0)
            or (unk04 == 0x11000 and unk10 == 0x44 and level == 8 and unk38 == 0)
            or (unk04 == 0x11000 and unk10 == 0x44 and level == 9 and unk38 == 0)
            or (unk04 == 0x11000 and unk10 == 0x44 and level == 9 and unk38 == 15)):
            raise Exception('Binary_FromSoftware: unimplemented dcx dflt')
        end = 0x4C + compressed
        if compressed < 0 or end > len(data): raise Exception('Binary_FromSoftware: truncated')
        return self.inflateZlib(data[0x4C:end])

    def decompressDcpDflt(self, data: bytes) -> bytes:
        if len(data) < 0x2C: raise Exception('Binary_FromSoftware: truncated')
        kind = data[4:8]
        if kind != b'DFLT': raise Exception(f'Binary_FromSoftware: unimplemented dcx {kind!r}')
        if self.i32(data, 8) != 0x20 or data[12:16] != b'\x09\x00\x00\x00': raise Exception('Binary_FromSoftware: unknown magic')
        if self.i32(data, 16) != 0 or self.i32(data, 20) != 0 or self.i32(data, 24) != 0 or self.i32(data, 28) != 0x00010100: raise Exception('Binary_FromSoftware: unknown magic')
        if data[32:36] != b'DCS\x00': raise Exception('Binary_FromSoftware: unknown magic')
        compressed = self.i32(data, 40)
        end = 44 + compressed
        if compressed < 0 or end > len(data): raise Exception('Binary_FromSoftware: truncated')
        return self.inflateZlib(data[44:end])

    @staticmethod
    def inflateZlib(data: bytes) -> bytes:
        if len(data) < 2 or not Binary_FromSoftware.isZlib(data): raise Exception('Binary_FromSoftware: not zlib')
        z = zlib.decompressobj(-15)
        return z.decompress(data[2:]) + z.flush()

    @staticmethod
    def isZlib(data) -> bool: return len(data) >= 2 and data[0] == 0x78 and data[1] in (0x01, 0x5E, 0x9C, 0xDA)

    @staticmethod
    def i32(data: bytes, offset: int) -> int: return int.from_bytes(data[offset:offset + 4], 'big', signed=True)

    @staticmethod
    def exact(r: BinaryReader, value: int) -> None:
        b = r.readByte()
        if b != value: raise Exception(f'Binary_FromSoftware: unknown magic {b:02X}')

    @staticmethod
    def take(r: BinaryReader, n: int, big: bool, signed: bool) -> int:
        b = r.readBytes(n)
        if len(b) != n: raise Exception('Binary_FromSoftware: truncated')
        return int.from_bytes(b, 'big' if big else 'little', signed=signed)

    @staticmethod
    def reverseBits(value: int) -> int:
        return (
            ((value & 0b00000001) << 7) |
            ((value & 0b00000010) << 5) |
            ((value & 0b00000100) << 3) |
            ((value & 0b00001000) << 1) |
            ((value & 0b00010000) >> 1) |
            ((value & 0b00100000) >> 3) |
            ((value & 0b01000000) >> 5) |
            ((value & 0b10000000) >> 7)) & 0xFF

    @staticmethod
    def readFormat(raw: int, bitBig: bool) -> int:
        logical = bitBig or ((raw & 1) != 0 and (raw & 0b10000000) == 0)
        return raw if logical else Binary_FromSoftware.reverseBits(raw)

    @classmethod
    def headerSizeOf(cls, fmt: int) -> int:
        return 0x10 + (8 if fmt & cls.LongOffsets else 4) + (8 if fmt & cls.Compression else 0) + (4 if fmt & cls.Ids else 0) + (4 if fmt & (cls.Names1 | cls.Names2) else 0) + (8 if fmt == cls.Names1 else 0)

#endregion
