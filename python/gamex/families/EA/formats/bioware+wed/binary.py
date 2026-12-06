from __future__ import annotations
import os, struct
from gamex import BinaryArchive, FileSource, MetaInfo, MetaContent, IHaveMetaInfo

# Bioware Infinity WED V1.3. Overlay 0 is a grid of 64px cells. An EE tileset record is page, x, y.
# The first frame of a cell is kept. A page of -1 is empty.
# https://gibberlings3.github.io/iesdp/file_formats/ie_formats/wed_v1.3.htm

TILE = 64
PAGE_SIZE = 1024

class WedTile:
    def __init__(self, page: int = -1, x: int = 0, y: int = 0):
        self.page = page
        self.x = x
        self.y = y

class Binary_Wed(IHaveMetaInfo):
    def __init__(self):
        self.width = 0
        self.height = 0
        self.tileset = ''
        self.tileSize = 0
        self.classic = False
        self.tiles: list[WedTile] = []
        self.pages: list[str | None] = []
        self._index: list[int] = []

    @staticmethod
    async def factory(r, f: FileSource, s):
        data = bytes(r.readBytes(r.length - r.tell()))
        wed = Binary_Wed.read(data)
        if wed.width > 0 and wed.height > 0:
            if not isinstance(s, BinaryArchive): raise Exception(f'Binary_Wed: {wed.tileset}.tis')
            await wed.loadTiles(s)
        return wed

    @staticmethod
    def read(data: bytes) -> Binary_Wed:
        if data is None or len(data) < 32 or data[:8] != b'WED V1.3': raise Exception('Binary_Wed: WED')
        if _u32(data, 8) < 1: raise Exception('Binary_Wed: WED')
        ov = _u32(data, 16)
        _need(data, ov, 24)
        width = _u16(data, ov)
        height = _u16(data, ov + 2)
        tileset = data[ov + 4:ov + 12].split(b'\0', 1)[0].decode('ascii').strip()
        tilemap = _u32(data, ov + 16)
        lookup = _u32(data, ov + 20)
        count = width * height
        if width < 0 or height < 0 or not tileset: raise Exception('Binary_Wed: WED')
        wed = Binary_Wed()
        wed.width = width
        wed.height = height
        wed.tileset = tileset
        wed.tiles = [WedTile() for _ in range(count)]
        wed._index = [-1] * count
        if count == 0: return wed
        _need(data, tilemap, count * 10)
        for i in range(count):
            o = tilemap + i * 10
            frames = _u16(data, o + 2)
            if frames == 0: continue
            at = lookup + _u16(data, o) * 2
            _need(data, at, 2)
            wed._index[i] = _u16(data, at)
        return wed

    async def loadTiles(self, arc: BinaryArchive) -> None:
        name = self.tileset + '.tis'
        hit = _find(arc, name)
        if hit is None: raise Exception(f'Binary_Wed: {name}')
        raw = await arc.getData(hit)
        data = raw.getvalue() if hasattr(raw, 'getvalue') else (raw if isinstance(raw, (bytes, bytearray)) else raw.read())
        records, tileSize, classic = _records(data)
        self.tileSize = tileSize
        self.classic = classic
        maxPage = -1
        for i, index in enumerate(self._index):
            self.tiles[i] = WedTile()
            if classic or records is None or index < 0: continue
            if index >= len(records): raise Exception('Binary_Wed: tile')
            page, x, y = records[index]
            self.tiles[i] = WedTile(page, x, y)
            if page > maxPage: maxPage = page
        if maxPage < 0:
            self.pages = []
            return
        self.pages = [None] * (maxPage + 1)
        used = {t.page for t in self.tiles if t.page >= 0}
        for page in used:
            file = pageFile(self.tileset, page)
            found = _find(arc, file)
            self.pages[page] = (found.path or file).replace('\\', '/') if found is not None else file

    def getInfoNodes(self, resource=None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        name = os.path.basename(file.path) if file is not None and file.path else 'wed'
        return [
            MetaInfo(None, MetaContent(type = 'Object', name = name, value = self)),
            MetaInfo(f'WED {self.tileset} {self.width}x{self.height}'),
            MetaInfo(f'TileSize: {self.tileSize}'),
            MetaInfo(f'Classic: {self.classic}'),
            MetaInfo(f'Pages: {len(self.pages)}'),
        ]

def pageFile(tileset: str, page: int) -> str:
    body = (tileset[0] + tileset[2:]) if tileset and len(tileset) >= 2 else (tileset or '')
    return f'{body}{page:02d}.pvrz'

def _find(arc: BinaryArchive, name: str):
    files = getattr(arc, 'files', None)
    if not files or not name: return None
    tail = '/' + name
    for file in files:
        path = (file.path or '').replace('\\', '/')
        if path.lower() == name.lower() or path.lower().endswith(tail.lower()): return file
    return None

def _records(data: bytes):
    if data is not None and len(data) >= 24 and data[:8] == b'TIS V1  ':
        count = _u32(data, 8)
        tileSize = _u32(data, 12)
        offset = _u32(data, 20)
        if tileSize != 12: return None, tileSize, True
        _need(data, offset, count * 12)
        return _readRecords(data, offset, count), 12, False
    if data is None or len(data) % 12 != 0: raise Exception('Binary_Wed: tileset')
    return _readRecords(data, 0, len(data) // 12), 12, False

def _readRecords(data: bytes, offset: int, count: int):
    rows = []
    for i in range(count):
        o = offset + i * 12
        rows.append(struct.unpack_from('<iii', data, o))
    return rows

def _need(data: bytes, at: int, n: int) -> None:
    if n == 0: return
    if data is None or at < 0 or n < 0 or at + n > len(data): raise Exception('Binary_Wed: truncated')

def _u16(d: bytes, o: int) -> int: return d[o] | (d[o + 1] << 8)
def _u32(d: bytes, o: int) -> int: return d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24)
