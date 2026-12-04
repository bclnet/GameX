from __future__ import annotations
from openx.core import _pathExtension
from gamex import ArcBinary, Archive, BinaryArchive
from gamex.families.Crystal.formats.binary import Binary_Car
from gamex.families.GameX_Uncore import UncoreArchive
from gamex.families.Uncore.formats.binary import Binary_Snd, Binary_Txt, Binary_Zip

# CrystalArchive
class CrystalArchive(BinaryArchive):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case '.pak': return Binary_Zip() if game.key is None else Binary_Zip(game.key)
            case '.car': return Binary_Car()
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.ogg': return (0, Binary_Snd.factory)
            case '.cnf': return (0, Binary_Txt.factory)
            case _: return UncoreArchive.assetFactory(source, game)

    #endregion
