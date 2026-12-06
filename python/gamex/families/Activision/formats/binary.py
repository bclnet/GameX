# Twin of Families/GameX.Activision/Formats/Binary.cs for the asset factories.
# Binary_IW lives in iw+fastfile.
from __future__ import annotations
import os
from openx.core import BinaryReader
from gamex import Archive, FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager

# Nameless fastfile rows are the index record. These factories do not read it.

#region Binary_Iwi

# C# Binary_Iwi reads the IWi header. This stub does not.
class Binary_Iwi(IHaveMetaInfo):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive): return Binary_Iwi()

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type='IWI', name=os.path.basename(file.path), value=self))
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
