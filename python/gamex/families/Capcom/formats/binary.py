import os
from io import BytesIO
from openx.core import BinaryReader
from gamex.core.binary import ArcBinaryT
from gamex.core.meta import FileSource
from gamex.families.Uncore.formats.compression import decompressZlib, decompressZstd
from gamex.core.util import _guessExtension
from ....resources.Capcom import RE

# typedefs
class BinaryArchive: pass

#region Binary_Arc

# Binary_Arc
class Binary_Arc(ArcBinaryT):
    #region K

    K_MAGIC = 0x00435241
    class K_Header:
        _struct = ('<HH', 4)
        def __init__(self, t):
            (self.version,
            self.numFiles) = t
    class K_File:
        _struct = ('<64sIIII', 80)
        def __init__(self, t):
            (self.path,
            self.compress,
            self.zsize,
            self.size,
            self.offset) = t

    #endregion

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        magic = r.readUInt32()
        magic &= 0x00FFFFFF
        if magic != self.K_MAGIC: raise Exception('BAD MAGIC')

        header = r.readS(self.K_Header)
        kfiles = r.readSArray(self.K_File, header.numFiles)

        # get files
        source.files = files = [FileSource(
            compressed = x.compress,
            path = x.path.decode('utf-8', 'replace').rstrip('\x00').replace('\\', '/'),
            packedSize = x.zsize,
            fileSize = x.size,
            offset = x.offset
        ) for x in kfiles]

        # add extension
        for file in files:
            r.seek(file.offset)
            buf = self._decompress(r, 150, full=False)
            file.path += _guessExtension(buf)

    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)
        return BytesIO(self._decompress(r, file.packedSize, file.fileSize))

    @staticmethod
    def _decompress(r: BinaryReader, length: int, newLength: int=0, full: bool=True) -> bytes:
        return decompressZlib(r, length, newLength, full=full)

#endregion

#region Binary_Big

# Binary_Big
class Binary_Big(ArcBinaryT):

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.files = []

#endregion

#region Binary_Bundle

# Binary_Bundle
class Binary_Bundle(ArcBinaryT):

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.files = []

#endregion

#region Binary_Kpka

Modulus = int.from_bytes([
    0x7D, 0x0B, 0xF8, 0xC1, 0x7C, 0x23, 0xFD, 0x3B, 0xD4, 0x75, 0x16, 0xD2, 0x33, 0x21, 0xD8, 0x10,
    0x71, 0xF9, 0x7C, 0xD1, 0x34, 0x93, 0xBA, 0x77, 0x26, 0xFC, 0xAB, 0x2C, 0xEE, 0xDA, 0xD9, 0x1C,
    0x89, 0xE7, 0x29, 0x7B, 0xDD, 0x8A, 0xAE, 0x50, 0x39, 0xB6, 0x01, 0x6D, 0x21, 0x89, 0x5D, 0xA5,
    0xA1, 0x3E, 0xA2, 0xC0, 0x8C, 0x93, 0x13, 0x36, 0x65, 0xEB, 0xE8, 0xDF, 0x06, 0x17, 0x67, 0x96,
    0x06, 0x2B, 0xAC, 0x23, 0xED, 0x8C, 0xB7, 0x8B, 0x90, 0xAD, 0xEA, 0x71, 0xC4, 0x40, 0x44, 0x9D,
    0x1C, 0x7B, 0xBA, 0xC4, 0xB6, 0x2D, 0xD6, 0xD2, 0x4B, 0x62, 0xD6, 0x26, 0xFC, 0x74, 0x20, 0x07,
    0xEC, 0xE3, 0x59, 0x9A, 0xE6, 0xAF, 0xB9, 0xA8, 0x35, 0x8B, 0xE0, 0xE8, 0xD3, 0xCD, 0x45, 0x65,
    0xB0, 0x91, 0xC4, 0x95, 0x1B, 0xF3, 0x23, 0x1E, 0xC6, 0x71, 0xCF, 0x3E, 0x35, 0x2D, 0x6B, 0xE3,
    0x00])

Exponent = int.from_bytes([
    0x01, 0x00, 0x01, 0x00])

# Binary_Kpka
class Binary_Kpka(ArcBinaryT):
    #region K

    K_MAGIC = 0x414b504b
    class K_Header:
        _struct = ('<BBhiI', 12)
        def __init__(self, t):
            (self.majorVersion,
            self.minorVersion,
            self.feature,
            self.numFiles,
            self.hash) = t
    class K_FileV2:
        _struct = ('<qqQ', 24)
        def __init__(self, t):
            (self.offset,
            self.fileSize,
            self.hashName) = t
    class K_FileV4:
        _struct = ('<QqqqqQ', 48)
        def __init__(self, t):
            (self.hashName,
            self.offset,
            self.packedSize,
            self.fileSize,
            self.flag,
            self.checksum) = t

    #endregion

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        magic = r.readUInt32()
        if magic != self.K_MAGIC: raise Exception('BAD MAGIC')

        # get hashlookup
        hashLookup = RE.getHashLookup(f'{source.game.resource}.list') if source.game.resource else None

        # get header
        header = r.readS(self.K_Header)
        if header.majorVersion != 2 and header.majorVersion != 4 or header.minorVersion != 0: raise Exception('BAD VERSION')

        # decrypt table
        tr = r
        if header.feature == 8:
            entrySize = self.K_FileV2._struct[1] if header.majorVersion == 2 else self.K_FileV4._struct[1]
            table = r.readBytes(header.numFiles * entrySize)
            key = r.readBytes(128)
            tr = BinaryReader(self._decryptTable(table, self._decryptKey(key)))

        # get files
        if header.majorVersion == 2:
            source.files = [FileSource(
                path = hashLookup[x.hashName].replace('\\', '/') if hashLookup and x.hashName in hashLookup else \
                    f'_unknown/{x.hashName:0>16x}{self._getExtension(r, x.offset, 0)}',
                offset = x.offset,
                fileSize = x.fileSize,
            ) for x in tr.readSArray(self.K_FileV2, header.numFiles)]
        elif header.majorVersion == 4:
            compressed:int
            source.files = [FileSource(
                compressed = (compressed := self._getCompressed(x.flag)),
                path = hashLookup[x.hashName].replace('\\', '/') if hashLookup and x.hashName in hashLookup else \
                    f'_unknown/{x.hashName:0>16x}{self._getExtension(r, x.offset, compressed)}',
                offset = x.offset,
                packedSize = x.packedSize,
                fileSize = x.fileSize,
            ) for x in tr.readSArray(self.K_FileV4, header.numFiles)]

    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)
        return BytesIO(self._decompress(r, file.compressed, file.packedSize, file.fileSize))

    @staticmethod
    def _decompress(r: BinaryReader, compressed: int, length: int, newLength: int = 0, full: bool = True) -> bytes:
        return r.readBytes(length) if compressed == 0 else \
            decompressZlib(r, length, newLength, noHeader = True, full = full) if compressed == 'Z' else \
            decompressZstd(r, length, newLength) if compressed == 'S' else \
            None

    @staticmethod
    def _getCompressed(f: int) -> int:
        return (0 if f >> 16 > 0 else 'Z') if (f & 0xF) == 1 else \
            (0 if f >> 16 > 0 else 'S') if (f & 0xF) == 2 else \
            0

    @staticmethod
    def _getExtension(r: BinaryReader, offset: int, compressed: int, full: bool = True) -> str:
        r.seek(offset)
        return _guessExtension(Binary_Kpka._decompress(r, compressed, 150, full = False))

    @staticmethod
    def _decryptKey(key: bytes) -> bytes:
        key = key + b'\x00' * (129 - len(key))
        n = pow(int.from_bytes(key, 'little'), Exponent, Modulus)
        length = max(1, (n.bit_length() + 8) // 8)
        return n.to_bytes(length, 'little', signed = True)

    @staticmethod
    def _decryptTable(buf: bytes, key: bytes) -> BytesIO:
        if not key: return BytesIO(buf)
        buf = bytearray(buf)
        for i in range(len(buf)):
            buf[i] ^= (i + key[i % 32] * key[i % 29]) & 0xFF
        return BytesIO(buf)

#endregion

#region Binary_Plist

# Binary_Plist
class Binary_Plist(ArcBinaryT):

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        raise NotImplementedError('Binary_Plist')

#endregion