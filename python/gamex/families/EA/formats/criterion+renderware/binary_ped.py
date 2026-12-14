from __future__ import annotations
from openx.core import BinaryReader
from gamex import Archive, FileSource, MetaInfo, MetaManager, IHaveMetaInfo

# ped.dat is a name and five floats: walk, run, sprint, flee, and heading.
# An indented line that starts with Threat or Avoid lists names. A ped with a bad number count throws.

#region Binary_Ped

class Binary_Ped(IHaveMetaInfo):
    class Ped:
        def __init__(self):
            self.name = ''
            self.walk = 0.0
            self.run = 0.0
            self.sprint = 0.0
            self.flee = 0.0
            self.heading = 0.0
            self.threat = []
            self.avoid = []

    def __init__(self):
        self.peds = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_Ped: truncated')
        return Binary_Ped.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_Ped':
        if data is None: raise Exception('Binary_Ped: truncated')
        ped = Binary_Ped()
        current = None
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            if len(line) == 0 or line[0] == '#': continue
            word = line.strip()
            if len(word) == 0: continue
            tokens = [part for part in word.replace('\t', ' ').split(' ') if part]
            head = tokens[0].lower()
            if head == 'threat' or head == 'avoid':
                if current is None: raise Exception('Binary_Ped: line')
                if head == 'threat': current.threat = tokens[1:]
                else: current.avoid = tokens[1:]
                continue
            if len(tokens) != 6: raise Exception('Binary_Ped: line')
            current = Binary_Ped.pedOf(tokens)
            ped.peds.append(current)
        return ped

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Peds: {len(self.peds)}')]
        if len(self.peds) != 0:
            items.append(MetaInfo(f'Ped: {self.peds[0].name}'))
            items.append(MetaInfo(f'Walk: {self.peds[0].walk}'))
        return [MetaInfo('Peds', items=items)]

    @staticmethod
    def pedOf(p: list) -> Ped:
        row = Binary_Ped.Ped()
        row.name = p[0]
        row.walk = Binary_Ped.num(p[1])
        row.run = Binary_Ped.num(p[2])
        row.sprint = Binary_Ped.num(p[3])
        row.flee = Binary_Ped.num(p[4])
        row.heading = Binary_Ped.num(p[5])
        return row

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_Ped: line')

#endregion

# pedgrp.dat is 16 ped names separated by commas, then // and a zone name.
# A line whose first character is # is a comment. A line that is not 16 names throws.

#region Binary_PedGrp

class Binary_PedGrp(IHaveMetaInfo):
    class Group:
        def __init__(self):
            self.zone = ''
            self.names = []

    def __init__(self):
        self.groups = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_PedGrp: truncated')
        return Binary_PedGrp.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_PedGrp':
        if data is None: raise Exception('Binary_PedGrp: truncated')
        group = Binary_PedGrp()
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            if len(line) == 0 or line[0] == '#': continue
            word = line.strip()
            if len(word) == 0: continue
            mark = word.find('//')
            if mark < 0: raise Exception('Binary_PedGrp: line')
            zone = word[mark + 2:].strip()
            if len(zone) == 0: raise Exception('Binary_PedGrp: line')
            parts = [part.strip() for part in word[:mark].split(',')]
            if len(parts) != 16 or any(part == '' for part in parts): raise Exception('Binary_PedGrp: line')
            row = Binary_PedGrp.Group()
            row.zone = zone
            row.names = parts
            group.groups.append(row)
        return group

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Groups: {len(self.groups)}')]
        if len(self.groups) != 0:
            items.append(MetaInfo(f'Zone: {self.groups[0].zone}'))
            items.append(MetaInfo(f'Ped: {self.groups[0].names[0]}'))
        return [MetaInfo('Groups', items=items)]

#endregion
