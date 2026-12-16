from __future__ import annotations
from gamex.families.Epic.formats.core.uCore import VERUE4, FName, readArray, readFString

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

# UE4 FObjectExport at the working file version. Package bools are 4 bytes.
# readExportHeader4 reads a body that is inside this reader.
def serializeExport4(self, r, ar):
    self.classIndex = r.readInt32()
    r.readInt32() # SuperIndex
    if ar.arVer >= int(VERUE4.TemplateIndex_IN_COOKED_EXPORTS): r.readInt32()
    self.packageIndex = r.readInt32()
    self.objectName = FName(r, ar)
    if ar.arVer < int(VERUE4.REMOVE_ARCHETYPE_INDEX_FROM_LINKER_TABLES): r.readInt32()
    r.readUInt32() # ObjectFlags
    if ar.arVer < int(VERUE4.X64BIT_EXPORTMAP_SERIALSIZES):
        self.serialSize = r.readInt32()
        self.serialOffset = r.readInt32()
    else:
        self.serialSize = r.readInt64()
        self.serialOffset = r.readInt64()
    forced = r.readInt32() != 0 # bForcedExport
    r.readInt32() # bNotForClient
    r.readInt32() # bNotForServer
    self.exportFlags = 1 if forced else 0
    if ar.arVer < int(VERUE4.REMOVE_NET_INDEX): readArray(r, ar, lambda z: z.readInt32())
    r.readGuid()
    r.readInt32() # PackageFlags
    if ar.arVer >= int(VERUE4.LOAD_FOR_EDITOR_GAME): r.readInt32() # bNotAlwaysLoadedForEditorGame
    if ar.arVer >= int(VERUE4.COOKED_ASSETS_IN_EDITOR_SUPPORT): r.readInt32() # bIsAsset
    if ar.arVer >= int(VERUE4.PRELOAD_DEPENDENCIES_IN_COOKED_EXPORTS):
        r.readInt32(); r.readInt32(); r.readInt32(); r.readInt32(); r.readInt32()

def loadNames4(self, r, ar):
    for i in range(self.summary.nameCount):
        nameStr = readFString(r, ar)
        self.names[i] = self.verifyName(nameStr, i)
        if ar.arVer >= int(VERUE4.NAME_HASHES_SERIALIZED): r.skip(4)

# Tagged properties through None. A cursor already at the serial end closes with no flag.
# One, two, or three bytes left fail. Otherwise an int32 object-guid flag (1 is 16 bytes).
# Each tag size is the payload count. Payloads are not decoded. Names come from the name table.
# True when that header ends at end.
def readExportHeader4(self, r, end) -> bool:
    ver = self.arVer
    while True:
        name = _headerName(self, r, end)
        if name is None: return False
        if name == 'None': break
        typeName = _headerName(self, r, end)
        if typeName is None: return False
        if r.tell() + 8 > end: return False
        size = r.readInt32()
        r.readInt32() # ArrayIndex
        if size < 0: return False
        if typeName == 'StructProperty':
            if _headerName(self, r, end) is None: return False
            if ver >= int(VERUE4.STRUCT_GUID_IN_PROPERTY_TAG):
                if r.tell() + 16 > end: return False
                r.readGuid()
        elif typeName == 'BoolProperty':
            if r.tell() + 1 > end: return False
            r.readByte()
        elif typeName == 'ByteProperty' or typeName == 'EnumProperty':
            if _headerName(self, r, end) is None: return False
        elif typeName == 'ArrayProperty' and ver >= int(VERUE4.ARRAY_PROPERTY_INNER_TAGS):
            if _headerName(self, r, end) is None: return False
        elif ver >= int(VERUE4.PROPERTY_TAG_SET_MAP_SUPPORT) and typeName == 'SetProperty':
            if _headerName(self, r, end) is None: return False
        elif ver >= int(VERUE4.PROPERTY_TAG_SET_MAP_SUPPORT) and typeName == 'MapProperty':
            if _headerName(self, r, end) is None or _headerName(self, r, end) is None: return False
        if ver >= int(VERUE4.PROPERTY_GUID_IN_PROPERTY_TAG):
            if r.tell() + 1 > end: return False
            if r.readByte() != 0:
                if r.tell() + 16 > end: return False
                r.readGuid()
        if size > end - r.tell(): return False
        r.skip(size)
    if r.tell() == end: return True
    if r.tell() + 4 > end: return False
    flag = r.readInt32()
    if flag < 0 or flag > 1: return False
    if flag == 1:
        if r.tell() + 16 > end: return False
        r.readGuid()
    return r.tell() == end

def _headerName(self, r, end):
    if r.tell() + 8 > end: return None
    index = r.readInt32()
    extra = r.readInt32()
    names = self.names
    if index < 0 or extra < 0 or names is None or index >= len(names): return None
    return names[index] if extra == 0 else f'{names[index]}_{extra - 1}'

def readExportBodies4(self, r) -> None:
    if self.names is None or self.exports is None or (self.summary.packageFlags & 0x2000) != 0: return
    fileEnd = r.length
    if not isinstance(fileEnd, int) or fileEnd < 0: return
    back = r.tell()
    for exp in self.exports:
        if exp.serialSize <= 0 or exp.serialOffset < 0: continue
        spanEnd = exp.serialOffset + exp.serialSize
        if exp.serialOffset > fileEnd or spanEnd > fileEnd: continue
        r.seek(exp.serialOffset)
        readExportHeader4(self, r, spanEnd)
    r.seek(back)
