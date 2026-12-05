from __future__ import annotations
import os, numpy as np
from io import BytesIO
from enum import Enum, Flag
from openx.core import _throw, _pathExtension, unsafe, BinaryReader
from openx.gfx import Raster, TextureAsBytes, ITexture, ITextureSelect, ITextureFrames, TextureFlags, TextureFormat, TexturePixel
from gamex import Archive, BinaryArchive, ArcBinary, ArcBinaryT, FileSource, MetaInfo, MetaManager, MetaContent, IHaveMetaInfo
from gamex.families.Uncore.formats.compression import decompressBlast
from hashlib import md5
from zlib import crc32

#region Binary_Vpk - tag::Binary_Vpk[]

# Binary_Vpk
class Binary_Vpk(ArcBinaryT):
    #region Headers

    MAGIC = 0x55AA1234

    class V_HeaderV2:
        _struct = ('<4I', 16)
        def __init__(self, t):
            (self.fileDataSectionSize,
            self.archiveMd5SectionSize,
            self.otherMd5SectionSize,
            self.signatureSectionSize) = t

    class V_ArchiveMd5:
        _struct = ('<3I16s', 28)
        def __init__(self, t):
            (self.archiveIndex,
            self.offset,
            self.length,
            self.checksum) = t

    class Verification:
        archiveMd5s: tuple = (0, bytearray())                  # Gets the archive MD5 checksum section entries. Also known as cache line hashes.
        treeChecksum: bytearray = bytearray()                  # Gets the MD5 checksum of the file tree.
        archiveMd5EntriesChecksum: bytearray = bytearray()     # Gets the MD5 checksum of the archive MD5 checksum section entries.
        wholeFileChecksum: tuple = (0, bytearray())            # Gets the MD5 checksum of the complete package until the signature structure.
        publicKey: bytearray = bytearray()                     # Gets the public key.
        signature: tuple = (0, bytearray())                    # Gets the signature.

        def __init__(self, r: BinaryReader, h: V_HeaderV2):
            self.archiveMd5s = (0, None)
            self.treeChecksum = None
            self.archiveMd5EntriesChecksum = None
            self.wholeFileChecksum = None
            self.publicKey = None
            self.signature = None
            # archive md5
            if h.archiveMd5SectionSize != 0:
                self.archiveMd5s = (r.tell(), r.readSArray(Binary_Vpk.V_ArchiveMd5, h.archiveMd5SectionSize // 28))
            # other md5
            if h.otherMd5SectionSize != 0:
                self.treeChecksum = r.readBytes(16)
                self.archiveMd5EntriesChecksum = r.readBytes(16)
                self.wholeFileChecksum = (r.tell(), r.readBytes(16))
            # signature
            if h.signatureSectionSize != 0:
                position = r.tell()
                publicKeySize = r.readInt32()
                if h.signatureSectionSize == 20 and publicKeySize == Binary_Vpk.MAGIC: return; # CS2 has this
                self.publicKey = r.readBytes(publicKeySize)
                self.signature = (position, r.readBytes(r.readInt32()))

        # Verify checksums and signatures provided in the VPK
        def verifyHashes(self, r: BinaryReader, treeSize: int, h: V_HeaderV2, headerPosition: int) -> None:
            # treeChecksum
            if self.treeChecksum is None: raise Exception('NullReferenceException: TreeChecksum')
            r.seek(headerPosition)
            hash = md5(r.readBytes(treeSize)).digest()
            if hash != self.treeChecksum: raise Exception(f'File tree checksum mismatch ({hash.hex()} != expected {self.treeChecksum.hex()})')
            # archiveMd5SectionSize
            if self.archiveMd5EntriesChecksum is None: raise Exception('NullReferenceException: ArchiveMd5EntriesChecksum')
            r.seek(self.archiveMd5s[0])
            hash = md5(r.readBytes(h.archiveMd5SectionSize)).digest()
            if hash != self.archiveMd5EntriesChecksum: raise Exception(f'Query MD5 checksum mismatch ({hash.hex()} != expected {self.archiveMd5EntriesChecksum.hex()})')
            # wholeFileChecksum
            if self.wholeFileChecksum is None: raise Exception('NullReferenceException: WholeFileChecksum')
            r.seek(0)
            hash = md5(r.readBytes(self.wholeFileChecksum[0])).digest()
            if hash != self.wholeFileChecksum[1]: raise Exception(f'Package checksum mismatch ({hash.hex()} != expected {self.wholeFileChecksum[1].hex()})')

        # Verifies the RSA signature. No RSA verify here: a signature that must be checked fails closed.
        def verifySignature(self, r: BinaryReader) -> None:
            if self.publicKey is None or self.signature is None: return
            raise Exception('NotImplementedException: RSA.VerifyData')

    #endregion

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        extended = source.game.engine[1] is not None and 'x' in source.game.engine[1]
        source.files = files = []

        # file mask
        def fileMask(path: str) -> str:
            extension = _pathExtension(path)
            if extension.endswith('_c'): extension = extension[:-2]
            if extension.startswith('.v'): extension = extension[2:]
            return f'{os.path.splitext(os.path.basename(path))[0]}{extension}'
        source.fileMask = fileMask

        # binPath
        binPath = source.binPath
        dirVpk = binPath.endswith('_dir.vpk')
        if dirVpk: binPath = binPath[:-8]

        # read header
        if r.readUInt32() != self.MAGIC: raise Exception('BAD MAGIC')
        version = r.readUInt32()
        treeSize = r.readUInt32()
        if version == 0x00030002: raise Exception('Unsupported VPK: Apex Legends, Titanfall')
        elif version > 2: raise Exception(f'Bad VPK version. ({version})')
        headerV2 = r.readS(self.V_HeaderV2) if version == 2 else None
        headerPosition = r.tell()
        
        # read entires. UTF-16LE of the bytes stopped on the first 0, not UTF-32.
        ms = BytesIO()
        while True:
            typeName = r.readToValue(ms=ms).decode('utf-16-le', 'replace')
            if not typeName: break
            while True:
                directoryName = r.readToValue(ms=ms).decode('utf-16-le', 'replace')
                if not directoryName: break
                while True:
                    fileName = r.readToValue(ms=ms).decode('utf-16-le', 'replace')
                    if not fileName: break
                    # get file
                    file = FileSource(
                        path = f'{f'{directoryName}/' if directoryName[0] != ' ' else ''}{fileName}.{typeName}',
                        hash = r.readUInt32(),
                        data = bytearray(r.readUInt16()),
                        id = r.readUInt16(),
                        offset = r.readUInt32(),
                        fileSize = r.readUInt32())
                    terminator = r.readUInt16()
                    if terminator != 0xFFFF: raise Exception(f'Invalid terminator, was 0x{terminator:X} but expected 0x{0xFFFF:X}')
                    if len(file.data) > 0: r.read(file.data, 0, len(file.data))
                    if file.id != 0x7FFF:
                        if not dirVpk: raise Exception('Given VPK is not a _dir, but entry is referencing an external archive.')
                        file.tag = f'{binPath}_{file.id:03d}.vpk'
                    else: file.tag = headerPosition + treeSize
                    # add file
                    files.append(file)

        # verification
        if version == 2:
            # skip over file data, if any
            r.skip(headerV2.fileDataSectionSize)
            v = self.Verification(r, headerV2)
            if not extended: v.verifyHashes(r, treeSize, headerV2, headerPosition)
            v.verifySignature(r)

    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        fileDataLength = len(file.data)
        data = bytearray(fileDataLength + file.fileSize); mv = memoryview(data)
        if fileDataLength > 0: data[0:] = file.data
        def _str(r2: BinaryReader): r2.seek(file.offset); r2.read(mv, fileDataLength, file.fileSize)
        if file.fileSize == 0: pass
        elif isinstance(file.tag, int): r.seek(file.offset + file.tag); r.read(mv, fileDataLength, file.fileSize)
        elif isinstance(file.tag, str): source.reader(_str, file.tag)
        actualChecksum = crc32(data) & 0xFFFFFFFF
        if file.hash != actualChecksum: raise Exception(f'CRC32 mismatch for read data (expected {file.hash:02X}, got {actualChecksum:02X})')
        return BytesIO(data)

#endregion - end::Binary_Vpk[]
