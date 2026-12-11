from __future__ import annotations
from gamex.families.Epic.formats.core.uCore import (
    Game, COMPRESS, PKG_Cooked, readFString, readArray, readMap,
)
from gamex.families.Epic.formats.core.uPackage_plus import FName, FGenerationInfo, FCompressedChunk

# C# UPackage.MAX_FNAME_LEN. USE_COMPACT_PACKAGE_STRUCTS is off, so export fields live on self.
MAX_FNAME_LEN = 1024

def _u32(n): return n & 0xFFFFFFFF

def _latin1(data, length): return bytes(data[:length]).decode('latin-1')

def _componentMap(ar):
    def factory(rr): return (FName(rr, ar), rr.readInt32())
    return factory

def _summary3FromCooker(self, r, ar):
    if ar.arVer >= 277: self.cookerVersion = r.readInt32()
    if int(ar.game) >= int(Game.MassEffect) and int(ar.game) <= int(Game.MassEffectLE):
        if ar.arLicenseeVer >= 16 and ar.arLicenseeVer < 136: r.skip(4)
        if ar.arLicenseeVer >= 32 and ar.arLicenseeVer < 136: r.skip(4)
        if ar.arLicenseeVer >= 35 and ar.arLicenseeVer < 113: raise NotImplementedError()
        if ar.arLicenseeVer >= 37: r.skip(8)
        if ar.arLicenseeVer >= 39 and ar.arLicenseeVer < 136: r.skip(8)
    if ar.arVer >= 334:
        self.compressionFlags = COMPRESS(r.readInt32())
        self.compressedChunks = readArray(r, ar, lambda rr: FCompressedChunk(rr, ar))
    if ar.arVer >= 482: self.u3unk60 = r.readInt32()

def _summary3FromEngine(self, r, ar):
    if ar.arVer >= 245: self.engineVersion = r.readInt32()
    _summary3FromCooker(self, r, ar)

def _summary3FromGuid(self, r, ar):
    self.guid = r.readGuid()
    generationCount = r.readInt32()
    if ar.game == Game.APB and ar.arLicenseeVer >= 32: r.skip(16)
    self.generations = r.readFArray(lambda rr: FGenerationInfo(rr, ar), generationCount)
    if ar.game == Game.AliensCM:
        r.skip(6) # complex EngineVersion
        _summary3FromCooker(self, r, ar)
        return
    _summary3FromEngine(self, r, ar)

def serializeSummary3(self, r):
    ar = self.ar
    if ar.game == Game.Batman4:
        ar.arLicenseeVer &= 0x7FFF
        self.licenseeVersion &= 0x7FFF
    elif ar.game == Game.R6Vegas2:
        if ar.arLicenseeVer >= 48: r.skip(4)
        if ar.arLicenseeVer >= 49: r.skip(4)
    elif ar.game == Game.Huxley and ar.arLicenseeVer >= 8:
        r.skip(4) # 0xFEFEFEFE
        if ar.arLicenseeVer >= 17: r.skip(4)
    elif ar.game == Game.Transformers:
        if ar.arLicenseeVer >= 181: r.skip(16)
        if ar.arLicenseeVer >= 55: r.skip(4)
    elif ar.game == Game.MortalOnline and ar.arLicenseeVer >= 1: r.skip(4)
    elif ar.game == Game.Bioshock3 and ar.arLicenseeVer >= 66: r.skip(4)
    self.headersSize = r.readInt32() if ar.arVer >= 249 else 0
    midwayVer = 0
    if ar.engine == Game.MIDWAY3 and ar.arLicenseeVer >= 2:
        r.readUInt32() # tag
        midwayVer = r.readInt32()
        if ar.game == Game.Strangle and midwayVer >= 256: r.skip(4)
        if ar.game == Game.MK and ar.arVer >= 668: r.skip(4) # MK X
        if ar.game == Game.MK and ar.arVer >= 596: r.skip(16)
    if ar.arVer >= 269: self.packageGroup = readFString(r, ar)
    self.packageFlags = r.readInt32()
    if ((ar.game == Game.MassEffect3 or ar.game == Game.MassEffectLE) and ar.arLicenseeVer >= 194) and (self.packageFlags & PKG_Cooked) != 0:
        r.skip(4)
    elif ar.game == Game.Hawken and ar.arLicenseeVer >= 2: r.skip(4)
    elif ar.game == Game.Gigantic and ar.arLicenseeVer >= 2: r.skip(4)
    elif ar.game == Game.MK and ar.arVer >= 677:
        # MK X 64-bit offsets; the rest of the summary is dropped
        self.nameCount = r.readUInt32()
        nameOffset64 = r.readUInt64()
        self.exportCount = r.readUInt32()
        exportOffset64 = r.readUInt64()
        self.importCount = r.readUInt32()
        importOffset64 = r.readUInt64()
        self.nameOffset = _u32(nameOffset64)
        self.exportOffset = _u32(exportOffset64)
        self.importOffset = _u32(importOffset64)
        r.readInt32()
        r.readInt64()
        r.readInt64()
        r.readInt64()
        r.readInt32()
        r.readInt32()
        r.readInt64()
        r.readGuid()
        r.readInt32()
        self.engineVersion = r.readInt32()
        self.compressionFlags = COMPRESS(r.readInt32())
        self.compressedChunks = readArray(r, ar, lambda rr: FCompressedChunk(rr, ar))
        return
    self.nameCount = r.readUInt32()
    self.nameOffset = r.readUInt32()
    self.exportCount = r.readUInt32()
    self.exportOffset = r.readUInt32()
    if ar.game == Game.APB:
        if ar.arLicenseeVer >= 29: r.skip(4)
        if ar.arLicenseeVer >= 28: r.skip(20)
    self.importCount = r.readUInt32()
    self.importOffset = r.readUInt32()
    if ar.game == Game.MK:
        if ar.arVer >= 524: r.skip(4)
        if midwayVer >= 16: r.skip(4)
        if ar.arVer >= 391: r.skip(4)
        if ar.arVer >= 482: r.skip(12)
        if ar.arVer >= 484: r.skip(4)
        if ar.arVer >= 472:
            # no DependsOffset and no generations
            self.guid = r.readGuid()
            self.dependsOffset = 0
            _summary3FromEngine(self, r, ar)
            return
    if ar.game == Game.Wheelman and midwayVer >= 23: r.skip(4)
    elif ar.game == Game.Strangle and ar.arVer >= 375: r.skip(4)
    elif ar.game == Game.Tera and (self.packageFlags & PKG_Cooked) != 0:
        self.nameCount = _u32(self.nameCount - self.nameOffset)
    if ar.arVer >= 415: self.dependsOffset = r.readInt32()
    if ar.game == Game.Bioshock3:
        r.skip(4)
        _summary3FromGuid(self, r, ar)
        return
    elif ar.game == Game.DunDef and (self.packageFlags & PKG_Cooked) != 0: r.skip(4)
    if ar.arVer >= 623:
        self.f38 = r.readInt32()
        self.f3C = r.readInt32()
        self.f40 = r.readInt32()
    if ar.game == Game.GoWU:
        _summary3FromGuid(self, r, ar)
        return
    elif ar.game == Game.Transformers and ar.arVer >= 535:
        r.skip(4)
        _summary3FromGuid(self, r, ar)
        return
    if ar.arVer >= 584: r.skip(4)
    _summary3FromGuid(self, r, ar)

def serializeExport3(self, r, ar):
    aa3Obfuscator = 0
    if ar.game == Game.AA3: aa3Obfuscator = r.readInt32()
    elif ar.game == Game.Wheelman:
        # one 0x64 blob: counts, a raw component map, and a raw net-object block
        r.skip(4) # 0 or 1
        self.objectName = FName(r, ar)
        self.packageIndex = r.readInt32()
        self.classIndex = r.readInt32()
        self.superIndex = r.readInt32()
        self.archetype = r.readInt32()
        self.objectFlags = r.readUInt32()
        self.objectFlags2 = r.readUInt32()
        self.serialSize = r.readInt32()
        self.serialOffset = r.readInt32()
        r.skip(4) # zero
        r.skip(4) # -1
        r.skip(0x14) # raw ComponentMap
        self.exportFlags = r.readUInt32()
        r.skip(0xC) # raw NetObjectCount
        self.guid = r.readGuid()
        return
    self.classIndex = r.readInt32()
    self.superIndex = r.readInt32()
    self.packageIndex = r.readInt32()
    self.objectName = FName(r, ar)
    self.archetype = r.readInt32() if ar.arVer >= 220 else 0
    if int(ar.game) >= int(Game.Batman2) and int(ar.game) <= int(Game.Batman4) and ar.arLicenseeVer >= 89: r.skip(4)
    if ar.game == Game.MK and ar.arVer >= 573:
        r.skip(4)
        if ar.arVer >= 677: r.skip(16) # MK X
    self.objectFlags = r.readUInt32()
    if ar.arVer >= 195: self.objectFlags2 = r.readUInt32()
    self.serialSize = r.readInt32()
    if self.serialSize != 0 or ar.arVer >= 249: self.serialOffset = r.readInt32()
    skipComponentMap = False
    if ar.game == Game.GoWU:
        unk = r.readInt32()
        if unk != 0: r.seek(unk * 12)
    elif ar.game == Game.Huxley and ar.arLicenseeVer >= 22: r.skip(4)
    elif ar.game == Game.AlphaProtocol and ar.arLicenseeVer >= 53: skipComponentMap = True
    elif ar.game == Game.Transformers and ar.arLicenseeVer >= 37: skipComponentMap = True
    elif ar.game == Game.MK:
        if ar.arVer >= 677:
            serialOffsetUpper = r.readInt32() # 64-bit SerialOffset, high dword
            assert serialOffsetUpper == 0
        if ar.arVer >= 573:
            readMap(r, ar, _componentMap(ar))
            skipComponentMap = True
    elif ar.game == Game.RocketLeague and ar.arLicenseeVer >= 22:
        serialOffsetUpper = r.readInt32() # 64-bit SerialOffset, high dword
        assert serialOffsetUpper == 0
    if not skipComponentMap and ar.arVer < 543: readMap(r, ar, _componentMap(ar))
    if ar.arVer >= 247: self.exportFlags = r.readUInt32()
    if ar.game == Game.Transformers and ar.arLicenseeVer >= 116:
        someFlag = r.readByte()
        if someFlag == 0: return
    elif ar.game == Game.MK and ar.arVer >= 446:
        self.guid = r.readGuid()
        return
    elif ar.game == Game.Bioshock3:
        flag = r.readInt32()
        if flag == 0: return
    if ar.arVer >= 322:
        self.netObjectCount = readArray(r, ar, lambda rr: rr.readInt32())
        self.guid = r.readGuid()
    if ar.game == Game.Undertow and ar.arVer >= 431: self.u3unk6C = r.readInt32()
    elif ar.game == Game.ArmyOf2: return
    if ar.arVer >= 475: self.u3unk6C = r.readInt32()
    if ar.game == Game.AA3:
        self.classIndex ^= aa3Obfuscator
        self.superIndex ^= aa3Obfuscator
        self.packageIndex ^= aa3Obfuscator
        self.archetype ^= aa3Obfuscator
        self.serialSize ^= aa3Obfuscator
        self.serialOffset ^= aa3Obfuscator
    elif ar.game == Game.Thief4 and (self.exportFlags & 8) != 0: r.skip(4)

def loadNames3(self, r, ar):
    for i in range(self.summary.nameCount):
        if self.game == Game.DCUniverse:
            length = r.readInt32()
            assert length > 0 and length < 0x3FF
            assert length < MAX_FNAME_LEN
            self.names[i] = _latin1(r.readBytes(length), length)
            r.skip(8) # 64-bit flags
            continue
        elif self.game == Game.R6Vegas2 and self.arLicenseeVer >= 71:
            length = r.readByte()
            self.names[i] = _latin1(r.readBytes(length), length)
            continue
        elif self.game == Game.Transformers and self.arLicenseeVer >= 181:
            length = r.readInt32()
            assert length < MAX_FNAME_LEN
            self.names[i] = _latin1(r.readBytes(length), length)
            r.skip(8) # 64-bit flags
            continue
        nameStr = readFString(r, ar)
        nameStr = self.verifyName(nameStr, i)
        self.names[i] = nameStr
        done = False
        if self.game == Game.AVA:
            # padding bytes after the name: (length ^ 7) & 0xF, absolute seek
            r.seek((len(nameStr) ^ 7) & 0xF)
        elif self.game == Game.Wheelman:
            r.skip(4) # 32-bit flags
            done = True
        elif int(self.game) >= int(Game.MassEffect) and int(self.game) <= int(Game.MassEffectLE):
            if self.arLicenseeVer >= 142: done = True # ME3, no flags
            elif self.arLicenseeVer >= 102:
                r.skip(4) # ME2, 32-bit flags
                done = True
        elif self.game == Game.MK and self.arVer >= 677: done = True # MK X, no flags
        elif self.game == Game.MetroConflict:
            if self.arLicenseeVer < 3: trashLen = 0
            elif self.arLicenseeVer < 16: trashLen = len(nameStr) ^ 7
            else: trashLen = len(nameStr) ^ 6
            r.skip(trashLen & 0xF)
        if done: continue
        if self.arVer >= 195: r.skip(8) # 64-bit flags
        else: r.skip(4) # 32-bit flags
