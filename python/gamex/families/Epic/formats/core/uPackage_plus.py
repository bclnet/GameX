from __future__ import annotations
from gamex.families.Epic.formats.core.uCore import Game, COMPRESS, TAG, TAG_REV, VERUE4, PKG_FilterEditorOnly, GAME_ENGINE, FName

# USE_COMPACT_PACKAGE_STRUCTS is not defined, so the fields under
# `#if !USE_COMPACT_PACKAGE_STRUCTS` are included. UPackage binds the functions at the bottom.
# COMPRESS is the summary field's C# type; serializers assign the value.

def toInt32(value):
    value &= 0xFFFFFFFF
    return value - 0x100000000 if value >= 0x80000000 else value

def setForceGame(value):
    from gamex.families.Epic.formats.core.uPackage import UPackage
    if UPackage.GForceGame == 0: UPackage.GForceGame = value

class FGenerationInfo:
    # FGenerationInfo(exportCount, nameCount) or FGenerationInfo(r, ar)
    def __init__(self, exportCount=0, nameCount=0):
        if hasattr(exportCount, 'readUInt32'):
            r = exportCount
            ar = nameCount
            self.exportCount = r.readUInt32()
            self.nameCount = r.readUInt32()
            self.netObjectCount = 0
            removeNet = getattr(VERUE4, 'REMOVE_NET_INDEX', 196)
            if ar.game >= Game.UE4_BASE and ar.arVer >= int(removeNet): return
            if ar.arVer >= 322: self.netObjectCount = r.readUInt32() # PACKAGE_V3
            return
        self.exportCount = exportCount
        self.nameCount = nameCount
        self.netObjectCount = 0

class FCompressedChunk:
    def __init__(self, r=None, ar=None):
        self.uncompressedOffset = 0
        self.uncompressedSize = 0
        self.compressedOffset = 0
        self.compressedSize = 0
        if r is None: return
        if (ar.game == Game.MK and ar.arVer >= 677) or (ar.game == Game.RocketLeague and ar.arLicenseeVer >= 22):
            # MK X and Rocket League has 64-bit file offsets
            uncompressedOffset64 = r.readInt64()
            self.uncompressedSize = r.readInt32()
            compressedOffset64 = r.readInt64()
            self.compressedSize = r.readInt32()
            self.uncompressedOffset = toInt32(uncompressedOffset64)
            self.compressedOffset = toInt32(compressedOffset64)
            return
        self.uncompressedOffset = r.readInt32()
        self.uncompressedSize = r.readInt32()
        self.compressedOffset = r.readInt32()
        self.compressedSize = r.readInt32()
        if ar.game == Game.Bulletstorm and ar.arLicenseeVer >= 21: r.skip(4)

    def __str__(self):
        return f'comp={self.compressedOffset}+{self.compressedSize}, uncomp={self.uncompressedOffset}+{self.uncompressedSize}'

class FCompressedChunkBlock:
    def __init__(self, r=None, ar=None):
        self.compressedSize = 0
        self.uncompressedSize = 0
        if r is None: return
        if (ar.game == Game.MK and ar.arVer >= 677) or ar.game >= Game.UE4_BASE:
            # int64_offsets: UE4 and MK X have 64-bit values here
            compressedSize64 = r.readInt64()
            uncompressedSize64 = r.readInt64()
            assert (compressedSize64 | uncompressedSize64) <= 0x7FFFFFFF # we're using 32 bit values
            self.compressedSize = toInt32(compressedSize64)
            self.uncompressedSize = toInt32(uncompressedSize64)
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
        tagOk = False
        if self.tag == TAG_REV: ar.reverseBytes = not ar.reverseBytes
        elif ar.game == Game.Berkanix and self.tag == 0xF2BAC156: tagOk = True
        elif ar.game == Game.Hawken and self.tag == 0xEA31928C: tagOk = True
        elif self.tag == 0x4D4D4837: tagOk = True # Might & Magic Heroes 7
        elif self.tag == 0x7E4A8BCA: tagOk = True # iStorm
        else: assert self.tag == TAG
        if not tagOk and ((ar.game == Game.MK and ar.arVer >= 677) or ar.game >= Game.UE4_BASE):
            # int64_offsets: Tag and BlockSize are really FCompressedChunkBlock, which has 64-bit integers here.
            pad = r.readInt32()
            blockSize64 = r.readInt64()
            assert (pad == 0) and (blockSize64 <= 0x7FFFFFFF)
            self.blockSize = toInt32(blockSize64)
        else:
            # tag_ok
            self.blockSize = r.readInt32()
        # summary
        self.sum = FCompressedChunkBlock(r, ar)
        self.blockSize = 0x20000
        count = (self.sum.uncompressedSize + 0x20000 - 1) // 0x20000 # optimized for block size 0x20000
        self.blocks = [None] * count
        i = 0
        compSize = 0
        uncompSize = 0
        while compSize < self.sum.compressedSize and uncompSize < self.sum.uncompressedSize:
            block = FCompressedChunkBlock(r, ar)
            self.blocks[i] = block
            i += 1
            compSize += block.compressedSize
            uncompSize += block.uncompressedSize
        # check header; seen one package where sum(Block.CompressedSize) < H.CompressedSize, but UncompressedSize is exact
        assert uncompSize == self.sum.uncompressedSize
        if len(self.blocks) > 1: self.blockSize = self.blocks[0].uncompressedSize

class FEngineVersion:
    def __init__(self):
        self.major = 0
        self.minor = 0
        self.patch = 0
        self.changelist = 0
        self.branch = None
    #public void FEngineVersion(BinaryReader r, FArchive Ar)
    #{
    #    //return Ar << V.Major << V.Minor << V.Patch << V.Changelist << V.Branch;
    #}

class FCustomVersion:
    def __init__(self):
        self.key = None
        self.version = 0
    #void Do(BinaryReader ar)
    #{
    #    //return Ar << V.Key << V.Version;
    #}

class FCustomVersionContainer:
    def __init__(self):
        self.versions = None
    #void Serialize(FArchive& Ar, int LegacyVersion);

class FPackageFileSummary:
    def __init__(self, r, ar):
        self.ar = ar
        self.tag = 0
        self.legacyVersion = 0
        self.isUnversioned = False
        self.customVersionContainer = FCustomVersionContainer()
        self.fileVersion = 0
        self.licenseeVersion = 0
        self.packageFlags = 0
        self.nameCount = 0
        self.nameOffset = 0
        self.exportCount = 0
        self.exportOffset = 0
        self.importCount = 0
        self.importOffset = 0
        self.guid = None
        self.generations = None
        self.headersSize = 0
        self.packageGroup = None
        self.dependsOffset = 0
        self.f38 = 0
        self.f3C = 0
        self.f40 = 0
        self.engineVersion = 0
        self.cookerVersion = 0
        self.compressionFlags = 0
        self.compressedChunks = None
        self.u3unk60 = 0
        self.bulkDataStartOffset = 0
        # read package tag
        self.tag = r.readUInt32()
        tag = self.tag
        if tag == TAG or tag == 0x9E2A83C2 or tag == 0x7E4A8BCA or tag == 0xA94E6C81:
            pass # Killing Floor, iStorm, Nurien
        elif tag == 0xA1B2C93F: ar.game = Game.BattleTerr # Battle Territory Online
        elif tag == 0xD58C3147: ar.game = Game.Loco # Land of Chaos Online
        elif tag == 0xF2BAC156: ar.game = Game.Berkanix # BERKANIX
        elif tag == 0xEA31928C: ar.game = Game.Hawken # HAWKEN
        elif tag == 0x12345678:
            r.skip(4)
            ar.game = Game.TaoYuan
            setForceGame(Game.TaoYuan) # TAO_YUAN
        elif tag == 0xEC201133:
            count = r.readByte()
            r.skip(count) # STORMWAR
        elif tag == 0x879A4B41:
            ar.game = Game.GunLegend
            setForceGame(Game.GunLegend) # GUNLEGEND
        elif tag == 0x4D4D4837: ar.game = Game.UE3 # Might & Magic Heroes 7 - version conflict with Guilty Gear Xrd
        elif tag == 0x7BC342F0:
            ar.game = Game.DevilsThird
            setForceGame(Game.DevilsThird) # Devil's Third
        elif tag == TAG_REV: raise Exception('ReverseBytes = true;')
        else: raise Exception(f'Wrong package tag ({tag:x}) in file. Probably the file is encrypted.')

        # read version
        version = r.readUInt32()

        # UE4 has negative version value, growing from -1 towards negative direction. This value is followed
        # by "UE3 Version", "UE4 Version" and "Licensee Version" (parsed in SerializePackageFileSummary4).
        # The value is used as some version for package header, and it's not changed frequently. We can't
        # expect these values to have large values in the future. The code below checks this value for
        # being less than zero, but allows UE1-UE3 LicenseeVersion up to 32767.
        if (version & 0xFFFFF000) == 0xFFFFF000:
            self.legacyVersion = version
            ar.game = Game.UE4_BASE
            from gamex.families.Epic.formats.core.uPackage4 import serializeSummary4
            serializeSummary4(self, r)
            #!! note: UE4 requires different DetectGame way, perhaps it's not possible at all (but can use Ar file names for game detection)
            return

        if version == TAG or version == 0x20000: raise Exception('Fully compressed package header?')

        self.fileVersion = version & 0xFFFF
        self.licenseeVersion = version >> 16
        # store file version to archive (required for some structures, for UNREAL3 path)
        ar.arVer = self.fileVersion
        ar.arLicenseeVer = self.licenseeVersion
        # detect game
        ar.detectGame()
        ar.overrideVersion()

        # read other fields
        if ar.game >= Game.UE3:
            from gamex.families.Epic.formats.core.uPackage3 import serializeSummary3
            serializeSummary3(self, r)
        else:
            from gamex.families.Epic.formats.core.uPackage2 import serializeSummary2
            serializeSummary2(self, r)

        compCh = '' if self.compressedChunks is None else len(self.compressedChunks)
        group = '' if self.packageGroup is None else self.packageGroup
        print(f'EngVer:{self.engineVersion} CookVer:{self.cookerVersion} CompF:{self.compressionFlags} CompCh:{compCh}')
        print(f'Names:{self.nameOffset}[{self.nameCount}] Exports:{self.exportOffset}[{self.exportCount}] Imports:{self.importOffset}[{self.importCount}]')
        print(f'HeadersSize:{self.headersSize} Group:{group} DependsOffset:{self.dependsOffset} U60:{self.u3unk60}')

class FObjectExport:
    def __init__(self, r=None, ar=None):
        self.classIndex = 0
        self.packageIndex = 0
        self.objectName = None
        self.serialSize = 0
        self.serialOffset = 0
        self.superIndex = 0
        self.objectFlags = 0
        self.exportFlags = 0
        self.objectFlags2 = 0
        self.archetype = 0
        self.netObjectCount = None
        self.guid = None
        self.packageFlags = 0
        self.u3unk6C = 0
        self.templateIndex = 0
        self.className_IO = None
        self.realSerialOffset = 0
        self.packedSize = 0
        self.compressed = 0
        self.flags = 0
        self.method = None
        if r is None: return
        if ar.game >= Game.UE4_BASE:
            from gamex.families.Epic.formats.core.uPackage4 import serializeExport4
            serializeExport4(self, r, ar)
        elif ar.game >= Game.UE3:
            from gamex.families.Epic.formats.core.uPackage3 import serializeExport3
            serializeExport3(self, r, ar)
        elif engine(ar) == Game.UE2X:
            from gamex.families.Epic.formats.core.uPackage2 import serializeExport2X
            serializeExport2X(self, r, ar)
        else:
            from gamex.families.Epic.formats.core.uPackage2 import serializeExport2
            serializeExport2(self, r, ar)

    def __str__(self):
        offs = self.serialOffset & 0xFFFFFFFFFFFFFFFF
        size = self.serialSize & 0xFFFFFFFFFFFFFFFF
        return f"'{self.objectName}' offs={offs:08X} size={size:08X} parent={self.packageIndex} exp_f={self.exportFlags & 0xFFFFFFFF:08X}"

class FObjectImport:
    def __init__(self, r, ar):
        self.classPackage = None
        self.className = None
        self.packageIndex = 0
        self.objectName = None
        self.missing = False
        if engine(ar) == Game.UE2X and ar.arVer >= 150:
            self.classPackage = FName(r, ar)
            self.className = FName(r, ar)
            self.packageIndex = r.readUInt16()
            self.objectName = FName(r, ar)
            return
        if ar.game == Game.Pariah:
            self.packageIndex = r.readInt32()
            self.objectName = FName(r, ar)
            self.classPackage = FName(r, ar)
            self.className = FName(r, ar)
            return
        if ar.game == Game.AA2:
            self.classPackage = FName(r, ar)
            self.className = FName(r, ar)
            r.skip(1) # serialized length of ClassName string?
            self.objectName = FName(r, ar)
            self.packageIndex = r.readInt32()
            return

        # this code is the same for all engine versions
        self.classPackage = FName(r, ar)
        self.className = FName(r, ar)
        self.packageIndex = r.readInt32()
        self.objectName = FName(r, ar)

        nonOuter = getattr(VERUE4, 'NON_OUTER_PACKAGE_IMPORT', 520)
        if ar.game >= Game.UE4_BASE and ar.arVer >= int(nonOuter) and containsEditorData(ar):
            FName(r, ar) # PackageName
        if ar.game == Game.MK and ar.arVer >= 677: r.skip(16) # MK X

    def __str__(self):
        return f"{self.className}'{self.objectName}'"

def setGame(self, value):
    self.game = value
    self.gameSetCount = getattr(self, 'gameSetCount', 0) + 1

def checkGameCollision(self):
    count = getattr(self, 'gameSetCount', 0)
    if count > 1: raise Exception(f'DetectGame collision: detected {count} titles, Ver={self.arVer}, LicVer={self.arLicenseeVer}')

def engine(self):
    return Game(int(self.game) & GAME_ENGINE)

def gameUsesFCompactIndex(self):
    eng = engine(self)
    if eng >= Game.UE3: return False
    if eng == Game.UE2X and self.arVer >= 145: return False
    if self.game == Game.Vanguard and self.arVer >= 128 and self.arLicenseeVer >= 25: return False
    return True

def containsEditorData(self):
    if self.game < Game.UE4_BASE: return False
    if self.summary.isUnversioned: return False # unversioned packages definitely has no editor data
    if (self.summary.packageFlags & PKG_FilterEditorOnly) != 0: return False
    return True

def getName(self, index):
    if index < 0 or index >= self.summary.nameCount: raise Exception(f'wrong name index {index}')
    return self.names[index]

def getImport(self, index):
    if index < 0 or index >= self.summary.importCount: raise Exception(f'wrong import index {index}')
    return self.imports[index]

def getExport(self, index):
    if index < 0 or index >= self.summary.exportCount: raise Exception(f'wrong export index {index}')
    return self.exports[index]

def getObjectName(self, packageIndex):
    if packageIndex < 0: return getImport(self, -packageIndex - 1).objectName
    if packageIndex > 0: return getExport(self, packageIndex - 1).objectName
    return 'Class'

def getClassNameFor(self, exp):
    if exp.className_IO is not None: return exp.className_IO
    return getObjectName(self, exp.classIndex)
