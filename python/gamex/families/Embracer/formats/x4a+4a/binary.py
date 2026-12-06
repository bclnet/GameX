from __future__ import annotations
import os
from io import BytesIO
from gamex import ArcBinaryT, BinaryArchive, FileSource
from openx.core import BinaryReader

# Metro Exodus .vfx, version 3. Compression 1 is a run of LZ4 blocks: uint32 size (including
# this 8-byte header), uint32 raw size, then that many compressed bytes. A later block may
# match back into the bytes already written. Bit 8 marks a folder. A node nobody claims is a root.
# readData reads one entry from the sibling pak. It does not load the pak.

#region Binary_Vfx

# Binary_Vfx
class Binary_Vfx(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.files = self.list(r)

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        pak = file.tag
        if not isinstance(pak, str): raise Exception('Binary_Vfx: truncated')
        if file.offset < 0 or file.fileSize < 0 or file.packedSize < 0 or file.fileSize > 0x7FFFFFFF or file.packedSize > 0x7FFFFFFF: raise Exception('Binary_Vfx: truncated')
        fileSize = file.fileSize
        packedSize = file.packedSize
        pakStream = self.openPak(source, pak)
        try:
            if file.offset > pakStream.seek(0, 2): raise Exception('Binary_Vfx: truncated')
            pakStream.seek(file.offset)
            packed = self.readStream(pakStream, packedSize)
        finally:
            pakStream.close()
        body = packed if fileSize == packedSize else self.decode(packed, fileSize)
        return BytesIO(body)

    def list(self, r: BinaryReader) -> list:
        r.seek(0)
        version = self.u32(r)
        if version != 3: raise Exception(f'Binary_Vfx: unknown magic {version:08X}')
        compression = self.u32(r)
        if compression != 1: raise Exception(f'Binary_Vfx: unknown compression {compression}')
        self.readCString(r)
        self.readExact(r, 16)
        numPaks = self.u32(r)
        numNodes = self.u32(r)
        self.u32(r)
        if numPaks > 0x7FFFFFFF or numNodes > 0x7FFFFFFF: raise Exception('Binary_Vfx: truncated')
        paks = []
        for _ in range(numPaks):
            paks.append(self.readCString(r))
            levels = self.fit(self.u32(r))
            for _ in range(levels): self.readCString(r)
            self.u32(r)
        nodes = []
        for _ in range(numNodes):
            flags = self.u16(r)
            if flags & 8 == 0:
                nodes.append({
                    'folder': False,
                    'pak': self.u16(r),
                    'offset': self.u32(r),
                    'sizeU': self.u32(r),
                    'sizeC': self.u32(r),
                    'name': self.readXor(r),
                })
            else:
                nodes.append({
                    'folder': True,
                    'count': self.u16(r),
                    'first': self.fit(self.u32(r)),
                    'name': self.readXor(r),
                })
        child = [False] * len(nodes)
        for node in nodes:
            if not node['folder']: continue
            first = node['first']
            count = node['count']
            if first < 0 or first + count > len(nodes): raise Exception('Binary_Vfx: truncated')
            for n in range(count): child[first + n] = True
        files = []
        seen = [False] * len(nodes)
        def walk(index, prefix):
            if index < 0 or index >= len(nodes): raise Exception('Binary_Vfx: truncated')
            if seen[index]: return
            seen[index] = True
            node = nodes[index]
            if node['folder']:
                seg = node['name'].replace('\\', '/').strip('/')
                nxt = prefix if len(seg) == 0 else seg + '/' if len(prefix) == 0 else prefix + seg + '/'
                for n in range(node['count']): walk(node['first'] + n, nxt)
            else:
                if node['pak'] >= len(paks): raise Exception('Binary_Vfx: truncated')
                files.append(FileSource(
                    id=index,
                    path=prefix + node['name'].replace('\\', '/'),
                    offset=node['offset'],
                    fileSize=node['sizeU'],
                    packedSize=node['sizeC'],
                    compressed=0 if node['sizeU'] == node['sizeC'] else 1,
                    tag=paks[node['pak']],
                ))
        for i in range(len(nodes)):
            if not child[i]: walk(i, '')
        return files

    # The pak sits beside the index. An absolute path is opened as a file. The archive filesystem is the fallback.
    def openPak(self, source: BinaryArchive, pak: str):
        directory = os.path.dirname(source.binPath or '')
        side = pak if not directory else os.path.join(directory, pak)
        if os.path.isfile(side): return open(side, 'rb')
        if source.vfx is not None and source.vfx.fileExists(side):
            opened = source.vfx.open(side)
            if opened is not None: return opened
        if source.vfx is not None and source.vfx.fileExists(pak):
            opened = source.vfx.open(pak)
            if opened is not None: return opened
        raise FileNotFoundError(pak)

    def fit(self, value: int) -> int:
        if value > 0x7FFFFFFF: raise Exception('Binary_Vfx: truncated')
        return value

    def u16(self, r: BinaryReader) -> int:
        buf = self.readExact(r, 2)
        return buf[0] | (buf[1] << 8)

    def u32(self, r: BinaryReader) -> int:
        buf = self.readExact(r, 4)
        return buf[0] | (buf[1] << 8) | (buf[2] << 16) | (buf[3] << 24)

    def readExact(self, r: BinaryReader, n: int) -> bytes:
        buf = r.readBytes(n)
        if len(buf) != n: raise Exception('Binary_Vfx: truncated')
        return buf

    def readStream(self, stream, n: int) -> bytes:
        buf = bytearray()
        while len(buf) < n:
            got = stream.read(n - len(buf))
            if not got: raise Exception('Binary_Vfx: truncated')
            buf += got
        return bytes(buf)

    def readCString(self, r: BinaryReader) -> str:
        raw = bytearray()
        while True:
            b = self.readExact(r, 1)[0]
            if b == 0: break
            raw.append(b)
        return self.ascii(raw, len(raw))

    def readXor(self, r: BinaryReader) -> str:
        header = self.u16(r)
        length = header & 0xFF
        mask = header >> 8
        if length == 0: raise Exception('Binary_Vfx: truncated')
        raw = bytearray(self.readExact(r, length))
        n = length - 1
        for i in range(n): raw[i] ^= mask
        return self.ascii(raw, n)

    def ascii(self, raw, n: int) -> str:
        return ''.join(chr(raw[i]) if raw[i] < 128 else '?' for i in range(n))

    def decode(self, packed: bytes, fileSize: int) -> bytes:
        dst = bytearray(fileSize)
        p = 0
        filled = 0
        while filled < fileSize:
            if p + 8 > len(packed): raise Exception('Binary_Vfx: truncated')
            blockSize = packed[p] | (packed[p + 1] << 8) | (packed[p + 2] << 16) | (packed[p + 3] << 24)
            raw = packed[p + 4] | (packed[p + 5] << 8) | (packed[p + 6] << 16) | (packed[p + 7] << 24)
            if blockSize < 8 or blockSize > 0x7FFFFFFF or raw > 0x7FFFFFFF or filled + raw > fileSize: raise Exception('Binary_Vfx: lz4')
            payload = blockSize - 8
            if p + blockSize > len(packed): raise Exception('Binary_Vfx: truncated')
            used = self.lz4(packed, p + 8, payload, dst, filled, raw)
            if used != payload: raise Exception('Binary_Vfx: lz4')
            filled += raw
            p += blockSize
        if filled != fileSize or p != len(packed): raise Exception('Binary_Vfx: lz4')
        return bytes(dst)

    def lz4(self, src: bytes, srcAt: int, srcLen: int, dst: bytearray, dstAt: int, raw: int) -> int:
        i = srcAt
        srcEnd = srcAt + srcLen
        o = dstAt
        end = dstAt + raw
        while o < end:
            if i >= srcEnd: raise Exception('Binary_Vfx: lz4')
            token = src[i]
            i += 1
            lit = token >> 4
            if lit == 15:
                while True:
                    if i >= srcEnd: raise Exception('Binary_Vfx: lz4')
                    s = src[i]
                    i += 1
                    lit += s
                    if s != 255: break
            if lit < 0 or i + lit > srcEnd or o + lit > end: raise Exception('Binary_Vfx: lz4')
            dst[o:o + lit] = src[i:i + lit]
            i += lit
            o += lit
            if o == end: break
            if i + 2 > srcEnd: raise Exception('Binary_Vfx: lz4')
            offset = src[i] | (src[i + 1] << 8)
            i += 2
            if offset == 0 or offset > o: raise Exception('Binary_Vfx: lz4')
            match = (token & 0x0F) + 4
            if (token & 0x0F) == 15:
                while True:
                    if i >= srcEnd: raise Exception('Binary_Vfx: lz4')
                    s = src[i]
                    i += 1
                    match += s
                    if s != 255: break
            if match < 0 or o + match > end: raise Exception('Binary_Vfx: lz4')
            for _ in range(match):
                dst[o] = dst[o - offset]
                o += 1
        if o != end: raise Exception('Binary_Vfx: lz4')
        return i - srcAt

#endregion
