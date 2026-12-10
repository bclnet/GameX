from __future__ import annotations
from PyQt6.QtWidgets import QWidget, QHBoxLayout, QLabel
from gamex.families.Uncore.formats.media_player import MediaPlayer

# Hosts MediaPlayer in the Windows Media Player control.
class VideoRenderer(QWidget):
    def __init__(self, parent, tab):
        super().__init__()
        self.player = None
        layout = QHBoxLayout(self)
        layout.setContentsMargins(0, 0, 0, 0)
        ext = tab.tag if isinstance(tab.tag, str) else ''
        try:
            from PyQt6.QAxContainer import QAxWidget
            ax = QAxWidget(MediaPlayer.ProgId)
            self.player = MediaPlayer(ax)
            self.player.open(tab.value, ext)
            layout.addWidget(ax)
        except Exception as e:
            layout.addWidget(QLabel(str(e)))

    def closeEvent(self, e):
        if self.player is not None: self.player.dispose()
        super().closeEvent(e)
