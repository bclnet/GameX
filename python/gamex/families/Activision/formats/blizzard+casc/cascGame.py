from __future__ import annotations
import os
from enum import Enum

class CascGameType(Enum):
    HotS = 0
    WoW = 1
    D3 = 2
    S2 = 3
    Agent = 4
    Hearthstone = 5
    Overwatch = 6
    Bna = 7
    Client = 8
    S1 = 9
    WC3 = 10
    Destiny2 = 11
    D2R = 12
    Wlby = 13
    Viper = 14
    Odin = 15
    Lazarus = 16
    Fore = 17
    Zeus = 18
    Rtro = 19
    Anbs = 20
    D4 = 21
    DRTL = 22
    DRTL2 = 23
    WC1 = 24
    WC2 = 25
    Gryphon = 26

class CascGame:
    @staticmethod
    def DetectLocalGame(path: str, product: str, buildKey: str):
        for dirpath, _, _ in os.walk(path):
            buildCfgPath = os.path.join(dirpath, buildKey) if buildKey else None
            if buildCfgPath and os.path.isfile(buildCfgPath):
                import importlib
                KeyValueConfig = importlib.import_module('gamex.families.Activision.formats.blizzard+casc.cascConfig').KeyValueConfig
                with open(buildCfgPath, 'rb') as stream:
                    cfg = KeyValueConfig.ReadKeyValueConfig(stream)
                    buildUid = cfg['build-uid'][0]
                    if buildUid != product:
                        return None
                    return CascGame.DetectGameByUid(cfg['build-uid'][0])
        return None

    @staticmethod
    def DetectGameByUid(uid: str) -> CascGameType:
        if uid.startswith('hero'): return CascGameType.HotS
        if uid.startswith('hs'): return CascGameType.Hearthstone
        if uid.startswith('w3'): return CascGameType.WC3
        if uid.startswith('s1'): return CascGameType.S1
        if uid.startswith('s2'): return CascGameType.S2
        if uid.startswith('wow'): return CascGameType.WoW
        if uid.startswith('d3'): return CascGameType.D3
        if uid.startswith('agent'): return CascGameType.Agent
        if uid.startswith('pro'): return CascGameType.Overwatch
        if uid.startswith('bna'): return CascGameType.Bna
        if uid.startswith('clnt'): return CascGameType.Client
        if uid.startswith('dst2'): return CascGameType.Destiny2
        if uid.startswith('osi'): return CascGameType.D2R
        if uid.startswith('wlby'): return CascGameType.Wlby
        if uid.startswith('viper'): return CascGameType.Viper
        if uid.startswith('odin'): return CascGameType.Odin
        if uid.startswith('lazr'): return CascGameType.Lazarus
        if uid.startswith('fore'): return CascGameType.Fore
        if uid.startswith('zeus'): return CascGameType.Zeus
        if uid.startswith('rtro'): return CascGameType.Rtro
        if uid.startswith('anbs'): return CascGameType.Anbs
        if uid.startswith('fenris'): return CascGameType.D4
        if uid.startswith('drtl2'): return CascGameType.DRTL2
        if uid.startswith('drtl'): return CascGameType.DRTL
        if uid.startswith('war1'): return CascGameType.WC1
        if uid.startswith('w2bn'): return CascGameType.WC2
        if uid.startswith('gryphon'): return CascGameType.Gryphon
        raise Exception('Unable to detect game type by uid')

    @staticmethod
    def GetDataFolder(gameType: CascGameType) -> str:
        match gameType:
            case CascGameType.HotS: return 'HeroesData'
            case CascGameType.S2: return 'SC2Data'
            case CascGameType.Hearthstone: return 'Hearthstone_Data'
            case CascGameType.WoW | CascGameType.D3 | CascGameType.D4 | CascGameType.WC3 | CascGameType.D2R: return 'Data'
            case CascGameType.Odin: return 'Data'
            case CascGameType.Overwatch: return 'data/casc'
            case _: raise Exception('GetDataFolder called with unsupported gameType')

    @staticmethod
    def SupportsLocaleSelection(gameType: CascGameType) -> bool:
        return gameType in (CascGameType.D3, CascGameType.WoW, CascGameType.HotS, CascGameType.S2, CascGameType.S1, CascGameType.Overwatch)
