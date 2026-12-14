from __future__ import annotations
from openx.core import BinaryReader
from gamex import Archive, FileSource, IHaveMetaInfo, MetaInfo, MetaManager

# carcols.dat is text. A line whose first character is # is a comment. Blank lines are skipped.
# col and car introduce sections. end closes a section and is not required.
# A col row is r, g, b, then # index and a name, then the radio chat name.
# A car row is a model name and colour indices.

#region Binary_Carcols

class Binary_Carcols(IHaveMetaInfo):
    class Colour:
        def __init__(self):
            self.index = 0
            self.r = 0
            self.g = 0
            self.b = 0
            self.name = ''
            self.radio = ''

    class Car:
        def __init__(self):
            self.name = ''
            self.colours = []

    def __init__(self):
        self.colours = []
        self.cars = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Carcols: truncated')
        return Binary_Carcols.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Carcols':
        if data is None: raise Exception('Binary_Carcols: truncated')
        carcols = Binary_Carcols()
        section = None
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            if len(line) == 0 or line[0] == '#': continue
            word = line.strip()
            if len(word) == 0: continue
            if word.lower() == 'col':
                section = 'col'
                continue
            if word.lower() == 'car':
                section = 'car'
                continue
            if word.lower() == 'end':
                section = None
                continue
            if section == 'col': carcols.colours.append(Binary_Carcols.colourOf(word))
            elif section == 'car': carcols.cars.append(Binary_Carcols.carOf(word))
            else: raise Exception('Binary_Carcols: line')
        return carcols

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Colours: {len(self.colours)}'), MetaInfo(f'Cars: {len(self.cars)}')]
        if len(self.colours) != 0:
            items.append(MetaInfo(f'Colour: {self.colours[0].name}'))
            items.append(MetaInfo(f'Index: {self.colours[0].index}'))
            items.append(MetaInfo(f'Radio: {self.colours[0].radio}'))
        if len(self.cars) != 0: items.append(MetaInfo(f'Car: {self.cars[0].name}'))
        return [MetaInfo('Carcols', items=items)]

    @staticmethod
    def colourOf(line: str) -> Colour:
        fields = [part.strip() for part in line.split('\t') if part.strip()]
        if len(fields) != 3: raise Exception('Binary_Carcols: line')
        rgb = [part.strip() for part in fields[0].split(',')]
        if len(rgb) != 3: raise Exception('Binary_Carcols: line')
        hashField = fields[1]
        if len(hashField) == 0 or hashField[0] != '#': raise Exception('Binary_Carcols: line')
        rest = hashField[1:].strip()
        splitAt = next((i for i, ch in enumerate(rest) if ch == ' ' or ch == '\t'), -1)
        if splitAt <= 0: raise Exception('Binary_Carcols: line')
        name = rest[splitAt + 1:].strip()
        if len(name) == 0 or len(fields[2]) == 0: raise Exception('Binary_Carcols: line')
        colour = Binary_Carcols.Colour()
        colour.index = Binary_Carcols.whole(rest[:splitAt])
        colour.r = Binary_Carcols.whole(rgb[0])
        colour.g = Binary_Carcols.whole(rgb[1])
        colour.b = Binary_Carcols.whole(rgb[2])
        colour.name = name
        colour.radio = fields[2]
        return colour

    @staticmethod
    def carOf(line: str) -> Car:
        tokens = [part for part in line.replace('\t', ',').replace(' ', ',').split(',') if part]
        if len(tokens) < 3 or ((len(tokens) - 1) & 1) != 0: raise Exception('Binary_Carcols: line')
        car = Binary_Carcols.Car()
        car.name = tokens[0]
        car.colours = [Binary_Carcols.whole(token) for token in tokens[1:]]
        return car

    @staticmethod
    def whole(s: str) -> int:
        try: return int(s.strip(), 10)
        except ValueError: raise Exception('Binary_Carcols: line')

#endregion
