# PFH pack. List reads the index, not the body. Version-byte 0x40 is a PFH3 absolute offset.
# Flag 0x40 is a per-file timestamp. PFH5 does not skip the 20-byte extended header.
# An encrypted index and a compressed payload are not decoded.
from __future__ import annotations
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

_EXTENDED = 0x100
_ENCRYPTED_INDEX = 0x80
_TIMESTAMPS = 0x40
_COMPRESSED_DATA = 0x20
_ENCRYPTED_DATA = 0x10
_INDEX_MAX = 256 * 1024 * 1024

#region Binary_CreativeAssembly

# Binary_CreativeAssembly
class Binary_CreativeAssembly(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.files = self.load(r)

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        if file.flags: raise NotImplementedError('Binary_CreativeAssembly: encrypted')
        if file.compressed: raise NotImplementedError('Binary_CreativeAssembly: compressed')
        if file.offset < 0 or file.fileSize < 0 or file.fileSize > 0x7FFFFFFF: raise Exception('Binary_CreativeAssembly: truncated')
        n = file.fileSize
        if r.length - file.offset < n: raise Exception('Binary_CreativeAssembly: truncated')
        r.seek(file.offset)
        body = bytes(r.readBytes(n))
        if len(body) != n: raise Exception('Binary_CreativeAssembly: truncated')
        return BytesIO(body)

    def load(self, r: BinaryReader) -> list:
        r.seek(0)
        length = r.length
        if length < 4: raise Exception('Binary_CreativeAssembly: unknown magic')
        pre = bytes(r.readBytes(3))
        if pre == b'MFH':
            if length < 12: raise Exception('Binary_CreativeAssembly: truncated')
            r.seek(8)
        else: r.seek(0)
        if length - r.tell() < 8: raise Exception('Binary_CreativeAssembly: unknown magic')
        raw = bytes(r.readBytes(4))
        if len(raw) < 4 or raw[0:3] != b'PFH': raise Exception(self.magic(raw))
        version = raw[3] & 0x3F
        aligned = (raw[3] & 0x40) != 0 and version == ord('3')
        if version not in (ord('0'), ord('2'), ord('3'), ord('4'), ord('5'), ord('6')): raise Exception(self.magic(raw))
        bits = r.readUInt32() & ~15
        if length - r.tell() < 16: raise Exception('Binary_CreativeAssembly: truncated')
        packCount = r.readUInt32()
        packSize = r.readUInt32()
        fileCount = r.readUInt32()
        fileIndexSize = r.readUInt32()
        if version in (ord('2'), ord('3')):
            if length - r.tell() < 8: raise Exception('Binary_CreativeAssembly: truncated')
            r.readUInt64()
        elif version != ord('0'):
            if length - r.tell() < 4: raise Exception('Binary_CreativeAssembly: truncated')
            r.readUInt32()
            extra = 280 if version == ord('6') else 20 if version == ord('4') and (bits & _EXTENDED) != 0 else 0
            if extra:
                if length - r.tell() < extra: raise Exception('Binary_CreativeAssembly: truncated')
                r.skip(extra)
        if (bits & _ENCRYPTED_INDEX) != 0: raise NotImplementedError('Binary_CreativeAssembly: encrypted')
        if fileCount > 0x7FFFFFFF: raise Exception('Binary_CreativeAssembly: truncated')
        if (packCount != 0 and packCount > packSize) or (fileCount != 0 and fileCount > fileIndexSize): raise Exception('Binary_CreativeAssembly: truncated')
        indexLen = packSize + fileIndexSize
        if indexLen > _INDEX_MAX or r.tell() > length or indexLen > length - r.tell(): raise Exception('Binary_CreativeAssembly: truncated')
        index = bytes(r.readBytes(indexLen))
        if len(index) != indexLen: raise Exception('Binary_CreativeAssembly: truncated')
        dataStart = r.tell()
        p = 0
        files = []
        cursor = dataStart
        timestamps = (bits & _TIMESTAMPS) != 0
        compData = (bits & _COMPRESSED_DATA) != 0 and version == ord('3')
        encrypted = 1 if (bits & _ENCRYPTED_DATA) != 0 else 0

        def u32() -> int:
            nonlocal p
            if p + 4 > len(index): raise Exception('Binary_CreativeAssembly: truncated')
            v = int.from_bytes(index[p:p + 4], 'little')
            p += 4
            return v

        def u64() -> int:
            nonlocal p
            if p + 8 > len(index): raise Exception('Binary_CreativeAssembly: truncated')
            v = int.from_bytes(index[p:p + 8], 'little')
            p += 8
            return v

        def z() -> str:
            nonlocal p
            start = p
            while p < len(index) and index[p] != 0: p += 1
            if p >= len(index): raise Exception('Binary_CreativeAssembly: truncated')
            text = index[start:p].decode('utf-8', 'replace').replace('\\', '/')
            p += 1
            return text

        for _ in range(packCount): z()
        if p != packSize: raise Exception('Binary_CreativeAssembly: truncated')
        for i in range(fileCount):
            compressed = 0
            offset = u64() if aligned else cursor
            full = u32() if compData else 0
            size = u32()
            if timestamps and version != ord('0'):
                if version in (ord('2'), ord('3')): u64()
                else: u32()
            if version in (ord('5'), ord('6')):
                if p >= len(index): raise Exception('Binary_CreativeAssembly: truncated')
                compressed = 1 if index[p] != 0 else 0
                p += 1
            if compData and full != size: compressed = 1
            path = z()
            if not aligned: cursor += size
            end = offset + size
            if offset < 0 or end < offset or end > length: raise Exception('Binary_CreativeAssembly: truncated')
            files.append(FileSource(id=i, path=path, offset=offset, fileSize=size, packedSize=size, compressed=compressed, flags=encrypted))
        if p != len(index): raise Exception('Binary_CreativeAssembly: truncated')
        return files

    def magic(self, raw: bytes) -> str:
        if raw is None or len(raw) < 4: return 'Binary_CreativeAssembly: unknown magic'
        return f'Binary_CreativeAssembly: unknown magic {int.from_bytes(raw[:4], "little"):08X}'

#endregion
