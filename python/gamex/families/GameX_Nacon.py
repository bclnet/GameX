from __future__ import annotations
from openx.core import _pathExtension
from gamex import Archive, BinaryArchive, ITransformAsset
from gamex.families.Nacon.formats.binary import Binary_Cpk
from gamex.families.Uncore.formats.binary import Binary_Dds

# CyanideArchive
class CyanideArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, Binary_Cpk())
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.dds': return (0, Binary_Dds.factory)
            case _: return (0, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion
