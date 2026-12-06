from __future__ import annotations
import os, zlib
from io import BytesIO
from openx.core import BinaryReader
from openx.gfx import GfxSpriteSheet, ITexture, ITextureFrames, ITextureSelect, TextureAsBytes, TextureFormat, TexturePixel
from gamex import BinaryArchive, FileSource, MetaInfo, MetaContent, IHaveMetaInfo
from gamex.families.Uncore.formats.compression import decompressZlib

# PST irongolm.bif GLOW3 frame 0 is 10 00 10 00 08 00 08 00 2A 04 00 00: 16x16, data offset 0x42A, bit 31 clear, 98 payload bytes. Header byte 0x0B is 0.
# pillar.bif BONE has the same 0 and a clear bit 31, and its payload length equals width*height with no 0 byte, so that byte is the RLE color, not "0 means uncompressed".
# 668 of 669 PST V1 BAMs store 0 there; one stores 28. Uncompressed is bit 31 set: irongolm.bif entry 1 frame 0 is 96 00 96 00 01 00 01 00 E0 05 00 80 (0x800005E0), 32 frames, 720000 pixels, file 721504.
# Bit 31 clear is RLE: a byte other than the header color is one pixel, and that color followed by x is (x+1) copies. A run past the frame or a short read is truncated. BAMC V1 is BAMCV1  , a uint32 size, and a zlib stream of a BAM. Cycles follow the frames as uint16 count plus uint16 lookup start. GLOW3 at file+36 is 01 00 00 00 and the lookup at 1064 is 00 00. BONE's lookup is 32 bytes for 16 uint16 indexes.
# BAM V2 is BAM V2  . A frame is width, height, center, then a run of 28-byte blocks: PVRZ page, source x/y, width, height, target x/y. The page is MOS####.PVRZ. A cycle is a contiguous run of frames. https://gibberlings3.github.io/iesdp/file_formats/ie_formats/bam_v2.htm

#region Binary_Bam

def _readBamRle(r: BinaryReader, n: int, color: int) -> bytearray:
    idx = bytearray(n)
    i = 0
    while i < n:
        if r.atEnd(): raise Exception('Binary_Bam: truncated')
        b = r.readByte()
        if b != color:
            idx[i] = b; i += 1; continue
        if r.atEnd(): raise Exception('Binary_Bam: truncated')
        run = r.readByte() + 1
        if i + run > n: raise Exception('Binary_Bam: truncated')
        for _k in range(run):
            idx[i] = color; i += 1
    return idx

def _i16(v: int) -> int:
    return v - 65536 if v >= 32768 else v

# One cycle shares NearInfinity's canvas: x1 = min(-cx), y1 = min(-cy), x2 = max(w-cx), y2 = max(h-cy).
def _bamBounds(pics, indexes):
    x1 = y1 = 1 << 30
    x2 = y2 = -(1 << 30)
    any = False
    for k in indexes:
        _rgba, w, h, cx, cy = pics[k]
        any = True
        x1 = min(x1, -cx); y1 = min(y1, -cy)
        x2 = max(x2, w - cx); y2 = max(y2, h - cy)
    if not any: return 0, 0, 1, 1
    return x1, y1, max(1, x2 - x1 + 1), max(1, y2 - y1 + 1)

def _bamPlace(dst, dw, dh, src, sw, sh, dx, dy):
    if sw <= 0 or sh <= 0 or not src: return
    x0 = 0 if dx < 0 else dx
    y0 = 0 if dy < 0 else dy
    x1 = dw if dx + sw > dw else dx + sw
    y1 = dh if dy + sh > dh else dy + sh
    if x0 >= x1 or y0 >= y1: return
    row = (x1 - x0) * 4
    for y in range(y0, y1):
        s = ((y - dy) * sw + (x0 - dx)) * 4
        d = (y * dw + x0) * 4
        dst[d:d + row] = src[s:s + row]

# Binary_Bam
class Binary_Bam(IHaveMetaInfo, ITextureSelect, ITextureFrames):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s):
        data = bytes(r.readBytes(r.length - r.tell()))
        return Binary_Bam.read(data, s)

    @staticmethod
    def read(data: bytes, archive=None):
        while data is not None and len(data) >= 8 and data[:8] == b'BAMCV1  ':
            if len(data) < 12: raise Exception('Binary_Bam: truncated')
            size = _u32(data, 8)
            data = _inflate(data[12:], size, 'Binary_Bam: zlib')
        if data is None or len(data) < 8: raise Exception('Binary_Bam: truncated')
        if data[:8] == b'BAM V2  ': return Binary_Bam._fromV2(data, archive)
        return Binary_Bam(BinaryReader(BytesIO(data)))

    def __init__(self, r: BinaryReader):
        while True:
            sig = bytes(r.readBytes(8))
            if len(sig) != 8: raise Exception('Binary_Bam: truncated')
            if sig != b'BAMCV1  ': break
            size = r.readUInt32()
            payload = bytes(r.readBytes(r.length - r.tell()))
            raw = _inflate(payload, size, 'Binary_Bam: zlib')
            r = BinaryReader(BytesIO(raw))
        if sig != b'BAM V1  ': raise Exception('Binary_Bam: not BAM V1')
        self.frameCount = r.readUInt16()
        cycleCount = r.readByte()
        rleColor = r.readByte()
        frameOfs = r.readUInt32()
        paletteOfs = r.readUInt32()
        lookupOfs = r.readUInt32()
        length = r.length
        def need(at, n):
            if at < 0 or n < 0 or at + n > length: raise Exception('Binary_Bam: truncated')
        need(frameOfs, 12 * self.frameCount + 4 * cycleCount)
        r.seek(frameOfs)
        frames = []
        for _ in range(self.frameCount):
            w = r.readUInt16(); h = r.readUInt16(); cx = r.readInt16(); cy = r.readInt16()
            frames.append((w, h, cx, cy, r.readUInt32()))
        heads = [(r.readUInt16(), r.readUInt16()) for _ in range(cycleCount)]
        need(paletteOfs, 1024)
        r.seek(paletteOfs)
        pal = r.readBytes(1024)
        if len(pal) != 1024: raise Exception('Binary_Bam: truncated')
        cells = []
        pics = []
        for w, h, cx, cy, data in frames:
            n = w * h
            at = data & 0x7FFFFFFF
            if (data & 0x80000000) != 0:
                need(at, n)
                r.seek(at)
                idx = r.readBytes(n)
                if len(idx) != n: raise Exception('Binary_Bam: truncated')
            else:
                if at > length: raise Exception('Binary_Bam: truncated')
                r.seek(at)
                idx = _readBamRle(r, n, rleColor)
            rgba = bytearray(n * 4)
            for i, p in enumerate(idx):
                o = p * 4
                rgba[i * 4] = pal[o + 2]
                rgba[i * 4 + 1] = pal[o + 1]
                rgba[i * 4 + 2] = pal[o]
                rgba[i * 4 + 3] = 0 if p == 0 else (255 if pal[o + 3] == 0 else pal[o + 3])
            pic = (bytes(rgba), w, h, cx, cy)
            pics.append(pic)
            cells.append((pic[0], w, h, 0.1))
        anims = []
        if lookupOfs != 0:
            for count, first in heads:
                need(lookupOfs + 2 * first, 2 * count)
                r.seek(lookupOfs + 2 * first)
                anims.append((str(len(anims)), [r.readUInt16() for _ in range(count)]))
        self._finish(pics, cells, anims)

    @staticmethod
    def _fit(v: int) -> int:
        if v > 2 ** 31 - 1: raise Exception('Binary_Bam: truncated')
        return v

    @staticmethod
    def _fromV2(data: bytes, archive) -> 'Binary_Bam':
        if len(data) < 32 or data[:8] != b'BAM V2  ': raise Exception('Binary_Bam: not BAM V1')
        frameCount = Binary_Bam._fit(_u32(data, 8))
        cycleCount = Binary_Bam._fit(_u32(data, 12))
        blockCount = Binary_Bam._fit(_u32(data, 16))
        frameOfs = _u32(data, 20)
        cycleOfs = _u32(data, 24)
        blockOfs = _u32(data, 28)
        def need(at, n):
            if at < 0 or n < 0 or at + n > len(data): raise Exception('Binary_Bam: truncated')
        need(frameOfs, 12 * frameCount)
        need(cycleOfs, 4 * cycleCount)
        need(blockOfs, 28 * blockCount)
        frames = []
        for i in range(frameCount):
            o = frameOfs + i * 12
            frames.append((_u16(data, o), _u16(data, o + 2), _i16(_u16(data, o + 4)), _i16(_u16(data, o + 6)), _u16(data, o + 8), _u16(data, o + 10)))
        heads = [(_u16(data, cycleOfs + i * 4), _u16(data, cycleOfs + i * 4 + 2)) for i in range(cycleCount)]
        blocks = []
        for i in range(blockCount):
            o = blockOfs + i * 28
            page = _u32(data, o)
            if page >= 100000: raise Exception('Binary_Bam: truncated')
            blocks.append((page, Binary_Bam._fit(_u32(data, o + 4)), Binary_Bam._fit(_u32(data, o + 8)), Binary_Bam._fit(_u32(data, o + 12)), Binary_Bam._fit(_u32(data, o + 16)), Binary_Bam._fit(_u32(data, o + 20)), Binary_Bam._fit(_u32(data, o + 24))))
        pages = {}
        cells = []
        pics = []
        for w, h, cx, cy, start, count in frames:
            if w * h * 4 > 2 ** 31 - 1: raise Exception('Binary_Bam: truncated')
            if start + count > blockCount: raise Exception('Binary_Bam: truncated')
            rgba = bytearray(w * h * 4)
            for i in range(count):
                page, sx, sy, bw, bh, dx, dy = blocks[start + i]
                if page not in pages: pages[page] = _loadPage(archive, page)
                Binary_Pvrz.blit(pages[page], sx, sy, bw, bh, rgba, dx, dy, w, h)
            pic = (bytes(rgba), w, h, cx, cy)
            pics.append(pic)
            cells.append((pic[0], w, h, 0.1))
        anims = []
        for count, first in heads:
            if first + count > frameCount: raise Exception('Binary_Bam: truncated')
            anims.append((str(len(anims)), list(range(first, first + count))))
        bam = Binary_Bam.__new__(Binary_Bam)
        bam.frameCount = frameCount
        bam._finish(pics, cells, anims)
        return bam

    def _finish(self, pics, cells, anims):
        self._pics = pics
        self._cycles = [list(idx) for _name, idx in anims] if anims else [list(range(len(pics)))]
        self.selectNames = [f'{i} ({len(c)})' for i, c in enumerate(self._cycles)] + ['Sheet']
        self.maxId = len(self._cycles) + 1
        self.fps = 66
        self._sheet = GfxSpriteSheet.pack(cells, anims)
        self._showSheet()

    def _show(self, cycle: int, frame: int) -> None:
        if not self._cycles:
            self._bytes = bytes(4); self._width = 1; self._height = 1; self.cycle = 0; self._frame = 0; return
        cycle = 0 if cycle < 0 else (len(self._cycles) - 1 if cycle >= len(self._cycles) else cycle)
        indexes = self._cycles[cycle]
        if not indexes:
            self._bytes = bytes(4); self._width = 1; self._height = 1; self.cycle = cycle; self._frame = 0; return
        frame %= len(indexes)
        x1, y1, cw, ch = _bamBounds(self._pics, indexes)
        if cw * ch > 2 ** 31 // 4: raise Exception('Binary_Bam: truncated')
        canvas = bytearray(cw * ch * 4)
        rgba, w, h, cx, cy = self._pics[indexes[frame]]
        _bamPlace(canvas, cw, ch, rgba, w, h, -x1 - cx, -y1 - cy)
        self._bytes = bytes(canvas)
        self._width = cw
        self._height = ch
        self.cycle = cycle
        self._frame = frame

    def toSheet(self): return self._sheet

    @property
    def width(self): return self._width
    @property
    def height(self): return self._height
    @property
    def depth(self): return 1
    @property
    def mipMaps(self): return 1
    @property
    def texFlags(self): return 0

    # The explorer draws the current frame of the cycle, on that cycle's canvas.
    def create(self, platform, func):
        return func(TextureAsBytes(self._bytes, (TextureFormat.RGBA32, TexturePixel.Unknown), [range(len(self._bytes))]))

    def select(self, id: int) -> None:
        if id == len(self._cycles): self._showSheet(); return
        self._show(id, 0)

    # The last id is the full atlas. It does not animate.
    def _showSheet(self) -> None:
        tex = self._sheet.texture if self._sheet is not None else None
        rgba = getattr(tex, 'rgba', None) if tex is not None else None
        if rgba:
            self._bytes = bytes(rgba)
            self._width = tex.width or 1
            self._height = tex.height or 1
        else:
            self._bytes = bytes(4); self._width = 1; self._height = 1
        self.cycle = len(self._cycles)
        self._frame = 0

    def hasFrames(self) -> bool:
        c = self.cycle
        return 0 <= c < len(self._cycles) and len(self._cycles[c]) > 1

    def nextFrame(self) -> bool:
        if not self.hasFrames(): return False
        self._show(self.cycle, self._frame + 1)
        return True

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        name = os.path.basename(file.path) if file is not None and file.path else ''
        return [
            MetaInfo(None, MetaContent(type = 'Texture', name = name, value = self)),
            MetaInfo('Binary_Bam', items = [
                MetaInfo(f'Frames: {self.frameCount}'),
                MetaInfo(f'Cycles: {len(self._cycles)}'),
                MetaInfo(f'Width: {self.width}'),
                MetaInfo(f'Height: {self.height}'),
            ]),
        ]

#endregion

# PVR v3, or a uint32 uncompressed size plus a zlib stream of one.
# Pixel format 7 is DXT1 and 11 is DXT5. Only mip 0 is uploaded.
# https://gibberlings3.github.io/iesdp/file_formats/ie_formats/pvrz.htm

#region Binary_Pvrz

class Binary_Pvrz(IHaveMetaInfo, ITexture):
    PvrMagic = 0x03525650

    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s):
        data = bytes(r.readBytes(r.length - r.f.tell()))
        return Binary_Pvrz.read(data)

    @staticmethod
    def read(data: bytes):
        if data is None or len(data) < 4: raise Exception('Binary_Pvrz: truncated')
        if _u32(data, 0) != Binary_Pvrz.PvrMagic:
            size = _u32(data, 0)
            data = _inflate(data[4:], size, 'Binary_Pvrz: zlib')
        return Binary_Pvrz._parse(data)

    def __init__(self, width: int, height: int, format, blob: bytes):
        self.width = width
        self.height = height
        self.depth = 0
        self.mipMaps = 1
        self.texFlags = 0
        self.format = format
        self.bytes = blob
        self.spans = [range(0, len(blob))]

    @property
    def block(self) -> int: return 8 if self.format[0] == TextureFormat.DXT1 else 16

    def create(self, platform: str, func): return func(TextureAsBytes(self.bytes, self.format, self.spans))

    @staticmethod
    def blit(page, sx: int, sy: int, w: int, h: int, dest: bytearray, dx: int, dy: int, destW: int, destH: int) -> None:
        if page is None or w < 0 or h < 0 or sx < 0 or sy < 0 or dx < 0 or dy < 0 or sx + w > page.width or sy + h > page.height or dx + w > destW or dy + h > destH:
            raise Exception('Binary_Mos: block')
        if w == 0 or h == 0: return
        blocksX = (page.width + 3) // 4
        x1 = sx + w
        y1 = sy + h
        px = bytearray(64)
        for by in range(sy // 4, (y1 + 3) // 4):
            for bx in range(sx // 4, (x1 + 3) // 4):
                at = (by * blocksX + bx) * page.block
                if at < 0 or at + page.block > len(page.bytes): raise Exception('Binary_Mos: block')
                if page.block == 16: _decodeDxt5(page.bytes, at, px)
                else: _decodeDxt1(page.bytes, at, px, False)
                for py in range(4):
                    for pxi in range(4):
                        ix = bx * 4 + pxi
                        iy = by * 4 + py
                        if ix < sx or iy < sy or ix >= x1 or iy >= y1 or ix >= page.width or iy >= page.height: continue
                        s = (py * 4 + pxi) * 4
                        d = ((dy + (iy - sy)) * destW + (dx + (ix - sx))) * 4
                        dest[d:d + 4] = px[s:s + 4]

    @staticmethod
    def _parse(pvr: bytes):
        if len(pvr) < 52 or _u32(pvr, 0) != Binary_Pvrz.PvrMagic: raise Exception('Binary_Pvrz: PVR')
        fmt = _u64(pvr, 8)
        cs = _u32(pvr, 16)
        channel = _u32(pvr, 20)
        height = _u32(pvr, 24)
        width = _u32(pvr, 28)
        depth = _u32(pvr, 32)
        surfaces = _u32(pvr, 36)
        faces = _u32(pvr, 40)
        meta = _u32(pvr, 48)
        if (fmt >> 32) != 0 or (fmt != 7 and fmt != 11): raise Exception(f'Binary_Pvrz: format {fmt}')
        if channel != 0: raise Exception(f'Binary_Pvrz: channel {channel}')
        if cs > 1: raise Exception(f'Binary_Pvrz: color {cs}')
        if depth > 1: raise Exception('Binary_Pvrz: depth')
        if faces != 1 or surfaces > 1: raise Exception('Binary_Pvrz: surface')
        if width <= 0 or height <= 0: raise Exception('Binary_Pvrz: size')
        block = 8 if fmt == 7 else 16
        mip = ((width + 3) // 4) * ((height + 3) // 4) * block
        pixel = 52 + meta
        if pixel < 52 or pixel + mip > len(pvr): raise Exception('Binary_Pvrz: truncated')
        blob = bytes(pvr[pixel:pixel + mip])
        format = (TextureFormat.DXT1 if fmt == 7 else TextureFormat.DXT5, TexturePixel.Signed if cs == 1 else TexturePixel.Unknown)
        return Binary_Pvrz(width, height, format, blob)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]:
        name = 'DXT1' if self.format[0] == TextureFormat.DXT1 else 'DXT5'
        return [
            MetaInfo(None, MetaContent(type = 'Texture', name = os.path.basename(file.path), value = self)),
            MetaInfo('Texture', items = [
                MetaInfo(f'Format: {name}'),
                MetaInfo(f'Width: {self.width}'),
                MetaInfo(f'Height: {self.height}'),
                MetaInfo(f'Mipmaps: {self.mipMaps}'),
            ]),
        ]

def _decodeDxt1(src: bytes, at: int, px: bytearray, alwaysFour: bool) -> None:
    c0 = src[at] | (src[at + 1] << 8)
    c1 = src[at + 2] | (src[at + 3] << 8)
    bits = src[at + 4] | (src[at + 5] << 8) | (src[at + 6] << 16) | (src[at + 7] << 24)
    color = bytearray(16)
    _rgb565(c0, color, 0)
    _rgb565(c1, color, 4)
    if alwaysFour or c0 > c1:
        _mix(color, 0, 4, 2, 1, 3, 8)
        _mix(color, 0, 4, 1, 2, 3, 12)
    else:
        _mix(color, 0, 4, 1, 1, 2, 8)
        color[12] = color[13] = color[14] = color[15] = 0
    for i in range(16):
        code = (bits >> (2 * i)) & 3
        s = code * 4
        d = i * 4
        px[d:d + 4] = color[s:s + 4]

def _decodeDxt5(src: bytes, at: int, px: bytearray) -> None:
    a0 = src[at]
    a1 = src[at + 1]
    _decodeDxt1(src, at + 8, px, True)
    for i in range(16): px[i * 4 + 3] = _alpha(a0, a1, _alphaCode(src, at + 2, i))

def _rgb565(c: int, o: bytearray, at: int) -> None:
    r = (c >> 11) & 31
    g = (c >> 5) & 63
    b = c & 31
    o[at] = (r << 3) | (r >> 2)
    o[at + 1] = (g << 2) | (g >> 4)
    o[at + 2] = (b << 3) | (b >> 2)
    o[at + 3] = 255

def _mix(c: bytearray, a: int, b: int, na: int, nb: int, d: int, at: int) -> None:
    c[at] = (na * c[a] + nb * c[b]) // d
    c[at + 1] = (na * c[a + 1] + nb * c[b + 1]) // d
    c[at + 2] = (na * c[a + 2] + nb * c[b + 2]) // d
    c[at + 3] = 255

def _alphaCode(b: bytes, at: int, pixel: int) -> int:
    bit = pixel * 3
    v = 0
    for k in range(3):
        pos = bit + k
        v |= ((b[at + (pos >> 3)] >> (pos & 7)) & 1) << k
    return v

def _alpha(a0: int, a1: int, code: int) -> int:
    if code == 0: return a0
    if code == 1: return a1
    if a0 > a1: return ((8 - code) * a0 + (code - 1) * a1) // 7
    if code == 6: return 0
    if code == 7: return 255
    return ((6 - code) * a0 + (code - 1) * a1) // 5

def _inflate(payload: bytes, size: int, error: str) -> bytes:
    if size < 0: raise Exception(error)
    try: got = zlib.decompress(payload)
    except Exception: raise Exception(error)
    if len(got) != size: raise Exception(error)
    return got

def _u32(d: bytes, o: int) -> int: return d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24)
def _u64(d: bytes, o: int) -> int: return _u32(d, o) | (_u32(d, o + 4) << 32)

#endregion

# MOS V1 is 64px tiles. Palette bytes are B,G,R,A and alpha is forced to 255.
# MOSC V1 is a uint32 length and a zlib stream of a MOS.
# MOS V2 names pages MOS0000.pvrz. filesByPath is filled only by process, so the page scan walks files.
# https://gibberlings3.github.io/iesdp/file_formats/ie_formats/mos_v1.htm

#region Binary_Mos

class Binary_Mos(IHaveMetaInfo, ITexture):
    @staticmethod
    async def factory(r: BinaryReader, f: FileSource, s):
        data = bytes(r.readBytes(r.length - r.f.tell()))
        return Binary_Mos.read(data, s)

    @staticmethod
    def read(data: bytes, archive):
        if data is not None and len(data) >= 4 and data[:4] == b'MOSC': data = _inflateMosc(data)
        if data is None or len(data) < 8: raise Exception('Binary_Mos: MOS')
        sig = data[:8]
        if sig == b'MOS V1  ': return Binary_Mos.fromV1(data)
        if sig == b'MOS V2  ': return Binary_Mos._fromV2(data, archive)
        raise Exception('Binary_Mos: MOS')

    def __init__(self, width: int, height: int, rgba: bytes):
        self.width = width
        self.height = height
        self.depth = 0
        self.mipMaps = 1
        self.texFlags = 0
        self.rgba = rgba
        self.spans = [range(0, len(rgba))]

    def create(self, platform: str, func): return func(TextureAsBytes(self.rgba, (TextureFormat.RGBA32, TexturePixel.Unknown), self.spans))

    @staticmethod
    def fromV1(data: bytes):
        if data is None or len(data) < 24 or data[:8] != b'MOS V1  ': raise Exception('Binary_Mos: MOS')
        width = _u16(data, 8)
        height = _u16(data, 10)
        cols = _u16(data, 12)
        rows = _u16(data, 14)
        block = _u32(data, 16)
        palette = _u32(data, 20)
        if block != 64 or palette < 24: raise Exception('Binary_Mos: block')
        if width <= 0 or height <= 0 or cols <= 0 or rows <= 0: raise Exception('Binary_Mos: size')
        if (cols - 1) * 64 >= width or cols * 64 < width or (rows - 1) * 64 >= height or rows * 64 < height:
            raise Exception('Binary_Mos: block')
        count = cols * rows
        if width * height * 4 > 2 ** 31 - 1: raise Exception('Binary_Mos: truncated')
        lookup = palette + count * 1024
        pixels = lookup + count * 4
        _need(data, palette, count * 1024)
        _need(data, lookup, count * 4)
        rgba = bytearray(width * height * 4)
        for i in range(count):
            col = i % cols
            row = i // cols
            tw = width - col * 64 if col == cols - 1 else 64
            th = height - row * 64 if row == rows - 1 else 64
            if tw <= 0 or th <= 0: raise Exception('Binary_Mos: block')
            palAt = palette + i * 1024
            src = pixels + _u32(data, lookup + i * 4)
            _need(data, src, tw * th)
            for y in range(th):
                for x in range(tw):
                    p = data[src + y * tw + x]
                    o = palAt + p * 4
                    d = ((row * 64 + y) * width + (col * 64 + x)) * 4
                    rgba[d] = data[o + 2]
                    rgba[d + 1] = data[o + 1]
                    rgba[d + 2] = data[o]
                    rgba[d + 3] = 255
        return Binary_Mos(width, height, bytes(rgba))

    @staticmethod
    def compose(width: int, height: int, blocks, pages) -> 'Binary_Mos':
        if width <= 0 or height <= 0 or width * height * 4 > 2 ** 31 - 1: raise Exception('Binary_Mos: size')
        rgba = bytearray(width * height * 4)
        if blocks is not None:
            for b in blocks:
                pageNo = b[0]
                if pages is None or pageNo not in pages: raise Exception(f'Binary_Mos: MOS{pageNo:04d}.pvrz')
                Binary_Pvrz.blit(pages[pageNo], b[1], b[2], b[3], b[4], rgba, b[5], b[6], width, height)
        return Binary_Mos(width, height, bytes(rgba))

    @staticmethod
    def _fromV2(data: bytes, archive):
        if len(data) < 24 or data[:8] != b'MOS V2  ': raise Exception('Binary_Mos: MOS')
        width = _u32(data, 8)
        height = _u32(data, 12)
        count = _u32(data, 16)
        offset = _u32(data, 20)
        if width <= 0 or height <= 0 or count < 0 or offset < 24: raise Exception('Binary_Mos: size')
        _need(data, offset, count * 28)
        blocks = []
        pages = {}
        for i in range(count):
            o = offset + i * 28
            page = _u32(data, o)
            if page < 0 or page >= 100000: raise Exception('Binary_Mos: block')
            blocks.append((page, _u32(data, o + 4), _u32(data, o + 8), _u32(data, o + 12), _u32(data, o + 16), _u32(data, o + 20), _u32(data, o + 24)))
            if page not in pages: pages[page] = _loadPage(archive, page)
        return Binary_Mos.compose(width, height, blocks, pages)

    def getInfoNodes(self, resource: MetaManager = None, file: FileSource = None, tag: object = None) -> list[MetaInfo]: return [
        MetaInfo(None, MetaContent(type = 'Texture', name = os.path.basename(file.path), value = self)),
        MetaInfo('Texture', items = [
            MetaInfo('Format: RGBA32'),
            MetaInfo(f'Width: {self.width}'),
            MetaInfo(f'Height: {self.height}'),
            MetaInfo(f'Mipmaps: {self.mipMaps}'),
        ]),
    ]

def _loadPage(archive, page: int):
    name = f'MOS{page:04d}.pvrz'
    files = getattr(archive, 'files', None) if isinstance(archive, BinaryArchive) else None
    if not files: raise Exception(f'Binary_Mos: {name}')
    tail = '/' + name
    hit = None
    for file in files:
        path = (file.path or '').replace('\\', '/')
        if path.lower() == name.lower() or path.lower().endswith(tail.lower()):
            hit = file
            break
    if hit is None: raise Exception(f'Binary_Mos: {name}')
    stream = archive.readData(hit)
    raw = stream.read() if hasattr(stream, 'read') else bytes(stream)
    return Binary_Pvrz.read(bytes(raw))

def _inflateMosc(data: bytes) -> bytes:
    if len(data) < 12 or data[:8] != b'MOSCV1  ': raise Exception('Binary_Mos: version')
    size = _u32(data, 8)
    return _inflate(data[12:], size, 'Binary_Mos: zlib')

def _need(data: bytes, at: int, n: int) -> None:
    if n == 0: return
    if at < 0 or n < 0 or at + n > len(data): raise Exception('Binary_Mos: truncated')

def _u16(d: bytes, o: int) -> int: return d[o] | (d[o + 1] << 8)

#endregion

def _sampleBam() -> bytes:
    import struct
    pal = bytearray(1024)
    pal[0:4] = bytes([9, 8, 7, 4])
    pal[4:8] = bytes([0, 0, 255, 0])
    buf = bytearray(b'BAM V1  ')
    buf += struct.pack('<HBBIII', 2, 1, 0, 24, 52, 1076)
    buf += struct.pack('<HHhhI', 2, 2, 0, 0, 1080 | 0x80000000)
    buf += struct.pack('<HHhhI', 2, 2, 1, 1, 1084 | 0x80000000)
    buf += struct.pack('<HH', 2, 0)
    buf += pal
    buf += struct.pack('<HH', 0, 1)
    buf += bytes([0, 1, 1, 1, 1, 1, 1, 0])
    return bytes(buf)

def _checkBam() -> None:
    import struct
    bam = Binary_Bam(BinaryReader(BytesIO(_sampleBam())))
    sheet = bam.toSheet()
    assert len(sheet.frames) == 2
    assert sheet.frames[0].duration == 0.1
    assert len(sheet.anims) == 1 and list(sheet.anims[0].frames) == [0, 1]
    rgba = sheet.texture.rgba
    assert rgba[3] == 0 and bytes(rgba[0:4]) == bytes([7, 8, 9, 0])
    assert rgba[7] == 255
    raw = bytearray(_sampleBam())
    assert int.from_bytes(raw[32:36], 'little') == 1080 | 0x80000000
    raw[35] = 0
    # color 0, bytes 0,1,1,1 are two zeros then two ones
    rle = Binary_Bam(BinaryReader(BytesIO(bytes(raw))))
    rgba = rle.toSheet().texture.rgba
    assert bytes(rgba[0:8]) == bytes([7, 8, 9, 0, 7, 8, 9, 0])
    assert bytes(rgba[16:24]) == bytes([255, 0, 0, 255, 255, 0, 0, 255])
    inner = _sampleBam()
    wrapped = b'BAMCV1  ' + struct.pack('<I', len(inner)) + zlib.compress(inner)
    again = Binary_Bam(BinaryReader(BytesIO(wrapped)))
    assert again.frameCount == 2 and again.toSheet().texture.rgba[0:4] == bytes([7, 8, 9, 0])
    # one 2x2 frame, one cycle, no data blocks: the sheet is transparent
    v2 = bytearray(b'BAM V2  ')
    v2 += struct.pack('<IIIIII', 1, 1, 0, 32, 44, 48)
    v2 += struct.pack('<HHhhHH', 2, 2, 0, 0, 0, 0)
    v2 += struct.pack('<HH', 1, 0)
    sheet = Binary_Bam.read(bytes(v2), None).toSheet()
    assert len(sheet.frames) == 1 and list(sheet.anims[0].frames) == [0]
    assert sheet.texture.width == 2 and sheet.texture.height == 2
    assert sheet.texture.rgba == bytes(16)
    nodes = bam.getInfoNodes()
    content = [n.tag for n in nodes if isinstance(n.tag, MetaContent)]
    assert len(content) == 1 and content[0].type == 'Texture' and content[0].value is bam
    uploaded = {}
    bam.create('', lambda x: uploaded.update(bytes = x.bytes, format = x.format) or 1)
    assert uploaded['format'][0] == TextureFormat.RGBA32
    # centers (0,0) and (1,1) share a 4x4 canvas. Frame 0 is drawn at (1,1); its (1,0) pixel is red.
    # Two 2x2 frames pack to a 4x2 atlas. That atlas is the opening view.
    assert bam.width == 4 and bam.height == 2 and bam.cycle == 1 and bam.maxId == 2 and bam.fps == 66
    assert not bam.hasFrames() and bam.selectNames == ['0 (2)', 'Sheet']
    assert len(uploaded['bytes']) == 32 and uploaded['bytes'][3] == 0 and uploaded['bytes'][7] == 255
    bam.select(0)
    assert bam._frame == 0 and bam.width == 4 and bam.height == 4 and bam.hasFrames()
    bam.nextFrame()
    assert bam._frame == 1 and bam._bytes[3] == 255
    bam.select(1)
    assert bam.cycle == 1 and not bam.hasFrames() and bam.width == 4 and bam.height == 2
    sheet = Binary_Bam.read(bytes(v2), None)
    assert sheet.width == 2 and sheet.height == 2 and sheet.cycle == 1 and not sheet.hasFrames()
    sheet.select(0)
    assert sheet.width == 3 and sheet.height == 3 and sheet.cycle == 0 and not sheet.hasFrames()

def _checkPvrzMos() -> None:
    import struct
    pvr = bytearray(52)
    pvr[0:4] = struct.pack('<I', 0x03525650)
    pvr[8:16] = struct.pack('<Q', 7)
    pvr[24:32] = struct.pack('<II', 4, 4)
    pvr[32:44] = struct.pack('<III', 1, 1, 1)
    pvr[44:48] = struct.pack('<I', 1)
    pvr += bytes([0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00])
    raw = bytes(pvr)
    tex = Binary_Pvrz.read(struct.pack('<I', len(raw)) + zlib.compress(raw))
    assert tex.width == 4 and tex.height == 4 and tex.block == 8
    assert tex.bytes == bytes([0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00])
    mos = bytearray(b'MOS V1  ')
    mos += struct.pack('<HHHHII', 64, 64, 1, 1, 64, 24)
    pal = bytearray(1024)
    pal[4:8] = bytes([0, 0, 255, 0])
    mos += pal
    mos += struct.pack('<I', 0)
    mos += bytes([1]) * (64 * 64)
    pic = Binary_Mos.fromV1(bytes(mos))
    assert pic.width == 64 and pic.rgba[0:4] == bytes([255, 0, 0, 255])
    wrapped = b'MOSCV1  ' + struct.pack('<I', len(mos)) + zlib.compress(bytes(mos))
    assert Binary_Mos.read(wrapped, None).rgba[0] == 255
    page = Binary_Pvrz.read(raw)
    out = Binary_Mos.compose(4, 4, [(0, 1, 1, 2, 2, 0, 0)], {0: page})
    assert out.rgba[0:4] == bytes([255, 255, 255, 255]) and out.rgba[8] == 0

if __name__ == '__main__':
    _checkBam()
    _checkPvrzMos()
