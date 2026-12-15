from __future__ import annotations
from openx.core import BinaryReader
from gamex import Archive, FileSource, IHaveMetaInfo, MetaInfo, MetaManager

# A cuts.img .dat is the camera path CCamera::LoadPathSplines reads. The text ends at the first 0 byte.
# The file is four semicolon-terminated splines and a closing semicolon: field of view, up angle, camera source, and camera front.
# A spline is an integer frame count, then key lines, then a semicolon.
# A key is a time with an f suffix, then three comma-separated values on the first two splines or nine on the last two, and a trailing comma.
# The number of key lines is the frame count, or one more.

#region Binary_CamPath

class Binary_CamPath(IHaveMetaInfo):
    class CamSpline:
        def __init__(self):
            self.frames = 0
            self.keys = []

    class CamKey:
        def __init__(self):
            self.time = 0.0
            self.values = []

    def __init__(self):
        self.fov = Binary_CamPath.CamSpline()
        self.up = Binary_CamPath.CamSpline()
        self.source = Binary_CamPath.CamSpline()
        self.front = Binary_CamPath.CamSpline()

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_CamPath: truncated')
        return Binary_CamPath.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_CamPath':
        if data is None: raise Exception('Binary_CamPath: truncated')
        rows = Binary_CamPath.rows(data)
        i = 0
        def take():
            nonlocal i
            if i >= len(rows): return None
            row = rows[i]
            i += 1
            return row
        path = Binary_CamPath()
        path.fov = Binary_CamPath.take(take, 3)
        path.up = Binary_CamPath.take(take, 3)
        path.source = Binary_CamPath.take(take, 9)
        path.front = Binary_CamPath.take(take, 9)
        close = take()
        if close is None: raise Exception('Binary_CamPath: truncated')
        if close != ';': raise Exception('Binary_CamPath: line')
        if take() is not None: raise Exception('Binary_CamPath: line')
        return path

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [
            MetaInfo(f'Fov: {self.fov.frames}'), MetaInfo(f'Up: {self.up.frames}'),
            MetaInfo(f'Source: {self.source.frames}'), MetaInfo(f'Front: {self.front.frames}'),
        ]
        if len(self.fov.keys) != 0:
            items.append(MetaInfo(f'Time: {format(self.fov.keys[0].time, "g")}'))
            items.append(MetaInfo(f'Lane: {format(self.fov.keys[0].values[0], "g")}'))
        return [MetaInfo('CamPath', items=items)]

    @staticmethod
    def take(take, width: int) -> CamSpline:
        head = take()
        if head is None: raise Exception('Binary_CamPath: truncated')
        frames = Binary_CamPath.count(head)
        if frames is None: raise Exception('Binary_CamPath: line')
        spline = Binary_CamPath.CamSpline()
        spline.frames = frames
        while True:
            line = take()
            if line is None: raise Exception('Binary_CamPath: truncated')
            if line == ';': break
            spline.keys.append(Binary_CamPath.key(line, width))
        if len(spline.keys) != frames and len(spline.keys) != frames + 1: raise Exception('Binary_CamPath: line')
        return spline

    @staticmethod
    def rows(data: bytes) -> list:
        n = data.find(0)
        if n < 0: n = len(data)
        rows = []
        for raw in data[:n].decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            word = line.strip()
            if len(word) != 0: rows.append(word)
        return rows

    @staticmethod
    def key(line: str, width: int) -> CamKey:
        if len(line) < 2 or line[-1] != ',': raise Exception('Binary_CamPath: line')
        parts = line[:-1].split(',')
        if len(parts) != width + 1: raise Exception('Binary_CamPath: line')
        token = parts[0]
        if len(token) < 2 or token[-1] != 'f': raise Exception('Binary_CamPath: line')
        key = Binary_CamPath.CamKey()
        key.time = Binary_CamPath.num(token[:-1])
        key.values = [Binary_CamPath.num(part) for part in parts[1:]]
        return key

    @staticmethod
    def count(line: str):
        if len(line) < 2 or line[-1] != ',': return None
        body = line[:-1]
        if len(body) == 0 or any(ch < '0' or ch > '9' for ch in body): return None
        try: return int(body, 10)
        except ValueError: return None

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_CamPath: line')

#endregion
