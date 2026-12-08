from __future__ import annotations
import os
import importlib
from openx.core import _pathExtension
from gamex import Archive, BinaryArchive, ITransformAsset, ArcBinary, Family, FamilyGame
from gamex.families.Embracer.formats.binary_beamdog import Binary_Asar, Binary_Dat, Binary_Mod, Binary_Tar
_infinity = importlib.import_module("gamex.families.Embracer.formats.beamdog+infinity.binary")
Binary_Bam, Binary_Mos, Binary_Pvrz = _infinity.Binary_Bam, _infinity.Binary_Mos, _infinity.Binary_Pvrz
from gamex.families.Uncore.formats.binary import Binary_Iso, Binary_Txt, Binary_Zip
_aurora = importlib.import_module("gamex.families.EA.formats.bioware+aurora.binary")
Binary_Aurora = _aurora.Binary_Aurora
Binary_Key = importlib.import_module("gamex.families.EA.formats.bioware+infinity.binary").Binary_Key
_wed = importlib.import_module("gamex.families.EA.formats.bioware+wed.binary")
Binary_Wed = _wed.Binary_Wed
from gamex.families.Epic.formats.binary import Binary_Pck
from gamex.families.GameX_Epic import EpicArchive
from gamex.families.GameX_Uncore import UncoreArchive
from gamex.families.Embracer.formats.binary_crystal import Binary_Jam, Binary_Pkg, Binary_Sag
_cdc = importlib.import_module("gamex.families.Embracer.formats.crystal+cdc.binary")
Binary_Bigfile, Binary_Tiger = _cdc.Binary_Bigfile, _cdc.Binary_Tiger
from gamex.families.Crytek.formats.binary import Binary_Cry3
from gamex.families.GameX_Crytek import CrytekArchive
_foura = importlib.import_module("gamex.families.Embracer.formats.x4a+4a.binary")
Binary_Vfx = _foura.Binary_Vfx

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

# CrystalArchive
class CrystalArchive(BinaryArchive):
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
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.cnf': return (0, Binary_Txt.factory)
            case '.jam': return (0, Binary_Jam.factory)
            case '.sag': return (0, Binary_Sag.factory)
            case '.nfo' | '.json' | '.hlsl' | '.toc' | '.rtf': return (0, Binary_Txt.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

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
class VolitionArchive(BinaryArchive):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> object:
        pass

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

# WarhorseArchive
class WarhorseArchive(BinaryArchive):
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

# X4AArchive
class X4AArchive(BinaryArchive):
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

# AspyrArchive
class AspyrArchive(BinaryArchive):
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

# EidosMontrealArchive
class EidosMontrealArchive(BinaryArchive):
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

# PiranhaBytesArchive
class PiranhaBytesArchive(BinaryArchive):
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

# PlaionArchive
class PlaionArchive(BinaryArchive):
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

# THQNordicArchive
class THQNordicArchive(BinaryArchive):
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
