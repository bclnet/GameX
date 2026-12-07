from __future__ import annotations
import importlib
import asyncio
from openx.core import ISource, IHaveSource
from openx.engines.mirage.gfx.mirage import MirageX
_danae = importlib.import_module("gamex.families.ZeniMax.formats.arkane+danae.binary")
Binary_Ftl, Binary_Fts = _danae.Binary_Ftl, _danae.Binary_Fts
Binary_BspX = importlib.import_module("gamex.families.ZeniMax_IDTech.formats.id+idtech.binary").Binary_BspX
Binary_Wed = importlib.import_module("gamex.families.EA.formats.bioware+wed.binary").Binary_Wed
from gamex.engines.mirage.mirage_arkane import MirageFtlObjectBuilder, MirageFtsObjectBuilder
from gamex.engines.mirage.mirage_id import MirageBspObjectBuilder
from gamex.engines.mirage.mirage_bioware import MirageWedObjectBuilder

MirageX.buildersByType['Binary_Ftl'] = MirageFtlObjectBuilder.buildObject
MirageX.buildersByType[Binary_Ftl] = MirageFtlObjectBuilder.buildObject
MirageX.buildersByType['Binary_Fts'] = MirageFtsObjectBuilder.buildObject
MirageX.buildersByType[Binary_Fts] = MirageFtsObjectBuilder.buildObject
MirageX.buildersByType['Binary_BspX'] = MirageBspObjectBuilder.buildObject
MirageX.buildersByType[Binary_BspX] = MirageBspObjectBuilder.buildObject
MirageX.buildersByType['Binary_Wed'] = MirageWedObjectBuilder.buildObject
MirageX.buildersByType[Binary_Wed] = MirageWedObjectBuilder.buildObject

class IOpenGfx: pass
class Renderer: pass

class ObjectRenderer:
    def __init__(self, gfx, source, obj):
        self.gfx = gfx
        self.source = source
        self.obj = obj
        self.node = None

    def start(self):
        obj = self.obj
        if obj is None: return
        build = MirageX.buildersByType.get(type(obj))
        if build is None: build = MirageX.buildersByType.get(type(obj).__name__)
        if build is None: return
        materialManager = None
        model = self.gfx[3] if self.gfx is not None and len(self.gfx) > 3 else None
        if model is not None: materialManager = getattr(model, 'materialManager', None)
        self.node = asyncio.run(build(self.source, obj, True, materialManager))

class MirageRenderer:
    @staticmethod
    def createRenderer(parent, gfx, source, obj, type):
        if isinstance(obj, IHaveSource): source = obj.source
        if type == 'Object' or type == 'Level' or type == 'Model': return ObjectRenderer(gfx, source, obj)
        return None
