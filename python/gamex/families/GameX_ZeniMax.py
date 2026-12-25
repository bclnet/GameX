from __future__ import annotations

import importlib
import os
from openx.core import _pathExtension
from gamex import Family, FamilyGame, Archive, BinaryArchive, ITransformAsset
from gamex.families.GameX_Uncore import UncoreArchive
from gamex.families.Uncore.formats.binary import Binary_Zip
_idtech = importlib.import_module("gamex.families.ZeniMax_IDTech.formats.id+idtech.binary")
Binary_BspX, Binary_Lmp, Binary_Mdl, Binary_Pak, Binary_Spr, Binary_Wad = (_idtech.Binary_BspX, _idtech.Binary_Lmp, _idtech.Binary_Mdl, _idtech.Binary_Pak, _idtech.Binary_Spr, _idtech.Binary_Wad)
from gamex.families.ZeniMax.games.Q.database import Database as Q_Database

# QGame
class QGame(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)

    def loaded(self):
        super().loaded()
        Q_Database.loaded(self)

# IDArchive
class IDArchive(BinaryArchive, ITransformAsset):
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

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

import os
from openx.core import _pathExtension
from gamex import Archive, BinaryArchive, ITransformAsset
_danae = importlib.import_module("gamex.families.ZeniMax.formats.arkane+danae.binary")
Binary_Ftl, Binary_Fts, Binary_Tea, Binary_Cin, Binary_Flt, Binary_Teo = (_danae.Binary_Ftl, _danae.Binary_Fts, _danae.Binary_Tea, _danae.Binary_Cin, _danae.Binary_Flt, _danae.Binary_Teo)
Binary_Danae = _danae.Binary_Danae
_void = importlib.import_module("gamex.families.ZeniMax.formats.arkane+void.binary")
Binary_Void = _void.Binary_Void
from gamex.families.Valve.formats.binary import Binary_Vpk
from gamex.families.Uncore.formats.binary import Binary_Txt
from gamex.families.Crytek.formats.cryengine.binary import Binary_Cry3
from gamex.families.GameX_Crytek import CrytekArchive
from gamex.families.GameX_Valve import ValveArchive
from gamex.families.GameX_Uncore import UncoreArchive

# ArkaneArchive
class ArkaneArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        match state.game.engine[0]:
            case 'CryEngine': self.assetFactoryFunc = CrytekArchive.assetFactory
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
            case 'CryEngine': return Binary_Cry3(None)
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

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

import os
from openx.core import _pathExtension, log
from openx.gfx import ITexture
from gamex import Family, FamilyGame, Archive, BinaryArchive, FileOption, ITransformAsset
from gamex.families.Uncore.formats.binary import Binary_Dds
_creation = importlib.import_module("gamex.families.ZeniMax.formats.bethesda+creation.binary")
Binary_Ba2, Binary_Bsa, Binary_Esm = (_creation.Binary_Ba2, _creation.Binary_Bsa, _creation.Binary_Esm)
from gamex.families.Gamebase.formats.gamebryo.binary import Binary_Nif
from gamex.families.GameX_Uncore import UncoreArchive
from gamex.families.ZeniMax.clients.Morrowind.client import MorrowindGameClient

# BethesdaFamily
# class BethesdaFamily(Family):
#     def __init__(self, elem: dict[str, object]):
#         super().__init__(elem)

# MorrowindGame
class MorrowindGame(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)

# BethesdaArchive
class BethesdaArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory
        self.pathFinders[type(ITexture)] = self.findTexture

    #region PathFinders

    # Finds the actual path of a texture.
    def findTexture(self, path: object) -> object:
        p = path
        if not isinstance(p, str): return path
        textureName = os.path.splitext(os.path.basename(p))[0]
        textureNameInTexturesDir = f'textures/{textureName}'
        texturePathWithoutExtension = f'{os.path.dirname(p)}/{textureName}'
        if self.contains(z := f'{textureNameInTexturesDir}.dds'): return z
        elif self.contains(z := f'{texturePathWithoutExtension}.dds'): return z
        elif self.contains(z := f'{textureNameInTexturesDir}.tga'): return z
        elif self.contains(z := f'{texturePathWithoutExtension}.tga'): return z
        else: log.info(f'Could not find file "{p}" in an arc file.'); return None

    #endregion

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case '.bsa': return Binary_Bsa()
            case '.ba2': return Binary_Ba2()
            case '.esm' | '.esp': return Binary_Esm()
            case _: raise Exception(f'Unknown: {extension}')

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.nif': return (FileOption.StreamObject, Binary_Nif.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# MachineGamesArchive
class MachineGamesArchive(BinaryArchive, ITransformAsset):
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
        match _pathExtension(source.path).lower():
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion
