import os, zlib, numpy as np
from pathlib import Path
from ctypes import c_ulong, c_ulonglong
from io import BytesIO
from openx.core import _pathExtension
from gamex import BinaryArchive, ArcBinaryT, FileSource, DesSer
from gamex.families.EA.Origin.formats.UO.binary import *
from gamex.families.Xbox.formats.binary import Binary_Xnb

# typedefs
class BinaryReader: pass
class FamilyGame: pass
class IFileSystem: pass

#region Binary_U8

# Binary_U8
class Binary_U8(ArcBinaryT):

    #region Factories

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> (object, callable):
        match source.path.lower():
            case _: pass

    #endregion

    #region Headers

    #endregion

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        pass
        
    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        pass

#endregion

#region Binary_U9

# Binary_U9
class Binary_U9(ArcBinaryT):
    #region Factories

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> (object, callable):
        match source.path.lower():
            case _: pass
            # case 'animdata.mul': return (0, Binary_Animdata.factory)
            # case _:
            #     match _pathExtension(source.path).lower():
            #         case '.anim': return (0, Binary_Anim.factory)
            #         case '.tex': return (0, Binary_Gump.factory)
            #         case _: (0, None)

    #endregion

    #region Headers

    #endregion

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        pass
        
    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        pass

#endregion

#region Binary_UO

# Binary_UO
class Binary_UO(ArcBinaryT):
    #region Factories

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> (object, callable):
        match source.path.lower():
            case 'animdata.mul': return (0, Binary_Animdata.factory)
            case 'fonts.mul': return (0, Binary_AsciiFont.factory)
            case 'bodyconv.def': return (0, Binary_BodyConverter.factory)
            case 'body.def': return (0, Binary_BodyTable.factory)
            case 'calibration.cfg': return (0, Binary_CalibrationInfo.factory)
            case 'gump.def': return (0, Binary_GumpDef.factory)
            case 'hues.mul': return (0, Binary_Hues.factory)
            case 'mobtypes.txt': return (0, Binary_MobType.factory)
            case x if x == 'multimap.rle' or x.startswith('facet'): return (0, Binary_MultiMap.factory)
            case 'music/digital/config.txt': return (0, Binary_MusicDef.factory)
            case 'radarcol.mul': return (0, Binary_RadarColor.factory)
            case 'skillgrp.mul': return (0, Binary_SkillGroups.factory)
            case 'speech.mul': return (0, Binary_SpeechList.factory)
            case 'tiledata.mul': return (0, Binary_TileData.factory)
            case x if x.startswith('cliloc'): return (0, Binary_StringTable.factory)
            case 'verdata.mul': return (0, Binary_Verdata.factory)
            # server
            case 'data/containers.cfg': return (0, ServerBinary_Container.factory)
            case 'data/bodytable.cfg': return (0, ServerBinary_BodyTable.factory)
            case _:
                match _pathExtension(source.path).lower():
                    case '.xnb': return (0, Binary_Xnb.factory)
                    case '.anim': return (0, Binary_Anim.factory)
                    case '.tex': return (0, Binary_Gump.factory)
                    case '.land': return (0, Binary_Land.factory)
                    case '.light': return (0, Binary_Light.factory)
                    case '.art': return (0, Binary_Art.factory)
                    case '.multi': return (0, Binary_Multi.factory)
                    case _: (0, None)

    #endregion

    #region Headers

    class IdxFile:
        _struct = ('<3i', 12)
        def __init__(self, t):
            (self.offset,
            self.fileSize,
            self.extra) = t

    class UopHeader:
        _struct = ('<i2q2i', 28)
        def __init__(self, t):
            (self.magic,
            self.versionSignature,
            self.nextBlock,
            self.blockCapacity,
            self.count) = t

    class UopRecord:
        _struct = ('<q3iQIh', 34)
        def __init__(self, t):
            (self.offset,
            self.headerLength,
            self.compressedLength,
            self.decompressedLength,
            self.hash,
            self.adler32,
            self.flag) = t
        @property
        def fileSize(self) -> int: return self.compressedLength if self.flag == 1 else self.decompressedLength

    #endregion

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object) -> None:
        if source.binPath.endswith('.uop'): self.readUop(source, r)
        else: self.readIdx(source, r)
        
    #region UOP

    UOP_MAGIC = 0x50594D

    def readUop(self, source: BinaryArchive, r: BinaryReader):
        name = Path(source.binPath).name
        def parse_():
            match name:
                case 'artLegacyMUL.uop': return ('.tga', 0x14000, 0x13FDC, False, lambda i: f'land/file{i:05x}.land' if i < 0x4000 else f'art/file{i:05x}.art')
                case 'gumpartLegacyMUL.uop': return (".tga", 0xFFFF, 0, True, lambda i: f'file{i:05x}.tex')
                case 'soundLegacyMUL.uop': return (".dat", 0xFFF, 0, False, lambda i: f'file{i:05x}.wav')
                # length < 0: count comes from the header. Hash is build/{stem}/{index:08}.dat.
                case x if x.startswith('map'): return ('.dat', -1, 0, False, lambda i: f'file{i:05x}.dat')
                case _: return (None, 0, 0, False, lambda i: f'file{i:05x}.dat')
        extension, length, idxLength, extra, pathFunc = parse_()
        uopPattern = Path(source.binPath).stem.lower()

        # read header
        header = r.readS(self.UopHeader)
        if header.magic != self.UOP_MAGIC: raise Exception('BAD MAGIC')
        isMap = length < 0
        if isMap: length = header.count if header.count >= 0 else 0

        # record count
        self.count = idxLength if idxLength > 0 else 0

        # find hashes
        hashes = {}
        for i in range(length): hashes[self.createUopHash(f'build/{uopPattern}/{i:08}{extension}'.encode('ascii'))] = i

        # load files
        files = [None] * length
        nextBlock = header.nextBlock
        r.seek(nextBlock)
        while True:
            filesCount = r.readInt32()
            nextBlock = r.readInt64()
            for i in range(filesCount):
                record = r.readS(self.UopRecord)
                if record.offset == 0 or record.hash not in hashes: continue
                idx = hashes[record.hash]
                if idx < 0 or idx > length: raise Exception('hashes dictionary and files collection have different count of entries!')
                file = files[idx] = FileSource(
                    id = idx,
                    path = pathFunc(idx),
                    offset = record.offset + record.headerLength,
                    fileSize = record.compressedLength if record.flag == 3 else record.fileSize)
                # Flag 3 is zlib then BWT (client 7.0.104+). Width and height sit in that payload.
                if record.flag == 3:
                    file.flags = 3
                    file.packedSize = record.compressedLength
                    file.tag = record.decompressedLength
                if isMap:
                    file.flags = record.flag
                    file.tag = record.decompressedLength
                # load extra
                if not extra or record.flag == 3: continue
                def peek_(z):
                    r.seek(file.offset)
                    extra = r.readBytes(8)
                    extra1 = ((extra[3] << 24) | (extra[2] << 16) | (extra[1] << 8) | extra[0]) & 0xffff
                    extra2 = ((extra[7] << 24) | (extra[6] << 16) | (extra[5] << 8) | extra[4]) & 0xffff
                    file.offset += 8
                    file.compressed = extra1 << 16 | extra2
                r.peek(peek_)
            if r.f.seek(nextBlock, os.SEEK_SET) == 0: break
        source.files = [s for s in files if s]

    @staticmethod
    def createUopHash2(s: str) -> int:
        eax = c_ulong(); ebx = c_ulong(); ecx = c_ulong(); edx = c_ulong()
        esi = c_ulong(); edi = c_ulong()
        length = len(s)
        ebx.value = edi.value = esi.value = length + 0xDEADBEEF
        for i in range(0, length, 12):
            if not (i + 12 < length): break
            edi.value = c_ulong((s[i + 7] << 24) | (s[i + 6] << 16) | (s[i + 5] << 8) | s[i + 4]).value + edi.value
            esi.value = c_ulong((s[i + 11] << 24) | (s[i + 10] << 16) | (s[i + 9] << 8) | s[i + 8]).value + esi.value
            edx.value = c_ulong((s[i + 3] << 24) | (s[i + 2] << 16) | (s[i + 1] << 8) | s[i]).value - esi.value
            edx.value = (edx.value + ebx.value) ^ (esi.value >> 28) ^ (esi.value << 4); esi.value += edi.value
            edi.value = (edi.value - edx.value) ^ (edx.value >> 26) ^ (edx.value << 6); edx.value += esi.value
            esi.value = (esi.value - edi.value) ^ (edi.value >> 24) ^ (edi.value << 8); edi.value += edx.value
            ebx.value = (edx.value - esi.value) ^ (esi.value >> 16) ^ (esi.value << 16); esi.value += edi.value
            edi.value = (edi.value - ebx.value) ^ (ebx.value >> 13) ^ (ebx.value << 19); ebx.value += esi.value
            esi.value = (esi.value - edi.value) ^ (edi.value >> 28) ^ (edi.value << 4); edi.value += ebx.value

        length2 = length - i
        if length2 > 0:
            if length2 >= 12: esi.value += s[i + 11] << 24
            if length2 >= 11: esi.value += s[i + 10] << 16
            if length2 >= 10: esi.value += s[i + 9] << 8
            if length2 >= 9: esi.value += s[i + 8]
            if length2 >= 8: edi.value += s[i + 7] << 24
            if length2 >= 7: edi.value += s[i + 6] << 16
            if length2 >= 6: edi.value += s[i + 5] << 8
            if length2 >= 5: edi.value += s[i + 4]
            if length2 >= 4: ebx.value += s[i + 3] << 24
            if length2 >= 3: ebx.value += s[i + 2] << 16
            if length2 >= 2: ebx.value += s[i + 1] << 8
            if length2 >= 1: ebx.value += s[i]
            esi.value = (esi.value ^ edi.value) - ((edi.value >> 18) ^ (edi.value << 14))
            ecx.value = (esi.value ^ ebx.value) - ((esi.value >> 21) ^ (esi.value << 11))
            edi.value = (edi.value ^ ecx.value) - ((ecx.value >> 7) ^ (ecx.value << 25))
            esi.value = (esi.value ^ edi.value) - ((edi.value >> 16) ^ (edi.value << 16))
            edx.value = (esi.value ^ ecx.value) - ((esi.value >> 28) ^ (esi.value << 4))
            edi.value = (edi.value ^ edx.value) - ((edx.value >> 18) ^ (edx.value << 14))
            eax.value = (esi.value ^ edi.value) - ((edi.value >> 8) ^ (edi.value << 24))
            return c_ulonglong(edi.value << 32).value | eax.value
        return c_ulonglong(esi << 32).value | eax.value

    @staticmethod
    def createUopHash(s: str) -> int:
        length = len(s)
        eax = ecx = edx = ebx = esi = edi = 0
        ebx = edi = esi = length + 0xDEADBEEF
        for i in range(0, length, 12):
            if not (i + 12 < length): break
            edi = ((((s[i + 7] << 24) | (s[i + 6] << 16) | (s[i + 5] << 8) | s[i + 4]) & 0xffffffff) + edi) & 0xffffffff
            esi = ((((s[i + 11] << 24) | (s[i + 10] << 16) | (s[i + 9] << 8) | s[i + 8]) & 0xffffffff) + esi) & 0xffffffff
            edx = ((((s[i + 3] << 24) | (s[i + 2] << 16) | (s[i + 1] << 8) | s[i]) & 0xffffffff) - esi) & 0xffffffff
            edx = ((edx + ebx) ^ (esi >> 28) ^ (esi << 4)) & 0xffffffff; esi = (esi + edi) & 0xffffffff
            edi = ((edi - edx) ^ (edx >> 26) ^ (edx << 6)) & 0xffffffff; edx = (edx + esi) & 0xffffffff
            esi = ((esi - edi) ^ (edi >> 24) ^ (edi << 8)) & 0xffffffff; edi = (edi + edx) & 0xffffffff
            ebx = ((edx - esi) ^ (esi >> 16) ^ (esi << 16)) & 0xffffffff; esi = (esi + edi) & 0xffffffff
            edi = ((edi - ebx) ^ (ebx >> 13) ^ (ebx << 19)) & 0xffffffff; ebx = (ebx + esi) & 0xffffffff
            esi = ((esi - edi) ^ (edi >> 28) ^ (edi << 4)) & 0xffffffff; edi = (edi + ebx) & 0xffffffff
        length2 = length - i
        if length2 > 0:
            if length2 >= 12: esi = (esi + (s[i + 11] << 24) & 0xffffffff) & 0xffffffff
            if length2 >= 11: esi = (esi + (s[i + 10] << 16) & 0xffffffff) & 0xffffffff
            if length2 >= 10: esi = (esi + (s[i + 9] << 8) & 0xffffffff) & 0xffffffff
            if length2 >= 9: esi = (esi + (s[i + 8]) & 0xffffffff) & 0xffffffff
            if length2 >= 8: edi = (edi + (s[i + 7] << 24) & 0xffffffff) & 0xffffffff
            if length2 >= 7: edi = (edi + (s[i + 6] << 16) & 0xffffffff) & 0xffffffff
            if length2 >= 6: edi = (edi + (s[i + 5] << 8) & 0xffffffff) & 0xffffffff
            if length2 >= 5: edi = (edi + (s[i + 4]) & 0xffffffff) & 0xffffffff
            if length2 >= 4: ebx = (ebx + (s[i + 3] << 24) & 0xffffffff) & 0xffffffff
            if length2 >= 3: ebx = (ebx + (s[i + 2] << 16) & 0xffffffff) & 0xffffffff
            if length2 >= 2: ebx = (ebx + (s[i + 1] << 8) & 0xffffffff) & 0xffffffff
            if length2 >= 1: ebx = (ebx + (s[i]) & 0xffffffff) & 0xffffffff
            esi = ((esi ^ edi) - ((edi >> 18) ^ (edi << 14))) & 0xffffffff
            ecx = ((esi ^ ebx) - ((esi >> 21) ^ (esi << 11))) & 0xffffffff
            edi = ((edi ^ ecx) - ((ecx >> 7) ^ (ecx << 25))) & 0xffffffff
            esi = ((esi ^ edi) - ((edi >> 16) ^ (edi << 16))) & 0xffffffff
            edx = ((esi ^ ecx) - ((esi >> 28) ^ (esi << 4))) & 0xffffffff
            edi = ((edi ^ edx) - ((edx >> 18) ^ (edx << 14))) & 0xffffffff
            eax = ((esi ^ edi) - ((edi >> 8) ^ (edi << 24))) & 0xffffffff
            return (edi << 32) & 0xffffffffffffffff | eax
        return (esi << 32) & 0xffffffffffffffff | eax

    # Flat mul over map slices. tag (int) is the logical span; flags == 1 is zlib.
    def openMap(self, source):
        return Binary_UO._MapMul(source)

    class _MapMul:
        def __init__(self, source):
            self.source = source
            self.parts = sorted(source.files, key=lambda f: f.id)
            self.spans = []
            self.starts = []
            total = 0
            for file in self.parts:
                span = file.tag if type(file.tag) is int else file.fileSize
                self.spans.append(span)
                self.starts.append(total)
                total += span
            self.length = total
            self.pos = 0
            self.cache = [None] * len(self.parts)

        def tell(self): return self.pos

        def seek(self, offset, whence=0):
            if whence == 0: self.pos = offset
            elif whence == 1: self.pos += offset
            elif whence == 2: self.pos = self.length + offset
            else: raise Exception('bad whence')
            return self.pos

        def read(self, size=-1):
            if size is None or size < 0: size = 0 if self.pos >= self.length else self.length - self.pos
            if size == 0 or self.pos >= self.length: return b''
            if self.pos + size > self.length: size = self.length - self.pos
            chunks = []
            left = size
            while left > 0:
                index = self._at(self.pos)
                if index < 0: break
                data = self._part(index)
                local = self.pos - self.starts[index]
                n = min(left, self.spans[index] - local, len(data) - local)
                if n <= 0: break
                chunks.append(data[local:local + n])
                self.pos += n
                left -= n
            return b''.join(chunks)

        def _at(self, pos):
            lo = 0
            hi = len(self.parts) - 1
            while lo <= hi:
                mid = lo + ((hi - lo) >> 1)
                start = self.starts[mid]
                if pos < start: hi = mid - 1
                elif pos >= start + self.spans[mid]: lo = mid + 1
                else: return mid
            return -1

        def _part(self, index):
            got = self.cache[index]
            if got is not None: return got
            file = self.parts[index]
            span = self.spans[index]
            def load(r):
                r.seek(file.offset)
                if file.flags == 1: return zlib.decompress(r.readBytes(int(file.fileSize)))
                return r.readBytes(int(span))
            got = self.source.readerT(load)
            self.cache[index] = got
            return got

    #endregion

    #region IDX

    def readIdx(self, source: BinaryArchive, r: BinaryReader):
        def parse():
            match source.binPath:
                case 'anim.idx': return ('anim.mul', 0x40000, 6, lambda i: f'file{i:05x}.anim')
                case 'anim2.idx': return ('anim2.mul', 0x10000, -1, lambda i: f'file{i:05x}.anim')
                case 'anim3.idx': return ('anim3.mul', 0x20000, -1, lambda i: f'file{i:05x}.anim')
                case 'anim4.idx': return ('anim4.mul', 0x20000, -1, lambda i: f'file{i:05x}.anim')
                case 'anim5.idx': return ('anim5.mul', 0x20000, -1, lambda i: f'file{i:05x}.anim')
                case 'artidx.mul': return ('art.mul', 0x14000, 4, lambda i: f'land/file{i:05x}.land' if i < 0x4000 else f'static/file{i:05x}.art')
                case 'gumpidx.mul': return ('Gumpart.mul', 0xFFFF, 12, lambda i: f'file{i:05x}.tex')
                case 'multi.idx': return ('multi.mul', 0x2200, 14, lambda i: f'file{i:05x}.multi')
                case 'lightidx.mul': return ('light.mul', 0x4000, -1, lambda i: f'file{i:05x}.light')
                case 'skills.idx': return ('Skills.mul', 55, 16, lambda i: f'file{i:05x}.skill')
                case 'soundidx.mul': return ('sound.mul', 0x1000, 8, lambda i: f'file{i:05x}.wav')
                case 'texidx.mul': return ('texmaps.mul', 0x4000, 10, lambda i: f'file{i:05x}.dat')
                case _: raise Exception()
        mulPath, length, fileId, pathFunc = parse()
        source.binPath = mulPath

        # record count
        self.count = r.length // 12

        # load files
        id = 0
        files: list[FileSource] = [FileSource(
            id = id,
            path = pathFunc(id),
            offset = s.offset,
            fileSize = s.fileSize,
            compressed = s.extra,
            tag = (id := id + 1)) for s in r.readSArray(self.IdxFile, self.count)]
        source.files = files
        # fill with empty
        # for i in range(self.count, length):
        #     files.append(FileSource(
        #         id = i,
        #         path = pathFunc(i),
        #         offset = -1,
        #         fileSize = -1,
        #         compressed = -1))

        # apply patch
        verdata = Binary_Verdata.instance
        if verdata and fileId in verdata.patches:
            for patch in [patch for patch in verdata.patches[fileId] if patch.index > 0 and patch.index < len(files)]:
                file = files[patch.index]
                file.offset = patch.offset
                file.fileSize = patch.fileSize | (1 << 31)
                file.compressed = patch.extra

        # public static int Art_MaxItemId
        #     => Art_Instance.Count >= 0x13FDC ? 0xFFDC // High Seas
        #     : Art_Instance.Count == 0xC000 ? 0x7FFF // Stygian Abyss
        #     : 0x3FFF; // ML and older

        # public static bool Art_IsUOAHS
        #     => Art_MaxItemId >= 0x13FDC;

        # public static ushort Art_ClampItemId(int itemId, bool checkMaxId = true)
        #     => itemId < 0 || (checkMaxId && itemId > Art_MaxItemId) ? (ushort)0U : (ushort)itemId;

    #endregion

    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        if file.offset < 0: return None
        fileSize = file.fileSize & 0x7FFFFFFF
        if (file.fileSize & (1 << 31)) != 0: return Binary_Verdata.instance.readData(file.offset, fileSize)
        if file.flags == 3: return self.readZlibBwt(r, file)
        r.seek(file.offset)
        return BytesIO(r.readBytes(fileSize))

    # UOP flag 3. Inflate, then the BWT. The first eight bytes are width and height.
    def readZlibBwt(self, r: BinaryReader, file: FileSource):
        compLen = file.packedSize or 0
        if compLen <= 0: return None
        r.seek(file.offset)
        inflated = zlib.decompress(r.readBytes(compLen))
        raw = self.zlibBwtDecode(inflated)
        if raw is None or len(raw) < 8: return None
        w = int.from_bytes(raw[0:4], 'little', signed = True)
        h = int.from_bytes(raw[4:8], 'little', signed = True)
        if w <= 0 or h <= 0 or w > 4096 or h > 4096: return None
        pixels = raw[8:]
        file.compressed = (w << 16) | (h & 0xFFFF)
        file.fileSize = len(pixels)
        return BytesIO(pixels)

    @staticmethod
    def zlibBwtDecode(buffer: bytes):
        if buffer is None or len(buffer) < 6: return None
        table = [0] * (256 * 256)
        first = buffer[4]
        lo = first
        hi = 0
        for i in range(len(table)):
            table[i] = lo | (hi << 8)
            lo = (lo + 1) & 0xFF
            if lo == 0: hi = (hi + 1) & 0xFF
        table.sort()
        lst = bytearray(len(buffer) - 4)
        pos = 5
        n = 0
        while pos < len(buffer):
            current = first
            value = table[current]
            if current > 0:
                while True:
                    table[current] = table[current - 1]
                    current -= 1
                    if current <= 0: break
            table[0] = value
            lst[n] = value & 0xFF
            n += 1
            first = buffer[pos]
            pos += 1
        return Binary_UO.bwtExpand(lst)

    @staticmethod
    def bwtExpand(input):
        if input is None or len(input) < 1024: return None
        partial = [int.from_bytes(input[i * 4:i * 4 + 4], 'little', signed = True) for i in range(256)]
        partial += [0] * (256 * 2)
        total = sum(partial[i] for i in range(256))
        if total <= 0: return None
        tmp = partial[:256]
        nonZero = sum(1 for i in range(256) if partial[i] != 0)
        frequency = [0] * 256
        for i in range(256):
            value = 0
            index = 0
            for j in range(256):
                if tmp[j] > value:
                    index = j
                    value = tmp[j]
            if value == 0: break
            frequency[i] = index
            tmp[index] = 0
        symbol = list(range(256))
        m = 0
        for i in range(nonZero):
            freq = frequency[i]
            at = m + 1024
            if at >= len(input): return None
            symbol[input[at]] = freq
            partial[freq + 256] = m + 1
            m += partial[freq]
            partial[freq + 512] = m
        val = symbol[0]
        output = bytearray(total)
        for count in range(total):
            firstVal = partial[val + 256]
            output[count] = val & 0xFF
            if firstVal >= partial[val + 512]:
                nonZero -= 1
                if nonZero > 0:
                    for i in range(nonZero): symbol[i] = symbol[i + 1]
                    val = symbol[0]
            else:
                at = firstVal + 1024
                if at >= len(input): return None
                idx = input[at]
                partial[val + 256] = firstVal + 1
                if idx != 0:
                    for i in range(idx): symbol[i] = symbol[i + 1]
                    symbol[idx] = val
                    val = symbol[0]
        return bytes(output)

#endregion