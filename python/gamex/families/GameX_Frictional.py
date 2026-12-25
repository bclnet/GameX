from __future__ import annotations
from openx.core import _pathExtension
from gamex import ArcBinary, Archive, BinaryArchive, ITransformAsset
from gamex.families.Frictional.formats.hpl.binary import Binary_Anm, Binary_MapCache, Binary_Msh
from gamex.families.GameX_Uncore import UncoreArchive
from gamex.families.Uncore.formats.binary import Binary_Fsb, Binary_Txt

# FrictionalArchive
class FrictionalArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        ext = _pathExtension(source.path).lower()
        if ext.startswith('.hpm'): return (0, Binary_Txt.factory)
        match ext:
            case '.msh': return (0, Binary_Msh.factory)
            case '.anm': return (0, Binary_Anm.factory)
            case '.fsb': return (0, Binary_Fsb.factory)
            case '.map_cache': return (0, Binary_MapCache.factory)
            case '.beam' | '.bnt' | '.cg' | '.collcach' | '.comment' | '.dae' | '.dae_anim' | '.dat' | '.def' | '.ent' | '.flash' | '.fnt' | '.glsl' | '.gui' | '.ho' | '.hpc' | '.hpe' | '.hps' | '.hpsl' | '.hud' | '.json' | '.lang' | '.lnt' | '.map' | '.mat' | '.nodes' | '.obj' | '.ps' | '.rope' | '.skin' | '.snt' | '.snv' | '.sps' | '.voice': return (0, Binary_Txt.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion
