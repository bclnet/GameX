from gamex.families.Bioware.engines.wedObjectBuilder import getTexturePaths, toGeometry, toMaterialProp


class OpenGLObject:
    def __init__(self, name, isStatic, data, materials):
        self.name = name
        self.isStatic = isStatic
        self.data = data
        self.materials = materials

    def drawGl(self):
        from gamex.engines.opengl.opengl_arkane import drawMesh
        drawMesh(self.data)


class OpenGLWedObjectBuilder:
    @staticmethod
    async def buildObject(source, path, isStatic, materialManager):
        if materialManager is not None:
            textureManager = getattr(materialManager, '_textureManager', None)
            if textureManager is not None:
                for texturePath in getTexturePaths(path): textureManager.preload(source, texturePath)
        data = toGeometry(path)
        materials = [toMaterialProp(sub.texture) for sub in data.submeshes]
        return OpenGLObject('wed', isStatic, data, materials)
