from __future__ import annotations
import os, pathlib
from openx.core import _pathExtension
from openx.vfx import FileSystem
from gamex import ArcBinary, Archive, BinaryArchive, ITransformAsset
from gamex.families.GameX_Uncore import UncoreArchive
from gamex.families.Activision.formats.binary import Binary_Blizzard

# BlizzardFileSystem
class BlizzardFileSystem(FileSystem):
    def __init__(self, path):
        root = path.root if hasattr(path, 'root') else path
        self.baseRoot = root
        self.root = root
        self.skip = len(root) + 1 if root else 0

    def glob(self, path: str, searchPattern: str) -> list[str]:
        g = pathlib.Path(os.path.join(self.root, path)).glob(searchPattern if searchPattern else '**/*')
        return [str(s)[self.skip:] for s in g if s.is_file()]

    def fileExists(self, path: str) -> bool: return os.path.exists(os.path.join(self.root, path))
    def fileInfo(self, path: str) -> tuple[str, int]: return (path, os.stat(path).st_size) if os.path.exists(path := os.path.join(self.root, path)) else (None, 0)
    def open(self, path: str, mode: str = None) -> object: newPath = os.path.join(self.root, path); return open(newPath, mode or 'rb') if os.path.exists(newPath) else None

# BlizzardArchive
class BlizzardArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory
        self.useReader = False

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        return Binary_Blizzard.current or Binary_Blizzard()

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion
