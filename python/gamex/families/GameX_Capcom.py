from __future__ import annotations
import os
from openx.core import _pathExtension
from gamex import ArcBinary, Archive, BinaryArchive, ITransformAsset
from gamex.families.Uncore.formats.binary import Binary_Plist, Binary_Zip
from gamex.families.Capcom.formats.binary import Binary_Arc, Binary_Big, Binary_Bundle, Binary_Kpka
from gamex.families.Unity.formats.unity.binary import Binary_Unity
from gamex.families.GameX_Uncore import UncoreArchive

# CapcomArchive
class CapcomArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match game.engine[0]:
            case 'Zip': return Binary_Zip() if game.key is None else Binary_Zip(game.key)
            case 'Unity': return Binary_Unity()
        match extension:
            case '.kpka': return Binary_Kpka()
            case '.arc': return Binary_Arc()
            case '.big': return Binary_Big()
            case '.bundle': return Binary_Bundle()
            case '.mbundle': return Binary_Plist()
            case _: return None

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion
