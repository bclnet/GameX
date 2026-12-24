# Cobra OVL. Magic FRES, 144-byte header, then names, mimes, file entries, and archive streams.
# user_version selects the codec. STATIC follows the tables. Any other archive is a sibling .ovs.
from __future__ import annotations
import os, zlib
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

_SIG_A = 1065336831
_SIG_B = 16909320

#region Binary_Frontier

# Binary_Frontier
class Binary_Frontier(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.files = self.load(source, r, -1)[0]

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        if file.compressed != 0 and file.compressed != 1:
            raise Exception('Binary_Frontier: Oodle' if file.compressed == 4 else f'Binary_Frontier: codec {file.compressed}')
        return BytesIO(self.load(source, r, file.id)[1])

    def load(self, source: BinaryArchive, r: BinaryReader, only: int) -> tuple[list, bytes]:
        r.seek(0)
        if r.length < 4: raise Exception('Binary_Frontier: unknown magic')
        head = bytes(r.readBytes(144))
        if len(head) < 4 or head[0] != ord('F') or head[1] != ord('R') or head[2] != ord('E') or head[3] != ord('S'):
            raise Exception('Binary_Frontier: unknown magic' if len(head) < 4 else f'Binary_Frontier: unknown magic {self.u32(head, 0):08X}')
        if len(head) < 144: raise self.bad()
        version = head[5]
        user = self.u32(head, 8)
        codec = (user >> 7) & 7
        djb = ((user >> 14) & 1) != 0
        lenNames = self.fit(self.u32(head, 16))
        numAux = self.u32(head, 24)
        numIncluded = self.u16(head, 28)
        numMimes = self.u16(head, 30)
        numFiles = self.fit(self.u32(head, 32))
        numDeps = self.u32(head, 40)
        numArchives = self.fit(self.u32(head, 44))
        numStreams = self.u32(head, 64)
        lenArchiveNames = self.fit(self.u32(head, 80))
        numTriplets = self.u32(head, 92)

        names = self.take(r, lenNames)
        mimeBytes = 16 if version < 15 else 24 if version < 20 else 32
        exts = [''] * numMimes
        for i in range(numMimes):
            off = r.readUInt32()
            self.skip(r, mimeBytes - 4)
            exts[i] = self.ext(self.z(names, off))
        if version >= 20:
            n = numTriplets * 3
            self.skip(r, n + (4 - n % 4) % 4)
        files = []
        extHash = [0] * numFiles
        map_ = {} if djb else None
        for i in range(numFiles):
            nameOff = r.readUInt32()
            hash = r.readUInt32()
            r.readByte()
            r.readByte()
            extIndex = r.readUInt16()
            if extIndex >= len(exts): raise self.bad()
            ext = exts[extIndex]
            path = self.z(names, nameOff) if len(ext) == 0 else self.z(names, nameOff) + '.' + ext
            path = path.replace('"', '')
            extHash[i] = self.djb(ext)
            files.append(FileSource(id=i, path=path, hash=hash, compressed=codec, fileSize=0))
            if djb:
                key = (hash << 32) | extHash[i]
                if key not in map_: map_[key] = i
        archiveNames = self.take(r, lenArchiveNames)
        arcs = [None] * numArchives
        for i in range(numArchives):
            b = self.take(r, 68)
            name = self.z(archiveNames, self.u32(b, 0))
            arcs[i] = _Arc(name, name == 'STATIC', self.fit(self.u32(b, 12)), self.u16(b, 16), self.u16(b, 18), self.fit(self.u32(b, 20)), self.fit(self.u32(b, 24)), self.fit(self.u32(b, 28)), self.fit(self.u32(b, 32)), self.u32(b, 36), self.fit(self.u32(b, 44)))
        tail = numIncluded * 4 + numAux * 12 + numDeps * 20 + numStreams * 12
        if version >= 15: tail += numArchives * 8
        self.skip(r, tail)
        eof = r.tell()
        bytes_ = b''
        if codec != 0 and codec != 1: return files, bytes_

        claimed = [False] * numFiles
        bodies = [None] * numArchives
        for a in range(numArchives):
            arc = arcs[a]
            if arc.comp == 0: continue
            if arc.static:
                r.seek(eof)
                packed = self.take(r, arc.comp)
            else:
                stem = os.path.splitext(source.binPath or '')[0]
                side = stem + '.ovs.' + arc.name.lower() if djb else stem + '.ovs'
                stream = source.vfx.open(side, None) if source.vfx is not None else None
                if stream is None: raise FileNotFoundError(side)
                try:
                    length = stream.seek(0, os.SEEK_END)
                    if arc.readStart > length: raise self.bad()
                    stream.seek(arc.readStart, os.SEEK_SET)
                    packed = self.readAll(stream, arc.comp)
                finally:
                    stream.close()
            raw = self.inflate(packed) if codec == 1 else packed
            bodies[a] = self.walk(raw, version, arc, files, djb, map_, claimed)
        ms = BytesIO() if only >= 0 else None
        for a in range(numArchives):
            if bodies[a] is not None: bodies[a].write(files, only, ms, True, claimed)
        for a in range(numArchives):
            if bodies[a] is not None: bodies[a].write(files, only, ms, False, claimed)
        bytes_ = ms.getvalue() if ms is not None else b''
        return files, bytes_

    @staticmethod
    def index(files: list, djb: bool, map_: dict, hash: int, ext: int) -> int:
        if not djb: return hash if hash < len(files) else -1
        return map_.get((hash << 32) | ext, -1)

    def walk(self, raw: bytes, version: int, arc: '_Arc', files: list, djb: bool, map_: dict, claimed: list) -> '_Body':
        cur = _Cur(raw)
        cur.skip(arc.poolGroups * 4)
        poolBytes = 32 if version >= 19 else 24 if version >= 17 else 24 if version >= 15 else 20
        sizeAt = 8 if version >= 17 else 0
        poolSize = [0] * arc.pools
        poolOff = [0] * arc.pools
        acc = 0
        for i in range(arc.pools):
            poolSize[i] = self.u32(raw, cur.p + sizeAt)
            poolOff[i] = acc
            acc = (acc + poolSize[i]) & 0xFFFFFFFF
            cur.skip(poolBytes)
        dataBytes = 32 if version >= 19 else 24
        bufAt = 10 if version >= 19 else 6
        datas = [_Data() for _ in range(arc.datas)]
        for i in range(arc.datas):
            datas[i].hash = cur.u32()
            datas[i].ext = cur.u32() if version >= 19 else 0
            cur.skip(bufAt - (8 if version >= 19 else 4))
            datas[i].count = cur.u16()
            cur.skip(dataBytes - (bufAt + 2))
            datas[i].first = -1
        buffers = [_Buf() for _ in range(arc.buffers)]
        for i in range(arc.buffers):
            if version >= 20: buffers[i].size = self.fit(cur.u32()); buffers[i].hash = cur.u32()
            else: cur.u32(); buffers[i].size = self.fit(cur.u32())
        groups = [_Group() for _ in range(arc.bufferGroups)]
        for i in range(arc.bufferGroups):
            groups[i].bufferOffset = self.fit(cur.u32())
            groups[i].bufferCount = self.fit(cur.u32())
            cur.u32()
            cur.u32()
            cur.skip(8)
            groups[i].dataOffset = self.fit(cur.u32())
            groups[i].dataCount = self.fit(cur.u32())
        roots = [_Root() for _ in range(arc.roots)]
        for i in range(arc.roots):
            roots[i].hash = cur.u32()
            roots[i].ext = cur.u32() if version >= 19 else 0
            roots[i].pool = cur.i32()
            roots[i].offset = cur.u32()
            roots[i].file = self.index(files, djb, map_, roots[i].hash, roots[i].ext)
        cur.skip(arc.fragments * 16)
        setCount = self.fit(self.u32(raw, cur.p))
        assetCount = self.fit(self.u32(raw, cur.p + 4))
        if self.u32(raw, cur.p + 8) != _SIG_A or self.u32(raw, cur.p + 12) != _SIG_B: raise self.bad()
        cur.skip(16)
        cur.skip(setCount * (12 if version >= 19 else 8))
        cur.skip(assetCount * (24 if version >= 19 else 16))
        poolStart = cur.p
        payload = poolStart + acc
        if payload > len(raw): raise self.bad()
        chunks = [None] * len(files)
        if version >= 20:
            cursor = payload
            for i in range(len(buffers)):
                buffers[i].at = cursor
                cursor += buffers[i].size
                if cursor > len(raw): raise self.bad()
            if len(groups) == 0:
                for i in range(len(buffers)): self.push(chunks, claimed, self.indexHash(files, djb, buffers[i].hash), buffers[i].at, buffers[i].size)
            else:
                for g in groups:
                    if g.bufferOffset + g.bufferCount > len(buffers) or g.dataOffset + g.dataCount > len(datas): raise self.bad()
                    for b in range(g.bufferCount):
                        buf = buffers[g.bufferOffset + b]
                        found = False
                        for d in range(g.dataCount):
                            data = datas[g.dataOffset + d]
                            if buf.hash != data.hash: continue
                            self.push(chunks, claimed, self.index(files, djb, map_, data.hash, data.ext), buf.at, buf.size)
                            found = True
                            break
                        if not found: raise self.bad()
        else:
            attached = 0
            max_ = 0
            for i in range(len(datas)):
                datas[i].first = attached
                attached += datas[i].count
                if datas[i].count > max_: max_ = datas[i].count
            if attached != len(buffers): raise self.bad()
            cursor = payload
            for k in range(max_):
                for d in range(len(datas)):
                    if k >= datas[d].count: continue
                    b = datas[d].first + k
                    buffers[b].at = cursor
                    cursor += buffers[b].size
                    if cursor > len(raw): raise self.bad()
            for d in range(len(datas)):
                index = self.index(files, djb, map_, datas[d].hash, datas[d].ext)
                if index < 0: continue
                claimed[index] = True
                for k in range(datas[d].count):
                    b = buffers[datas[d].first + k]
                    if chunks[index] is None: chunks[index] = []
                    chunks[index].append((b.at, b.size))
        return _Body(raw, poolStart, poolOff, poolSize, roots, chunks)

    @staticmethod
    def indexHash(files: list, djb: bool, hash: int) -> int:
        if not djb: return hash if hash < len(files) else -1
        for i in range(len(files)):
            if files[i].hash == hash: return i
        return -1

    @staticmethod
    def push(chunks: list, claimed: list, index: int, at: int, size: int) -> None:
        if index < 0 or index >= len(claimed): return
        claimed[index] = True
        if size <= 0: return
        if chunks[index] is None: chunks[index] = []
        chunks[index].append((at, size))

    @staticmethod
    def inflate(packed: bytes) -> bytes:
        return zlib.decompress(packed)

    def readAll(self, s, n: int) -> bytes:
        b = bytearray()
        while len(b) < n:
            k = s.read(n - len(b))
            if not k: raise self.bad()
            b += k
        return bytes(b)

    @staticmethod
    def z(buf: bytes, off: int) -> str:
        if off >= len(buf): return ''
        n = off
        while n < len(buf) and buf[n] != 0: n += 1
        return ''.join(chr(c) if c < 128 else '?' for c in buf[off:n])

    @staticmethod
    def ext(mime: str) -> str:
        if len(mime) == 0: return ''
        i = mime.rfind(':')
        return mime if i < 0 else mime[i + 1:]

    @staticmethod
    def djb(s: str) -> int:
        h = 5381
        for ch in s: h = ((h * 33) + ord(ch)) & 0xFFFFFFFF
        return h

    def u32(self, b: bytes, o: int) -> int:
        if o < 0 or o > len(b) - 4: raise self.bad()
        return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)

    @staticmethod
    def u16(b: bytes, o: int) -> int:
        return b[o] | (b[o + 1] << 8)

    def fit(self, n: int) -> int:
        if n > 0x7FFFFFFF: raise self.bad()
        return n

    def skip(self, r: BinaryReader, n: int) -> None:
        if n < 0 or n > r.length - r.tell(): raise self.bad()
        r.skip(n)

    def take(self, r: BinaryReader, n: int) -> bytes:
        if n < 0: raise self.bad()
        b = bytes(r.readBytes(n))
        if len(b) != n: raise self.bad()
        return b

    @staticmethod
    def bad() -> Exception:
        return Exception('Binary_Frontier: bad archive')

    def emit(self, files: list, only: int, ms: BytesIO, index: int, src: bytes, at: int, len_: int) -> None:
        if index < 0 or index >= len(files) or len_ <= 0: return
        if at < 0 or at > len(src) - len_: raise self.bad()
        if only < 0: files[index].fileSize += len_
        elif index == only: ms.write(src[at:at + len_])

class _Arc:
    def __init__(self, name: str, static: bool, pools: int, datas: int, poolGroups: int, bufferGroups: int, buffers: int, fragments: int, roots: int, readStart: int, comp: int):
        self.name = name
        self.static = static
        self.pools = pools
        self.datas = datas
        self.poolGroups = poolGroups
        self.bufferGroups = bufferGroups
        self.buffers = buffers
        self.fragments = fragments
        self.roots = roots
        self.readStart = readStart
        self.comp = comp

class _Data:
    def __init__(self):
        self.hash = 0
        self.ext = 0
        self.count = 0
        self.first = -1

class _Buf:
    def __init__(self):
        self.size = 0
        self.at = 0
        self.hash = 0

class _Group:
    def __init__(self):
        self.bufferOffset = 0
        self.bufferCount = 0
        self.dataOffset = 0
        self.dataCount = 0

class _Root:
    def __init__(self):
        self.hash = 0
        self.ext = 0
        self.offset = 0
        self.pool = 0
        self.file = -1

class _Cur:
    def __init__(self, b: bytes):
        self.b = b
        self.p = 0
    def u32(self) -> int:
        v = Binary_Frontier().u32(self.b, self.p)
        self.p += 4
        return v
    def u16(self) -> int:
        if self.p < 0 or self.p > len(self.b) - 2: raise Binary_Frontier.bad()
        v = self.b[self.p] | (self.b[self.p + 1] << 8)
        self.p += 2
        return v
    def i32(self) -> int:
        v = self.u32()
        return v - 0x100000000 if v >= 0x80000000 else v
    def skip(self, n: int) -> None:
        if n < 0 or self.p > len(self.b) - n: raise Binary_Frontier.bad()
        self.p += n

class _Body:
    def __init__(self, raw: bytes, poolStart: int, poolOff: list, poolSize: list, roots: list, chunks: list):
        self.raw = raw
        self.poolStart = poolStart
        self.poolOff = poolOff
        self.poolSize = poolSize
        self.roots = roots
        self.chunks = chunks

    def write(self, files: list, only: int, ms: BytesIO, buffers: bool, claimed: list) -> None:
        emit = Binary_Frontier().emit
        if buffers:
            for i in range(len(self.chunks)):
                if self.chunks[i] is None: continue
                for c in self.chunks[i]: emit(files, only, ms, i, self.raw, c[0], c[1])
            return
        for i in range(len(self.roots)):
            root = self.roots[i]
            if root.pool < 0 or root.file < 0 or claimed[root.file]: continue
            if root.pool >= len(self.poolSize): raise Binary_Frontier.bad()
            end = self.poolSize[root.pool]
            for j in range(len(self.roots)):
                other = self.roots[j]
                if other.pool == root.pool and other.offset > root.offset and other.offset < end: end = other.offset
            if root.offset > end: raise Binary_Frontier.bad()
            len_ = end - root.offset
            at = self.poolStart + self.poolOff[root.pool] + root.offset
            if at > 0x7FFFFFFF: raise Binary_Frontier.bad()
            emit(files, only, ms, root.file, self.raw, at, len_)

#endregion
