from gamex.families.EA.Bioware.engines.wedObjectBuilder import getTexturePaths, toGeometry, toMaterialProp
from openx.engines.mirage.gfx.mirage import levelNode

class MirageWedObjectBuilder:
    @staticmethod
    async def buildObject(source, path, isStatic, materialManager):
        if materialManager is not None:
            textureManager = getattr(materialManager, '_textureManager', None)
            if textureManager is not None:
                for texturePath in getTexturePaths(path): textureManager.preload(source, texturePath)
        mesh = toGeometry(path)
        materials = [toMaterialProp(sub.texture) for sub in mesh.submeshes]
        return levelNode('wed', mesh, materials, lambda sub, i: f'tex{sub.page}', isStatic)
