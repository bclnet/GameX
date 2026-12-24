from __future__ import annotations
import os
from enum import IntFlag
import importlib
CascGame = importlib.import_module('gamex.families.Activision.formats.blizzard+casc.cascGame').CascGame
Logger = importlib.import_module('gamex.families.Activision.formats.blizzard+casc.logger').Logger

class LoadFlags(IntFlag):
    All = -1
    None_ = 0
    Download = 1
    Install = 2
    FileIndex = 4

class VerBarConfig:
    def __init__(self):
        self.Data = []
    @property
    def Count(self): return len(self.Data)
    def __getitem__(self, index): return self.Data[index]

    @staticmethod
    def ReadVerBarConfig(stream) -> VerBarConfig:
        text = stream.read()
        if isinstance(text, bytes): text = text.decode('utf-8', 'replace')
        result = VerBarConfig()
        lineNum = 0
        fields = None
        for line in text.splitlines():
            if not line.strip() or line.startswith('#'): continue
            tokens = line.split('|')
            if lineNum == 0:
                fields = [t.split('!')[0].replace(' ', '') for t in tokens]
            else:
                row = {}
                for i, tok in enumerate(tokens):
                    row[fields[i]] = tok
                result.Data.append(row)
            lineNum += 1
        return result

class KeyValueConfig:
    def __init__(self):
        self.m_data = {}
    def __getitem__(self, key): return self.m_data.get(key)
    @property
    def Values(self): return self.m_data

    @staticmethod
    def ReadKeyValueConfig(stream) -> KeyValueConfig:
        text = stream.read()
        if isinstance(text, bytes): text = text.decode('utf-8', 'replace')
        result = KeyValueConfig()
        for line in text.splitlines():
            if not line.strip() or line.startswith('#'): continue
            tokens = [t for t in line.split('=') if t]
            if len(tokens) != 2: raise Exception('KeyValueConfig: tokens.Length != 2')
            values = [v for v in tokens[1].strip().split(' ') if v]
            result.m_data[tokens[0].strip()] = values
        return result

class CascConfig:
    LoadFlags = LoadFlags.FileIndex
    ValidateData = True
    ThrowOnFileNotFound = True
    ThrowOnMissingDecryptionKey = True
    UseWowTVfs = False
    UseOnlineFallbackForMissingFiles = True

    def __init__(self):
        self.CdnConfig = None
        self._Builds = []
        self.BuildInfo = None
        self.CdnsData = None
        self.VersionsData = None
        self.Region = None
        self.GameType = None
        self.OnlineMode = False
        self.BasePath = None
        self.Product = None
        self.ActiveBuild = 0

    @staticmethod
    def LoadOnlineStorageConfig(product: str, region: str, useCurrentBuild: bool = False, loggerOptions = None):
        raise Exception('Online CASC storage is not used by CascContext.Read')

    @staticmethod
    def LoadLocalStorageConfig(basePath: str, product: str, loggerOptions = None) -> CascConfig:
        if basePath is None: raise Exception('basePath')
        if product is None: raise Exception('product')
        buildInfoPath = os.path.join(basePath, '.build.info')
        if not os.path.isfile(buildInfoPath): raise Exception('Local mode not supported for this game!')
        Logger.Init(loggerOptions)
        config = CascConfig()
        config.OnlineMode = False
        config.BasePath = basePath
        config.Product = product
        with open(buildInfoPath, 'rb') as buildInfoStream:
            config.BuildInfo = VerBarConfig.ReadVerBarConfig(buildInfoStream)
        if not CascConfig.HasConfigVariable(config.BuildInfo, 'Product'):
            detectedGameType = CascGame.DetectLocalGame(basePath, product, config.GetBuildInfoVariable('BuildKey'))
            if detectedGameType is not None: gameType = detectedGameType
            else: raise Exception(f'No product {product} found at {basePath}')
        else:
            productUid = config.GetBuildInfoVariable('Product')
            if productUid is None: raise Exception(f'No product {product} found at {basePath}')
            gameType = CascGame.DetectGameByUid(product)
        config.GameType = gameType
        dataFolder = CascGame.GetDataFolder(config.GameType)
        config.ActiveBuild = 0
        config._Builds = []
        if os.path.isfile('fakebuildconfig'):
            with open('fakebuildconfig', 'rb') as stream:
                config._Builds.append(KeyValueConfig.ReadKeyValueConfig(stream))
        elif os.path.isfile('fakebuildconfighash'):
            buildKey = open('fakebuildconfighash', 'r', encoding='utf-8').read()
            buildCfgPath = os.path.join(basePath, dataFolder, 'config', buildKey[:2], buildKey[2:4], buildKey)
            with open(buildCfgPath, 'rb') as stream:
                config._Builds.append(KeyValueConfig.ReadKeyValueConfig(stream))
        else:
            buildKey = config.GetBuildInfoVariable('BuildKey')
            buildCfgPath = os.path.join(basePath, dataFolder, 'config', buildKey[:2], buildKey[2:4], buildKey)
            with open(buildCfgPath, 'rb') as stream:
                config._Builds.append(KeyValueConfig.ReadKeyValueConfig(stream))
        if os.path.isfile('fakecdnconfig'):
            with open('fakecdnconfig', 'rb') as stream:
                config.CdnConfig = KeyValueConfig.ReadKeyValueConfig(stream)
        elif os.path.isfile('fakecdnconfighash'):
            cdnKey = open('fakecdnconfighash', 'r', encoding='utf-8').read()
            cdnCfgPath = os.path.join(basePath, dataFolder, 'config', cdnKey[:2], cdnKey[2:4], cdnKey)
            with open(cdnCfgPath, 'rb') as stream:
                config.CdnConfig = KeyValueConfig.ReadKeyValueConfig(stream)
        else:
            cdnKey = config.GetBuildInfoVariable('CDNKey')
            cdnCfgPath = os.path.join(basePath, dataFolder, 'config', cdnKey[:2], cdnKey[2:4], cdnKey)
            with open(cdnCfgPath, 'rb') as stream:
                config.CdnConfig = KeyValueConfig.ReadKeyValueConfig(stream)
        return config

    def GetBuildInfoVariable(self, varName: str) -> str: return CascConfig.GetConfigVariable(self.BuildInfo, 'Product', self.Product, varName)
    def GetVersionsVariable(self, varName: str) -> str: return CascConfig.GetConfigVariable(self.VersionsData, 'Region', self.Region, varName)
    def GetCdnsVariable(self, varName: str) -> str: return CascConfig.GetConfigVariable(self.CdnsData, 'Name', self.Region, varName)

    @staticmethod
    def HasConfigVariable(config: VerBarConfig, varName: str) -> bool: return varName in config[0]

    @staticmethod
    def GetConfigVariable(config: VerBarConfig, filterParamName: str, filterParamValue: str, varName: str) -> str:
        if config is None: return None
        if config.Count == 1 or not CascConfig.HasConfigVariable(config, filterParamName):
            return config[0].get(varName)
        for i in range(config.Count):
            cfg = config[i]
            if cfg.get(filterParamName) == filterParamValue and varName in cfg:
                return cfg[varName]
        return None
