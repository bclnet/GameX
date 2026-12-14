from __future__ import annotations
from openx.core import BinaryReader
from gamex import Archive, FileSource, MetaInfo, IHaveMetaInfo

# A load list is whitespace-separated text. A line whose first character is # is a comment.
# A row is a keyword and a path. COLFILE is a keyword, a level, and a path.
# Any other line that is not two tokens throws. level is -1 when the line has no level.
# This lists paths. It does not read IDE sections.

#region Binary_Load

class Binary_Load(IHaveMetaInfo):
    class Entry:
        def __init__(self):
            self.keyword = ''
            self.path = ''
            self.level = -1

    def __init__(self):
        self.entries = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Load: truncated')
        return Binary_Load.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Load':
        if data is None: raise Exception('Binary_Load: truncated')
        load = Binary_Load()
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            if len(line) == 0 or line[0] == '#': continue
            word = line.strip()
            if len(word) == 0: continue
            tokens = [part for part in word.replace('\t', ' ').split(' ') if part]
            if len(tokens) == 2:
                entry = Binary_Load.Entry()
                entry.keyword = tokens[0]
                entry.path = tokens[1]
                load.entries.append(entry)
            elif len(tokens) == 3 and tokens[0].lower() == 'colfile':
                entry = Binary_Load.Entry()
                entry.keyword = tokens[0]
                entry.level = Binary_Load.whole(tokens[1])
                entry.path = tokens[2]
                load.entries.append(entry)
            else: raise Exception('Binary_Load: line')
        return load

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Loads: {len(self.entries)}')]
        if len(self.entries) != 0:
            items.append(MetaInfo(f'Load: {self.entries[0].keyword}'))
            items.append(MetaInfo(f'Path: {self.entries[0].path}'))
        return [MetaInfo('Loads', items=items)]

    @staticmethod
    def whole(s: str) -> int:
        try: return int(s, 10)
        except ValueError: raise Exception('Binary_Load: line')

#endregion
