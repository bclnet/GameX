import sys, os, numpy as np
from PyQt6.QtCore import Qt, QEvent, QTimer, QElapsedTimer
from PyQt6.QtGui import QWindow
from PyQt6.QtWidgets import QWidget, QVBoxLayout, QHBoxLayout, QPushButton, QComboBox
from openx.core import ISource
from openx.gfx import ITextureSelect, MouseState, KeyboardState
# opengl
from OpenGL.GL import *
from openx.engines.opengl.gfx.qt_widgetbase import QOpenGLWidget

# typedefs
class Renderer: pass
class EginRenderer: pass
class Camera: pass
class IOpenGfx: pass
class IOpenSfx: pass

#region OpenGLWidget

# OpenGLWidget
class OpenGLWidget(QOpenGLWidget):
    renderer: EginRenderer = None
    id: int = 0

    # Binding

    def __init__(self, parent: object, tab: object, interval: float = 1.0):
        super().__init__(interval)
        self.source: ISource = parent.source
        self.source2: object = tab
        self.path: object = parent.path
        self.value: object = tab.value
        self.type: str = tab.type
        self.cycleBox: QComboBox = None
        
    def createRenderer(self) -> Renderer: pass
    
    def onSourceChanged(self) -> None:
        if not self.source or not self.path or not self.value or not self.type: return
        # A BAM already painted its first real cycle. select(0) would replace that before the upload.
        opening = getattr(self.value, 'cycle', None)
        if isinstance(self.value, ITextureSelect) and opening is None: self.value.select(self.id)
        elif opening is not None: self.id = opening
        self.renderer = self.createRenderer()
        if self.renderer: self.renderer.start()
        self._syncCycles()

    def _syncCycles(self) -> None:
        box = getattr(self, 'cycleBox', None)
        if box is not None:
            box.hide()
            box.deleteLater()
            self.cycleBox = None
        value = self.value
        if not isinstance(value, ITextureSelect): return
        n = getattr(value, 'maxId', 0) or 0
        if n <= 1: return
        names = getattr(value, 'selectNames', None)
        box = QComboBox(self)
        box.blockSignals(True)
        if names:
            for name in names: box.addItem(str(name))
        else:
            for i in range(n): box.addItem(f'Cycle {i}')
        opening = getattr(value, 'cycle', 0) or 0
        if opening < 0 or opening >= box.count(): opening = 0
        box.setCurrentIndex(opening)
        box.blockSignals(False)
        box.move(8, 8)
        box.currentIndexChanged.connect(self._onCycle)
        box.show()
        box.raise_()
        self.cycleBox = box

    def _onCycle(self, index: int) -> None:
        value = self.value
        if index < 0 or not isinstance(value, ITextureSelect): return
        self.id = index
        value.select(index)
        self.viewportChanged = True
        renderer = self.renderer
        gfx = getattr(renderer, 'gfxModel', None)
        manager = getattr(gfx, 'textureManager', None) if gfx is not None else None
        self.makeCurrent()
        try:
            # Reload the cached texture. Recreating the renderer deletes it, and that call used a missing GL name.
            if manager is not None and hasattr(renderer, 'tex'):
                tex, _ = manager.reload(self.source, value, getattr(renderer, 'level', None))
                if tex: renderer.tex = tex
                renderer.frameDelay = 0
            else:
                self.renderer = self.createRenderer()
                if self.renderer: self.renderer.start()
        finally:
            self.doneCurrent()
        self.update()

    # Render

    def initializeGL(self) -> None:
        super().initializeGL()
        self.onSourceChanged()

    def setViewport(self, x: int, y: int, width: int, height: int) -> None:
        p = self.renderer.getViewport((width, height)) or (width, height) if self.renderer else (width, height)
        super().setViewport(x, y, p[0], p[1])

    def render(self, camera: Camera, frameTime: float) -> None:
        if self.renderer: self.renderer.render(camera, frameTime)

    def tick(self) -> None:
        super().tick()
        if self.renderer: self.renderer.update(self.deltaTime)
        self.render(self.camera, 0.0)

    # HandleInput

    def handleInput(self, mouseState: MouseState, keyboardState: KeyboardState) -> None: pass

#endregion
