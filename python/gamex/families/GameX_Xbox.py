from __future__ import annotations
import os
from openx.core import _pathExtension
from openx.sys.typex import TypeX
from gamex import FamilyGame, Archive, BinaryArchive
from gamex.families.GameX_Uncore import UncoreArchive
from gamex.families.Xbox.formats.binary import Binary_Xnb
# scan types
from gamex.families.Xbox.formats.xna import TypeReader as xna_TypeReader
from gamex.families.Xbox.formats.xtile import Map as xtile_Map
from gamex.families.Xbox.formats.AxiomVerge2.OuterBeyond import THTileMapReader as AxiomVerge2_THTileMapReader
from gamex.families.Xbox.formats.StardewValley.BmFont import XmlSourceReader as StardewValley_XmlSourceReader
from gamex.families.Xbox.formats.StardewValley.GameData import Gender as StardewValley_Gender
typesToScan = [xna_TypeReader, xtile_Map, AxiomVerge2_THTileMapReader, StardewValley_XmlSourceReader, StardewValley_Gender]

# StardewValleyGame
class StardewValleyGame(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)

# XboxArchive
class XboxArchive(BinaryArchive):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory
        TypeX.scanTypes(typesToScan)
        
    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> object:
        pass

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.xnb': return (0, Binary_Xnb.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion