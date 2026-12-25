from __future__ import annotations
import os
from openx.core import _pathExtension
from openx.sys.typex import TypeX
from gamex import FamilyGame, Archive, BinaryArchive, ITransformAsset
from gamex.families.GameX_Uncore import UncoreArchive
import importlib
from gamex.families.Microsoft.formats.binary import Binary_Xnb
# scan types
_xna = importlib.import_module("gamex.families.Microsoft.formats.xbox+xna.xna")
_xtile = importlib.import_module("gamex.families.Microsoft.formats.xbox+xtile.xtile")
_av = importlib.import_module("gamex.families.Microsoft.formats.xbox+axiomverge2.OuterBeyond")
_bm = importlib.import_module("gamex.families.Microsoft.formats.xbox+stardewvalley.BmFont")
_gd = importlib.import_module("gamex.families.Microsoft.formats.xbox+stardewvalley.GameData")
xna_TypeReader = _xna.TypeReader
xtile_Map = _xtile.Map
AxiomVerge2_THTileMapReader = _av.THTileMapReader
StardewValley_XmlSourceReader = _bm.XmlSourceReader
StardewValley_Gender = _gd.Gender
typesToScan = [xna_TypeReader, xtile_Map, AxiomVerge2_THTileMapReader, StardewValley_XmlSourceReader, StardewValley_Gender]

# StardewValleyGame
class StardewValleyGame(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)

# XboxArchive
class XboxArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory
        TypeX.scanTypes(typesToScan)
        
    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.xnb': return (0, Binary_Xnb.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# MojangArchive
class MojangArchive(BinaryArchive, ITransformAsset):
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
        match _pathExtension(source.path).lower():
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion
