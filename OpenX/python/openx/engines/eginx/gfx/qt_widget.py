from PyQt6.QtWidgets import QWidget, QLabel, QVBoxLayout
from openx.core import ISource
from openx.gfx import ITextureSelect

# typedefs
class Renderer: pass

#region EginXWidget

# The EginX runtime is not built. The view keeps the mesh holder and does not open a Panda window.
class EginXWidget(QWidget):
    def __init__(self, parent: object, tab: object):
        super().__init__(parent)
        self.source: ISource = parent.source
        self.source2: object = tab
        self.path: object = parent.path
        self.value: object = tab.value
        self.type: str = tab.type
        self.renderer: Renderer = None
        self.id: int = 0
        self.label = QLabel(self)
        layout = QVBoxLayout(self)
        layout.addWidget(self.label)
        self.onSourceChanged()

    def createRenderer(self) -> Renderer: pass

    def onSourceChanged(self) -> None:
        if not self.source or not self.path or not self.value or not self.type: return
        self.renderer = self.createRenderer()
        if self.renderer and hasattr(self.renderer, 'start'): self.renderer.start()
        if isinstance(self.value, ITextureSelect): self.value.select(self.id)
        self.label.setText(_holderText(self.renderer, self.type))

def _holderText(renderer, type_) -> str:
    holder = getattr(renderer, 'holder', None)
    if holder is None: return type_ or ''
    mesh = getattr(holder, 'mesh', None)
    lines = [getattr(holder, 'name', None) or type_ or '']
    verts = getattr(mesh, 'vertices', None)
    if verts is not None: lines.append(f'verts {len(verts)}')
    for sub in getattr(mesh, 'submeshes', None) or []:
        tex = getattr(sub, 'texture', None) or ''
        tris = getattr(sub, 'triangles', None)
        n = len(tris) // 3 if tris else 0
        lines.append(f'{tex} {n}'.strip())
    return '\n'.join(lines)

#endregion
