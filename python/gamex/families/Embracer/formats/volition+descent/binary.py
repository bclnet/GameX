from __future__ import annotations
import os
from enum import IntEnum
from io import BytesIO
from openx.core import BinaryReader, unsafe
from openx.core.poly.log import info as logInfo
from gamex import ArcBinaryT, Archive, BinaryArchive, FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager

# C# Binary_Descent. ReadS uses sizeof of the Pack=1 structs, not the Struct format strings.
# PIG_Bitmap is 17 bytes (path 8), PIG_Bitmap2 is 18, PIG_Sound is 20.
# The last bitmap keeps the previous size delta. HOG2 stores FixedAString(path, 13).

#region Binary_Descent

class Binary_Descent(ArcBinaryT):
    #region Headers

    class PIG_Bitmap:
        _struct = ('<8s5Bi', 17)
        def __init__(self, t):
            (self.path, self.frame, self.width, self.height, self.flags, self.avgColor, self.offset) = t

    class PIG_Bitmap2:
        _struct = ('<8s6Bi', 18)
        def __init__(self, t):
            (self.path, self.frame, self.width, self.height, self.whExtra, self.flags, self.avgColor, self.offset) = t

    class PIG_Sound:
        _struct = ('<8s3i', 20)
        def __init__(self, t):
            (self.path, self.length, self.dataLength, self.offset) = t

    class DHF_Record:
        _struct = ('<13si', 17)
        def __init__(self, t):
            (self.path, self.fileSize) = t

    class HOG2_Header:
        _struct = ('<2i56s', 64)
        def __init__(self, t):
            (self.numFiles, self.offset, self.padding) = t

    class HOG2_Record:
        _struct = ('<36s3i', 48)
        def __init__(self, t):
            (self.path, self.unknown, self.fileSize, self.timestamp) = t

    #endregion

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        MAGIC_PPIG = 0x47495050
        MAGIC_DHF = 0x00464844
        MAGIC_HOG2 = 0x00474f48

        magic = r.readUInt32()
        if (magic & 0x00ffffff) == MAGIC_DHF: magic = MAGIC_DHF; r.skip(-1)

        source.files = files = []
        match magic:
            case 0x47495050:
                self.loadPig(r, files, True, magic, source.game.id)
                return
            case 0x00464844:
                while r.tell() < r.length:
                    record = r.readS(self.DHF_Record)
                    files.append(FileSource(
                        path = unsafe.fixedAString(record.path, 13),
                        offset = r.tell(),
                        fileSize = record.fileSize,
                    ))
                    r.skip(record.fileSize)
                return
            case 0x00474f48:
                header = r.readS(self.HOG2_Header)
                offset = header.offset
                for i in range(header.numFiles):
                    record = r.readS(self.HOG2_Record)
                    files.append(FileSource(
                        path = unsafe.fixedAString(record.path[:13], 13),
                        offset = offset,
                        fileSize = record.fileSize,
                    ))
                    offset += record.fileSize
                return
            case _:
                self.loadPig(r, files, False, magic, source.game.id)
                return
        raise Exception('BAD MAGIC')

    def loadPig(self, r: BinaryReader, files: list, d2: bool, magic: int, gameId: str) -> None:
        if d2: r.skip(4)
        elif magic >= 65536: r.seek(magic)
        else: r.seek(0)
        numBitmaps = r.readInt32()
        numSounds = 0 if d2 else r.readInt32()
        bitmapHdrSize = 18 if d2 else 17
        dataOffset = r.tell() + numBitmaps * bitmapHdrSize + numSounds * 20

        n = l = None
        fileSize = 0
        if d2:
            for s in r.readSArray(self.PIG_Bitmap2, numBitmaps):
                n = FileSource(
                    path = f"bmps/{unsafe.fixedAString(s.path, 8)}{('.' + str(s.frame & 63)) if (s.frame & 64) != 0 else ''}.bmp",
                    offset = s.offset + dataOffset,
                    tag = (s.flags, s.width + ((s.whExtra & 0x0f) << 8), s.height + ((s.whExtra & 0xf0) << 4)),
                )
                files.append(n)
                if l is not None: fileSize = n.offset - l.offset; l.fileSize = fileSize
                l = n
        else:
            for s in r.readSArray(self.PIG_Bitmap, numBitmaps):
                n = FileSource(
                    path = f"bmps/{unsafe.fixedAString(s.path, 8)}{('.' + str(s.frame & 63)) if (s.frame & 64) != 0 else ''}.bmp",
                    offset = s.offset + dataOffset,
                    tag = (s.flags, s.width, s.height),
                )
                files.append(n)
                if l is not None: fileSize = n.offset - l.offset; l.fileSize = fileSize
                l = n
        l.fileSize = fileSize
        if numSounds > 0:
            files.extend(FileSource(
                path = f"snds/{unsafe.fixedAString(s.path, 8)}.wav",
                offset = s.offset + dataOffset,
                fileSize = s.dataLength,
                tag = s,
            ) for s in r.readSArray(self.PIG_Sound, numSounds))

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)
        data = r.readBytes(file.fileSize)
        if file.tag is not None:
            if isinstance(file.tag, self.PIG_Sound):
                t = file.tag
                length = t.length
                s = BytesIO()
                s.write((0x46464952).to_bytes(4, 'little'))
                s.write((24 + 8 + length).to_bytes(4, 'little', signed=True))
                s.write((0x45564157).to_bytes(4, 'little'))
                s.write((0x20746d66).to_bytes(4, 'little'))
                s.write((16).to_bytes(4, 'little', signed=True))
                s.write((1).to_bytes(2, 'little'))
                s.write((1).to_bytes(2, 'little'))
                s.write((11025).to_bytes(4, 'little'))
                s.write((11025).to_bytes(4, 'little'))
                s.write((1).to_bytes(2, 'little'))
                s.write((8).to_bytes(2, 'little'))
                s.write((0x61746164).to_bytes(4, 'little'))
                s.write((length).to_bytes(4, 'little', signed=True))
                s.write(data)
                s.seek(0)
                return s
        return BytesIO(data)

#endregion

#region Binary_Mvl

# https://falloutmods.fandom.com/wiki/MVE_File_Format#Header
# https://wiki.multimedia.cx/index.php/Interplay_MVE

class Binary_Mvl(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Mvl(r)

    class Chunk(IntEnum):
        INIT_AUDIO = 0x0000
        AUDIO_ONLY = 0x0001
        INIT_VIDEO = 0x0002
        VIDEO = 0x0003
        SHUTDOWN = 0x0004
        END = 0x0005

    class Opcode(IntEnum):
        END_OF_STREAM = 0x00
        END_OF_CHUNK = 0x01
        CREATE_TIMER = 0x02
        INIT_AUDIO_BUFFERS = 0x03
        START_STOP_AUDIO = 0x04
        INIT_VIDEO_BUFFERS = 0x05
        UNKNOWN_06 = 0x06
        SEND_BUFFER = 0x07
        AUDIO_FRAME = 0x08
        SILENCE_FRAME = 0x09
        INIT_VIDEO_MODE = 0x0A
        CREATE_GRADIENT = 0x0B
        SET_PALETTE = 0x0C
        SET_PALETTE_COMPRESSED = 0x0D
        UNKNOWN_0E = 0x0E
        SET_DECODING_MAP = 0x0F
        UNKNOWN_10 = 0x10
        VIDEO_DATA = 0x11
        UNKNOWN_12 = 0x12
        UNKNOWN_13 = 0x13
        UNKNOWN_14 = 0x14
        UNKNOWN_15 = 0x15

    def __init__(self, r: BinaryReader):
        MAGIC = 0x4c564d44
        SIGNATURE = 'Interplay MVE File\x1A\x00'

        magic = r.readUInt32()
        if magic != MAGIC: raise Exception('BAD MAGIC')
        count = r.readUInt32()
        r.seek(8 + (17 * count))   # past sig+metadata.

        # check the header
        if r.readFAString(20) != SIGNATURE: raise Exception('BAD MAGIC')

        # skip the next 6 bytes
        r.skip(6)

        chunkSize = 0
        chunkType = 0
        opcodeType = 0
        opcodeVersion = 0
        opcodeSize = 0

        # iterate through the chunks in the file
        while chunkType != self.Chunk.END:
            chunkSize = r.readUInt16()
            chunkType = r.readUInt16()
            logInfo(f'\nchunk type {chunkType}, {chunkSize} bytes: ')
            match chunkType:
                case self.Chunk.INIT_AUDIO: logInfo('initialize audio')
                case self.Chunk.AUDIO_ONLY: logInfo('audio only')
                case self.Chunk.INIT_VIDEO: logInfo('initialize video')
                case self.Chunk.VIDEO: logInfo('video (and audio)')
                case self.Chunk.SHUTDOWN: logInfo('shutdown')
                case self.Chunk.END: logInfo('end')
                case _: logInfo(' *** unknown chunk type')
            logInfo('------------------------------------------------------\n')
            # iterate through individual opcodes
            while chunkSize > 0:
                opcodeSize = r.readUInt16()
                opcodeType = r.readByte()
                opcodeVersion = r.readByte()
                chunkSize -= 4 - opcodeSize
                logInfo(f'  opcode type {opcodeType}, version {opcodeVersion}, {opcodeSize} bytes: ')
                match opcodeType:
                    case self.Opcode.END_OF_STREAM: logInfo('end of stream')
                    case self.Opcode.END_OF_CHUNK: logInfo('end of chunk')
                    case self.Opcode.CREATE_TIMER: logInfo('create timer')
                    case self.Opcode.INIT_AUDIO_BUFFERS: logInfo('initialize audio buffers')
                    case self.Opcode.START_STOP_AUDIO: logInfo('start/stop audio\n')
                    case self.Opcode.INIT_VIDEO_BUFFERS: logInfo('initialize video buffers\n')
                    case self.Opcode.UNKNOWN_06 | self.Opcode.UNKNOWN_0E | self.Opcode.UNKNOWN_10 | self.Opcode.UNKNOWN_12 | self.Opcode.UNKNOWN_13 | self.Opcode.UNKNOWN_14 | self.Opcode.UNKNOWN_15:
                        logInfo(f'unknown (but documented) opcode {opcodeType}')
                    case self.Opcode.SEND_BUFFER: logInfo('send buffer')
                    case self.Opcode.AUDIO_FRAME: logInfo('audio frame')
                    case self.Opcode.SILENCE_FRAME: logInfo('silence frame')
                    case self.Opcode.INIT_VIDEO_MODE: logInfo('initialize video mode')
                    case self.Opcode.CREATE_GRADIENT: logInfo('create gradient')
                    case self.Opcode.SET_PALETTE: logInfo('set palette')
                    case self.Opcode.SET_PALETTE_COMPRESSED: logInfo('set palette compressed')
                    case self.Opcode.SET_DECODING_MAP: logInfo('set decoding map')
                    case self.Opcode.VIDEO_DATA: logInfo('set video data')
                    case _: logInfo(' *** unknown opcode type')
                # skip over the meat of the opcode
                r.skip(opcodeSize)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='Text', name=os.path.basename(file.path), value=self)),
        MetaInfo('Binary_Mvl', items=[
            #MetaInfo(f'abc: {abc}'),
        ])
    ]

#endregion
