from __future__ import annotations
from openx.core import BinaryReader
from gamex import Archive, FileSource, IHaveMetaInfo, MetaInfo, MetaManager

# pedstats.dat is whitespace-separated text. A line whose first character is # is a comment.
# A row is a name, flee distance, heading-change rate, fear, temper, lawfulness, sexiness, attack strength, defend weakness, and flags.

#region Binary_PedStats

class Binary_PedStats(IHaveMetaInfo):
    class PedStat:
        def __init__(self):
            self.name = ''
            self.fleeDistance = 0.0
            self.headingChangeRate = 0.0
            self.fear = 0
            self.temper = 0
            self.lawfulness = 0
            self.sexiness = 0
            self.attackStrength = 0.0
            self.defendWeakness = 0.0
            self.flags = 0

    def __init__(self):
        self.pedStats = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_PedStats: truncated')
        return Binary_PedStats.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_PedStats':
        if data is None: raise Exception('Binary_PedStats: truncated')
        stats = Binary_PedStats()
        for raw in data.decode('latin1').split('\n'):
            line = raw[:-1] if raw.endswith('\r') else raw
            if len(line) == 0 or line[0] == '#': continue
            word = line.strip()
            if len(word) == 0: continue
            tokens = [part for part in word.replace('\t', ' ').split(' ') if part]
            if len(tokens) != 10: raise Exception('Binary_PedStats: line')
            stats.pedStats.append(Binary_PedStats.pedStatOf(tokens))
        return stats

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'PedStats: {len(self.pedStats)}')]
        if len(self.pedStats) != 0:
            items.append(MetaInfo(f'Stat: {self.pedStats[0].name}'))
            items.append(MetaInfo(f'Flee: {format(self.pedStats[0].fleeDistance, "g")}'))
            items.append(MetaInfo(f'Flags: {self.pedStats[0].flags}'))
        return [MetaInfo('PedStats', items=items)]

    @staticmethod
    def pedStatOf(p: list) -> PedStat:
        s = Binary_PedStats.PedStat()
        s.name = p[0]
        s.fleeDistance = Binary_PedStats.num(p[1])
        s.headingChangeRate = Binary_PedStats.num(p[2])
        s.fear = Binary_PedStats.whole(p[3])
        s.temper = Binary_PedStats.whole(p[4])
        s.lawfulness = Binary_PedStats.whole(p[5])
        s.sexiness = Binary_PedStats.whole(p[6])
        s.attackStrength = Binary_PedStats.num(p[7])
        s.defendWeakness = Binary_PedStats.num(p[8])
        s.flags = Binary_PedStats.whole(p[9])
        return s

    @staticmethod
    def num(s: str) -> float:
        try: return float(s)
        except ValueError: raise Exception('Binary_PedStats: line')

    @staticmethod
    def whole(s: str) -> int:
        try: return int(s, 10)
        except ValueError: raise Exception('Binary_PedStats: line')

#endregion
