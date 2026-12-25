from __future__ import annotations
import importlib
import os
from enum import IntEnum
from openx.core import _pathExtension
from gamex import FamilyGame, ArcBinary, Archive, BinaryArchive, FileSource, ITransformAsset
from gamex.families.WB.formats.binary import Binary_AC, PakType
from gamex.families.Uncore.formats.binary import Binary_Dds, Binary_Zip

_lith = importlib.import_module('gamex.families.WB.formats.monolith+lithtech.binary')
Binary_Lith = _lith.Binary_Lith

# ArchiveType
class ArchiveType(IntEnum):
    LandBlock = 1
    LandBlockInfo = 2
    EnvCell = 3
    LandBlockObjects = 4
    Instantiation = 5
    GfxObject = 6
    Setup = 7
    Animation = 8
    AnimationHook = 9
    Palette = 10
    SurfaceTexture = 11
    Texture = 12
    Surface = 13
    MotionTable = 14
    Wave = 15
    Environment = 16
    ChatPoseTable = 17
    ObjectHierarchy = 18
    BadData = 19
    TabooTable = 20
    FileToId = 21
    NameFilterTable = 22
    MonitoredProperties = 23
    PaletteSet = 24
    Clothing = 25
    DegradeInfo = 26
    Scene = 27
    Region = 28
    KeyMap = 29
    RenderTexture = 30
    RenderMaterial = 31
    MaterialModifier = 32
    MaterialInstance = 33
    SoundTable = 34
    UILayout = 35
    EnumMapper = 36
    StringTable = 37
    DidMapper = 38
    ActionMap = 39
    DualDidMapper = 40
    String = 41
    ParticleEmitter = 42
    PhysicsScript = 43
    PhysicsScriptTable = 44
    MasterProperty = 45
    Font = 46
    FontLocal = 47
    StringState = 48
    DbProperties = 49
    RenderMesh = 67
    WeenieDefaults = 97
    CharacterGenerator = 98
    SecondaryAttributeTable = 99
    SkillTable = 100
    SpellTable = 101
    SpellComponentTable = 102
    TreasureTable = 103
    CraftTable = 104
    XpTable = 105
    Quests = 106
    GameEventTable = 107
    QualityFilter = 108
    CombatTable = 109
    ItemMutation = 110
    ContractTable = 111

# Iteration.FILE_ID. The Iteration class is not in the Python tree.
ITERATION_FILE_ID = 0xFFFF0001

# ACGame
class ACGame(FamilyGame):
    def __init__(self, family: Family, id: str, elem: dict[str, object], dgame: FamilyGame):
        super().__init__(family, id, elem, dgame)
    def loaded(self):
        super().loaded()

# WBArchive
class WBArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, _pathExtension(state.path).lower()))
        self.assetFactoryFunc = self.assetFactory
        self.useFileId = True

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, extension: str) -> ArcBinary:
        return Binary_AC()

    @staticmethod
    def getPath(source: FileSource, r: object, pakType: int) -> tuple[str, object]:
        if (source.id & 0xFFFFFFFF) == ITERATION_FILE_ID: return ('Iteration', None)
        type, ext = WBArchive.getFileType(source, pakType)
        if type == 0: return (f'{source.id:08X}', None)
        fileType = type
        name = fileType.name if isinstance(fileType, ArchiveType) else str(fileType)
        if ext is None: return (f'{name}/{source.id:08X}', fileType)
        elif isinstance(ext, str): return (f'{name}/{source.id:08X}.{ext}', fileType)
        elif callable(ext): return (f'{name}/{source.id:08X}.{ext(source, r)}', fileType)
        else: raise ValueError(ext)

    @staticmethod
    def assetFactory(source: FileSource, game: FamilyGame) -> tuple[object, callable]:
        pakType, type = source.tag2
        if (source.id & 0xFFFFFFFF) == ITERATION_FILE_ID: return (0, None) # Iteration is not in the Python tree
        elif type is None: return (0, None)
        else:
            match type:
                case ArchiveType.LandBlock: return (0, None) # Landblock is not in the Python tree
                case ArchiveType.LandBlockInfo: return (0, None) # LandblockInfo is not in the Python tree
                case ArchiveType.EnvCell: return (0, None) # EnvCell is not in the Python tree
                # case ArchiveType.LandBlockObjects: return (0, None)
                # case ArchiveType.Instantiation: return (0, None)
                case ArchiveType.GfxObject: return (0, None) # GfxObj is not in the Python tree
                case ArchiveType.Setup: return (0, None) # SetupModel is not in the Python tree
                case ArchiveType.Animation: return (0, None) # Animation is not in the Python tree
                # case ArchiveType.AnimationHook: return (0, None)
                case ArchiveType.Palette: return (0, None) # Palette is not in the Python tree
                case ArchiveType.SurfaceTexture: return (0, None) # SurfaceTexture is not in the Python tree
                case ArchiveType.Texture: return (0, None) # Texture is not in the Python tree
                case ArchiveType.Surface: return (0, None) # Surface is not in the Python tree
                case ArchiveType.MotionTable: return (0, None) # MotionTable is not in the Python tree
                case ArchiveType.Wave: return (0, None) # Wave is not in the Python tree
                case ArchiveType.Environment: return (0, None) # Environment is not in the Python tree
                case ArchiveType.ChatPoseTable: return (0, None) # ChatPoseTable is not in the Python tree
                case ArchiveType.ObjectHierarchy: return (0, None) # GeneratorTable is not in the Python tree
                case ArchiveType.BadData: return (0, None) # BadData is not in the Python tree
                case ArchiveType.TabooTable: return (0, None) # TabooTable is not in the Python tree
                case ArchiveType.FileToId: return (0, None)
                case ArchiveType.NameFilterTable: return (0, None) # NameFilterTable is not in the Python tree
                case ArchiveType.MonitoredProperties: return (0, None)
                case ArchiveType.PaletteSet: return (0, None) # PaletteSet is not in the Python tree
                case ArchiveType.Clothing: return (0, None) # ClothingTable is not in the Python tree
                case ArchiveType.DegradeInfo: return (0, None) # GfxObjDegradeInfo is not in the Python tree
                case ArchiveType.Scene: return (0, None) # Scene is not in the Python tree
                case ArchiveType.Region: return (0, None) # RegionDesc is not in the Python tree
                case ArchiveType.KeyMap: return (0, None)
                case ArchiveType.RenderTexture: return (0, None) # RenderTexture is not in the Python tree
                case ArchiveType.RenderMaterial: return (0, None)
                case ArchiveType.MaterialModifier: return (0, None)
                case ArchiveType.MaterialInstance: return (0, None)
                case ArchiveType.SoundTable: return (0, None) # SoundTable is not in the Python tree
                case ArchiveType.UILayout: return (0, None)
                case ArchiveType.EnumMapper: return (0, None) # EnumMapper is not in the Python tree
                case ArchiveType.StringTable: return (0, None) # StringTable is not in the Python tree
                case ArchiveType.DidMapper: return (0, None) # DidMapper is not in the Python tree
                case ArchiveType.ActionMap: return (0, None)
                case ArchiveType.DualDidMapper: return (0, None) # DualDidMapper is not in the Python tree
                case ArchiveType.String: return (0, None) # LanguageString is not in the Python tree
                case ArchiveType.ParticleEmitter: return (0, None) # ParticleEmitterInfo is not in the Python tree
                case ArchiveType.PhysicsScript: return (0, None) # PhysicsScript is not in the Python tree
                case ArchiveType.PhysicsScriptTable: return (0, None) # PhysicsScriptTable is not in the Python tree
                case ArchiveType.MasterProperty: return (0, None)
                case ArchiveType.Font: return (0, None) # Font is not in the Python tree
                case ArchiveType.FontLocal: return (0, None)
                case ArchiveType.StringState: return (0, None) # LanguageInfo is not in the Python tree
                case ArchiveType.DbProperties: return (0, None)
                case ArchiveType.RenderMesh: return (0, None)
                case ArchiveType.WeenieDefaults: return (0, None)
                case ArchiveType.CharacterGenerator: return (0, None) # CharGen is not in the Python tree
                case ArchiveType.SecondaryAttributeTable: return (0, None) # SecondaryAttributeTable is not in the Python tree
                case ArchiveType.SkillTable: return (0, None) # SkillTable is not in the Python tree
                case ArchiveType.SpellTable: return (0, None) # SpellTable is not in the Python tree
                case ArchiveType.SpellComponentTable: return (0, None) # SpellComponentTable is not in the Python tree
                case ArchiveType.TreasureTable: return (0, None)
                case ArchiveType.CraftTable: return (0, None)
                case ArchiveType.XpTable: return (0, None) # XpTable is not in the Python tree
                case ArchiveType.Quests: return (0, None)
                case ArchiveType.GameEventTable: return (0, None)
                case ArchiveType.QualityFilter: return (0, None) # QualityFilter is not in the Python tree
                case ArchiveType.CombatTable: return (0, None) # CombatManeuverTable is not in the Python tree
                case ArchiveType.ItemMutation: return (0, None)
                case ArchiveType.ContractTable: return (0, None) # ContractTable is not in the Python tree
                case _: return (0, None)

    @staticmethod
    def getFileType(source: FileSource, pakType: int) -> tuple[object, object]:
        objectId = source.id & 0xFFFFFFFF
        if pakType == PakType.Cell:
            if (objectId & 0xFFFF) == 0xFFFF: return (ArchiveType.LandBlock, 'land')
            elif (objectId & 0xFFFF) == 0xFFFE: return (ArchiveType.LandBlockInfo, 'lbi')
            else: return (ArchiveType.EnvCell, 'cell')
        elif pakType == PakType.Portal:
            match objectId >> 24:
                case 0x01: return (ArchiveType.GfxObject, 'obj')
                case 0x02: return (ArchiveType.Setup, 'set')
                case 0x03: return (ArchiveType.Animation, 'anm')
                case 0x04: return (ArchiveType.Palette, 'pal')
                case 0x05: return (ArchiveType.SurfaceTexture, 'texture')
                case 0x06: return (ArchiveType.Texture, 'tex')
                case 0x08: return (ArchiveType.Surface, 'surface')
                case 0x09: return (ArchiveType.MotionTable, 'dsc')
                case 0x0A: return (ArchiveType.Wave, 'wav')
                case 0x0D: return (ArchiveType.Environment, 'env')
                case 0x0F: return (ArchiveType.PaletteSet, 'pst')
                case 0x10: return (ArchiveType.Clothing, 'clo')
                case 0x11: return (ArchiveType.DegradeInfo, 'deg')
                case 0x12: return (ArchiveType.Scene, 'scn')
                case 0x13: return (ArchiveType.Region, 'rgn')
                case 0x14: return (ArchiveType.KeyMap, 'keymap')
                case 0x15: return (ArchiveType.RenderTexture, 'rtexture')
                case 0x16: return (ArchiveType.RenderMaterial, 'mat')
                case 0x17: return (ArchiveType.MaterialModifier, 'mm')
                case 0x18: return (ArchiveType.MaterialInstance, 'mi')
                case 0x20: return (ArchiveType.SoundTable, 'stb')
                case 0x22: return (ArchiveType.EnumMapper, 'emp')
                case 0x25: return (ArchiveType.DidMapper, 'imp')
                case 0x26: return (ArchiveType.ActionMap, 'actionmap')
                case 0x27: return (ArchiveType.DualDidMapper, 'dimp')
                case 0x30: return (ArchiveType.CombatTable, None)
                case 0x31: return (ArchiveType.String, 'str')
                case 0x32: return (ArchiveType.ParticleEmitter, 'emt')
                case 0x33: return (ArchiveType.PhysicsScript, 'pes')
                case 0x34: return (ArchiveType.PhysicsScriptTable, 'pet')
                case 0x39: return (ArchiveType.MasterProperty, 'mpr')
                case 0x40: return (ArchiveType.Font, 'font')
                case 0x78: return (ArchiveType.DbProperties, WBArchive.dbPropertyExtensionLookup)
            match objectId >> 16:
                case 0x0E01: return (ArchiveType.QualityFilter, None)
                case 0x0E02: return (ArchiveType.MonitoredProperties, 'monprop')
            if objectId == 0x0E000002: return (ArchiveType.CharacterGenerator, None)
            elif objectId == 0x0E000003: return (ArchiveType.SecondaryAttributeTable, None)
            elif objectId == 0x0E000004: return (ArchiveType.SkillTable, None)
            elif objectId == 0x0E000007: return (ArchiveType.ChatPoseTable, 'cps')
            elif objectId == 0x0E00000D: return (ArchiveType.ObjectHierarchy, 'hrc')
            elif objectId == 0x0E00000E: return (ArchiveType.SpellTable, 'cps')
            elif objectId == 0x0E00000F: return (ArchiveType.SpellComponentTable, 'cps')
            elif objectId == 0x0E000018: return (ArchiveType.XpTable, 'cps')
            elif objectId == 0xE00001A: return (ArchiveType.BadData, 'bad')
            elif objectId == 0x0E00001D: return (ArchiveType.ContractTable, None)
            elif objectId == 0x0E00001E: return (ArchiveType.TabooTable, 'taboo')
            elif objectId == 0x0E00001F: return (ArchiveType.FileToId, None)
            elif objectId == 0x0E000020: return (ArchiveType.NameFilterTable, 'nft')
        if pakType == PakType.Language:
            match objectId >> 24:
                case 0x21: return (ArchiveType.UILayout, None)
                case 0x23: return (ArchiveType.StringTable, None)
                case 0x41: return (ArchiveType.StringState, None)
        print(f'Unknown file type: {objectId:08X}')
        return (0, None)

    @staticmethod
    def dbPropertyExtensionLookup(source: FileSource, r: object) -> str:
        match 0:
            case 0: return 'dbpc'
            case 1: return 'pmat'
            case _: raise ValueError()

    #endregion

    #region Transforms

    def canTransformAsset(self, source: object, transformTo: Archive) -> bool: return False
    def transformAsset(self, source: object, transformTo: Archive): raise NotImplementedError()

    #endregion

# MonolithArchive
class MonolithArchive(BinaryArchive, ITransformAsset):
    def __init__(self, parent: Archive, state: BinaryState):
        super().__init__(parent, state, self.getArcBinary(state.game, state.path))
        self.assetFactoryFunc = self.assetFactory

    #region Factories

    @staticmethod
    def getArcBinary(game: FamilyGame, filePath: str) -> ArcBinary:
        if filePath is None or _pathExtension(filePath).lower() != '.zip': return Binary_Lith()
        return Binary_Zip() if game.key is None else Binary_Zip(game.key)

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
