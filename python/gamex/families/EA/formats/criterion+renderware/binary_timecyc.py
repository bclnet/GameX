from __future__ import annotations
from openx.core import BinaryReader
from gamex import Archive, FileSource, IHaveMetaInfo, MetaInfo, MetaManager

# timecyc.dat is whitespace-separated text. A line whose first two characters are // is a comment.
# More than two slashes and a name is a weather banner. Each weather has 24 data lines.
# The first column comment names the fields. Nine unmarked columns are RGB, later unmarked columns are one number,
# a name ending in RGB is three numbers, and RGBA is four. Sky top and Sky bot stay one column.

#region Binary_Timecyc

class Binary_Timecyc(IHaveMetaInfo):
    class Weather:
        def __init__(self):
            self.name = ''
            self.hours = []

    class Hour:
        def __init__(self):
            self.values = []

    def __init__(self):
        self.columns = []
        self.weathers = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Timecyc: truncated')
        return Binary_Timecyc.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Timecyc':
        if data is None: raise Exception('Binary_Timecyc: truncated')
        timecyc = Binary_Timecyc()
        columns = None
        widths = None
        weather = None
        hours = []
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            if len(line) == 0: continue
            if len(line) >= 2 and line[0] == '/' and line[1] == '/':
                name = Binary_Timecyc.banner(line)
                if name is not None:
                    if weather is not None:
                        if len(hours) != 24: raise Exception('Binary_Timecyc: truncated')
                        done = Binary_Timecyc.Weather()
                        done.name = weather
                        done.hours = hours
                        timecyc.weathers.append(done)
                    weather = name
                    hours = []
                    continue
                if columns is None:
                    names = Binary_Timecyc.headerNames(Binary_Timecyc.commentText(line))
                    if len(names) > 1:
                        columns = names
                        widths = Binary_Timecyc.widths(names)
                continue
            word = line.strip()
            if len(word) == 0: continue
            if columns is None or widths is None or weather is None: raise Exception('Binary_Timecyc: line')
            tokens = [part for part in word.replace('\t', ' ').split(' ') if part]
            count = 0
            for width in widths: count += width
            if len(tokens) != count: raise Exception('Binary_Timecyc: line')
            cells = []
            at = 0
            for width in widths:
                cell = []
                for _ in range(width):
                    cell.append(Binary_Timecyc.num(tokens[at]))
                    at += 1
                cells.append(cell)
            hour = Binary_Timecyc.Hour()
            hour.values = cells
            hours.append(hour)
        if weather is None or len(hours) != 24: raise Exception('Binary_Timecyc: truncated')
        done = Binary_Timecyc.Weather()
        done.name = weather
        done.hours = hours
        timecyc.weathers.append(done)
        timecyc.columns = columns
        return timecyc

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Weathers: {len(self.weathers)}')]
        if len(self.weathers) != 0:
            items.append(MetaInfo(f'Weather: {self.weathers[0].name}'))
            items.append(MetaInfo(f'Hours: {len(self.weathers[0].hours)}'))
        return [MetaInfo('Timecyc', items=items)]

    @staticmethod
    def banner(line: str):
        n = 0
        while n < len(line) and line[n] == '/': n += 1
        name = line[n:].strip() if n > 2 else ''
        return name if len(name) != 0 else None

    @staticmethod
    def commentText(line: str) -> str:
        n = 0
        while n < len(line) and line[n] == '/': n += 1
        return line[n:].strip()

    @staticmethod
    def headerNames(text: str) -> list:
        tokens = [part for part in text.replace('\t', ' ').split(' ') if part]
        names = []
        i = 0
        while i < len(tokens):
            if i + 1 < len(tokens) and tokens[i].lower() == 'sky' and tokens[i + 1].lower() in ('top', 'bot'):
                names.append(tokens[i] + ' ' + tokens[i + 1])
                i += 2
            else:
                names.append(tokens[i])
                i += 1
        return names

    @staticmethod
    def widths(names: list) -> list:
        plain = [0]
        return [Binary_Timecyc.width(name, plain) for name in names]

    @staticmethod
    def width(name: str, plain: list) -> int:
        lower = name.lower()
        if lower.endswith('rgba'): return 4
        if lower.endswith('rgb'): return 3
        if plain[0] < 9:
            plain[0] += 1
            return 3
        return 1

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_Timecyc: line')

#endregion
