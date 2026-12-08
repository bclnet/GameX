from __future__ import annotations
from openx.core import _pathExtension
from gamex import ArcBinary, Archive, BinaryArchive
from gamex.families.RenderWare.formats.renderware.binary import Binary_RenderWare, Binary_Txd, Binary_Dff, Binary_Col
from gamex.families.GameX_Uncore import UncoreArchive

# RenderWareArchive
class RenderWareArchive(BinaryArchive):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case '.img': return Binary_RenderWare()
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.txd': return (0, Binary_Txd.factory)
            case '.dff': return (0, Binary_Dff.factory)
            case '.col': return (0, Binary_Col.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion
