from __future__ import annotations
import os
import importlib
from openx.core import _pathExtension
from gamex import Archive, BinaryArchive, ITransformAsset, ArcBinary, Family, FamilyGame
from gamex.families.Embracer.formats.binary_beamdog import Binary_Asar, Binary_Dat, Binary_Mod, Binary_Tar
_infinity = importlib.import_module("gamex.families.Embracer.formats.beamdog+infinity.binary")
Binary_Bam, Binary_Mos, Binary_Pvrz = _infinity.Binary_Bam, _infinity.Binary_Mos, _infinity.Binary_Pvrz
from gamex.families.Uncore.formats.binary import Binary_Iso, Binary_Pal, Binary_Txt, Binary_Zip
_aurora = importlib.import_module("gamex.families.EA.formats.bioware+aurora.binary")
Binary_Aurora = _aurora.Binary_Aurora
Binary_Key = importlib.import_module("gamex.families.EA.formats.bioware+infinity.binary").Binary_Key
_wed = importlib.import_module("gamex.families.EA.formats.bioware+wed.binary")
Binary_Wed = _wed.Binary_Wed
from gamex.families.Epic.formats.binary import Binary_Pck
from gamex.families.GameX_Epic import EpicArchive
from gamex.families.GameX_Uncore import UncoreArchive
from gamex.families.Embracer.formats.binary_crystal import Binary_Goe, Binary_Jam, Binary_Pkg, Binary_Rkv, Binary_Sag, Binary_San, Binary_Srm, Binary_SrDat, Binary_Tfb, Binary_War
_cdc = importlib.import_module("gamex.families.Embracer.formats.crystal+cdc.binary")
Binary_Bigfile, Binary_Drm, Binary_Tiger = _cdc.Binary_Bigfile, _cdc.Binary_Drm, _cdc.Binary_Tiger
from gamex.families.Crytek.formats.binary import Binary_Cry3
from gamex.families.GameX_Crytek import CrytekArchive
_foura = importlib.import_module("gamex.families.Embracer.formats.x4a+4a.binary")
Binary_Vfx = _foura.Binary_Vfx
_descent = importlib.import_module("gamex.families.Embracer.formats.volition+descent.binary")
Binary_Descent = _descent.Binary_Descent
Binary_Mvl = _descent.Binary_Mvl
_ctg = importlib.import_module("gamex.families.Embracer.formats.volition+ctg.binary")
Binary_Ctg = _ctg.Binary_Ctg
_geomod = importlib.import_module("gamex.families.Embracer.formats.volition+geomod.binary")
Binary_GeoMod = _geomod.Binary_GeoMod

# BeamdogArchive
class BeamdogArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        match state.game.engine[0]:
            case 'Unreal': self.assetFactoryFunc = EpicArchive.assetFactory
            case _: self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match game.engine[0], extension:
            case 'Unreal', _: return Binary_Pck()
            case 'Infinity', '.key' | '.bif': return Binary_Key()
            case 'Aurora', '.key' | '.bif': return Binary_Aurora()
            case 'Electron', '.asar': return Binary_Asar()
            case _, '.tar': return Binary_Tar()
            case _, '.dat': return Binary_Dat()
            case _, '': return None
            case _: raise Exception(extension)

    wavAsOgg = {'.wav': '.ogg'}

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.bam': return 0, Binary_Bam.factory
            case '.mod': return 0, Binary_Mod.factory
            case '.pvrz': return 0, Binary_Pvrz.factory
            case '.mos': return 0, Binary_Mos.factory
            case '.wed': return 0, Binary_Wed.factory
            case '.lua' | '.shd': return 0, Binary_Txt.factory
            case _: return UncoreArchive.assetFactory(source, game, BeamdogArchive.wavAsOgg)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

def _cdcHash(path: str) -> bool:
    name = os.path.basename(path or '')
    tilde = name.find('~')
    if tilde >= 0:
        if tilde + 1 >= len(name) or not name[tilde + 1:].isdigit(): return False
        name = name[:tilde]
    if len(name) != 17 or name[8] != '.': return False
    for i, c in enumerate(name):
        if i == 8: continue
        if not (c.isdigit() or ('A' <= c <= 'F') or ('a' <= c <= 'f')): return False
    return True

# CrystalArchive
class CrystalArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match game.engine[0], extension:
            case 'Unreal', '.pak': return Binary_Pck()
            case _, '': return None
            case _, '.pak': return Binary_Zip() if game.key is None else Binary_Zip(game.key)
            case _, '.car': return Binary_Iso.Mode2
            case _, '.pkg': return Binary_Pkg()
            case 'Cdc', '.tiger': return Binary_Tiger()
            case 'Cdc', '.000' | '.dat': return Binary_Bigfile()
            case _, '.dat': return Binary_SrDat()
            case _, '.big': return Binary_Goe()
            case _, '.rkv': return Binary_Rkv()
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        extension = _pathExtension(source.path).lower()
        if game.id == 'LoK:BO2' and extension == '.raw': return (0, Binary_War.factory)
        if game.id == 'LoK:BO2' and extension == '.san': return (0, Binary_San.factory)
        if game.id in ('TR:L', 'TR:A', 'TR:U', 'LC:GoL', 'LC:ToO') and _cdcHash(source.path): return (0, Binary_Drm.factory)
        match extension:
            case '.cnf': return (0, Binary_Txt.factory)
            case '.jam': return (0, Binary_Jam.factory)
            case '.sag': return (0, Binary_Sag.factory)
            case '.tfb': return (0, Binary_Tfb.factory)
            case '.srm': return (0, Binary_Srm.factory)
            case '.nfo' | '.json' | '.hlsl' | '.toc' | '.rtf' | '.erg' | '.react' | '.fnt': return (0, Binary_Txt.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# DGame
class DGame(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)
    def loaded(self):
        super().loaded()

# D2Game
class D2Game(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)
    def loaded(self):
        super().loaded()

# VolitionArchive
class VolitionArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    ArcBinarys = {}

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        cached = VolitionArchive.ArcBinarys.get(game.id)
        if cached is not None: return cached
        match game.engine[0]:
            case 'Descent': cached = Binary_Descent()
            case 'CTG': cached = Binary_Ctg()
            case 'Geo-Mod' | 'Geo-Mod2': cached = Binary_GeoMod()
            case _: raise ValueError(game.engine[0])
        VolitionArchive.ArcBinarys[game.id] = cached
        return cached

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.256': return 0, Binary_Pal.factory_3
            case '.mvl': return 0, Binary_Mvl.factory
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# WarhorseArchive
class WarhorseArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        match state.game.engine[0]:
            case 'CryEngine': self.assetFactoryFunc = CrytekArchive.assetFactory
            case _: self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match game.engine[0], extension:
            case 'CryEngine', '.pak': return Binary_Cry3(None)
            case _, '': return None
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# X4AArchive
class X4AArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case '.vfx': return Binary_Vfx()
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# AspyrArchive
class AspyrArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# EidosMontrealArchive
class EidosMontrealArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# PiranhaBytesArchive
class PiranhaBytesArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# PlaionArchive
class PlaionArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# THQNordicArchive
class THQNordicArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion
