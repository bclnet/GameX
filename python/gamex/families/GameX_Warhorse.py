from __future__ import annotations
from openx.core import _pathExtension
from gamex import ArcBinary, Archive, BinaryArchive
from gamex.families.Crytek.formats.binary import Binary_Cry3
from gamex.families.GameX_Crytek import CrytekArchive
from gamex.families.GameX_Uncore import UncoreArchive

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
