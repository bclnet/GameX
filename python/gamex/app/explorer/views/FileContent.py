import sys, os
from PyQt6.QtWidgets import QMainWindow, QApplication, QWidget, QSizePolicy, QProgressBar, QScrollArea, QTableView, QTableWidget, QTableWidgetItem, QGridLayout, QHeaderView, QAbstractItemView, QLabel, QTextEdit, QHBoxLayout, QMenu, QFileDialog, QSplitter, QTabWidget, QPlainTextEdit
from PyQt6.QtGui import QIcon, QFont, QDrag, QPixmap, QPainter, QColor, QBrush, QAction
from PyQt6.QtCore import Qt, QBuffer, QByteArray, QUrl, QMimeData, pyqtSignal
from PyQt6.QtMultimedia import QMediaPlayer
from PyQt6.QtMultimediaWidgets import QVideoWidget
from PyQt6 import QtCore, QtMultimedia
from openx.core import ISource
from gamex.core.meta import MetaItem, MetaContent, MetaInfo
from .AppHexWidget import AppHexWidget
from .VideoRenderer import VideoRenderer
from .AppGfxWidget import AppEginXWidget, AppOpenGLWidget, AppPanda3dWidget, AppPyEngine3dWidget, AppPygameWidget, AppVulkanWidget, AppMirageWidget, AppGodotWidget, AppRaylibWidget, AppBgfxWidget, AppWgpuWidget, AppDiligentWidget

# AppTextWidget
class AppTextWidget(QWidget):
    def __init__(self, parent, tab):
        super().__init__()
        self.parent = parent
        self.initUI(tab.value)
    def initUI(self, value: object):
        if not isinstance(value, str): value = repr(value)
        self.text = QPlainTextEdit(self)
        self.text.setPlainText(value)
        self.text.setFont(QFont('Courier New', 10))
        self.text.setReadOnly(True)
        self.text.setTextInteractionFlags(Qt.TextInteractionFlag.TextSelectableByMouse)
        self.layout = QHBoxLayout()
        self.layout.addWidget(self.text)
        self.setLayout(self.layout)

# AppNullWidget
class AppNullWidget(QWidget):
    def __init__(self, parent, tab): super().__init__()

# FileContent
class FileContent(QTabWidget):
    def __init__(self, parent):
        super().__init__()
        self.parent = parent
        self._source = None
        self._path = None
        self._contentTabs = []
        self.initUI()
    
    # def closeEvent(self, e):
    #     for h in self.openWidgets:
    #         if isinstance(h, ViewHex) and h.tmp_file is not None: os.unlink(h.tmp_file)
    #         h.closeEvent(None)
    #     self.openWidgets = None

    def initUI(self):
        # self.setAttribute(Qt.WidgetAttribute.WA_StyledBackground, True)
        # self.setStyleSheet('background-color: darkgreen;')
        # content tab
        contentTab = self.contentTab = self #QTabWidget(self)
        # contentTab.setMinimumWidth(300)
        # contentTab.setMinimumHeight(300)

    def setEngine(self, engine: object):
        id = engine.id if engine else 'UK'
        self.gfxWidget = \
            AppEginXWidget if id == 'EX' else \
            AppOpenGLWidget if id == 'GL' else \
            AppVulkanWidget if id == 'VK' else \
            AppPanda3dWidget if id == 'PD' else \
            AppPyEngine3dWidget if id == 'P3' else \
            AppPygameWidget if id == 'PG' else \
            AppMirageWidget if id == 'MR' else \
            AppGodotWidget if id == 'GD' else \
            AppRaylibWidget if id == 'RL' else \
            AppBgfxWidget if id == 'BX' else \
            AppWgpuWidget if id == 'WG' else \
            AppDiligentWidget if id == 'DN' else \
            None #AppNullWidget
        if len(self.contentTab) > 0: self.updateTabs()

    def updateTabs(self):
        self.contentTab.clear()
        if not self.contentTabs: return
        for tab in self.contentTabs:
            key = \
                'THex' if tab.type == 'Hex' else \
                'TText' if tab.type == 'Text' else \
                'TDataGrid' if tab.type == 'DataGrid' else \
                'TAudioPlayer' if tab.type == 'AudioPlayer' else \
                'TVideo' if tab.type == 'Video' else \
                'TViewGfx' if tab.type == 'TestTri' else \
                'TViewGfx' if tab.type == 'Material' else \
                'TViewGfx' if tab.type == 'Particle' else \
                'TViewGfx' if tab.type == 'Texture' else \
                'TViewGfx' if tab.type == 'VideoTexture' else \
                'TViewGfx' if tab.type == 'Object' or tab.type == 'Level' else \
                'TViewGfx' if tab.type == 'Engine' else \
                'TViewGfx' if tab.type == 'World' else \
                'TNull' if tab.type == None else \
                'TText'
            control = \
                AppHexWidget(self, tab) if key == 'THex' else \
                AppTextWidget(self, tab) if key == 'TText' else \
                AppTextWidget(self, tab) if key == 'TDataGrid' else \
                AppTextWidget(self, tab) if key == 'TAudioPlayer' else \
                VideoRenderer(self, tab) if key == 'TVideo' else \
                (self.gfxWidget(self, tab) if self.gfxWidget else AppTextWidget(self, tab)) if key == 'TViewGfx' else \
                AppNullWidget(self, tab) if key == 'TNull' else \
                None
            self.contentTab.addTab(control, tab.name)

    @property
    def source(self): return self._source
    @source.setter
    def source(self, value): self._source = value

    @property
    def path(self): return self._path
    @path.setter
    def path(self, value): self._path = value

    @property
    def contentTabs(self) -> list[MetaContent]: return self._contentTabs
    @contentTabs.setter
    def contentTabs(self, value: list[MetaContent]):
        self._contentTabs = value
        self.updateTabs()

    def onInfo(self, item: MetaItem, source: ISource, infos: list[MetaInfo] = None):
        # dispose?
        # if (ContentTabs != null) foreach (var dispose in ContentTabs.Where(s => s.Dispose != null).Select(s => s.Dispose)) dispose.Dispose();
        self.source = source
        self.path = item
        self.contentTabs = [s.tag for s in infos if isinstance(s.tag, MetaContent)] if infos else None
        self.contentTab.selectedIndex = 0 if infos else -1
