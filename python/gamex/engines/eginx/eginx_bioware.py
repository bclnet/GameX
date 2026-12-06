from gamex.families.EA.Bioware.engines.wedObjectBuilder import getTexturePaths, toGeometry, toMaterialProp
from gamex.engines.eginx.eginxObjectHolder import EginXObjectHolder

# The EginX runtime is not built yet, so the mesh stays on the holder.

class EginXWedObjectBuilder:
    @staticmethod
    def buildObject(path, isStatic, materialManager):
        for texturePath in getTexturePaths(path):
            if materialManager is not None: _ = texturePath
        mesh = toGeometry(path)
        materials = [toMaterialProp(sub.texture) for sub in mesh.submeshes]
        return EginXObjectHolder('wed', isStatic, mesh, materials, [])
