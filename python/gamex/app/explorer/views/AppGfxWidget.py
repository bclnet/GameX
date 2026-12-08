from PyQt6.QtWidgets import QWidget, QLabel, QVBoxLayout
from openx.core import EngineX
from openx.gfx.egin.egin_render import EginX
from openx.engines.opengl import OpenGLEngine
from openx.engines.vulkan import VulkanEngine
from openx.engines.raylib import RaylibEngine
from openx.engines.bgfx import BgfxEngine
from openx.engines.wgpu import WgpuEngine
from openx.engines.diligent import DiligentEngine
from openx.engines.eginx.gfx.qt_widget import EginXWidget
from openx.engines.opengl.gfx.qt_widget import OpenGLWidget
from openx.engines.vulkan.gfx.qt_widget import VulkanWidget
from openx.engines.panda3d.gfx.qt_widget import Panda3dWidget
from openx.engines.pyengine3d.gfx.qt_widget import PyEngine3dWidget
from openx.engines.pygame.gfx.qt_widget import PygameWidget
from openx.engines.mirage.gfx.qt_widget import MirageWidget
from gamex.engines.eginx import EginXRenderer
from gamex.engines.opengl import OpenGLRenderer
from gamex.engines.vulkan import VulkanRenderer
from gamex.engines.panda3d import Panda3dRenderer
from gamex.engines.pyengine3d import PyEngine3dRenderer
from gamex.engines.pygame import PygameRenderer
from gamex.engines.mirage import MirageRenderer
from gamex.engines.raylib import RaylibRenderer
from gamex.engines.bgfx import BgfxRenderer
from gamex.engines.wgpu import WgpuRenderer
from gamex.engines.diligent import DiligentRenderer

# typedefs
class Renderer: pass

# AppEginXWidget
class AppEginXWidget(EginXWidget):
    def __init__(self, parent: object, tab: object): super().__init__(parent, tab)
    def createRenderer(self) -> Renderer: return EginXRenderer.createRenderer(self, EngineX.gfx, self.source, self.value, self.type)

# AppOpenGLWidget
class AppOpenGLWidget(OpenGLWidget):
    def __init__(self, parent: object, tab: object):
        super().__init__(parent, tab)
        self.host = EginX(OpenGLEngine.this)
    def createRenderer(self) -> Renderer: return OpenGLRenderer.createRenderer(self, EngineX.gfx, self.source, self.value, self.type)

# AppPanda3dWidget
class AppPanda3dWidget(Panda3dWidget):
    def __init__(self, parent: object, tab: object): super().__init__(parent, tab)
    def createRenderer(self) -> Renderer: return Panda3dRenderer.createRenderer(self, EngineX.gfx, self.source, self.value, self.type)

# AppPyEngine3dWidget
class AppPyEngine3dWidget(PyEngine3dWidget):
    def __init__(self, parent: object, tab: object): super().__init__(parent, tab)
    def createRenderer(self) -> Renderer: return PyEngine3dRenderer.createRenderer(self, EngineX.gfx, self.source, self.value, self.type)

# AppPygameWidget
class AppPygameWidget(PygameWidget):
    def __init__(self, parent: object, tab: object): super().__init__(parent, tab)
    def createRenderer(self) -> Renderer: return PygameRenderer.createRenderer(self, EngineX.gfx, self.source, self.value, self.type)

class AppMirageWidget(MirageWidget):
    def __init__(self, parent: object, tab: object): super().__init__(parent, tab)
    def createRenderer(self) -> Renderer: return MirageRenderer.createRenderer(self, EngineX.gfx, self.source, self.value, self.type)

def _meshText(renderer, type_) -> str:
    if renderer is None: return type_ or ''
    for name in ('holder', 'node', 'built', 'result'):
        if not hasattr(renderer, name): continue
        value = getattr(renderer, name)
        if value is None: return f'{name}=None'
        data = getattr(value, 'mesh', None) or getattr(value, 'data', None)
        lines = [getattr(value, 'name', None) or type(value).__name__]
        verts = getattr(data, 'vertices', None) if data is not None else None
        if verts is not None:
            lines.append(f'verts {len(verts)}')
            for sub in getattr(data, 'submeshes', None) or []:
                tex = getattr(sub, 'texture', None) or ''
                tris = getattr(sub, 'triangles', None)
                n = len(tris) // 3 if tris else 0
                lines.append(f'{tex} {n}'.strip())
            return '\n'.join(lines)
        kids = getattr(value, 'children', None)
        if kids is not None: return f'{lines[0]}\nchildren {len(kids)}'
        return type(value).__name__
    return type(renderer).__name__

# AppBuiltWidget. Shows the mesh the renderer built. These engines have no window.
class AppBuiltWidget(QWidget):
    def __init__(self, parent: object, tab: object):
        super().__init__(parent)
        self.source = parent.source
        self.path = parent.path
        self.value = tab.value
        self.type = tab.type
        self.renderer = None
        self.label = QLabel(self)
        self.label.setWordWrap(True)
        layout = QVBoxLayout(self)
        layout.addWidget(self.label)
        self.onSourceChanged()

    def createRenderer(self) -> Renderer: return None

    def onSourceChanged(self) -> None:
        if not self.source or not self.value or not self.type: return
        try:
            self.renderer = self.createRenderer()
            if self.renderer is not None and hasattr(self.renderer, 'start'): self.renderer.start()
            self.label.setText(_meshText(self.renderer, self.type))
        except Exception as e:
            self.label.setText(f'{type(e).__name__}: {e}')

class AppRaylibWidget(AppBuiltWidget):
    def createRenderer(self) -> Renderer:
        self.host = EginX(RaylibEngine.this)
        return RaylibRenderer.createRenderer(self, EngineX.gfx, self.source, self.value, self.type)

class AppBgfxWidget(AppBuiltWidget):
    def createRenderer(self) -> Renderer:
        self.host = EginX(BgfxEngine.this)
        return BgfxRenderer.createRenderer(self, EngineX.gfx, self.source, self.value, self.type)

class AppWgpuWidget(AppBuiltWidget):
    def createRenderer(self) -> Renderer:
        self.host = EginX(WgpuEngine.this)
        return WgpuRenderer.createRenderer(self, EngineX.gfx, self.source, self.value, self.type)

class AppDiligentWidget(AppBuiltWidget):
    def createRenderer(self) -> Renderer:
        self.host = EginX(DiligentEngine.this)
        return DiligentRenderer.createRenderer(self, EngineX.gfx, self.source, self.value, self.type)

class AppGodotWidget(QWidget):
    def __init__(self, parent: object, tab: object):
        super().__init__(parent)
        self.label = QLabel('Godot\nno format renderer', self)
        layout = QVBoxLayout(self)
        layout.addWidget(self.label)

class AppVulkanWidget(VulkanWidget):
    def __init__(self, parent: object, tab: object):
        super().__init__(parent, tab)
        self.host = EginX(VulkanEngine.this)
        self.label = QLabel(self)
        self.label.setWordWrap(True)
        layout = QVBoxLayout(self)
        layout.addWidget(self.label)
        self.onSourceChanged()

    def createRenderer(self) -> Renderer: return VulkanRenderer.createRenderer(self, EngineX.gfx, self.source, self.value, self.type)

    def onSourceChanged(self) -> None:
        try:
            super().onSourceChanged()
            self.label.setText(_meshText(self.renderer, self.type))
        except Exception as e:
            self.label.setText(f'{type(e).__name__}: {e}')
