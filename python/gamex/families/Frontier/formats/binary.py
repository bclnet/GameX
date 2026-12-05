# FRES .ovl. read lists the file table. readData returns that file's buffers.
from __future__ import annotations
import os, struct, zlib
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

_SIG_A = 1065336831
_SIG_B = 16909320

#region Binary_Frontier

# Binary_Frontier
class Binary_Frontier(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        magic = bytes(r.readBytes(4))
        if magic != b'FRES': raise Exception(f'Binary_Frontier: unknown magic {int.from_bytes(magic, "little"):08X}')
        r.skip(1)
        version = r.readByte()
        if r.readByte() != 0: raise Exception('Binary_Frontier: bitswap')
        r.skip(1)
        user = r.readUInt32()
        comp = (user >> 7) & 7
        djb = (user >> 14) & 1
        r.skip(4)
        lenNames = r.readUInt32()
        r.skip(4)
        numAux = r.readUInt32()
        numInc = r.readUInt16()
        numMimes = r.readUInt16()
        numFiles = r.readUInt32()
        r.skip(4)
        numDeps = r.readUInt32()
        numArch = r.readUInt32()
        r.skip(16)
        numStreams = r.readUInt32()
        r.skip(12)
        lenArch = r.readUInt32()
        r.skip(8)
        numTrip = r.readUInt32()
        r.skip(48)
        names = self._take(r, lenNames)
        # The extra name pad is version 15. Version 14 is not aligned and has no pad.
        if version == 15: r.skip((8 - (lenNames % 8)) % 8)
        mimeSize = 32 if version >= 20 else 24
        exts = []
        for _ in range(numMimes):
            off = r.readUInt32()
            r.skip(mimeSize - 4)
            exts.append(self._ext(names, off))
        if version >= 20:
            trip = numTrip * 3
            r.skip(trip + (4 - (trip % 4)) % 4)
        # Version 14's count includes one slot that is not a FileEntry.
        if version < 15:
            r.skip((8 - (r.tell() % 8)) % 8)
            if numFiles: numFiles -= 1
        files = []
        for i in range(numFiles):
            off = r.readUInt32()
            fhash = r.readUInt32()
            r.skip(2)
            exti = r.readUInt16()
            if exti >= len(exts): raise Exception('Binary_Frontier: extension')
            base = self._z(names, off).replace('"', '')
            ext = exts[exti]
            files.append(FileSource(path=f'{base}.{ext}' if ext else base, id=i, hash=fhash))
        archNames = self._take(r, lenArch)
        archives = []
        for _ in range(numArch):
            name = self._z(archNames, r.readUInt32())
            r.skip(8)
            pools = r.readUInt32()
            datas = r.readUInt16()
            groups = r.readUInt16()
            bgroups = r.readUInt32()
            buffers = r.readUInt32()
            frags = r.readUInt32()
            roots = r.readUInt32()
            readStart = r.readUInt32()
            r.skip(4)
            compSize = r.readUInt32()
            r.skip(8)
            r.skip(12)
            archives.append(_Arc(name, pools, groups, datas, bgroups, buffers, frags, roots, readStart, compSize))
        r.skip(numInc * 4 + numDeps * 20 + numAux * 12 + numStreams * 12)
        if version >= 15: r.skip(numArch * 8)
        source.files = files
        source.tag = _Ovl(version, comp, djb, r.tell(), archives)

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        header: _Ovl = source.tag
        if header is None or file is None: return BytesIO()
        out = bytearray()
        for arc in header.archives:
            if arc.buffers == 0 or arc.datas == 0: continue
            raw = self._raw(source, r, header, arc)
            out += self._fileBytes(raw, header.version, arc, file.id, file.hash, header.djb)
        return BytesIO(out)

    def _raw(self, source: BinaryArchive, r: BinaryReader, header: _Ovl, arc: _Arc) -> bytes:
        if arc.raw is None:
            blob = self._slice(source, r, header, arc)
            if header.comp == 0: arc.raw = blob
            elif header.comp == 1: arc.raw = zlib.decompress(blob)
            elif header.comp == 4: raise NotImplementedError('Oodle')
            else: raise Exception(f'Binary_Frontier: compression {header.comp}')
        return arc.raw

    def _slice(self, source: BinaryArchive, r: BinaryReader, header: _Ovl, arc: _Arc) -> bytes:
        if arc.name == 'STATIC':
            r.seek(header.eof)
            return self._take(r, arc.compSize)
        base, _ = os.path.splitext(source.binPath or '')
        path = f'{base}.ovs.{arc.name.lower()}' if header.djb else f'{base}.ovs'
        with open(path, 'rb') as f:
            f.seek(arc.readStart)
            blob = f.read(arc.compSize)
        if len(blob) != arc.compSize: raise Exception('Binary_Frontier: truncated')
        return blob

    def _fileBytes(self, raw: bytes, version: int, arc: _Arc, fileId: int, fileHash: int, djb: int) -> bytes:
        at = arc.groups * 4
        for _ in range(arc.pools):
            at += 32 if version >= 19 else 24
        dataSize = 32 if version >= 19 else 24
        datas = []
        for _ in range(arc.datas):
            datas.append((self._u32(raw, at), self._u16(raw, at + (10 if version >= 19 else 6)), []))
            at += dataSize
        bufs = []
        for _ in range(arc.buffers):
            if version >= 20: bufs.append((self._u32(raw, at), self._u32(raw, at + 4)))
            else: bufs.append((self._u32(raw, at + 4), self._u32(raw, at)))
            at += 8
        groups = []
        for _ in range(arc.bgroups):
            groups.append((self._u32(raw, at), self._u32(raw, at + 4), self._u32(raw, at + 24), self._u32(raw, at + 28)))
            at += 32
        at += arc.roots * (16 if version >= 19 else 12) + arc.frags * 16
        setCount = self._u32(raw, at)
        assetCount = self._u32(raw, at + 4)
        if self._u32(raw, at + 8) != _SIG_A or self._u32(raw, at + 12) != _SIG_B: raise Exception('Binary_Frontier: bad set')
        at += 16 + setCount * (12 if version >= 19 else 8) + assetCount * (24 if version >= 19 else 16)
        # Pool structs were skipped above. Their data sizes sit at the front of each struct.
        poolAt = arc.groups * 4
        for _ in range(arc.pools):
            at += self._u32(raw, poolAt + (8 if version >= 17 else 0))
            poolAt += 32 if version >= 19 else 24
        io = self._io(version, datas, bufs, groups)
        key = fileHash if djb else fileId
        parts = []
        for size, owner in io:
            if owner == key: parts.append(raw[at:at + size])
            at += size
        return b''.join(parts)

    def _io(self, version: int, datas: list, bufs: list, groups: list) -> list:
        if version >= 20:
            io = []
            for off, count, dataOff, dataCount in groups:
                for bi in range(off, off + count):
                    size, bhash = bufs[bi]
                    owner = None
                    for i in range(dataOff, dataOff + dataCount):
                        if bhash == datas[i][0]:
                            owner = datas[i][0]
                            break
                    if owner is None: raise Exception('Binary_Frontier: buffer')
                    io.append((size, owner))
            return io
        i = 0
        owned = []
        for _, bcount, _ in datas:
            owned.append(bufs[i:i + bcount])
            i += bcount
        if i != len(bufs): raise Exception('Binary_Frontier: buffer')
        maxb = max((len(z) for z in owned), default=0)
        io = []
        for k in range(maxb):
            for di, row in enumerate(owned):
                if k < len(row): io.append((row[k][0], datas[di][0]))
        return io

    @staticmethod
    def _take(r: BinaryReader, n: int) -> bytes:
        buf = bytes(r.readBytes(n))
        if len(buf) != n: raise Exception('Binary_Frontier: truncated')
        return buf

    @staticmethod
    def _z(buf: bytes, off: int) -> str:
        if off < 0 or off >= len(buf): raise Exception('Binary_Frontier: name')
        end = buf.find(b'\x00', off)
        if end < 0: end = len(buf)
        return buf[off:end].decode('utf-8', 'replace')

    def _ext(self, buf: bytes, off: int) -> str:
        name = self._z(buf, off)
        return name.split(':')[-1] if name else ''

    @staticmethod
    def _u32(b: bytes, o: int) -> int: return struct.unpack_from('<I', b, o)[0]

    @staticmethod
    def _u16(b: bytes, o: int) -> int: return struct.unpack_from('<H', b, o)[0]

class _Ovl:
    def __init__(self, version: int, comp: int, djb: int, eof: int, archives: list):
        self.version = version
        self.comp = comp
        self.djb = djb
        self.eof = eof
        self.archives = archives

class _Arc:
    def __init__(self, name: str, pools: int, groups: int, datas: int, bgroups: int, buffers: int, frags: int, roots: int, readStart: int, compSize: int):
        self.name = name
        self.pools = pools
        self.groups = groups
        self.datas = datas
        self.bgroups = bgroups
        self.buffers = buffers
        self.frags = frags
        self.roots = roots
        self.readStart = readStart
        self.compSize = compSize
        self.raw = None

#endregion
