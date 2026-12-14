from __future__ import annotations
from openx.core import BinaryReader
from gamex import Archive, FileSource, IHaveMetaInfo, MetaInfo, MetaManager

# object.dat is text. A line whose first non-whitespace character is ; is a comment.
# The comment header names the columns. A comma is a separator, the same as whitespace.
# A line whose first non-whitespace character is * stops the file. A short data row throws.
# object.dat -> Binary_Object.factory

#region Binary_Object

class Binary_Object(IHaveMetaInfo):
    class Object:
        def __init__(self):
            self.name = ''
            self.mass = 0.0
            self.turnMass = 0.0
            self.airResistance = 0.0
            self.elasticity = 0.0
            self.percentSubmerged = 0.0
            self.uprootLimit = 0.0
            self.collisionDamageMultiplier = 0.0
            self.collisionDamageEffect = 0
            self.specialCollisionResponse = 0
            self.cameraAvoid = 0
            self.further = []

    def __init__(self):
        self.columns = []
        self.objects = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Object: truncated')
        return Binary_Object.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Object':
        if data is None: raise Exception('Binary_Object: truncated')
        obj = Binary_Object()
        ended = False
        width = 0
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            word = line.lstrip()
            if len(word) == 0: continue
            if word[0] == ';':
                if width == 0: Binary_Object.noteColumn(word, obj.columns)
                continue
            if word[0] == '*':
                ended = True
                break
            if width == 0:
                if not Binary_Object.columnsReady(obj.columns): raise Exception('Binary_Object: line')
                width = len(obj.columns)
            tokens = [part for part in line.replace(',', ' ').replace('\t', ' ').split(' ') if part]
            if len(tokens) < width: raise Exception('Binary_Object: line')
            obj.objects.append(Binary_Object.objectOf(tokens, width))
        if not ended: raise Exception('Binary_Object: truncated')
        return obj

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Objects: {len(self.objects)}')]
        if len(self.objects) != 0:
            items.append(MetaInfo(f'Object: {self.objects[0].name}'))
            items.append(MetaInfo(f'Mass: {format(self.objects[0].mass, "g")}'))
        items.append(MetaInfo(f'Columns: {len(self.columns)}'))
        return [MetaInfo('Objects', items=items)]

    @staticmethod
    def objectOf(p: list, width: int) -> Object:
        row = Binary_Object.Object()
        row.name = p[0]
        for i in range(1, len(p)):
            if i < width and i <= 10:
                if i == 1: row.mass = Binary_Object.num(p[i])
                elif i == 2: row.turnMass = Binary_Object.num(p[i])
                elif i == 3: row.airResistance = Binary_Object.num(p[i])
                elif i == 4: row.elasticity = Binary_Object.num(p[i])
                elif i == 5: row.percentSubmerged = Binary_Object.num(p[i])
                elif i == 6: row.uprootLimit = Binary_Object.num(p[i])
                elif i == 7: row.collisionDamageMultiplier = Binary_Object.num(p[i])
                elif i == 8: row.collisionDamageEffect = Binary_Object.whole(p[i])
                elif i == 9: row.specialCollisionResponse = Binary_Object.whole(p[i])
                elif i == 10: row.cameraAvoid = Binary_Object.whole(p[i])
            else: row.further.append(Binary_Object.num(p[i]))
        return row

    @staticmethod
    def noteColumn(word: str, columns: list) -> None:
        body = word[1:].lstrip() if len(word) > 1 else ''
        if len(body) < 3 or body[0] != '(' or body[2] != ')': return
        letter = body[1]
        if letter < 'A' or letter > 'Z': return
        index = ord(letter) - ord('A')
        rest = body[3:].strip() if len(body) > 3 else ''
        cut = rest.find('[')
        if cut >= 0: rest = rest[:cut].strip()
        if len(rest) == 0: raise Exception('Binary_Object: line')
        while len(columns) <= index: columns.append('')
        if columns[index] == '': columns[index] = rest

    @staticmethod
    def columnsReady(columns: list) -> bool:
        return len(columns) != 0 and all(column != '' for column in columns)

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_Object: line')

    @staticmethod
    def whole(s: str) -> int:
        try: return int(s, 10)
        except ValueError: raise Exception('Binary_Object: line')

#endregion
