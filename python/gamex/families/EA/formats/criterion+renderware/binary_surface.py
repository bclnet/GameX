from __future__ import annotations
from openx.core import BinaryReader
from gamex import FileSource, MetaInfo, IHaveMetaInfo

# surface.dat is a lower triangle. A line whose first non-whitespace character is ; is a comment.
# Row names are Rubber, Hard, Road, Loose, Sand, Wet. A row stores one pair for each surface so far, including itself.

#region Binary_Surface

class Binary_Surface(IHaveMetaInfo):
    names = ('Rubber', 'Hard', 'Road', 'Loose', 'Sand', 'Wet')

    class Pair:
        def __init__(self):
            self.row = ''
            self.col = ''
            self.friction = 0.0

    def __init__(self):
        self.pairs = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Surface: truncated')
        return Binary_Surface.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Surface':
        if data is None: raise Exception('Binary_Surface: truncated')
        surface = Binary_Surface()
        rows = []
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            word = line.strip()
            if len(word) == 0 or word[0] == ';': continue
            tokens = [part for part in word.replace('\t', ' ').split(' ') if part]
            name = Binary_Surface.nameOf(tokens[0])
            if name is None: raise Exception('Binary_Surface: line')
            count = len(tokens) - 1
            if count != len(rows) + 1: raise Exception('Binary_Surface: line')
            for j in range(count):
                pair = Binary_Surface.Pair()
                pair.row = name
                pair.col = name if j == len(rows) else rows[j]
                pair.friction = Binary_Surface.num(tokens[j + 1])
                surface.pairs.append(pair)
            rows.append(name)
        return surface

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Pairs: {len(self.pairs)}')]
        if len(self.pairs) != 0:
            pair = self.pairs[0]
            items.append(MetaInfo(f'Pair: {pair.row}/{pair.col}'))
            items.append(MetaInfo(f'Friction: {pair.friction}'))
        return [MetaInfo('Surface', items=items)]

    @staticmethod
    def nameOf(s: str):
        for name in Binary_Surface.names:
            if name.lower() == s.lower(): return name
        return None

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_Surface: line')

#endregion

# fistfite.dat is whitespace-separated text. A line whose first character is # is a comment. ENDWEAPONDATA stops the file.
# A move is a name, three ints, two floats, a hit level, an animation, and two ints.

#region Binary_Fist

class Binary_Fist(IHaveMetaInfo):
    class Move:
        def __init__(self):
            self.name = ''
            self.hitLevel = ''
            self.anim = ''
            self.startFire = 0
            self.endFire = 0
            self.combo = 0
            self.damage = 0
            self.flags = 0
            self.strikeRadius = 0.0
            self.extendReach = 0.0

    def __init__(self):
        self.moves = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Fist: truncated')
        return Binary_Fist.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Fist':
        if data is None: raise Exception('Binary_Fist: truncated')
        fist = Binary_Fist()
        ended = False
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            if len(line) == 0 or line[0] == '#': continue
            word = line.strip()
            if len(word) == 0: continue
            if word.lower() == 'endweapondata':
                ended = True
                break
            tokens = [part for part in word.replace('\t', ' ').split(' ') if part]
            if len(tokens) != 10: raise Exception('Binary_Fist: line')
            fist.moves.append(Binary_Fist.moveOf(tokens))
        if not ended: raise Exception('Binary_Fist: truncated')
        return fist

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Moves: {len(self.moves)}')]
        if len(self.moves) != 0:
            items.append(MetaInfo(f'Move: {self.moves[0].name}'))
            items.append(MetaInfo(f'Hit: {self.moves[0].hitLevel}'))
        return [MetaInfo('Fist', items=items)]

    @staticmethod
    def moveOf(p: list) -> Move:
        m = Binary_Fist.Move()
        m.name = p[0]
        m.startFire = Binary_Fist.whole(p[1])
        m.endFire = Binary_Fist.whole(p[2])
        m.combo = Binary_Fist.whole(p[3])
        m.strikeRadius = Binary_Fist.num(p[4])
        m.extendReach = Binary_Fist.num(p[5])
        m.hitLevel = p[6]
        m.anim = p[7]
        m.damage = Binary_Fist.whole(p[8])
        m.flags = Binary_Fist.whole(p[9])
        return m

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_Fist: line')

    @staticmethod
    def whole(s: str) -> int:
        try: return int(s, 10)
        except ValueError: raise Exception('Binary_Fist: line')

#endregion
