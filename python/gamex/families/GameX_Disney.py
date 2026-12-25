from __future__ import annotations
import importlib
import os
from openx.core import _pathExtension
from gamex import ArcBinary, Archive, BinaryArchive, ITransformAsset
from gamex.families.GameX_Uncore import UncoreArchive
from gamex.families.Disney.formats.binary import Binary_Nwx, Binary_San

_scumm = importlib.import_module('gamex.families.Disney.formats.lucas+scumm.binary')
_jedi = importlib.import_module('gamex.families.Disney.formats.lucas+jedi.binary')
Binary_Scumm = _scumm.Binary_Scumm
Binary_Jedi = _jedi.Binary_Jedi

# LucasArchive
class LucasArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match game.engine[0]:
            case 'SPUTM': return Binary_Scumm()
            case 'Jedi': return Binary_Jedi()
            case _: return None

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.nwx': return (0, Binary_Nwx.factory)
            case '.san': return (0, Binary_San.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion
