# Twin of Families/GameX.Activision/Formats/Binary.cs for the asset factories.
# Binary_IW lives in iw+fastfile.
from __future__ import annotations
import os
from enum import IntEnum
from openx.core import BinaryReader
from openx.gfx import TextureAsBytes, ITexture, TextureFlags, TextureFormat, TexturePixel
from gamex import ArcBinaryT, Archive, BinaryArchive, FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager
import importlib
CascContext = importlib.import_module('gamex.families.Activision.formats.blizzard+casc.cascContext').CascContext

# Nameless fastfile rows are the index record. These factories do not read it.

#region Binary_Iwi
# https://github.com/XLabsProject/img-format-helper - IWI
# https://github.com/DentonW/DevIL/blob/master/DevIL/src-IL/src/il_iwi.cpp - IWI
# https://github.com/XLabsProject/img-format-helper - IWI

# C# MathX.NextPower. Python MathX has no twin.
def _nextPower(value: int, power: int = 2) -> int:
    newValue = 1
    if (power % 2) != 0: raise NotImplementedError()
    shift = power // 2
    while newValue < value: newValue <<= shift
    return newValue

class Binary_Iwi(IHaveMetaInfo, ITexture):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Iwi(r)

    #region Headers

    class VERSION(IntEnum):
        COD2 = 0x05
        COD4 = 0x06
        COD5 = 0x06
        CODMW2 = 0x08
        CODMW3 = 0x08
        CODBO1 = 0x0D
        CODBO2 = 0x1B

    class FORMAT(IntEnum):
        ARGB32 = 0x01
        RGB24 = 0x02
        GA16 = 0x03
        A8 = 0x04
        A8b = 0x05
        JPG = 0x07
        DXT1 = 0x0B
        DXT2 = 0x0C
        DXT3 = 0x0D
        DXT5 = 0x0E

    class FLAGS(IntEnum):
        NOPICMIP = 1 << 0
        NOMIPMAPS = 1 << 1
        CUBEMAP = 1 << 2
        VOLMAP = 1 << 3
        STREAMING = 1 << 4
        LEGACY_NORMALS = 1 << 5
        CLAMP_U = 1 << 6
        CLAMP_V = 1 << 7

    class FLAGS_EXT(IntEnum):
        DYNAMIC = 1 << 16
        RENDER_TARGET = 1 << 17
        SYSTEMMEM = 1 << 18

    class HEADER:
        MAGIC = 0x69574900
        _struct = ('<2c3H', 8)
        def __init__(self, t):
            fmt, flags, self.width, self.height, self.depth = t
            self.format = fmt[0]
            self.flags = flags[0]

        def verify(self) -> None:
            if self.width == 0 or self.height == 0: raise Exception('Invalid DDS file header')
            if self.format >= Binary_Iwi.FORMAT.DXT1 and self.format <= Binary_Iwi.FORMAT.DXT5 and self.width != _nextPower(self.width) and self.height != _nextPower(self.height): raise Exception('DXT images must have power-of-2 dimensions..')
            if self.format > Binary_Iwi.FORMAT.DXT5: raise Exception(f'Unknown Format: {self.format}')

        @staticmethod
        def read(r: BinaryReader):
            magic = r.readUInt32()
            version = magic >> 24
            magic <<= 8
            magic &= 0xFFFFFFFF
            if magic != Binary_Iwi.HEADER.MAGIC: raise Exception(f'Invalid IWI file magic: {magic}.')
            if version == Binary_Iwi.VERSION.CODMW2: r.seek(8)
            header = r.readS(Binary_Iwi.HEADER)
            header.verify()

            # read mips offsets
            match version:
                case Binary_Iwi.VERSION.COD2: r.seek(0xC)
                case Binary_Iwi.VERSION.COD4: r.seek(0xC)
                case Binary_Iwi.VERSION.CODMW2: r.seek(0x10)
                case Binary_Iwi.VERSION.CODBO1: r.seek(0x10)
                case Binary_Iwi.VERSION.CODBO2: r.seek(0x20)
                case _: raise Exception(f'Invalid IWI Version: {version}.')

            mips = r.readPArray(None, 'i', 4 if version < Binary_Iwi.VERSION.CODBO1 else 8)
            mipsLength = 1 if mips[0] == mips[1] or mips[0] == mips[-1] else len(mips) - 1
            mipsBase = r.tell() if mipsLength == 1 else mips[-1]
            size = r.length - mipsBase
            ranges = [range(mips[i + 1] - mipsBase, mips[i] - mipsBase) for i in range(mipsLength)] if mipsLength > 1 else [range(0, size)]
            r.seek(mipsBase)
            FORMAT = Binary_Iwi.FORMAT
            match header.format:
                case FORMAT.ARGB32: format = (FORMAT.ARGB32, (TextureFormat.ARGB32, TexturePixel.Unknown))
                case FORMAT.RGB24: format = (FORMAT.RGB24, (TextureFormat.RGB24, TexturePixel.Unknown))
                case FORMAT.DXT1: format = (FORMAT.DXT1, (TextureFormat.DXT1, TexturePixel.Unknown))
                case FORMAT.DXT2: format = (FORMAT.DXT2, (TextureFormat.DXT3, TexturePixel.Unknown))
                case FORMAT.DXT3: format = (FORMAT.DXT3, (TextureFormat.DXT3, TexturePixel.Unknown))
                case FORMAT.DXT5: format = (FORMAT.DXT5, (TextureFormat.DXT5, TexturePixel.Unknown))
                case _: raise Exception(f'Format: {FORMAT(header.format).name if header.format in FORMAT._value2member_map_ else header.format}')
            return r.readBytes(size), header, ranges, format

    #endregion

    def __init__(self, r: BinaryReader):
        self.bytes, self.header, self.mips, self.format = self.HEADER.read(r)
        self.width = self.header.width
        self.height = self.header.height
        self.depth = 0
        self.mipMaps = len(self.mips)
        self.texFlags = TextureFlags.CUBE_TEXTURE if (self.header.flags & self.FLAGS.CUBEMAP) != 0 else 0

    #region ITexture
    width: int = 0
    height: int = 0
    depth: int = 0
    mipMaps: int = 1
    texFlags: TextureFlags = 0
    def create(self, platform: str, func: callable): return func(TextureAsBytes(self.bytes, self.format[1], self.mips))
    #endregion

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='Texture', name=os.path.basename(file.path), value=self)),
        MetaInfo('Texture', items=[
            MetaInfo(f'Format: {self.format[0].name}'),
            MetaInfo(f'Width: {self.header.width}'),
            MetaInfo(f'Height: {self.header.height}'),
            MetaInfo(f'Mipmaps: {len(self.mips)}'),
            ])
        ]

#endregion

#region Binary_Gsc

class Binary_Gsc(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Gsc()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='GSC', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Xmp

class Binary_Xmp(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Xmp()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='XMP', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Phy

class Binary_Phy(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Phy()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='PHY', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Xan

class Binary_Xan(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Xan()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='XAN', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Xmd

class Binary_Xmd(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Xmd()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='XMD', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Mat

class Binary_Mat(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Mat()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='MAT', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Tec

class Binary_Tec(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Tec()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='TEC', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Snd

class Binary_Snd(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Snd()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='SND', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Crv

class Binary_Crv(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Crv()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='CRV', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Lds

class Binary_Lds(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Lds()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='LDS', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Csp

class Binary_Csp(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Csp()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='CSP', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Cmp

class Binary_Cmp(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Cmp()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='CMP', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Cmm

class Binary_Cmm(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Cmm()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='CMM', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Gsp

class Binary_Gsp(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Gsp()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='GSP', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Gmp

class Binary_Gmp(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Gmp()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='GMP', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Ent

class Binary_Ent(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Ent()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='ENT', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Gfx

class Binary_Gfx(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Gfx()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='GFX', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Lgt

class Binary_Lgt(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Lgt()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='LGT', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Uim

class Binary_Uim(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Uim()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='UIM', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Fnt

class Binary_Fnt(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Fnt()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='FNT', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Mnf

class Binary_Mnf(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Mnf()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='MNF', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Mnu

class Binary_Mnu(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Mnu()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='MNU', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Loc

class Binary_Loc(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Loc()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='LOC', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Wep

class Binary_Wep(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Wep()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='WEP', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Sdg

class Binary_Sdg(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Sdg()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='SDG', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Fx

class Binary_Fx(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Fx()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='FX', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Ifx

class Binary_Ifx(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Ifx()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='IFX', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Ait

class Binary_Ait(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Ait()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='AIT', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Mpt

class Binary_Mpt(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Mpt()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='MPT', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Chr

class Binary_Chr(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Chr()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='CHR', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Xma

class Binary_Xma(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Xma()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='XMA', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Raw

class Binary_Raw(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Raw()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='RAW', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Tbl

class Binary_Tbl(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Tbl()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='TBL', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Pcm

class Binary_Pcm(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Pcm()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='PCM', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Xms

class Binary_Xms(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Xms()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='XMS', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Psh

class Binary_Psh(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Psh()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='PSH', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Vsh

class Binary_Vsh(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Vsh()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='VSH', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Vdl

class Binary_Vdl(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Vdl()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='VDL', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Fxm

class Binary_Fxm(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Fxm()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='FXM', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Lbd

class Binary_Lbd(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Lbd()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='LBD', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Sdd

class Binary_Sdd(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Sdd()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='SDD', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Trc

class Binary_Trc(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Trc()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='TRC', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Veh

class Binary_Veh(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Veh()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='VEH', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Ame

class Binary_Ame(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Ame()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='AME', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Gls

class Binary_Gls(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Gls()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='GLS', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Aip

class Binary_Aip(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Aip()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='AIP', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Vtr

class Binary_Vtr(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Vtr()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='VTR', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Att

class Binary_Att(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Att()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='ATT', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Sfx

class Binary_Sfx(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Sfx()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='SFX', name=os.path.basename(file.path), value=self))
        ]

#endregion

#region Binary_Blizzard

class Binary_Blizzard(ArcBinaryT):
    casc = None

    def read(self, source: BinaryArchive, r: BinaryReader, tag: object = None) -> None:
        files = source.files = []

        # load casc
        editions = source.game.editions
        product = next(iter(editions))
        self.casc = CascContext()
        self.casc.read(source.binPath, product, files)

    def readData(self, source: BinaryArchive, r: BinaryReader, file: FileSource, option: object = None):
        return self.casc.readData(file)

#endregion
