from __future__ import annotations

# Package streams from UPackage+r.cs. Each one is the BinaryReader the loader holds:
# CreateLoader returns LineageStream(r, xorKey), and the loader calls the reader methods.
# AesStream, decrypt, and tryReadPak stay in uPackage_r.py.

try:
    from gamex.families.Epic.formats.core.uCore import ROR32
except ImportError:
    def ROR32(value, count):
        # C# uint32 ROR. A shift of 32 is masked to 0, so a count of 0 returns value.
        value &= 0xFFFFFFFF
        c = count & 31
        return ((value >> c) | (value << ((32 - count) & 31))) & 0xFFFFFFFF

from gamex.families.Uncore.formats.compression import decompressLz4, decompressLzo, decompressOodle, decompressZlib

TAG = 0x9E2A83C1
TAG_REV = 0xC1832A9E

# Game values from UCore.cs. IntEnum equality is by value, so a twin enum compares equal.
class Game:
    UNKNOWN = 0
    AA2 = 2097166
    Bioshock = 2162691
    UE3 = 0x0800000
    MassEffectLE = 8388613
    Batman4 = 8388630
    BladeNSoul = 8388636
    Berkanix = 8388644
    TaoYuan = 8388657
    Hawken = 8388660
    GoWU = 8388666
    DunDef = 8388680
    Smite = 8388683
    DevilsThird = 8388684
    RocketLeague = 8388685
    MK = 8454147
    UE4_BASE = 0x1000000

class COMPRESS:
    None_ = -1
    ZLIB = 1
    LZO = 2
    LZX = 4
    XXX = 8
    LZO_ENC_BNS = 8
    Custom = 4
    FIND = 0xFF
    LZ4 = 0xFE
    OODLE = 0xFD

_BNS_KEY = b'qiffjdlerdoqymvketdcl0er2subioxq'
_NURIEN_KEY = bytes((
    0xFE, 0xF2, 0x35, 0x2E, 0x12, 0xFF, 0x47, 0x8A,
    0xE1, 0x2D, 0x53, 0xE2, 0x21, 0xA3, 0x74, 0xA8,
))
_TAOYUAN_KEY = bytes((
    137, 35, 95, 142, 69, 136, 243, 119, 25, 35, 111, 94, 101, 136, 243, 204,
    243, 67, 95, 158, 69, 106, 107, 187, 237, 35, 103, 142, 72, 142, 243,
))
_ROCKET_KEY = bytes((
    0xC7, 0xDF, 0x6B, 0x13, 0x25, 0x2A, 0xCC, 0x71,
    0x47, 0xBB, 0x51, 0xC9, 0x8A, 0xD7, 0xE3, 0x4B,
    0x7F, 0xE5, 0x00, 0xB7, 0x7F, 0xA5, 0xFA, 0xB2,
    0x93, 0xE2, 0xF2, 0x4E, 0x6B, 0x17, 0xE7, 0x79,
))

def _asInt32(n):
    n = int(n) & 0xFFFFFFFF
    return n - 0x100000000 if n >= 0x80000000 else n

def _rol8(value, count):
    value &= 0xFF
    return ((value << count) | (value >> (8 - count))) & 0xFF

def _gForceGame():
    from gamex.families.Epic.formats.core.uPackage import UPackage
    return UPackage.GForceGame

def decryptBladeAndSoul(buf, size):
    if size >= 32:
        for i in range(size): buf[i] ^= _BNS_KEY[i % 32]

def decryptTaoYuan(buf, size):
    for i in range(size): buf[i] ^= _TAOYUAN_KEY[i % 31]

def decryptDevlsThird(buf, size):
    xorIndex = (244109 * size + 240169) & 0xFFFFFFFF
    for i in range(size):
        buf[i] ^= _DEVLS_THIRD_KEY[xorIndex % 761]
        xorIndex = xorIndex % 761 + 1

class _PackageStream:
    # C# returns new BinaryReader(stream). This object is that stream: read/seek/tell.
    def __init__(self, r): self.base = r
    def tell(self): return self.base.tell()
    def seek(self, offset, whence=0):
        if whence == 1: self.base.skip(offset)
        elif whence == 2: self.base.seek(self.base.length + offset)
        else: self.base.seek(offset)
        return self.tell()
    def seekable(self): return True
    def read(self, n=-1):
        if n is None or n < 0: n = self.base.length - self.tell()
        start = _asInt32(self.tell())
        got = bytearray(self.base.readBytes(n))
        self._crypt(got, 0, len(got), start)
        return bytes(got)

class LineageStream(_PackageStream):
    LINEAGE_HEADER_SIZE = 28
    def __init__(self, r, xorKey):
        super().__init__(r)
        self.xorKey = xorKey & 0xFF

    def _crypt(self, buffer, offset, count, start):
        if self.xorKey == 0: return
        for i in range(count): buffer[offset + i] ^= self.xorKey

class BattleTerrStream(_PackageStream):
    def _crypt(self, buffer, offset, count, start):
        for i in range(count):
            b = buffer[offset + i]
            # shift = number of identity bits in b (b == 0 -> shift 1)
            v = b & ((b - 1) & 0xFF)
            shift = 1
            while v != 0:
                v = (v & ((v - 1) & 0xFF)) & 0xFF
                shift += 1
            buffer[offset + i] = _rol8(b, shift)

class AA2Stream(_PackageStream):
    def _crypt(self, buffer, offset, count, start):
        for i in range(count):
            b = buffer[offset + i]
            posXor = (start + i) & 0xFFFFFFFF
            posXor = ((posXor >> 8) ^ posXor) & 0xFFFFFFFF
            b = (b ^ (posXor & 0xFF)) & 0xFF
            if posXor & 2: b = _rol8(b, 1)
            buffer[offset + i] = b

class BnSStream(_PackageStream):
    def _crypt(self, buffer, offset, count, start):
        pos = start
        for i in range(count):
            buffer[offset + i] ^= _BNS_KEY[pos % 32]
            pos += 1

    def decodeBnSPointer(self, value, code1, code2, index):
        # ref long: 32-bit ROR32 xor, then the int result sign-extended into the long.
        x = ROR32(value & 0xFFFFFFFF, (index + code2) & 0x1F) ^ ROR32(code1 & 0xFFFFFFFF, index % 32)
        return _asInt32(x)

    def patchBnSExports(self, exps, summary):
        code1 = (((summary.headersSize & 0xFF) << 24) | ((summary.nameCount & 0xFF) << 16) | ((summary.nameOffset & 0xFF) << 8) | (summary.exportCount & 0xFF)) & 0xFFFFFFFF
        code2 = (summary.exportOffset + summary.importCount + summary.importOffset) & 0x1F
        for i in range(summary.exportCount):
            exp = exps[i]
            exp.serialSize = self.decodeBnSPointer(exp.serialSize, code1, code2, i)
            exp.serialOffset = self.decodeBnSPointer(exp.serialOffset, code1, code2, i)

class DunDefStream:
    @staticmethod
    def patchDunDefExports(exps, summary):
        # Nullified ExportOffset entries are recovered from HeadersSize. CurrentOffset stays a Python int.
        currentOffset = summary.headersSize
        for i in range(summary.exportCount):
            exp = exps[i]
            if exp.serialOffset == 0: exp.serialOffset = currentOffset
            currentOffset = exp.serialOffset + exp.serialSize

class NurienStream(_PackageStream):
    def __init__(self, r):
        super().__init__(r)
        self.threshold = 0x7FFFFFFF

    def _crypt(self, buffer, offset, count, start):
        pos = start
        if pos >= self.threshold: return
        for i in range(count):
            if pos >= self.threshold: return
            buffer[offset + i] ^= _NURIEN_KEY[pos & 0xF]
            pos += 1

class RocketLeagueStream(_PackageStream):
    # AES key from the C# reader. The decrypt that would use it is commented out there.
    key = _ROCKET_KEY
    def __init__(self, r):
        super().__init__(r)
        self.encryptionStart = 0
        self.encryptionEnd = 0

    def read(self, n=-1):
        if n is None or n < 0: n = self.base.length - self.tell()
        pos = _asInt32(self.base.tell())
        got = bytes(self.base.readBytes(n))
        # Encrypted range is not decrypted: the AES body in C# is commented out.
        if pos + n <= self.encryptionStart or pos >= self.encryptionEnd: return got
        self.base.seek(pos + len(got))
        return got

class FCompressedChunkBlock:
    def __init__(self, r=None, ar=None):
        self.compressedSize = 0
        self.uncompressedSize = 0
        if r is None: return
        if (ar.game == Game.MK and ar.arVer >= 677) or ar.game >= Game.UE4_BASE:
            self.compressedSize = _asInt32(r.readInt64())
            self.uncompressedSize = _asInt32(r.readInt64())
            return
        self.compressedSize = r.readInt32()
        self.uncompressedSize = r.readInt32()

class FCompressedChunkHeader:
    def __init__(self, r=None, ar=None):
        self.tag = 0
        self.blockSize = 0
        self.sum = None
        self.blocks = None
        if r is None: return
        self.tag = r.readUInt32()
        # A special tag jumps to the int32 BlockSize read and skips the UE4 int64 path.
        if self.tag == TAG_REV:
            ar.reverseBytes = not ar.reverseBytes
            int64 = (ar.game == Game.MK and ar.arVer >= 677) or ar.game >= Game.UE4_BASE
        elif (ar.game == Game.Berkanix and self.tag == 0xF2BAC156) or (ar.game == Game.Hawken and self.tag == 0xEA31928C) or self.tag == 0x4D4D4837 or self.tag == 0x7E4A8BCA:
            int64 = False
        else:
            int64 = (ar.game == Game.MK and ar.arVer >= 677) or ar.game >= Game.UE4_BASE
        if int64:
            r.readInt32()
            self.blockSize = _asInt32(r.readInt64())
        else: self.blockSize = r.readInt32()
        self.sum = FCompressedChunkBlock(r, ar)
        self.blockSize = 0x20000
        n = (self.sum.uncompressedSize + 0x20000 - 1) // 0x20000
        self.blocks = [None] * n
        i = comp = uncomp = 0
        while comp < self.sum.compressedSize and uncomp < self.sum.uncompressedSize:
            block = self.blocks[i] = FCompressedChunkBlock(r, ar)
            i += 1
            comp += block.compressedSize
            uncomp += block.uncompressedSize
        if len(self.blocks) > 1: self.blockSize = self.blocks[0].uncompressedSize

class UE3Stream(_PackageStream):
    def __init__(self, r, ar, compressionFlags, chunks):
        super().__init__(r)
        self.ar = ar
        self.compressionFlags = compressionFlags
        self.compressedChunks = chunks
        self.stopper = 0
        self.position_ = 0
        self.positionOffset = 0
        self.buffer_ = None
        self.bufferSize = 0
        self.bufferStart = 0
        self.bufferEnd = 0
        self.currentChunk = None
        self.chunkHeader = None
        self.chunkDataPos = 0
        self.foundCompression = COMPRESS.None_

    def tell(self): return self.position_ + self.positionOffset
    def seek(self, offset, whence=0):
        if whence == 1: self.position_ += offset
        elif whence == 2: return self.base.length + offset
        else: self.position_ = offset - self.positionOffset
        return self.tell()
    def seekable(self): return True
    def read(self, n=-1):
        if n is None or n < 0: n = 0
        buf = bytearray(n)
        got = self._readInto(buf, 0, n)
        return bytes(buf[:got])

    def _readInto(self, buffer, offset, count):
        if self.stopper > 0 and self.position_ + offset + count > self.stopper:
            raise Exception(f'Serializing behind stopper ({self.position_}+{offset}+{count} > {self.stopper})')
        # C# BlockCopy writes at bufferOffset and subtracts the caller's offset from the source index.
        bufferOffset = 0
        while True:
            if self.position_ >= self.bufferStart and self.position_ < self.bufferEnd:
                toCopy = _asInt32(self.bufferEnd - self.position_ - offset)
                if toCopy > count: toCopy = count
                src = _asInt32(self.position_ - offset - self.bufferStart)
                buffer[bufferOffset:bufferOffset + toCopy] = self.buffer_[src:src + toCopy]
                self.position_ += toCopy
                count -= toCopy
                bufferOffset += toCopy
                if count == 0: return bufferOffset
            self.prepareBuffer(_asInt32(self.position_))

    def prepareBuffer(self, pos):
        chunk = None
        for chunkIndex in range(len(self.compressedChunks)):
            chunk = self.compressedChunks[chunkIndex]
            if pos < chunk.uncompressedOffset + chunk.uncompressedSize: break
        # DC Universe: uncompressed package headers, compressed remainder.
        if pos < chunk.uncompressedOffset:
            size = chunk.compressedOffset
            self.buffer_ = bytearray(size)
            self.bufferSize = size
            self.bufferStart = 0
            self.bufferEnd = size
            self.base.seek(0)
            got = self.base.readBytes(size)
            if got: self.buffer_[:len(got)] = got
            return
        if chunk is not self.currentChunk:
            self.base.seek(chunk.compressedOffset)
            if self.ar.game == Game.Bioshock:
                compressedSize = self.base.readInt32()
                block = FCompressedChunkBlock()
                block.compressedSize = compressedSize
                block.uncompressedSize = self.base.readInt32() if self.ar.arLicenseeVer >= 57 else 32768
                self.chunkHeader = FCompressedChunkHeader()
                self.chunkHeader.blocks = [block]
            elif chunk.compressedSize != chunk.uncompressedSize:
                self.chunkHeader = FCompressedChunkHeader(self.base, self.ar)
            else:
                # CompressedSize == UncompressedSize: no header. BlockSize -1 marks "no compression".
                block = FCompressedChunkBlock()
                block.uncompressedSize = chunk.uncompressedSize
                block.compressedSize = chunk.uncompressedSize
                self.chunkHeader = FCompressedChunkHeader()
                self.chunkHeader.blockSize = -1
                self.chunkHeader.blocks = [block]
                self.chunkHeader.sum = FCompressedChunkBlock()
                self.chunkHeader.sum.compressedSize = self.chunkHeader.sum.uncompressedSize = chunk.uncompressedSize
            self.chunkDataPos = _asInt32(self.base.tell())
            self.currentChunk = chunk
        chunkPosition = chunk.uncompressedOffset
        chunkData = self.chunkDataPos
        block = None
        for blockIndex in range(len(self.chunkHeader.blocks)):
            block = self.chunkHeader.blocks[blockIndex]
            if chunkPosition + block.uncompressedSize > pos: break
            chunkPosition += block.uncompressedSize
            chunkData += block.compressedSize
        compressedBlock = bytearray(block.compressedSize)
        self.base.seek(chunkData)
        got = self.base.readBytes(block.compressedSize)
        if got: compressedBlock[:len(got)] = got
        if block.uncompressedSize > self.bufferSize:
            self.buffer_ = bytearray(block.uncompressedSize)
            self.bufferSize = block.uncompressedSize
        if self.chunkHeader.blockSize != -1:
            used = self.compressionFlags
            if self.ar.game == Game.Batman4 and self.compressionFlags == COMPRESS.LZO_ENC_BNS: used = COMPRESS.LZ4
            self.appDecompress(compressedBlock, block.compressedSize, self.buffer_, block.uncompressedSize, used)
        else:
            self.buffer_[0:block.compressedSize] = compressedBlock
        self.bufferStart = chunkPosition
        self.bufferEnd = chunkPosition + block.uncompressedSize

    def appDecompress(self, compressedBuffer, compressedSize, uncompressedBuffer, uncompressedSize, flags):
        flags = int(flags)
        game = _gForceGame()
        if game == Game.GoWU:
            if flags == COMPRESS.LZX or flags == 32: flags = COMPRESS.LZ4
        elif game == Game.BladeNSoul and flags == COMPRESS.LZO_ENC_BNS:
            decryptBladeAndSoul(compressedBuffer, compressedSize)
            flags = COMPRESS.LZO
        elif game == Game.Smite:
            if flags & 512:
                for i in range(compressedSize): compressedBuffer[i] ^= 0x2A
                flags &= ~512
            if flags == COMPRESS.XXX: flags = COMPRESS.OODLE
        elif game == Game.MassEffectLE:
            if flags == 0x400: flags = COMPRESS.OODLE
        elif game == Game.TaoYuan:
            decryptTaoYuan(compressedBuffer, compressedSize)
        elif game == Game.DevilsThird and (flags & COMPRESS.XXX) != 0:
            decryptDevlsThird(compressedBuffer, compressedSize)
            flags &= ~COMPRESS.XXX
        if flags == COMPRESS.FIND and self.foundCompression >= 0: flags = self.foundCompression
        elif flags == COMPRESS.FIND and compressedSize >= 2:
            flags = detectCompressionMethod(compressedBuffer)
            self.foundCompression = flags
        while True:
            if len(compressedBuffer) != compressedSize or len(uncompressedBuffer) != uncompressedSize: raise Exception('Internal error')
            if flags == COMPRESS.LZO:
                newLen = decompressLzo(compressedBuffer, uncompressedBuffer)
                if newLen != uncompressedSize: raise Exception(f'len mismatch: {newLen} != {uncompressedSize}')
                return newLen
            if flags == COMPRESS.ZLIB:
                newLen = decompressZlib(compressedBuffer, uncompressedBuffer)
                if newLen <= 0: raise Exception(f'zlib uncompress({compressedSize},{uncompressedSize}) returned {newLen}')
                return newLen
            if flags == COMPRESS.LZX:
                raise Exception('appDecompress: Lzx compression is not supported')
            if flags == COMPRESS.LZ4:
                newLen = decompressLz4(compressedBuffer, uncompressedBuffer)
                if newLen <= 0: raise Exception(f'LZ4_decompress_safe returned {newLen}')
                elif newLen != uncompressedSize: raise Exception(f'lz4 len mismatch: {newLen} != {uncompressedSize}')
                return newLen
            if flags == COMPRESS.OODLE:
                decompressOodle(compressedBuffer, uncompressedBuffer)
                return uncompressedSize
            if self.foundCompression < 0: self.foundCompression = detectCompressionMethod(compressedBuffer)
            flags = self.foundCompression

def detectCompressionMethod(compressedBuffer):
    b1, b2 = compressedBuffer[0], compressedBuffer[1]
    if b1 == 0x78 and (b2 == 0x9C or b2 == 0xDA): return COMPRESS.ZLIB
    if (b1 == 0x8C or b1 == 0xCC) and b2 in (5, 6, 10, 11, 12): return COMPRESS.OODLE
    if _gForceGame() >= Game.UE4_BASE: return COMPRESS.LZ4
    return COMPRESS.LZO

_DEVLS_THIRD_KEY = bytes((
    173, 80, 59, 89, 90, 93, 51, 92, 234, 166, 88, 167, 237, 40, 244, 144,
    155, 111, 96, 112, 80, 48, 62, 94, 15, 58, 182, 196, 238, 145, 247, 47,
    109, 238, 111, 174, 45, 158, 111, 32, 148, 109, 122, 107, 33, 136, 212, 248,
    174, 116, 223, 8, 49, 42, 238, 157, 163, 51, 183, 87, 96, 176, 96, 213,
    136, 75, 7, 196, 251, 2, 66, 132, 2, 116, 166, 106, 69, 112, 101, 125,
    165, 219, 79, 139, 243, 244, 149, 139, 255, 248, 117, 134, 176, 143, 255, 77,
    220, 231, 194, 241, 242, 83, 202, 223, 11, 107, 128, 92, 248, 151, 111, 103,
    51, 152, 213, 227, 6, 80, 149, 83, 241, 22, 74, 170, 199, 61, 148, 72,
    127, 174, 174, 64, 152, 93, 34, 87, 183, 183, 230, 131, 33, 63, 213, 243,
    221, 140, 40, 1, 188, 252, 98, 223, 147, 20, 134, 108, 242, 196, 41, 236,
    76, 154, 36, 123, 47, 25, 173, 12, 98, 155, 15, 54, 197, 14, 76, 223,
    161, 168, 85, 171, 129, 6, 7, 67, 105, 215, 45, 159, 124, 131, 208, 123,
    181, 146, 233, 178, 62, 64, 237, 181, 114, 180, 22, 78, 124, 111, 215, 63,
    0, 209, 79, 101, 99, 74, 159, 185, 43, 80, 153, 95, 101, 102, 255, 27,
    139, 7, 74, 158, 236, 102, 75, 235, 203, 37, 20, 221, 199, 121, 174, 91,
    200, 160, 133, 142, 30, 98, 23, 214, 25, 92, 192, 27, 14, 216, 58, 220,
    87, 184, 192, 142, 184, 151, 158, 33, 20, 25, 156, 39, 197, 48, 84, 135,
    91, 179, 60, 134, 184, 79, 148, 209, 174, 22, 3, 123, 193, 52, 159, 145,
    198, 59, 164, 27, 28, 23, 63, 152, 189, 200, 23, 233, 42, 61, 150, 84,
    83, 64, 190, 38, 45, 226, 89, 42, 26, 128, 208, 92, 222, 188, 188, 12,
    98, 8, 90, 181, 232, 195, 17, 245, 163, 250, 227, 126, 185, 128, 0, 161,
    199, 38, 12, 27, 247, 181, 19, 228, 221, 42, 67, 129, 35, 232, 133, 93,
    83, 225, 48, 235, 97, 134, 79, 183, 114, 70, 166, 132, 87, 99, 142, 174,
    7, 210, 230, 62, 169, 131, 60, 158, 129, 59, 82, 69, 106, 196, 99, 10,
    4, 171, 235, 213, 80, 19, 133, 149, 100, 62, 250, 45, 82, 95, 139, 180,
    59, 136, 211, 212, 91, 123, 82, 119, 209, 4, 123, 189, 65, 27, 233, 141,
    112, 34, 96, 128, 71, 211, 146, 140, 85, 187, 253, 124, 27, 41, 29, 109,
    21, 67, 59, 229, 105, 126, 30, 59, 128, 125, 236, 51, 40, 61, 91, 111,
    214, 242, 6, 194, 243, 82, 194, 136, 144, 37, 134, 132, 207, 114, 207, 183,
    171, 236, 158, 228, 217, 33, 112, 109, 83, 207, 220, 185, 161, 56, 146, 117,
    148, 250, 8, 112, 166, 196, 133, 108, 206, 61, 253, 127, 76, 91, 214, 71,
    83, 165, 248, 73, 232, 121, 243, 168, 210, 69, 239, 28, 120, 167, 226, 110,
    38, 72, 207, 42, 189, 190, 47, 218, 222, 228, 94, 79, 94, 143, 178, 2,
    215, 235, 240, 40, 219, 185, 105, 162, 210, 161, 122, 8, 8, 72, 181, 54,
    2, 103, 49, 159, 205, 203, 243, 229, 11, 255, 174, 251, 181, 196, 105, 177,
    200, 254, 227, 230, 66, 159, 244, 134, 221, 223, 67, 194, 247, 103, 203, 8,
    177, 214, 89, 8, 225, 178, 40, 195, 147, 231, 94, 6, 95, 247, 47, 41,
    186, 58, 173, 84, 21, 3, 134, 159, 200, 199, 227, 130, 167, 251, 253, 93,
    167, 230, 161, 188, 58, 121, 253, 139, 41, 45, 28, 70, 47, 34, 7, 195,
    234, 57, 172, 92, 61, 218, 229, 16, 106, 240, 34, 118, 197, 4, 15, 74,
    104, 233, 149, 55, 230, 23, 13, 83, 37, 70, 80, 76, 217, 152, 22, 198,
    138, 225, 52, 105, 216, 215, 115, 170, 156, 83, 100, 232, 119, 43, 213, 248,
    62, 171, 28, 151, 73, 151, 57, 154, 227, 243, 62, 140, 235, 242, 5, 44,
    143, 123, 62, 207, 209, 161, 222, 169, 140, 47, 110, 47, 74, 38, 223, 49,
    210, 173, 187, 164, 37, 144, 61, 198, 22, 144, 44, 168, 103, 198, 197, 16,
    135, 27, 32, 203, 4, 74, 107, 7, 117, 192, 104, 93, 230, 91, 77, 152,
    244, 67, 55, 0, 194, 16, 12, 173, 125, 239, 239, 162, 160, 37, 216, 251,
    220, 169, 141, 1, 131, 82, 44, 91, 172,
))
