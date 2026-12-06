from gamex.families.EA.Bioware.engines.wedObjectBuilder import getTexturePaths, toGeometry, toMaterialProp


class PyEngine3dObject:
    def __init__(self, name, isStatic, data, materials):
        self.name = name
        self.isStatic = isStatic
        self.data = data
        self.materials = materials


class PyEngine3dWedObjectBuilder:
    @staticmethod
    async def buildObject(source, path, isStatic, materialManager):
        if materialManager is not None:
            textureManager = getattr(materialManager, '_textureManager', None)
            if textureManager is not None:
                for texturePath in getTexturePaths(path): textureManager.preload(source, texturePath)
        data = toGeometry(path)
        materials = [toMaterialProp(sub.texture) for sub in data.submeshes]
        return PyEngine3dObject('wed', isStatic, data, materials)
