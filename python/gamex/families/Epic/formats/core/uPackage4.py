from __future__ import annotations
from gamex.families.Epic.formats.core.uCore import VERUE4, readFString

# Legacy -7, after the version word already read. A stored FileVersionUE4 of 0 is unversioned 4.26.
def serializeSummary4(self, r):
    ar = self.ar
    r.readInt32()
    fileVersionUE4 = r.readInt32()
    self.licenseeVersion = r.readInt32() & 0xFFFF
    customCount = r.readInt32()
    for _ in range(customCount): r.skip(20)
    self.headersSize = r.readInt32()
    self.packageGroup = readFString(r, ar)
    self.packageFlags = r.readInt32()
    self.nameCount = r.readUInt32()
    self.nameOffset = r.readUInt32()
    self.isUnversioned = fileVersionUE4 == 0
    ver = int(VERUE4.X26) if self.isUnversioned else fileVersionUE4
    self.fileVersion = ver & 0xFFFF
    ar.arVer = ver
    ar.arLicenseeVer = self.licenseeVersion
    if ver >= int(VERUE4.SERIALIZE_TEXT_IN_PACKAGES):
        r.readInt32()
        r.readInt32()
    self.exportCount = r.readUInt32()
    self.exportOffset = r.readUInt32()
    self.importCount = r.readUInt32()
    self.importOffset = r.readUInt32()

def serializeExport4(self, r, ar):
    pass

def loadNames4(self, r, ar):
    for i in range(self.summary.nameCount):
        nameStr = readFString(r, ar)
        self.names[i] = self.verifyName(nameStr, i)
        if ar.arVer >= int(VERUE4.NAME_HASHES_SERIALIZED): r.skip(4)
