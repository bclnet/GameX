from __future__ import annotations
import os
from openx.core import _pathExtension
from gamex import Archive, BinaryArchive, ITransformAsset
from gamex.families.Embracer.Beamdog.formats.binary import Binary_Asar, Binary_Dat, Binary_Mod, Binary_Tar
from gamex.families.Embracer.Beamdog.formats.infinity.binary import Binary_Bam, Binary_Mos, Binary_Pvrz
from gamex.families.Uncore.formats.binary import Binary_Txt
from gamex.families.EA.Bioware.formats.aurora.binary import Binary_Aurora
from gamex.families.EA.Bioware.formats.binary import Binary_Key
from gamex.families.EA.Bioware.formats.wed.binary import Binary_Wed
from gamex.families.Epic.formats.binary import Binary_Pck
from gamex.families.GameX_Epic import EpicArchive
from gamex.families.GameX_Uncore import UncoreArchive

# BeamdogArchive
class BeamdogArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        match state.game.engine[0]:
            case 'Unreal': self.assetFactoryFunc = EpicArchive.assetFactory
            case _: self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match game.engine[0], extension:
            case 'Unreal', _: return Binary_Pck()
            case 'Infinity', '.key' | '.bif': return Binary_Key()
            case 'Aurora', '.key' | '.bif': return Binary_Aurora()
            case 'Electron', '.asar': return Binary_Asar()
            case _, '.tar': return Binary_Tar()
            case _, '.dat': return Binary_Dat()
            case _, '': return None
            case _: raise Exception(extension)

    wavAsOgg = {'.wav': '.ogg'}

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.bam': return 0, Binary_Bam.factory
            case '.mod': return 0, Binary_Mod.factory
            case '.pvrz': return 0, Binary_Pvrz.factory
            case '.mos': return 0, Binary_Mos.factory
            case '.wed': return 0, Binary_Wed.factory
            case '.lua' | '.shd': return 0, Binary_Txt.factory
            case _: return UncoreArchive.assetFactory(source, game, BeamdogArchive.wavAsOgg)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion
