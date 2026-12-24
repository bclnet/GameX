from __future__ import annotations
import hashlib
from enum import Enum, Flag
from openx.core import BinaryReader
from openx.core.poly.log import info as logInfo
from gamex import ArcBinaryT, FileSource

#region Binary_Scumm

class Features(Flag):
    SixteenColors = 0x01
    Old256 = 0x02
    FewLocals = 0x04
    Demo = 0x08
    Is16BitColor = 0x10
    AudioTracks = 0x20

Platform = Enum('Platform', {
    'None': 0,
    'Apple2GS': 1,
    'C64': 2,
    'Amiga': 3,
    'AtariST': 4,
    'SegaCD': 5,
    'Macintosh': 6,
    'FMTowns': 7,
})

class ArrayDefinition:
    def __init__(self):
        self.index = 0
        self.type = 0
        self.dim1 = 0
        self.dim2 = 0

class ObjectFlags(Flag):
    CountX = 0b00
    CountS = 0b01
    CountI = 0b10
    CountMask = 0b11
    Loop1 = 0b00100
    Loop2 = 0b01000
    Loop3 = 0b01100
    Loop4 = 0b10000
    Loop5 = 0b10100
    LoopMask = 0b11100
    CXL1 = CountX | Loop1
    CSL1 = CountS | Loop1
    CSL2 = CountS | Loop2
    CSL3 = CountS | Loop3
    CSL4 = CountS | Loop4
    CIL5 = CountS | Loop5

class ResourceFlags(Flag):
    CountX = 0b00
    CountB = 0b01
    CountS = 0b10
    CountMask = 0b11
    Loop1 = 0b00100
    Loop2 = 0b01000
    Loop3 = 0b01100
    Loop4 = 0b10000
    LoopMask = 0b11100
    CXL1 = CountX | Loop1
    CXL2 = CountX | Loop2
    CBL1 = CountB | Loop1
    CBL2 = CountB | Loop2
    CSL3 = CountB | Loop3
    CSL4 = CountB | Loop4

def _flagValue(flag) -> int:
    return flag.value if isinstance(flag, Flag) else int(flag)

def _hasFlag(value, flag) -> bool:
    return (_flagValue(value) & _flagValue(flag)) == _flagValue(flag)

def _toOffset(offset: int) -> int:
    return 0xFFFFFFFF if offset == 0xFFFF else offset

def _parseEnum(enumType, name: str):
    for item in enumType:
        if item.name.lower() == name.lower(): return item
    raise Exception(name)

def _parseFeatures(text: str) -> Features:
    value = Features(0)
    for part in text.split(' '):
        value |= _parseEnum(Features, part)
    return value

def _applyDetect(detector, s: dict) -> dict:
    s = dict(s)
    s['variant'] = detector.data['variants'][s['variant']]
    s['features'] = _parseFeatures(s['features'])
    s['platform'] = _parseEnum(Platform, s['platform'] if 'platform' in s else 'None')
    return s

def _detectHash(detector, r: BinaryReader) -> str:
    kind = detector.data['type'] if 'type' in detector.data else 'md5'
    match kind:
        case 'crc':
            seed = 0xEDB88320
            table = []
            for i in range(256):
                n = i
                for _ in range(8): n = (n >> 1) ^ seed if (n & 1) != 0 else n >> 1
                table.append(n)
            crc = 0xFFFFFFFF
            length = r.length
            for _ in range(length):
                crc = (crc >> 8) ^ table[(crc ^ r.readByte()) & 0xFF]
            crc ^= 0xFFFFFFFF
            return f'{crc:x}'
        case 'md5':
            data = bytes(r.readBytes(1024 * 1024))
            return hashlib.md5(data).hexdigest()
        case _: raise Exception(f'Unknown Type {kind}')

def _detectScumm(game, r: BinaryReader) -> dict:
    detector = game.detectors['scumm'] if game.detectors and 'scumm' in game.detectors else None
    if detector is None: return None
    if hasattr(detector, 'get'):
        return game.detect('scumm', None, r, _applyDetect)
    hashs = detector.data['hashs'] if 'hashs' in detector.data else None
    if hashs is None: raise Exception('Hashs')
    r.seek(0)
    digest = _detectHash(detector, r)
    r.seek(0)
    row = None
    if isinstance(hashs, dict): row = hashs[digest] if digest in hashs else None
    else: row = next((s for s in hashs if s.get('hash') == digest), None)
    return None if row is None else _applyDetect(detector, row)

class ByteXorStream:
    def __init__(self, stream, byte: int):
        self.stream = stream
        self.byte = byte
    def read(self, count: int = -1) -> bytes:
        data = self.stream.read(count)
        return bytes(b ^ self.byte for b in data)
    def seek(self, offset: int, origin: int = 0) -> int: return self.stream.seek(offset, origin)
    def tell(self) -> int: return self.stream.tell()
    def seekable(self) -> bool: return self.stream.seekable()
    def close(self) -> None: pass

class ResourceIndex:
    CLASSIC_MAGIC = 0x0A31
    ENHANCE_MAGIC = 0x0100

    def __init__(self, r: BinaryReader, game, detect: dict):
        self.objectIDMap = None
        self.objectOwnerTable = None
        self.objectStateTable = None
        self.classData = None
        self.roomNames = None
        self.roomResources = None
        self.scriptResources = None
        self.soundResources = None
        self.costumeResources = None
        self.charsetResources = None
        self.roomScriptResources = None
        self.arrayDefinitions = []
        self.numVerbs = 100
        self.numInventory = 80
        self.numVariables = 800
        self.numBitVariables = 4096
        self.numLocalObjects = 200
        self.numArray = 50
        self.numGlobalScripts = 200
        self.objectRoomTable = None
        self.audioNames = []
        self.V0_roomDisks = None
        self.V0_roomTracks = None
        self.V0_roomSectors = None

        varient = detect['variant']
        features = detect['features']
        version = varient['version']
        oldBundle = version <= 3 and _hasFlag(features, Features.SixteenColors)
        match version:
            case 0: self.load0(game, r, detect)
            case 1: self.load0(game, r, detect) if detect['platform'] == Platform['C64'] else self.load2(game, r, detect)
            case 2: self.load2(game, r, detect)
            case 3: self.load3_16(game, r, detect) if oldBundle else self.load3(game, r, detect, 0 if _hasFlag(features, Features.Old256) else 0xff)
            case 4: self.load4(game, r, detect)
            case 5: self.load5(game, r, detect)
            case 6: self.load6(game, r, detect)
            case 7: self.load7(game, r, detect)
            case 8: self.load8(game, r, detect)
            case _: raise Exception(f'Version {0} is not supported.')

    #region Reads

    def readObjects(self, r: BinaryReader, flags: ObjectFlags, count: int = 0) -> None:
        match ObjectFlags(_flagValue(flags) & _flagValue(ObjectFlags.CountMask)):
            case ObjectFlags.CountX: pass
            case ObjectFlags.CountS: count = r.readUInt16()
            case ObjectFlags.CountI: count = r.readInt32()
            case _: raise Exception()
        match ObjectFlags(_flagValue(flags) & _flagValue(ObjectFlags.LoopMask)):
            case ObjectFlags.Loop1:
                self.objectOwnerTable = [0] * count
                self.objectStateTable = [0] * count
                self.classData = [0] * count
                for i in range(count):
                    tmp = r.readByte()
                    self.objectStateTable[i] = tmp >> 4
                    self.objectOwnerTable[i] = tmp & 0x0F
            case ObjectFlags.Loop2:
                self.objectOwnerTable = [0] * count
                self.objectStateTable = [0] * count
                self.classData = [0] * count
                for i in range(count):
                    self.classData[i] = r.readByte() | (r.readByte() << 8) | (r.readByte() << 16)
                    tmp = r.readByte()
                    self.objectStateTable[i] = tmp >> 4
                    self.objectOwnerTable[i] = tmp & 0x0F
            case ObjectFlags.Loop3:
                self.objectOwnerTable = [0] * count
                self.objectStateTable = [0] * count
                for i in range(count):
                    tmp = r.readByte()
                    self.objectStateTable[i] = tmp >> 4
                    self.objectOwnerTable[i] = tmp & 0x0F
                self.classData = r.readPArray(None, '<I', count)
            case ObjectFlags.Loop4:
                self.objectStateTable = list(r.readBytes(count))
                self.objectRoomTable = list(r.readBytes(count))
                self.objectOwnerTable = [0xFF] * count
                self.classData = r.readPArray(None, '<I', count)
            case ObjectFlags.Loop5:
                self.objectIDMap = {}
                self.objectStateTable = [0] * count
                self.objectRoomTable = [0] * count
                self.objectOwnerTable = [0] * count
                self.classData = [0] * count
                for i in range(count):
                    name = r.readFAString(40)
                    self.objectIDMap[name] = i
                    self.objectStateTable[i] = r.readByte()
                    self.objectRoomTable[i] = r.readByte()
                    self.classData[i] = r.readUInt32()
                    self.objectOwnerTable[i] = 0xFF

    @staticmethod
    def readResources(r: BinaryReader, flags: ResourceFlags, count: int = 0) -> list:
        match ResourceFlags(_flagValue(flags) & _flagValue(ResourceFlags.CountMask)):
            case ResourceFlags.CountX: pass
            case ResourceFlags.CountB: count = r.readByte()
            case ResourceFlags.CountS: count = r.readUInt16()
            case _: raise Exception()
        res = [None] * count
        rooms = r.readBytes(count)
        match ResourceFlags(_flagValue(flags) & _flagValue(ResourceFlags.LoopMask)):
            case ResourceFlags.Loop1:
                for i in range(count): res[i] = (i, _toOffset(r.readUInt16()))
            case ResourceFlags.Loop2:
                for i in range(count): res[i] = (rooms[i], _toOffset(r.readUInt16()))
            case ResourceFlags.Loop3:
                for i in range(count): res[i] = (r.readByte(), r.readUInt32())
            case ResourceFlags.Loop4:
                for i in range(count): res[i] = (rooms[i], r.readUInt32())
        return res

    @staticmethod
    def readNames(r: BinaryReader) -> list[str]:
        values = [None] * r.readUInt16()
        for i in range(len(values)):
            values[i] = r.readFAString(9)
        return values

    @staticmethod
    def readRoomNames(r: BinaryReader) -> dict:
        values = {}
        room = r.readByte()
        while room != 0:
            name = r.readBytes(9)
            chars = []
            for i in range(9):
                c = name[i] ^ 0xFF
                if c == 0: continue
                chars.append(chr(c))
            values[room] = ''.join(chars)
            room = r.readByte()
        return values

    def readMaxSizes(self, r: BinaryReader, game, features: Features, ver: int) -> None:
        match ver:
            case 5:
                self.numVariables = r.readUInt16()
                r.readUInt16()
                self.numBitVariables = r.readUInt16()
                self.numLocalObjects = r.readUInt16()
                r.readUInt16()
                numCharsets = r.readUInt16()
                r.readUInt16()
                r.readUInt16()
                self.numInventory = r.readUInt16()
            case 6:
                self.numVariables = r.readUInt16()
                r.readUInt16()
                self.numBitVariables = r.readUInt16()
                self.numLocalObjects = r.readUInt16()
                self.numArray = r.readUInt16()
                r.readUInt16()
                self.numVerbs = r.readUInt16()
                numFlObject = r.readUInt16()
                self.numInventory = r.readUInt16()
                numRooms = r.readUInt16()
                numScripts = r.readUInt16()
                numSounds = r.readUInt16()
                numCharsets = r.readUInt16()
                numCostumes = r.readUInt16()
                numGlobalObjects = r.readUInt16()
            case 7:
                r.skip(50)
                r.skip(50)
                self.numVariables = r.readUInt16()
                self.numBitVariables = r.readUInt16()
                r.readUInt16()
                numGlobalObjects = r.readUInt16()
                self.numLocalObjects = r.readUInt16()
                numNewNames = r.readUInt16()
                self.numVerbs = r.readUInt16()
                numFlObject = r.readUInt16()
                self.numInventory = r.readUInt16()
                self.numArray = r.readUInt16()
                numRooms = r.readUInt16()
                numScripts = r.readUInt16()
                numSounds = r.readUInt16()
                numCharsets = r.readUInt16()
                numCostumes = r.readUInt16()
                self.numGlobalScripts = 300 if game.id == 'FT' and _hasFlag(features, Features.Demo) else 2000
            case 8:
                r.skip(50)
                r.skip(50)
                self.numVariables = r.readInt32()
                self.numBitVariables = r.readInt32()
                r.readInt32()
                numScripts = r.readInt32()
                numSounds = r.readInt32()
                numCharsets = r.readInt32()
                numCostumes = r.readInt32()
                numRooms = r.readInt32()
                r.readInt32()
                numGlobalObjects = r.readInt32()
                r.readInt32()
                self.numLocalObjects = r.readInt32()
                numNewNames = r.readInt32()
                numFlObject = r.readInt32()
                self.numInventory = r.readInt32()
                self.numArray = r.readInt32()
                self.numVerbs = r.readInt32()
                self.numGlobalScripts = 2000

    @staticmethod
    def readIndexFile(r: BinaryReader) -> list:
        values = []
        num = r.readUInt16()
        while num != 0:
            a = r.readUInt16()
            b = r.readUInt16()
            c = r.readUInt16()
            item = ArrayDefinition()
            item.index = num
            item.type = c
            item.dim2 = a
            item.dim1 = b
            values.append(item)
            num = r.readUInt16()
        return values

    #endregion

    #region Loads

    def load0(self, game, r: BinaryReader, detect: dict) -> None:
        self.V0_roomDisks = [0] * 59
        self.V0_roomTracks = [0] * 59
        self.V0_roomSectors = [0] * 59
        if game.id == 'MM':
            numGlobalObjects = 256; numRooms = 55; numCostumes = 25
            if _hasFlag(detect['features'], Features.Demo): numScripts = 55; numSounds = 40
            else: numScripts = 160; numSounds = 70
        else:
            numGlobalObjects = 775; numRooms = 59; numCostumes = 38; numScripts = 155; numSounds = 127

        if detect['platform'] == Platform['Apple2GS']: r.seek(142080)

        magic = r.readUInt16()
        if magic != self.CLASSIC_MAGIC: raise Exception('BAD MAGIC')

        self.readObjects(r, ObjectFlags.CXL1, numGlobalObjects)

        for i in range(numRooms): self.V0_roomDisks[i] = r.readByte() - ord('0')
        for i in range(numRooms):
            self.V0_roomSectors[i] = r.readByte()
            self.V0_roomTracks[i] = r.readByte()
        self.costumeResources = self.readResources(r, ResourceFlags.CXL2, numCostumes)
        self.scriptResources = self.readResources(r, ResourceFlags.CXL2, numScripts)
        self.soundResources = self.readResources(r, ResourceFlags.CXL2, numSounds)

    def load2(self, game, r_: BinaryReader, detect: dict) -> None:
        r = BinaryReader(ByteXorStream(r_.f, 0xff), leaveOpen = True)
        magic = r.readUInt16()
        match magic:
            case self.CLASSIC_MAGIC:
                if game.id == 'MM': numGlobalObjects = 800; numRooms = 55; numCostumes = 35; numScripts = 200; numSounds = 100
                elif game.id == 'ZMatAM': numGlobalObjects = 775; numRooms = 61; numCostumes = 37; numScripts = 155; numSounds = 120
                else: raise Exception(f'Version2 for {game.id} is not supported.')
                self.readObjects(r, ObjectFlags.CXL1, numGlobalObjects)
                self.roomResources = self.readResources(r, ResourceFlags.CXL1, numRooms)
                self.costumeResources = self.readResources(r, ResourceFlags.CXL2, numCostumes)
                self.scriptResources = self.readResources(r, ResourceFlags.CXL2, numScripts)
                self.soundResources = self.readResources(r, ResourceFlags.CXL2, numSounds)
                return
            case self.ENHANCE_MAGIC:
                self.readObjects(r, ObjectFlags.CSL1)
                self.roomResources = self.readResources(r, ResourceFlags.CBL1)
                self.costumeResources = self.readResources(r, ResourceFlags.CBL2)
                self.scriptResources = self.readResources(r, ResourceFlags.CBL2)
                self.soundResources = self.readResources(r, ResourceFlags.CBL2)
                return
            case _: raise Exception('BAD MAGIC')

    def load3_16(self, game, r_: BinaryReader, detect: dict) -> None:
        r = BinaryReader(ByteXorStream(r_.f, 0xff), leaveOpen = True)
        magic = r.readUInt16()
        if magic != self.ENHANCE_MAGIC: raise Exception('BAD MAGIC')
        self.readObjects(r, ObjectFlags.CSL2)
        self.roomResources = self.readResources(r, ResourceFlags.CBL1)
        self.costumeResources = self.readResources(r, ResourceFlags.CBL2)
        self.scriptResources = self.readResources(r, ResourceFlags.CBL2)
        self.soundResources = self.readResources(r, ResourceFlags.CBL2)

    def load3(self, game, r_: BinaryReader, detect: dict, xorByte: int) -> None:
        indy3FmTowns = game.id == 'IJatLC' and detect['platform'] == Platform['FMTowns']
        r = BinaryReader(ByteXorStream(r_.f, xorByte), leaveOpen = True) if xorByte != 0 else r_
        while r.tell() < r.length:
            r.readUInt32()
            block = r.readInt16()
            match block:
                case 0x4E52: self.roomNames = self.readRoomNames(r)
                case 0x5230: self.roomResources = self.readResources(r, ResourceFlags.CSL3)
                case 0x5330: self.scriptResources = self.readResources(r, ResourceFlags.CSL3)
                case 0x4E30: self.soundResources = self.readResources(r, ResourceFlags.CSL3)
                case 0x4330: self.costumeResources = self.readResources(r, ResourceFlags.CSL3)
                case 0x4F30:
                    self.readObjects(r, ObjectFlags.CSL2)
                    if indy3FmTowns: r.skip(32)
                case _: logInfo(f'Unknown block {block:X2}')

    def load4(self, game, r_: BinaryReader, detect: dict) -> None:
        self.load3(game, r_, detect, 0)

    def load5(self, game, r_: BinaryReader, detect: dict) -> None:
        features = detect['features']
        r = BinaryReader(ByteXorStream(r_.f, 0x69), leaveOpen = True)
        while r.tell() < r.length:
            block = r.readUInt32()
            r.readUInt32E()
            match block:
                case 0x4D414E52: self.roomNames = self.readRoomNames(r)
                case 0x5358414D: self.readMaxSizes(r, game, features, 5)
                case 0x4F4F5244: self.roomResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x52435344: self.scriptResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x554F5344: self.soundResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x534F4344: self.costumeResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x52484344: self.charsetResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x4A424F44: self.readObjects(r, ObjectFlags.CSL3)
                case _: logInfo(f'Unknown block {block:X2}')

    def load6(self, game, r_: BinaryReader, detect: dict) -> None:
        features = detect['features']
        r = BinaryReader(ByteXorStream(r_.f, 0x69), leaveOpen = True)
        while r.tell() < r.length:
            block = r.readUInt32()
            r.readUInt32E()
            match block:
                case 0x52484344 | 0x46524944: self.charsetResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x4A424F44: self.readObjects(r, ObjectFlags.CSL3)
                case 0x4D414E52: self.roomNames = self.readRoomNames(r)
                case 0x4F4F5244 | 0x52524944: self.roomResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x52435344 | 0x53524944: self.scriptResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x534F4344 | 0x43524944: self.costumeResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x5358414D: self.readMaxSizes(r, game, features, 6)
                case 0x554F5344 | 0x4E524944: self.soundResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x59524141: self.arrayDefinitions = self.readIndexFile(r)
                case _: logInfo(f'Unknown block {block:X2}')

    def load7(self, game, r: BinaryReader, detect: dict) -> None:
        features = detect['features']
        while r.tell() < r.length:
            block = r.readUInt32()
            r.readUInt32E()
            match block:
                case 0x52484344 | 0x46524944: self.charsetResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x4A424F44: self.readObjects(r, ObjectFlags.CSL4)
                case 0x4D414E52: self.roomNames = self.readRoomNames(r)
                case 0x4F4F5244 | 0x52524944: self.roomResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x52435344 | 0x53524944: self.scriptResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x534F4344 | 0x43524944: self.costumeResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x5358414D: self.readMaxSizes(r, game, features, 7)
                case 0x554F5344 | 0x4E524944: self.soundResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x59524141: self.arrayDefinitions = self.readIndexFile(r)
                case 0x4D414E41: self.audioNames = self.readNames(r)
                case _: logInfo(f'Unknown block {block:X2}')

    def load8(self, game, r: BinaryReader, detect: dict) -> None:
        features = detect['features']
        while r.tell() < r.length:
            block = r.readUInt32()
            r.readUInt32E()
            match block:
                case 0x52484344 | 0x46524944: self.charsetResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x4A424F44: self.readObjects(r, ObjectFlags.CIL5)
                case 0x4D414E52: self.roomNames = self.readRoomNames(r)
                case 0x4F4F5244 | 0x52524944: self.roomResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x52435344 | 0x53524944: self.scriptResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x43535244: self.roomScriptResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x534F4344 | 0x43524944: self.costumeResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x5358414D: self.readMaxSizes(r, game, features, 8)
                case 0x554F5344 | 0x4E524944: self.soundResources = self.readResources(r, ResourceFlags.CSL4)
                case 0x59524141: self.arrayDefinitions = self.readIndexFile(r)
                case 0x4D414E41: self.audioNames = self.readNames(r)
                case _: logInfo(f'Unknown block {block:X2}')

    #endregion

class ResourceFile:
    pass

class Binary_Scumm(ArcBinaryT):
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        game = source.game
        detect = _detectScumm(game, r)
        if detect is None: raise Exception('No Detect')
        index = ResourceIndex(r, game, detect)

        files = []
        source.files = files

        if index.roomResources is not None: files.extend(FileSource(path = f'rooms/room{i:02}.dat', fileSize = s[0], offset = s[1]) for i, s in enumerate(index.roomResources))
        if index.scriptResources is not None: files.extend(FileSource(path = f'scripts/script{i:03}.dat', fileSize = s[0], offset = s[1]) for i, s in enumerate(index.scriptResources))
        if index.soundResources is not None: files.extend(FileSource(path = f'sounds/sound{i:03}.dat', fileSize = s[0], offset = s[1]) for i, s in enumerate(index.soundResources))
        if index.costumeResources is not None: files.extend(FileSource(path = f'costumes/costume{i:02}.dat', fileSize = s[0], offset = s[1]) for i, s in enumerate(index.costumeResources))
        if index.charsetResources is not None: files.extend(FileSource(path = f'charsets/charset{i:03}.dat', fileSize = s[0], offset = s[1]) for i, s in enumerate(index.charsetResources))
        if index.roomScriptResources is not None: files.extend(FileSource(path = f'scripts/roomScript{i:02}.dat', fileSize = s[0], offset = s[1]) for i, s in enumerate(index.roomScriptResources))

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None):
        raise NotImplementedError()

#endregion
