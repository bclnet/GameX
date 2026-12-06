using GameX.Uncore.Formats;
using OpenX.Gfx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace GameX.Embracer.Formats.Infinity;

// PST irongolm.bif GLOW3 frame 0 is 10 00 10 00 08 00 08 00 2A 04 00 00: 16x16, data offset 0x42A, bit 31 clear, 98 payload bytes. Header byte 0x0B is 0.
// pillar.bif BONE has the same 0 and a clear bit 31, and its payload length equals width*height with no 0 byte, so that byte is the RLE color, not "0 means uncompressed".
// 668 of 669 PST V1 BAMs store 0 there; one stores 28. Uncompressed is bit 31 set: irongolm.bif entry 1 frame 0 is 96 00 96 00 01 00 01 00 E0 05 00 80 (0x800005E0), 32 frames, 720000 pixels, file 721504.
// Bit 31 clear is RLE: a byte other than the header color is one pixel, and that color followed by x is (x+1) copies. A run past the frame or a short read is truncated. BAMC V1 is BAMCV1  , a uint32 size, and a zlib stream of a BAM. Cycles follow the frames as uint16 count plus uint16 lookup start. GLOW3 at file+36 is 01 00 00 00 and the lookup at 1064 is 00 00. BONE's lookup is 32 bytes for 16 uint16 indexes.
// BAM V2 is BAM V2  . A frame is width, height, center, then a run of 28-byte blocks: PVRZ page, source x/y, width, height, target x/y. The page is MOS####.PVRZ. A cycle is a contiguous run of frames. https://gibberlings3.github.io/iesdp/file_formats/ie_formats/bam_v2.htm

#region Binary_Bam

public class Binary_Bam : IHaveMetaInfo, ITextureSelect, ITextureFrames {
    public static async Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Bam: truncated");
        return await Read(data, s);
    }

    public static async Task<Binary_Bam> Read(byte[] data, Archive archive) {
        while (data != null && data.Length >= 8 && Encoding.ASCII.GetString(data, 0, 8) == "BAMCV1  ") {
            if (data.Length < 12) throw new FormatException("Binary_Bam: truncated");
            var size = (long)data[8] | ((long)data[9] << 8) | ((long)data[10] << 16) | ((long)data[11] << 24);
            if (size < 0 || size > int.MaxValue) throw new FormatException("Binary_Bam: zlib");
            var payload = new byte[data.Length - 12];
            Buffer.BlockCopy(data, 12, payload, 0, payload.Length);
            data = Binary_Pvrz.Inflate(payload, (int)size, "Binary_Bam: zlib");
        }
        if (data == null || data.Length < 8) throw new FormatException("Binary_Bam: truncated");
        if (Encoding.ASCII.GetString(data, 0, 8) == "BAM V2  ") return await FromV2(data, archive);
        return new Binary_Bam(new BinaryReader(new MemoryStream(data)));
    }

    public readonly int FrameCount;
    readonly GfxSpriteSheet _sheet;
    readonly List<(byte[] rgba, int w, int h, int cx, int cy)> _pics;
    readonly List<int[]> _cycles;
    public IReadOnlyList<string> SelectNames { get; }
    public int Cycle { get; private set; }
    int _frame;
    byte[] _bytes = [];
    int _width = 1, _height = 1;
    public GfxSpriteSheet ToSheet() => _sheet;
    public int Width => _width;
    public int Height => _height;
    public int Depth => 1;
    public int MipMaps => 1;
    public TextureFlags TexFlags => 0;
    public int Fps => 66;
    public int MaxId => _cycles.Count + 1;
    public void Select(int id) { if (id == _cycles.Count) ShowSheet(); else Show(id, 0); }
    public bool HasFrames => Cycle >= 0 && Cycle < _cycles.Count && _cycles[Cycle].Length > 1;
    public bool NextFrame() {
        if (!HasFrames) return false;
        Show(Cycle, _frame + 1);
        return true;
    }

    // The explorer draws the current frame of the cycle, on that cycle's canvas.
    public T Create<T>(string platform, Func<object, T> func)
        => func(new TextureAsBytes(_bytes, (TextureFormat.RGBA32, TexturePixel.Unknown), new[] { 0.._bytes.Length }));

    static byte[] ReadRle(BinaryReader r, int n, byte color) {
        var idx = new byte[n];
        var i = 0;
        while (i < n) {
            if (r.BaseStream.Position >= r.BaseStream.Length) throw new FormatException("Binary_Bam: truncated");
            var b = r.ReadByte();
            if (b != color) { idx[i++] = b; continue; }
            if (r.BaseStream.Position >= r.BaseStream.Length) throw new FormatException("Binary_Bam: truncated");
            var run = r.ReadByte() + 1;
            if (i + run > n) throw new FormatException("Binary_Bam: truncated");
            for (var k = 0; k < run; k++) idx[i++] = color;
        }
        return idx;
    }

    public Binary_Bam(BinaryReader r) {
        var sigBytes = r.ReadBytes(8);
        if (sigBytes.Length != 8) throw new FormatException("Binary_Bam: truncated");
        var sig = Encoding.ASCII.GetString(sigBytes);
        while (sig == "BAMCV1  ") {
            var size32 = r.ReadUInt32();
            if (size32 > int.MaxValue) throw new FormatException("Binary_Bam: zlib");
            var left = r.BaseStream.Length - r.BaseStream.Position;
            if (left < 0 || left > int.MaxValue) throw new FormatException("Binary_Bam: truncated");
            var data = r.ReadBytes((int)left);
            if (data.Length != left) throw new FormatException("Binary_Bam: truncated");
            var raw = Binary_Pvrz.Inflate(data, (int)size32, "Binary_Bam: zlib");
            r = new BinaryReader(new MemoryStream(raw));
            sigBytes = r.ReadBytes(8);
            if (sigBytes.Length != 8) throw new FormatException("Binary_Bam: truncated");
            sig = Encoding.ASCII.GetString(sigBytes);
        }
        if (sig != "BAM V1  ") throw new FormatException("Binary_Bam: not BAM V1");
        FrameCount = r.ReadUInt16();
        var cycleCount = r.ReadByte();
        var rleColor = r.ReadByte();
        var frameOfs = r.ReadUInt32();
        var paletteOfs = r.ReadUInt32();
        var lookupOfs = r.ReadUInt32();
        var len = r.BaseStream.Length;
        void Need(long at, long n) { if (at < 0 || n < 0 || at + n > len) throw new FormatException("Binary_Bam: truncated"); }

        Need(frameOfs, 12L * FrameCount + 4L * cycleCount);
        r.Seek(frameOfs);
        var frames = new (int w, int h, int cx, int cy, uint data)[FrameCount];
        for (var i = 0; i < FrameCount; i++) {
            var w = r.ReadUInt16();
            var h = r.ReadUInt16();
            var cx = r.ReadInt16();
            var cy = r.ReadInt16();
            frames[i] = (w, h, cx, cy, r.ReadUInt32());
        }
        var heads = new (int count, int first)[cycleCount];
        for (var i = 0; i < cycleCount; i++) heads[i] = (r.ReadUInt16(), r.ReadUInt16());

        Need(paletteOfs, 1024);
        r.Seek(paletteOfs);
        var pal = r.ReadBytes(1024);
        if (pal.Length != 1024) throw new FormatException("Binary_Bam: truncated");

        var cells = new List<(byte[] rgba, int width, int height, float duration)>(FrameCount);
        var pics = new List<(byte[] rgba, int w, int h, int cx, int cy)>(FrameCount);
        foreach (var (w, h, cx, cy, data) in frames) {
            var n = (long)w * h;
            if (n > int.MaxValue) throw new FormatException("Binary_Bam: truncated");
            var at = (long)(data & 0x7FFFFFFFu);
            byte[] idx;
            if ((data & 0x80000000) != 0) {
                Need(at, n);
                r.Seek(at);
                idx = r.ReadBytes((int)n);
                if (idx.Length != n) throw new FormatException("Binary_Bam: truncated");
            } else {
                if (at > len) throw new FormatException("Binary_Bam: truncated");
                r.Seek(at);
                idx = ReadRle(r, (int)n, rleColor);
            }
            var rgba = new byte[idx.Length * 4];
            for (var i = 0; i < idx.Length; i++) {
                var p = idx[i];
                var o = p * 4;
                rgba[i * 4] = pal[o + 2];
                rgba[i * 4 + 1] = pal[o + 1];
                rgba[i * 4 + 2] = pal[o];
                rgba[i * 4 + 3] = p == 0 ? (byte)0 : pal[o + 3] == 0 ? (byte)255 : pal[o + 3];
            }
            cells.Add((rgba, w, h, 0.1f));
            pics.Add((rgba, w, h, cx, cy));
        }

        var anims = new List<(string name, int[] frames)>();
        if (lookupOfs != 0) {
            foreach (var (count, first) in heads) {
                Need(lookupOfs + 2L * first, 2L * count);
                r.Seek(lookupOfs + 2L * first);
                var idx = new int[count];
                for (var k = 0; k < count; k++) idx[k] = r.ReadUInt16();
                anims.Add(($"{anims.Count}", idx));
            }
        }
        _pics = pics;
        _cycles = CyclesOf(anims, FrameCount);
        SelectNames = NamesOf(_cycles);
        _sheet = GfxSpriteSheet.Pack(cells, anims);
        ShowSheet();
    }

    Binary_Bam(int frameCount, GfxSpriteSheet sheet, List<(byte[] rgba, int w, int h, int cx, int cy)> pics, List<int[]> cycles) {
        FrameCount = frameCount;
        _sheet = sheet;
        _pics = pics;
        _cycles = cycles;
        SelectNames = NamesOf(cycles);
        ShowSheet();
    }

    static List<int[]> CyclesOf(List<(string name, int[] frames)> anims, int frameCount) {
        if (anims.Count == 0) {
            var all = new int[frameCount];
            for (var i = 0; i < frameCount; i++) all[i] = i;
            return [all];
        }
        var cycles = new List<int[]>(anims.Count);
        foreach (var anim in anims) cycles.Add(anim.frames);
        return cycles;
    }

    static string[] NamesOf(List<int[]> cycles) {
        var names = new string[cycles.Count + 1];
        for (var i = 0; i < cycles.Count; i++) names[i] = $"{i} ({cycles[i].Length})";
        names[cycles.Count] = "Sheet";
        return names;
    }

    // One cycle shares NearInfinity's canvas: x1 = min(-cx), y1 = min(-cy), x2 = max(w-cx), y2 = max(h-cy).
    static (int x1, int y1, int w, int h) Bounds(List<(byte[] rgba, int w, int h, int cx, int cy)> pics, int[] indexes) {
        var x1 = int.MaxValue; var y1 = int.MaxValue; var x2 = int.MinValue; var y2 = int.MinValue;
        var any = false;
        foreach (var k in indexes) {
            var p = pics[k];
            any = true;
            if (-p.cx < x1) x1 = -p.cx;
            if (-p.cy < y1) y1 = -p.cy;
            if (p.w - p.cx > x2) x2 = p.w - p.cx;
            if (p.h - p.cy > y2) y2 = p.h - p.cy;
        }
        if (!any) return (0, 0, 1, 1);
        var w = x2 - x1 + 1; var h = y2 - y1 + 1;
        if (w < 1) w = 1;
        if (h < 1) h = 1;
        return (x1, y1, w, h);
    }

    static void Place(byte[] dst, int dw, int dh, byte[] src, int sw, int sh, int dx, int dy) {
        if (sw <= 0 || sh <= 0 || src == null || src.Length == 0) return;
        var x0 = Math.Max(0, dx); var y0 = Math.Max(0, dy);
        var x1 = Math.Min(dw, dx + sw); var y1 = Math.Min(dh, dy + sh);
        if (x0 >= x1 || y0 >= y1) return;
        var row = (x1 - x0) * 4;
        for (var y = y0; y < y1; y++) {
            var s = ((y - dy) * sw + (x0 - dx)) * 4;
            var d = (y * dw + x0) * 4;
            if (s < 0 || s + row > src.Length || d < 0 || d + row > dst.Length) continue;
            Buffer.BlockCopy(src, s, dst, d, row);
        }
    }

    void Show(int cycle, int frame) {
        if (_cycles.Count == 0) { _bytes = new byte[4]; _width = 1; _height = 1; Cycle = 0; _frame = 0; return; }
        if (cycle < 0) cycle = 0;
        if (cycle >= _cycles.Count) cycle = _cycles.Count - 1;
        var indexes = _cycles[cycle];
        if (indexes.Length == 0) { _bytes = new byte[4]; _width = 1; _height = 1; Cycle = cycle; _frame = 0; return; }
        frame %= indexes.Length;
        if (frame < 0) frame += indexes.Length;
        var (x1, y1, cw, ch) = Bounds(_pics, indexes);
        if ((long)cw * ch > int.MaxValue / 4) throw new FormatException("Binary_Bam: truncated");
        var canvas = new byte[cw * ch * 4];
        var pic = _pics[indexes[frame]];
        Place(canvas, cw, ch, pic.rgba, pic.w, pic.h, -x1 - pic.cx, -y1 - pic.cy);
        _bytes = canvas;
        _width = cw;
        _height = ch;
        Cycle = cycle;
        _frame = frame;
    }

    // Cycle count is the full atlas. It does not animate.
    void ShowSheet() {
        if (_sheet.Texture is GfxSpriteImage img && img.Rgba != null && img.Rgba.Length > 0) {
            _bytes = (byte[])img.Rgba.Clone();
            _width = img.Width > 0 ? img.Width : 1;
            _height = img.Height > 0 ? img.Height : 1;
        } else { _bytes = new byte[4]; _width = 1; _height = 1; }
        Cycle = _cycles.Count;
        _frame = 0;
    }

    static int Fit(uint v) { if (v > int.MaxValue) throw new FormatException("Binary_Bam: truncated"); return (int)v; }

    static async Task<Binary_Bam> FromV2(byte[] data, Archive archive) {
        using var r = new BinaryReader(new MemoryStream(data));
        var sig = Encoding.ASCII.GetString(r.ReadBytes(8));
        if (sig != "BAM V2  ") throw new FormatException("Binary_Bam: not BAM V1");
        var frameCount = Fit(r.ReadUInt32());
        var cycleCount = Fit(r.ReadUInt32());
        var blockCount = Fit(r.ReadUInt32());
        var frameOfs = r.ReadUInt32();
        var cycleOfs = r.ReadUInt32();
        var blockOfs = r.ReadUInt32();
        var len = r.BaseStream.Length;
        void Need(long at, long n) { if (at < 0 || n < 0 || at + n > len) throw new FormatException("Binary_Bam: truncated"); }
        Need(frameOfs, 12L * frameCount);
        Need(cycleOfs, 4L * cycleCount);
        Need(blockOfs, 28L * blockCount);
        r.BaseStream.Position = frameOfs;
        var frames = new (int w, int h, int cx, int cy, int start, int count)[frameCount];
        for (var i = 0; i < frameCount; i++) {
            var w = r.ReadUInt16();
            var h = r.ReadUInt16();
            var cx = r.ReadInt16();
            var cy = r.ReadInt16();
            frames[i] = (w, h, cx, cy, r.ReadUInt16(), r.ReadUInt16());
        }
        r.BaseStream.Position = cycleOfs;
        var heads = new (int count, int first)[cycleCount];
        for (var i = 0; i < cycleCount; i++) heads[i] = (r.ReadUInt16(), r.ReadUInt16());
        r.BaseStream.Position = blockOfs;
        var blocks = new (int page, int sx, int sy, int w, int h, int dx, int dy)[blockCount];
        for (var i = 0; i < blockCount; i++) {
            var page = r.ReadUInt32();
            if (page >= 100000) throw new FormatException("Binary_Bam: truncated");
            blocks[i] = ((int)page, Fit(r.ReadUInt32()), Fit(r.ReadUInt32()), Fit(r.ReadUInt32()), Fit(r.ReadUInt32()), Fit(r.ReadUInt32()), Fit(r.ReadUInt32()));
        }
        var pages = new Dictionary<int, Binary_Pvrz>();
        var cells = new List<(byte[] rgba, int width, int height, float duration)>(frameCount);
        var pics = new List<(byte[] rgba, int w, int h, int cx, int cy)>(frameCount);
        foreach (var (w, h, cx, cy, start, count) in frames) {
            if ((long)w * h * 4 > int.MaxValue) throw new FormatException("Binary_Bam: truncated");
            if ((long)start + count > blockCount) throw new FormatException("Binary_Bam: truncated");
            var rgba = new byte[w * h * 4];
            for (var i = 0; i < count; i++) {
                var b = blocks[start + i];
                if (!pages.TryGetValue(b.page, out var page)) pages[b.page] = page = await Binary_Mos.LoadPage(archive, b.page);
                Binary_Pvrz.Blit(page, b.sx, b.sy, b.w, b.h, rgba, b.dx, b.dy, w, h);
            }
            cells.Add((rgba, w, h, 0.1f));
            pics.Add((rgba, w, h, cx, cy));
        }
        var anims = new List<(string name, int[] frames)>();
        foreach (var (count, first) in heads) {
            if ((long)first + count > frameCount) throw new FormatException("Binary_Bam: truncated");
            var idx = new int[count];
            for (var k = 0; k < count; k++) idx[k] = first + k;
            anims.Add(($"{anims.Count}", idx));
        }
        return new Binary_Bam(frameCount, GfxSpriteSheet.Pack(cells, anims), pics, CyclesOf(anims, frameCount));
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("Binary_Bam", items: [
            new($"Frames: {FrameCount}"),
            new($"Cycles: {_cycles.Count}"),
            new($"Width: {Width}"),
            new($"Height: {Height}"),
        ]),
    ];
}

#endregion

// PVR v3, or a uint32 uncompressed size plus a zlib stream of one.
// Pixel format 7 is DXT1 and 11 is DXT5. Only mip 0 is uploaded.
// https://gibberlings3.github.io/iesdp/file_formats/ie_formats/pvrz.htm

#region Binary_Pvrz

public class Binary_Pvrz : IHaveMetaInfo, ITexture {
    const uint PvrMagic = 0x03525650;

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Pvrz: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Pvrz Read(byte[] data) {
        if (data == null || data.Length < 4) throw new FormatException("Binary_Pvrz: truncated");
        if (U32(data, 0) != PvrMagic) {
            var size = U32(data, 0);
            if (size > int.MaxValue) throw new FormatException("Binary_Pvrz: zlib");
            var payload = new byte[data.Length - 4];
            Buffer.BlockCopy(data, 4, payload, 0, payload.Length);
            data = Inflate(payload, (int)size, "Binary_Pvrz: zlib");
        }
        return Parse(data);
    }

    public int Width { get; }
    public int Height { get; }
    public int Depth => 0;
    public int MipMaps => 1;
    public TextureFlags TexFlags => 0;
    public (TextureFormat type, TexturePixel pixel) Format { get; }
    public byte[] Bytes { get; }
    readonly Range[] Spans;
    public int Block => Format.type == TextureFormat.DXT1 ? 8 : 16;
    string FormatName => Format.type == TextureFormat.DXT1 ? "DXT1" : "DXT5";

    Binary_Pvrz(int width, int height, (TextureFormat type, TexturePixel pixel) format, byte[] bytes) {
        Width = width;
        Height = height;
        Format = format;
        Bytes = bytes;
        Spans = new[] { 0..bytes.Length };
    }

    public T Create<T>(string platform, Func<object, T> func) => func(new TextureAsBytes(Bytes, Format, Spans));

    public static void Blit(Binary_Pvrz page, int sx, int sy, int w, int h, byte[] dest, int dx, int dy, int destW, int destH) {
        if (page == null || w < 0 || h < 0 || sx < 0 || sy < 0 || dx < 0 || dy < 0
            || (long)sx + w > page.Width || (long)sy + h > page.Height
            || (long)dx + w > destW || (long)dy + h > destH)
            throw new FormatException("Binary_Mos: block");
        if (w == 0 || h == 0) return;
        var blocksX = (page.Width + 3) / 4;
        var x1 = sx + w;
        var y1 = sy + h;
        var px = new byte[64];
        for (var by = sy / 4; by < (y1 + 3) / 4; by++)
            for (var bx = sx / 4; bx < (x1 + 3) / 4; bx++) {
                var at = ((long)by * blocksX + bx) * page.Block;
                if (at < 0 || at + page.Block > page.Bytes.Length) throw new FormatException("Binary_Mos: block");
                if (page.Block == 16) DecodeDxt5(page.Bytes, (int)at, px);
                else DecodeDxt1(page.Bytes, (int)at, px, false);
                for (var py = 0; py < 4; py++)
                    for (var pxI = 0; pxI < 4; pxI++) {
                        var ix = bx * 4 + pxI;
                        var iy = by * 4 + py;
                        if (ix < sx || iy < sy || ix >= x1 || iy >= y1 || ix >= page.Width || iy >= page.Height) continue;
                        var s = (py * 4 + pxI) * 4;
                        var d = ((dy + (iy - sy)) * destW + (dx + (ix - sx))) * 4;
                        dest[d] = px[s];
                        dest[d + 1] = px[s + 1];
                        dest[d + 2] = px[s + 2];
                        dest[d + 3] = px[s + 3];
                    }
            }
    }

    static Binary_Pvrz Parse(byte[] pvr) {
        if (pvr.Length < 52 || U32(pvr, 0) != PvrMagic) throw new FormatException("Binary_Pvrz: PVR");
        var fmt = U64(pvr, 8);
        var cs = U32(pvr, 16);
        var channel = U32(pvr, 20);
        var height = U32(pvr, 24);
        var width = U32(pvr, 28);
        var depth = U32(pvr, 32);
        var surfaces = U32(pvr, 36);
        var faces = U32(pvr, 40);
        var meta = U32(pvr, 48);
        if ((fmt >> 32) != 0 || (fmt != 7 && fmt != 11)) throw new FormatException($"Binary_Pvrz: format {fmt}");
        if (channel != 0) throw new FormatException($"Binary_Pvrz: channel {channel}");
        if (cs > 1) throw new FormatException($"Binary_Pvrz: color {cs}");
        if (depth > 1) throw new FormatException("Binary_Pvrz: depth");
        if (faces != 1 || surfaces > 1) throw new FormatException("Binary_Pvrz: surface");
        if (width == 0 || height == 0 || width > int.MaxValue || height > int.MaxValue) throw new FormatException("Binary_Pvrz: size");
        var block = fmt == 7 ? 8 : 16;
        var mip = (long)((width + 3) / 4) * ((height + 3) / 4) * block;
        var pixel = 52L + meta;
        if (mip > int.MaxValue || pixel < 52 || pixel + mip > pvr.Length) throw new FormatException("Binary_Pvrz: truncated");
        var bytes = new byte[mip];
        Buffer.BlockCopy(pvr, (int)pixel, bytes, 0, (int)mip);
        var format = fmt == 7 ? TextureFormat.DXT1 : TextureFormat.DXT5;
        var pixelFormat = cs == 1 ? TexturePixel.Signed : TexturePixel.Unknown;
        return new Binary_Pvrz((int)width, (int)height, (format, pixelFormat), bytes);
    }

    static void DecodeDxt1(byte[] src, int at, byte[] px, bool alwaysFour) {
        var c0 = src[at] | (src[at + 1] << 8);
        var c1 = src[at + 2] | (src[at + 3] << 8);
        var bits = (uint)src[at + 4] | ((uint)src[at + 5] << 8) | ((uint)src[at + 6] << 16) | ((uint)src[at + 7] << 24);
        var color = new byte[16];
        Rgb565(c0, color, 0);
        Rgb565(c1, color, 4);
        if (alwaysFour || c0 > c1) {
            Mix(color, 0, 4, 2, 1, 3, 8);
            Mix(color, 0, 4, 1, 2, 3, 12);
        }
        else {
            Mix(color, 0, 4, 1, 1, 2, 8);
            color[12] = color[13] = color[14] = color[15] = 0;
        }
        for (var i = 0; i < 16; i++) {
            var code = (int)((bits >> (2 * i)) & 3);
            var s = code * 4;
            var d = i * 4;
            px[d] = color[s];
            px[d + 1] = color[s + 1];
            px[d + 2] = color[s + 2];
            px[d + 3] = color[s + 3];
        }
    }

    static void DecodeDxt5(byte[] src, int at, byte[] px) {
        var a0 = src[at];
        var a1 = src[at + 1];
        DecodeDxt1(src, at + 8, px, true);
        for (var i = 0; i < 16; i++) px[i * 4 + 3] = Alpha(a0, a1, AlphaCode(src, at + 2, i));
    }

    static void Rgb565(int c, byte[] o, int at) {
        var r = (c >> 11) & 31;
        var g = (c >> 5) & 63;
        var b = c & 31;
        o[at] = (byte)((r << 3) | (r >> 2));
        o[at + 1] = (byte)((g << 2) | (g >> 4));
        o[at + 2] = (byte)((b << 3) | (b >> 2));
        o[at + 3] = 255;
    }

    static void Mix(byte[] c, int a, int b, int na, int nb, int d, int at) {
        c[at] = (byte)((na * c[a] + nb * c[b]) / d);
        c[at + 1] = (byte)((na * c[a + 1] + nb * c[b + 1]) / d);
        c[at + 2] = (byte)((na * c[a + 2] + nb * c[b + 2]) / d);
        c[at + 3] = 255;
    }

    static int AlphaCode(byte[] b, int at, int pixel) {
        var bit = pixel * 3;
        var v = 0;
        for (var k = 0; k < 3; k++) {
            var pos = bit + k;
            v |= ((b[at + (pos >> 3)] >> (pos & 7)) & 1) << k;
        }
        return v;
    }

    static byte Alpha(byte a0, byte a1, int code) {
        if (code == 0) return a0;
        if (code == 1) return a1;
        if (a0 > a1) return (byte)(((8 - code) * a0 + (code - 1) * a1) / 7);
        if (code == 6) return 0;
        if (code == 7) return 255;
        return (byte)(((6 - code) * a0 + (code - 1) * a1) / 5);
    }

    internal static byte[] Inflate(byte[] payload, int size, string error) {
        if (size < 0) throw new FormatException(error);
        byte[] got;
        try { got = new BinaryReader(new MemoryStream(payload)).DecompressZlib(payload.Length, size); }
        catch (Exception) { throw new FormatException(error); }
        if (got.Length != size) throw new FormatException(error);
        return got;
    }

    static long U32(byte[] d, int o) => (long)d[o] | ((long)d[o + 1] << 8) | ((long)d[o + 2] << 16) | ((long)d[o + 3] << 24);
    static long U64(byte[] d, int o) => U32(d, o) | (U32(d, o + 4) << 32);

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("Texture", items: [
            new($"Format: {FormatName}"),
            new($"Width: {Width}"),
            new($"Height: {Height}"),
            new($"Mipmaps: {MipMaps}"),
        ]),
    ];
}

#endregion

// MOS V1 is 64px tiles. Palette bytes are B,G,R,A and alpha is forced to 255.
// MOSC V1 is a uint32 length and a zlib stream of a MOS.
// MOS V2 names pages MOS0000.pvrz. FilesByPath is filled only by Process, so the page scan walks Files.
// https://gibberlings3.github.io/iesdp/file_formats/ie_formats/mos_v1.htm

#region Binary_Mos

public class Binary_Mos : IHaveMetaInfo, ITexture {
    public static async Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Mos: truncated");
        return await Read(data, s);
    }

    public static Task<Binary_Mos> Read(byte[] data, Archive archive) {
        if (data != null && data.Length >= 4 && Encoding.ASCII.GetString(data, 0, 4) == "MOSC") data = InflateMosc(data);
        if (data == null || data.Length < 8) throw new FormatException("Binary_Mos: MOS");
        var sig = Encoding.ASCII.GetString(data, 0, 8);
        if (sig == "MOS V1  ") return Task.FromResult(FromV1(data));
        if (sig == "MOS V2  ") return FromV2(data, archive);
        throw new FormatException("Binary_Mos: MOS");
    }

    public int Width { get; }
    public int Height { get; }
    public int Depth => 0;
    public int MipMaps => 1;
    public TextureFlags TexFlags => 0;
    public byte[] Rgba { get; }
    readonly Range[] Spans;

    Binary_Mos(int width, int height, byte[] rgba) {
        Width = width;
        Height = height;
        Rgba = rgba;
        Spans = new[] { 0..rgba.Length };
    }

    public T Create<T>(string platform, Func<object, T> func) => func(new TextureAsBytes(Rgba, (TextureFormat.RGBA32, TexturePixel.Unknown), Spans));

    public static Binary_Mos FromV1(byte[] data) {
        if (data == null || data.Length < 24 || Encoding.ASCII.GetString(data, 0, 8) != "MOS V1  ") throw new FormatException("Binary_Mos: MOS");
        var width = U16(data, 8);
        var height = U16(data, 10);
        var cols = U16(data, 12);
        var rows = U16(data, 14);
        var block = U32(data, 16);
        var palette = U32(data, 20);
        if (block != 64 || palette < 24) throw new FormatException("Binary_Mos: block");
        if (width <= 0 || height <= 0 || cols <= 0 || rows <= 0) throw new FormatException("Binary_Mos: size");
        if ((long)(cols - 1) * 64 >= width || (long)cols * 64 < width || (long)(rows - 1) * 64 >= height || (long)rows * 64 < height)
            throw new FormatException("Binary_Mos: block");
        var countL = (long)cols * rows;
        if (countL > int.MaxValue) throw new FormatException("Binary_Mos: truncated");
        var count = (int)countL;
        if ((long)width * height * 4 > int.MaxValue) throw new FormatException("Binary_Mos: truncated");
        var lookup = palette + (long)count * 1024;
        var pixels = lookup + (long)count * 4;
        Need(data, palette, (long)count * 1024);
        Need(data, lookup, (long)count * 4);
        var rgba = new byte[width * height * 4];
        for (var i = 0; i < count; i++) {
            var col = i % cols;
            var row = i / cols;
            var tw = col == cols - 1 ? width - col * 64 : 64;
            var th = row == rows - 1 ? height - row * 64 : 64;
            if (tw <= 0 || th <= 0) throw new FormatException("Binary_Mos: block");
            var palAt = (int)(palette + (long)i * 1024);
            var src = pixels + U32(data, (int)(lookup + (long)i * 4));
            Need(data, src, (long)tw * th);
            var srcAt = (int)src;
            for (var y = 0; y < th; y++)
                for (var x = 0; x < tw; x++) {
                    var p = data[srcAt + y * tw + x];
                    var o = palAt + p * 4;
                    var d = ((row * 64 + y) * width + (col * 64 + x)) * 4;
                    rgba[d] = data[o + 2];
                    rgba[d + 1] = data[o + 1];
                    rgba[d + 2] = data[o];
                    rgba[d + 3] = 255;
                }
        }
        return new Binary_Mos(width, height, rgba);
    }

    public static Binary_Mos Compose(int width, int height, (int Page, int SrcX, int SrcY, int Width, int Height, int DstX, int DstY)[] blocks, Dictionary<int, Binary_Pvrz> pages) {
        if (width <= 0 || height <= 0 || (long)width * height * 4 > int.MaxValue) throw new FormatException("Binary_Mos: size");
        var rgba = new byte[width * height * 4];
        if (blocks != null)
            foreach (var b in blocks) {
                if (pages == null || !pages.TryGetValue(b.Page, out var page)) throw new FormatException($"Binary_Mos: MOS{b.Page:0000}.pvrz");
                Binary_Pvrz.Blit(page, b.SrcX, b.SrcY, b.Width, b.Height, rgba, b.DstX, b.DstY, width, height);
            }
        return new Binary_Mos(width, height, rgba);
    }

    static async Task<Binary_Mos> FromV2(byte[] data, Archive archive) {
        if (data.Length < 24 || Encoding.ASCII.GetString(data, 0, 8) != "MOS V2  ") throw new FormatException("Binary_Mos: MOS");
        var width = U32(data, 8);
        var height = U32(data, 12);
        var count = U32(data, 16);
        var offset = U32(data, 20);
        if (width <= 0 || height <= 0 || width > int.MaxValue || height > int.MaxValue || count < 0 || offset < 24) throw new FormatException("Binary_Mos: size");
        Need(data, offset, count * 28L);
        var blocks = new (int Page, int SrcX, int SrcY, int Width, int Height, int DstX, int DstY)[count];
        var pages = new Dictionary<int, Binary_Pvrz>();
        for (var i = 0; i < count; i++) {
            var o = (int)(offset + i * 28L);
            var page = U32(data, o);
            if (page < 0 || page >= 100000) throw new FormatException("Binary_Mos: block");
            blocks[i] = ((int)page, (int)U32(data, o + 4), (int)U32(data, o + 8), (int)U32(data, o + 12), (int)U32(data, o + 16), (int)U32(data, o + 20), (int)U32(data, o + 24));
            if (!pages.ContainsKey((int)page)) pages[(int)page] = await LoadPage(archive, (int)page);
        }
        return Compose((int)width, (int)height, blocks, pages);
    }

    internal static async Task<Binary_Pvrz> LoadPage(Archive archive, int page) {
        var name = $"MOS{page:0000}.pvrz";
        if (archive is not BinaryArchive arc || arc.Files == null) throw new FormatException($"Binary_Mos: {name}");
        FileSource hit = null;
        var tail = "/" + name;
        foreach (var file in arc.Files) {
            var path = (file.Path ?? "").Replace('\\', '/');
            if (path.Equals(name, StringComparison.OrdinalIgnoreCase) || path.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) { hit = file; break; }
        }
        if (hit == null) throw new FormatException($"Binary_Mos: {name}");
        using var stream = await arc.ReadData(hit);
        using var r = new BinaryReader(stream);
        var n = checked((int)r.BaseStream.Length);
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException($"Binary_Mos: {name}");
        return Binary_Pvrz.Read(data);
    }

    static byte[] InflateMosc(byte[] data) {
        if (data.Length < 12 || Encoding.ASCII.GetString(data, 0, 8) != "MOSCV1  ") throw new FormatException("Binary_Mos: version");
        var size = U32(data, 8);
        if (size > int.MaxValue) throw new FormatException("Binary_Mos: zlib");
        var payload = new byte[data.Length - 12];
        Buffer.BlockCopy(data, 12, payload, 0, payload.Length);
        return Binary_Pvrz.Inflate(payload, (int)size, "Binary_Mos: zlib");
    }

    static void Need(byte[] data, long at, long n) {
        if (n == 0) return;
        if (at < 0 || n < 0 || at + n > data.Length) throw new FormatException("Binary_Mos: truncated");
    }

    static int U16(byte[] d, int o) => d[o] | (d[o + 1] << 8);
    static long U32(byte[] d, int o) => (long)d[o] | ((long)d[o + 1] << 8) | ((long)d[o + 2] << 16) | ((long)d[o + 3] << 24);

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("Texture", items: [
            new($"Format: RGBA32"),
            new($"Width: {Width}"),
            new($"Height: {Height}"),
            new($"Mipmaps: {MipMaps}"),
        ]),
    ];
}

#endregion
