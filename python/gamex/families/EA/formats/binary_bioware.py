from __future__ import annotations
import os
import struct
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, FileSource, MetaInfo, IHaveMetaInfo
from gamex.families.Uncore.formats.compression import decompressZlib, decompressZstd

def _ascii(b, stop: bool, trim: bool) -> str:
    raw = bytes(b)
    if stop:
        n = raw.find(b'\x00')
        if n >= 0: raw = raw[:n]
    else:
        n = len(raw)
        while n > 0 and raw[n - 1] == 0: n -= 1
        raw = raw[:n]
    s = ''.join(chr(c) if c < 128 else '?' for c in raw)
    return s.strip() if trim else s

def _utf8Trim(b) -> str:
    raw = bytes(b)
    n = len(raw)
    while n > 0 and raw[n - 1] == 0: n -= 1
    return raw[:n].decode('utf-8', 'replace')

def _i16(v: int) -> int:
    v &= 0xFFFF
    return v - 0x10000 if v & 0x8000 else v

def _i32(v: int) -> int:
    v &= 0xFFFFFFFF
    return v - 0x100000000 if v & 0x80000000 else v


#region Binary_Gff

class Binary_Gff(IHaveMetaInfo):
    GFF_VERSION3_2 = 0x322e3356
    GFF_VERSION3_3 = 0x332e3356
    TYPES = {0x20474c44: 'DLG', 0x20424451: 'QDB', 0x20545351: 'QST'}

    class ResourceRef:
        def __init__(self, name): self.name = name

    class LocalizedRef:
        def __init__(self, dialogID, values):
            self.dialogID = dialogID
            self.values = values

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s): return Binary_Gff(r)

    def __init__(self, r: BinaryReader):
        self.type = r.readUInt32()
        version = r.readUInt32()
        structOffset = r.readUInt32(); structCount = r.readUInt32()
        fieldOffset = r.readUInt32(); fieldCount = r.readUInt32()
        labelOffset = r.readUInt32(); labelCount = r.readUInt32()
        fieldDataOffset = r.readUInt32(); r.readUInt32()
        fieldIndicesOffset = r.readUInt32(); r.readUInt32()
        listIndicesOffset = r.readUInt32(); r.readUInt32()
        if version != self.GFF_VERSION3_2 and version != self.GFF_VERSION3_3: raise Exception('BAD MAGIC')
        r.seek(structOffset)
        structs = []
        counts = []
        dataOffs = []
        index = {}
        for _ in range(structCount):
            id_ = r.readUInt32(); data = r.readUInt32(); count = r.readUInt32()
            s = {}
            structs.append(s); counts.append(count); dataOffs.append(data)
            if id_ == 0: continue
            s['_'] = id_
            if id_ in index: raise Exception('An item with the same key has already been added.')
            index[id_] = s
        r.seek(fieldOffset)
        fields = []
        for _ in range(fieldCount):
            typ = r.readUInt32(); label = r.readUInt32(); data = r.readUInt32()
            fields.append((label, self.fieldValue(r, typ, data, structs, fieldDataOffset, listIndicesOffset)))
        r.seek(labelOffset)
        labels = [_ascii(r.readBytes(16), False, False) for _ in range(labelCount)]
        for i in range(structCount):
            count = counts[i]; data = dataOffs[i]
            if count == 1:
                label, value = fields[data]
                self.addField(structs[i], labels[label], value)
                continue
            r.seek(fieldIndicesOffset + data)
            for _ in range(count):
                label, value = fields[r.readUInt32()]
                self.addField(structs[i], labels[label], value)
        self.root = structs[0]
        self.index = index

    def fieldValue(self, r, typ, data, structs, fieldDataOffset, listIndicesOffset):
        if typ == 0: return data & 0xFF
        if typ == 1: return chr(data & 0xFFFF)
        if typ == 2: return data & 0xFFFF
        if typ == 3: return _i16(data)
        if typ == 4: return data & 0xFFFFFFFF
        if typ == 5: return _i32(data)
        if typ == 8: return struct.unpack('<f', struct.pack('<I', data & 0xFFFFFFFF))[0]
        if typ == 14: return structs[data]
        if typ == 15:
            r.seek(listIndicesOffset + data)
            n = r.readUInt32()
            lst = []
            for _ in range(n):
                idx = r.readUInt32()
                if idx >= len(structs): raise Exception()
                lst.append(structs[idx])
            return lst
        r.seek(fieldDataOffset + data)
        if typ == 6: return r.readUInt64()
        if typ == 7: return r.readInt64()
        if typ == 9: return r.readDouble()
        if typ == 10: return self.readL32(r)
        if typ == 11: return self.ResourceRef(self.readL8(r))
        if typ == 12:
            r.skip(4)
            dialogID = r.readUInt32()
            values = []
            for _ in range(r.readUInt32()): values.append((r.readUInt32(), self.readL32(r)))
            return self.LocalizedRef(dialogID, values)
        if typ == 13: return bytes(r.readBytes(r.readUInt32()))
        raise Exception(str(typ))

    def readL32(self, r: BinaryReader):
        length = r.readUInt32()
        if length == 0: return None
        return _utf8Trim(r.readBytes(length))

    def readL8(self, r: BinaryReader):
        length = r.readByte()
        if length == 0: return None
        return _utf8Trim(r.readBytes(length))

    def addField(self, target: dict, name: str, value) -> None:
        if name in target: raise Exception('An item with the same key has already been added.')
        target[name] = value

    def typeName(self) -> str: return self.TYPES.get(self.type, str(self.type))

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo('BinaryGFF', items=[MetaInfo(f'Type: {self.typeName()}')])
    ]

#endregion
