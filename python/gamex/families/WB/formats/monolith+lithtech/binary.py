from __future__ import annotations
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

#region Binary_Lith

# Binary_Lith
class Binary_Lith(ArcBinaryT):
    #region X_Headers

    CRLF = 0x0d0a

    class X_FileMainHeader:
        _struct = ('<H60sH60sHB10IB', 168)
        def __init__(self, t):
            (self.crLf1,
            self.fileType,
            self.crLf2,
            self.userTitle,
            self.crLf3,
            self.eof1,
            self.fileFormatVersion,
            self.rootDirPos,
            self.rootDirSize,
            self.rootDirTime,
            self.nextWritePos,
            self.time,
            self.largestKeyAry,
            self.largestDirNameSize,
            self.largestRezNameSize,
            self.largestCommentSize,
            self.isSorted) = t

    class FileDirEntryType:
        ResourceEntry = 0
        DirectoryEntry = 1

    class X_FileDirEntryDirHeader:
        _struct = ('<3I', 12)
        def __init__(self, t):
            (self.pos,
            self.size,
            self.time) = t

    class X_FileDirEntryRezHeader:
        _struct = ('<6I', 24)
        def __init__(self, t):
            (self.pos,
            self.size,
            self.time,
            self.id,
            self.type,
            self.numKeys) = t

    class X_FileDirEntryHeader:
        def __init__(self):
            self.type = 0
            self.rez = None
            self.dir = None

    #endregion

    #region Headers

    MAGIC = 0x5241544c

    class Header:
        SizeOf = 0x30
        _struct = ('<IB3siii28s', 0x30)
        def __init__(self, t):
            (self.magic,
            self.version,
            self.unknown1,
            self.stringsLength,
            self.directoryCount,
            self.fileCount,
            self.unknown2) = t

    class HeaderFile:
        _struct = ('<iIii16s', 32)
        def __init__(self, t):
            (self.stringAt,
            self.position,
            self.unknown1,
            self.fileSize,
            self.unknown2) = t

    class HeaderDirectory:
        _struct = ('<4i', 16)
        def __init__(self, t):
            (self.stringAt,
            self.nextChild,
            self.nextBrother,
            self.count) = t

    class ArchBase:
        def __init__(self):
            self.parent = None
            self.path = None

    class ArchFile(ArchBase):
        def __init__(self):
            super().__init__()
            self.fileSize = 0
            self.position = 0

    class ArchDirectory(ArchBase):
        def __init__(self):
            super().__init__()
            self.files = None
            self.count = 0

    #endregion

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        # read file
        header = r.readS(self.Header)
        if header.magic != self.MAGIC: raise Exception('BAD MAGIC')
        if header.version != 3: raise Exception('BAD VERSION')
        source.version = header.version
        files = [None] * header.fileCount
        directories = [None] * header.directoryCount
        strings = r.readBytes(header.stringsLength)
        # files
        headerFiles = r.readSArray(self.HeaderFile, header.fileCount)
        for i in range(len(headerFiles)):
            headerFile = headerFiles[i]
            files[i] = file = self.ArchFile()
            file.path = self.cString(strings, headerFile.stringAt)
            file.fileSize = headerFile.fileSize
            file.position = headerFile.position

        # directories
        headerDirectories = r.readSArray(self.HeaderDirectory, header.directoryCount)
        for i in range(len(headerDirectories)):
            headerDirectory = headerDirectories[i]
            directories[i] = directory = self.ArchDirectory()
            directory.files = []
            directory.path = self.cString(strings, headerDirectory.stringAt).replace('\\', '/')
            directory.count = headerDirectory.count

        # build tree
        fileIndex = 0; directoryIdx = 0
        while directoryIdx < len(directories):
            directory = directories[directoryIdx]
            directory.files.clear()
            countIdx = 0
            while True:
                if countIdx >= directory.count:
                    if directory.parent is not None: directory.parent.files.append(directory)
                    directoryIdx += 1
                    break
                file = files[fileIndex]; fileIndex += 1
                file.parent = directory
                directory.files.append(file)
                countIdx += 1

        source.files = [FileSource(
            path = f'{a.path}/{b.path}',
            fileSize = b.fileSize,
            offset = b.position) for a in directories for b in a.files]

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)
        fileData = BytesIO(bytes(r.readBytes(int(file.fileSize))))
        return fileData

    @staticmethod
    def cString(strings, at: int) -> str:
        raw = bytes(strings)
        end = raw.find(0, at)
        if end < 0: end = len(raw)
        return raw[at:end].decode('utf-8', 'replace')

#endregion
