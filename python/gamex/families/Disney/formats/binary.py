from __future__ import annotations
import os
from openx.core import BinaryReader, runSync
from openx.core.poly.log import info as logInfo
from openx.gfx import TextureAsBytes, TextureFormat, TexturePixel
from openx.gfx.gfx import GfxSpriteSheet
from gamex.core.meta import FileSource, IHaveMetaInfo, MetaContent, MetaInfo
from gamex.families.Uncore.formats.binary import Binary_Pcx

# Binary_Nwx. cells are (width, height, flip, data). data is column-major indexes.
# SCUMM costumes and XGA do not produce pixel buffers.
class Binary_Nwx(IHaveMetaInfo):
    palettes = {}

    class X_Header:
        _struct = ('<3I2F3I', 28)
        def __init__(self, t):
            (self.magic, self.majorVersion, self.minorVersion, self.scaleX, self.scaleY, self.cellTableOffset, self.frameTableOffset, self.choreographyTableOffset) = t

    class X_CellHeader:
        _struct = ('<3I', 12)
        def __init__(self, t):
            (self.magic, self.count, self.tableSize) = t

    class X_Cell:
        _struct = ('<5I', 20)
        def __init__(self, t):
            (self.id, self.size, self.width, self.height, self.flags) = t

    @staticmethod
    def paletteBuilder(path: str, arc) -> list:
        paths = path.split(':')
        pcx = runSync(arc.getArchive(paths[0]).getAsset(Binary_Pcx, paths[1], throwOnError = False))
        if pcx is None: return None
        pal = pcx.getPalette()
        return [(pal[(i * 3) + 0], pal[(i * 3) + 1], pal[(i * 3) + 2]) for i in range(256)]

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Nwx(r, f, s)

    def __init__(self, cells, palette=None, archive=None):
        self.width = 0
        self.height = 0
        self.depth = 0
        self.mipMaps = 1
        self.texFlags = 0
        self.flip = False
        self.cellData = None
        if archive is not None or hasattr(cells, 'readS'):
            self._read(cells, palette, archive)
            return
        self.cells = list(cells)
        self.palette = palette

    def _read(self, r: BinaryReader, f: FileSource, s: Archive) -> None:
        WAXF_MAGIC = 0x46584157
        CELT_MAGIC = 0x544c4543

        match s.game.id:
            case 'O': palPath = 'outlaws.lab:simms.pcx'
            case 'SW:DF': palPath = 'DARK.GOB:simms.pcx'
            case _: raise Exception(s.game.id)
        if palPath not in Binary_Nwx.palettes: Binary_Nwx.palettes[palPath] = self.paletteBuilder(palPath, s)
        self.palette = Binary_Nwx.palettes[palPath]

        header = r.readS(self.X_Header)
        if header.magic != WAXF_MAGIC: raise Exception('BAD MAGIC')
        elif header.majorVersion != 2: raise Exception('BAD VERSION')
        elif header.minorVersion != 1: raise Exception('BAD VERSION')

        r.seek(header.cellTableOffset)
        cellHeader = r.readS(self.X_CellHeader)
        if cellHeader.magic != CELT_MAGIC: raise Exception('BAD MAGIC')

        self.cells = []
        for i in range(cellHeader.count):
            cell = r.readS(self.X_Cell)
            if cell.size == 1 and cell.width == 0: logInfo(f'Empty Cell: {i}'); r.readByte(); continue

            flip = (cell.flags & 0x00000001) == 0
            if flip: cell.width, cell.height = cell.height, cell.width

            cellOffsetTablePosition = r.tell()
            cellOffsets = r.readPArray(None, '<I', cell.width)
            data = bytearray()
            for offset in cellOffsets:
                r.seek(cellOffsetTablePosition + offset)
                pixels = bytearray()
                pixelCount = 0
                while pixelCount < cell.height:
                    control = r.readByte()
                    if control < 0x02:
                        pixels.append(r.readByte())
                        pixelCount += 1
                    else:
                        length = (control // 2) + 1
                        pixels.extend(r.readBytes(length) if control % 2 == 0 else bytes([r.readByte()]) * length)
                        pixelCount += length
                data.extend(pixels)
            self.cells.append((cell.width, cell.height, flip, bytes(data)))
            r.readByte()
        self.select(0)

    # flip writes top-down; otherwise the same walk is stored backwards. Index 0 is transparent.
    def _rgba(self, width, height, flip, data):
        raw = bytearray(width * height * 4)
        i = 0 if flip else len(raw) - 4
        step = 4 if flip else -4
        for row in range(height):
            for col in range(width):
                pixel = data[col * height + row]
                if self.palette is None: raw[i] = raw[i + 1] = raw[i + 2] = pixel
                else:
                    r, g, b = self.palette[pixel]
                    raw[i] = r; raw[i + 1] = g; raw[i + 2] = b
                raw[i + 3] = 0 if pixel == 0 else 255
                i += step
        return bytes(raw)

    # One frame per cell, duration 0.1s.
    def toSheet(self):
        packed = [(self._rgba(w, h, flip, data), w, h, 0.1) for w, h, flip, data in self.cells]
        return GfxSpriteSheet.pack(packed)

    format: tuple = (TextureFormat.RGBA32, TexturePixel.Unknown)
    maxId: int = -1
    def create(self, platform: str, func: callable):
        return func(TextureAsBytes(self._rgba(self.width, self.height, self.flip, self.cellData), self.format, None))
    def select(self, id: int) -> None:
        self.width, self.height, self.flip, self.cellData = self.cells[id % len(self.cells)]

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Texture', name = os.path.basename(file.path), value = self)),
        MetaInfo('Binary_Nwx', items = [
            MetaInfo(f'Cells: {len(self.cells)}'),
            ])
        ]

def testTwoCells():
    pal = [(0, 0, 0), (10, 20, 30), (40, 50, 60), (70, 80, 90)]
    sheet = Binary_Nwx([
        (2, 1, True, bytes([1, 2])),
        (1, 2, False, bytes([3, 0])),
    ], pal).toSheet()
    assert len(sheet.frames) == 2
    assert sheet.frames[0].duration == 0.1 and sheet.frames[1].duration == 0.1
    assert (sheet.frames[0].x, sheet.frames[0].width, sheet.frames[0].height) == (0, 2, 1)
    assert (sheet.frames[1].x, sheet.frames[1].width, sheet.frames[1].height) == (2, 1, 2)
    assert len(sheet.anims) == 1 and sheet.anims[0].name == "all" and list(sheet.anims[0].frames) == [0, 1]
    assert (sheet.texture.width, sheet.texture.height) == (3, 2)
    expect = bytes([
        10, 20, 30, 255, 40, 50, 60, 255, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 70, 80, 90, 255,
    ])
    assert sheet.texture.rgba == expect
    gray = Binary_Nwx([(1, 1, True, bytes([7]))], None).toSheet()
    assert gray.texture.rgba == bytes([7, 7, 7, 255])

#region Binary_San

class Binary_San(IHaveMetaInfo):
    class X_Header:
        _struct = ('>2I', 8)
        def __init__(self, t):
            (self.magic, self.chunkSize) = t

    class X_AHeader:
        _struct = ('>2I3H', 14)
        def __init__(self, t):
            (self.magic, self.size, self.version, self.numFrames, self.unknown) = t

    class X_Chunk:
        _struct = ('>2I', 8)
        def __init__(self, t):
            (self.magic, self.chunkSize) = t
            self.size = self.chunkSize + (1 if (self.chunkSize & 1) != 0 else 0)

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_San(r, f.fileSize)

    def __init__(self, r: BinaryReader, fileSize: int):
        ANIM_MAGIC = 0x414e494d
        AHDR_MAGIC = 0x41484452
        FRME_MAGIC = 0x46524d45

        header = r.readS(self.X_Header)
        if header.magic != ANIM_MAGIC: raise Exception('BAD MAGIC')

        aheader = r.readS(self.X_AHeader)
        if aheader.magic != AHDR_MAGIC: raise Exception('BAD MAGIC')
        aheaderBody = r.readBytes(aheader.size - 6)

        for f in range(aheader.numFrames):
            chunk = r.readS(self.X_Chunk)
            if chunk.magic != FRME_MAGIC: raise Exception('BAD MAGIC')
            chunkEnd = r.tell() + chunk.chunkSize
            while r.tell() < chunkEnd:
                chunk = r.readS(self.X_Chunk)
                match chunk.magic:
                    case _:
                        z = chunk.magic.to_bytes(4, 'big')
                        logInfo(z.decode('ascii', 'replace'))
                        r.skip(chunk.size)

    def handleFrame(self, r: BinaryReader, frameSize: int) -> None:
        pass

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Sbi', name = os.path.basename(file.path), value = None, tag = os.path.splitext(file.path)[1])),
        ]

#endregion

if __name__ == "__main__":
    testTwoCells()
