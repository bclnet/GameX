from __future__ import annotations
from openx.core import BinaryReader
from gamex import FileSource, MetaInfo, IHaveMetaInfo

# train.dat and train2.dat are comma-separated numbers. The first data line sets how many numbers a line has.
# An empty line is skipped. A line whose first non-whitespace character is ; is a comment.
# A line with a different count throws.

#region Binary_Train

class Binary_Train(IHaveMetaInfo):
    def __init__(self):
        self.numbers = 0
        self.lines = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Train: truncated')
        return Binary_Train.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Train':
        if data is None: raise Exception('Binary_Train: truncated')
        train = Binary_Train()
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            word = line.strip()
            if len(word) == 0 or word[0] == ';': continue
            tokens = [part.strip() for part in word.split(',') if part.strip()]
            if len(tokens) == 0: continue
            if train.numbers == 0: train.numbers = len(tokens)
            elif len(tokens) != train.numbers: raise Exception('Binary_Train: line')
            train.lines.append(tuple(Binary_Train.num(token) for token in tokens))
        return train

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Lines: {len(self.lines)}'), MetaInfo(f'Numbers: {self.numbers}')]
        if len(self.lines) != 0 and self.numbers != 0: items.append(MetaInfo(f'X: {self.lines[0][0]}'))
        return [MetaInfo('Train', items=items)]

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_Train: line')

#endregion

# flight.dat, flight2.dat, flight3.dat, and spath0.dat start with an integer count.
# Each following line is three floats, x y z. The stored points must match that count.

#region Binary_Path

class Binary_Path(IHaveMetaInfo):
    def __init__(self):
        self.points = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Path: truncated')
        return Binary_Path.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Path':
        if data is None: raise Exception('Binary_Path: truncated')
        path = Binary_Path()
        count = None
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            word = line.strip()
            if len(word) == 0: continue
            tokens = [part for part in word.replace('\t', ' ').split(' ') if part]
            if count is None:
                if len(tokens) != 1: raise Exception('Binary_Path: line')
                count = Binary_Path.whole(tokens[0])
                continue
            if len(tokens) != 3: raise Exception('Binary_Path: line')
            path.points.append((Binary_Path.num(tokens[0]), Binary_Path.num(tokens[1]), Binary_Path.num(tokens[2])))
        if count is None or len(path.points) != count: raise Exception('Binary_Path: truncated')
        return path

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Points: {len(self.points)}')]
        if len(self.points) != 0:
            point = self.points[0]
            items.append(MetaInfo(f'Point: {point[0]} {point[1]} {point[2]}'))
        return [MetaInfo('Path', items=items)]

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_Path: line')

    @staticmethod
    def whole(s: str) -> int:
        try: return int(s, 10)
        except ValueError: raise Exception('Binary_Path: line')

#endregion
