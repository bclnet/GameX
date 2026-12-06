import importlib
import os
from io import BytesIO
from itertools import groupby
from enum import Enum
from numpy import ndarray
from openx.core import log, Int3, IWriteToStream, CellManager, IDatabase
from gamex import FileSource, ArcBinaryT, MetaManager, MetaInfo, MetaContent, IHaveMetaInfo, DesSer
from gamex.families.Uncore.formats.compression import decompressLz4, decompressZlib
_records = importlib.import_module("gamex.families.ZeniMax.formats.bethesda+creation.records")
ITes3Name, FormType, Reader, Record, RecordGroup, LTEXRecord, LANDRecord, CELLRecord = (_records.ITes3Name, _records.FormType, _records.Reader, _records.Record, _records.RecordGroup, _records.LTEXRecord, _records.LANDRecord, _records.CELLRecord)
from gamex.families.ZeniMax.managers import BethesdaCellBuilder

# types
type Vector3 = ndarray

# typedefs
class BinaryReader: pass
class BinaryArchive: pass

# Binary_Ba2
class Binary_Ba2(ArcBinaryT):
    #region Headers : TES5

    # Default header data
    F4_MAGIC = 0x58445442    # Magic for Fallout 4 BA2, the literal string "BTDX".
    F4_VERSION1 = 0x01        # Version number of a Fallout 4 BA2
    F4_VERSION2 = 0x02        # Version number of a Starfield BA2

    class HDR5Type(Enum): GNRL = 0x4c524e47; DX10 = 0x30315844; GNMF = 0x464d4e47

    # tag::Binary_Ba2.HDR5[]
    class HDR5:
        _struct = ('<3IQ', 20)
        def __init__(self, t):
            (self.version,
            self.type,
            self.numFiles,
            self.nameTableOffset) = t
            self.type = Binary_Ba2.HDR5Type(self.type)
    # end::Binary_Ba2.HDR5[]

    # tag::Binary_Ba2.FILE5[]
    class FILE5:
        _struct = ('<4IQ3I', 36)
        def __init__(self, t):
            (self.nameHash,
            self.ext,
            self.dirHash,
            self.flags,
            self.offset,
            self.packedSize,
            self.fileSize,
            self.align) = t
    # end::Binary_Ba2.FILE5[]

    # tag::Binary_Ba2.TEX5[]
    class TEX5:
        _struct = ('<3I2B3H4B', 24)
        def __init__(self, t):
            (self.nameHash,
            self.ext,
            self.dirHash,
            self.unk0C,
            self.numChunks,
            self.chunkHeaderSize,
            self.height,
            self.width,
            self.numMips,
            self.format,
            self.isCubemap,
            self.tileMode) = t
    # end::Binary_Ba2.TEX5[]

    # tag::Binary_Ba2.TEXC5[]
    class TEXC5:
        _struct = ('<Q2I2HI', 24)
        def __init__(self, t):
            (self.offset,
            self.packedSize,
            self.fileSize,
            self.startMip,
            self.endMip,
            self.align) = t
    # end::Binary_Ba2.TEXC5[]

    # tag::Binary_Ba2.GNMF5[]
    class GNMF5:
        _struct = ('<3I2BH32sQ4I', 72)
        def __init__(self, t):
            (self.nameHash,
            self.ext,
            self.dirHash,
            self.unk0C,
            self.numChunks,
            self.unk0E,
            self._header,
            self.offset,
            self.packedSize,
            self.fileSize,
            self.unk40,
            self.align) = t
    # end::Binary_Ba2.GNMF5[]

    #endregion

    # read - tag::Binary_Ba2.read[]
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        source.magic = magic = r.readUInt32()

        # Fallout 4 - Starfield
        if magic == self.F4_MAGIC:
            hdr5 = r.readS(self.HDR5)
            if hdr5.version > self.F4_VERSION2: raise Exception('BAD MAGIC')
            source.version = hdr5.version
            source.files = files = [None] * hdr5.numFiles
            # version2
            # if hdr5.version == self.F4_VERSION2: r.skip(8)

            i = 0
            match hdr5.type:
                # General BA2 Format
                case self.HDR5Type.GNRL:
                    for s in r.readSArray(self.FILE5, hdr5.numFiles):
                        files[i] = FileSource(
                            compressed = 1 if s.packedSize != 0 else 0,
                            packedSize = s.packedSize,
                            fileSize = s.fileSize,
                            offset = s.offset)
                        i += 1
                # Texture BA2 Format
                case self.HDR5Type.DX10:
                    for i in range(hdr5.numFiles):
                        tex5 = r.readS(self.TEX5)
                        texc5s = r.readSArray(self.TEXC5, tex5.numChunks)
                        texc5 = texc5s[0]
                        files[i] = FileSource(
                            fileInfo = tex5,
                            packedSize = texc5.packedSize,
                            fileSize = texc5.fileSize,
                            offset = texc5s.offset,
                            tag = (tex5, texc5s))
                        i += 1
                # GNMF BA2 Format
                case self.HDR5Type.GNMF:
                    for i in range(hdr5.numFiles):
                        gnmf5 = r.readS(self.GNMF5)
                        texc5s = r.readSArray(self.TEXC5, gnmf5.numChunks)
                        files[i] = FileSource(
                            fileInfo = gnmf5,
                            packedSize = gnmf5.packedSize,
                            fileSize = gnmf5.fileSize,
                            offset = gnmf5.offset,
                            tag = (gnmf5, texc5s))
                        i += 1
                case _: raise Exception(f'Unknown: {hdr5.type}')

            # assign full names to each file
            if hdr5.nameTableOffset > 0:
                r.seek(hdr5.nameTableOffset)
                path = r.readL16Encoding().replace('\\', '/')
                for file in files: file.path = path
    # end::Binary_Ba2.read[]

    # readData - tag::Binary_Ba2.readData[]
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)

        # General BA2 Format
        if file.fileInfo == None:
            return BytesIO(
                decompressZlib(r, file.packedSize, file.fileSize) if file.compressed != 0 else \
                r.readBytes(file.fileSize))

        # Texture BA2 Format
        elif file.fileInfo is self.TEX5:
            pass

        # GNMF BA2 Format
        elif file.fileInfo is self.GNMF5:
            pass

        else: raise Exception(f'Unknown fileInfo: {file.fileInfo}')
    # end::Binary_Ba2.readData[]

# Binary_Bsa
class Binary_Bsa(ArcBinaryT):
    #region Headers : TES4

    OB_MAGIC = 0x00415342       # Magic for Oblivion BSA, the literal string "BSA\0".
    OB_VERSION = 0x67           # Version number of an Oblivion BSA
    F3_VERSION = 0x68           # Version number of a Fallout 3 BSA
    SE_VERSION = 0x69           # Version number of a Skyrim SE BSA

    # Archive flags
    FLAG4_PATHNAMES = 0x0001    # Whether the BSA has names for paths
    FLAG4_FILENAMES = 0x0002    # Whether the BSA has names for files
    FLAG4_COMPRESSFILES = 0x0004 # Whether the files are compressed
    FLAG4_PREFIXS = 0x0100      # Whether the name is prefixed to the data

    # Bitmasks for the size field in the header
    FILE4_SIZEMASK = 0x3fffffff     # Bit mask with OB_HeaderFile:SizeFlags to get the compression status
    FILE4_SIZECOMPRESS = 0xC0000000 # Bit mask with OB_HeaderFile:SizeFlags to get the compression status

    # tag::Binary_Bsa.HDR4[]
    class HDR4:
        _struct = ('<8I', 32)
        def __init__(self, t):
            (self.version,
            self.folderRecordOffset,
            self.archiveFlags,
            self.folderCount,
            self.fileCount,
            self.folderNameLength,
            self.fileNameLength,
            self.fileFlags) = t
    # end::Binary_Bsa.HDR4[]

    # tag::Binary_Bsa.DIR4[]
    class DIR4:
        _struct = ('<Q2I', 16)
        def __init__(self, t):
            (self.hash,
            self.fileCount,
            self.offset) = t
    # end::Binary_Bsa.DIR4[]

    # tag::Binary_Bsa.DIR4SE[]
    class DIR4SE:
        _struct = ('<Q2IQ', 24)
        def __init__(self, t):
            (self.hash,
            self.fileCount,
            self.unk,
            self.offset) = t
    # end::Binary_Bsa.DIR4SE[]

    # tag::Binary_Bsa.FILE4[]
    class FILE4:
        _struct = ('<Q2I', 16)
        def __init__(self, t):
            (self.hash,
            self.size,
            self.offset) = t
    # end::Binary_Bsa.FILE4[]

    #endregion

    #region Headers : TES3

    MW_MAGIC = 0x00000100    # Magic for Morrowind BSA

    # tag::Binary_Bsa.HDR3[]
    class HDR3:
        _struct = ('<2I', 8)
        def __init__(self, t):
            (self.hashOffset,
            self.fileCount) = t
    # end::Binary_Bsa.HDR3[]

    # tag::Binary_Bsa.FILE3[]
    class FILE3:
        _struct = ('<2I', 8)
        def __init__(self, t):
            (self.fileSize,
            self.fileOffset) = t
        @property
        def size(self): return self.fileSize & 0x3FFFFFFF if self.fileSize > 0 else 0
    # end::Binary_Bsa.FILE3[]

    #endregion

    # read - tag::Binary_Bsa.read[]
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        files: list[FileSource]
        magic = source.magic = r.readUInt32()

        # Oblivion - Skyrim
        if magic == self.OB_MAGIC:
            hdr4 = r.readS(self.HDR4)
            if hdr4.version != self.OB_VERSION and hdr4.version != self.F3_VERSION and hdr4.version != self.SE_VERSION: raise Exception('BAD MAGIC')
            if (hdr4.archiveFlags & self.FLAG4_PATHNAMES) == 0 or (hdr4.archiveFlags & self.FLAG4_FILENAMES) == 0: raise Exception('HEADER FLAGS')
            source.version = hdr4.version

            # calculate some useful values
            compressedToggle = (hdr4.archiveFlags & self.FLAG4_COMPRESSFILES) > 0
            if hdr4.version == self.F3_VERSION or hdr4.version == self.SE_VERSION:
                source.tag = (hdr4.archiveFlags & self.FLAG4_PREFIXS) > 0

            # read-all folders
            foldersFiles = \
                [x.fileCount for x in r.readSArray(self.DIR4SE, hdr4.folderCount)] if hdr4.version == self.SE_VERSION else \
                [x.fileCount for x in r.readSArray(self.DIR4, hdr4.folderCount)]

            # read-all folder files
            i = 0
            source.files = files = [None] * hdr4.fileCount
            for f in range(hdr4.folderCount):
                folderName = r.readFAString(r.readByte() - 1).replace('\\', '/')
                r.skip(1)
                for s in r.readSArray(self.FILE4, foldersFiles[f]):
                    compressed = (s.size & self.FILE4_SIZECOMPRESS) != 0
                    packedSize = s.size ^ self.FILE4_SIZECOMPRESS if compressed else s.size
                    files[i] = FileSource(
                        path = folderName,
                        offset = s.offset,
                        compressed = 1 if compressed ^ compressedToggle else 0,
                        packedSize = packedSize,
                        fileSize = packedSize & self.FILE4_SIZEMASK if source.version == self.SE_VERSION else packedSize)
                    i += 1

            # read-all names
            for file in files: file.path = f'{file.path}/{r.readVWString()}'

        # Morrowind
        elif magic == self.MW_MAGIC:
            hdr3 = r.readS(self.HDR3)
            dataOffset = 12 + hdr3.hashOffset + (hdr3.fileCount << 3)

            # create filesources
            i = 0
            source.files = files = [None] * hdr3.fileCount
            for s in r.readSArray(self.FILE3, hdr3.fileCount):
                files[i] = FileSource(
                    offset = dataOffset + s.fileOffset,
                    compressed = 0,
                    fileSize = s.size,
                    packedSize = s.size)
                i += 1

            # read filename offsets
            fnof3s = r.readPArray(None, 'I', hdr3.fileCount) # relative offset in filenames section

            # read filenames
            tell = r.tell()
            for i in range(hdr3.fileCount): r.seek(tell + fnof3s[i]); files[i].path = r.readVAString(1000).replace('\\', '/')
        else: raise Exception('BAD MAGIC')
    # end::Binary_Bsa.read[]

    # readData - tag::Binary_Bsa.readData[]
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        # position
        fileSize = file.fileSize
        r.seek(file.offset)
        if source.tag:
            prefixLength = r.readByte() + 1
            if source.version == self.SE_VERSION: fileSize -= prefixLength
            r.seek(file.offset + prefixLength)

        # not compressed
        if fileSize <= 0 or file.compressed == 0: return BytesIO(r.readBytes(fileSize))

        # compressed
        newFileSize = r.readUInt32(); fileSize -= 4
        return BytesIO(
            decompressLz4(r, fileSize, newFileSize) if source.version == self.SE_VERSION else \
            decompressZlib(r, fileSize, newFileSize))
    # end::Binary_Bsa.readData[]

# Binary_Esm
class Binary_Esm(ArcBinaryT, IDatabase, CellManager.IQueryFunc):
    format: FormType
    record: Record
    groups: dict[FormType, RecordGroup]

    @staticmethod
    def getFormat(game: str) -> FormType:
        match game:
            # tes
            case 'Morrowind': return FormType.TES3
            case 'Oblivion' | 'Oblivion:R': return FormType.TES4
            case 'Skyrim' | 'SkyrimSE' | 'SkyrimVR': return FormType.TES5
            # fallout
            case 'Fallout3' | 'FalloutNV': return FormType.TES4
            case 'Fallout4' | 'Fallout4VR': return FormType.TES5
            case 'Fallout76' : return FormType.TES5
            # starfield
            case 'Starfield': return FormType.TES6
            case _: raise Exception(f'Unknown: {game}')

    # read - tag::Binary_Esm.read[]
    def read(self, source: BinaryArchive, b: BinaryReader, tag: object = None) -> None:
        self.groups = {}
        self.format = self.getFormat(source.game.id)
        r = Reader(b, source.binPath, self.format, source.game.id in ['Fallout3', 'FalloutNV'])
        record = self.record = Record.factory(r.format, FormType(r.readUInt32()))
        record.read(r)
        record.readFields(r)
        files = source.files = [FileSource(path = str(record.type), tag = record)]
        for s in RecordGroup.readAll(r):
            self.groups[s.label] = s
            if s.preload: s.read(r, files)
            else: r.seek(r.tell() + s.dataSize)
    # end::Binary_Esm.read[]

    # process - tag::Binary_Esm.process[]
    MANYsById: dict[str, Record]
    LTEXsById: dict[int, CellManager.ILtex]
    LANDsById: dict[Int3, CellManager.ILand]
    CELLsById: dict[Int3, CellManager.ICell]
    CELLsByName: dict[str, CellManager.ICell]
    WRLDsById: dict[int, tuple]
    # LTEXsByEid: dict[str, CellManager.ILtex]

    def process(self, source: BinaryArchive) -> None:
        if self.format == FormType.TES3:
            g0 = self.groups[0]; a = g0.records; g = g0.recordsByType
            self.MANYsById = {s.EDID:s for s in a if s.EDID if isinstance(s, ITes3Name)}
            self.LTEXsById = {s.INTV:s for s in g[FormType.LTEX]} if FormType.LTEX in g else {}
            self.LANDsById = {s.gridId:s for s in g[FormType.LAND]} if FormType.LAND in g else {}
            cells = g[FormType.CELL] if FormType.CELL in g else []
            self.CELLsById = {s.gridId:s for s in cells if not s.isInterior}
            self.CELLsByName = {s.EDID:s for s in cells if s.isInterior}
            return
        wrldsByLabel = self.groups[FormType.WRLD].groupsByLabel
        self.WRLDsById = {s.id:wrldsByLabel[s.id] for s in self.groups[FormType.WRLD].open().records}
        # self.LTEXsByEid = {s.EDID:(s, wrldsByLabel[s.id]) for s in self.groups[FormType.LTEX].open().records}
    # end::Binary_Esm.process[]

    #region CellQuery - tag::Binary_Esm.cellQuery[]

    _yardInUnits: int = 64
    _meterInYards: float = 1.09361
    _meterInUnits: float = _meterInYards * _yardInUnits
    _cellLengthInUnits: int = 128 * _yardInUnits
    _cellLengthInMeters: float = _cellLengthInUnits / _meterInUnits
    _radius: list[int] = [0, 0] #[0, 0] # [4, 3]

    def getQuery(self) -> CellManager.IQuery: return Binary_Esm.Tes3CellQuery(self) if self.format == FormType.TES3 else Binary_Esm.ElseCellQuery(self)

    class Tes3CellQuery(CellManager.IQuery):
        def __init__(self, _: 'Binary_Esm'):
            self._ = _
            self.meterInUnits: float = Binary_Esm._meterInUnits
            self.cellLengthInMeters: float = Binary_Esm._cellLengthInMeters
            self.radius: list[int] = Binary_Esm._radius
            self.world: int = 0
        def setWorld(self, world: int) -> None: pass
        def getCellId(self, point: Vector3) -> Int3: return Int3(int(point[0] // Binary_Esm._cellLengthInMeters), int(point[2] // Binary_Esm._cellLengthInMeters), 0)
        def findAnyByName(self, name: str) -> object: return self._.MANYsById.get(name)
        def findLtex(self, index: int) -> object: return self._.LTEXsById.get(index)
        def findLand(self, cell: Int3) -> object: return self._.LANDsById.get(cell)
        def findCell(self, cell: Int3) -> object: return self._.CELLsById.get(cell)
        def findCellByName(self, name: str) -> object: return self._.CELLsByName.get(name)
        def createCellBuilder(self, source, gfx): return BethesdaCellBuilder(source, self, gfx)

    class ElseCellQuery(CellManager.IQuery):
        def __init__(self, _: 'Binary_Esm'):
            self._ = _
            self.meterInUnits: float = Binary_Esm._meterInUnits
            self.cellLengthInMeters: float = Binary_Esm._cellLengthInMeters
            self.radius: list[int] = Binary_Esm._radius
            self.world: int = 0
        def setWorld(self, world: int) -> None: self.world = world
        def getCellId(self, point: Vector3) -> Int3: return Int3(int(point[0] // Binary_Esm._cellLengthInMeters), int(point[2] // Binary_Esm._cellLengthInMeters), self.world)
        def findAnyByName(self, name: str) -> object: return self._.MANYsById.get(name)
        def findLtex(self, index: int) -> object: raise Exception()
        def findLand(self, cell: Int3) -> object:
            world = self._.WRLDsById[cell.Z]
            for wrld in world[1]:
                for cellBlock in wrld.ensureWrldAndCell(cell):
                    if cell in cellBlock.LANDsById: return cellBlock.LANDsById[cell]
            return None
        def findCell(self, cell: Int3) -> object:
            world = self._.WRLDsById[cell.Z]
            for wrld in world[1]:
                for cellBlock in wrld.ensureWrldAndCell(cell):
                    if cell in cellBlock.CELLsById: return cellBlock.CELLsById[cell]
            return None
        def findCellByName(self, name: str) -> object: raise Exception()
        def createCellBuilder(self, source, gfx): return BethesdaCellBuilder(source, self, gfx)

    #endregion - end::Binary_Esm.cellQuery[]

    #region Query - tag::Binary_Esm.query[]

    class FindTAG[T](list, IHaveMetaInfo, IWriteToStream):
        def __init__(self, source: list): super().__init__(source if isinstance(source, list) else [source])
        def writeToStream(self, stream: object): return DesSer.serialize(self, stream)
        def __repr__(self): return DesSer.serialize(self)

        # IHaveMetaInfo
        def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
            MetaInfo(None, MetaContent(type = 'Data', name = os.path.basename(file.path), value = self))
        ]
    
    def query(self, s: object) -> object:
        match s:
            case FileSource(): return Binary_Esm.FindTAG[Record](s.tag)
            case _: return _throw('OutOfRange')

    #endregion - end::Binary_Esm.query[]
  
