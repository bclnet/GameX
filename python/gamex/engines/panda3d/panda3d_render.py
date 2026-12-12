from __future__ import annotations
import importlib
from openx.core import ISource, IHaveSource
from openx.engines.panda3d.gfx import Panda3dX, TestTriRenderer, TextureRenderer, ObjectRenderer, EngineRenderer
from gamex.engines.panda3d.panda3d_gamebryo import Panda3dNifObjectBuilder
from gamex.engines.panda3d.panda3d_arkane import Panda3dFtlObjectBuilder
from gamex.engines.panda3d.panda3d_arkane import Panda3dFtsObjectBuilder
_danae = importlib.import_module("gamex.families.ZeniMax.formats.arkane+danae.binary")
Binary_Ftl, Binary_Fts = _danae.Binary_Ftl, _danae.Binary_Fts
from gamex.families.Gamebase.formats.gamebryo.binary import Binary_Nif
Binary_Wed = importlib.import_module("gamex.families.EA.formats.bioware+wed.binary").Binary_Wed
Binary_BspX = importlib.import_module("gamex.families.ZeniMax_IDTech.formats.id+idtech.binary").Binary_BspX
from gamex.engines.panda3d.panda3d_bioware import Panda3dWedObjectBuilder
from gamex.engines.panda3d.panda3d_id import Panda3dBspObjectBuilder

# typedefs
class IOpenGfx: pass
class Renderer: pass

# Panda3dRenderer
Panda3dX.buildersByType['Binary_Nif'] = Panda3dNifObjectBuilder.buildObject
Panda3dX.buildersByType[Binary_Nif] = Panda3dNifObjectBuilder.buildObject
Panda3dX.buildersByType['Binary_Ftl'] = Panda3dFtlObjectBuilder.buildObject
Panda3dX.buildersByType[Binary_Ftl] = Panda3dFtlObjectBuilder.buildObject
Panda3dX.buildersByType['Binary_Fts'] = Panda3dFtsObjectBuilder.buildObject
Panda3dX.buildersByType['Binary_Wed'] = Panda3dWedObjectBuilder.buildObject
Panda3dX.buildersByType[Binary_Fts] = Panda3dFtsObjectBuilder.buildObject
Panda3dX.buildersByType[Binary_Wed] = Panda3dWedObjectBuilder.buildObject
Panda3dX.buildersByType['Binary_BspX'] = Panda3dBspObjectBuilder.buildObject
Panda3dX.buildersByType[Binary_BspX] = Panda3dBspObjectBuilder.buildObject

class Panda3dRenderer:
    @staticmethod
    def createRenderer(parent: object, gfx: list[IOpenGfx], source: ISource, obj: object, type: str) -> Renderer:
        if isinstance(obj, IHaveSource): source = obj.source
        match type:
            case 'TestTri': return TestTriRenderer(gfx, source, obj)
            case 'Texture' | 'VideoTexture': return TextureRenderer(gfx, source, obj)
            case 'Object' | 'Level': return ObjectRenderer(gfx, source, obj)
            # case 'Material': return MaterialRenderer(gfx, source, obj)
            # case 'Particle': return ParticleRenderer(gfx, source, obj)
            case 'Engine': return EngineRenderer(gfx, source, obj)
            # case 'World': return WorldRenderer(gfx, source, obj)
            case _: return None
