from gamex.families.ZeniMax.engines.ftlObjectBuilder import getTexturePaths as ftlPaths, groupPositions, toGeometry as ftlGeometry, toMaterialProp as ftlMaterial
from gamex.families.ZeniMax.engines.ftsObjectBuilder import getTexturePaths as ftsPaths, toGeometry as ftsGeometry, toMaterialProp as ftsMaterial
from openx.engines.mirage.gfx.mirage import Node, levelNode

async def _preload(source, manager, paths):
    if manager is None: return
    textureManager = getattr(manager, '_textureManager', None)
    if textureManager is None: return
    for texturePath in paths: textureManager.preload(source, texturePath)

class MirageFtlObjectBuilder:
    @staticmethod
    async def buildObject(source, path, isStatic, materialManager):
        obj = path.obj
        name = obj.file if obj.file else 'ftl'
        await _preload(source, materialManager, ftlPaths(obj))
        mesh = ftlGeometry(obj)
        materials = []
        for sub in mesh.submeshes:
            tex = None
            if obj.textures and sub.texId >= 0 and sub.texId < len(obj.textures): tex = obj.textures[sub.texId]
            materials.append(ftlMaterial(tex))
        node = levelNode(name, mesh, materials, lambda sub, i: f'tex{sub.texId}', isStatic)
        for groupName, _pos in groupPositions(obj):
            node.addChild(groupName if groupName else 'group')
        return node

class MirageFtsObjectBuilder:
    @staticmethod
    async def buildObject(source, path, isStatic, materialManager):
        level = path.level
        await _preload(source, materialManager, ftsPaths(level))
        mesh = ftsGeometry(level)
        materials = []
        textures = getattr(level, 'textures', None)
        for sub in mesh.submeshes:
            tex = None
            if textures and sub.texId >= 0 and sub.texId < len(textures): tex = textures[sub.texId]
            materials.append(ftsMaterial(tex, sub.type))
        return levelNode('fts', mesh, materials, lambda sub, i: f'tex{sub.texId}', isStatic)
