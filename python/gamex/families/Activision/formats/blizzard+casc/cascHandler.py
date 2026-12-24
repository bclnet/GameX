from __future__ import annotations
from enum import IntFlag

class LocaleFlags(IntFlag):
    All = 0xFFFFFFFF
    None_ = 0
    Unk1 = 0x1
    enUS = 0x2
    koKR = 0x4
    Unk8 = 0x8
    frFR = 0x10
    deDE = 0x20
    zhCN = 0x40
    esES = 0x80
    zhTW = 0x100
    enGB = 0x200
    enCN = 0x400
    enTW = 0x800
    esMX = 0x1000
    ruRU = 0x2000
    ptBR = 0x4000
    itIT = 0x8000
    ptPT = 0x10000
    enSG = 0x01000000

class BackgroundWorkerEx:
    def ReportProgress(self, percentProgress: int, userState = None) -> None:
        pass

class CascFile:
    Files = {}
    def __init__(self, hash: int, fullName: str):
        self.Hash = hash
        self.FullName = fullName

class CascFolder:
    def __init__(self, name: str):
        self.Files = {}
        self.Folders = {}
        self.Name = name

class CascHandler:
    def __init__(self, config, worker):
        self.config = config
        self.Root = None
        self.Install = None

    @staticmethod
    def OpenStorage(config, worker = None) -> CascHandler:
        return CascHandler.Open(config, worker)

    @staticmethod
    def Open(config, worker) -> CascHandler:
        raise Exception('CASC storage handlers are not ported')

    def FileExists(self, file) -> bool:
        return False

    def OpenFile(self, file):
        raise Exception('CASC storage handlers are not ported')
