import os, hashlib
from io import BytesIO
from openx.core import log, BinaryReader
from gamex.core.binary import ArcBinaryT
from gamex.core.meta import FileSource
from gamex.families.Uncore.formats.compression import decompressLz4, decompressLzma, LZMAPropsSize

# typedefs
class BinaryArchive: pass

def _streamLength(ds) -> int:
    if isinstance(ds, BytesIO): return ds.getbuffer().nbytes
    pos = ds.tell(); n = ds.seek(0, os.SEEK_END); ds.seek(pos, os.SEEK_SET); return n

def _u32(n: int) -> int: return n & 0xFFFFFFFF
def _i16(n: int) -> int:
    n &= 0xFFFF
    return n - 0x10000 if n >= 0x8000 else n

#region Binary_Unity

# Binary_Unity
class Binary_Unity(ArcBinaryT):
    def __init__(self):
        self.key = None

    # File : ASSETS
    #region File : ASSETS

    class AssetsFile:
        class FileInfo:
            def __init__(self, r: BinaryReader, version: int, endian: bool):
                if version >= 0x0E: r.align()
                self.index = r.readUInt64X(endian) if version >= 0x0E else r.readUInt32X(endian)
                self.offsCurFile = r.readUInt64X(endian) if version >= 0x16 else r.readUInt32X(endian)
                self.curFileSize = r.readUInt32X(endian)
                self.curFileTypeOrIndex = r.readUInt32X(endian)
                self.inheritedUnityClass = r.readUInt16X(endian) if version < 0x10 else 0
                if version < 0x0B: r.skip(2)
                self.scriptIndex = r.readUInt16X(endian) if version >= 0x0B and version <= 0x10 else 0xffff
                self.unknown1 = r.readByte() if version >= 0x0F and version <= 0x10 else 0

            @staticmethod
            def getSize(count: int, version: int) -> int:
                sizePerFile = Binary_Unity.AssetsFile.FileInfo.getSizeOf(version)
                if count == 0: return 0
                elif version < 0x0F or version > 0x10: return count * sizePerFile
                else: return ((sizePerFile + 3) & (~3)) * (count - 1) + sizePerFile

            @staticmethod
            def getSizeOf(version: int) -> int:
                if version >= 0x16: return 24
                elif version >= 0x11: return 20
                elif version >= 0x10: return 23
                elif version >= 0x0F: return 25
                elif version == 0x0E: return 24
                elif version >= 0x0B: return 20
                else: return 20  # if (version >= 0x07)

        class FileHeader:  # Always big-endian
            def __init__(self, r: BinaryReader):
                beginPosition = r.tell()
                dw00 = r.readUInt32E()
                dw04 = r.readUInt32E()
                self.format = r.readUInt32E()
                dw0C = r.readUInt32E()
                if self.format >= 0x16:
                    self.unknown00 = (dw00 << 32) | dw04
                    # dw0C is padding for format >= 0x16
                    self.metadataSize = r.readUInt64E()
                    self.fileSize = r.readUInt64E()
                    self.offsFirstFile = r.readUInt64E()
                    self.bigEndian = r.readByte() == 1
                    self.unknown = r.readBytes(3)
                    r.skip(4)  # Padding
                else:
                    self.unknown00 = 0
                    self.metadataSize = dw00
                    self.fileSize = dw04
                    self.offsFirstFile = dw0C
                    if self.format < 9 and self.fileSize > self.metadataSize:
                        self.bigEndian = r.peek(lambda _: _.readByte(), beginPosition + self.fileSize - self.metadataSize, os.SEEK_SET) == 1
                        self.unknown = bytes(3)
                    else:
                        self.bigEndian = r.readBoolean(); self.unknown = r.readBytes(3)

        class FileDependency:
            def __init__(self, r: BinaryReader, format: int, endian: bool):
                self.bufferedPath = r.readVAString(1000) if format >= 6 else None
                self.guid = r.readGuid() if format >= 5 else bytes(16)
                self.type = r.readUInt32X(endian) if format >= 5 else 0
                self.assetPath = r.readVAString(1000)

        class TypeField_0D:
            GlobalTypeTreeStrings = bytes([
                0x41, 0x41, 0x42, 0x42, 0x00,
                0x41, 0x6E, 0x69, 0x6D, 0x61, 0x74, 0x69, 0x6F, 0x6E, 0x43, 0x6C, 0x69, 0x70, 0x00,
                0x41, 0x6E, 0x69, 0x6D, 0x61, 0x74, 0x69, 0x6F, 0x6E, 0x43, 0x75, 0x72, 0x76, 0x65, 0x00,
                0x41, 0x6E, 0x69, 0x6D, 0x61, 0x74, 0x69, 0x6F, 0x6E, 0x53, 0x74, 0x61, 0x74, 0x65, 0x00,
                0x41, 0x72, 0x72, 0x61, 0x79, 0x00,
                0x42, 0x61, 0x73, 0x65, 0x00, 0x42, 0x69, 0x74, 0x46, 0x69, 0x65, 0x6C, 0x64, 0x00,
                0x62, 0x69, 0x74, 0x73, 0x65, 0x74, 0x00,
                0x62, 0x6F, 0x6F, 0x6C, 0x00,
                0x63, 0x68, 0x61, 0x72, 0x00,
                0x43, 0x6F, 0x6C, 0x6F, 0x72, 0x52, 0x47, 0x42, 0x41, 0x00,
                0x43, 0x6F, 0x6D, 0x70, 0x6F, 0x6E, 0x65, 0x6E, 0x74, 0x00,
                0x64, 0x61, 0x74, 0x61, 0x00,
                0x64, 0x65, 0x71, 0x75, 0x65, 0x00,
                0x64, 0x6F, 0x75, 0x62, 0x6C, 0x65, 0x00,
                0x64, 0x79, 0x6E, 0x61, 0x6D, 0x69, 0x63, 0x5F, 0x61, 0x72, 0x72, 0x61, 0x79, 0x00,
                0x46, 0x61, 0x73, 0x74, 0x50, 0x72, 0x6F, 0x70, 0x65, 0x72, 0x74, 0x79, 0x4E, 0x61, 0x6D, 0x65, 0x00,
                0x66, 0x69, 0x72, 0x73, 0x74, 0x00,
                0x66, 0x6C, 0x6F, 0x61, 0x74, 0x00,
                0x46, 0x6F, 0x6E, 0x74, 0x00,
                0x47, 0x61, 0x6D, 0x65, 0x4F, 0x62, 0x6A, 0x65, 0x63, 0x74, 0x00,
                0x47, 0x65, 0x6E, 0x65, 0x72, 0x69, 0x63, 0x20, 0x4D, 0x6F, 0x6E, 0x6F, 0x00,
                0x47, 0x72, 0x61, 0x64, 0x69, 0x65, 0x6E, 0x74, 0x4E, 0x45, 0x57, 0x00,
                0x47, 0x55, 0x49, 0x44, 0x00,
                0x47, 0x55, 0x49, 0x53, 0x74, 0x79, 0x6C, 0x65, 0x00,
                0x69, 0x6E, 0x74, 0x00,
                0x6C, 0x69, 0x73, 0x74, 0x00,
                0x6C, 0x6F, 0x6E, 0x67, 0x20, 0x6C, 0x6F, 0x6E, 0x67, 0x00,
                0x6D, 0x61, 0x70, 0x00,
                0x4D, 0x61, 0x74, 0x72, 0x69, 0x78, 0x34, 0x78, 0x34, 0x66, 0x00,
                0x4D, 0x64, 0x46, 0x6F, 0x75, 0x72, 0x00,
                0x4D, 0x6F, 0x6E, 0x6F, 0x42, 0x65, 0x68, 0x61, 0x76, 0x69, 0x6F, 0x75, 0x72, 0x00,
                0x4D, 0x6F, 0x6E, 0x6F, 0x53, 0x63, 0x72, 0x69, 0x70, 0x74, 0x00,
                0x6D, 0x5F, 0x42, 0x79, 0x74, 0x65, 0x53, 0x69, 0x7A, 0x65, 0x00,
                0x6D, 0x5F, 0x43, 0x75, 0x72, 0x76, 0x65, 0x00,
                0x6D, 0x5F, 0x45, 0x64, 0x69, 0x74, 0x6F, 0x72, 0x43, 0x6C, 0x61, 0x73, 0x73, 0x49, 0x64, 0x65, 0x6E, 0x74, 0x69, 0x66, 0x69, 0x65, 0x72, 0x00,
                0x6D, 0x5F, 0x45, 0x64, 0x69, 0x74, 0x6F, 0x72, 0x48, 0x69, 0x64, 0x65, 0x46, 0x6C, 0x61, 0x67, 0x73, 0x00,
                0x6D, 0x5F, 0x45, 0x6E, 0x61, 0x62, 0x6C, 0x65, 0x64, 0x00,
                0x6D, 0x5F, 0x45, 0x78, 0x74, 0x65, 0x6E, 0x73, 0x69, 0x6F, 0x6E, 0x50, 0x74, 0x72, 0x00,
                0x6D, 0x5F, 0x47, 0x61, 0x6D, 0x65, 0x4F, 0x62, 0x6A, 0x65, 0x63, 0x74, 0x00,
                0x6D, 0x5F, 0x49, 0x6E, 0x64, 0x65, 0x78, 0x00,
                0x6D, 0x5F, 0x49, 0x73, 0x41, 0x72, 0x72, 0x61, 0x79, 0x00,
                0x6D, 0x5F, 0x49, 0x73, 0x53, 0x74, 0x61, 0x74, 0x69, 0x63, 0x00,
                0x6D, 0x5F, 0x4D, 0x65, 0x74, 0x61, 0x46, 0x6C, 0x61, 0x67, 0x00,
                0x6D, 0x5F, 0x4E, 0x61, 0x6D, 0x65, 0x00,
                0x6D, 0x5F, 0x4F, 0x62, 0x6A, 0x65, 0x63, 0x74, 0x48, 0x69, 0x64, 0x65, 0x46, 0x6C, 0x61, 0x67, 0x73, 0x00,
                0x6D, 0x5F, 0x50, 0x72, 0x65, 0x66, 0x61, 0x62, 0x49, 0x6E, 0x74, 0x65, 0x72, 0x6E, 0x61, 0x6C, 0x00,
                0x6D, 0x5F, 0x50, 0x72, 0x65, 0x66, 0x61, 0x62, 0x50, 0x61, 0x72, 0x65, 0x6E, 0x74, 0x4F, 0x62, 0x6A, 0x65, 0x63, 0x74, 0x00,
                0x6D, 0x5F, 0x53, 0x63, 0x72, 0x69, 0x70, 0x74, 0x00,
                0x6D, 0x5F, 0x53, 0x74, 0x61, 0x74, 0x69, 0x63, 0x45, 0x64, 0x69, 0x74, 0x6F, 0x72, 0x46, 0x6C, 0x61, 0x67, 0x73, 0x00,
                0x6D, 0x5F, 0x54, 0x79, 0x70, 0x65, 0x00, 0x6D, 0x5F, 0x56, 0x65, 0x72, 0x73, 0x69, 0x6F, 0x6E, 0x00,
                0x4F, 0x62, 0x6A, 0x65, 0x63, 0x74, 0x00, 0x70, 0x61, 0x69, 0x72, 0x00,
                0x50, 0x50, 0x74, 0x72, 0x3C, 0x43, 0x6F, 0x6D, 0x70, 0x6F, 0x6E, 0x65, 0x6E, 0x74, 0x3E, 0x00,
                0x50, 0x50, 0x74, 0x72, 0x3C, 0x47, 0x61, 0x6D, 0x65, 0x4F, 0x62, 0x6A, 0x65, 0x63, 0x74, 0x3E, 0x00,
                0x50, 0x50, 0x74, 0x72, 0x3C, 0x4D, 0x61, 0x74, 0x65, 0x72, 0x69, 0x61, 0x6C, 0x3E, 0x00,
                0x50, 0x50, 0x74, 0x72, 0x3C, 0x4D, 0x6F, 0x6E, 0x6F, 0x42, 0x65, 0x68, 0x61, 0x76, 0x69, 0x6F, 0x75, 0x72, 0x3E, 0x00,
                0x50, 0x50, 0x74, 0x72, 0x3C, 0x4D, 0x6F, 0x6E, 0x6F, 0x53, 0x63, 0x72, 0x69, 0x70, 0x74, 0x3E, 0x00,
                0x50, 0x50, 0x74, 0x72, 0x3C, 0x4F, 0x62, 0x6A, 0x65, 0x63, 0x74, 0x3E, 0x00,
                0x50, 0x50, 0x74, 0x72, 0x3C, 0x50, 0x72, 0x65, 0x66, 0x61, 0x62, 0x3E, 0x00,
                0x50, 0x50, 0x74, 0x72, 0x3C, 0x53, 0x70, 0x72, 0x69, 0x74, 0x65, 0x3E, 0x00,
                0x50, 0x50, 0x74, 0x72, 0x3C, 0x54, 0x65, 0x78, 0x74, 0x41, 0x73, 0x73, 0x65, 0x74, 0x3E, 0x00,
                0x50, 0x50, 0x74, 0x72, 0x3C, 0x54, 0x65, 0x78, 0x74, 0x75, 0x72, 0x65, 0x3E, 0x00,
                0x50, 0x50, 0x74, 0x72, 0x3C, 0x54, 0x65, 0x78, 0x74, 0x75, 0x72, 0x65, 0x32, 0x44, 0x3E, 0x00,
                0x50, 0x50, 0x74, 0x72, 0x3C, 0x54, 0x72, 0x61, 0x6E, 0x73, 0x66, 0x6F, 0x72, 0x6D, 0x3E, 0x00,
                0x50, 0x72, 0x65, 0x66, 0x61, 0x62, 0x00,
                0x51, 0x75, 0x61, 0x74, 0x65, 0x72, 0x6E, 0x69, 0x6F, 0x6E, 0x66, 0x00,
                0x52, 0x65, 0x63, 0x74, 0x66, 0x00,
                0x52, 0x65, 0x63, 0x74, 0x49, 0x6E, 0x74, 0x00,
                0x52, 0x65, 0x63, 0x74, 0x4F, 0x66, 0x66, 0x73, 0x65, 0x74, 0x00,
                0x73, 0x65, 0x63, 0x6F, 0x6E, 0x64, 0x00, 0x73, 0x65, 0x74, 0x00,
                0x73, 0x68, 0x6F, 0x72, 0x74, 0x00,
                0x73, 0x69, 0x7A, 0x65, 0x00,
                0x53, 0x49, 0x6E, 0x74, 0x31, 0x36, 0x00,
                0x53, 0x49, 0x6E, 0x74, 0x33, 0x32, 0x00,
                0x53, 0x49, 0x6E, 0x74, 0x36, 0x34, 0x00,
                0x53, 0x49, 0x6E, 0x74, 0x38, 0x00,
                0x73, 0x74, 0x61, 0x74, 0x69, 0x63, 0x76, 0x65, 0x63, 0x74, 0x6F, 0x72, 0x00,
                0x73, 0x74, 0x72, 0x69, 0x6E, 0x67, 0x00,
                0x54, 0x65, 0x78, 0x74, 0x41, 0x73, 0x73, 0x65, 0x74, 0x00,
                0x54, 0x65, 0x78, 0x74, 0x4D, 0x65, 0x73, 0x68, 0x00,
                0x54, 0x65, 0x78, 0x74, 0x75, 0x72, 0x65, 0x00, 0x54, 0x65, 0x78, 0x74, 0x75, 0x72, 0x65, 0x32, 0x44, 0x00,
                0x54, 0x72, 0x61, 0x6E, 0x73, 0x66, 0x6F, 0x72, 0x6D, 0x00,
                0x54, 0x79, 0x70, 0x65, 0x6C, 0x65, 0x73, 0x73, 0x44, 0x61, 0x74, 0x61, 0x00,
                0x55, 0x49, 0x6E, 0x74, 0x31, 0x36, 0x00, 0x55, 0x49, 0x6E, 0x74, 0x33, 0x32, 0x00,
                0x55, 0x49, 0x6E, 0x74, 0x36, 0x34, 0x00, 0x55, 0x49, 0x6E, 0x74, 0x38, 0x00,
                0x75, 0x6E, 0x73, 0x69, 0x67, 0x6E, 0x65, 0x64, 0x20, 0x69, 0x6E, 0x74, 0x00,
                0x75, 0x6E, 0x73, 0x69, 0x67, 0x6E, 0x65, 0x64, 0x20, 0x6C, 0x6F, 0x6E, 0x67, 0x20, 0x6C, 0x6F, 0x6E, 0x67, 0x00,
                0x75, 0x6E, 0x73, 0x69, 0x67, 0x6E, 0x65, 0x64, 0x20, 0x73, 0x68, 0x6F, 0x72, 0x74, 0x00,
                0x76, 0x65, 0x63, 0x74, 0x6F, 0x72, 0x00,
                0x56, 0x65, 0x63, 0x74, 0x6F, 0x72, 0x32, 0x66, 0x00,
                0x56, 0x65, 0x63, 0x74, 0x6F, 0x72, 0x33, 0x66, 0x00,
                0x56, 0x65, 0x63, 0x74, 0x6F, 0x72, 0x34, 0x66, 0x00,
                0x6D, 0x5F, 0x53, 0x63, 0x72, 0x69, 0x70, 0x74, 0x69, 0x6E, 0x67, 0x43, 0x6C, 0x61, 0x73, 0x73, 0x49, 0x64, 0x65, 0x6E, 0x74, 0x69, 0x66, 0x69, 0x65, 0x72, 0x00,
                0x47, 0x72, 0x61, 0x64, 0x69, 0x65, 0x6E, 0x74, 0x00,
                0x54, 0x79, 0x70, 0x65, 0x2A, 0x00,
                0x69, 0x6E, 0x74, 0x32, 0x5F, 0x73, 0x74, 0x6F, 0x72, 0x61, 0x67, 0x65, 0x00,
                0x69, 0x6E, 0x74, 0x33, 0x5F, 0x73, 0x74, 0x6F, 0x72, 0x61, 0x67, 0x65, 0x00,
                0x42, 0x6F, 0x75, 0x6E, 0x64, 0x73, 0x49, 0x6E, 0x74, 0x00,
                0x6D, 0x5F, 0x43, 0x6F, 0x72, 0x72, 0x65, 0x73, 0x70, 0x6F, 0x6E, 0x64, 0x69, 0x6E, 0x67, 0x53, 0x6F, 0x75, 0x72, 0x63, 0x65, 0x4F, 0x62, 0x6A, 0x65, 0x63, 0x74, 0x00,
                0x6D, 0x5F, 0x50, 0x72, 0x65, 0x66, 0x61, 0x62, 0x49, 0x6E, 0x73, 0x74, 0x61, 0x6E, 0x63, 0x65, 0x00,
                0x6D, 0x5F, 0x50, 0x72, 0x65, 0x66, 0x61, 0x62, 0x41, 0x73, 0x73, 0x65, 0x74, 0x00,
                0x46, 0x69, 0x6C, 0x65, 0x53, 0x69, 0x7A, 0x65, 0x00,
                0x48, 0x61, 0x73, 0x68, 0x31, 0x32, 0x38, 0x00,
                0x00
            ])

            def __init__(self, r: BinaryReader, format: int, endian: bool):
                self.version = r.readUInt16X(endian)
                self.depth = r.readByte()
                isArrayTemp = r.readByte()
                self.isArray = isArrayTemp if format >= 0x13 else (1 if isArrayTemp != 0 else 0)
                self.typeStringOffset = r.readUInt32X(endian)
                self.nameStringOffset = r.readUInt32X(endian)
                self.size = r.readUInt32X(endian)
                self.index = r.readUInt32X(endian)
                self.flags = r.readUInt32X(endian)
                self.unknown1 = r.readBytes(8) if format >= 0x12 else None

            def getString(self, strings: list[str]) -> str:
                table = Binary_Unity.AssetsFile.TypeField_0D.GlobalTypeTreeStrings
                if (self.typeStringOffset & 0x80000000) != 0:
                    if (self.typeStringOffset & 0x7FFFFFFF) < len(table) - 1:
                        b = (self.typeStringOffset & 0x7FFFFFFF) & 0xFF
                        end = table.find(b'\x00', b)
                        return table[b:end if end >= 0 else len(table)].decode('latin1')
                    return None
                elif self.typeStringOffset < len(strings) - 1: return strings[self.typeStringOffset]
                return None

        class Type_0D:  # everything big endian
            def __init__(self, hasTypeTree: bool, r: BinaryReader, version: int, endian: bool, secondaryTypeTree: bool = False):
                self.classId = r.readInt32X(endian)
                self.unknown16_1 = r.readByte() if version >= 16 else 0
                self.scriptIndex = r.readUInt16X(endian) if version >= 17 else 0xffff
                self.scriptIDHash = None
                if self.classId < 0 or self.classId == 0x72 or self.classId == 0x7C90B5B3 or _i16(self.scriptIndex) >= 0: self.scriptIDHash = r.readGuid()  # MonoBehaviour
                self.typeHash = r.readGuid()
                self.typeFields = None
                self.strings = None
                self.deps = None
                self.headers = None
                if not hasTypeTree: return

                # has tree type
                dwVariableCount = r.readUInt32X(endian)
                dwStringTableLen = r.readUInt32X(endian)
                variableFieldsLen = dwVariableCount * (32 if version >= 0x12 else 24)
                typeTreeLen = variableFieldsLen + dwStringTableLen

                # read fields
                treeBuffer = r.readBytes(typeTreeLen)
                tr = BinaryReader(BytesIO())
                self.typeFields = tr.readFArray(lambda _: Binary_Unity.AssetsFile.TypeField_0D(tr, version, endian), dwVariableCount)

                # read strings
                appendNullTerminator = typeTreeLen == 0 or treeBuffer[typeTreeLen - 1] != 0
                tr.seek(variableFieldsLen)
                stringTable = tr.readVAStringList()
                if appendNullTerminator: stringTable.append(None)
                self.strings = stringTable

                # read secondary
                if version >= 0x15:
                    # var depListLen = (int)r.ReadUInt32E(endian); Deps = depListLen >= 0 ? r.ReadPArray("I" => r.ReadUInt32E(endian)), depListLen) : new uint[0];
                    if not secondaryTypeTree: self.deps = r.readL32PArray(None, 'I', big = endian)
                    else: self.headers = r.readVAStringList()

        class TypeField_07:  # everything big endian
            def __init__(self, hasTypeTree: bool, r: BinaryReader, version: int, endian: bool):
                self.type = r.readVAString(256)
                self.name = r.readVAString(256)
                self.size = r.readUInt32X(endian)
                self.index = 0
                if version == 2: r.skip(4)
                elif version == 3: self.index = 0xFFFFFFFF
                else: self.index = r.readUInt32X(endian)
                self.arrayFlag = r.readUInt32X(endian)
                self.flags1 = r.readUInt32X(endian)
                self.flags2 = 0xFFFFFFFF if version == 3 else r.readUInt32X(endian)
                self.children = r.readL32FArray(lambda _: Binary_Unity.AssetsFile.TypeField_07(True, r, version, endian), big = endian) if hasTypeTree else None

        class Type_07:
            def __init__(self, hasTypeTree: bool, r: BinaryReader, version: int, endian: bool):
                self.classId = r.readInt32X(endian)
                self.base = Binary_Unity.AssetsFile.TypeField_07(hasTypeTree, r, version, endian)

        class Preload:
            def __init__(self, r: BinaryReader, format: int, endian: bool):
                self.fileId = r.readUInt32X(endian)
                if format >= 0x0E: r.align()
                self.pathId = r.readUInt64X(endian) if format >= 0x0E else r.readUInt32X(endian)

        class TypeTree:
            def __init__(self, r: BinaryReader, version: int, endian: bool):  # Minimum AssetsFile format : 6
                self._fmt = version
                self.hasTypeTree = True
                self.unityVersion = None
                self.platform = 0
                self.fieldCount = 0
                self.types_Unity5 = None
                self.types_Unity4 = None
                self.dwUnknown = 0
                if version > 6:
                    self.unityVersion = r.readVAString(64)
                    if self.unityVersion[0] < '0' or self.unityVersion[0] > '9': self.fieldCount = 0; return
                    self.platform = r.readUInt32X(endian)
                else:
                    self.platform = 0
                    if version == 6: self.unityVersion = 'Unsupported 2.6+'
                    elif version == 5: self.unityVersion = 'Unsupported 2.0+'
                    else: self.unityVersion = 'Unsupported Unknown'
                    self.fieldCount = 0  # not supported
                    return

                if version >= 0x0D: self.hasTypeTree = r.readBoolean()  # Unity 5
                self.fieldCount = r.readUInt32X(endian)
                if self.fieldCount > 0:
                    if version < 0x0D: self.types_Unity4 = r.readFArray(lambda _: Binary_Unity.AssetsFile.Type_07(self.hasTypeTree, r, version, endian), self.fieldCount)
                    else: self.types_Unity5 = r.readFArray(lambda _: Binary_Unity.AssetsFile.Type_0D(self.hasTypeTree, r, version, endian), self.fieldCount)
                # actually belongs to the asset file info tree
                self.dwUnknown = r.readUInt32X(endian) if version < 0x0E else 0

        def __init__(self, r: BinaryReader):
            self.success = False
            self.header = Binary_Unity.AssetsFile.FileHeader(r); format = self.header.format; endian = self.header.bigEndian
            # simple validity check
            if format == 0 or format > 0x40: raise Exception('Bad Header')
            if format < 9: r.seek(self.header.fileSize - self.header.metadataSize + 1)
            self.tree = Binary_Unity.AssetsFile.TypeTree(r, format, endian)
            if self.tree.unityVersion[0] < '0' or self.tree.unityVersion[0] > '9': raise Exception('Bad Version')
            self.assetTablePos = r.tell()
            #
            self.assetCount = r.readUInt32X(endian)
            if format >= 0x0E and self.assetCount > 0: r.align()
            r.skip(Binary_Unity.AssetsFile.FileInfo.getSize(self.assetCount, format))
            #
            self.preloads = r.readL32FArray(lambda _: Binary_Unity.AssetsFile.Preload(r, format, endian), big = endian) if format >= 0x0B else []
            self.dependencies = r.readL32FArray(lambda _: Binary_Unity.AssetsFile.FileDependency(r, format, endian), big = endian)
            self.secondaryTypes = r.readL32FArray(lambda _: Binary_Unity.AssetsFile.Type_0D(self.tree.hasTypeTree, r, format, endian), big = endian) if format >= 0x14 else []
            self.unknown = r.readVAString()
            # verify
            self.success = self.verify(r)

        def verify(self, r: BinaryReader) -> bool:
            errorData = None
            format = self.header.format; endian = self.header.bigEndian
            if format == 0 or format > 0x40: errorData = 'Invalid file format'
            elif self.tree.unityVersion[0] == 0 or self.tree.unityVersion[0] < '0' or self.tree.unityVersion[0] > '9': errorData = f'Invalid version string of {self.tree.unityVersion}'
            else:
                log.info(f'INFO: The .assets file was built for Unity {self.tree.unityVersion}.')
                if format > 0x16 or format < 0x08: log.info("WARNING: AssetsTools (for .assets versions 8-22) wasn't tested with this .assets' version, likely parsing or writing the file won't work properly!")

                r.seek(self.assetTablePos)
                fileInfos = r.readL32FArray(lambda _: Binary_Unity.AssetsFile.FileInfo(_, format, endian), big = endian)
                log.info(f'INFO: The .assets file has {len(fileInfos)} assets (info list : {Binary_Unity.AssetsFile.FileInfo.getSizeOf(format)} bytes)')
                if len(fileInfos) > 0:
                    if self.header.metadataSize < 8: errorData = 'Invalid metadata size'
                    else:
                        lastFileInfo = fileInfos[-1]
                        if (self.header.offsFirstFile + lastFileInfo.offsCurFile + lastFileInfo.curFileSize - 1) < self.header.metadataSize: errorData = 'Last asset begins before the header ends'
                        elif len(r.peek(lambda _: _.readBytes(1), self.header.offsFirstFile + lastFileInfo.offsCurFile + lastFileInfo.curFileSize - 1, os.SEEK_SET)) != 1: errorData = 'File data are cut off'
                if errorData is None:
                    log.info('SUCCESS: The .assets file seems to be ok!')
                    return True
            log.info(f"ERROR: Invalid .assets file (error message : '{errorData}')!")
            return False

        def createTable(self, r: BinaryReader): return Binary_Unity.AssetsTable(self, r)

    class AssetsTable:
        class FileInfo:
            def __init__(self, file, r: BinaryReader, version: int, endian: bool):
                Binary_Unity.AssetsFile.FileInfo.__init__(self, r, version, endian)
                tree = file.tree
                if version >= 0x10:
                    if self.curFileTypeOrIndex >= tree.fieldCount: self.curFileType = 0x80000000; self.inheritedUnityClass = 0xffff; self.scriptIndex = 0xffff
                    else:
                        classId = tree.types_Unity5[self.curFileTypeOrIndex].classId
                        if tree.types_Unity5[self.curFileTypeOrIndex].scriptIndex != 0xffff:
                            self.curFileType = _u32(-1 - tree.types_Unity5[self.curFileTypeOrIndex].scriptIndex); self.inheritedUnityClass = classId & 0xFFFF; self.scriptIndex = tree.types_Unity5[self.curFileTypeOrIndex].scriptIndex
                        else: self.curFileType = _u32(classId); self.inheritedUnityClass = classId & 0xFFFF; self.scriptIndex = 0xffff
                else: self.curFileType = self.curFileTypeOrIndex
                self.absolutePos = file.header.offsFirstFile + self.offsCurFile

            def readName(self, r: BinaryReader, file) -> tuple[bool, str]:
                name = None
                if not Binary_Unity.AssetsTable.FileInfo.hasName(self.curFileType): return False, name
                endian = file.header.bigEndian
                r.seek(self.absolutePos)
                nameSize = r.readUInt32X(endian)
                if nameSize + 4 >= self.curFileSize or nameSize >= 4092: return False, name
                buf = r.readBytes(nameSize)
                if len(buf) != nameSize: return False, name
                for i in range(nameSize):
                    if buf[i] < 0x20: return False, name
                name = bytes(buf).decode('ascii')
                return True, name

            @staticmethod
            def hasName(type: int) -> bool:
                match type:
                    case 21 | 27 | 28 | 43 | 48 | 49 | 62 | 72 | 74 | 83 | 84 | 86 | 89 | 90 | 91 | 93 | 109 | 115 | 117 | 121 | 128 | 134 | 142 | 150 | 152 | 156 | 158 | 171 | 184 | 185 | 186 | 187 | 188 | 194 | 200 | 207 | 213 | 221 | 226 | 228 | 237 | 238 | 240 | 258 | 271 | 272 | 273 | 290 | 319 | 329 | 363 | 850595691 | 1480428607 | 687078895 | 825902497 | 2083778819 | 1953259897 | 2058629509: return True
                    case _: return False

        def __init__(self, file, r: BinaryReader):
            self.file = file
            format = file.header.format; endian = file.header.bigEndian
            r.seek(file.assetTablePos)
            self.fileInfos = r.readL32FArray(lambda _: Binary_Unity.AssetsTable.FileInfo(file, _, format, endian), big = endian)

    class AssetType:
        class ValueType:
            None_ = 0
            Bool = 1
            Int8 = 2
            UInt8 = 3
            Int16 = 4
            UInt16 = 5
            Int32 = 6
            UInt32 = 7
            Int64 = 8
            UInt64 = 9
            Float = 10
            Double = 11
            String = 12
            Array = 13
            ByteArray = 14

        class TypeArray:
            def __init__(self):
                self.size = 0

        class TypeValue:
            SizeOf = 8

            def __init__(self, type: int, value: object):
                self.type = type
                self.value = None
                if isinstance(value, Binary_Unity.AssetType.TypeValue):
                    self.value = value.value
                else:
                    self.set(value)

            def set(self, valueContainer: object, contType: int = 0) -> None:
                mismatch = False
                self.value = None
                VT = Binary_Unity.AssetType.ValueType
                match self.type:
                    case VT.None_: pass
                    case VT.Bool:
                        if contType >= VT.None_ and contType <= VT.UInt64: self.value = bool(valueContainer)
                        else: mismatch = True
                    case VT.Int8 | VT.UInt8:
                        if contType >= VT.None_ and contType <= VT.UInt64: self.value = int(valueContainer)
                        else: mismatch = True
                    case VT.Int16 | VT.UInt16:
                        if contType == VT.None_ or (contType >= VT.Int16 and contType <= VT.UInt64): self.value = int(valueContainer)
                        else: mismatch = True
                    case VT.Int32 | VT.UInt32:
                        if contType == VT.None_ or (contType >= VT.Int32 and contType <= VT.UInt64): self.value = int(valueContainer)
                        else: mismatch = True
                    case VT.Int64 | VT.UInt64:
                        if contType == VT.None_ or (contType >= VT.Int64 and contType <= VT.UInt64): self.value = int(valueContainer)
                        else: mismatch = True
                    case VT.Float:
                        if contType == VT.None_ or contType == VT.Float: self.value = float(valueContainer)
                        else: mismatch = True
                    case VT.Double:
                        if contType == VT.None_ or contType == VT.Double: self.value = float(valueContainer)
                        else: mismatch = True
                    case VT.String:
                        if contType == VT.None_ or contType == VT.String: self.value = valueContainer
                        else: mismatch = True
                    case VT.Array:
                        if contType == VT.None_ or contType == VT.Array: self.value = valueContainer
                        else: mismatch = True
                    case VT.ByteArray:
                        if contType == VT.None_ or contType == VT.ByteArray: self.value = valueContainer
                        else: mismatch = True
                if mismatch: raise Exception('TypeValue::Set: Mismatching value type supplied.')

            def asArray(self): return self.value if self.type == Binary_Unity.AssetType.ValueType.Array else None
            def asByteArray(self): return self.value if self.type == Binary_Unity.AssetType.ValueType.ByteArray else None
            def asString(self): return self.value if self.type == Binary_Unity.AssetType.ValueType.String else None
            def asBool(self) -> bool:
                VT = Binary_Unity.AssetType.ValueType
                match self.type:
                    case VT.Float | VT.Double | VT.String | VT.ByteArray | VT.Array: return False
                    case _: return bool(self.value)
            def asInt(self) -> int:
                VT = Binary_Unity.AssetType.ValueType
                match self.type:
                    case VT.Float: return int(self.value)
                    case VT.Double: return int(self.value)
                    case VT.String | VT.ByteArray | VT.Array: return 0
                    case VT.Int8: return int(self.value)
                    case VT.Int16: return int(self.value)
                    case VT.Int64: return int(self.value)
                    case _: return int(self.value) if self.value is not None else 0
            def asUInt(self) -> int:
                VT = Binary_Unity.AssetType.ValueType
                match self.type:
                    case VT.Float: return int(self.value)
                    case VT.Double: return int(self.value)
                    case VT.String | VT.ByteArray | VT.Array: return 0
                    case _: return int(self.value) if self.value is not None else 0
            def asInt64(self) -> int:
                VT = Binary_Unity.AssetType.ValueType
                match self.type:
                    case VT.Float: return int(self.value)
                    case VT.Double: return int(self.value)
                    case VT.String | VT.ByteArray | VT.Array: return 0
                    case VT.Int8 | VT.Int16 | VT.Int32: return int(self.value)
                    case _: return int(self.value) if self.value is not None else 0
            def asUInt64(self) -> int:
                VT = Binary_Unity.AssetType.ValueType
                match self.type:
                    case VT.Float: return int(self.value)
                    case VT.Double: return int(self.value)
                    case VT.String | VT.ByteArray | VT.Array: return 0
                    case _: return int(self.value) if self.value is not None else 0
            def asFloat(self) -> float:
                VT = Binary_Unity.AssetType.ValueType
                match self.type:
                    case VT.Float: return float(self.value)
                    case VT.Double: return float(self.value)
                    case VT.String | VT.ByteArray | VT.Array: return 0
                    case VT.Int8 | VT.Int16 | VT.Int32 | VT.Int64: return float(self.value)
                    case _: return float(self.value) if self.value is not None else 0
            def asDouble(self) -> float:
                VT = Binary_Unity.AssetType.ValueType
                match self.type:
                    case VT.Float: return float(self.value)
                    case VT.Double: return float(self.value)
                    case VT.String | VT.ByteArray | VT.Array: return 0
                    case VT.Int8 | VT.Int16 | VT.Int32 | VT.Int64: return float(self.value)
                    case _: return float(self.value) if self.value is not None else 0

        class TypeTemplateField:
            def __init__(self):
                self.name = None
                self.type = None
                self.valueType = Binary_Unity.AssetType.ValueType.None_
                self.isArray = False
                self.align = False
                self.hasValue = False
                self.children = None

            @staticmethod
            def _RecursiveMakeValues(template, r: BinaryReader, maxFilePos: int, valueFields: list, endian: bool) -> None:
                VT = Binary_Unity.AssetType.ValueType
                curValue = None
                if template.isArray:
                    if template.children is None or len(template.children) != 2: pass  # Debug.Assert(false)
                    if template.children[0].valueType == VT.Int32 or template.children[0].valueType == VT.UInt32: pass  # Debug.Assert(false)
                    arrayLen = r.readUInt32X(endian)
                    if template.type is not None and template.type.lower() == 'typelessdata':
                        curRawData = r.readBytes(arrayLen)
                        if r.tell() <= maxFilePos:
                            curValue = Binary_Unity.AssetType.TypeValue(VT.ByteArray, curRawData)
                            valueFields.append(Binary_Unity.AssetType.TypeValueField(curValue, template, 0, None))
                    else:
                        arr = Binary_Unity.AssetType.TypeArray(); arr.size = arrayLen
                        curValue = Binary_Unity.AssetType.TypeValue(VT.Array, arr)
                        arrayItemList = [None] * arrayLen
                        valueFields.append(Binary_Unity.AssetType.TypeValueField(curValue, template, arrayLen, arrayItemList))
                        for i in range(arrayLen):
                            arrayItemList[i] = valueFields[-1]
                            Binary_Unity.AssetType.TypeTemplateField._RecursiveMakeValues(template.children[1], r, maxFilePos, valueFields, endian)
                            if r.tell() > maxFilePos: break
                    if template.align: r.align()
                elif template.valueType == VT.String:
                    stringLen = r.readUInt32X(endian)
                    if (r.tell() + stringLen) > maxFilePos: stringLen = maxFilePos - r.tell()
                    bytes_ = r.readBytes(stringLen)
                    curValue = Binary_Unity.AssetType.TypeValue(VT.String, bytes(bytes_).decode('ascii'))
                    valueFields.append(Binary_Unity.AssetType.TypeValueField(curValue, template, 0, None))
                    if template.align or (template.children is not None and len(template.children) > 0 and template.children[0].align): r.align()
                elif template.children is None or len(template.children) == 0:
                    valueContainer = None
                    match template.valueType:
                        case VT.Bool | VT.Int8 | VT.UInt8: valueContainer = r.readByte()
                        case VT.Int16 | VT.UInt16: valueContainer = r.readUInt16X(endian)
                        case VT.Int32 | VT.UInt32: valueContainer = r.readUInt32X(endian)
                        case VT.Float: valueContainer = r.readSingleX(endian)
                        case VT.Int64 | VT.UInt64: valueContainer = r.readUInt64X(endian)
                        case VT.Double: valueContainer = r.readDoubleX(endian)
                        case VT.String: pass
                    if template.align: r.align()
                    if r.tell() <= maxFilePos:
                        curValue = Binary_Unity.AssetType.TypeValue(template.valueType, valueContainer)
                        valueFields.append(Binary_Unity.AssetType.TypeValueField(curValue, template, 0, None))

            def makeValue(self, r: BinaryReader, fileLen: int, ppValueField: list, endian: bool) -> None:
                firstPosition = r.tell()
                valueFields = []
                Binary_Unity.AssetType.TypeTemplateField._RecursiveMakeValues(self, r, firstPosition + fileLen, valueFields, endian)
                ppValueField[:] = valueFields
                return

            def from0D(self, type, fieldIndex: int) -> bool:
                if type.typeFields is None or len(type.typeFields) <= fieldIndex: return False
                typeField = type.typeFields[fieldIndex]
                self.type = typeField.getString(type.strings)
                self.name = typeField.getString(type.strings)
                self.valueType = Binary_Unity.AssetType.TypeTemplateField.getValueTypeByTypeName(self.type) if self.type else Binary_Unity.AssetType.ValueType.None_
                self.isArray = (typeField.isArray & 1) != 0
                if self.isArray: self.valueType = Binary_Unity.AssetType.ValueType.Array
                self.align = (typeField.flags & 0x4000) != 0

                newChildCount = 0; directChildDepth = 0
                for i in range(fieldIndex + 1, len(type.typeFields)):
                    if type.typeFields[i].depth <= typeField.depth: break
                    if directChildDepth == 0: directChildDepth = type.typeFields[i].depth; newChildCount += 1
                    elif type.typeFields[i].depth == directChildDepth: newChildCount += 1
                self.hasValue = newChildCount == 0
                self.children = [Binary_Unity.AssetType.TypeTemplateField() for _ in range(newChildCount)]
                childIndex = 0; ret = True
                for i in range(fieldIndex + 1, len(type.typeFields)):
                    if type.typeFields[i].depth <= typeField.depth: break
                    if type.typeFields[i].depth == directChildDepth:
                        if not self.children[childIndex].from0D(type, i): ret = False
                        childIndex += 1
                return ret

            def fromClassDatabase(self, file, type, fieldIndex: int) -> bool:
                if len(type.fields) <= fieldIndex: return False
                typeField = type.fields[fieldIndex]
                self.isArray = (typeField.isArray & 1) != 0
                self.name = typeField.fieldName.getString(file)
                self.type = typeField.typeName.getString(file)
                self.valueType = Binary_Unity.AssetType.TypeTemplateField.getValueTypeByTypeName(self.type) if self.type else Binary_Unity.AssetType.ValueType.None_
                self.align = (typeField.flags2 & 0x4000) != 0

                newChildCount = 0
                directChildDepth = 0
                for i in range(fieldIndex + 1, len(type.fields)):
                    if type.fields[i].depth <= typeField.depth: break
                    if directChildDepth == 0: directChildDepth = type.fields[i].depth; newChildCount += 1
                    elif type.fields[i].depth == directChildDepth: newChildCount += 1
                self.hasValue = len(type.fields) <= fieldIndex + 1 or newChildCount == 0
                self.children = [Binary_Unity.AssetType.TypeTemplateField() for _ in range(newChildCount)]
                childIndex = 0; ret = True
                for i in range(fieldIndex + 1, len(type.fields)):
                    if type.fields[i].depth <= typeField.depth: break
                    if type.fields[i].depth == directChildDepth:
                        if not self.children[childIndex].fromClassDatabase(file, type, i): ret = False
                        childIndex += 1
                return ret

            def from07(self, typeField) -> bool:
                self.isArray = typeField.arrayFlag != 0
                self.align = (typeField.flags2 & 0x4000) != 0
                self.name = typeField.name
                self.type = typeField.type
                self.valueType = Binary_Unity.AssetType.TypeTemplateField.getValueTypeByTypeName(self.type) if self.type is not None and len(self.type) != 0 else Binary_Unity.AssetType.ValueType.None_
                self.hasValue = typeField.children is None or len(typeField.children) == 0
                n = 0 if typeField.children is None else len(typeField.children)
                self.children = [Binary_Unity.AssetType.TypeTemplateField() for _ in range(n)]
                for i in range(n):
                    if not self.children[i].from07(typeField.children[i]): return False
                return True

            @staticmethod
            def getValueTypeByTypeName(type: str) -> int:
                VT = Binary_Unity.AssetType.ValueType
                t = type.lower() if type is not None else ''
                if t == 'string': return VT.String
                elif t == 'sint8' or t == 'char': return VT.Int8
                elif t == 'uint8' or t == 'unsigned char': return VT.UInt8
                elif t == 'sint16' or t == 'short': return VT.Int16
                elif t == 'uint16' or t == 'unsigned short': return VT.UInt16
                elif t == 'sint32' or t == 'int' or t == 'type*': return VT.Int32
                elif t == 'uint32' or t == 'unsigned int': return VT.UInt32
                elif t == 'sint64' or t == 'long': return VT.Int64
                elif t == 'uint64' or t == 'filesize' or t == 'unsigned long': return VT.UInt64
                elif t == 'float': return VT.Float
                elif t == 'double': return VT.Double
                elif t == 'bool': return VT.Bool
                else: return VT.None_

        class TypeValueField:
            SizeOf = 0
            Empty = None

            def __init__(self, value = None, template = None, childrenCount: int = 0, children = None):
                self.value = value
                self.templateField = template
                self.children = children

            def getByName(self, name: str):
                if self.children is not None and len(self.children) >= 0:
                    for child in self.children:
                        if child.templateField is not None and child.templateField.name == name: return child
                return Binary_Unity.AssetType.TypeValueField.Empty

            def getByIndex(self, index: int):
                if self.children is None or len(self.children) == 0 or index >= len(self.children): return Binary_Unity.AssetType.TypeValueField.Empty
                return self.children[index]

            def write(self, w, endian: bool) -> None:
                VT = Binary_Unity.AssetType.ValueType
                doPadding = self.templateField.align
                if (self.templateField.children is None or len(self.templateField.children) == 0) and self.value is not None and self.value.type != VT.ByteArray:
                    match self.templateField.valueType:
                        case VT.Bool | VT.Int8 | VT.UInt8: w.writeByte(self.value.asInt() & 0xff)
                        case VT.Int16 | VT.UInt16: w.writeUInt16X(self.value.asInt() & 0xffff, endian)
                        case VT.Int32 | VT.UInt32: w.writeUInt32X(_u32(self.value.asInt()), endian)
                        case VT.Int64 | VT.UInt64: w.writeUInt64X(self.value.asInt64() & 0xFFFFFFFFFFFFFFFF, endian)
                        case VT.Float: w.writeSingleX(self.value.asFloat(), endian)
                        case VT.Double: w.writeDoubleX(self.value.asDouble(), endian)
                elif self.value is not None and self.value.type == VT.String:
                    strVal = (self.value.asString() or '').encode('ascii')
                    w.writeUInt32E(len(strVal))
                    w.write(strVal)
                    if self.templateField.children is not None and len(self.templateField.children) == 1 and self.templateField.children[0].align: doPadding = True
                elif self.value is not None and (self.value.type == VT.Array or self.value.type == VT.ByteArray):
                    if self.value.type == VT.ByteArray:
                        bytes_ = self.value.asByteArray()
                        w.writeUInt32X(len(bytes_), endian)
                        w.write(bytes_)
                    else:
                        curArrLen = self.value.asArray().size
                        w.writeUInt32X(curArrLen, endian)
                        for i in range(curArrLen): self.children[i].write(w, endian)
                    if self.templateField.children is not None and len(self.templateField.children) == 1 and self.templateField.children[0].align: doPadding = True  # For special case: String overwritten with ByteArray value.
                elif self.children is not None and len(self.children) > 0:
                    for i in range(len(self.children)): self.children[i].write(w, endian)
                if doPadding:
                    paddingLen = 3 - (((int(w.tell() & 3) - 1) & 3))
                    # if (paddingLen > 0)
                    # {
                    #     dwValueTmp = 0;
                    #     w.Write(paddingLen, &dwValueTmp);
                    # }

            def getByteSize(self, filePos: int) -> int:
                VT = Binary_Unity.AssetType.ValueType
                doPadding = self.templateField.align
                if (self.templateField.children is None or len(self.templateField.children) == 0) and self.value is not None:
                    match self.templateField.valueType:
                        case VT.Bool | VT.Int8 | VT.UInt8: filePos += 1
                        case VT.Int16 | VT.UInt16: filePos += 2
                        case VT.Int32 | VT.UInt32 | VT.Float: filePos += 4
                        case VT.Int64 | VT.UInt64 | VT.Double: filePos += 8
                elif self.templateField.valueType == VT.String and self.value is not None:
                    filePos += 4 + len(self.value.asString())
                    if self.templateField.children is not None and len(self.templateField.children) > 0 and self.templateField.children[0].align: doPadding = True
                elif self.templateField.isArray and self.value is not None:
                    filePos += 4
                    if self.templateField.type is not None and self.templateField.type.lower() == 'typelessdata': filePos += len(self.value.asByteArray())
                    else:
                        for i in range(self.value.asArray().size): filePos = self.children[i].getByteSize(filePos)
                elif self.children is not None and len(self.children) > 0:
                    for i in range(len(self.children)): filePos = self.children[i].getByteSize(filePos)
                if doPadding: filePos = (filePos + 3) & (~3)
                return filePos

    #endregion

    # File : CLASSDATABASE
    #region File : CLASSDATABASE

    class ClassDatabaseFile:
        class FileString:
            Empty = None

            def __init__(self, r: BinaryReader = None):
                self.fromStringTable = False
                self.stringTableOffset = 0
                self.string = None
                if r is not None:
                    self.fromStringTable = True
                    self.stringTableOffset = r.readUInt32()
                    self.string = None

            def getString(self, file) -> str:
                if not self.fromStringTable: return self.string
                if self.stringTableOffset >= file.header.stringTableLen: return ''
                return file.strings[self.stringTableOffset]

        class TypeField:
            def __init__(self, r: BinaryReader, version: int):  # reads version 0,1,2,3
                self.typeName = Binary_Unity.ClassDatabaseFile.FileString(r)
                self.fieldName = Binary_Unity.ClassDatabaseFile.FileString(r)
                self.depth = r.readByte()
                self.isArray = r.readByte()
                self.size = r.readUInt32()
                self.version = 1
                if version < 1:
                    index = r.readUInt32()
                    if (index & 0x80000000) != 0: self.version = r.readUInt16()
                elif version >= 3: self.version = r.readUInt16()
                self.flags2 = r.readUInt32()

        class Type:
            def __init__(self, r: BinaryReader, version: int, flags: int):
                self.classId = r.readUInt32()
                self.baseClass = r.readUInt32()
                self.name = Binary_Unity.ClassDatabaseFile.FileString(r)
                self.assemblyFileName = Binary_Unity.ClassDatabaseFile.FileString(r) if (flags & 1) != 0 else Binary_Unity.ClassDatabaseFile.FileString.Empty
                self.fields = []
                fieldCount = r.readUInt32()
                for i in range(fieldCount): self.fields.append(Binary_Unity.ClassDatabaseFile.TypeField(r, version))

            def makeTypeHash(self, file) -> bytes:
                md5 = hashlib.md5()
                for field in self.fields:
                    md5.update((field.typeName.getString(file) or '').encode('utf-8'))
                    md5.update((field.fieldName.getString(file) or '').encode('utf-8'))
                    md5.update(int(field.size).to_bytes(4, 'little'))
                    md5.update(int(field.isArray).to_bytes(4, 'little'))
                    md5.update(int(field.version).to_bytes(4, 'little'))
                    md5.update(int(field.flags2 & 0x4000).to_bytes(4, 'little'))
                return md5.digest()

            @staticmethod
            def makeScriptId(scriptName: str, scriptNamespace: str, scriptAssembly: str) -> bytes:
                md5 = hashlib.md5()
                md5.update((scriptName or '').encode('utf-8'))
                md5.update((scriptNamespace or '').encode('utf-8'))
                md5.update((scriptAssembly or '').encode('utf-8'))
                return md5.digest()

        class FileHeader:
            Header_CLDB = ord('c') << 24 | ord('l') << 16 | ord('d') << 8 | ord('b')

            def __init__(self, r: BinaryReader):
                self.header = r.readUInt32()
                if self.header != Binary_Unity.ClassDatabaseFile.FileHeader.Header_CLDB: raise Exception('Bad Header')
                self.fileVersion = r.readByte()
                self.flags = r.readByte() if self.fileVersion >= 4 else 0
                if self.fileVersion >= 2:
                    self.compressionType = r.readByte()
                    self.compressedSize = r.readUInt32()
                    self.uncompressedSize = r.readUInt32()
                else:
                    self.compressionType = 0
                    self.compressedSize = self.uncompressedSize = 0
                if self.fileVersion == 0: r.skip(r.readByte()); self.unityVersions = []
                else: self.unityVersions = r.readL8FArray(lambda _: bytes(_.readBytes(_.readByte())).decode('ascii'))
                self.stringTableLen = r.readUInt32()
                self.stringTablePos = r.readUInt32()

        class FileRef:
            def __init__(self):
                self.offset = 0
                self.length = 0
                self.name = None

        class PackageHeader:
            def __init__(self, r: BinaryReader):
                raise NotImplementedError()

        class DatabasePackage:
            def __init__(self, r: BinaryReader):
                raise NotImplementedError()

        def __init__(self, r: BinaryReader):
            self.valid = False
            self.dontFreeStringTable = False
            self.header = Binary_Unity.ClassDatabaseFile.FileHeader(r)
            compressedFilePos = r.tell(); postHeaderPos = r.tell()
            ds = r.f
            if self.header.compressionType != 0 and self.header.compressionType < 3:
                try:
                    match self.header.compressionType:
                        case 1: ds = BytesIO(decompressLz4(r, int(self.header.compressedSize), int(self.header.uncompressedSize)))
                        case 2: ds = BytesIO(decompressLzma(r, int(self.header.compressedSize) - LZMAPropsSize, int(self.header.uncompressedSize)))
                    if _streamLength(ds) != self.header.uncompressedSize: return
                except Exception: return
            version = self.header.fileVersion; flags = self.header.flags
            self.classes = r.readL32FArray(lambda _: Binary_Unity.ClassDatabaseFile.Type(_, version, flags))
            self.strings = None

    #endregion

    # File : BUNDLE
    #region File : BUNDLE

    class BundleFile:
        class HeaderFlag:
            Compressed = 0x3F          # (flags & 0x3F) is the compression mode (0 = none; 1 = LZMA; 2-3 = LZ4)
            HasDirectoryInfo = 0x40    # (flags & 0x40) says whether the bundle has directory info
            ListAtEnd = 0x80           # (flags & 0x80) says whether the block and directory list is at the end
            Unknown = 0x100

        class Directory:
            def __init__(self):
                self.offset = 0
                self.decompressedSize = 0
                self.flags = 0
                self.name = None

        class Block:
            def __init__(self):
                self.decompressedSize = 0
                self.compressedSize = 0
                self.flags = 0

        class BlockAndDirectory:
            def __init__(self, r: BinaryReader):
                self.checksumLow = r.readUInt64()
                self.checksumHigh = r.readUInt64()
                def readBlock(_):
                    b = Binary_Unity.BundleFile.Block()
                    b.decompressedSize = _.readUInt32E()
                    b.compressedSize = _.readUInt32E()
                    b.flags = _.readUInt16E()
                    return b
                def readDirectory(_):
                    d = Binary_Unity.BundleFile.Directory()
                    d.offset = _.readUInt64E()
                    d.decompressedSize = _.readUInt64E()
                    d.flags = _.readUInt32E()
                    d.name = _.readVAString(400)
                    return d
                self.blocks = r.readL32FArray(readBlock, big = True)
                self.directories = r.readL32FArray(readDirectory, big = True)

        def getU6InfoOffset(self) -> int:
            HF = Binary_Unity.BundleFile.HeaderFlag
            if (self.flags & HF.ListAtEnd) != 0: return -1 if self.fileSize == 0 else int(self.fileSize - self.compressedSize)
            else:
                # if (Signature == "UnityWeb" || Signature == "UnityRaw") return 9L;
                ret = len(self.minPlayerVersion) + len(self.fileEngineVersion) + 0x1A
                ret += 0x0A if (self.flags & HF.Unknown) != 0 else len(self.signature) + 1
                if self.fileVersion >= 7: ret = (ret + 15) & ~15  # 16 byte alignment
                return ret

        def getU6DataOffset(self) -> int:
            HF = Binary_Unity.BundleFile.HeaderFlag
            ret = 0
            if self.signature == 'UnityArchive': return int(self.compressedSize)
            elif self.signature == 'UnityFS' or self.signature == 'UnityWeb':
                ret = len(self.minPlayerVersion) + len(self.fileEngineVersion) + 0x1A
                ret += 0x0A if (self.flags & HF.Unknown) != 0 else len(self.signature) + 1
                if self.fileVersion >= 7: ret = (ret + 15) & ~15  # 16 byte alignment
            if (self.flags & HF.ListAtEnd) == 0: ret += int(self.compressedSize)
            return ret

        def __init__(self, r: BinaryReader):
            HF = Binary_Unity.BundleFile.HeaderFlag
            self.success = False
            self.signature = r.readVAString(13)
            self.fileVersion = 6 if self.signature == 'UnityArchive' else r.readUInt32E()
            self.minPlayerVersion = None
            self.fileEngineVersion = None
            self.fileSize = 0
            self.blocks3 = None
            self.directories3 = None
            self.blockAndDirectory6 = None
            self.minimumStreamedBytes = 0
            self.dataOffs = 0
            self.numberOfAssetsToDownload = 0
            self.unknown2 = 0
            self.unknown3 = 0
            self.compressedSize = 0
            self.decompressedSize = 0
            self.flags = 0
            # early exit
            if self.fileVersion >= 6:
                if self.fileVersion != 6 and self.fileVersion != 7: log.info('That file version is unknown!'); return
            elif self.fileVersion == 3:
                if not self.signature.lower().startswith('unityraw') or not self.signature.lower().startswith('unityweb'): log.info('AssetBundleHeader : Unknown file type!'); return

            # parse remaining header
            self.minPlayerVersion = r.readVAString(24)
            self.fileEngineVersion = r.readVAString(64)
            hasCompression = False
            if self.fileVersion >= 6:
                self.fileSize = r.readUInt64E()
                self.compressedSize = r.readUInt32E()
                self.decompressedSize = r.readUInt32E()
                self.flags = r.readUInt32E()
                if self.signature == 'UnityArchive': self.flags |= HF.HasDirectoryInfo
                elif self.signature == 'UnityWeb': self.signature = 'UnityFS'; self.flags |= HF.Unknown
                elif self.signature == 'UnityRaw': self.flags |= HF.HasDirectoryInfo
                # read asset
                ds = r.f
                ds.seek(self.getU6InfoOffset(), os.SEEK_SET)
                if (self.flags & HF.Compressed) != 0:
                    compressionType = self.flags & 0x3F
                    if compressionType < 4:
                        hasCompression = True
                        try:
                            decompressSuccess = False
                            match compressionType:
                                case 0:
                                    if self.compressedSize == self.decompressedSize: decompressSuccess = True
                                case 1: ds = BytesIO(decompressLzma(r, int(self.compressedSize), int(self.decompressedSize))); decompressSuccess = True
                                case 2 | 3: ds = BytesIO(decompressLz4(r, int(self.compressedSize), int(self.decompressedSize))); decompressSuccess = True
                            if not decompressSuccess or _streamLength(ds) != self.decompressedSize: return
                        except Exception:
                            log.info('AssetBundleFile.Read : Failed to decompress the directory!')
                            raise
                if hasCompression or (self.flags & HF.Compressed) == 0:
                    dr = BinaryReader(ds, leaveOpen = True)
                    self.blockAndDirectory6 = Binary_Unity.BundleFile.BlockAndDirectory(dr)
            elif self.fileVersion == 3:
                self.minimumStreamedBytes = r.readUInt32E()
                self.dataOffs = r.readUInt32E()
                self.numberOfAssetsToDownload = r.readUInt32E()
                def readBlock3(_):
                    b = Binary_Unity.BundleFile.Block()
                    b.compressedSize = _.readUInt32E()
                    b.decompressedSize = _.readUInt32E()
                    return b
                self.blocks3 = r.readL32FArray(readBlock3, big = True)
                if self.fileVersion >= 2: self.fileSize = r.readUInt32E()
                if self.fileVersion >= 3: self.unknown2 = r.readUInt32E()
                self.unknown3 = r.readByte()
                #
                if self.signature.startswith('UnityRaw'):  # compressed bundles only have an uncompressed header
                    r.seek(self.dataOffs)
                    def readDirectory3(_):
                        d = Binary_Unity.BundleFile.Directory()
                        d.name = _.readVAString(400)
                        d.offset = _.readUInt32E()
                        d.decompressedSize = _.readUInt32E()
                        return d
                    self.directories3 = r.readL32FArray(readDirectory3, big = True)
                else: return
            else: log.info('AssetBundleFile.Read : Unknown file version!'); return

            # verify
            self.success = self.verify()

        def write(self, w) -> None:
            w.writeZAString(self.signature)
            w.writeUInt32E(self.fileVersion)
            w.writeZAString(self.minPlayerVersion)
            w.writeZAString(self.fileEngineVersion)
            if self.fileVersion >= 6:
                w.writeUInt64E(self.fileSize)
                w.writeUInt32E(self.compressedSize)
                w.writeUInt32E(self.decompressedSize)
                w.writeUInt32E(self.flags)
                if self.signature == 'UnityWeb' or self.signature == 'UnityRaw': w.writeByte(0)
                if self.fileVersion >= 7: w.align(16)
            elif self.fileVersion == 3:
                w.writeUInt32E(self.dataOffs)
                w.writeUInt32E(self.numberOfAssetsToDownload)
                w.writeL32FArray(None, self.blocks3, lambda _, v: (_.writeUInt32E(v.compressedSize), _.writeUInt32E(v.decompressedSize)), True)
                if self.fileVersion >= 2: w.writeUInt32E(self.fileSize)
                if self.fileVersion >= 3: w.writeUInt32E(self.unknown2)
                w.writeUInt32E(self.unknown3)

        def verify(self) -> bool:
            HF = Binary_Unity.BundleFile.HeaderFlag
            if self.fileVersion >= 6:
                if self.blockAndDirectory6 is None:
                    if (self.flags & HF.Compressed) != 0: return True
                    log.info('[ERROR] Unable to process the bundle directory.')
                    return False
                else:
                    for block in self.blockAndDirectory6.blocks:
                        if (block.flags & 0x3F) != 0: return True
                    return True
            elif self.fileVersion == 3:
                if self.signature == 'UnityWeb': return True
                elif self.blocks3 is None: log.info('[ERROR] Unable to process the bundle directory.'); return False
                return True
            log.info('Open as bundle: [ERROR] Unknown bundle file version.')
            return False

        def unpack(self) -> bool:
            HF = Binary_Unity.BundleFile.HeaderFlag
            w = open(r'C:\T_\temp', 'wb')
            try:
                if self.fileVersion >= 6:
                    compressionType = self.flags & 0x3F
                    if compressionType >= 4: return False
                    if (self.flags & HF.Unknown) != 0: self.signature = 'UnityWeb'
                    self.write(w)
                    if (self.flags & HF.Unknown) != 0: self.signature = 'UnityFS'
                    curFilePos = self.getU6InfoOffset()
                    curUpFilePos = curFilePos
                    try:
                        # var decompressSuccess = false;
                        # switch (compressionType)
                        # {
                        #     case 0: if (compressedSize == bundleHeader6.decompressedSize) decompressSuccess = true; break;
                        #     case 1: ds = new MemoryStream(r.DecompressLzma((int)CompressedSize, (int)DecompressedSize)); decompressSuccess = true; break;
                        #     case 2: case 3: ds = new MemoryStream(r.DecompressLz4((int)CompressedSize, (int)DecompressedSize)); decompressSuccess = true; break;
                        # }
                        pass
                    except Exception:
                        log.info('AssetBundleFile.Read : Failed to decompress the directory!')
                        raise
                elif self.fileVersion == 3:
                    if self.signature != 'UnityWeb': return False
                return False
            finally:
                w.close()

        def createTable(self, r: BinaryReader): return Binary_Unity.BundleTable(self, r)

    class BundleTable:
        def __init__(self, file, r: BinaryReader):
            self.file = file
            # var format = file.Header.Format; var endian = file.Header.BigEndian;
            # r.Position(file.AssetTablePos);
            # FileInfos = r.ReadL32EArray((_, b) => new FileInfo(file, _, format, endian), endian);

    #endregion

    # File : RESOURCES
    #region File : RESOURCES

    class ResourcesFile:
        def __init__(self, r: BinaryReader):
            self.success = False

    #endregion

    # File : GENERIC
    #region File : GENERIC

    class GenericFile:
        pass

    #endregion

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        # try-bundle
        bundleFile = Binary_Unity.BundleFile(r)
        if bundleFile.success:
            # var table = bundleFile.CreateTable(r);
            return

        # try-asset
        r.seek(0)
        assetsFile = Binary_Unity.AssetsFile(r)
        if assetsFile.success:
            table = assetsFile.createTable(r)
            return

        # try-resources
        r.seek(0)
        resourcesFile = Binary_Unity.ResourcesFile(r)
        if resourcesFile.success:
            return

        # var files = source.Files = new List<FileMetadata>();
        # var arc = (P4kFile)(source.Tag = new P4kFile(r.BaseStream) { Key = Key });
        # foreach (ZipEntry entry in arc)
        # {
        #     var metadata = new FileMetadata
        #     {
        #         Path = entry.Name.Replace('\\', '/'),
        #         Crypted = entry.IsCrypted,
        #         PackedSize = entry.CompressedSize,
        #         FileSize = entry.Size,
        #         Tag = entry,
        #     };
        #     files.Add(metadata);
        # }
        return

    def write(self, source: BinaryArchive, w, tag: object = None) -> None:
        # source.UseBinaryReader = false;
        # var files = source.Files;
        # var arc = (P4kFile)(source.Tag = new P4kFile(w.BaseStream) { Key = Key });
        # arc.BeginUpdate();
        # foreach (var file in files)
        # {
        #     var entry = (ZipEntry)(file.Tag = new ZipEntry(Path.GetFileName(file.Path)));
        #     arc.Add(entry);
        #     source.PakBinary.WriteDataAsync(source, w, file, null, null);
        # }
        # arc.CommitUpdate();
        return

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None):
        # var arc = (P4kFile)source.Tag;
        # var entry = (ZipEntry)file.Tag;
        # try
        # {
        #     using var input = arc.GetInputStream(entry);
        #     if (!input.CanRead) { Log.Info($"Unable to read stream for file: {file.Path}"); exception?.Invoke(file, $"Unable to read stream for file: {file.Path}"); return Task.FromResult(System.IO.Stream.Null); }
        #     var s = new MemoryStream();
        #     input.CopyTo(s);
        #     s.Position = 0;
        #     return Task.FromResult((Stream)s);
        # }
        # catch (Exception e) { Log.Info($"{file.Path} - Exception: {e.Message}"); exception?.Invoke(file, $"{file.Path} - Exception: {e.Message}"); return Task.FromResult(System.IO.Stream.Null); }
        return None

#endregion

Binary_Unity.AssetType.TypeValueField.Empty = Binary_Unity.AssetType.TypeValueField()
Binary_Unity.ClassDatabaseFile.FileString.Empty = Binary_Unity.ClassDatabaseFile.FileString()
