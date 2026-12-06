import importlib
from openx.core import ISource
from openx.gfx.gfx import MaterialManager
_danae = importlib.import_module("gamex.families.ZeniMax.formats.arkane+danae.binary")
Binary_Ftl = _danae.Binary_Ftl
from gamex.families.ZeniMax.engines.ftlObjectBuilder import getTexturePaths as ftlGetTexturePaths, groupPositions, toGeometry as ftlToGeometry, toMaterialProp as ftlToMaterialProp
Binary_Fts = _danae.Binary_Fts
from gamex.families.ZeniMax.engines.ftsObjectBuilder import getTexturePaths as ftsGetTexturePaths, scenePositions, toGeometry as ftsToGeometry, toMaterialProp as ftsToMaterialProp

# An FTL kept as the shared mesh. Danae is Y-up, so positions stay as stored.

class PyEngine3dFtlObject:
    def __init__(self, name: str, isStatic: bool, data, materials, groups):
        self.name = name
        self.isStatic = isStatic
        self.data = data
        self.materials = materials
        self.groups = groups

class PyEngine3dFtlObjectBuilder:
    @staticmethod
    async def buildObject(source: ISource, path: object, isStatic: bool, materialManager: MaterialManager) -> PyEngine3dFtlObject:
        ftl: Binary_Ftl = path
        obj = ftl.obj
        name = obj.file if obj.file else 'ftl'
        paths = ftlGetTexturePaths(obj)
        if materialManager is not None and paths is not None:
            textureManager = materialManager._textureManager
            for texturePath in paths: textureManager.preload(source, texturePath)
        data = ftlToGeometry(obj)
        materials = []
        for sub in data.submeshes:
            tex = None
            if obj.textures and sub.texId >= 0 and sub.texId < len(obj.textures): tex = obj.textures[sub.texId]
            materials.append(ftlToMaterialProp(tex))
        return PyEngine3dFtlObject(name, isStatic, data, materials, groupPositions(obj))

# An FTS level kept as the shared mesh. Danae is Y-up, so positions stay as stored.

class PyEngine3dFtsObject:
    def __init__(self, name: str, isStatic: bool, data, materials, scenes):
        self.name = name
        self.isStatic = isStatic
        self.data = data
        self.materials = materials
        self.scenes = scenes

class PyEngine3dFtsObjectBuilder:
    @staticmethod
    async def buildObject(source: ISource, path: object, isStatic: bool, materialManager: MaterialManager) -> PyEngine3dFtsObject:
        fts: Binary_Fts = path
        level = fts.level
        name = 'fts'
        paths = ftsGetTexturePaths(level)
        if materialManager is not None and paths is not None:
            textureManager = materialManager._textureManager
            for texturePath in paths: textureManager.preload(source, texturePath)
        data = ftsToGeometry(level)
        materials = []
        textures = getattr(level, 'textures', None)
        for sub in data.submeshes:
            tex = None
            if textures and sub.texId >= 0 and sub.texId < len(textures): tex = textures[sub.texId]
            materials.append(ftsToMaterialProp(tex, sub.type))
        return PyEngine3dFtsObject(name, isStatic, data, materials, scenePositions(level))
