from __future__ import annotations
import os
from openx.core import _pathExtension
from gamex import Archive, BinaryArchive
from gamex.families.Arkane.formats.danae.binary import Binary_Ftl, Binary_Fts, Binary_Tea, Binary_Cin, Binary_Flt, Binary_Teo
from gamex.families.Arkane.formats.binary import Binary_Danae, Binary_Void
from gamex.families.Valve.formats.binary import Binary_Vpk
from gamex.families.Uncore.formats.binary import Binary_Txt
from gamex.families.GameX_Valve import ValveArchive
from gamex.families.GameX_Uncore import UncoreArchive

# ArkaneArchive
class ArkaneArchive(BinaryArchive):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        match state.game.engine[0]:
            # case 'CryEngine': self.assetFactoryFunc = Crytek.CrytekArchive.AssetFactory
            # case 'Unreal': self.assetFactoryFunc = Epic.EpicArchive.AssetFactory
            case 'Source': self.assetFactoryFunc = ValveArchive.assetFactory
            # case 'idTech7': self.assetFactoryFunc = Id.IdArchive.AssetFactory
            case _: self.assetFactoryFunc = self.assetFactory
        self.useFileId = True

    #region Factories
        
    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match game.engine[0]:
            case 'Danae': return Binary_Danae()
            case 'Void': return Binary_Void()
            # case 'CryEngine': return Binary_Void()
            # case 'Unreal': return Binary_Void()
            case 'Source': return Binary_Vpk()
            # case 'idTech7': return Binary_Void()
            case _: raise Exception(f'Unknown: {game.engine[0]}')

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.asl': return (0, Binary_Txt.factory)
            # Danae (AF)
            case '.ftl': return (0, Binary_Ftl.factory)
            case '.fts': return (0, Binary_Fts.factory)
            case '.tea': return (0, Binary_Tea.factory)
            case '.cin': return (0, Binary_Cin.factory)
            case '.llf': return (0, Binary_Flt.factory)
            case '.too' | '.teo': return (0, Binary_Teo.factory)
            #
            #case ".dlf": return (0, Binary_Flt.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion