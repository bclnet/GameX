from PyQt6.QtWidgets import QWidget, QLabel, QVBoxLayout

class Renderer: pass

class MirageWidget(QWidget):
    def __init__(self, parent, tab):
        super().__init__()
        self.source = parent.source
        self.path = parent.path
        self.value = tab.value
        self.type = tab.type
        self.renderer = None
        self.label = QLabel(self)
        layout = QVBoxLayout(self)
        layout.addWidget(self.label)
        self.onSourceChanged()

    def createRenderer(self): return None

    def onSourceChanged(self):
        if not self.source or not self.value or not self.type: return
        self.renderer = self.createRenderer()
        if self.renderer: self.renderer.start()
        node = getattr(self.renderer, 'node', None)
        if node is None:
            self.label.setText(self.type or '')
            return
        parts = [node.name]
        for child in node.children:
            mesh = None
            for comp in child.components:
                mesh = getattr(comp, 'mesh', None)
            n = len(mesh.vertices) if mesh is not None else 0
            parts.append(f'{child.name} {n}')
        self.label.setText('\n'.join(parts))
