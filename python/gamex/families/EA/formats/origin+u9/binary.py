from __future__ import annotations
import os
from io import BytesIO
from openx.core import BinaryReader, _pathExtension
from openx.gfx import TextureAsBytes, ITexture, TextureFormat, TexturePixel
from gamex import ArcBinaryT, BinaryArchive, FileSource, MetaInfo, MetaContent, IHaveMetaInfo
from gamex.families.Uncore.formats.binary import Binary_Pal
from gamex.families.Uncore.formats.compression import decompressLz4
from gamex.families.EA.games.U9.database import Database

# typedefs
class Archive: pass
class MetaManager: pass
class TextureFlags: pass

#region Binary_Music

# Binary_Music
class Binary_Music(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Music(r)

    #region Records

    #endregion

    # file: sound/music.flx:file0000.sfm
    def __init__(self, r: BinaryReader):
        pass

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = 'Music File')),
        MetaInfo('Music', items = [
            # MetaInfo(f'Records: {len(self.records)}'),
            ])
        ]

#endregion

#region Binary_Sfx

# Binary_Sfx
class Binary_Sfx(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Sfx(r)

    #region Records

    #endregion

    # file: sound/sfx.flx:file0000.sfx
    def __init__(self, r: BinaryReader):
        pass

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = 'Sfx File')),
        MetaInfo('Sfx', items = [
            # MetaInfo(f'Records: {len(self.records)}'),
            ])
        ]

#endregion

#region Binary_Speech

# Binary_Speech
class Binary_Speech(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Speech(r)

    #region Records

    #endregion

    # file: sound/Speech.flx:file0000.spk
    def __init__(self, r: BinaryReader):
        pass

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = 'Speech File')),
        MetaInfo('Speech', items = [
            # MetaInfo(f'Records: {len(self.records)}'),
            ])
        ]

#endregion

#region Binary_AnimU9

# Binary_AnimU9
class Binary_AnimU9(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_AnimU9(r)

    #region Records

    class AnimHeader:
        _struct = ('<IQIQ', 24)
        def __init__(self, t):
            (self.index,            # Same as the record index.
            self.unknown1,
            self.frameCount,        # The maximum number of frames.
            self.unknown2) = t

    class AnimPart:
        def __init__(self, id: int = 0, name: str = None, frames: list = None):
            self.id = id
            self.name = name
            self.frames = frames
        def __repr__(self): return f'{self.id:03}: {self.name}'

    class AnimFrame:
        # C# Struct is "<5HI", and MarshalS reads sizeof(AnimFrame) = 44 with Pack = 1.
        _struct = ('<I10f', 44)
        def __init__(self, t):
            (self.ms,               # The number of milliseconds from the start of the animation to display this frame for this part.
            self.rotationW,         # Rotation quaternion
            self.rotationX,         # Rotation quaternion
            self.rotationY,         # Rotation quaternion
            self.rotationZ,         # Rotation quaternion
            px, py, pz,
            sx, sy, sz) = t
            self.position = (px, py, pz)    # The relative transform for positioning the part.
            self.scale = (sx, sy, sz)       # The scaling factor.

    #endregion

    # file: static/anim.flx:file00ac.anim
    def __init__(self, r: BinaryReader):
        header = r.readS(self.AnimHeader)
        self.filename = r.readL32AString()
        self.elements = r.readL32PArray(None, 'I')
        def readPart(s):
            return self.AnimPart(
                id = s.readUInt32(),
                name = s.readL32AString(),
                frames = s.readL32SArray(self.AnimFrame),
            )
        self.parts = r.readFArray(readPart, r.readInt32())
        self.suffixs = r.readL32PArray(None, '3I')

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = f'Anim: {self.filename}')),
        MetaInfo('Anim', items = [
            MetaInfo(f'Elements: {len(self.elements)}'),
            MetaInfo(f'Parts: {len(self.parts)}'),
            MetaInfo(f'Suffixs: {len(self.suffixs)}'),
            ])
        ]

#endregion

#region Binary_Bitmap

# Binary_Bitmap
class Binary_Bitmap(IHaveMetaInfo, ITexture):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Bitmap(r, s)

    #region Headers

    class Record:
        def __init__(self, width: int, height: int, pixels: bytes):
            self.width = width
            self.height = height
            self.pixels = pixels

    class BmpHeader:
        # C# Struct is "<5HI", and MarshalS reads sizeof(BmpHeader) = 18 with Pack = 1.
        _struct = ('<5H2I', 18)
        def __init__(self, t):
            (self.width,            # Maximum width in pixels of all frames.
            self.format,            # Possibly format-related.
            self.height,            # Maximum height in pixels of all frames.
            self.compression,       # 0 = uncompressed, 1 = 8-bit compression of some sort.
            self.frameCount,        # Number of frames.
            self.reserved) = t

    class BmpFrameOffset:
        _struct = ('<2I', 8)
        def __init__(self, t):
            (self.offset,           # Offset of the frame from the beginning of the file.
            self.size) = t          # Length of the frame in bytes.

    class BmpFrame:
        _struct = ('<2H4I', 20)
        def __init__(self, t):
            (self.unknown1,         # Unknown
            self.unknown2,          # Unknown, usually 0x6000.
            self.width,             # Width in pixels of the frame.
            self.height,            # Height in pixels of the frame.
            self.unknown3,          # Unknown, almost always 0.
            self.unknown4) = t      # Unknown, almost always 0.

    #endregion

    # file: static/bitmap16.flx:file0001.bmp
    def __init__(self, r: BinaryReader, s: Archive):
        self.index = 0
        self.bytesPerPixel = 1
        match chr(s.tag) if isinstance(s.tag, int) else s.tag:
            case '6': self.bytesPerPixel = 2
            case 'c': self.bytesPerPixel = 2

        # get palette
        palette = None
        if self.bytesPerPixel == 1: palette = Database.palette.records if Database.palette else None
        if self.bytesPerPixel == 1 and palette is None: raise NotImplementedError()

        # read header
        header = r.readS(self.BmpHeader)
        compression = header.compression

        # read records
        def readRecord(frameOff):
            r.seek(frameOff.offset)
            frame = r.readS(self.BmpFrame)
            width = frame.width; height = frame.height
            offsets = r.readPArray(None, 'I', height) # Offset to the data for each row relative to the start of the resource.
            if offsets[0] == 0xcdcdcdcd: # unknownFrame
                return self.Record(width, height, None)
            r.seek(frameOff.offset + offsets[0])
            length = width * height * self.bytesPerPixel
            data = decompressLz4(r, frameOff.size, length) if compression == 1 else r.readBytes(length)
            # if length != len(data): raise Exception('Length')
            return self.Record(width, height, b''.join(bytes(palette[x]) for x in data) if self.bytesPerPixel == 1 else data)
        self.records = [readRecord(s) for s in r.readSArray(self.BmpFrameOffset, header.frameCount)]

    @property
    def current(self): return self.records[self.index]

    #region ITexture
    format = [
        (TextureFormat.RGBA32, TexturePixel.Int | TexturePixel.Reversed),
        (TextureFormat.RGB565, TexturePixel.Unknown)]
    @property
    def width(self) -> int: return self.current.width
    @property
    def height(self) -> int: return self.current.height
    depth: int = 0
    mipMaps: int = 1
    texFlags: TextureFlags = 0
    def create(self, platform: str, func: callable): return func(TextureAsBytes(self.current.pixels if self.current else None, self.format[0 if self.bytesPerPixel == 1 else 1], None))

    #endregion

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Texture', name = os.path.basename(file.path), value = self)),
        MetaInfo('Bitmap', items = [
            MetaInfo(f'BytesPerPixel: {self.bytesPerPixel}'),
            MetaInfo(f'Index: {self.index}'),
            MetaInfo(f'Width: {self.current.width}'),
            MetaInfo(f'Height: {self.current.height}'),
            ])
        ]

#endregion

#region Binary_Book

# Binary_Book
class Binary_Book(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Book(r)

    #region Records

    #endregion

    # file: static/BOOKS-EN.FLX:file0000.book
    def __init__(self, r: BinaryReader):
        self.title = r.readL32AString()
        self.body = r.readL32AString()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self.body)),
        MetaInfo('Book', items = [
            MetaInfo(f'Title: {self.title}'),
            ])
        ]

#endregion

#region Binary_Text

# Binary_Text
class Binary_Text(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Text(r, f.fileSize)

    #region Records

    #endregion

    # file: static/misctext.flx:file0000.str
    # file: static/text.flx:file0000.str
    def __init__(self, r: BinaryReader, length: int):
        self.text = bytes(r.readBytes(length)).decode('utf-16-le')

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self.text)),
        MetaInfo('Text', items = [
            ])
        ]

#endregion

#region Binary_Mesh

# Binary_Mesh
class Binary_Mesh(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Mesh(r)

    #region Records

    #endregion

    # file: static/sappear.flx:file0000.mesh
    def __init__(self, r: BinaryReader):
        pass

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = 'Mesh File')),
        MetaInfo('Mesh', items = [
            # MetaInfo(f'Records: {len(self.records)}'),
            ])
        ]

#endregion

#region Binary_Texture

# Binary_Texture
class Binary_Texture(IHaveMetaInfo, ITexture):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Texture(r, s)

    #region Records

    #endregion

    # file: static/Texture8.9:file043f.tex
    # file: static/texture16.9:file043f.tex
    def __init__(self, r: BinaryReader, s: Archive):
        self.bytesPerPixel = 1
        match chr(s.tag) if isinstance(s.tag, int) else s.tag:
            case '6': self.bytesPerPixel = 2

        # get palette
        palette = None
        if self.bytesPerPixel == 1: palette = Database.palette.records if Database.palette else None
        if self.bytesPerPixel == 1 and palette is None: raise NotImplementedError()

        # read header
        width = self.width = r.readInt32()
        height = self.height = r.readInt32()
        r.skip(8)

        # read record
        data = r.readBytes(width * height * self.bytesPerPixel)
        self.pixels = b''.join(bytes(palette[x]) for x in data) if self.bytesPerPixel == 1 else data

    #region ITexture
    formats = [
        (TextureFormat.RGBA32, TexturePixel.Int | TexturePixel.Reversed),
        (TextureFormat.RGB565, TexturePixel.Unknown)]
    width: int = 0
    height: int = 0
    depth: int = 0
    mipMaps: int = 1
    texFlags: TextureFlags = 0
    def create(self, platform: str, func: callable): return func(TextureAsBytes(self.pixels, self.formats[0 if self.bytesPerPixel == 1 else 1], None))
    #endregion

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Texture', name = os.path.basename(file.path), value = self)),
        MetaInfo('Texture', items = [
            MetaInfo(f'BytesPerPixel: {self.bytesPerPixel}'),
            MetaInfo(f'Width: {self.width}'),
            MetaInfo(f'Height: {self.height}'),
            ])
        ]

#endregion

#region Binary_Typename

# Binary_Typename
class Binary_Typename(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Typename(r)

    #region Records

    #endregion

    # file: static/TYPENAME.FLX:file0001.type
    def __init__(self, r: BinaryReader):
        self.scriptId = r.readUInt32()      # Either 0, -1, or rarely a value above 255. Possibly script-related.
        self.iconId = r.readUInt16()        # Inventory Icon ID for an image in "static/bitmaps16.flx" or "static/bitmaps8.flx".
        self.toolTip = bytes(r.readToValue()).decode('utf-16-le', 'replace')  # Tooltip for the type. Null-terminated text.

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self.toolTip)),
        MetaInfo('Typename', items = [
            MetaInfo(f'ScriptId: {self.scriptId}'),
            MetaInfo(f'IconId: {self.iconId}'),
            ])
        ]

#endregion

#region Binary_U9

# Binary_U9
class Binary_U9(ArcBinaryT):
    #region Factories

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> (object, callable):
        match source.path.lower():
            # case 'abc': return (0, Binary_Palette.factory)
            case _:
                match _pathExtension(source.path).lower():
                    case '.pal': return (0, Binary_Pal.factory_4)
                    case '.sfm': return (0, Binary_Music.factory)
                    case '.sfx': return (0, Binary_Sfx.factory)
                    case '.spk': return (0, Binary_Speech.factory)
                    case '.anim': return (0, Binary_AnimU9.factory)
                    case '.bmp': return (0, Binary_Bitmap.factory)
                    case '.book': return (0, Binary_Book.factory)
                    case '.str': return (0, Binary_Text.factory)
                    case '.mesh': return (0, Binary_Mesh.factory)
                    case '.tex': return (0, Binary_Texture.factory)
                    case '.type': return (0, Binary_Typename.factory)
                    case _: return (0, None)

    #endregion

    #region Headers
    # https://wiki.ultimacodex.com/wiki/Ultima_IX_Internal_Formats#FLX_Format

    class FlxRecord:
        _struct = ('<2I', 8)
        def __init__(self, t):
            (self.offset,           # Offset of the record from the start of the file, or 0 if there is no record in this entry.
            self.fileSize) = t      # Length of the record in bytes.

    #endregion

    nameToExts = [
        ('music', '.sfm'),
        ('sfx', '.sfx'),
        ('speech', '.spk'),
        ('anim', '.anim'),
        ('bitmap', '.bmp'),
        ('book', '.book'),
        ('texture', '.tex'),
        ('text', '.str'),
        ('sappear', '.mesh'),
        ('typename', '.type'),
    ]

    # read
    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        fileName = os.path.basename(source.binPath).lower()
        nameToExt = next((x for x in self.nameToExts if x[0] in fileName), (None, None))
        ext = nameToExt[1] or '.dat'

        source.tag = os.path.splitext(fileName)[0][-1]

        # read header
        r.seek(0x50)
        numFiles = r.readInt32()
        r.seek(0x80)

        # read files
        i = 0
        files = []
        for s in r.readSArray(self.FlxRecord, numFiles):
            file = FileSource(
                path = f'file{i:04x}{ext}',
                fileSize = s.fileSize,
                offset = s.offset,
            )
            i += 1
            if file.offset != 0: files.append(file)
        source.files = files

    # readData
    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None) -> BytesIO:
        r.seek(file.offset)
        return BytesIO(r.readBytes(file.fileSize))

#endregion
