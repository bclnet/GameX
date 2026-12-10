from __future__ import annotations
from openx.core import _pathExtension
from gamex import ArcBinary, Archive, BinaryArchive
from gamex.families.RenderWare.formats.renderware.binary import Binary_RenderWare, Binary_Sdt, Binary_Adf, Binary_Txd, Binary_Dff, Binary_Col, Binary_Ifp, Binary_Ide, Binary_Ipl, Binary_Gxt, Binary_Scm, Binary_Handling, Binary_Water, Binary_Zone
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
            case '.sdt': return Binary_Sdt()
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        name = source.path.replace('\\', '/').rsplit('/', 1)[-1].lower()
        if name == 'handling.cfg': return (0, Binary_Handling.factory)
        if name == 'water.dat': return (0, Binary_Water.factory)
        match _pathExtension(source.path).lower():
            case '.txd': return (0, Binary_Txd.factory)
            case '.dff': return (0, Binary_Dff.factory)
            case '.col': return (0, Binary_Col.factory)
            case '.ifp': return (0, Binary_Ifp.factory)
            case '.ide': return (0, Binary_Ide.factory)
            case '.ipl': return (0, Binary_Ipl.factory)
            case '.gxt': return (0, Binary_Gxt.factory)
            case '.scm': return (0, Binary_Scm.factory)
            case '.zon': return (0, Binary_Zone.factory)
            case '.adf': return (0, Binary_Adf.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion
