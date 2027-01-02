from __future__ import annotations
import zlib
from io import BytesIO
from pathlib import Path
from ctypes import c_ulong, c_ulonglong
from openx.core import _pathExtension
from gamex import ArcBinaryT, BinaryArchive
from gamex.families.Microsoft.formats.binary import Binary_Xnb

import os, re, struct, numpy as np
# from io import BytesIO
from enum import Enum, Flag
from itertools import groupby
from openx.core import unsafe
from openx.gfx import TextureAsBytes, ITexture, TextureFormat, TexturePixel
from gamex import FileSource, MetaInfo, MetaContent, IHaveMetaInfo, DesSer

# typedefs
class BinaryReader: pass
class BinaryArchive: pass
class Archive: pass
class MetaManager: pass
class TextureFlags: pass

# Binary_Anim
class Binary_Anim(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Anim(r)

    #region Headers
    #endregion

    def __init__(self, r: BinaryReader):
        pass

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('Anim', items = [
            # MetaInfo(f'Default: {Default.GumpID}')
            ])
        ]

# Binary_Animdata
class Binary_Animdata(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Animdata(r)

    #region Headers

    class AnimRecord:
        _struct = ('<64s4B', 68)
        def __init__(self, t):
            (self.frames,
            self.unknown,
            self.frameCount,
            self.frameInterval,
            self.startInterval) = t
            self.frames = struct.unpack('<64B', self.frames)

    class Record:
        def __init__(self, record: object):
            self.frames = record.frames
            self.frameCount = record.frameCount
            self.frameInterval = record.frameInterval
            self.startInterval = record.startInterval

    records: dict[int, Record] = {}

    #endregion

    def __init__(self, r: BinaryReader):
        id = 0
        length = int(r.length / (4 + (8 * (64 + 4))))
        for i in range(length):
            r.skip(4)
            records = r.readSArray(self.AnimRecord, 8)
            for j in range(8):
                record = records[j]
                if record.frameCount > 0:
                    self.records[id] = self.Record(record)
                id += 1

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('Animdata', items = [
            MetaInfo(f'Records: {len(self.records)}')
            ])
        ]

# Binary_AsciiFont
class Binary_AsciiFont(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_AsciiFont(r)

    #region Headers

    class AsciiFont:
        characters: list[list[int]] = [None]*224
        height: int = 0
        def __init__(self, r: BinaryReader):
            self.widths = [0]*224
            self.heights = [0]*224
            r.readByte()
            for i in range(224):
                width = r.readByte(); height = r.readByte()
                r.readByte()
                self.widths[i] = width; self.heights[i] = height
                if width <= 0 or height <= 0: continue
                if height > self.height and i < 96: self.height = height

                length = width * height
                bd = list(np.frombuffer(r.readBytes(length << 1), dtype = np.uint16))
                for j in range(length):
                    if bd[j] != 0: bd[j] ^= 0x8000
                self.characters[i] = np.array(bd).tobytes()
    
    fonts: list[AsciiFont] = [None]*10

    #endregion

    def __init__(self, r: BinaryReader):
        for i in range(len(self.fonts)): self.fonts[i] = self.AsciiFont(r)

    def tryGlyph(self, fontIndex: int, ch: int):
        g = ch - 32
        if fontIndex < 0 or fontIndex >= len(self.fonts) or g < 0 or g >= 224: return None
        font = self.fonts[fontIndex]
        return (font.widths[g], font.heights[g], font.characters[g])

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('AsciiFont', items = [
            MetaInfo(f'Fonts: {len(self.fonts)}')
            ])
        ]

# Binary_BodyConverter
class Binary_BodyConverter(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_BodyConverter(r)

    #region Headers

    table1: list[int]
    table2: list[int]
    table3: list[int]
    table4: list[int]

    def contains(body: int) -> bool:
        return self.table1 & body >= 0 & body < len(self.table1) & self.table1[body] != -1 \
        or self.table2 & body >= 0 & body < len(self.table2) & self.table2[body] != -1 \
        or self.table3 & body >= 0 & body < len(self.table3) & self.table3[body] != -1 \
        or self.table4 & body >= 0 & body < len(self.table4) & self.table4[body] != -1
    
    def convert(body: int) -> (int, int):
        if self.table1 & body >= 0 & body < len(self.table1):
            val = self.table1[body]
            if val != -1: return (2, val)
        if self.table2 & body >= 0 & body < len(self.table2):
            val = self.table2[body]
            if val != -1: return (3, val)
        if self.table3 & body >= 0 & body < len(self.table3):
            val = self.table3[body]
            if val != -1: return (4, val)
        if self.table4 & body >= 0 & body < len(self.table4):
            val = self.table4[body]
            if val != -1: return (5, val)
        return (1, body)

    def getTrueBody(fileType: int, index: int) -> int:
        match fileType:
            case 1: return index
            case 2:
                if self.table1 & index >= 0:
                    for i in range(len(self.table1)):
                        if self.table1[i] == index: return i
            case 3:
                if self.table2 & index >= 0:
                    for i in range(len(self.table2)):
                        if self.table2[i] == index: return i
            case 4:
                if self.table3 & index >= 0:
                    for i in range(len(self.table3)):
                        if self.table3[i] == index: return i
            case 5:
                if self.table4 & index >= 0:
                    for i in range(len(self.table4)):
                        if self.table4[i] == index: return i
            case _: return index
        return -1

    #endregion

    def __init__(self, r: BinaryReader):
        list1 = []; list2 = []; list3 = []; list4 = []
        max1 = max2 = max3 = max4 = 0
        line: str
        while (line := r.readLine()):
            line = line.strip()
            if not line or line.startswith('#') or line.startswith('"#'): continue
            try:
                split = [x for x in re.split('\t| ', line) if x]
                hasOriginalBodyId = split[0].isdecimal()
                if not hasOriginalBodyId: continue
                original = int(split[0])

                anim2 = int(split[1]) if split[1].isdecimal() else -1
                anim3 = int(split[2]) if split[2].isdecimal() else -1
                anim4 = int(split[3]) if split[3].isdecimal() else -1
                anim5 = int(split[4]) if split[4].isdecimal() else -1

                if anim2 != -1:
                    if anim2 == 68: anim2 = 122
                    if original > max1: max1 = original
                    list1.append(original)
                    list1.append(anim2)
                if anim3 != -1:
                    if original > max2: max2 = original
                    list2.append(original)
                    list2.append(anim3)
                if anim4 != -1:
                    if original > max3: max3 = original
                    list3.append(original)
                    list3.append(anim4)
                if anim5 != -1:
                    if original > max4: max4 = original
                    list4.append(original)
                    list4.append(anim5)
            except: pass
            self.table1 = [0]*(max1 + 1)
            for i in range(0, len(list1), 2): self.table1[list1[i]] = list1[i + 1]
            self.table2 = [0]*(max2 + 1)
            for i in range(0, len(list2), 2): self.table2[list2[i]] = list2[i + 1]
            self.table3 = [0]*(max3 + 1)
            for i in range(0, len(list3), 2): self.table3[list3[i]] = list3[i + 1]
            self.table4 = [0]*(max4 + 1)
            for i in range(0, len(list4), 2): self.table4[list4[i]] = list4[i + 1]

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('BodyConverter', items = [
            MetaInfo(f'Table1: {len(self.table1)}'),
            MetaInfo(f'Table2: {len(self.table2)}'),
            MetaInfo(f'Table3: {len(self.table3)}'),
            MetaInfo(f'Table4: {len(self.table4)}'),
            ])
        ]

# Binary_BodyTable
class Binary_BodyTable(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_BodyTable(r)

    #region Headers

    class Record:
        def __init__(self, oldId: int, newId: int, newHue: int):
            self.oldId = oldId
            self.newId = newId
            self.newHue = newHue

    #endregion

    records: dict[int, Record] = {}

    def __init__(self, r: BinaryReader):
        line: str
        while (line := r.readLine()):
            line = line.strip()
            if not line or line.startswith('#') or line.startswith('"#'): continue
            try:
                index1 = line.find('{')
                index2 = line.find('}')

                param1 = line[:index1]
                param2 = line[index1 + 1:index2]
                param3 = line[(index2 + 1):]

                indexOf = param2.find(',')
                if indexOf > -1: param2 = param2[:indexOf].strip()

                oldId = int(param1)
                newId = int(param2)
                newHue = int(param3)
                self.records[oldId] = self.Record(oldId, newId, newHue)
            except: pass

    def __repr__(self): return DesSer.serialize(self)
        
    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('BodyTable', items = [
            MetaInfo(f'Records: {len(self.records)}')
            ])
        ]

# Binary_CalibrationInfo
class Binary_CalibrationInfo(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_CalibrationInfo(r)

    #region Headers

    class Record:
        def __init__(self, mask: bytes, vals: bytes, detX: bytes, detY: bytes, detZ: bytes, detF: bytes):
            self.mask = mask
            self.vals = vals
            self.detX = detX
            self.detY = detY
            self.detZ = detZ
            self.detF = detF

    defaultRecords: list[Record] = [
        Record(
            # Post 7.0.4.0 (Andreew)
            bytes([
                0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF,
                0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF
            ]),
            bytes([
                0xFF, 0xD0, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x11, 0x8B,
                0x82, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xD0, 0x5B, 0x83, 0x00, 0x00, 0x00, 0x00, 0x00, 0xEC
            ]),
            bytes([ 0x22, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x0C ]), # x
            bytes([ 0x22, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x08 ]), # y
            bytes([ 0x22, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x04 ]), # z
            bytes([ 0x22, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x10 ])),# f
        Record(
            # (arul) 6.0.9.x+ : Calibrates both
            bytes([
                0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF,
                0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF
            ]),
            bytes([
                0xFF, 0xD0, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x11, 0x8B,
                0x82, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xD0, 0x5E, 0xE9, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x0D
            ]),
            bytes([ 0x1F, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x0C ]),
            bytes([ 0x1F, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x08 ]),
            bytes([ 0x1F, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x04 ]),
            bytes([ 0x1F, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x10 ])),
        Record(
            # Facet
            bytes([
                0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF
            ]),
            bytes([
                0xA0, 0x00, 0x00, 0x00, 0x00, 0x84, 0xC0, 0x0F, 0x85, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x0D
            ]),
            bytes([]),
            bytes([]),
            bytes([]),
            bytes([ 0x01, 0x04, 0xFF, 0xFF, 0xFF, 0x01 ])),
        Record(
            # Location
            bytes([
                0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0x00, 0x00,
                0x00, 0x00, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0x00
            ]),
            bytes([
                0x8B, 0x15, 0x00, 0x00, 0x00, 0x00, 0x83, 0xC4, 0x10, 0x66, 0x89, 0x5A, 0x00, 0xA1, 0x00, 0x00,
                0x00, 0x00, 0x66, 0x89, 0x78, 0x00, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x66, 0x89, 0x71, 0x00
            ]),
            bytes([ 0x02, 0x04, 0x04, 0x0C, 0x01, 0x02 ]),
            bytes([ 0x0E, 0x04, 0x04, 0x15, 0x01, 0x02 ]),
            bytes([ 0x18, 0x04, 0x04, 0x1F, 0x01, 0x02 ]),
            bytes([])),
        Record(
            # UO3D Only, calibrates both
            bytes([
                0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0xFF,
                0xFF, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
                0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00
            ]),
            bytes([
                0xA1, 0x00, 0x00, 0x00, 0x00, 0x68, 0x40, 0x2E, 0x04, 0x01, 0x0F, 0xBF, 0x50, 0x00, 0x0F, 0xBF,
                0x48, 0x00, 0x52, 0x51, 0x0F, 0xBF, 0x50, 0x00, 0x52, 0x8D, 0x85, 0xE4, 0xFD, 0xFF, 0xFF, 0x68,
                0x00, 0x00, 0x00, 0x00, 0x50, 0xE8, 0x07, 0x44, 0x10, 0x00, 0x8A, 0x0D, 0x00, 0x00, 0x00, 0x00
            ]),
            bytes([ 0x01, 0x04, 0x04, 0x17, 0x01, 0x02 ]),
            bytes([ 0x01, 0x04, 0x04, 0x11, 0x01, 0x02 ]),
            bytes([ 0x01, 0x04, 0x04, 0x0D, 0x01, 0x02 ]),
            bytes([ 0x2C, 0x04, 0xFF, 0xFF, 0xFF, 0x01 ]))
        ]

    #endregion

    records: list[Record] = []

    def __init__(self, r: BinaryReader):
        line: str
        while (line := r.readLine()):
            line = line.strip()
            if line.lower() != 'begin': continue
            mask, vals, detx, dety, detz, detf
            if (mask := _readBytes(r)) == None: continue
            if (vals := _readBytes(r)) == None: continue
            if (detx := _readBytes(r)) == None: continue
            if (dety := _readBytes(r)) == None: continue
            if (detz := _readBytes(r)) == None: continue
            if (detf := _readBytes(r)) == None: continue
            self.records.append(self.Record(mask, vals, detx, dety, detz, detf))
        self.records += self.defaultRecords

    @staticmethod
    def _readBytes(r: BinaryReader) -> bytes:
        line = r.readLine()
        if not line: return None
        b = bytes((line.Length + 2) / 3)
        index = 0
        for i in range(0, line.length + 1, 3):
            ch = line[i + 0]; cl = line[i + 1]
            # parse ch
            if ch >= '0' & ch <= '9': ch -= '0'
            elif ch >= 'a' & ch <= 'f': ch -= ('a' - 10)
            elif ch >= 'A' & ch <= 'F': ch -= ('A' - 10)
            else: return None
            # parse cl
            if cl >= '0' & cl <= '9': cl -= '0'
            elif cl >= 'a' & cl <= 'f': cl -= ('a' - 10)
            elif cl >= 'A' & cl <= 'F': cl -= ('A' - 10)
            else: return None
            # add
            b[index] = ((ch << 4) | cl) & 0xff; index += 1
        return b
    
    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('CalibrationInfo', items = [
            MetaInfo(f'Records: {len(self.records)}')
            ])
        ]

# Binary_Gump
class Binary_Gump(IHaveMetaInfo, ITexture):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Gump(r, f.fileSize, f.compressed)

    def __init__(self, r: BinaryReader, length: int, extra: int):
        width = self.width = (extra >> 16) & 0xFFFF
        height = self.height = extra & 0xFFFF
        self.pixels = []
        if width <= 0 | height <= 0: return
        self.load(r.readBytes(length), width, height)

    def load(self, data: bytes, width: int, height: int) -> None:
        lookup = np.frombuffer(data, dtype = np.int32); dat = np.frombuffer(data, dtype = np.uint16); lookup_ = 0; datLen = len(dat)
        bd = self.pixels = bytearray(width * height << 1)
        mv = memoryview(np.frombuffer(bd, dtype = np.uint16))
        line = 0
        for y in range(height):
            count = lookup[lookup_] << 1; lookup_ += 1
            cur = line; end = line + width
            while cur < end:
                if count < datLen: color = dat[count + 0]; next = cur + int(dat[count + 1]); count += 2
                else: color = 0
                if color == 0: cur = next
                else:
                    color ^= 0x8000
                    while cur < next: mv[cur] = color; cur += 1
            line += width

    def loadWithHue(self, data: bytes, hue: 'Binary_Hues.Record', onlyHueGrayPixels: bool) -> None:
        pass

    #region ITexture

    format: tuple = (TextureFormat.BGRA1555, TexturePixel.Unknown)
    width: int = 0
    height: int = 0
    depth: int = 0
    mipMaps: int = 1
    texFlags: TextureFlags = 0
    def create(self, platform: str, func: callable): return func(TextureAsBytes(self.pixels, self.format, None))

    #endregion

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Texture', name = os.path.basename(file.path), value = self)),
        MetaInfo('Gump', items = [
            MetaInfo(f'Width: {self.width}'),
            MetaInfo(f'Height: {self.height}')
            ])
        ]

# Binary_GumpDef
class Binary_GumpDef(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_GumpDef(r)

    def __init__(self, r: BinaryReader):
        line: str
        while (line := r.readLine()):
            line = line.strip()
            if not line or line.startswith('#'): continue
            defs = line.replace('\t', ' ').split(' ')
            if len(defs) != 3: continue
            inGump = int(defs[0])
            outGump = int(defs[1].replace('{', '').replace('}', ''))
            outHue = int(defs[2])
            self.records[inGump] = (outGump, outHue)

    records: dict[int, (int, int)] = {}

    def itemHasGumpTranslation(self, gumpIndex: int) -> tuple:
        if gumpIndex in self.records and (z := self.records[gumpIndex]): return (True, z[0], z[1])
        return (False, 0, 0)

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('GumpDef', items = [
                MetaInfo(f'Count: {len(self.records)}')
            ])
        ]

# Binary_Hues
class Binary_Hues(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Hues(r)

    #region Headers

    class HueRecord:
        _struct = ('<64s2h20s', 88)
        def __init__(self, t):
            (self.colors,
            self.tableStart,
            self.tableEnd,
            self.name) = t

    class Record:
        def __init__(self, id: str, s: object = None):
            self.id = id
            if not s: self.colors = [0]*32; self.name = 'Null'; return
            self.colors = unsafe.fixedTArray('H', s.colors, 32)
            self.tableStart = s.tableStart
            self.tableEnd = s.tableEnd
            self.name = unsafe.fixedAString(s.name, 20)

    #endregion

    records: list[Record] = [None] * 3000

    def __init__(self, r: BinaryReader):
        blockCount = r.length // 708
        if blockCount > 375: blockCount = 375
        id = 0
        for i in range(blockCount):
            r.skip(4)
            records = r.readSArray(self.HueRecord, 8)
            for j in range(8): self.records[id] = Binary_Hues.Record(id, records[j]); id += 1
        for i in range(id, len(self.records)): self.records[id] = Binary_Hues.Record(id); id += 1

    def tryRamp(self, hueIndex: int):
        return self.records[hueIndex].colors if 0 <= hueIndex < len(self.records) else None

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('Hues', items = [
            MetaInfo(f'Records: {len(self.records)}')
            ])
        ]

# Binary_Land
class Binary_Land(IHaveMetaInfo, ITexture):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Land(r, f.fileSize)

    def __init__(self, r: BinaryReader, length: int):
        bdata = np.frombuffer(r.readBytes(length), dtype = np.uint16); bdata_ = 0
        bd = self.pixels = bytearray(44 * 44 << 1)
        mv = memoryview(np.frombuffer(bd, dtype = np.uint16))
        width = 44
        line = 0
        # run
        xOffset = 21; xRun = 2
        for y in range(22):
            cur = line + xOffset; end = cur + xRun
            while cur < end: mv[cur] = bdata[bdata_] ^ 0x8000; cur += 1; bdata_ += 1
            xOffset -= 1; xRun += 2; line += width
        # run
        xOffset = 0; xRun = 44
        for y in range(22):
            cur = line + xOffset; end = cur + xRun
            while cur < end: mv[cur] = bdata[bdata_] ^ 0x8000; cur += 1; bdata_ += 1
            xOffset += 1; xRun -= 2; line += width

    #region ITexture

    format: tuple = (TextureFormat.BGRA1555, TexturePixel.Unknown)
    width: int = 44
    height: int = 44
    depth: int = 0
    mipMaps: int = 1
    texFlags: TextureFlags = 0
    def create(self, platform: str, func: callable): return func(TextureAsBytes(self.pixels, self.format, None))

    #endregion

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Texture', name = os.path.basename(file.path), value = self)),
        MetaInfo('Land', items = [
            MetaInfo(f'Width: {self.width}'),
            MetaInfo(f'Height: {self.height}')
            ])
        ]

# Binary_Light
class Binary_Light(IHaveMetaInfo, ITexture):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Light(r, f.fileSize, f.compressed)

    def __init__(self, r: BinaryReader, length: int, extra: int):
        bdata = np.frombuffer(r.readBytes(length), dtype = np.int8); bdata_ = 0
        width = self.width = extra & 0xFFFF
        height = self.height = (extra >> 16) & 0xFFFF
        if width <= 0 or height <= 0: return
        bd = self.pixels = bytearray(width * height << 1)
        mv = memoryview(np.frombuffer(bd, dtype = np.uint16))
        line = 0
        for y in range(height):
            cur = line; end = cur + width
            while cur < end: v = int(bdata[bdata_]); bdata_ += 1; mv[cur] = (((0x1f + v) << 10) + ((0x1F + v) << 5) + (0x1F + v)) & 0xFFFF; cur += 1
            line += width

    #region ITexture

    format: tuple = (TextureFormat.BGRA1555, TexturePixel.Unknown)
    width: int = 0
    height: int = 0
    depth: int = 0
    mipMaps: int = 1
    texFlags: TextureFlags = 0
    def create(self, platform: str, func: callable): return func(TextureAsBytes(self.pixels, self.format, None))

    #endregion

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Texture', name = os.path.basename(file.path), value = self)),
        MetaInfo('Light', items = [
            MetaInfo(f'Width: {self.width}'),
            MetaInfo(f'Height: {self.height}')
            ])
        ]

# Binary_MobType
class Binary_MobType(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_MobType(r)

    #region Headers

    class MobType(Enum):
        Null = -1
        Monster = 0
        Animal = 1
        Humanoid = 2

    class Record:
        def __init__(self, type: str, flags: str):
            self.flags = flags
            match type:
                case 'MONSTER': self.animationType = Binary_MobType.MobType.Monster
                case 'ANIMAL': self.animationType = Binary_MobType.MobType.Animal
                case 'SEA_MONSTER': self.animationType = Binary_MobType.MobType.Monster
                case 'HUMAN': self.animationType = Binary_MobType.MobType.Humanoid
                case 'EQUIPMENT': self.animationType = Binary_MobType.MobType.Humanoid
                case _: self.animationType = Binary_MobType.MobType.Null

    #endregion

    records: dict[int, Record] = {}

    def __init__(self, r: BinaryReader):
        line: str
        while (line := r.readLine()):
            line = line.strip()
            if not line or line.startswith('#'): continue
            data = line.replace('   ', '\t').split('\t')
            bodyID = int(data[0])
            self.records[bodyID] = Binary_MobType.Record(data[1].strip(), data[2].strip())

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('MobType', items = [
            MetaInfo(f'Count: {len(self.records)}')
            ])
        ]

# Binary_MultiMap
class Binary_MultiMap(IHaveMetaInfo, ITexture):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_MultiMap(r, f)

    def __init__(self, r: BinaryReader, f: FileSource):
        if f.path.startswith('facet'):
            width = self.width = r.readInt16()
            height = self.height = r.readInt16()
            bd = self.pixels = bytearray(width * height << 1)
            mv = memoryview(np.frombuffer(bd, dtype = np.uint16))
            line = 0
            for y in range(height):
                colorsCount = r.readInt32() // 3
                cur = line; endline = line + width
                for c in range(colorsCount):
                    count = r.readByte()
                    color = r.readInt16()
                    end = cur + count
                    while cur < end:
                        if cur > endline: break
                        mv[cur] = color ^ 0x8000; cur += 1
                line += width
        else:
            width = self.width = r.readInt32()
            height = self.height = r.readInt32()
            bd = self.pixels = bytearray(width * height << 1)
            mv = memoryview(np.frombuffer(bd, dtype = np.uint16))
            line = 0
            cur = line
            len = r.length - r.tell()
            b = r.readBytes(len)
            j = x = 0
            while j != len:
                pixel = b[j]; j += 1
                count = pixel & 0x7f
                # black or white color
                color = 0x8000 if (pixel & 0x80) != 0 else 0xffff
                for i in range(count):
                    mv[cur + x] = color; x += 1
                    if x < width: continue
                    cur += width
                    x = 0

    #region ITexture

    format: tuple = (TextureFormat.BGRA1555, TexturePixel.Unknown)
    width: int = 0
    height: int = 0
    depth: int = 0
    mipMaps: int = 1
    texFlags: TextureFlags = 0
    def create(self, platform: str, func: callable): return func(TextureAsBytes(self.pixels, self.format, None))

    #endregion

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Texture', name = os.path.basename(file.path), value = self)),
        MetaInfo('MultiMap', items = [
            MetaInfo(f'Width: {self.width}'),
            MetaInfo(f'Height: {self.height}')
            ])
        ]

# Binary_MusicDef
class Binary_MusicDef(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_MusicDef(r)

    def __init__(self, r: BinaryReader):
        line: str
        while (line := r.readLine()):
            splits = re.split(r'[ ,\t]+', line)
            if len(splits) < 2 or len(splits) > 3: continue
            index = int(splits[0])
            name = splits[1].strip()
            doesLoop = len(splits) == 3 and splits[2] == 'loop'
            self.records[index] = (name, doesLoop)

    records: dict[int, tuple] = {}

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('MusicDef', items = [
            MetaInfo(f'Count: {len(self.records)}')
            ])
        ]

# Binary_Multi
class Binary_Multi(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Multi(r)

    #region Headers

    #endregion

    def __init__(self, r: BinaryReader):
        pass

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('XX', items = [
            # MetaInfo(f'Fonts: {len(self.fonts)}')
            ])
        ]

# Binary_RadarColor
class Binary_RadarColor(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_RadarColor(r)

    #region Headers

    #endregion

    def __init__(self, r: BinaryReader):
        pass

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('XX', items = [
            # MetaInfo(f'Fonts: {len(self.fonts)}')
            ])
        ]

# Binary_SkillGroups
class Binary_SkillGroups(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_SkillGroups(r)

    #region Headers

    #endregion

    def __init__(self, r: BinaryReader):
        pass

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('XX', items = [
            # MetaInfo(f'Fonts: {len(self.fonts)}')
            ])
        ]

# Binary_Skills
class Binary_Skills(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Skills(r)

    #region Headers

    #endregion

    def __init__(self, r: BinaryReader):
        pass

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('XX', items = [
            # MetaInfo(f'Fonts: {len(self.fonts)}')
            ])
        ]

# Binary_Sound
class Binary_Sound(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Sound(r)

    #region Headers

    #endregion

    def __init__(self, r: BinaryReader):
        pass

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('XX', items = [
            # MetaInfo(f'Fonts: {len(self.fonts)}')
            ])
        ]

# Binary_SpeechList
class Binary_SpeechList(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_SpeechList(r)

    #region Headers

    #endregion

    def __init__(self, r: BinaryReader):
        pass

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('XX', items = [
            # MetaInfo(f'Fonts: {len(self.fonts)}')
            ])
        ]

# Binary_Art
class Binary_Art(IHaveMetaInfo, ITexture):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Art(r, f.fileSize)

    def __init__(self, r: BinaryReader, length: int):
        bdata = np.frombuffer(r.readBytes(length), dtype = np.uint16); bdata_ = 0
        count = 2
        width = self.width = bdata[count]; count += 1
        height = self.height = bdata[count]; count += 1
        if width <= 0 or height <= 0: return
        start = height + 4
        lookups = [start + bdata[count + i] for i in range(height)]; count += height
        bd = self.pixels = bytearray(width * height << 1)
        mv = memoryview(np.frombuffer(bd, dtype = np.uint16))
        line = 0
        for y in range(height):
            count = lookups[y]
            cur = line
            xOffset = xRun = 0
            while (xOffset := bdata[count+0]) + (xRun := bdata[count+1]) != 0:
                count += 2
                if xOffset > width: break
                cur += xOffset
                if xOffset + xRun > width: break
                # run
                end = cur + xRun
                while cur < end: mv[cur] = bdata[count] ^ 0x8000; cur += 1; count += 1
            line += width

    #region ITexture

    format: tuple = (TextureFormat.BGRA1555, TexturePixel.Unknown)
    width: int = 0
    height: int = 0
    depth: int = 0
    mipMaps: int = 1
    texFlags: TextureFlags = 0
    def create(self, platform: str, func: callable): return func(TextureAsBytes(self.pixels, self.format, None))

    #endregion

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Texture', name = os.path.basename(file.path), value = self)),
        MetaInfo('Art', items = [
            MetaInfo(f'Width: {self.width}'),
            MetaInfo(f'Height: {self.height}')
            ])
        ]

# Binary_StringTable
class Binary_StringTable(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_StringTable(r, f)
    _current: dict[str, 'Binary_StringTable'] = {}

    #region Headers

    class RecordFlag(Flag):
        Original = 0x0
        Custom = 0x1
        Modified = 0x2

    class Record:
        def __init__(self, text: str, flag: 'RecordFlag'):
            self.text = text
            self.flag = flag

    #endregion

    strings: dict[int, str] = {}
    records: dict[int, Record] = {}

    def __init__(self, r: BinaryReader, f: FileSource):
        raw = r.readBytes(r.length - r.tell())
        if len(raw) >= 4 and raw[3] == 0x8E:
            dec = Binary_UO.zlibBwtDecode(raw)
            if dec: raw = dec
        self.strings = {}
        self.records = {}
        pos = 6
        n = len(raw)
        while pos + 7 <= n:
            id = struct.unpack_from('<i', raw, pos)[0]
            flag = Binary_StringTable.RecordFlag(raw[pos + 4])
            length = struct.unpack_from('<H', raw, pos + 5)[0]
            pos += 7
            if pos + length > n: break
            text = raw[pos:pos + length].decode('utf-8', errors='replace').rstrip('\0')
            pos += length
            self.records[id] = Binary_StringTable.Record(text, flag)
            self.strings[id] = text
        Binary_StringTable._current[os.path.splitext(f.path[1:])[1]] = self

    def getString(self, id: int) -> str: return z if 'enu' in Binary_StringTable._current and (y := Binary_StringTable._current['enu']) and id in y.strings[id] and (z := y.strings[id]) else ''

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('StringTable', items = [
            MetaInfo(f'Count: {len(self.records)}')
            ])
        ]

# Binary_TileData
class Binary_TileData(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_TileData(r)

    #region Headers

    #endregion

    def __init__(self, r: BinaryReader):
        pass

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('XX', items = [
            # MetaInfo(f'Fonts: {len(self.fonts)}')
            ])
        ]

# Binary_UnicodeFont
class Binary_UnicodeFont(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_UnicodeFont(r)

    #region Headers

    #endregion

    def __init__(self, r: BinaryReader):
        pass

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('XX', items = [
            # MetaInfo(f'Fonts: {len(self.fonts)}')
            ])
        ]

# Binary_Verdata
class Binary_Verdata(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Verdata(r, s)
    instance: object = None

    #region Headers

    class Patch:
        _struct = ('<5i ', 20)
        def __init__(self, t):
            (self.file,
            self.index,
            self.offset,
            self.fileSize,
            self.extra) = t

    #endregion

    def __init__(self, r: BinaryReader, s: BinaryArchive):
        self.archive = s
        patches = r.readL32SArray(self.Patch)
        self.patches = { k: list(g) for k, g in groupby(sorted(patches)) }
        Binary_Verdata.instance = self

    def readData(self, offset: int, fileSize: int): return Archive.ReaderT(lambda r: BytesIO(r.seek(offset).readBytes(fileSize)))

    def __repr__(self): return DesSer.serialize(self)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self)),
        MetaInfo('Verdata', items = [
                MetaInfo(f'Patches: {len(self.patches)}')
            ])
        ]

#region Binary_UO

# Binary_UO
class Binary_UO(ArcBinaryT):
    #region Factories

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> (object, callable):
        match source.path.lower():
            case 'animdata.mul': return (0, Binary_Animdata.factory)
            case 'fonts.mul': return (0, Binary_AsciiFont.factory)
            case 'bodyconv.def': return (0, Binary_BodyConverter.factory)
            case 'body.def': return (0, Binary_BodyTable.factory)
            case 'calibration.cfg': return (0, Binary_CalibrationInfo.factory)
            case 'gump.def': return (0, Binary_GumpDef.factory)
            case 'hues.mul': return (0, Binary_Hues.factory)
            case 'mobtypes.txt': return (0, Binary_MobType.factory)
            case x if x == 'multimap.rle' or x.startswith('facet'): return (0, Binary_MultiMap.factory)
            case 'music/digital/config.txt': return (0, Binary_MusicDef.factory)
            case 'radarcol.mul': return (0, Binary_RadarColor.factory)
            case 'skillgrp.mul': return (0, Binary_SkillGroups.factory)
            case 'speech.mul': return (0, Binary_SpeechList.factory)
            case 'tiledata.mul': return (0, Binary_TileData.factory)
            case x if x.startswith('cliloc'): return (0, Binary_StringTable.factory)
            case 'verdata.mul': return (0, Binary_Verdata.factory)
            # server
            case 'data/containers.cfg': return (0, ServerBinary_Container.factory)
            case 'data/bodytable.cfg': return (0, ServerBinary_BodyTable.factory)
            case _:
                match _pathExtension(source.path).lower():
                    case '.xnb': return (0, Binary_Xnb.factory)
                    case '.anim': return (0, Binary_Anim.factory)
                    case '.tex': return (0, Binary_Gump.factory)
                    case '.land': return (0, Binary_Land.factory)
                    case '.light': return (0, Binary_Light.factory)
                    case '.art': return (0, Binary_Art.factory)
                    case '.multi': return (0, Binary_Multi.factory)
                    case _: (0, None)

    #endregion

    #region Headers

    class IdxFile:
        _struct = ('<3i', 12)
        def __init__(self, t):
            (self.offset,
            self.fileSize,
            self.extra) = t

    class UopHeader:
        _struct = ('<i2q2i', 28)
        def __init__(self, t):
            (self.magic,
            self.versionSignature,
            self.nextBlock,
            self.blockCapacity,
            self.count) = t

    class UopRecord:
        _struct = ('<q3iQIh', 34)
        def __init__(self, t):
            (self.offset,
            self.headerLength,
            self.compressedLength,
            self.decompressedLength,
            self.hash,
            self.adler32,
            self.flag) = t
        @property
        def fileSize(self) -> int: return self.compressedLength if self.flag == 1 else self.decompressedLength

    #endregion

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object) -> None:
        if source.binPath.endswith('.uop'): self.readUop(source, r)
        else: self.readIdx(source, r)
        
    #region UOP

    UOP_MAGIC = 0x50594D

    def readUop(self, source: BinaryArchive, r: BinaryReader):
        name = Path(source.binPath).name
        def parse_():
            match name:
                case 'artLegacyMUL.uop': return ('.tga', 0x14000, 0x13FDC, False, lambda i: f'land/file{i:05x}.land' if i < 0x4000 else f'art/file{i:05x}.art')
                case 'gumpartLegacyMUL.uop': return (".tga", 0xFFFF, 0, True, lambda i: f'file{i:05x}.tex')
                case 'soundLegacyMUL.uop': return (".dat", 0xFFF, 0, False, lambda i: f'file{i:05x}.wav')
                # length < 0: count comes from the header. Hash is build/{stem}/{index:08}.dat.
                case x if x.startswith('map'): return ('.dat', -1, 0, False, lambda i: f'file{i:05x}.dat')
                case _: return (None, 0, 0, False, lambda i: f'file{i:05x}.dat')
        extension, length, idxLength, extra, pathFunc = parse_()
        uopPattern = Path(source.binPath).stem.lower()

        # read header
        header = r.readS(self.UopHeader)
        if header.magic != self.UOP_MAGIC: raise Exception('BAD MAGIC')
        isMap = length < 0
        if isMap: length = header.count if header.count >= 0 else 0

        # record count
        self.count = idxLength if idxLength > 0 else 0

        # find hashes
        hashes = {}
        for i in range(length): hashes[self.createUopHash(f'build/{uopPattern}/{i:08}{extension}'.encode('ascii'))] = i

        # load files
        files = [None] * length
        nextBlock = header.nextBlock
        r.seek(nextBlock)
        while True:
            filesCount = r.readInt32()
            nextBlock = r.readInt64()
            for i in range(filesCount):
                record = r.readS(self.UopRecord)
                if record.offset == 0 or record.hash not in hashes: continue
                idx = hashes[record.hash]
                if idx < 0 or idx > length: raise Exception('hashes dictionary and files collection have different count of entries!')
                file = files[idx] = FileSource(
                    id = idx,
                    path = pathFunc(idx),
                    offset = record.offset + record.headerLength,
                    fileSize = record.compressedLength if record.flag == 3 else record.fileSize)
                # Flag 3 is zlib then BWT (client 7.0.104+). Width and height sit in that payload.
                if record.flag == 3:
                    file.flags = 3
                    file.packedSize = record.compressedLength
                    file.tag = record.decompressedLength
                if isMap:
                    file.flags = record.flag
                    file.tag = record.decompressedLength
                # load extra
                if not extra or record.flag == 3: continue
                def peek_(z):
                    r.seek(file.offset)
                    extra = r.readBytes(8)
                    extra1 = ((extra[3] << 24) | (extra[2] << 16) | (extra[1] << 8) | extra[0]) & 0xffff
                    extra2 = ((extra[7] << 24) | (extra[6] << 16) | (extra[5] << 8) | extra[4]) & 0xffff
                    file.offset += 8
                    file.compressed = extra1 << 16 | extra2
                r.peek(peek_)
            if r.f.seek(nextBlock, os.SEEK_SET) == 0: break
        source.files = [s for s in files if s]

    @staticmethod
    def createUopHash2(s: str) -> int:
        eax = c_ulong(); ebx = c_ulong(); ecx = c_ulong(); edx = c_ulong()
        esi = c_ulong(); edi = c_ulong()
        length = len(s)
        ebx.value = edi.value = esi.value = length + 0xDEADBEEF
        for i in range(0, length, 12):
            if not (i + 12 < length): break
            edi.value = c_ulong((s[i + 7] << 24) | (s[i + 6] << 16) | (s[i + 5] << 8) | s[i + 4]).value + edi.value
            esi.value = c_ulong((s[i + 11] << 24) | (s[i + 10] << 16) | (s[i + 9] << 8) | s[i + 8]).value + esi.value
            edx.value = c_ulong((s[i + 3] << 24) | (s[i + 2] << 16) | (s[i + 1] << 8) | s[i]).value - esi.value
            edx.value = (edx.value + ebx.value) ^ (esi.value >> 28) ^ (esi.value << 4); esi.value += edi.value
            edi.value = (edi.value - edx.value) ^ (edx.value >> 26) ^ (edx.value << 6); edx.value += esi.value
            esi.value = (esi.value - edi.value) ^ (edi.value >> 24) ^ (edi.value << 8); edi.value += edx.value
            ebx.value = (edx.value - esi.value) ^ (esi.value >> 16) ^ (esi.value << 16); esi.value += edi.value
            edi.value = (edi.value - ebx.value) ^ (ebx.value >> 13) ^ (ebx.value << 19); ebx.value += esi.value
            esi.value = (esi.value - edi.value) ^ (edi.value >> 28) ^ (edi.value << 4); edi.value += ebx.value

        length2 = length - i
        if length2 > 0:
            if length2 >= 12: esi.value += s[i + 11] << 24
            if length2 >= 11: esi.value += s[i + 10] << 16
            if length2 >= 10: esi.value += s[i + 9] << 8
            if length2 >= 9: esi.value += s[i + 8]
            if length2 >= 8: edi.value += s[i + 7] << 24
            if length2 >= 7: edi.value += s[i + 6] << 16
            if length2 >= 6: edi.value += s[i + 5] << 8
            if length2 >= 5: edi.value += s[i + 4]
            if length2 >= 4: ebx.value += s[i + 3] << 24
            if length2 >= 3: ebx.value += s[i + 2] << 16
            if length2 >= 2: ebx.value += s[i + 1] << 8
            if length2 >= 1: ebx.value += s[i]
            esi.value = (esi.value ^ edi.value) - ((edi.value >> 18) ^ (edi.value << 14))
            ecx.value = (esi.value ^ ebx.value) - ((esi.value >> 21) ^ (esi.value << 11))
            edi.value = (edi.value ^ ecx.value) - ((ecx.value >> 7) ^ (ecx.value << 25))
            esi.value = (esi.value ^ edi.value) - ((edi.value >> 16) ^ (edi.value << 16))
            edx.value = (esi.value ^ ecx.value) - ((esi.value >> 28) ^ (esi.value << 4))
            edi.value = (edi.value ^ edx.value) - ((edx.value >> 18) ^ (edx.value << 14))
            eax.value = (esi.value ^ edi.value) - ((edi.value >> 8) ^ (edi.value << 24))
            return c_ulonglong(edi.value << 32).value | eax.value
        return c_ulonglong(esi << 32).value | eax.value

    @staticmethod
    def createUopHash(s: str) -> int:
        length = len(s)
        eax = ecx = edx = ebx = esi = edi = 0
        ebx = edi = esi = length + 0xDEADBEEF
        for i in range(0, length, 12):
            if not (i + 12 < length): break
            edi = ((((s[i + 7] << 24) | (s[i + 6] << 16) | (s[i + 5] << 8) | s[i + 4]) & 0xffffffff) + edi) & 0xffffffff
            esi = ((((s[i + 11] << 24) | (s[i + 10] << 16) | (s[i + 9] << 8) | s[i + 8]) & 0xffffffff) + esi) & 0xffffffff
            edx = ((((s[i + 3] << 24) | (s[i + 2] << 16) | (s[i + 1] << 8) | s[i]) & 0xffffffff) - esi) & 0xffffffff
            edx = ((edx + ebx) ^ (esi >> 28) ^ (esi << 4)) & 0xffffffff; esi = (esi + edi) & 0xffffffff
            edi = ((edi - edx) ^ (edx >> 26) ^ (edx << 6)) & 0xffffffff; edx = (edx + esi) & 0xffffffff
            esi = ((esi - edi) ^ (edi >> 24) ^ (edi << 8)) & 0xffffffff; edi = (edi + edx) & 0xffffffff
            ebx = ((edx - esi) ^ (esi >> 16) ^ (esi << 16)) & 0xffffffff; esi = (esi + edi) & 0xffffffff
            edi = ((edi - ebx) ^ (ebx >> 13) ^ (ebx << 19)) & 0xffffffff; ebx = (ebx + esi) & 0xffffffff
            esi = ((esi - edi) ^ (edi >> 28) ^ (edi << 4)) & 0xffffffff; edi = (edi + ebx) & 0xffffffff
        length2 = length - i
        if length2 > 0:
            if length2 >= 12: esi = (esi + (s[i + 11] << 24) & 0xffffffff) & 0xffffffff
            if length2 >= 11: esi = (esi + (s[i + 10] << 16) & 0xffffffff) & 0xffffffff
            if length2 >= 10: esi = (esi + (s[i + 9] << 8) & 0xffffffff) & 0xffffffff
            if length2 >= 9: esi = (esi + (s[i + 8]) & 0xffffffff) & 0xffffffff
            if length2 >= 8: edi = (edi + (s[i + 7] << 24) & 0xffffffff) & 0xffffffff
            if length2 >= 7: edi = (edi + (s[i + 6] << 16) & 0xffffffff) & 0xffffffff
            if length2 >= 6: edi = (edi + (s[i + 5] << 8) & 0xffffffff) & 0xffffffff
            if length2 >= 5: edi = (edi + (s[i + 4]) & 0xffffffff) & 0xffffffff
            if length2 >= 4: ebx = (ebx + (s[i + 3] << 24) & 0xffffffff) & 0xffffffff
            if length2 >= 3: ebx = (ebx + (s[i + 2] << 16) & 0xffffffff) & 0xffffffff
            if length2 >= 2: ebx = (ebx + (s[i + 1] << 8) & 0xffffffff) & 0xffffffff
            if length2 >= 1: ebx = (ebx + (s[i]) & 0xffffffff) & 0xffffffff
            esi = ((esi ^ edi) - ((edi >> 18) ^ (edi << 14))) & 0xffffffff
            ecx = ((esi ^ ebx) - ((esi >> 21) ^ (esi << 11))) & 0xffffffff
            edi = ((edi ^ ecx) - ((ecx >> 7) ^ (ecx << 25))) & 0xffffffff
            esi = ((esi ^ edi) - ((edi >> 16) ^ (edi << 16))) & 0xffffffff
            edx = ((esi ^ ecx) - ((esi >> 28) ^ (esi << 4))) & 0xffffffff
            edi = ((edi ^ edx) - ((edx >> 18) ^ (edx << 14))) & 0xffffffff
            eax = ((esi ^ edi) - ((edi >> 8) ^ (edi << 24))) & 0xffffffff
            return (edi << 32) & 0xffffffffffffffff | eax
        return (esi << 32) & 0xffffffffffffffff | eax

    # Flat mul over map slices. tag (int) is the logical span; flags == 1 is zlib.
    def openMap(self, source):
        return Binary_UO._MapMul(source)

    class _MapMul:
        def __init__(self, source):
            self.source = source
            self.parts = sorted(source.files, key=lambda f: f.id)
            self.spans = []
            self.starts = []
            total = 0
            for file in self.parts:
                span = file.tag if type(file.tag) is int else file.fileSize
                self.spans.append(span)
                self.starts.append(total)
                total += span
            self.length = total
            self.pos = 0
            self.cache = [None] * len(self.parts)

        def tell(self): return self.pos

        def seek(self, offset, whence=0):
            if whence == 0: self.pos = offset
            elif whence == 1: self.pos += offset
            elif whence == 2: self.pos = self.length + offset
            else: raise Exception('bad whence')
            return self.pos

        def read(self, size=-1):
            if size is None or size < 0: size = 0 if self.pos >= self.length else self.length - self.pos
            if size == 0 or self.pos >= self.length: return b''
            if self.pos + size > self.length: size = self.length - self.pos
            chunks = []
            left = size
            while left > 0:
                index = self._at(self.pos)
                if index < 0: break
                data = self._part(index)
                local = self.pos - self.starts[index]
                n = min(left, self.spans[index] - local, len(data) - local)
                if n <= 0: break
                chunks.append(data[local:local + n])
                self.pos += n
                left -= n
            return b''.join(chunks)

        def _at(self, pos):
            lo = 0
            hi = len(self.parts) - 1
            while lo <= hi:
                mid = lo + ((hi - lo) >> 1)
                start = self.starts[mid]
                if pos < start: hi = mid - 1
                elif pos >= start + self.spans[mid]: lo = mid + 1
                else: return mid
            return -1

        def _part(self, index):
            got = self.cache[index]
            if got is not None: return got
            file = self.parts[index]
            span = self.spans[index]
            def load(r):
                r.seek(file.offset)
                if file.flags == 1: return zlib.decompress(r.readBytes(int(file.fileSize)))
                return r.readBytes(int(span))
            got = self.source.readerT(load)
            self.cache[index] = got
            return got

    #endregion

    #region IDX

    def readIdx(self, source: BinaryArchive, r: BinaryReader):
        def parse():
            match Path(source.binPath).name:
                case 'anim.idx': return ('anim.mul', 0x40000, 6, lambda i: f'file{i:05x}.anim')
                case 'anim2.idx': return ('anim2.mul', 0x10000, -1, lambda i: f'file{i:05x}.anim')
                case 'anim3.idx': return ('anim3.mul', 0x20000, -1, lambda i: f'file{i:05x}.anim')
                case 'anim4.idx': return ('anim4.mul', 0x20000, -1, lambda i: f'file{i:05x}.anim')
                case 'anim5.idx': return ('anim5.mul', 0x20000, -1, lambda i: f'file{i:05x}.anim')
                case x if x.lower().startswith('anim') and x.lower().endswith('.idx'): return (x[:-4] + '.mul', 0x20000, -1, lambda i: f'file{i:05x}.anim')
                case 'artidx.mul': return ('art.mul', 0x14000, 4, lambda i: f'land/file{i:05x}.land' if i < 0x4000 else f'static/file{i:05x}.art')
                case 'gumpidx.mul': return ('Gumpart.mul', 0xFFFF, 12, lambda i: f'file{i:05x}.tex')
                case 'multi.idx': return ('multi.mul', 0x2200, 14, lambda i: f'file{i:05x}.multi')
                case 'lightidx.mul': return ('light.mul', 0x4000, -1, lambda i: f'file{i:05x}.light')
                case 'skills.idx': return ('Skills.mul', 55, 16, lambda i: f'file{i:05x}.skill')
                case 'soundidx.mul': return ('sound.mul', 0x1000, 8, lambda i: f'file{i:05x}.wav')
                case 'texidx.mul': return ('texmaps.mul', 0x4000, 10, lambda i: f'file{i:05x}.dat')
                case _: raise Exception()
        mulPath, length, fileId, pathFunc = parse()
        source.binPath = mulPath

        # record count
        self.count = r.length // 12

        # load files
        id = 0
        files: list[FileSource] = [FileSource(
            id = id,
            path = pathFunc(id),
            offset = s.offset,
            fileSize = s.fileSize,
            compressed = s.extra,
            tag = (id := id + 1)) for s in r.readSArray(self.IdxFile, self.count)]
        source.files = files
        # fill with empty
        # for i in range(self.count, length):
        #     files.append(FileSource(
        #         id = i,
        #         path = pathFunc(i),
        #         offset = -1,
        #         fileSize = -1,
        #         compressed = -1))

        # apply patch
        verdata = Binary_Verdata.instance
        if verdata and fileId in verdata.patches:
            for patch in [patch for patch in verdata.patches[fileId] if patch.index > 0 and patch.index < len(files)]:
                file = files[patch.index]
                file.offset = patch.offset
                file.fileSize = patch.fileSize | (1 << 31)
                file.compressed = patch.extra

        # public static int Art_MaxItemId
        #     => Art_Instance.Count >= 0x13FDC ? 0xFFDC // High Seas
        #     : Art_Instance.Count == 0xC000 ? 0x7FFF // Stygian Abyss
        #     : 0x3FFF; // ML and older

        # public static bool Art_IsUOAHS
        #     => Art_MaxItemId >= 0x13FDC;

        # public static ushort Art_ClampItemId(int itemId, bool checkMaxId = true)
        #     => itemId < 0 || (checkMaxId && itemId > Art_MaxItemId) ? (ushort)0U : (ushort)itemId;

    #endregion

    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        if file.offset < 0: return None
        fileSize = file.fileSize & 0x7FFFFFFF
        if (file.fileSize & (1 << 31)) != 0: return Binary_Verdata.instance.readData(file.offset, fileSize)
        if file.flags == 3: return self.readZlibBwt(r, file)
        r.seek(file.offset)
        return BytesIO(r.readBytes(fileSize))

    # UOP flag 3. Inflate, then the BWT. The first eight bytes are width and height.
    def readZlibBwt(self, r: BinaryReader, file: FileSource):
        compLen = file.packedSize or 0
        if compLen <= 0: return None
        r.seek(file.offset)
        inflated = zlib.decompress(r.readBytes(compLen))
        raw = self.zlibBwtDecode(inflated)
        if raw is None or len(raw) < 8: return None
        w = int.from_bytes(raw[0:4], 'little', signed = True)
        h = int.from_bytes(raw[4:8], 'little', signed = True)
        if w <= 0 or h <= 0 or w > 4096 or h > 4096: return None
        pixels = raw[8:]
        file.compressed = (w << 16) | (h & 0xFFFF)
        file.fileSize = len(pixels)
        return BytesIO(pixels)

    @staticmethod
    def zlibBwtDecode(buffer: bytes):
        if buffer is None or len(buffer) < 6: return None
        table = [0] * (256 * 256)
        first = buffer[4]
        lo = first
        hi = 0
        for i in range(len(table)):
            table[i] = lo | (hi << 8)
            lo = (lo + 1) & 0xFF
            if lo == 0: hi = (hi + 1) & 0xFF
        table.sort()
        lst = bytearray(len(buffer) - 4)
        pos = 5
        n = 0
        while pos < len(buffer):
            current = first
            value = table[current]
            if current > 0:
                while True:
                    table[current] = table[current - 1]
                    current -= 1
                    if current <= 0: break
            table[0] = value
            lst[n] = value & 0xFF
            n += 1
            first = buffer[pos]
            pos += 1
        return Binary_UO.bwtExpand(lst)

    @staticmethod
    def bwtExpand(input):
        if input is None or len(input) < 1024: return None
        partial = [int.from_bytes(input[i * 4:i * 4 + 4], 'little', signed = True) for i in range(256)]
        partial += [0] * (256 * 2)
        total = sum(partial[i] for i in range(256))
        if total <= 0: return None
        tmp = partial[:256]
        nonZero = sum(1 for i in range(256) if partial[i] != 0)
        frequency = [0] * 256
        for i in range(256):
            value = 0
            index = 0
            for j in range(256):
                if tmp[j] > value:
                    index = j
                    value = tmp[j]
            if value == 0: break
            frequency[i] = index
            tmp[index] = 0
        symbol = list(range(256))
        m = 0
        for i in range(nonZero):
            freq = frequency[i]
            at = m + 1024
            if at >= len(input): return None
            symbol[input[at]] = freq
            partial[freq + 256] = m + 1
            m += partial[freq]
            partial[freq + 512] = m
        val = symbol[0]
        output = bytearray(total)
        for count in range(total):
            firstVal = partial[val + 256]
            output[count] = val & 0xFF
            if firstVal >= partial[val + 512]:
                nonZero -= 1
                if nonZero > 0:
                    for i in range(nonZero): symbol[i] = symbol[i + 1]
                    val = symbol[0]
            else:
                at = firstVal + 1024
                if at >= len(input): return None
                idx = input[at]
                partial[val + 256] = firstVal + 1
                if idx != 0:
                    for i in range(idx): symbol[i] = symbol[i + 1]
                    symbol[idx] = val
                    val = symbol[0]
        return bytes(output)

#endregion
