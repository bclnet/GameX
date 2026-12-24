from __future__ import annotations
import struct
from enum import IntEnum
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

#region Binary_AC

# PakType
class PakType(IntEnum):
    Portal = 1 # client_portal.dat and client_highres.dat both have this value
    Cell = 2 # client_cell_1.dat
    # This is not explicity defined in the client, but we may want to use these
    Language = 3 # client_local_English.dat

# Binary_AC
class Binary_AC(ArcBinaryT):
    #region Headers

    DAT_HEADER_OFFSET = 0x140

    class Header:
        _struct = ('<15I16sI', 80)
        def __init__(self, t):
            (self.fileType,
            self.blockSize,
            self.fileSize,
            self.dataSet,
            self.dataSubset,
            self.freeHead,
            self.freeTail,
            self.freeCount,
            self.bTree,
            self.newLRU,
            self.oldLRU,
            self.useLRU, # UseLRU != 0
            self.masterMapId,
            self.enginePackVersion,
            self.gamePackVersion,
            self.versionMajor,
            self.versionMinor) = t

    class File:
        SizeOf = 4 * 6
        def __init__(self, t):
            (self.bitFlags, # not-used
            self.objectId,
            self.fileOffset,
            self.fileSize,
            self.date, # not-used
            self.iteration) = t # not-used

    class DirectoryHeader:
        SizeOf = (4 * 0x3E) + 4 + (24 * 0x3D)
        def __init__(self, buf: bytes):
            self.branches = list(struct.unpack_from('<62I', buf, 0))
            self.entryCount = struct.unpack_from('<I', buf, 4 * 0x3E)[0]
            entries = []
            off = 4 * 0x3E + 4
            for _ in range(0x3D):
                entries.append(Binary_AC.File(struct.unpack_from('<6I', buf, off)))
                off += Binary_AC.File.SizeOf
            self.entries = entries

    class Directory:
        def __init__(self, r: BinaryReader, offset: int, blockSize: int):
            self.header = Binary_AC.DirectoryHeader(Binary_AC.readT(r, offset, Binary_AC.DirectoryHeader.SizeOf, blockSize))
            self.directories = []
            if self.header.branches[0] != 0:
                for i in range(self.header.entryCount + 1):
                    self.directories.append(Binary_AC.Directory(r, self.header.branches[i], blockSize))

        def addFiles(self, r: BinaryReader, pakType: int, files: list[FileSource], path: str, blockSize: int) -> None:
            from gamex.families.GameX_WB import WBArchive
            # did = 0
            # for d in self.directories: d.addFiles(r, pakType, files, path + '/' + str(did), blockSize); did += 1
            for d in self.directories: d.addFiles(r, pakType, files, path, blockSize)
            for i in range(self.header.entryCount):
                entry = self.header.entries[i]
                file = FileSource(
                    id = int(entry.objectId),
                    offset = entry.fileOffset,
                    fileSize = entry.fileSize,
                    hash = blockSize,
                    tag = entry)
                name, type = WBArchive.getPath(file, r, pakType)
                file.path = f'{path}/{name}' if path else name
                file.tag2 = (pakType, type)
                files.append(file)

    #endregion

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        files = source.files = []
        r.seek(self.DAT_HEADER_OFFSET)
        header = r.readS(self.Header)
        directory = self.Directory(r, header.bTree, int(header.blockSize))
        directory.addFiles(r, header.dataSet, files, '', int(header.blockSize))

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        return BytesIO(self.readBytes(r, file.offset, int(file.fileSize), int(file.hash)))

    @staticmethod
    def readT(r: BinaryReader, offset: int, size: int, blockSize: int) -> bytes:
        return Binary_AC.readBytes(r, offset, size, blockSize)

    @staticmethod
    def readBytes(r: BinaryReader, offset: int, size: int, blockSize: int) -> bytes:
        buffer = bytearray(size)
        r.seek(offset)
        # Dat "file" is broken up into sectors that are not neccessarily congruous. Next address is stored in first four bytes of each sector.
        nextAddress = r.readUInt32()
        bufferOffset = 0

        while size > 0:
            if size >= blockSize:
                chunk = r.readBytes(blockSize - 4) # Read in our sector into the buffer[]
                read = len(chunk)
                buffer[bufferOffset:bufferOffset + read] = chunk
                bufferOffset += read # Adjust this so we know where in our buffer[] the next sector gets appended to
                size -= read # Decrease this by the amount of data we just read into buffer[] so we know how much more to go
                r.seek(nextAddress) # Move the file pointer to the start of the next sector we read above.
                nextAddress = r.readUInt32() # Get the start location of the next sector.
            else:
                chunk = r.readBytes(size)
                buffer[bufferOffset:bufferOffset + len(chunk)] = chunk
                return bytes(buffer)
        return bytes(buffer)

#endregion
