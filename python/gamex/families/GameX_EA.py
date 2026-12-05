from __future__ import annotations
import os
from openx.core import _pathExtension
from gamex import ArcBinary, Archive, BinaryArchive
from gamex.families.GameX_Uncore import UncoreArchive
from gamex.families.GameX_Bioware import BiowareArchive
from gamex.families.GameX_Bullfrog import BullfrogArchive, DKGame, DK2Game, P2Game, SGame
from gamex.families.GameX_DICE import DICEArchive
from gamex.families.GameX_Mythic import MythicArchive
from gamex.families.GameX_Origin import OriginArchive, U8Game, U9Game, UOGame, UOGameClient

# EAArchive
class EAArchive(BinaryArchive):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        pass

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion