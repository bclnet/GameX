# Port of UCore.cs and ReaderExtensions.cs.
from __future__ import annotations
from enum import IntEnum, auto

class Game(IntEnum):
    UNKNOWN = 0
    UE1 = 0x0100000
    Undying = auto()
    UE2 = 0x0200000
    UT2 = auto()
    Pariah = auto()
    SplinterCell = auto()
    SplinterCellConv = auto()
    Lineage2 = auto()
    Exteel = auto()
    Ragnarok2 = auto()
    RepCommando = auto()
    Loco = auto()
    BattleTerr = auto()
    UC1 = auto()
    XIII = auto()
    Vanguard = auto()
    AA2 = auto()
    EOS = auto()
    VENGEANCE = 0x0210000
    Tribes3 = auto()
    Swat4 = auto()
    Bioshock = auto()
    LEAD = 0x0220000
    UE2X = 0x0400000
    UC2 = auto()
    UE3 = 0x0800000
    EndWar = auto()
    MassEffect = auto()
    MassEffect2 = auto()
    MassEffect3 = auto()
    MassEffectLE = auto()
    R6Vegas2 = auto()
    MirrorEdge = auto()
    TLR = auto()
    Huxley = auto()
    Turok = auto()
    Fury = auto()
    XMen = auto()
    MagnaCarta = auto()
    ArmyOf2 = auto()
    CrimeCraft = auto()
    X50Cent = auto()
    AVA = auto()
    Frontlines = auto()
    Batman = auto()
    Batman2 = auto()
    Batman3 = auto()
    Batman4 = auto()
    Borderlands = auto()
    AA3 = auto()
    DarkVoid = auto()
    Legendary = auto()
    Tera = auto()
    BladeNSoul = auto()
    APB = auto()
    AlphaProtocol = auto()
    Transformers = auto()
    MortalOnline = auto()
    Enslaved = auto()
    MOHA = auto()
    MOH2010 = auto()
    Berkanix = auto()
    DOH = auto()
    DCUniverse = auto()
    Bulletstorm = auto()
    Undertow = auto()
    Singularity = auto()
    Tron = auto()
    Hunted = auto()
    DND = auto()
    ShadowsDamned = auto()
    Argonauts = auto()
    SpecialForce2 = auto()
    GunLegend = auto()
    TaoYuan = auto()
    Tribes4 = auto()
    Dishonored = auto()
    Hawken = auto()
    Fable = auto()
    DmC = auto()
    PLA = auto()
    AliensCM = auto()
    GoWJ = auto()
    GoWU = auto()
    Bioshock3 = auto()
    RememberMe = auto()
    MarvelHeroes = auto()
    LostPlanet3 = auto()
    XcomB = auto()
    Xcom2 = auto()
    Thief4 = auto()
    Murdered = auto()
    SOV = auto()
    VEC = auto()
    Dust514 = auto()
    Guilty = auto()
    Alice = auto()
    DunDef = auto()
    Gigantic = auto()
    MetroConflict = auto()
    Smite = auto()
    DevilsThird = auto()
    RocketLeague = auto()
    GRAV = auto()
    MIDWAY3 = 0x0810000
    A51 = auto()
    Wheelman = auto()
    MK = auto()
    Strangle = auto()
    TNA = auto()
    UE4_BASE = 0x1000000
    Ark = UE4_BASE + 5 << 4 + 1
    FableLegends = UE4_BASE + 6 << 4 + 1
    HIT = UE4_BASE + 8 << 4 + 1
    SeaOfThieves = UE4_BASE + 10 << 4 + 1
    Gears4 = UE4_BASE + 11 << 4 + 1
    DaysGone = UE4_BASE + 11 << 4 + 2
    Lawbreakers = UE4_BASE + 13 << 4 + 1
    StateOfDecay2 = UE4_BASE + 13 << 4 + 2
    Tekken7 = UE4_BASE + 14 << 4 + 2
    NGB = UE4_BASE + 16 << 4 + 1
    UT4 = UE4_BASE + 16 << 4 + 2
    LIS2 = UE4_BASE + 17 << 4 + 1
    KH3 = UE4_BASE + 17 << 4 + 2
    AscOne = UE4_BASE + 18 << 4 + 1
    Paragon = UE4_BASE + 19 << 4 + 1
    Borderlands3 = UE4_BASE + 20 << 4 + 1
    Jedi = UE4_BASE + 21 << 4 + 1
    UE4_25_Plus = UE4_BASE + 25 << 4 + 1
    Dauntless = UE4_BASE + 26 << 4 + 1

class Platform(IntEnum):
    UNKNOWN = 0
    PC = auto()
    XBOX360 = auto()
    PS3 = auto()
    PS4 = auto()
    SWITCH = auto()
    IOS = auto()
    ANDROID = auto()
    COUNT = auto()

class VERUE4(IntEnum):
    ASSET_REGISTRY_TAGS = 112
    TEXTURE_DERIVED_DATA2 = 124
    ADD_COOKED_TO_TEXTURE2D = 125
    REMOVED_STRIP_DATA = 130
    REMOVE_EXTRA_SKELMESH_VERTEX_INFLUENCES = 134
    TEXTURE_SOURCE_ART_REFACTOR = 143
    ADD_SKELMESH_MESHTOIMPORTVERTEXMAP = 152
    REMOVE_ARCHETYPE_INDEX_FROM_LINKER_TABLES = 163
    REMOVE_NET_INDEX = 196
    BULKDATA_AT_LARGE_OFFSETS = 198
    SUMMARY_HAS_BULKDATA_OFFSET = 212
    STATIC_MESH_STORE_NAV_COLLISION = 216
    DEPRECATED_STATIC_MESH_THUMBNAIL_PROPERTIES_REMOVED = 242
    APEX_CLOTH = 254
    STATIC_SKELETAL_MESH_SERIALIZATION_FIX = 269
    SUPPORT_32BIT_STATIC_MESH_INDICES = 277
    APEX_CLOTH_LOD = 280
    ARRAY_PROPERTY_INNER_TAGS = 282
    KEEP_SKEL_MESH_INDEX_DATA = 283
    MOVE_SKELETALMESH_SHADOWCASTING = 302
    REFERENCE_SKELETON_REFACTOR = 310
    FIXUP_ROOTBONE_PARENT = 312
    FIX_ANIMATIONBASEPOSE_SERIALIZATION = 331
    SUPPORT_8_BONE_INFLUENCES_SKELETAL_MESHES = 332
    SUPPORT_GPUSKINNING_8_BONE_INFLUENCES = 334
    ANIM_SUPPORT_NONUNIFORM_SCALE_ANIMATION = 335
    ENGINE_VERSION_OBJECT = 336
    SKELETON_GUID_SERIALIZATION = 338
    X0 = 342
    MORPHTARGET_CPU_TANGENTZDELTA_FORMATCHANGE = 348
    X1 = 352
    X2 = 363
    LOAD_FOR_EDITOR_GAME = 365
    FTEXT_HISTORY = 368
    STORE_BONE_EXPORT_NAMES = 370
    X3 = 382
    ADD_STRING_ASSET_REFERENCES_MAP = 384
    X4 = 385
    SKELETON_ADD_SMARTNAMES = 388
    SOUND_COMPRESSION_TYPE_ADDED = 392
    RENAME_CROUCHMOVESCHARACTERDOWN = 394
    DEPRECATE_UMG_STYLE_ASSETS = 397
    X5 = 401
    X6 = 413
    RENAME_WIDGET_VISIBILITY = 416
    ANIMATION_ADD_TRACKCURVES = 417
    X7 = 434
    STRUCT_GUID_IN_PROPERTY_TAG = 441
    PACKAGE_SUMMARY_HAS_COMPATIBLE_ENGINE_VERSION = 444
    X8 = 451
    SERIALIZE_TEXT_IN_PACKAGES = 459
    X9 = 482
    X10 = 9
    COOKED_ASSETS_IN_EDITOR_SUPPORT = 485
    SOUND_CONCURRENCY_PACKAGE = 489
    X11 = 498
    INNER_ARRAY_TAG_INFO = 500
    PROPERTY_GUID_IN_PROPERTY_TAG = 503
    NAME_HASHES_SERIALIZED = 504
    X12 = 504
    X13 = 505
    PRELOAD_DEPENDENCIES_IN_COOKED_EXPORTS = 507
    TemplateIndex_IN_COOKED_EXPORTS = 508
    X14 = 508
    PROPERTY_TAG_SET_MAP_SUPPORT = 509
    ADDED_SEARCHABLE_NAMES = 510
    X15 = 510
    X64BIT_EXPORTMAP_SERIALSIZES = 511
    X16 = 513
    X17 = 513
    ADDED_SOFT_OBJECT_PATH = 514
    X18 = 514
    ADDED_PACKAGE_SUMMARY_LOCALIZATION_ID = 516
    X19 = 516
    X20 = 516
    X21 = 517
    X22 = 517
    X23 = 517
    ADDED_PACKAGE_OWNER = 518
    X24 = 518
    X25 = 518
    SKINWEIGHT_PROFILE_DATA_LAYOUT_CHANGES = 519
    NON_OUTER_PACKAGE_IMPORT = 520
    X26 = 522
    X27 = 522

class COMPRESS(IntEnum):
    ZLIB = 1
    LZO = 2
    LZX = 4
    XXX = 8
    FIND = 0xFF
    LZ4 = 0xFE
    OODLE = 0xFD

    @classmethod
    def _missing_(cls, value):
        obj = int.__new__(cls, int(value))
        obj._name_ = str(int(value))
        obj._value_ = int(value)
        return obj

setattr(COMPRESS, 'None', COMPRESS(-1))
COMPRESS.LZO_ENC_BNS = COMPRESS.XXX
COMPRESS.Custom = COMPRESS.LZX

TAG = 0x9E2A83C1
TAG_REV = 0xC1832A9E
PKG_Cooked = 0x00000008
PKG_StoreCompressed = 0x02000000
PKG_UnversionedProperties = 0x00002000
PKG_FilterEditorOnly = 0x80000000
GAME_ENGINE = 0xFFF0000
LATEST_UE4_VERSION = 27
PACKAGE_V2 = 100
PACKAGE_V3 = 180

def GAME_UE4(x: int) -> int:
    return int(Game.UE4_BASE) + (x << 4)

def GAME_UE4_GET_MINOR(x) -> int:
    return (int(x) - int(Game.UE4_BASE)) >> 4

GListOfGames = (
    ('Unreal engine 1', 'ue1', Game.UE1),
    ('Unreal 1', None, Game.UE1),
    ('Unreal Tournament 1 (UT99)', None, Game.UE1),
    ('The Wheel of Time', None, Game.UE1),
    ('DeusEx', None, Game.UE1),
    ('Rune', None, Game.UE1),
    ('Undying', 'undying', Game.Undying),
    ('Unreal engine 2', 'ue2', Game.UE2),
    ('Unreal Tournament 2003,2004', 'ut2', Game.UT2),
    ('Unreal Championship', 'uc1', Game.UC1),
    ('Splinter Cell 1-4', 'scell', Game.SplinterCell),
    ('Splinter Cell: Conviction', 'scconv', Game.SplinterCellConv),
    ('Lineage 2', 'l2', Game.Lineage2),
    ('Land of Chaos Online (LOCO)', 'loco', Game.Loco),
    ('Battle Territory Online', 'bterr', Game.BattleTerr),
    ('Star Wars: Republic Commando', 'swrc', Game.RepCommando),
    ('XIII', 'xiii', Game.XIII),
    ('UE2Runtime', None, Game.UE2),
    ('Tribes: Vengeance', 't3', Game.Tribes3),
    ('SWAT 4', 'swat4', Game.Swat4),
    ('Bioshock, Bioshock 2', 'bio', Game.Bioshock),
    ('Ragnarok Online 2', 'rag2', Game.Ragnarok2),
    ('Exteel', 'extl', Game.Exteel),
    ("America's Army 2", 'aa2', Game.AA2),
    ('Vanguard: Saga of Heroes', 'vang', Game.Vanguard),
    ('Echo of Soul', 'eos', Game.EOS),
    ('Killing Floor', None, Game.UE2),
    ('Unreal Championship 2: The Liandri Conflict', 'uc2', Game.UC2),
    ('Unreal engine 3', 'ue3', Game.UE3),
    ('Unreal Tournament 3', None, Game.UE3),
    ('Gears of War', None, Game.UE3),
    ('Gears of War: Ultimate', 'gowu', Game.GoWU),
    ('Bulletstorm', 'bs', Game.Bulletstorm),
    ('EndWar', 'endwar', Game.EndWar),
    ('Rainbow 6: Vegas 2', 'r6v2', Game.R6Vegas2),
    ('Mass Effect', 'mass', Game.MassEffect),
    ('Mass Effect 2', 'mass2', Game.MassEffect2),
    ('Mass Effect 3', 'mass3', Game.MassEffect3),
    ('Mass Effect Legendary Edition', 'massl', Game.MassEffectLE),
    ('BlackSite: Area 51', 'a51', Game.A51),
    ('Mortal Kombat vs. DC Universe', 'mk', Game.MK),
    ('Mortal Kombat', 'mk', Game.MK),
    ('Injustice: Gods Among Us', 'mk', Game.MK),
    ('Mortal Kombat Center', 'mk', Game.MK),
    ('Turok', 'turok', Game.Turok),
    ('Fury', 'fury', Game.Fury),
    ('TNA iMPACT!', 'tna', Game.TNA),
    ('WWE All Stars', 'tna', Game.TNA),
    ('Stranglehold', 'strang', Game.Strangle),
    ('Army of Two', 'ao2', Game.ArmyOf2),
    ('Destroy All Humans', 'doh', Game.DOH),
    ('Huxley', 'huxley', Game.Huxley),
    ('The Last Remnant', 'tlr', Game.TLR),
    ("Mirror's Edge", 'medge', Game.MirrorEdge),
    ('Center-Men Origins: Wolverine', 'xmen', Game.XMen),
    ('Magna Carta 2', 'mcarta', Game.MagnaCarta),
    ('Batman: Arkham Asylum', 'batman', Game.Batman),
    ('Batman: Arkham City', 'batman2', Game.Batman2),
    ('Batman: Arkham Origins', 'batman3', Game.Batman3),
    ('Batman: Arkham Knight', 'batman4', Game.Batman4),
    ('Crime Craft', 'crime', Game.CrimeCraft),
    ('AVA Online', 'ava', Game.AVA),
    ('Frontlines: Fuel of War', 'frontl', Game.Frontlines),
    ('Homefront', 'frontl', Game.Frontlines),
    ('50 Cent: Blood on the Sand', '50cent', Game.X50Cent),
    ('Borderlands', 'border', Game.Borderlands),
    ('Borderlands 2', 'border', Game.Borderlands),
    ("Brothers in Arms: Hell's Highway", 'border', Game.Borderlands),
    ('Aliens: Colonial Marines', 'acm', Game.AliensCM),
    ('Dark Void', 'darkv', Game.DarkVoid),
    ("Legendary: Pandora's Box", 'leg', Game.Legendary),
    ('TERA: The Exiled Realm of Arborea', 'tera', Game.Tera),
    ('Blade & Soul', 'bns', Game.BladeNSoul),
    ('Alpha Protocol', 'alpha', Game.AlphaProtocol),
    ('All Points Bulletin', 'apb', Game.APB),
    ('The Bourne Conspiracy', 'trans', Game.Transformers),
    ('Transformers: War for Cybertron', 'trans', Game.Transformers),
    ('Transformers: Dark of the Moon', 'trans', Game.Transformers),
    ('Transformers: Fall of Cybertron', 'trans', Game.Transformers),
    ("America's Army 3", 'aa3', Game.AA3),
    ('Mortal Online', 'mo', Game.MortalOnline),
    ('Enslaved: Odyssey to the West', 'ens', Game.Enslaved),
    ('Medal of Honor: Airborne', 'moha', Game.MOHA),
    ('Medal of Honor 2010', 'moh2010', Game.MOH2010),
    ('Alice: Madness Returns', 'alice', Game.Alice),
    ('Berkanix', 'berk', Game.Berkanix),
    ('Undertow', 'undertow', Game.Undertow),
    ('Singularity', 'sing', Game.Singularity),
    ('Nurien', None, Game.UE3),
    ("Hunted: The Demon's Forge", 'hunt', Game.Hunted),
    ('Dungeons & Dragons: Daggerdale', 'dnd', Game.DND),
    ('Shadows of the Damned', 'shad', Game.ShadowsDamned),
    ('Rise of the Argonauts', 'argo', Game.Argonauts),
    ('Thor: God of Thunder', 'argo', Game.Argonauts),
    ('Gunslayer Legend', 'gunsl', Game.GunLegend),
    ('Special Force 2', 'sf2', Game.SpecialForce2),
    ('Tribes: Ascend', 't4', Game.Tribes4),
    ('Dishonored', 'dis', Game.Dishonored),
    ('Fable: The Journey', 'fable', Game.Fable),
    ('Fable Anniversary', 'fable', Game.Fable),
    ('DmC: Devil May Cry', 'dmc', Game.DmC),
    ('Hawken', None, Game.UE3),
    ('Passion Leads Army', 'pla', Game.PLA),
    ('Tao Yuan', 'taoyuan', Game.TaoYuan),
    ('Bioshock Infinite', 'bio3', Game.Bioshock3),
    ('Remember Me', 'rem', Game.RememberMe),
    ('Life is Strange', 'rem', Game.RememberMe),
    ('Marvel Heroes', 'mh', Game.MarvelHeroes),
    ('Lost Planet 3', 'lp3', Game.LostPlanet3),
    ('Yaiba: Ninja Gaiden Width', 'lp3', Game.LostPlanet3),
    ('The Bureau: XCOM Declassified', 'xcom', Game.XcomB),
    ('XCOM 2', 'xcom2', Game.Xcom2),
    ('Thief', 'thief4', Game.Thief4),
    ('Murdered: Soul Suspect', 'murd', Game.Murdered),
    ('Seal of Vajra', 'sov', Game.SOV),
    ('The Vanishing of Ethan Carter', 'vec', Game.VEC),
    ('Dust 514', 'dust514', Game.Dust514),
    ('Guilty Gear Xrd', 'guilty', Game.Guilty),
    ('Dungeon Defenders', 'dundef', Game.DunDef),
    ('Gigantic', 'gigantic', Game.Gigantic),
    ('Metro Conflict', 'metroconf', Game.MetroConflict),
    ('SMITE', 'smite', Game.Smite),
    ("Devil's Third", 'dev3rd', Game.DevilsThird),
    ('Rocket League', 'rocketleague', Game.RocketLeague),
    ('GRAV', 'grav', Game.GRAV),
    (f'Unreal engine 4.0-4.{LATEST_UE4_VERSION}', f'ue4.[0-{LATEST_UE4_VERSION}]', GAME_UE4(LATEST_UE4_VERSION + 1)),
    ('Unreal engine 4.25 Plus', 'ue4.25+', Game.UE4_25_Plus),
    ('Gears of War 4', 'gears4', Game.Gears4),
    ('Days Gone', 'daysgone', Game.DaysGone),
    ('Ark: Survival Evolved', 'ark', Game.Ark),
    ('Tekken 7', 'tekken7', Game.Tekken7),
    ('Lawbreakers', 'lawbr', Game.Lawbreakers),
    ('State of Decay 2', 'sod2', Game.StateOfDecay2),
    ('Dauntless', 'dauntless', Game.Dauntless),
    ('Paragon', 'paragon', Game.Paragon),
    ('Unreal Tournament 4', 'ut4', Game.UT4),
    ('Heroes of Incredible Tales', 'hit', Game.HIT),
    ('New Gundam Breaker', 'ngb', Game.NGB),
    ('Life is Strange 2', 'lis2', Game.LIS2),
    ('Ascendant One', 'asc1', Game.AscOne),
    ('Borderlands 3', 'border3', Game.Borderlands3),
    ('Kingdom Hearts 3', 'kh3', Game.KH3),
    ('Star Wars Jedi: Fallen Order', 'jedi', Game.Jedi),
    ('Fable Legends', 'fablel', Game.FableLegends),
    ('Sea of Thieves', 'sot', Game.SeaOfThieves),
)

OVERRIDE_ME1_LVER = 90
OVERRIDE_TRANSFORMERS3 = 566
OVERRIDE_DUNDEF_VER = 685
OVERRIDE_SF2_VER = 700
OVERRIDE_SF2_VER2 = 710
OVERRIDE_LIS_VER = 832

ueVersions = (
    (Game.Lawbreakers, int(VERUE4.X14)),
    (Game.DaysGone, 499),
    (Game.EndWar, 224),
    (Game.Tera, 568),
    (Game.Hunted, 708),
    (Game.DND, 673),
    (Game.GoWJ, 828),
    (Game.GoWU, 614),
)

ue4Versions = (
    int(VERUE4.X0), int(VERUE4.X1), int(VERUE4.X2), int(VERUE4.X3), int(VERUE4.X4),
    int(VERUE4.X5), int(VERUE4.X6), int(VERUE4.X7), int(VERUE4.X8), int(VERUE4.X9),
    int(VERUE4.X10), int(VERUE4.X11), int(VERUE4.X12), int(VERUE4.X13), int(VERUE4.X14),
    int(VERUE4.X15), int(VERUE4.X16), int(VERUE4.X17), int(VERUE4.X18), int(VERUE4.X19),
    int(VERUE4.X20), int(VERUE4.X21), int(VERUE4.X22), int(VERUE4.X23), int(VERUE4.X24),
    int(VERUE4.X25), int(VERUE4.X26), int(VERUE4.X27),
)

def detectGame(self):
    from gamex.families.Epic.formats.core.uPackage import UPackage
    if UPackage.GForcePlatform != Platform.UNKNOWN: self.platform = UPackage.GForcePlatform
    if UPackage.GForceGame != Game.UNKNOWN:
        self.setGame(UPackage.GForceGame)
        return
    if self.game == Game.Lineage2:
        if self.arLicenseeVer >= 1000: self.setGame(Game.Exteel)
        return
    elif self.game == Game.UE4_BASE:
        if self.arVer == 415 and self.arLicenseeVer == 17: self.setGame(Game.FableLegends)
        self.checkGameCollision()
        return
    if self.game != Game.UNKNOWN: return
    if (((self.arVer >= 117 and self.arVer <= 119) and (self.arLicenseeVer >= 25 and self.arLicenseeVer <= 27)) or
            (self.arVer == 120 and (self.arLicenseeVer == 27 or self.arLicenseeVer == 28)) or
            ((self.arVer >= 121 and self.arVer <= 128) and self.arLicenseeVer == 29)): self.setGame(Game.UT2)
    if self.arVer == 119 and self.arLicenseeVer == 0x9127: self.setGame(Game.Pariah)
    if self.arVer == 119 and (self.arLicenseeVer == 28 or self.arLicenseeVer == 30): self.setGame(Game.UC1)
    if self.arVer == 151 and (self.arLicenseeVer == 0 or self.arLicenseeVer == 1): self.setGame(Game.UC2)
    if (self.arVer >= 131 and self.arVer <= 134) and self.arLicenseeVer == 29: self.setGame(Game.Loco)
    if ((self.arVer == 100 and (self.arLicenseeVer >= 9 and self.arLicenseeVer <= 17)) or
            (self.arVer == 102 and (self.arLicenseeVer >= 29 and self.arLicenseeVer <= 28))): self.setGame(Game.SplinterCell)
    if self.arLicenseeVer == 1 and ((self.arVer >= 133 and self.arVer <= 148) or (self.arVer >= 154 and self.arVer <= 159)): self.setGame(Game.RepCommando)
    if (((self.arVer == 129 or self.arVer == 130) and (self.arLicenseeVer >= 0x17 and self.arLicenseeVer <= 0x1B)) or
            ((self.arVer == 123) and (self.arLicenseeVer >= 3 and self.arLicenseeVer <= 0xF)) or
            ((self.arVer == 126) and (self.arLicenseeVer >= 0x12 and self.arLicenseeVer <= 0x17))): self.setGame(Game.Tribes3)
    if ((self.arVer == 141 and (self.arLicenseeVer == 56 or self.arLicenseeVer == 57)) or
            (self.arVer == 142 and self.arLicenseeVer == 56) or
            (self.arVer == 143 and self.arLicenseeVer == 59)): self.setGame(Game.Bioshock)
    if self.arVer == 241 and self.arLicenseeVer == 71: self.setGame(Game.R6Vegas2)
    # if self.arVer == 329 and self.arLicenseeVer == 0: self.setGame(Game.EndWar)
    if self.arVer == 375 and self.arLicenseeVer == 25: self.setGame(Game.Strangle)
    if self.arVer == 377 and self.arLicenseeVer == 25: self.setGame(Game.A51)
    if self.arVer == 390 and self.arLicenseeVer == 32: self.setGame(Game.Wheelman)
    if self.arVer == 407 and (self.arLicenseeVer == 26 or self.arLicenseeVer == 36): self.setGame(Game.Fury)
    if self.arVer == 421 and self.arLicenseeVer == 11: self.setGame(Game.MOHA)
    # if self.arVer == 435 and self.arLicenseeVer == 0: self.setGame(Game.Undertow)
    if self.arVer == 446 and self.arLicenseeVer == 25: self.setGame(Game.MagnaCarta)
    if self.arVer == 451 and (self.arLicenseeVer >= 52 or self.arLicenseeVer <= 53): self.setGame(Game.AVA)
    if self.arVer == 455 and self.arLicenseeVer == 90: self.setGame(Game.DOH)
    if self.arVer == 507 and self.arLicenseeVer == 11: self.setGame(Game.TLR)
    if self.arVer == 536 and self.arLicenseeVer == 43: self.setGame(Game.MirrorEdge)
    if self.arVer == 538 and self.arLicenseeVer == 73: self.setGame(Game.X50Cent)
    if self.arVer == 539 and (self.arLicenseeVer == 43 or self.arLicenseeVer == 47): self.setGame(Game.Argonauts)
    if self.arVer == 539 and self.arLicenseeVer == 91: self.setGame(Game.AlphaProtocol)
    if self.arVer == 547 and (self.arLicenseeVer == 31 or self.arLicenseeVer == 32): self.setGame(Game.APB)
    if self.arVer == 567 and self.arLicenseeVer == 39: self.setGame(Game.Legendary)
    # if self.arVer == 568 and self.arLicenseeVer == 0: self.setGame(Game.AA3)
    if self.arVer == 568 and self.arLicenseeVer == 101: self.setGame(Game.XMen)
    if self.arVer == 576 and self.arLicenseeVer == 5: self.setGame(Game.CrimeCraft)
    if self.arVer == 576 and self.arLicenseeVer == 21: self.setGame(Game.Batman)
    if self.arVer == 576 and (self.arLicenseeVer == 61 or self.arLicenseeVer == 66): self.setGame(Game.DarkVoid)
    if self.arVer == 581 and self.arLicenseeVer == 58: self.setGame(Game.MOH2010)
    if self.arVer == 584 and self.arLicenseeVer == 126: self.setGame(Game.Singularity)
    if self.arVer == 648 and self.arLicenseeVer == 3: self.setGame(Game.Tron)
    if self.arVer == 648 and self.arLicenseeVer == 6405: self.setGame(Game.DCUniverse)
    if self.arVer == 673 and self.arLicenseeVer == 2: self.setGame(Game.Enslaved)
    if self.arVer == 678 and self.arLicenseeVer == 32771: self.setGame(Game.MortalOnline)
    if self.arVer == 690 and self.arLicenseeVer == 0: self.setGame(Game.Alice)
    if self.arVer == 706 and self.arLicenseeVer == 28: self.setGame(Game.ShadowsDamned)
    if self.arVer == 708 and self.arLicenseeVer == 35: self.setGame(Game.Dust514)
    if self.arVer == 721 and self.arLicenseeVer == 148: self.setGame(Game.Thief4)
    if self.arVer == 727 and self.arLicenseeVer == 75: self.setGame(Game.Bioshock3)
    if self.arVer == 742 and self.arLicenseeVer == 29: self.setGame(Game.Bulletstorm)
    if self.arVer == 787 and self.arLicenseeVer == 47: self.setGame(Game.AliensCM)
    if self.arVer == 801 and self.arLicenseeVer == 30: self.setGame(Game.Dishonored)
    if self.arVer == 805 and self.arLicenseeVer == 2: self.setGame(Game.Tribes4)
    if self.arVer == 805 and self.arLicenseeVer == 101: self.setGame(Game.Batman2)
    if (self.arVer == 806 or self.arVer == 807) and (self.arLicenseeVer == 103 or self.arLicenseeVer == 137 or self.arLicenseeVer == 138): self.setGame(Game.Batman3)
    if self.arVer == 863 and self.arLicenseeVer == 32995: self.setGame(Game.Batman4)
    if self.arVer == 845 and self.arLicenseeVer == 4: self.setGame(Game.DmC)
    if self.arVer == 845 and (self.arLicenseeVer >= 101 and self.arLicenseeVer <= 107): self.setGame(Game.Xcom2)
    if self.arVer == 849 and self.arLicenseeVer == 32795: self.setGame(Game.XcomB)
    if (self.arVer == 850 or self.arVer == 860) and (self.arLicenseeVer == 1017 or self.arLicenseeVer == 26985): self.setGame(Game.Fable)
    if self.arVer == 860 and self.arLicenseeVer == 93: self.setGame(Game.Murdered)
    if self.arVer == 860 and (self.arLicenseeVer == 97 or self.arLicenseeVer == 98): self.setGame(Game.LostPlanet3)
    if self.arVer == 868 and self.arLicenseeVer == 2: self.setGame(Game.Guilty)
    if self.arVer == 868 and (self.arLicenseeVer >= 18 and self.arLicenseeVer <= 22): self.setGame(Game.RocketLeague)
    if self.arVer == 904 and (self.arLicenseeVer == 9 or self.arLicenseeVer == 14): self.setGame(Game.SpecialForce2)
    if ((self.arVer == 374 and self.arLicenseeVer == 16) or
            (self.arVer == 375 and self.arLicenseeVer == 19) or
            (self.arVer == 392 and self.arLicenseeVer == 23) or
            (self.arVer == 393 and (self.arLicenseeVer >= 27 and self.arLicenseeVer <= 61))): self.setGame(Game.Turok)
    if ((self.arVer == 380 and self.arLicenseeVer == 35) or
            (self.arVer == 398 and self.arLicenseeVer == 37)): self.setGame(Game.TNA)
    if ((self.arVer == 391 and self.arLicenseeVer == 92) or
            (self.arVer == 491 and self.arLicenseeVer == 1008)): self.setGame(Game.MassEffect)
    if self.arVer == 512 and self.arLicenseeVer == 130: self.setGame(Game.MassEffect2)
    if self.arVer == 684 and (self.arLicenseeVer == 185 or self.arLicenseeVer == 194): self.setGame(Game.MassEffect3)
    if ((self.arVer == 684 and self.arLicenseeVer == 171) or
            (self.arVer == 684 and self.arLicenseeVer == 168) or
            (self.arVer == 685 and self.arLicenseeVer == 205)):
        self.setGame(Game.MassEffectLE)
        UPackage.GForceGame = Game.MassEffectLE
    if ((self.arVer == 402 and self.arLicenseeVer == 30) or
            (self.arVer == 472 and self.arLicenseeVer == 46) or
            (self.arVer == 573 and self.arLicenseeVer == 49) or
            (self.arVer == 677 and self.arLicenseeVer == 157)): self.setGame(Game.MK)
    if ((self.arVer == 402 and (self.arLicenseeVer == 0 or self.arLicenseeVer == 10)) or
            (self.arVer == 491 and (self.arLicenseeVer >= 13 and self.arLicenseeVer <= 16)) or
            (self.arVer == 496 and (self.arLicenseeVer >= 16 and self.arLicenseeVer <= 23))): self.setGame(Game.Huxley)
    if ((self.arVer == 433 and self.arLicenseeVer == 52) or
            (self.arVer == 576 and self.arLicenseeVer == 100)): self.setGame(Game.Frontlines)
    if ((self.arVer == 445 and self.arLicenseeVer == 79) or
            (self.arVer == 482 and self.arLicenseeVer == 222) or
            (self.arVer == 483 and self.arLicenseeVer == 4317)): self.setGame(Game.ArmyOf2)
    if ((self.arVer == 511 and self.arLicenseeVer == 39) or
            (self.arVer == 511 and self.arLicenseeVer == 145) or
            (self.arVer == 511 and self.arLicenseeVer == 144) or
            (self.arVer == 537 and self.arLicenseeVer == 174) or
            (self.arVer == 846 and self.arLicenseeVer == 181)): self.setGame(Game.Transformers)
    if ((self.arVer == 512 and self.arLicenseeVer == 35) or
            (self.arVer == 584 and (self.arLicenseeVer == 57 or self.arLicenseeVer == 58)) or
            (self.arVer == 832 and self.arLicenseeVer == 46)): self.setGame(Game.Borderlands)
    if ((self.arVer == 568 and (self.arLicenseeVer >= 9 and self.arLicenseeVer <= 10)) or
            (self.arVer == 610 and (self.arLicenseeVer >= 13 and self.arLicenseeVer <= 14))): self.setGame(Game.Tera)
    if (self.arVer == 832 or self.arVer == 893) and self.arLicenseeVer == 21: self.setGame(Game.RememberMe)
    if self.arVer == 835 and self.arLicenseeVer == 56:
        self.setGame(Game.GoWU)
        UPackage.GForceGame = Game.GoWU
    if self.arVer == 867 and self.arLicenseeVer == 9: self.setGame(Game.Gigantic)
    self.checkGameCollision()
    if self.game == Game.UNKNOWN:
        if self.arVer < PACKAGE_V2: self.setGame(Game.UE1)
        elif self.arVer < PACKAGE_V3: self.setGame(Game.UE2)
        else: self.setGame(Game.UE3)

def overrideVersion(self):
    from gamex.families.Epic.formats.core.uPackage import UPackage
    if UPackage.GForcePackageVersion != 0:
        self.arVer = UPackage.GForcePackageVersion
        return
    oldVer = self.arVer
    oldLVer = self.arLicenseeVer
    hit = False
    for i in range(len(ueVersions)):
        if ueVersions[i][0] == self.game:
            self.arVer = ueVersions[i][1]
            hit = True
            break
    if not hit:
        if self.game >= GAME_UE4(0) and self.game < GAME_UE4(LATEST_UE4_VERSION + 1) and self.arVer == 0:
            self.arVer = ue4Versions[GAME_UE4_GET_MINOR(self.game)]
            return
        elif self.game == Game.UE4_BASE and self.arVer != 0:
            for i in range(len(ue4Versions) - 1, -1, -1):
                if self.arVer >= ue4Versions[i]:
                    self.setGame(GAME_UE4(i))
                    break
            return
        if self.game == Game.MassEffect: self.arLicenseeVer = OVERRIDE_ME1_LVER
        elif self.game == Game.Transformers and self.arLicenseeVer >= 181: self.arVer = OVERRIDE_TRANSFORMERS3
        elif self.game == Game.SpecialForce2:
            if self.arLicenseeVer >= 14: self.arVer = OVERRIDE_SF2_VER2
            elif self.arLicenseeVer == 9: self.arVer = OVERRIDE_SF2_VER
        elif self.game == Game.RememberMe:
            if self.arVer > 832: self.arVer = OVERRIDE_LIS_VER
        elif self.game == Game.DunDef:
            if self.arVer >= 686: self.arVer = OVERRIDE_DUNDEF_VER
    if (self.arVer != oldVer or self.arLicenseeVer != oldLVer) and self.game < Game.UE4_BASE:
        print(f'Overridden version {oldVer}/{oldLVer} -> {self.arVer}/{self.arLicenseeVer}')

class FName:
    def __init__(self, value, ar=None):
        self.index = 0
        self.extraIndex = 0
        if ar is None:
            self.str = value
            return
        r = value
        if ar.game == Game.Bioshock:
            self.index = readCompactIndex(r, ar)
            self.extraIndex = r.readInt32()
            name = ar.getName(self.index)
            self.str = name if self.extraIndex == 0 else f'{name}{self.extraIndex - 1}'
            return
        elif ar.engine == Game.UE2X and ar.arVer >= 145: self.index = r.readInt32()
        elif ar.game == Game.SplinterCellConv and ar.arVer >= 64: self.index = r.readInt32()
        elif ar.engine >= Game.UE3:
            self.index = r.readInt32()
            if ar.game >= Game.UE4_BASE: self.extraIndex = r.readInt32()
            else:
                if ar.game == Game.R6Vegas2:
                    self.extraIndex = self.index >> 19
                    self.index &= 0x7FFFF
                if ar.arVer >= 343: self.extraIndex = r.readInt32()
        else: self.index = readCompactIndex(r, ar)
        name = ar.getName(self.index)
        self.str = name if self.extraIndex == 0 else f'{name}_{self.extraIndex - 1}'

    def __str__(self): return self.str

def _asInt32(n: int) -> int:
    n &= 0xFFFFFFFF
    return n - 0x100000000 if n >= 0x80000000 else n

def _cShift(value: int, count: int, right: bool) -> int:
    count &= 31
    return value >> count if right else value << count

def ROL8(value: int, count: int) -> int:
    value &= 0xFF
    return (_cShift(value, count, False) | _cShift(value, 8 - count, True)) & 0xFF

def ROR8(value: int, count: int) -> int:
    value &= 0xFF
    return (_cShift(value, count, True) | _cShift(value, 8 - count, False)) & 0xFF

def ROL16(value: int, count: int) -> int:
    value &= 0xFFFF
    return (_cShift(value, count, False) | _cShift(value, 16 - count, True)) & 0xFFFF

def ROR16(value: int, count: int) -> int:
    value &= 0xFFFF
    return (_cShift(value, count, True) | _cShift(value, 16 - count, False)) & 0xFFFF

def ROL32(value: int, count: int) -> int:
    value &= 0xFFFFFFFF
    return (_cShift(value, count, False) | _cShift(value, 32 - count, True)) & 0xFFFFFFFF

def ROR32(value: int, count: int) -> int:
    value &= 0xFFFFFFFF
    return (_cShift(value, count, True) | _cShift(value, 32 - count, False)) & 0xFFFFFFFF

def gameUsesCompactIndex(ar) -> bool:
    if ar.engine >= Game.UE3: return False
    if ar.engine == Game.UE2X and ar.arVer >= 145: return False
    if ar.game == Game.Vanguard and ar.arVer >= 128 and ar.arLicenseeVer >= 25: return False
    return True

def readCompactIndex(r, ar) -> int:
    if ar.engine >= Game.UE3: raise Exception('FCompactIndex is missing in UE3')
    b = r.readByte()
    sign = b & 0x80
    shift = 6
    r2 = b & 0x3F
    if (b & 0x40) != 0:
        while True:
            b = r.readByte()
            r2 = (r2 | ((b & 0x7F) << (shift & 31))) & 0xFFFFFFFF
            shift += 7
            if (b & 0x80) == 0: break
    r2 = _asInt32(r2)
    return _asInt32(-r2) if sign != 0 else r2

def _asciiGetString(b) -> str:
    return ''.join(chr(c) if c < 128 else '?' for c in b)

def readFString(r, ar) -> str:
    if ar.game >= Game.UE3: length = r.readInt32()
    elif ar.game == Game.Bioshock: length = -readCompactIndex(r, ar)
    elif ar.game == Game.Vanguard: length = readCompactIndex(r, ar)
    elif ar.gameUsesFCompactIndex: length = readCompactIndex(r, ar)
    else: length = r.readInt32()
    if length == 0: return ''
    if length > 0:
        b = r.readBytes(length)
        if len(b) != length: raise Exception('Short string')
        n = len(b) - (1 if b[-1] == 0 else 0)
        return _asciiGetString(b[:n])
    length = -length
    chars = [''] * length
    for i in range(length):
        c = r.readUInt16()
        if (c & 0xFF00) != 0: c = ord('$')
        chars[i] = chr(c)
    if ar.game == Game.MassEffect3 and ar.reverseBytes:
        if length < 0 or length + 2 > len(chars):
            raise Exception('Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection.')
        chars[length:length + 2] = reversed(chars[length:length + 2])
    n = len(chars) - (1 if chars[-1] == '\0' else 0)
    return ''.join(chars[:n])

def readArray(r, ar, factory):
    n = readCompactIndex(r, ar) if gameUsesCompactIndex(ar) else r.readInt32()
    if n < 0: raise ValueError('Non-negative number required.')
    items = [None] * n
    for i in range(n): items[i] = factory(r)
    return items

def readMap(r, ar, factory):
    pairs = readArray(r, ar, factory)
    result = {}
    for key, value in pairs:
        if key in result: raise Exception(f'An item with the same key has already been added. Key: {key}')
        result[key] = value
    return result

__all__ = [
    'Game', 'Platform', 'VERUE4', 'COMPRESS', 'TAG', 'TAG_REV',
    'PKG_Cooked', 'PKG_StoreCompressed', 'PKG_UnversionedProperties', 'PKG_FilterEditorOnly',
    'GAME_ENGINE', 'LATEST_UE4_VERSION', 'GAME_UE4', 'GAME_UE4_GET_MINOR', 'PACKAGE_V2', 'PACKAGE_V3',
    'GListOfGames', 'FName', 'detectGame', 'overrideVersion',
    'readCompactIndex', 'readFString', 'readArray', 'readMap',
    'ROL8', 'ROR8', 'ROL16', 'ROR16', 'ROL32', 'ROR32',
]
