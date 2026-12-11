from __future__ import annotations
import os, tempfile

# Windows Media Player. The COM object is WMPlayer.OCX.
# A renderer passes the control it hosts. Open writes the bytes to a temp file and sets URL.
class MediaPlayer:
    ProgId = 'WMPlayer.OCX'

    def __init__(self, com=None):
        self.com = com
        self.filePath = None

    def open(self, data, extension: str):
        if self.filePath and os.path.isfile(self.filePath):
            try: os.remove(self.filePath)
            except OSError: pass
        ext = _clean(extension)
        fd, path = tempfile.mkstemp(prefix='gamex-', suffix=ext)
        os.close(fd)
        with open(path, 'wb') as w:
            if isinstance(data, (bytes, bytearray)): w.write(data)
            elif hasattr(data, 'read'):
                if hasattr(data, 'seek'): data.seek(0)
                w.write(data.read())
            else: raise Exception(self.ProgId)
        self.filePath = path
        if self.com is None: return
        self.com.setProperty('uiMode', 'full')
        self.com.setProperty('stretchToFit', True)
        try:
            settings = self.com.querySubObject('settings')
            if settings is not None: settings.setProperty('autoStart', False)
        except Exception: pass
        # setProperty('URL') returns false and does not reach the control. The slot is SetURL.
        self.com.dynamicCall('SetURL(QString)', path)

    def play(self):
        if self.com is None: raise Exception(self.ProgId)
        self.com.querySubObject('controls').dynamicCall('play()')

    def pause(self):
        if self.com is None: raise Exception(self.ProgId)
        self.com.querySubObject('controls').dynamicCall('pause()')

    def stop(self):
        if self.com is None: return
        try: self.com.querySubObject('controls').dynamicCall('stop()')
        except Exception: pass

    def dispose(self):
        if self.com is not None:
            try: self.com.dynamicCall('SetURL(QString)', '')
            except Exception: pass
        if self.filePath and os.path.isfile(self.filePath):
            try: os.remove(self.filePath)
            except OSError: pass
        self.filePath = None

def _clean(extension: str) -> str:
    if not extension: return '.bik'
    e = extension if extension[0] == '.' else '.' + extension
    if any(not c.isalnum() for c in e[1:]): return '.bik'
    return e.lower()
