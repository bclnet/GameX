from __future__ import annotations
from openx.core import BinaryReader
from gamex import Archive, FileSource, IHaveMetaInfo, MetaInfo, MetaManager

# particle.cfg is whitespace-separated text. A line whose first non-whitespace character is ; is a comment.
# The header comment names the columns. ;the end stops the file.
# The reader is selected by the file name particle.cfg, not by the .cfg extension.

#region Binary_Particle

class Binary_Particle(IHaveMetaInfo):
    class Particle:
        def __init__(self):
            self.name = ''
            self.values = []

    def __init__(self):
        self.columns = []
        self.systems = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Particle: truncated')
        return Binary_Particle.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Particle':
        if data is None: raise Exception('Binary_Particle: truncated')
        particle = Binary_Particle()
        columns = None
        ended = False
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            start = 0
            while start < len(line) and line[start] in ' \t': start += 1
            if start == len(line): continue
            if line[start] == ';':
                body = line[start + 1:].strip()
                if body.lower() == 'the end':
                    ended = True
                    break
                if columns is None:
                    found = Binary_Particle.header(body)
                    if found is not None: columns = found
                continue
            if columns is None: raise Exception('Binary_Particle: line')
            tokens = Binary_Particle.tokens(line)
            if len(tokens) == 0: continue
            if len(tokens) != len(columns): raise Exception('Binary_Particle: line')
            row = Binary_Particle.Particle()
            row.name = tokens[Binary_Particle.nameAt(columns)]
            row.values = tokens
            particle.systems.append(row)
        if not ended: raise Exception('Binary_Particle: truncated')
        particle.columns = columns if columns is not None else []
        return particle

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [
            MetaInfo(f'Systems: {len(self.systems)}'),
            MetaInfo(f'Columns: {len(self.columns)}'),
        ]
        if len(self.systems) != 0: items.append(MetaInfo(f'Particle: {self.systems[0].name}'))
        return [MetaInfo('Particles', items=items)]

    @staticmethod
    def header(body: str):
        columns = Binary_Particle.tokens(body)
        if len(columns) < 9 or any(not Binary_Particle.ident(column) for column in columns): return None
        have = {column.upper() for column in columns}
        for name in ('A', 'B', 'C', 'D', 'CV', 'B2', 'C2', 'D2', 'FT'):
            if name not in have: return None
        return columns

    @staticmethod
    def nameAt(columns: list) -> int:
        for i, column in enumerate(columns):
            if column.upper() == 'A': return i
        return 0

    @staticmethod
    def tokens(line: str) -> list:
        return [part for part in line.replace('\t', ' ').split(' ') if part]

    @staticmethod
    def ident(s: str) -> bool:
        if len(s) == 0: return False
        c0 = s[0]
        if not ('A' <= c0 <= 'Z' or 'a' <= c0 <= 'z'): return False
        for c in s[1:]:
            if not ('A' <= c <= 'Z' or 'a' <= c <= 'z' or '0' <= c <= '9'): return False
        return True

#endregion
