from __future__ import annotations
import os
from openx.core import _pathExtension
from gamex import ArcBinary, Archive, BinaryArchive, ITransformAsset
from gamex.families.Epic.formats.binary import Binary_Pck
from gamex.families.Epic.formats.unreal import Binary_UAsset, Binary_UBulk
from gamex.families.GameX_Uncore import UncoreArchive

# EpicArchive
class EpicArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        return Binary_Pck()

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        return EpicArchive.unrealAssetFactory(source, game)

    @staticmethod
    def unrealAssetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.uasset' | '.umap': return (0, Binary_UAsset.factory)
            case '.uexp' | '.ubulk' | '.uptnl' | '.ufont': return (0, Binary_UBulk.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion