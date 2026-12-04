from __future__ import annotations
import os, asyncio
from panda3d.core import *
from openx.core import ISource, log, CellManager
from openx.gfx import GfX, Renderer
from openx.gfx.egin import AABB
from openx.engines.panda3d.gfx.panda3d import Panda3dCellBuilder, Panda3dX
from openx.engines.panda3d.gfx.panda3dopenengine import Panda3dOpenEngine

# typedefs
class Panda3dGfxModel: pass
class GfxShader: pass
class Camera: pass
class Texture: pass
class IOpenGfx: pass

#region TestTriRenderer

# TestTriRenderer
class TestTriRenderer(Renderer):
    def __init__(self, gfx: list[IOpenGfx], source: ISource, obj: object): pass

    def start(self):
        scene = self.scene = base.loader.loadModel('models/environment')
        scene.reparentTo(base.render)
        scene.setScale(0.25, 0.25, 0.25)
        scene.setPos(-8, 42, 0)
        # self.scene = self.loader.loadModel('teapot')
        # self.scene.reparentTo(self.render)

#endregion

#region TextureRenderer

# TextureRenderer
class TextureRenderer(Renderer):
    def __init__(self, gfx: list[IOpenGfx], source: ISource, obj: object):
        self.gfxModel: Panda3dGfxModel = gfx[GfX.XModel]
        self.source: ISource = source
        self.obj: object = obj
        self.boundingBox: AABB = AABB(-1., -1., -1., 1., 1., 1.)
        self.frameDelay: float = 0

    def start(self):
        tex = asyncio.run(self.gfxModel.textureManager.create(self.source, self.obj, None))[0]
        cm = CardMaker('card')
        cm.setFrame(-1, 1, -1, 1)
        # CardMaker builds this card in the XZ plane, facing +Y.
        card = base.render.attachNewNode(cm.generate())
        if tex: card.setTexture(tex)
        card.setTwoSided(True)
        card.setPos(0, 2.4, 0)
        base.disableMouse()
        base.camLens.setFov(50)
        base.camera.setPos(0, 0, 0)
        base.camera.lookAt(0, 2.4, 0)
        base.setBackgroundColor(0.2, 0.3, 0.3, 1)

    def update(self, deltaTime: float) -> None: pass

    # def update(self, deltaTime: float) -> None:
    #     obj: ITextureFrames = self.obj
    #     if not self.gfxModel or not obj or not obj.hasFrames(): return
    #     self.frameDelay += deltaTime
    #     if self.frameDelay <= obj.fps or not obj.nextFrame(): return
    #     self.frameDelay = 0 # reset delay between frames
    #     self.gfxModel.textureManager.reloadTexture(obj)

#endregion

#region ObjectRenderer

# ObjectRenderer
class ObjectRenderer(Renderer):
    def __init__(self, gfx: list[IOpenGfx], source: ISource, obj: object):
        self.gfxModel: OpenGLGfxModel = gfx[GfX.XModel]
        self.source: ISource = source
        self.obj: object = obj

    def start(self) -> None:
        # The object is already parsed. objectManager awaits getAsset again and that returns nothing.
        builder = Panda3dX.buildersByType.get(self.obj.__class__.__name__)
        if builder:
            asyncio.run(builder(self.source, self.obj, True, None))
            return
        asyncio.run(self.gfxModel.objectManager.create(self.source, self.obj, True, None))

    def update(self, deltaTime: float) -> None: pass

#endregion

#region EngineRenderer

# EngineRenderer
class EngineRenderer(Renderer):
    def __init__(self, gfx: list[IOpenGfx], source: ISource, obj: object):
        self.gfx: list[IOpenGfx] = gfx
        self.source: ISource = source
        self.db: ICellDatabase = obj
        self.engine: Panda3dOpenEngine
        # self.playerPrefab: object = None

    def dispose(self) -> None:
        if self.engine: self.engine.dispose()

    def start(self) -> None:
        # log.info(f'db: {self.db}')
        self.engine = Panda3dOpenEngine(lambda queue: CellManager(self.db.query, queue, self.db.query.createCellBuilder(self.db.archive, self.gfx)), False)
        asyncio.run(self.engine.spawnPlayer(self.db))

    def update(self, deltaTime: float) -> None:
        if self.engine: asyncio.run(self.engine.update())

#endregion
