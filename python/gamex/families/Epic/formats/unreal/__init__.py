from __future__ import annotations
import os
from gamex import FileSource, IHaveMetaInfo, MetaContent, MetaInfo
from gamex.families.Epic.formats.core.uPackage import UPackage

# Binary_UAsset. UE4 name and export tables stay empty because serializeSummary4 and loadNames4 are empty.
class Binary_UAsset(IHaveMetaInfo):
    @staticmethod
    async def factory(r, f: FileSource, s): return Binary_UAsset(UPackage(r, f.path, s.game).describe())

    def __init__(self, message: str):
        self.message = message

    def getInfoNodes(self, resource=None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self.message))
        ]

# Binary_UBulk. A .uexp, .ubulk, .uptnl, or .ufont companion. The bytes are not a package.
class Binary_UBulk(IHaveMetaInfo):
    @staticmethod
    async def factory(r, f: FileSource, s): return Binary_UBulk(f.fileSize)

    def __init__(self, size):
        self.message = f'Unreal bulk\nbytes: {size}'

    def getInfoNodes(self, resource=None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Text', name = os.path.basename(file.path), value = self.message))
        ]
