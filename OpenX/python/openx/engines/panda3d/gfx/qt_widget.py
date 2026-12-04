import sys, os, numpy as np
from PyQt6.QtCore import Qt, QEvent, QTimer, QElapsedTimer
from PyQt6.QtGui import QWindow
from PyQt6.QtWidgets import QWidget, QVBoxLayout, QHBoxLayout, QPushButton
from openx.core import ISource
from openx.gfx import ITextureSelect, MouseState, KeyboardState
# panda3d
from panda3d.core import loadPrcFileData, WindowProperties #, FrameBufferProperties
from direct.showbase.ShowBase import ShowBase

# typedefs
class Renderer: pass
class EginRenderer: pass
class Camera: pass
class IOpenGfx: pass
class IOpenSfx: pass

#region Panda3dWidget
# https://discourse.panda3d.org/t/panda-in-pyqt/3964/35?page=2

class Panda3dWidget(QWidget, ShowBase):
    renderer: Renderer = None
    id: int = 0

    # Binding

    # gl-debug #t
    def __init__(self, parent: object, tab: object):
        loadPrcFileData('', """
        window-type none
        driver-generate-mipmaps 0
        allow-parent 1
        window-title GameX
        show-frame-rate-meter #f
        """)
        super(QWidget, self).__init__(parent)
        super(ShowBase, self).__init__()
        self.source: ISource = parent.source
        self.source2: object = tab
        self.path: object = parent.path
        self.value: object = tab.value
        self.type: str = tab.type
        # print('win: %s' % base.win.getProperties())
        self.taskMgr.add(self.tick, 'tick')

        # self.disableMouse()
        # self.camera.setPos(0, -10, 0)
        # self.camera.lookAt(0, 0, 0)
        self.onSourceChanged()

    def createRenderer(self) -> Renderer: pass
    
    def onSourceChanged(self) -> None:
        if not self.source or not self.path or not self.value or not self.type: return
        self.renderer = self.createRenderer()
        if self.renderer: self.renderer.start()
        if isinstance(self.value, ITextureSelect): self.value.select(self.id)

    def closeEvent(self, event):
        timer = getattr(self, '_timer', None)
        if timer: timer.stop()
        self.taskMgr.stop()
        self.closeWindow()
        self.destroy()

    # Render

    def showEvent(self, event: QEvent) -> None:
        super().showEvent(event)
        if getattr(self, '_window', False): return
        self._window = True
        wp = WindowProperties()
        wp.setOrigin(0, 0)
        wp.setSize(max(1, self.width()), max(1, self.height()))
        wp.setParentWindow(int(self.winId()))
        if not self.openDefaultWindow(props=wp):
            wp = WindowProperties()
            wp.setSize(max(1, self.width()), max(1, self.height()))
            self.openDefaultWindow(props=wp)
        self._timer = QTimer(self)
        self._timer.timeout.connect(self.taskMgr.step)
        self._timer.start(16)

    def tick(self, task):
        deltaTime = globalClock.getDt()
        update = getattr(self.renderer, 'update', None)
        if update: update(deltaTime)
        return task.cont # Repeat every frame

    def resizeEvent(self, event):
        super().resizeEvent(event)
        win = getattr(self, 'win', None)
        if not win: return
        wp = WindowProperties()
        wp.setSize(max(1, self.width()), max(1, self.height()))
        win.requestProperties(wp)

#endregion
