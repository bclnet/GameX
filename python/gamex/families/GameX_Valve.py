from __future__ import annotations
import importlib
import os
from openx.core import _pathExtension
from gamex import Archive, BinaryArchive, ITransformAsset
Binary_Spr = importlib.import_module("gamex.families.ZeniMax_IDTech.formats.id+idtech.binary").Binary_Spr
from gamex.families.Valve.formats.goldsrc.binary import Binary_Bsp30, Binary_Mdl10, Binary_Wad3, Binary_Wad3X
from gamex.families.Valve.formats.source.binary import Binary_Mdl40
from gamex.families.Valve.formats.source2.binary import Binary_Src
from gamex.families.Valve.formats.vpk.binary import Binary_Vpk
from gamex.families.GameX_Uncore import UncoreArchive

# ValveArchive
class ValveArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory
        # self.pathFinders.add(typeof(object), FindBinary)

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> object:
        if extension == '.bsp': return PakBinary_Bsp30()
        match game.engine[0]:
            # case 'Unity': return Binary_Unity()
            case 'GoldSrc': return Binary_Wad3()
            case 'Source' | 'Source2': return Binary_Vpk()
            case _: raise Exception(f'Unknown: {game.engine[0]}')

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match game.engine[0]:
            case 'GoldSrc':
                match _pathExtension(source.path).lower():
                    case '.pic' | '.tex' | '.tex2' | '.fnt': return (0, Binary_Wad3X.factory)
                    case '.spr': return (0, Binary_Spr.factory)
                    case '.mdl': return (0, Binary_Mdl10.factory)
                    case _: return UncoreArchive.assetFactory(source, game, None)
            case 'Source':
                match _pathExtension(source.path).lower():
                    case '.mdl': return (0, Binary_Mdl40.factory)
                    case _: return UncoreArchive.assetFactory(source, game, None)
            case 'Source2': return (0, Binary_Src.factory)
            case _: raise Exception(f'Unknown: {game.engine[0]}')

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion