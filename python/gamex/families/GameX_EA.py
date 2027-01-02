from __future__ import annotations
import os
import importlib
_rw = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary")
Binary_RenderWare = _rw.Binary_RenderWare
Binary_Sdt = _rw.Binary_Sdt
Binary_Adf = _rw.Binary_Adf
Binary_Txd = _rw.Binary_Txd
Binary_Dff = _rw.Binary_Dff
Binary_Col = _rw.Binary_Col
Binary_Ifp = _rw.Binary_Ifp
Binary_Ide = _rw.Binary_Ide
Binary_Ipl = _rw.Binary_Ipl
Binary_Gxt = _rw.Binary_Gxt
Binary_Scm = _rw.Binary_Scm
Binary_Handling = _rw.Binary_Handling
Binary_Water = _rw.Binary_Water
Binary_Weapon = _rw.Binary_Weapon
Binary_PedStats = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary_pedstats").Binary_PedStats
_surface = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary_surface")
Binary_Surface = _surface.Binary_Surface
Binary_Fist = _surface.Binary_Fist
Binary_Load = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary_load").Binary_Load
_ped = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary_ped")
Binary_Ped = _ped.Binary_Ped
Binary_PedGrp = _ped.Binary_PedGrp
Binary_Carcols = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary_carcols").Binary_Carcols
Binary_Timecyc = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary_timecyc").Binary_Timecyc
Binary_Particle = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary_particle").Binary_Particle
_train = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary_train")
Binary_Train = _train.Binary_Train
Binary_Path = _train.Binary_Path
Binary_Object = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary_object").Binary_Object
Binary_Sc = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary_sc").Binary_Sc
Binary_CamPath = importlib.import_module("gamex.families.EA.formats.criterion+renderware.binary_campath").Binary_CamPath
Binary_Zone = _rw.Binary_Zone
from openx.core import _pathExtension
from gamex import ArcBinary, Archive, BinaryArchive
from gamex.families.GameX_Uncore import UncoreArchive
from gamex import Archive, BinaryArchive
from gamex.families.Uncore.formats.binary import Binary_Zip
Binary_Aurora = importlib.import_module("gamex.families.EA.formats.bioware+aurora.binary").Binary_Aurora
from gamex.families.EA.formats.binary_bioware import Binary_Gff
Binary_Key = importlib.import_module("gamex.families.EA.formats.bioware+infinity.binary").Binary_Key
Binary_Myp = importlib.import_module("gamex.families.EA.formats.bioware+hero.binary").Binary_Myp
Binary_Wed = importlib.import_module("gamex.families.EA.formats.bioware+wed.binary").Binary_Wed
from gamex import Family, FamilyGame, ArcBinary, Archive, BinaryArchive, ITransformAsset
from gamex.families.EA.formats.binary_bullfrog import Binary_Bullfrog, Binary_Populus, Binary_Syndicate
from gamex.families.EA.games.DK.database import Database as DK_Database
from gamex.families.EA.games.DK2.database import Database as DK2_Database
from gamex.families.EA.games.P2.database import Database as P2_Database
from gamex.families.EA.games.S.database import Database as S_Database
Binary_DICE = importlib.import_module("gamex.families.EA.formats.dice+frostbite.binary").Binary_DICE
from gamex.families.EA.formats.binary_mythic import Binary_Mpk, Binary_Crf
from gamex.families.Gamebase.formats.gamebryo.binary import Binary_Nif
from openx.core import log, _pathExtension
from gamex import FamilyGame, ArcBinary, Archive, BinaryArchive
_uo_binary = importlib.import_module("gamex.families.EA.formats.origin+uo.binary")
Binary_Animdata = _uo_binary.Binary_Animdata
Binary_AsciiFont = _uo_binary.Binary_AsciiFont
Binary_BodyConverter = _uo_binary.Binary_BodyConverter
Binary_BodyTable = _uo_binary.Binary_BodyTable
Binary_CalibrationInfo = _uo_binary.Binary_CalibrationInfo
Binary_Gump = _uo_binary.Binary_Gump
Binary_GumpDef = _uo_binary.Binary_GumpDef
Binary_Hues = _uo_binary.Binary_Hues
Binary_Land = _uo_binary.Binary_Land
Binary_Light = _uo_binary.Binary_Light
Binary_MobType = _uo_binary.Binary_MobType
Binary_MultiMap = _uo_binary.Binary_MultiMap
Binary_MusicDef = _uo_binary.Binary_MusicDef
Binary_Multi = _uo_binary.Binary_Multi
Binary_RadarColor = _uo_binary.Binary_RadarColor
Binary_SkillGroups = _uo_binary.Binary_SkillGroups
Binary_Skills = _uo_binary.Binary_Skills
Binary_Sound = _uo_binary.Binary_Sound
Binary_SpeechList = _uo_binary.Binary_SpeechList
Binary_Art = _uo_binary.Binary_Art
Binary_StringTable = _uo_binary.Binary_StringTable
Binary_TileData = _uo_binary.Binary_TileData
Binary_UnicodeFont = _uo_binary.Binary_UnicodeFont
Binary_Verdata = _uo_binary.Binary_Verdata
_uo_utility = importlib.import_module("gamex.families.EA.formats.origin+uo.utility")
ClientVersion = _uo_utility.ClientVersion
ClientVersionHelper = _uo_utility.ClientVersionHelper
Binary_U8 = importlib.import_module("gamex.families.EA.formats.origin+u8.binary").Binary_U8
Binary_U9 = importlib.import_module("gamex.families.EA.formats.origin+u9.binary").Binary_U9
Binary_UO = importlib.import_module("gamex.families.EA.formats.origin+uo.binary").Binary_UO
from gamex.families.EA.clients.UO.data import ClientFlags
from gamex.families.EA.clients.UO.client import UOGameClient

# EAArchive
class EAArchive(BinaryArchive, ITransformAsset):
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

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# BiowareArchive
class BiowareArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        engine = game.engine
        name = engine[0] if engine else None
        match name, extension:
            case 'Infinity', '.key' | '.bif': return Binary_Key()
            case 'Aurora' | 'Odyssey', '.key' | '.bif': return Binary_Aurora()
            case 'Omen' | 'Aurora', '.zip': return Binary_Zip() if game.key is None else Binary_Zip(game.key)
            case 'Hero', '.tor': return Binary_Myp()
            case _: raise Exception(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.dlg' | '.qdb' | '.qst': return (0, Binary_Gff.factory)
            case '.wed': return (0, Binary_Wed.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# DKGame
class DKGame(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)

    def loaded(self):
        super().loaded()
        DK_Database.loaded(self)

# DK2Game
class DK2Game(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)

    def loaded(self):
        super().loaded()
        DK2_Database.loaded(self)

# P2Game
class P2Game(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)

    def loaded(self):
        super().loaded()
        P2_Database.loaded(self)

# SGame
class SGame(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)

    def loaded(self):
        super().loaded()
        S_Database.loaded(self)

# BullfrogArchive
class BullfrogArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, state.path))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, filePath: str) -> ArcBinary:
        match game.id:
            case 'DK' | 'DK2': return Binary_Bullfrog()            # Keeper
            case 'P' | 'P2' | 'P3': return Binary_Populus()        # Populs
            case 'S' | 'S2': return Binary_Syndicate()             # Syndicate
            case 'MC' | 'MC2': return Binary_Bullfrog()            # Carpet
            case 'TP' | 'TH': return Binary_Bullfrog()             # Theme
            case _: raise Exception(f'Unknown: {game.id}')

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match game.id:
            case 'DK' | 'DK2': return Binary_Bullfrog.assetFactory(source, game)
            case 'P' | 'P2' | 'P3': return Binary_Populus.assetFactory(source, game)
            case 'S' | 'S2': return Binary_Syndicate.assetFactory(source, game)
            case _: raise Exception(f'Unknown: {game.id}')

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# DICEArchive
class DICEArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case '.toc' | '.sb': return Binary_DICE()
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

# MythicArchive
class MythicArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        match state.game.id:
            case 'UO': self.assetFactoryFunc = OriginArchive.assetFactory
            case 'DA2': self.assetFactoryFunc = BiowareArchive.assetFactory
            case _: self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match game.id:
            case 'UO': return OriginArchive.getArcBinary(game, extension)
            case 'DA2': return BiowareArchive.getArcBinary(game, extension)
            case _:
                match extension:
                    case '': return None
                    case '.mpk' | '.npk': return Binary_Mpk()
                    case '.myp' | '.npk': return Binary_Myp()
                    case _: raise Exception(f'Unknown: {extension}')

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match _pathExtension(source.path).lower():
            case '.crf': return (FileOption.StreamObject, Binary_Crf.factory)
            case '.nif': return (FileOption.StreamObject, Binary_Nif.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# U8Game
class U8Game(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)

# U9Game
class U9Game(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)

# UOGame
class UOGame(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)
    def loaded(self):
        super().loaded()
        versionText = self.options['version'] if 'version' in self.options else None
        if versionText: versionText = versionText.replace(',', '.').replace(' ', '').lower()
        version = ClientVersionHelper.validateClientVersion(versionText)
        if not version:
            log.warn(f'Client version [{versionText}] is invalid, let\'s try to read the client.exe')
            if (versionText := ClientVersionHelper.parseFromFile(os.path.join(self.found.root, 'client.exe'))) == None or (version := ClientVersionHelper.validateClientVersion(versionText)) == None:
                log.error(f'Invalid client version: {versionText}')
                raise Exception(f'Invalid client version: "{versionText}"')
            log.trace(f'Found a valid client.exe [{versionText} - {version}]')
            self.options['version'] = versionText
            self.options.dirty = True
        self.uop = version >= ClientVersion.CV_7000 and os.path.exists(os.path.join(self.found.root, 'MainMisc.uop'))
        self.version = version
        self.protocol = ClientFlags.CF_T2A
        if self.version >= ClientVersion.CV_200: self.protocol |= ClientFlags.CF_RE
        if self.version >= ClientVersion.CV_300: self.protocol |= ClientFlags.CF_TD
        if self.version >= ClientVersion.CV_308: self.protocol |= ClientFlags.CF_LBR
        if self.version >= ClientVersion.CV_308Z: self.protocol |= ClientFlags.CF_AOS
        if self.version >= ClientVersion.CV_405A: self.protocol |= ClientFlags.CF_SE
        if self.version >= ClientVersion.CV_60144: self.protocol |= ClientFlags.CF_SA
        log.trace(f'Uop: {self.uop}')
        log.trace(f'Version: {self.version}')
        log.trace(f'Protocol: {self.protocol}')

# OriginArchive
class OriginArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame) -> ArcBinary:
        match game.id:
            case 'U8': return Binary_U8()
            case 'UO': return Binary_UO()
            case 'U9': return Binary_U9()
            case _: raise Exception(f'Unknown: {game.id}')
        
    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        match game.id:
            case 'U8': return Binary_U8.assetFactory(source, game)
            case 'UO': return Binary_UO.assetFactory(source, game)
            case 'U9': return Binary_U9.assetFactory(source, game)
            case _: raise Exception(f'Unknown: {game.id}')

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# FullCircleArchive
class FullCircleArchive(BinaryArchive, ITransformAsset):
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

# MotiveArchive
class MotiveArchive(BinaryArchive, ITransformAsset):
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

# PopCapArchive
class PopCapArchive(BinaryArchive, ITransformAsset):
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

# CodemastersArchive
class CodemastersArchive(BinaryArchive, ITransformAsset):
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

# MaxisArchive
class MaxisArchive(BinaryArchive, ITransformAsset):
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

# RespawnArchive
class RespawnArchive(BinaryArchive, ITransformAsset):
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

# CriterionArchive
class CriterionArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        match extension:
            case '': return None
            case '.img': return Binary_RenderWare()
            case '.sdt': return Binary_Sdt()
            case _: raise ValueError(extension)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        name = source.path.replace('\\', '/').rsplit('/', 1)[-1].lower()
        if name == 'handling.cfg': return (0, Binary_Handling.factory)
        if name == 'water.dat': return (0, Binary_Water.factory)
        if name == 'weapon.dat': return (0, Binary_Weapon.factory)
        if name == 'pedstats.dat': return (0, Binary_PedStats.factory)
        if name == 'surface.dat': return (0, Binary_Surface.factory)
        if name == 'fistfite.dat': return (0, Binary_Fist.factory)
        if name == 'default.dat' or name == 'gta_vc.dat' or name == 'animviewer.dat' or (len(name) == 8 and name.startswith('map') and name.endswith('.dat') and '0' <= name[3] <= '7'): return (0, Binary_Load.factory)
        if name == 'ped.dat': return (0, Binary_Ped.factory)
        if name == 'pedgrp.dat': return (0, Binary_PedGrp.factory)
        if name == 'carcols.dat': return (0, Binary_Carcols.factory)
        if name == 'timecyc.dat': return (0, Binary_Timecyc.factory)
        if name == 'particle.cfg': return (0, Binary_Particle.factory)
        if name == 'train.dat' or name == 'train2.dat': return (0, Binary_Train.factory)
        if name == 'flight.dat' or name == 'flight2.dat' or name == 'flight3.dat' or name == 'spath0.dat': return (0, Binary_Path.factory)
        if name == 'object.dat': return (0, Binary_Object.factory)
        if name == 'main.sc' or name == 'debug.sc': return (0, Binary_Sc.factory)
        if name.endswith('.dat') and name not in ('cullzone.dat', 'cullzoneempty.dat', 'waterpro.dat'): return (0, Binary_CamPath.factory)
        match _pathExtension(source.path).lower():
            case '.txd': return (0, Binary_Txd.factory)
            case '.dff': return (0, Binary_Dff.factory)
            case '.col': return (0, Binary_Col.factory)
            case '.ifp': return (0, Binary_Ifp.factory)
            case '.ide': return (0, Binary_Ide.factory)
            case '.ipl': return (0, Binary_Ipl.factory)
            case '.gxt': return (0, Binary_Gxt.factory)
            case '.scm': return (0, Binary_Scm.factory)
            case '.zon': return (0, Binary_Zone.factory)
            case '.adf': return (0, Binary_Adf.factory)
            case _: return UncoreArchive.assetFactory(source, game, None)

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion
