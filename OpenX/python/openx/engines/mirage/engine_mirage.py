from __future__ import annotations
from openx.core import Engine, EngineX
from openx.engines.system import SystemSfx
from openx.engines.mirage.gfx.mirage import MirageX

class MirageGfxModel:
    def __init__(self):
        self.materialManager = None

    async def create(self, source, path, static_, materialManager):
        builder = MirageX.buildersByType.get(type(path))
        if builder is None: builder = MirageX.buildersByType.get(type(path).__name__)
        if builder is None: raise Exception(f'No Mirage builder registered for {type(path).__name__}')
        return await builder(source, path, static_, materialManager or self.materialManager)

class MirageEngine(Engine):
    def __init__(self):
        super().__init__('MR', 'Mirage')
        self.caps = EngineX.Caps.Drawing
        self.gfxFactory = staticmethod(lambda: [None, None, None, MirageGfxModel(), None, None])
        self.sfxFactory = staticmethod(lambda: [SystemSfx()])

MirageEngine.this = MirageEngine()
