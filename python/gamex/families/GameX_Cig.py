from __future__ import annotations
import os
from openx.core import _pathExtension
from gamex import Archive, BinaryArchive, ITransformAsset
from gamex.families.Cig.formats.binary import Binary_P4k
from gamex.families.GameX_Uncore import UncoreArchive

# CigArchive
class CigArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, Binary_P4k())
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

class DataForgeApp:
    def __init__(self, family: Family, id: str, elem: object): pass
class StarWordsApp:
    def __init__(self, family: Family, id: str, elem: object): pass
class SubsumptionApp:
    def __init__(self, family: Family, id: str, elem: object): pass
    