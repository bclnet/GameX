from __future__ import annotations
from openx.core import BinaryReader
from gamex import Archive, FileSource, IHaveMetaInfo, MetaInfo, MetaManager

# metadata.dat stores a PNG directory in front of the packed images. The pairs after the META timestamp are not this directory.
# Five big-endian uint32s: the image count, that count again, zero, the offset-table size, and the packed size.
# The table is that many big-endian cumulative ends, relative to the first PNG.
# Image i starts at the previous end, or at the first PNG for i = 0. Those starts are the file offsets. Pixels are not decoded.

#region Binary_MetaPng

_SIG = b'\x89PNG\r\n\x1a\n'

class Binary_MetaPng(IHaveMetaInfo):
    class PngRange:
        def __init__(self):
            self.offset = 0
            self.size = 0

    def __init__(self):
        self.ranges = []

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s: Archive):
        n = r.length - r.tell()
        data = bytes(r.readBytes(n))
        if len(data) != n: raise Exception('Binary_MetaPng: truncated')
        return Binary_MetaPng.read(data)

    @staticmethod
    def read(data: bytes) -> 'Binary_MetaPng':
        if data is None: raise Exception('Binary_MetaPng: truncated')
        if len(data) < 8 or u32At(data, 0) != 2 or data[4:8] != b'META': raise Exception('Binary_MetaPng: meta')
        at = 0
        while True:
            baseAt = data.find(_SIG, at)
            if baseAt < 0: break
            ranges = tryDirectory(data, baseAt)
            if ranges is not None:
                png = Binary_MetaPng()
                png.ranges = ranges
                return png
            at = baseAt + 1
        raise Exception('Binary_MetaPng: png')

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        items = [MetaInfo(f'Count: {len(self.ranges)}')]
        for png in self.ranges: items.append(MetaInfo(f'Offset: {png.offset} Size: {png.size}'))
        return [MetaInfo('MetaPng', items=items)]

def tryDirectory(data: bytes, baseAt: int):
    ends = []
    prev = None
    pos = baseAt - 4
    while pos >= 0:
        v = u32At(data, pos)
        if v is None or v <= 0 or (prev is not None and v >= prev): break
        ends.append(v)
        prev = v
        pos -= 4
    ends.reverse()
    n = len(ends)
    if n == 0 or n > baseAt // 4: return None
    header = baseAt - n * 4 - 20
    if header < 0: return None
    count = u32At(data, header)
    repeat = u32At(data, header + 4)
    zero = u32At(data, header + 8)
    tableBytes = u32At(data, header + 12)
    payload = u32At(data, header + 16)
    if count != n or repeat != n or zero != 0 or tableBytes != n * 4 or payload != ends[-1]: return None
    if payload > len(data) - baseAt: return None
    ranges = []
    rel = 0
    for end in ends:
        absS = baseAt + rel
        absE = baseAt + end
        if not pngEnds(data, absS, absE): return None
        span = Binary_MetaPng.PngRange()
        span.offset = absS
        span.size = end - rel
        ranges.append(span)
        rel = end
    return ranges

def pngEnds(data: bytes, start: int, end: int) -> bool:
    if start < 0 or end < start + 20 or end > len(data) or data[start:start + 8] != _SIG: return False
    pos = start + 8
    seen = False
    ln = -1
    while pos + 8 <= end:
        ln = u32At(data, pos)
        if ln is None: return False
        iend = data[pos + 4:pos + 8] == b'IEND'
        if ln > end - pos - 12: return False
        pos += 12 + ln
        if iend:
            seen = True
            break
    return seen and pos == end and ln == 0

def u32At(data: bytes, o: int):
    if o < 0 or o + 4 > len(data): return None
    v = int.from_bytes(data[o:o + 4], 'big')
    if v >= 0x80000000: return None
    return v

#endregion
