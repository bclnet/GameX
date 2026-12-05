from __future__ import annotations
import os
from openx.core import _pathExtension
from gamex import Family, FamilyGame, Archive, BinaryArchive
from gamex.families.GameX_Uncore import UncoreArchive
from gamex.families.Uncore.formats.binary import Binary_Zip
from gamex.families.ID.formats.binary import Binary_BspX, Binary_Lmp, Binary_Mdl, Binary_Pak, Binary_Spr, Binary_Wad
from gamex.families.ID.games.Q.database import Database as Q_Database

# QGame
class QGame(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)

    def loaded(self):
        super().loaded()
        Q_Database.loaded(self)

# IDArchive
class IDArchive(BinaryArchive):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case '.pk3' | '.pk4' | '.zip': return Binary_Zip()
            case '.arc' | '.pak': return Binary_Pak()
            case '.wad': return Binary_Wad()
            case _: raise Exception(f'Unknown: {extension}')

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match game.engine[0]:
            case 'idTech':
                match _pathExtension(source.path).lower():
                    case '.lmp' | '.tex': return (0, Binary_Lmp.factory)
                    case '.bsp': return (0, Binary_BspX.factory)
                    case '.mdl': return (0, Binary_Mdl.factory)
                    case '.spr': return (0, Binary_Spr.factory)
                    case _: return UncoreArchive.assetFactory(source, game, None)
            case _: raise Exception(f'Unknown: {game.engine[0]}')

    #endregion
