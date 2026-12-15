from __future__ import annotations
from openx.core import BinaryReader
from gamex import Archive, FileSource, IHaveMetaInfo, MetaInfo, MetaManager

# main.sc and debug.sc are Vice City mission script source, not compiled scm.
# A line whose first non-whitespace characters are // is a comment. Blank lines are skipped.
# Every other line is one statement: the first whitespace-separated token is the command,
# and the remainder of the line is the text. Unknown commands are kept. There is no end marker.

#region Binary_Sc

class Binary_Sc(IHaveMetaInfo):
    class Statement:
        def __init__(self):
            self.command = ''
            self.text = ''

    def __init__(self):
        self.statements = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Sc: truncated')
        return Binary_Sc.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Sc':
        if data is None: raise Exception('Binary_Sc: truncated')
        script = Binary_Sc()
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            start = 0
            while start < len(line) and (line[start] == ' ' or line[start] == '\t'): start += 1
            if start == len(line): continue
            if start + 1 < len(line) and line[start] == '/' and line[start + 1] == '/': continue
            end = start
            while end < len(line) and line[end] != ' ' and line[end] != '\t': end += 1
            statement = Binary_Sc.Statement()
            statement.command = line[start:end]
            statement.text = line[end:].strip()
            script.statements.append(statement)
        return script

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Statements: {len(self.statements)}')]
        if len(self.statements) != 0:
            items.append(MetaInfo(f'Command: {self.statements[0].command}'))
            items.append(MetaInfo(f'Text: {self.statements[0].text}'))
        return [MetaInfo('Script', items=items)]

#endregion
