from __future__ import annotations
import os
from openx.core import BinaryReader
from gamex.families.Epic.formats.core.uCore import Game, Platform, COMPRESS, TAG, TAG_REV, PKG_Cooked, detectGame, overrideVersion
from gamex.families.Epic.formats.core.uPackage_r import tryReadPak
from gamex.families.Epic.formats.core.uPackage_plus import FPackageFileSummary, FCompressedChunk
from gamex.families.Epic.formats.core.uPackage2 import loadNames2
from gamex.families.Epic.formats.core.uPackage3 import loadNames3
from gamex.families.Epic.formats.core.uPackage4 import loadNames4, readExportBodies4
from gamex.families.Epic.formats.core.uPackage_streams import LineageStream, BattleTerrStream, NurienStream, BnSStream, UE3Stream, AA2Stream

# UPackage. CreateLoader tries an encrypted UnrealPak when Game.Key is set, then the package header.
class UPackage:
    MAX_FNAME_LEN = 1024
    GForceGame = Game.UNKNOWN
    GForcePackageVersion = 0
    GForcePlatform = Platform.UNKNOWN
    GForceCompMethod = 0

    def __init__(self, r, path, game):
        self.filename = os.path.basename(path) if path else ''
        self.familyGame = game
        self.game = Game.UNKNOWN
        self.platform = Platform.UNKNOWN
        self.arVer = 0
        self.arLicenseeVer = 0
        self.reverseBytes = False
        self.isFullyCompressed = False
        self.R = None
        self.summary = None
        self.names = None
        self.imports = None
        self.exports = None
        self.gameSetCount = 0
        r = self.createLoader(r)
        if self.exports is not None: return
        self.summary = FPackageFileSummary(r, self)
        r = self.replaceLoader(r)
        self.loadNames(r)
        self.loadImports(r)
        self.loadExports(r)
        self.processEventDrivenFile(r)
        self.R = r

    def describe(self) -> str:
        if self.summary is None:
            n = 0 if self.exports is None else len(self.exports)
            return f'Unreal pak\nexports: {n}'
        legacy = int(self.summary.legacyVersion) & 0xFFFFFFFF
        if legacy >= 0x80000000: legacy -= 0x100000000
        game = self.game.name if isinstance(self.game, Game) else self.game
        return f'Unreal package\ngame: {game}\nlegacy: {legacy}\nnames: {self.summary.nameCount}\nexports: {self.summary.exportCount}\nimports: {self.summary.importCount}'

    def setGame(self, value) -> None:
        self.game = value
        self.gameSetCount += 1

    def checkGameCollision(self) -> None:
        if self.gameSetCount > 1: raise Exception(f'DetectGame collision: detected {self.gameSetCount} titles, Ver={self.arVer}, LicVer={self.arLicenseeVer}')

    @property
    def engine(self):
        return Game(int(self.game) & 0xFFF0000)

    @property
    def gameUsesFCompactIndex(self) -> bool:
        if self.engine >= Game.UE3: return False
        if self.engine == Game.UE2X and self.arVer >= 145: return False
        if self.game == Game.Vanguard and self.arVer >= 128 and self.arLicenseeVer >= 25: return False
        return True

    @property
    def containsEditorData(self) -> bool:
        if self.game < Game.UE4_BASE: return False
        if self.summary.isUnversioned: return False
        if self.summary.packageFlags & 0x80000000: return False
        return True

    def getName(self, index: int) -> str:
        if index < 0 or index >= self.summary.nameCount: raise Exception(f'wrong name index {index}')
        return self.names[index]

    def getImport(self, index: int):
        if index < 0 or index >= self.summary.importCount: raise Exception(f'wrong import index {index}')
        return self.imports[index]

    def getExport(self, index: int):
        if index < 0 or index >= self.summary.exportCount: raise Exception(f'wrong export index {index}')
        return self.exports[index]

    def getObjectName(self, packageIndex: int):
        if packageIndex < 0: return self.getImport(-packageIndex - 1).objectName
        if packageIndex > 0: return self.getExport(packageIndex - 1).objectName
        return 'Class'

    def getClassNameFor(self, exp) -> str:
        return exp.className_IO or str(self.getObjectName(exp.classIndex))

    def verifyName(self, nameStr: str, nameIndex: int) -> str:
        goodName = True
        numBadChars = 0
        for c in nameStr:
            o = ord(c)
            if o == 0: break
            elif o < 32 or o > 0x7F: goodName = False; break
            elif c == '$': numBadChars += 1
        if goodName and numBadChars != 0:
            nameLen = len(nameStr)
            if nameLen >= 64 or (numBadChars >= nameLen / 2 and nameLen > 16): goodName = False
        if not goodName:
            print(f'WARNING: XX: fixing name {nameIndex} ({nameStr})')
            nameStr = f'__name_{nameIndex}__'
        return nameStr

    def createLoader(self, r):
        # A key means this may be an encrypted UnrealPak. TryReadPak returns the exports.
        key = None if self.familyGame is None else getattr(self.familyGame, 'key', None)
        if key:
            exports = tryReadPak(self.familyGame, r)
            if exports is not None:
                self.exports = exports
                return None
            r.seek(0)
        MAX_FILE_SIZE32 = 1 << 31
        fileSize = r.length
        if fileSize is None or fileSize < 16 or fileSize >= MAX_FILE_SIZE32:
            if fileSize is not None and fileSize > 1024: print(f'WARNING: package file {self.filename} is too large ({fileSize >> 20} Mb), ignoring')
            return None
        checkDword = r.readUInt32()
        r.seek(0)
        # LINEAGE2 || EXTEEL. Unicode string "Lineage2Ver111".
        if checkDword == (ord('L') | (ord('i') << 16)):
            r.seek(LineageStream.LINEAGE_HEADER_SIZE)
            b = r.readByte()
            xorKey = (b ^ (TAG & 0xFF)) & 0xFF
            self.game = Game.Lineage2
            return BinaryReader(LineageStream(r, xorKey))
        if checkDword == 0x342B9CFC:
            self.game = Game.BattleTerr
            return BinaryReader(BattleTerrStream(r))
        if checkDword == 0xB01F713F: return BinaryReader(NurienStream(r))
        if checkDword == 0xF84CEAB0:
            if UPackage.GForceGame == 0: UPackage.GForceGame = Game.BladeNSoul
            self.game = Game.BladeNSoul
            return BinaryReader(BnSStream(r))
        checkDword1 = r.readUInt32()
        if checkDword1 == TAG_REV:
            self.reverseBytes = True
            if UPackage.GForcePlatform == Platform.UNKNOWN: self.platform = Platform.XBOX360
        elif checkDword1 != TAG:
            r.seek(0)
            return r
        checkDword2 = r.readUInt32()
        r.seek(0)
        if checkDword2 == TAG or checkDword2 == 0x20000 or checkDword2 == 0x10000:
            h = FCompressedChunkHeader(r, self)
            chunks = [FCompressedChunk()]
            chunks[0].uncompressedOffset = 0
            chunks[0].uncompressedSize = h.sum.uncompressedSize
            chunks[0].compressedOffset = 0
            chunks[0].compressedSize = h.sum.compressedSize
            compMethod = UPackage.GForceCompMethod
            if compMethod == 0: compMethod = COMPRESS.LZX if self.platform == Platform.XBOX360 else COMPRESS.FIND
            self.isFullyCompressed = True
            return BinaryReader(UE3Stream(r, self, compMethod, chunks))
        return r

    def replaceLoader(self, r):
        if self.game == Game.Bioshock and (self.summary.packageFlags & 0x20000) != 0:
            numChunks = r.readInt32()
            chunks = []
            uncompOffset = r.tell() - 4
            for _ in range(numChunks):
                offset = r.readInt32()
                chunk = FCompressedChunk()
                chunk.uncompressedOffset = uncompOffset
                chunk.uncompressedSize = 32768
                chunk.compressedOffset = offset
                chunk.compressedSize = 0
                chunks.append(chunk)
                uncompOffset += 32768
            return BinaryReader(UE3Stream(r, self, COMPRESS.ZLIB, chunks))
        elif self.game == Game.AA2:
            if self.arLicenseeVer >= 19:
                isEncrypted = r.readInt32()
                if isEncrypted != 0: r = BinaryReader(AA2Stream(r))
            return r
        elif self.game == Game.RocketLeague and (self.summary.packageFlags & PKG_Cooked) != 0:
            raise NotImplementedError()
        elif isinstance(getattr(r, 'f', None), NurienStream):
            r.f.threshold = self.summary.headersSize
            return r
        elif self.game >= Game.UE3 and self.summary.compressionFlags != 0 and self.summary.compressedChunks:
            if self.isFullyCompressed: raise Exception(f'Fully compressed package {self.filename} has additional compression table')
            return BinaryReader(UE3Stream(r, self, self.summary.compressionFlags, self.summary.compressedChunks))
        else: return r

    def loadNames(self, r) -> None:
        if self.summary.nameCount == 0: return
        r.seek(self.summary.nameOffset)
        self.names = [None] * self.summary.nameCount
        if self.game >= Game.UE4_BASE: loadNames4(self, r, self)
        elif self.game >= Game.UE3: loadNames3(self, r, self)
        else: loadNames2(self, r, self)

    def loadImports(self, r) -> None:
        if self.summary.importCount == 0: return
        from gamex.families.Epic.formats.core.uPackage_plus import FObjectImport
        r.seek(self.summary.importOffset)
        self.imports = r.readFArray(lambda z: FObjectImport(z, self), int(self.summary.importCount))

    def patchBnSExports(self, exp, summary) -> None: pass

    def patchDunDefExports(self, exp, summary) -> None: pass

    def loadExports(self, r) -> None:
        if self.summary.exportCount == 0: return
        from gamex.families.Epic.formats.core.uPackage_plus import FObjectExport
        r.seek(self.summary.exportOffset)
        self.exports = r.readFArray(lambda z: FObjectExport(z, self), int(self.summary.exportCount))
        if self.game == Game.BladeNSoul and (self.summary.packageFlags & 0x08000000) != 0: self.patchBnSExports(self.exports, self.summary)
        if self.game == Game.DunDef: self.patchDunDefExports(self.exports, self.summary)
        if self.game >= Game.UE4_BASE: readExportBodies4(self, r)

    def processEventDrivenFile(self, r) -> None: pass

    detectGame = detectGame
    overrideVersion = overrideVersion
