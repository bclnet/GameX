from __future__ import annotations
from io import BytesIO
from openx.core import unsafe, BinaryReader
from gamex import ArcBinaryT, BinaryArchive, FileSource

#region Binary_Cpk

# Binary_Cpk
class Binary_Cpk(ArcBinaryT):
    #region Headers

    CPK_MAGIC = 0x01439855

    class CPK_Header:
        _struct = ('<I512s', 516)
        def __init__(self, t):
            (self.numFiles,             # Number of files
            self.root) = t              # Root name

    class CPK_HeaderFile:
        _struct = ('<IQ512s', 524)
        def __init__(self, t):
            (self.fileSize,             # File size
            self.offset,                # File position
            self.fileName) = t          # File name

    #endregion

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        magic = source.magic = r.readUInt32()
        if magic != self.CPK_MAGIC: raise Exception('BAD MAGIC')
        header = r.readS(self.CPK_Header)
        headerFiles = r.readSArray(self.CPK_HeaderFile, header.numFiles)
        files = source.files = [None] * header.numFiles
        unsafe.fixedAString(header.root, 512)
        for i in range(len(files)):
            headerFile = headerFiles[i]
            files[i] = FileSource(
                path = unsafe.fixedAString(headerFile.fileName, 512).replace('\\', '/'),
                fileSize = headerFile.fileSize,
                offset = headerFile.offset,
            )

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)
        return BytesIO(r.readBytes(file.fileSize))

#endregion
