from __future__ import annotations
import os
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, FileSource

#region Binary_Jedi

def _fixedAString(data, length: int) -> str:
    b = bytes(data[:length]) if not isinstance(data, (bytes, bytearray)) else data[:length]
    return b.decode('ascii', 'replace').rstrip('\x00')

def _readCStringArray(r: BinaryReader, count: int) -> list[str]:
    values = []
    for _ in range(count):
        chars = bytearray()
        c = r.readByte()
        while c != 0:
            chars.append(c)
            c = r.readByte()
        values.append(chars.decode('latin1'))
    return values

class Binary_Jedi(ArcBinaryT):
    #region Headers

    class GOB_Header:
        _struct = ('<2I', 8)
        def __init__(self, t):
            (self.magic, self.entryOffset) = t

    class GOB_Entry:
        _struct = ('<2I13s', 21)
        def __init__(self, t):
            (self.offset, self.fileSize, self.path) = t

    class LFD_Entry:
        _struct = ('<I8sI', 16)
        def __init__(self, t):
            (self.type, self.name, self.size) = t

    class LAB_Header:
        _struct = ('<4I', 16)
        def __init__(self, t):
            (self.magic, self.version, self.fileCount, self.nameTableLength) = t

    class LAB_Entry:
        _struct = ('<4I', 16)
        def __init__(self, t):
            (self.nameOffset, self.offset, self.fileSize, self.fourCC) = t

    #endregion

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        GOB_MAGIC = 0x0a424f47
        LFD_MAGIC = 0x50414d52
        LAB_MAGIC = 0x4e42414c

        match os.path.splitext(source.name)[1].lower():
            case '.gob':
                header = r.readS(self.GOB_Header)
                if header.magic != GOB_MAGIC: raise Exception('BAD MAGIC')

                r.seek(header.entryOffset)
                entries = r.readL32SArray(self.GOB_Entry)
                source.files = [FileSource(
                    path = _fixedAString(s.path, 13),
                    offset = s.offset,
                    fileSize = s.fileSize,
                ) for s in entries]
            case '.lfd':
                header = r.readS(self.LFD_Entry)
                if header.type != LFD_MAGIC: raise Exception('BAD MAGIC')
                elif _fixedAString(header.name, 8) != 'resource': raise Exception('BAD NAME')
                elif header.size % 16 != 0: raise Exception('BAD SIZE')
                entries = r.readSArray(self.LFD_Entry, header.size // 16)
                offset = header.size + 16
                files = []
                for s in entries:
                    offset += s.size + 16
                    files.append(FileSource(
                        path = _fixedAString(s.name, 8),
                        offset = offset - s.size,
                        fileSize = s.size,
                    ))
                source.files = files
            case '.lab':
                header = r.readS(self.LAB_Header)
                if header.magic != LAB_MAGIC: raise Exception('BAD MAGIC')
                elif header.version != 0x10000: raise Exception('BAD VERSION')

                entries = r.readSArray(self.LAB_Entry, header.fileCount)
                paths = _readCStringArray(r, header.fileCount)
                source.files = [FileSource(
                    path = paths[i],
                    offset = s.offset,
                    fileSize = s.fileSize,
                ) for i, s in enumerate(entries)]
            case _: raise Exception()

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)
        return BytesIO(r.readBytes(file.fileSize))

#endregion
