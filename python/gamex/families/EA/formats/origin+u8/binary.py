from __future__ import annotations
import os
from io import BytesIO
from openx.core import BinaryReader, _pathExtension
from gamex import ArcBinaryT, BinaryArchive, FileSource

#region Binary_Shp

# Binary_Shp
class Binary_Shp:
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Shp(r)

    #region Headers

    class Header:
        _struct = ('<3H', 6)
        def __init__(self, t):
            (self.maximumSizeX,     # In u8fonts.flx and u8mouse.shp, contains the maximum width of the shape's frames. In u8shapes.flx, sometimes contains the ShapeIndex.
            self.maximumSizeY,      # In u8fonts.flx and u8mouse.shp, contains the maximum height of the shape's frames.
            self.count) = t         # The number of frames in the shape.

    class ShapeHeader:
        # C# Struct is "<3x6i", and MarshalS reads sizeof(ShapeHeader) = 8.
        _struct = ('<Ii', 8)
        def __init__(self, t):
            (self.offset,           # Offset from the start of the shape to the beginning of the frame in bytes.
            self.frameSize) = t     # The size in bytes of a frame.
        @property
        def frameOffset(self) -> int: return self.offset & 0x0fff

    class Shape:
        _struct = ('<2HI5H', 18)
        def __init__(self, t):
            (self.shapeIndex,       # Always either the zero-based index of the shape in its archive or zero. Seems meaningless either way.
            self.frameIndex,        # Always either the zero-based index of the frame in its shape or zero. Seems meaningless either way.
            self.reserved,
            self.compression,       # Either 0 or 1; this has relevance to the RLE data below.
            self.sizeX,             # Horizontal size of the frame in pixels.
            self.sizeY,             # Vertical size of the frame in pixels.
            self.offsetX,           # Horizontal offset of the hot spot of the frame in pixels.
            self.offsetY) = t       # Vertical offset of the hot spot of the frame in pixels.

    #endregion

    def __init__(self, r: BinaryReader):
        header = r.readS(self.Header)
        shapes = [r.seek(s.frameOffset).readS(self.Shape) for s in r.readSArray(self.ShapeHeader, header.count)]

#endregion

#region Binary_U8

# Binary_U8
class Binary_U8(ArcBinaryT):
    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> (object, callable):
        match source.path.lower():
            case _:
                match _pathExtension(source.path).lower():
                    case _: return (0, None)

    #region Headers
    # https://wiki.ultimacodex.com/wiki/Ultima_VIII_internal_formats

    MAGIC = 0x00001a1a

    class FLX_Header:
        _struct = ('<80s3I', 92)
        def __init__(self, t):
            (self.title,
            self.magic,
            self.count,
            self.version) = t

    class FLX_Record:
        _struct = ('<2I', 8)
        def __init__(self, t):
            (self.offset,
            self.size) = t

    #endregion

    nameToExts = [
        ('damage', '.dmg'),
        ('dtable', '.dtb'),
        ('usecode', '.scr'),
        ('font', '.fnt'),
        ('glob', '.glb'),
        ('gump', '.gmp'),
        ('shape', '.shp'),
        ('sound', '.snd'),
        ('music', '.mus')
    ]

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        fileName = os.path.basename(source.binPath).lower()
        nameToExt = next((x for x in self.nameToExts if x[0] in fileName), (None, None))
        ext = nameToExt[1] or '.dat'

        # read header
        header = r.readS(self.FLX_Header)
        # title = header.title
        r.skip(9 * 4)
        if header.magic != self.MAGIC: raise Exception('BAD MAGIC')

        # read files
        id = 0
        files = []
        for s in r.readSArray(self.FLX_Record, header.count):
            if s.offset > 0 and s.size > 0:
                path = f'file_{id:x}{ext}'
                id += 1
                files.append(FileSource(
                    path = path,
                    id = id,
                    offset = s.offset,
                    fileSize = s.size,
                ))
        source.files = files

    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)
        return BytesIO(r.readBytes(file.fileSize))

#endregion
