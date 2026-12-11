from __future__ import annotations
from gamex.families.Epic.formats.core.uCore import (
    Game, readCompactIndex, readFString, readArray, ROR16,
)
from gamex.families.Epic.formats.core.uPackage_plus import FName, FGenerationInfo

# C# UPackage.MAX_FNAME_LEN. USE_COMPACT_PACKAGE_STRUCTS is off, so export fields live on self.
MAX_FNAME_LEN = 1024

def _u32(n): return n & 0xFFFFFFFF

def _i16(n):
    n &= 0xFFFF
    return n - 0x10000 if n >= 0x8000 else n

def _generations2(self, r, ar):
    # C# ReadL32FArray: uint32 count, then that many FGenerationInfo.
    self.generations = r.readL32FArray(lambda rr: FGenerationInfo(rr, ar))

def serializeSummary2(self, r):
    ar = self.ar
    if ar.game == Game.SplinterCell and ar.arLicenseeVer >= 83: r.skip(4)
    self.packageFlags = r.readInt32()
    if ar.game == Game.SplinterCellConv: r.skip(4)
    self.nameCount = r.readUInt32()
    self.nameOffset = r.readUInt32()
    self.exportCount = r.readUInt32()
    self.exportOffset = r.readUInt32()
    self.importCount = r.readUInt32()
    self.importOffset = r.readUInt32()
    if ar.game == Game.SplinterCellConv and ar.arLicenseeVer >= 48:
        # extra name table; a table that starts inside the import list is ignored
        extraNameCount = r.readInt32()
        extraNameOffset = r.readInt32()
        if extraNameOffset < self.importOffset: extraNameCount = 0
        if ar.arLicenseeVer >= 85: r.skip(4)
        _generations2(self, r, ar) # skip Guid
        return
    elif ar.game == Game.SplinterCell:
        r.skip(4) # 0xFF0ADDE
        readArray(r, ar, lambda rr: rr.readByte())
    from gamex.families.Epic.formats.core.uPackage import UPackage
    if (UPackage.GForceGame == 0) and (self.packageFlags & 0x10000) != 0 and (ar.arVer >= 0x80 and ar.arVer < 0x88):
        # encrypted Ragnarok Online header; the rest of the header is unused
        ar.game = Game.Ragnarok2
        self.nameCount ^= 0xD97790C7 ^ 0x1C
        self.nameOffset ^= 0xF208FB9F ^ 0x40
        self.exportCount ^= 0xEBBDE077 ^ 0x04
        self.exportOffset ^= 0xE292EC62 ^ 0x03E9E1
        self.importCount ^= 0x201DA87A ^ 0x05
        self.importOffset ^= 0xA9B999DF ^ 0x003E9BE
        return
    elif ar.game == Game.EOS and ar.arLicenseeVer >= 49:
        _generations2(self, r, ar)
        return
    if ar.arVer < 68:
        r.readInt32() # HeritageCount
        r.readInt32() # HeritageOffset
        self.generations = [FGenerationInfo(self.exportCount, self.nameCount)]
        return
    self.guid = r.readGuid()
    _generations2(self, r, ar)

def serializeExport2(self, r, ar):
    if ar.game == Game.Pariah:
        self.objectName = FName(r, ar)
        self.superIndex = readCompactIndex(r, ar)
        self.packageIndex = r.readInt32()
        self.objectFlags = r.readUInt32()
        self.classIndex = readCompactIndex(r, ar)
        self.serialSize = readCompactIndex(r, ar)
        if self.serialSize != 0: self.serialOffset = readCompactIndex(r, ar)
        return
    elif ar.game == Game.Bioshock:
        self.classIndex = readCompactIndex(r, ar)
        self.superIndex = readCompactIndex(r, ar)
        self.packageIndex = r.readInt32()
        if ar.arVer >= 132: r.skip(4) # unknown
        self.objectName = FName(r, ar)
        self.objectFlags = r.readUInt32()
        if ar.arLicenseeVer >= 40: r.skip(4) # qword flags
        self.serialSize = readCompactIndex(r, ar)
        if self.serialSize != 0: self.serialOffset = readCompactIndex(r, ar)
        if ar.arVer >= 130: r.skip(4) # unknown
        return
    elif ar.game == Game.RepCommando and ar.arVer >= 151:
        self.classIndex = readCompactIndex(r, ar)
        self.superIndex = readCompactIndex(r, ar)
        self.packageIndex = r.readInt32()
        if ar.arVer >= 159: readCompactIndex(r, ar)
        self.objectName = FName(r, ar)
        self.objectFlags = r.readUInt32()
        self.serialSize = r.readInt32()
        self.serialOffset = r.readInt32()
        return
    elif ar.game == Game.AA2:
        self.superIndex = readCompactIndex(r, ar)
        r.skip(4)
        self.classIndex = readCompactIndex(r, ar)
        self.packageIndex = r.readInt32()
        self.objectFlags = _u32(~r.readUInt32()) # flags are stored negated
        self.objectName = FName(r, ar)
        self.serialSize = readCompactIndex(r, ar)
        if self.serialSize != 0: self.serialOffset = readCompactIndex(r, ar)
        return
    # generic UE1 and UE2
    self.classIndex = readCompactIndex(r, ar)
    self.superIndex = readCompactIndex(r, ar)
    self.packageIndex = r.readInt32()
    self.objectName = FName(r, ar)
    self.objectFlags = r.readUInt32()
    self.serialSize = readCompactIndex(r, ar)
    if self.serialSize != 0: self.serialOffset = readCompactIndex(r, ar)

def serializeExport2X(self, r, ar):
    self.classIndex = r.readInt32()
    self.superIndex = r.readInt32()
    self.packageIndex = r.readInt16() if ar.arVer >= 150 else r.readInt32()
    self.objectName = FName(r, ar)
    self.objectFlags = r.readUInt32()
    self.serialSize = r.readInt32()
    if self.serialSize != 0: self.serialOffset = r.readInt32()
    # UC2 writes 4-byte indices and stores them in 2-byte shorts
    self.classIndex = _i16(self.classIndex)
    self.superIndex = _i16(self.superIndex)

def _latin1(data, length): return bytes(data[:length]).decode('latin-1')

def loadNames2(self, r, ar):
    for i in range(self.summary.nameCount):
        if self.arVer < 64: # UE1
            buf = bytearray()
            length = 0
            while length < MAX_FNAME_LEN:
                c = r.readByte()
                if c == 0: break
                buf.append(c)
                length += 1
            assert length < MAX_FNAME_LEN
            self.names[i] = buf.decode('latin-1')
            r.skip(4) # 32-bit flags
            continue
        elif (self.game == Game.UC1 and self.arLicenseeVer >= 28) or (self.game == Game.Pariah and (self.arLicenseeVer & 0x3F) >= 28):
            length = r.readUInt16()
            assert length < MAX_FNAME_LEN
            self.names[i] = _latin1(r.readBytes(length + 1), length)
            r.skip(4) # 32-bit flags
            continue
        elif self.game == Game.SplinterCell and self.arLicenseeVer >= 85:
            length = r.readByte()
            self.names[i] = _latin1(r.readBytes(length + 1), length)
            r.skip(4) # 32-bit flags
            continue
        elif self.game == Game.SplinterCellConv and self.arVer >= 68:
            length = readCompactIndex(r, ar)
            assert length < MAX_FNAME_LEN
            self.names[i] = _latin1(r.readBytes(length), length)
            continue
        elif self.game == Game.AA2:
            length = readCompactIndex(r, ar)
            assert length <= 0
            length = -length
            assert length < MAX_FNAME_LEN
            buf = bytearray(length)
            shift = 5
            for j in range(length):
                c = r.readUInt16()
                c2 = ROR16(c, shift)
                assert c2 < 256
                buf[j] = c2 & 0xFF
                shift = (c - 5) & 15
            self.names[i] = buf.decode('latin-1')
            readCompactIndex(r, ar)
            r.skip(4) # 32-bit flags
            continue
        nameStr = readFString(r, ar)
        nameStr = self.verifyName(nameStr, i)
        self.names[i] = nameStr
        if self.game == Game.Bioshock: r.skip(8) # 64-bit flags
        else: r.skip(4) # 32-bit flags
