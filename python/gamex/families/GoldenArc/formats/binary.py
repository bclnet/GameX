import os
from io import BytesIO
from openx.core import BinaryReader
from gamex.core.binary import ArcBinaryT, Archive
from gamex.core.meta import FileSource, IHaveMetaInfo, MetaInfo, MetaManager
from gamex.families.Uncore.formats.compression import decompressLzss, decompressZlib

# typedefs
class BinaryArchive: pass

#region Binary_Hogg

# Binary_Hogg
class Binary_Hogg(ArcBinaryT):
    #region Headers

    MAGIC = 0xDEADF00D

    class Header:
        _struct = ('<IHHIIII', 24)
        def __init__(self, t):
            (self.magic,
            self.version,
            self.operationJournalSection,
            self.fileEntrySection,
            self.attributeEntrySection,
            self.dataFileNumber,
            self.fileJournalSection) = t

    class FileJournalHeader:
        _struct = ('<III', 12)
        def __init__(self, t):
            (self.unknown1,
            self.size,
            self.size2) = t

    class FileEntry:
        _struct = ('<qiIIIHHi', 32)
        def __init__(self, t):
            (self.offset,
            self.fileSize,
            self.timestamp,
            self.checksum,
            self.unknown4,
            self.unknown5,
            self.unknown6,
            self.id) = t

    class AttributeEntry:
        _struct = ('<iiII', 16)
        def __init__(self, t):
            (self.pathId,
            self.excerptId,
            self.uncompressedSize,
            self.flags) = t

    #endregion

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        # read header
        header = r.readS(self.Header)
        if header.magic != self.MAGIC: raise Exception('BAD MAGIC')
        if header.version < 10 or header.version > 11: raise Exception('BAD Version')
        if header.operationJournalSection > 1024: raise Exception('BAD Journal')
        if header.fileEntrySection != header.attributeEntrySection << 1: raise Exception('data entry / compression info section size mismatch')
        numFiles = header.attributeEntrySection >> 4

        # skip journals
        r.skip(header.operationJournalSection)
        fileJournalPosition = r.tell()
        r.skip(header.fileJournalSection)

        # read files
        fileEntries = r.readSArray(self.FileEntry, numFiles)
        attributeEntries = r.readSArray(self.AttributeEntry, numFiles)
        files = [None] * numFiles
        for i in range(numFiles):
            s = fileEntries[i]
            a = attributeEntries[i]
            files[i] = FileSource(
                id = s.id,
                offset = s.offset,
                fileSize = s.fileSize,
                packedSize = a.uncompressedSize,
                compressed = 1 if a.uncompressedSize > 0 else 0)

        # read "Datalist" file
        dataListFile = files[0]
        if dataListFile.id != 0 or dataListFile.fileSize == -1: raise Exception('BAD DataList')
        fileAttribs = {}
        with BinaryReader(self.readData(source, r, dataListFile)) as r2:
            if r2.readUInt32() != 0: raise Exception('BAD DataList')
            count = r2.readInt32()
            for i in range(count): fileAttribs[i] = r2.readBytes(r2.readUInt32())

        # read file journal
        r.seek(fileJournalPosition)
        fileJournalHeader = r.readS(self.FileJournalHeader)
        endPosition = r.tell() + fileJournalHeader.size
        while r.tell() < endPosition:
            action = r.readByte()
            targetId = r.readInt32()
            match action:
                case 1: fileAttribs[targetId] = r.readBytes(r.readUInt32())
                case 2: del fileAttribs[targetId]

        # assign file path
        for i in range(numFiles):
            file = files[i]
            file.path = fileAttribs[attributeEntries[i].pathId][:-1].decode('ascii')
            if file.path.endswith('.hogg'): file.arc = self.SubArchive(source, file, file.path)
        
        # remove filesize of -1 and file 0
        source.files = [x for x in files if x.fileSize != -1 and x.id != 0]

    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)
        return BytesIO(
            decompressZlib(r, file.packedSize, file.fileSize) if file.compressed != 0 else \
            r.readBytes(file.fileSize))
            
#endregion

#region Binary_Bin

# Binary_Bin
class Binary_Bin(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Bin(r)

    #region Headers

    MAGIC = 0x5363697470797243
    PARSE_N = 'ParseN'
    PARSE_M = 'ParseM'

    class Header_M:
        _struct = ('<QHH', 12)
        def __init__(self, t):
            (self.magic,
            self.parseHash,
            self.flags) = t

    class Header_N:
        _struct = ('<QII', 16)
        def __init__(self, t):
            (self.magic,
            self.parseHash,
            self.flags) = t

    #endregion

    def __init__(self, r: BinaryReader):
        header = r.readS(self.Header_M)
        if header.magic != self.MAGIC: raise Exception('BAD MAGIC')
        type = r.readL16UString(4096); r.align()
        if type != self.PARSE_M: raise Exception('BAD TYPE')

        # file section
        filesTag = r.readL16UString(20); r.align()
        if filesTag != 'Files1': raise Exception('BAD Tag')
        fileSectionEnd = r.readUInt32() + r.tell()
        def readFile(x):
            name = x.readL16UString(260); x.align()
            timestamp = x.readUInt32()
            return (name, timestamp)
        files = r.readL32FArray(readFile)
        if r.tell() != fileSectionEnd: raise Exception('did not read blob file entry correctly')

        # extra section
        extraTag = r.readL16UString(20); r.align()
        if extraTag != 'Files1': raise Exception('BAD Tag')
        extraSectionEnd = r.readUInt32() + r.tell()
        extras = r.readL32FArray(lambda x: None)
        if r.tell() != extraSectionEnd: raise Exception('did not read blob file entry correctly')

        # dependency section
        dependencyTag = r.readL16UString(20); r.align()
        if dependencyTag != 'Depen1': raise Exception('BAD Tag')
        dependencySectionEnd = r.readUInt32() + r.tell()
        def readDependency(x):
            type = x.readUInt32()
            name = x.readL16UString(260); x.align()
            hash = x.readUInt32()
            return (type, name, hash)
        dependencys = r.readL32FArray(readDependency)
        if r.tell() != dependencySectionEnd: raise Exception('did not read blob file entry correctly')

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        nodes = [
            MetaInfo('BinaryBin', items = [
                #MetaInfo(f'Type: {Type}'),
            ])
        ]
        return nodes

#endregion

#region Binary_MSet

# Binary_MSet
class Binary_MSet(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_MSet(r)

    #region MSet

    class MSetFile:
        def __init__(self):
            self.header = None
            self.sourceFileSet = None
            self.models = None

    class MSetFileHeader:
        def __init__(self):
            self.headerSize = 0
            self.fileVersion = 0
            self.dataCrc = 0
            self.modelDefinitions = None

    class MSetModel:
        def __init__(self):
            self.dataSize = 0
            self.vertexCount = 0
            self.faceCount = 0
            self.textureCount = 0
            self.averageTexelDensity = 0
            self.stdDevTexelDensity = 0
            self.processTimeFlags = 0
            self.unknown1C = 0
            self.modelDataOffsets = None
            self._modelName = None

    class MSetModelDataOffset:
        def __init__(self):
            self.compressedSize = 0
            self.decompressedSize = 0
            self.offset = 0
            self.isEncoded = False
            self.data = None

        def readData(self, r: BinaryReader, masterOffset: int):
            if self.offset <= 0: return self
            len_ = self.compressedSize
            if len_ == 0 and self.decompressedSize > 0: len_ = self.decompressedSize
            r.seek(self.offset + masterOffset)
            self.data = r.readBytes(len_)
            return self

    class MSetModelDefinition:
        def __init__(self):
            self.modelName = None
            self.modelOffsets = None

    class MSetModelOffset:
        _struct = ('>2i', 8)
        def __init__(self, t):
            (self.offset,
            self.length) = t

    class MSetSourceFilePath:
        def __init__(self):
            self.path = None
            self.timestamp = 0

    class MSetSourceFileSet:
        def __init__(self):
            self.fileSetName = None
            self.setLength = 0
            self.files = None

    #endregion

    #region Headers

    class Header:
        # C# Struct is >4x2i: MarshalSApply leaves the first int unswapped.
        def __init__(self, raw: bytes):
            self.headerSize = int.from_bytes(raw[0:4], 'little', signed=True)
            self.fileVersion = int.from_bytes(raw[4:8], 'big', signed=True)
            self.dataCrc = int.from_bytes(raw[8:12], 'big', signed=True)

    class ModelOffset:
        _struct = ('>4i2f2i', 32)
        def __init__(self, t):
            (self.dataSize,
            self.vertexCount,
            self.faceCount,
            self.textureCount,
            self.averageTexelDensity,
            self.stdDevTexelDensity,
            self.processTimeFlags,
            self.unknown1C) = t

    class ModelDataOffset:
        _struct = ('>3i', 12)
        def __init__(self, t):
            (self.compressedSize,
            self.decompressedSize,
            self.offset) = t

    #endregion

    def __init__(self, r: BinaryReader):
        header = self.Header(r.readBytes(12))
        mh = self.MSetFileHeader()
        mh.headerSize = header.headerSize
        mh.fileVersion = header.fileVersion
        mh.dataCrc = header.dataCrc
        def readDefinition(r1):
            d = self.MSetModelDefinition()
            d.modelName = r1.readL16AString(big = True)
            d.modelOffsets = r1.readL16SArray(self.MSetModelOffset, big = True)
            return d
        mh.modelDefinitions = r.readL16FArray(readDefinition, big = True)
        r.skip(3 * 4)
        def paddingSize(n: int) -> int: return (4 - ((n + 6) & 3)) & 3
        def readSource(r1):
            nonlocal p
            f = self.MSetSourceFilePath()
            f.path = p = r1.readL16AString()
            f.timestamp = r1.skip(paddingSize(len(p))).readInt32()
            return f
        p = None
        msf = self.MSetSourceFileSet()
        msf.fileSetName = r.readL16AString()
        msf.setLength = r.readInt32()
        msf.files = r.readL32FArray(readSource)
        mdls = []
        for model in mh.modelDefinitions:
            for offset in model.modelOffsets:
                if offset.offset <= 0: continue
                r.seek(offset.offset)
                m = r.readS(self.ModelOffset)
                mdl = self.MSetModel()
                mdl.dataSize = m.dataSize
                mdl.vertexCount = m.vertexCount
                mdl.faceCount = m.faceCount
                mdl.textureCount = m.textureCount
                mdl.averageTexelDensity = m.averageTexelDensity
                mdl.stdDevTexelDensity = m.stdDevTexelDensity
                mdl.processTimeFlags = m.processTimeFlags
                mdl.unknown1C = m.unknown1C
                offs = []
                for x in r.readSArray(self.ModelDataOffset, 12):
                    o = self.MSetModelDataOffset()
                    o.compressedSize = x.compressedSize
                    o.decompressedSize = abs(x.decompressedSize)
                    o.offset = x.offset
                    o.isEncoded = x.decompressedSize > 0
                    offs.append(o.readData(r, offset.offset))
                mdl.modelDataOffsets = offs
                mdl._modelName = model.modelName
                mdls.append(mdl)
        self.mset = self.MSetFile()
        self.mset.header = mh
        self.mset.sourceFileSet = msf
        self.mset.models = mdls

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo('UnknownFileModel', items = [
            #MetaInfo(f'Type: {Type}'),
        ])
    ]

#endregion

#region Binary_Tex

# Binary_Tex
class Binary_Tex(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Tex(r, f.fileSize)

    def __init__(self, r: BinaryReader, fileSize: int):
        self.data = r.readFUString(fileSize)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo('BinaryBin', items = [
            #MetaInfo(f'Type: {Type}'),
        ])
    ]

#endregion
