from gamex.families.ZeniMax.engines.bspObjectBuilder import getTexturePaths, toGeometry, toMaterialProp
from openx.engines.mirage.gfx.mirage import levelNode

class MirageBspObjectBuilder:
    @staticmethod
    async def buildObject(source, path, isStatic, materialManager):
        if materialManager is not None:
            textureManager = getattr(materialManager, '_textureManager', None)
            if textureManager is not None:
                for texturePath in getTexturePaths(path): textureManager.preload(source, texturePath)
        mesh = toGeometry(path)
        level = getattr(path, 'level', None)
        textures = getattr(level, 'textures', None) if level is not None else None
        materials = []
        for sub in mesh.submeshes:
            tex = None
            if textures is not None and sub.texId >= 0 and sub.texId < len(textures): tex = textures[sub.texId]
            materials.append(toMaterialProp(tex))
        return levelNode('bsp', mesh, materials, lambda sub, i: f'tex{sub.texId}', isStatic)
