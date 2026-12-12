from __future__ import annotations
import importlib
import os
from openx.core import ISource, IHaveSource
from openx.engines.eginx.gfx import EginX, TestTriRenderer
_danae = importlib.import_module("gamex.families.ZeniMax.formats.arkane+danae.binary")
Binary_Ftl, Binary_Fts = _danae.Binary_Ftl, _danae.Binary_Fts
from gamex.families.Gamebase.formats.gamebryo.binary import Binary_Nif
Binary_Wed = importlib.import_module("gamex.families.EA.formats.bioware+wed.binary").Binary_Wed
from gamex.engines.eginx.eginx_bioware import EginXWedObjectBuilder
from gamex.engines.eginx.eginx_arkane import EginXFtlObjectBuilder
from gamex.engines.eginx.eginx_arkane import EginXFtsObjectBuilder
from gamex.engines.eginx.eginx_gamebryo import EginXNifObjectBuilder

# typedefs
class IOpenGfx: pass
class Renderer: pass

EginX.buildersByType['Binary_Nif'] = EginXNifObjectBuilder.buildObject
EginX.buildersByType[Binary_Nif] = EginXNifObjectBuilder.buildObject
EginX.buildersByType['Binary_Ftl'] = EginXFtlObjectBuilder.buildObject
EginX.buildersByType[Binary_Ftl] = EginXFtlObjectBuilder.buildObject
EginX.buildersByType['Binary_Fts'] = EginXFtsObjectBuilder.buildObject
EginX.buildersByType['Binary_Wed'] = EginXWedObjectBuilder.buildObject
EginX.buildersByType[Binary_Fts] = EginXFtsObjectBuilder.buildObject
EginX.buildersByType[Binary_Wed] = EginXWedObjectBuilder.buildObject

class ObjectRenderer:
    def __init__(self, gfx: list[IOpenGfx], source: ISource, obj: object):
        self.obj = obj
        self.holder = None

    def start(self):
        obj = self.obj
        if obj is None: return
        build = EginX.buildersByType.get(type(obj))
        if build is None: build = EginX.buildersByType.get(type(obj).__name__)
        if build is None: return
        self.holder = build(obj, True, None)

    def update(self, deltaTime: float): pass

# EginXRenderer
class EginXRenderer:
    @staticmethod
    def createRenderer(parent: object, gfx: list[IOpenGfx], source: ISource, obj: object, type: str) -> Renderer:
        if isinstance(obj, IHaveSource): source = obj.source
        match type:
            case 'TestTri': return TestTriRenderer(gfx, source, obj)
            case 'Object' | 'Level': return ObjectRenderer(gfx, source, obj)
            case _: return None
