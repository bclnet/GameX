from __future__ import annotations
import json, os
from io import BytesIO
from openx.core import BinaryReader, _pathExtension
from gamex import ArcBinaryT, BinaryArchive, FileSource, MetaInfo, MetaContent, IHaveMetaInfo
from gamex.families.Uncore.formats.binary import Binary_Zip
from gamex.families.Uncore.formats.compression import decompressZlib

#region Binary_Abc

# Binary_Abc
class Binary_Abc(IHaveMetaInfo):
    def __init__(self, r: BinaryReader):
        pass

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo('BinaryPak', items = [
            # MetaInfo(f'Type: {self.type}'),
        ])
    ]

#endregion

#region Binary_Dat

# Binary_Dat
class Binary_Dat(ArcBinaryT):
    ZipMagic = 0x04034B50

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        if r.length < 4: raise Exception('Binary_Dat: no sample')
        magic = r.readUInt32()
        if magic == self.ZipMagic:
            r.seek(0)
            return self.zipBinary(source.game).read(source, r, tag)
        raise Exception(f'Binary_Dat: unknown magic {magic:08X}')

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        return self.zipBinary(source.game).readData(source, r, file, option)

    @staticmethod
    def zipBinary(game) -> Binary_Zip: return Binary_Zip() if game.key is None else Binary_Zip(game.key)

#endregion

# POSIX ustar. MDK2 HD ships mdk2.tar. Each record is a 512-byte header.
# The name is ASCII at 0. A prefix at 345 is joined with a slash. The size is ASCII octal at 124.
# The payload follows, padded to 512. Type '0' is a file. A zero block ends the archive.

#region Binary_Tar

# Binary_Tar
class Binary_Tar(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        length = r.length
        if length < 512: raise Exception('Binary_Tar: no sample')
        files = []
        pos = 0
        while pos + 512 <= length:
            r.seek(pos)
            header = r.readBytes(512)
            if header == b'\x00' * 512: break
            if header[257:262] != b'ustar': raise Exception(f'Binary_Tar: unknown magic {int.from_bytes(header[257:261], "little"):08X}')
            size = self.octal(header)
            data = pos + 512
            typeflag = header[156]
            if typeflag in (ord('0'), 0):
                name = self.nameOf(header)
                if name: files.append(FileSource(path=name, offset=data, fileSize=size))
            pos = data + ((size + 511) & ~511)
        source.files = files

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)
        return BytesIO(r.readBytes(file.fileSize))

    @staticmethod
    def octal(header) -> int:
        s = header[124:136].split(b'\x00', 1)[0].strip()
        if not s: return 0
        try: return int(s, 8)
        except ValueError: raise Exception(f'Binary_Tar: unknown magic {int.from_bytes(header[124:128], "little"):08X}')

    @staticmethod
    def nameOf(header) -> str:
        prefix = Binary_Tar.cstring(header, 345, 155)
        name = Binary_Tar.cstring(header, 0, 100)
        return name if not prefix else prefix + '/' + name

    @staticmethod
    def cstring(header, start, n) -> str:
        raw = header[start:start + n].split(b'\x00', 1)[0]
        return raw.decode('ascii')

#endregion

# Snowblind is not a Beamdog engine, so getArcBinary does not select this reader.
#region Binary_Da2

# Binary_Da2
class Binary_Da2(ArcBinaryT):
    GobStride = 0x28
    LmpDaStride = 0x40
    LmpRefStride = 0x0C
    MaxFiles = 100000

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        if r.length < 4: raise Exception('Binary_Da2: no sample')
        ext = _pathExtension(source.binPath).lower()
        files = []
        if ext == '.gob': self.readGob(r, files)
        elif ext == '.lmp': self.readLmp(r, files)
        else: raise Exception(f'Binary_Da2: unknown magic {r.readUInt32():08X}')
        source.files = files

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)
        return BytesIO(r.readBytes(file.fileSize))

    def readGob(self, r: BinaryReader, files: list) -> None:
        length = r.length
        pos = 0
        rows = []
        while pos + self.GobStride <= length:
            r.seek(pos)
            rec = r.readBytes(self.GobStride)
            name = self.cString(rec, 0, 0x20)
            if len(name) == 0: break
            if rec[0] < 0x20 or rec[0] > 0x7E: raise Exception(f'Binary_Da2: unknown magic {int.from_bytes(rec[0:4], "little"):08X}')
            offset = int.from_bytes(rec[0x20:0x24], 'little')
            sizeField = int.from_bytes(rec[0x24:0x28], 'little')
            rows.append((name.replace('\\', '/'), offset, sizeField))
            pos += self.GobStride
        for i, (name, offset, sizeField) in enumerate(rows):
            size = sizeField if sizeField > 0 and offset + sizeField <= length else (rows[i + 1][1] if i + 1 < len(rows) else length) - offset
            if size < 0 or offset + size > length: raise Exception('Binary_Da2: bad gob entry')
            files.append(FileSource(path = name, offset = offset, fileSize = size))

    def readLmp(self, r: BinaryReader, files: list) -> None:
        length = r.length
        r.seek(0)
        count = r.readUInt32()
        if count == 0: return
        if count > self.MaxFiles: raise Exception(f'Binary_Da2: unknown magic {count:08X}')
        if self.tryDa(r, length, count, files): return
        files.clear()
        if self.tryRef(r, length, count, files): return
        raise Exception(f'Binary_Da2: unknown magic {count:08X}')

    def tryDa(self, r: BinaryReader, length: int, count: int, files: list) -> bool:
        header = 4
        if header + count * self.LmpDaStride > length: return False
        for _ in range(count):
            r.seek(header)
            rec = r.readBytes(self.LmpDaStride)
            if not self.hasCString(rec, 0, 0x38): return False
            name = self.cString(rec, 0, 0x38).replace('\\', '/')
            offset = int.from_bytes(rec[0x38:0x3C], 'little')
            size = int.from_bytes(rec[0x3C:0x40], 'little')
            if len(name) == 0 or offset + size > length: return False
            files.append(FileSource(path = name, offset = offset, fileSize = size))
            header += self.LmpDaStride
        return True

    def tryRef(self, r: BinaryReader, length: int, count: int, files: list) -> bool:
        header = 4
        if header + count * self.LmpRefStride > length: return False
        rows = []
        for _ in range(count):
            r.seek(header)
            strOff = r.readUInt32(); offset = r.readUInt32(); size = r.readUInt32()
            if strOff >= length or offset + size > length: return False
            rows.append((strOff, offset, size))
            header += self.LmpRefStride
        for strOff, offset, size in rows:
            r.seek(strOff)
            name = self.readCString(r, length - strOff).replace('\\', '/')
            if len(name) == 0: return False
            files.append(FileSource(path = name, offset = offset, fileSize = size))
        return True

    @staticmethod
    def hasCString(rec: bytes, start: int, max: int) -> bool:
        for i in range(max):
            b = rec[start + i]
            if b == 0: return True
            if b < 0x20 or b > 0x7E: return False
        return False

    @staticmethod
    def cString(rec: bytes, start: int, max: int) -> str:
        n = 0
        while n < max and rec[start + n] != 0: n += 1
        return rec[start:start + n].decode('ascii')

    @staticmethod
    def readCString(r: BinaryReader, max: int) -> str:
        raw = bytearray()
        for _ in range(max):
            b = r.readByte()
            if b == 0: break
            raw.append(b)
        return raw.decode('ascii')

#endregion

# Electron asar. A size pickle stores 4, then the header pickle size. That pickle is a string of header JSON.
# File bytes start at 8 + that size. A file's offset is inside the payload. Directories nest under "files".
# Unpacked entries and links are not in the archive.

#region Binary_Asar

# Binary_Asar
class Binary_Asar(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        if r.length < 8: raise Exception('Binary_Asar: no sample')
        pickle = r.readUInt32()
        if pickle != 4: raise Exception(f'Binary_Asar: unknown magic {pickle:08X}')
        headerSize = r.readUInt32()
        payload = r.readUInt32()
        jsonLen = r.readUInt32()
        if payload < 4 or 8 + jsonLen > headerSize: raise Exception(f'Binary_Asar: unknown magic {headerSize:08X}')
        text = bytes(r.readBytes(jsonLen)).decode('utf-8')
        doc = json.loads(text)
        root = doc.get('files') if isinstance(doc, dict) else None
        if not isinstance(root, dict): raise Exception('Binary_Asar: unknown magic')
        files = []
        self.walk(root, '', 8 + headerSize, files)
        source.files = files

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)
        return BytesIO(r.readBytes(file.fileSize))

    def walk(self, directory: dict, prefix: str, data: int, files: list) -> None:
        for name, node in directory.items():
            path = name if len(prefix) == 0 else prefix + '/' + name
            if not isinstance(node, dict): continue
            nested = node.get('files')
            if isinstance(nested, dict):
                self.walk(nested, path, data, files)
                continue
            if node.get('unpacked') is True: continue
            if 'link' in node: continue
            if 'size' not in node or 'offset' not in node: continue
            size = int(node['size'])
            offset = int(node['offset'])
            files.append(FileSource(path = path, offset = data + offset, fileSize = size))

#endregion

#region Binary_Mod

# MDK2 model. Version 2002 or 2102, kind 82. A material is 140 bytes.
# A vertex is 40 bytes, position at 0 and uv at 28. Indices are uint16.
class Binary_Mod(IHaveMetaInfo):
    Kind = 82

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s):
        mod = Binary_Mod(r)
        mod.fixTexturePaths(s)
        return mod

    def __init__(self, r: BinaryReader):
        pos = r.f.tell()
        r.f.seek(0, 2)
        length = r.f.tell()
        r.f.seek(pos)
        self.version = r.readInt32()
        kind = r.readInt32()
        if (self.version != 2002 and self.version != 2102) or kind != Binary_Mod.Kind:
            raise Exception(f'Binary_Mod: version {self.version} kind {kind}')
        for _ in range(5): r.readInt32()
        nMat = r.readInt32()
        nVert = r.readInt32()
        nIdx = r.readInt32()
        for _ in range(4): r.readInt32()
        offs = [r.readInt32() for _ in range(12)]
        if nMat < 0 or nVert < 0 or nIdx < 0: raise Exception('Binary_Mod: truncated')
        def need(at, n):
            if n == 0: return
            if at < 0 or n < 0 or at + n > length: raise Exception('Binary_Mod: truncated')
        need(offs[0], 140 * nMat)
        need(offs[6], 40 * nVert)
        need(offs[7], 2 * nIdx)
        self.materials = []
        self.textures = []
        counts = []
        if nMat > 0:
            r.seek(offs[0])
            for _ in range(nMat):
                rec = bytes(r.readBytes(140))
                if len(rec) != 140: raise Exception('Binary_Mod: truncated')
                name = _modCString(rec)
                self.materials.append(name)
                self.textures.append((name + '.dds') if name else '')
                counts.append(int.from_bytes(rec[120:122], 'little'))
        self.positions = []
        self.uvs = []
        if nVert > 0:
            r.seek(offs[6])
            for _ in range(nVert):
                x = r.readSingle(); y = r.readSingle(); z = r.readSingle()
                r.readBytes(16)
                u = r.readSingle(); v = r.readSingle()
                r.readBytes(4)
                self.positions.append((x, y, z))
                self.uvs.append((u, v))
        self.indices = []
        if nIdx > 0:
            r.seek(offs[7])
            for _ in range(nIdx):
                ix = r.readUInt16()
                if ix >= nVert: raise Exception('Binary_Mod: index')
                self.indices.append(ix)
        total = sum(counts)
        if nMat > 0 and total == nIdx:
            self.ranges = []
            cursor = 0
            for c in counts:
                self.ranges.append((cursor, c))
                cursor += c
        elif nIdx > 0: self.ranges = [(0, nIdx)]
        else: self.ranges = []

    def fixTexturePaths(self, source):
        if source is None or self.materials is None: return
        arcName = getattr(source, 'name', None) or ''
        for i, stem in enumerate(self.materials):
            stem = stem or ''
            hit = None
            if stem:
                for candidate in _modCandidates(stem):
                    if source.contains(candidate):
                        hit = candidate
                        break
            if hit and arcName: self.textures[i] = arcName + ':' + hit
            elif hit: self.textures[i] = hit
            elif stem: self.textures[i] = stem + '.dds'
            else: self.textures[i] = ''

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        name = os.path.splitext(os.path.basename(file.path))[0] if file is not None else 'mod'
        return [
            MetaInfo(None, MetaContent(type = 'Object', name = name, value = self)),
            MetaInfo('Binary_Mod', items = [
                MetaInfo(f'Version: {self.version}'),
                MetaInfo(f'Vertices: {len(self.positions)}'),
                MetaInfo(f'Triangles: {len(self.indices) // 3}'),
                MetaInfo(f'Materials: {len(self.materials)}'),
            ]),
        ]

def _modCandidates(stem: str):
    yield stem + '.dds'
    lower = stem.lower()
    if stem != lower: yield lower + '.dds'
    yield lower + '_d.dds'
    yield lower + '.png'

def _modCString(rec) -> str:
    n = 0
    while n < len(rec) and n < 40 and rec[n] != 0: n += 1
    return ''.join(chr(b) if b < 128 else '?' for b in rec[:n])

#endregion

#region Binary_XXX

# Binary_XXX
class Binary_XXX(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.files = []

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        raise NotImplementedError()

#endregion

def _sampleMod() -> bytes:
    import struct
    b = bytearray()
    def i32(v): b.extend(struct.pack('<i', v))
    def f32(v): b.extend(struct.pack('<f', v))
    def u16(v): b.extend(struct.pack('<H', v))
    i32(2002); i32(82)
    for _ in range(5): i32(0)
    i32(1); i32(4); i32(6)
    for _ in range(4): i32(0)
    mat = 104
    vert = mat + 140
    idx = vert + 160
    i32(mat)
    for _ in range(5): i32(-1)
    i32(vert); i32(idx); i32(idx + 12)
    for _ in range(3): i32(-1)
    rec = bytearray(140)
    rec[0:4] = b'QUAD'
    rec[120:122] = (6).to_bytes(2, 'little')
    b.extend(rec)
    for i, (x, y, z) in enumerate(((-1, 0, 0), (1, 0, 0), (1, 1, 0), (-1, 1, 0))):
        f32(x); f32(y); f32(z)
        b.extend(bytes(16))
        f32(float(i)); f32(0)
        b.extend(bytes([0, 0, 0, 255]))
    for ix in (0, 1, 2, 0, 2, 3): u16(ix)
    return bytes(b)

def _checkMod() -> None:
    mod = Binary_Mod(BinaryReader(BytesIO(_sampleMod())))
    assert mod.version == 2002
    assert mod.materials == ['QUAD']
    assert len(mod.positions) == 4 and len(mod.indices) == 6
    assert mod.ranges == [(0, 6)]
    assert abs(mod.positions[0][0] + 1) < 1e-5

if __name__ == '__main__':
    _checkMod()
