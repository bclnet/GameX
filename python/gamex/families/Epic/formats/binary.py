from __future__ import annotations
from io import BytesIO
from openx.core import BinaryReader
from gamex import ArcBinaryT, FileSource
from gamex.families.Epic.formats.core.uPackage import UPackage
from gamex.families.Epic.formats.core.uPackage_r import decrypt

#region Binary_Pck

# Binary_Pck
class Binary_Pck(ArcBinaryT):
    def read(self, source, r: BinaryReader, tag: object = None) -> None:
        if r is None:
            source.files = []
            raise Exception("UPackage isn't ported")
        header = UPackage(r, source.binPath, source.game)
        source.files = [FileSource(
            path=item.objectName, offset=item.serialOffset, fileSize=item.serialSize,
            packedSize=item.packedSize, compressed=item.compressed, flags=item.flags, tag=item.method,
        ) for item in header.exports]

    def readData(self, source, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        if isinstance(file.tag, BinaryReader):
            file.tag.seek(file.offset)
            return BytesIO(file.tag.readBytes(file.fileSize))
        r.seek(file.offset)
        data = bytes(r.readBytes(file.packedSize))
        if file.flags & 1: data = decrypt(source.game, data)
        method = file.tag if isinstance(file.tag, str) and file.tag else None
        if method is None:
            if file.compressed: raise NotImplementedError()
            return BytesIO(data)
        if method == 'Zlib':
            import zlib
            return BytesIO(zlib.decompress(data))
        raise NotImplementedError(method)

    def writeData(self, source, w, file: FileSource, data, option: object = None) -> None:
        raise NotImplementedError()

#endregion
