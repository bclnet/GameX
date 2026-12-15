using OpenX.Gfx;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;

namespace GameX.EA.Formats.RenderWare;

// GTA III / Vice City version 1 is the directory-at-end form: the sibling .dir has no header and is read to its last byte.
// San Andreas version 2 starts with VER2, then the count, then the entries. A sector is 2048 bytes.
// Bad magic or a short directory throws. ReadData returns one entry and does not read the rest of the img.

#region Binary_RenderWare

/// <summary>
/// Binary_RenderWare
/// </summary>
public class Binary_RenderWare : ArcBinary<Binary_RenderWare> {
    const int Sector = 2048;

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        if (r.BaseStream.Length < 4) throw new FormatException("Binary_RenderWare: bad magic");
        var magic = r.ReadBytes(4);
        if (magic.Length < 4) throw new FormatException("Binary_RenderWare: bad magic");
        source.Files = magic[0] == (byte)'V' && magic[1] == (byte)'E' && magic[2] == (byte)'R' && magic[3] == (byte)'2'
            ? ReadVer2(r)
            : ReadDir(source, r.BaseStream.Length);
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        var size = file.PackedSize;
        if (file.Offset < 0 || size < 0 || size > int.MaxValue || file.Offset > r.BaseStream.Length || size > r.BaseStream.Length - file.Offset)
            throw new FormatException("Binary_RenderWare: short directory");
        r.BaseStream.Position = file.Offset;
        var buf = r.ReadBytes((int)size);
        if (buf.Length != size) throw new FormatException("Binary_RenderWare: short directory");
        return Task.FromResult<Stream>(new MemoryStream(buf));
    }

    static List<FileSource> ReadVer2(BinaryReader r) {
        var length = r.BaseStream.Length;
        if (length < 8) throw new FormatException("Binary_RenderWare: short directory");
        var count = r.ReadUInt32();
        if (count > int.MaxValue || 8L + (long)count * 32L > length) throw new FormatException("Binary_RenderWare: short directory");
        var files = new List<FileSource>((int)count);
        for (var i = 0; i < count; i++) {
            var offset = r.ReadUInt32();
            var streaming = r.ReadUInt16();
            var stored = r.ReadUInt16();
            var name = r.ReadBytes(24);
            if (name.Length != 24) throw new FormatException("Binary_RenderWare: short directory");
            var storedSectors = stored != 0 ? stored : streaming;
            var logicalSectors = streaming != 0 ? streaming : stored;
            files.Add(Entry(i, name, offset, logicalSectors, storedSectors, length));
        }
        return files;
    }

    static List<FileSource> ReadDir(BinaryArchive source, long imgLength) {
        var path = DirOf(source.BinPath);
        if (string.IsNullOrEmpty(path)) throw new FormatException("Binary_RenderWare: bad magic");
        Stream s = null;
        if (File.Exists(path)) s = File.OpenRead(path);
        else if (source.Vfx != null && source.Vfx.FileExists(path)) s = source.Vfx.Open(path);
        if (s == null) throw new FormatException("Binary_RenderWare: bad magic");
        using (s)
        using (var r = new BinaryReader(s)) {
            var length = s.Length;
            if (length == 0 || length % 32 != 0 || length / 32 > int.MaxValue) throw new FormatException("Binary_RenderWare: short directory");
            var count = (int)(length / 32);
            var files = new List<FileSource>(count);
            for (var i = 0; i < count; i++) {
                var offset = r.ReadUInt32();
                var size = r.ReadUInt32();
                var name = r.ReadBytes(24);
                if (name.Length != 24) throw new FormatException("Binary_RenderWare: short directory");
                files.Add(Entry(i, name, offset, size, size, imgLength));
            }
            return files;
        }
    }

    static FileSource Entry(int id, byte[] name, uint sector, uint logical, uint stored, long imgLength) {
        var offset = (long)sector * Sector;
        var packed = (long)stored * Sector;
        if (offset < 0 || packed < 0 || offset > imgLength || packed > imgLength - offset) throw new FormatException("Binary_RenderWare: short directory");
        return new FileSource { Id = id, Path = NameOf(name), Offset = offset, FileSize = (long)logical * Sector, PackedSize = packed };
    }

    static string NameOf(byte[] raw) {
        var n = Array.IndexOf(raw, (byte)0);
        if (n < 0) n = raw.Length;
        return Encoding.ASCII.GetString(raw, 0, n);
    }

    static string DirOf(string path) => string.IsNullOrEmpty(path) ? null : Path.ChangeExtension(path, ".dir");
}

#endregion

// Vice City sound bank. sfx.SDT is 20-byte records and the PCM is the sibling .RAW.
// A record is offset, size, sample rate, loop start, and loop end. Loop end 0xFFFFFFFF is no loop.
// A loop end past the sample is stored. Each sound is named 0000.wav and returned as 16-bit mono PCM.

#region Binary_Sdt

/// <summary>
/// Binary_Sdt
/// </summary>
public class Binary_Sdt : ArcBinary<Binary_Sdt> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var stream = r.BaseStream;
        if (stream.Position != 0) stream.Position = 0;
        var length = stream.Length;
        if (length <= 0 || length > int.MaxValue || length % 20 != 0) throw new FormatException("Binary_Sdt: truncated");
        var data = r.ReadBytes((int)length);
        if (data.Length != length) throw new FormatException("Binary_Sdt: truncated");
        source.Files = Files(data, RawLength(source));
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        var tagBytes = file.Tag as byte[];
        if (tagBytes == null || tagBytes.Length < 12) throw new FormatException("Binary_Sdt: truncated");
        var rate = U32(tagBytes, 0);
        var size = file.PackedSize;
        if (file.Offset < 0 || size <= 0 || size > int.MaxValue) throw new FormatException("Binary_Sdt: truncated");
        using var raw = OpenRaw(source);
        if (file.Offset > raw.Length || size > raw.Length - file.Offset) throw new FormatException("Binary_Sdt: truncated");
        raw.Position = file.Offset;
        var pcm = new byte[(int)size];
        var got = 0;
        while (got < pcm.Length) {
            var n = raw.Read(pcm, got, pcm.Length - got);
            if (n == 0) throw new FormatException("Binary_Sdt: truncated");
            got += n;
        }
        return Task.FromResult<Stream>(new MemoryStream(Wav(pcm, rate)));
    }

    public static List<FileSource> Files(byte[] sdt, long rawLength) {
        if (sdt == null || sdt.Length == 0 || sdt.Length % 20 != 0 || sdt.Length / 20 > int.MaxValue) throw new FormatException("Binary_Sdt: truncated");
        var count = sdt.Length / 20;
        var files = new List<FileSource>(count);
        for (var i = 0; i < count; i++) {
            var o = i * 20;
            var offset = U32(sdt, o);
            var size = U32(sdt, o + 4);
            var rate = U32(sdt, o + 8);
            var loopStart = U32(sdt, o + 12);
            var loopEnd = U32(sdt, o + 16);
            if (size == 0 || (size & 1) != 0 || rate == 0 || size > int.MaxValue) throw new FormatException("Binary_Sdt: truncated");
            if (rawLength < 0 || offset > rawLength || size > rawLength - offset) throw new FormatException("Binary_Sdt: truncated");
            files.Add(new FileSource {
                Id = i,
                Path = i.ToString("D4", CultureInfo.InvariantCulture) + ".wav",
                Offset = offset,
                FileSize = 44L + size,
                PackedSize = size,
                Tag = TagOf(rate, loopStart, loopEnd),
            });
        }
        return files;
    }

    public static byte[] Wav(byte[] pcm, uint rate) {
        if (pcm == null || rate == 0 || rate > 0x7FFFFFFFu || pcm.Length > int.MaxValue - 44) throw new FormatException("Binary_Sdt: truncated");
        var wav = new byte[44 + pcm.Length];
        Put(wav, 0, (byte)'R', (byte)'I', (byte)'F', (byte)'F');
        PutU32(wav, 4, (uint)(36 + pcm.Length));
        Put(wav, 8, (byte)'W', (byte)'A', (byte)'V', (byte)'E');
        Put(wav, 12, (byte)'f', (byte)'m', (byte)'t', (byte)' ');
        PutU32(wav, 16, 16);
        PutU16(wav, 20, 1);
        PutU16(wav, 22, 1);
        PutU32(wav, 24, rate);
        PutU32(wav, 28, rate * 2);
        PutU16(wav, 32, 2);
        PutU16(wav, 34, 16);
        Put(wav, 36, (byte)'d', (byte)'a', (byte)'t', (byte)'a');
        PutU32(wav, 40, (uint)pcm.Length);
        Buffer.BlockCopy(pcm, 0, wav, 44, pcm.Length);
        return wav;
    }

    static long RawLength(BinaryArchive source) {
        using var raw = OpenRaw(source);
        return raw.Length;
    }

    static Stream OpenRaw(BinaryArchive source) {
        var path = RawOf(source.BinPath);
        if (string.IsNullOrEmpty(path)) throw new FormatException("Binary_Sdt: truncated");
        if (File.Exists(path)) return File.OpenRead(path);
        if (source.Vfx != null && source.Vfx.FileExists(path)) {
            var opened = source.Vfx.Open(path);
            if (opened != null) return opened;
        }
        throw new FormatException("Binary_Sdt: truncated");
    }

    static string RawOf(string path) => string.IsNullOrEmpty(path) ? null : Path.ChangeExtension(path, ".RAW");

    static uint U32(byte[] b, int i) => (uint)b[i] | ((uint)b[i + 1] << 8) | ((uint)b[i + 2] << 16) | ((uint)b[i + 3] << 24);

    static byte[] TagOf(uint rate, uint loopStart, uint loopEnd) {
        var tag = new byte[12];
        PutU32(tag, 0, rate);
        PutU32(tag, 4, loopStart);
        PutU32(tag, 8, loopEnd);
        return tag;
    }

    static void Put(byte[] b, int i, byte a, byte c, byte d, byte e) { b[i] = a; b[i + 1] = c; b[i + 2] = d; b[i + 3] = e; }
    static void PutU16(byte[] b, int i, ushort v) { b[i] = (byte)v; b[i + 1] = (byte)(v >> 8); }
    static void PutU32(byte[] b, int i, uint v) { b[i] = (byte)v; b[i + 1] = (byte)(v >> 8); b[i + 2] = (byte)(v >> 16); b[i + 3] = (byte)(v >> 24); }
}

#endregion

// Vice City radio. Each byte is XOR 0x22. The result is an MP3. A short file is truncated.
// A header that is not an MPEG frame is bad magic. KCHAT and VCPR keep a 128-byte ID3v1 tag.

#region Binary_Adf

/// <summary>
/// Binary_Adf
/// </summary>
public class Binary_Adf : IHaveMetaInfo {
    public byte[] Data = [];
    public int Version, Layer, BitRate, SampleRate, Channels;

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Adf: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Adf Read(byte[] data) {
        if (data == null || data.Length < 4) throw new FormatException("Binary_Adf: truncated");
        for (var i = 0; i < data.Length; i++) data[i] ^= 0x22;
        var adf = Header(data);
        adf.Data = data;
        return adf;
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "AudioPlayer", Name = Path.GetFileName(file.Path), Value = new MemoryStream(Data), Tag = ".mp3" }),
        new("Mpeg", items: [
            new($"Version: {Version.ToString(CultureInfo.InvariantCulture)}"),
            new($"Layer: {Layer.ToString(CultureInfo.InvariantCulture)}"),
            new($"BitRate: {BitRate.ToString(CultureInfo.InvariantCulture)}"),
            new($"SampleRate: {SampleRate.ToString(CultureInfo.InvariantCulture)}"),
            new($"Channels: {Channels.ToString(CultureInfo.InvariantCulture)}"),
        ]),
    ];

    static readonly int[] Rate1L1 = [0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448, 0];
    static readonly int[] Rate1L2 = [0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384, 0];
    static readonly int[] Rate1L3 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0];
    static readonly int[] Rate2L1 = [0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256, 0];
    static readonly int[] Rate2 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0];
    static readonly int[] Sr1 = [44100, 48000, 32000];
    static readonly int[] Sr2 = [22050, 24000, 16000];
    static readonly int[] Sr25 = [11025, 12000, 8000];

    static Binary_Adf Header(byte[] data) {
        var verBits = (data[1] >> 3) & 3;
        var layerBits = (data[1] >> 1) & 3;
        if (data[0] != 0xFF || (data[1] & 0xE0) != 0xE0 || verBits == 1 || layerBits == 0) throw new FormatException("Binary_Adf: bad magic");
        var version = verBits == 3 ? 1 : verBits == 2 ? 2 : 25;
        var layer = layerBits == 3 ? 1 : layerBits == 2 ? 2 : 3;
        var index = (data[2] >> 4) & 15;
        var sr = (data[2] >> 2) & 3;
        if (index == 0 || index == 15 || sr == 3) throw new FormatException("Binary_Adf: bad magic");
        var table = version == 1 ? layer == 1 ? Rate1L1 : layer == 2 ? Rate1L2 : Rate1L3 : layer == 1 ? Rate2L1 : Rate2;
        var rates = version == 1 ? Sr1 : version == 2 ? Sr2 : Sr25;
        return new Binary_Adf { Version = version, Layer = layer, BitRate = table[index], SampleRate = rates[sr], Channels = ((data[3] >> 6) & 3) == 3 ? 1 : 2 };
    }
}

#endregion

// Vice City texture dictionary. A chunk is type, size, library id. Type 22 is the dictionary
// and type 21 is one texture. Platform 8 is D3D8. Compression 1 is DXT1, and 1555 is DXT1A.
// 3 is DXT3 and 5 is DXT5. An 8-bit palette is 1024 bytes of RwRGBA (R, G, B, A).
// Only mip 0 is kept. Any other platform throws.

#region Binary_Txd

/// <summary>
/// Binary_Txd
/// </summary>
public class Binary_Txd : IHaveMetaInfo, ITextureSelect {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Txd: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Txd Read(byte[] data) {
        if (data == null || data.Length < 12) throw new FormatException("Binary_Txd: truncated");
        var type = U32(data, 0);
        var size = U32(data, 4);
        if (type != 22) throw new FormatException("Binary_Txd: bad magic");
        if (size > int.MaxValue || 12L + size > data.Length) throw new FormatException("Binary_Txd: truncated");
        var end = 12 + (int)size;
        var at = 12;
        if (!Next(data, ref at, end, out var structType, out var structBody, out var structEnd) || structType != 1 || structEnd - structBody < 4)
            throw new FormatException("Binary_Txd: truncated");
        var count = U32(data, structBody);
        if (count == 0 || count > int.MaxValue || (long)count * 12 > end - at) throw new FormatException(count == 0 ? "Binary_Txd: format" : "Binary_Txd: truncated");
        var faces = new List<Face>((int)count);
        while (faces.Count < count) {
            if (!Next(data, ref at, end, out var child, out var body, out var bodyEnd)) throw new FormatException("Binary_Txd: truncated");
            if (child == 21) faces.Add(ReadNative(data, body, bodyEnd));
        }
        return new Binary_Txd(faces);
    }

    readonly List<Face> Faces;
    int Index;
    public IReadOnlyList<string> SelectNames { get; }
    public int Width => Faces[Index].Width;
    public int Height => Faces[Index].Height;
    public int Depth => 0;
    public int MipMaps => 1;
    public TextureFlags TexFlags => 0;
    public int MaxId => Faces.Count;
    public void Select(int id) { if ((uint)id < (uint)Faces.Count) Index = id; }

    /// <summary>The face whose name matches, ignoring case. An empty name misses.</summary>
    public bool TryFace(string name, out int index) {
        index = -1;
        if (string.IsNullOrEmpty(name)) return false;
        for (var i = 0; i < Faces.Count; i++)
            if (string.Equals(Faces[i].Name, name, StringComparison.OrdinalIgnoreCase)) { index = i; return true; }
        return false;
    }

    Binary_Txd(List<Face> faces) {
        Faces = faces;
        SelectNames = faces.ConvertAll(f => f.Name);
    }

    public T Create<T>(string platform, Func<object, T> func) {
        var face = Faces[Index];
        return func(new TextureAsBytes(face.Bytes, face.Format, [0..face.Bytes.Length]));
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("Texture", items: [
            new($"Count: {Faces.Count}"),
            new($"Name: {Faces[Index].Name}"),
            new($"Format: {FormatName(Faces[Index].Format.type)}"),
            new($"Width: {Width}"),
            new($"Height: {Height}"),
        ])
    ];

    sealed class Face {
        public string Name;
        public int Width;
        public int Height;
        public (TextureFormat type, TexturePixel pixel) Format;
        public byte[] Bytes;
    }

    static Face ReadNative(byte[] data, int at, int end) {
        byte[] native = null;
        while (Next(data, ref at, end, out var child, out var body, out var bodyEnd))
            if (child == 1 && native == null) {
                native = new byte[bodyEnd - body];
                Buffer.BlockCopy(data, body, native, 0, native.Length);
            }
        if (native == null || native.Length < 88) throw new FormatException("Binary_Txd: truncated");
        if (U32(native, 0) != 8) throw new FormatException("Binary_Txd: platform");
        var name = CString(native, 8, 32);
        var raster = U32(native, 72);
        var width = U16(native, 80);
        var height = U16(native, 82);
        var levels = native[85];
        var compression = native[87];
        if (width == 0 || height == 0 || levels == 0) throw new FormatException("Binary_Txd: format");
        var cursor = 88;
        byte[] palette = null;
        if ((raster & 0x2000) != 0) palette = Take(native, ref cursor, 1024);
        else if ((raster & 0x4000) != 0) palette = Take(native, ref cursor, 64);
        byte[] level0 = null;
        for (var i = 0; i < levels; i++) {
            if (native.Length - cursor < 4) throw new FormatException("Binary_Txd: truncated");
            var n = U32(native, cursor);
            cursor += 4;
            var bytes = Take(native, ref cursor, n > int.MaxValue ? -1 : (int)n);
            if (i == 0) level0 = bytes;
        }
        var format = Decode(raster, compression, width, height, palette, level0);
        return new Face { Name = name, Width = width, Height = height, Format = format.format, Bytes = format.bytes };
    }

    static ((TextureFormat type, TexturePixel pixel) format, byte[] bytes) Decode(uint raster, byte compression, int width, int height, byte[] palette, byte[] level0) {
        var blocks = (long)((width + 3) / 4) * ((height + 3) / 4);
        var count = (long)width * height;
        if (count <= 0 || count > int.MaxValue / 4) throw new FormatException("Binary_Txd: format");
        var format = compression switch {
            1 => (raster & 0x0F00) == 0x0100 ? TextureFormat.DXT1A : TextureFormat.DXT1,
            3 => TextureFormat.DXT3,
            5 => TextureFormat.DXT5,
            0 => TextureFormat.RGBA32,
            _ => throw new FormatException("Binary_Txd: format"),
        };
        if (compression != 0) {
            var expect = blocks * (compression == 1 ? 8 : 16);
            if (expect > int.MaxValue || level0.Length != expect) throw new FormatException("Binary_Txd: format");
            return ((format, TexturePixel.Unknown), level0);
        }
        if (palette != null) {
            var pal8 = (raster & 0x2000) != 0;
            var expect = pal8 ? count : (count + 1) / 2;
            if (level0.Length != expect) throw new FormatException("Binary_Txd: format");
            return ((format, TexturePixel.Unknown), ExpandPalette(palette, level0, (int)count, pal8));
        }
        return ((format, TexturePixel.Unknown), ExpandRaw(raster, level0, (int)count));
    }

    static byte[] ExpandPalette(byte[] palette, byte[] indices, int count, bool pal8) {
        var px = new byte[count * 4];
        for (var i = 0; i < count; i++) {
            var index = pal8 ? indices[i] : ((i & 1) == 0 ? indices[i / 2] & 0xF : indices[i / 2] >> 4);
            var p = index * 4;
            if (p + 4 > palette.Length) throw new FormatException("Binary_Txd: format");
            var d = i * 4;
            px[d] = palette[p];
            px[d + 1] = palette[p + 1];
            px[d + 2] = palette[p + 2];
            px[d + 3] = palette[p + 3];
        }
        return px;
    }

    static byte[] ExpandRaw(uint raster, byte[] src, int count) {
        var px = new byte[count * 4];
        var format = raster & 0x0F00;
        if (format == 0x0500) {
            if (src.Length != count * 4) throw new FormatException("Binary_Txd: format");
            for (var i = 0; i < count; i++) { var s = i * 4; px[s] = src[s + 2]; px[s + 1] = src[s + 1]; px[s + 2] = src[s]; px[s + 3] = src[s + 3]; }
        }
        else if (format == 0x0600) {
            if (src.Length != count * 3) throw new FormatException("Binary_Txd: format");
            for (var i = 0; i < count; i++) { var s = i * 3; var d = i * 4; px[d] = src[s + 2]; px[d + 1] = src[s + 1]; px[d + 2] = src[s]; px[d + 3] = 255; }
        }
        else if (format == 0x0200 || format == 0x0100 || format == 0x0300) {
            if (src.Length != count * 2) throw new FormatException("Binary_Txd: format");
            for (var i = 0; i < count; i++) {
                var c = src[i * 2] | (src[i * 2 + 1] << 8);
                var d = i * 4;
                if (format == 0x0200) { px[d] = Scale5((c >> 11) & 31); px[d + 1] = Scale6((c >> 5) & 63); px[d + 2] = Scale5(c & 31); px[d + 3] = 255; }
                else if (format == 0x0100) { px[d] = Scale5((c >> 10) & 31); px[d + 1] = Scale5((c >> 5) & 31); px[d + 2] = Scale5(c & 31); px[d + 3] = (byte)(((c >> 15) & 1) * 255); }
                else { px[d] = (byte)(((c >> 8) & 15) * 17); px[d + 1] = (byte)(((c >> 4) & 15) * 17); px[d + 2] = (byte)((c & 15) * 17); px[d + 3] = (byte)(((c >> 12) & 15) * 17); }
            }
        }
        else throw new FormatException("Binary_Txd: format");
        return px;
    }

    static byte Scale5(int v) => (byte)((v << 3) | (v >> 2));
    static byte Scale6(int v) => (byte)((v << 2) | (v >> 4));
    static string FormatName(TextureFormat type) => type switch {
        TextureFormat.DXT1 => "DXT1", TextureFormat.DXT1A => "DXT1A", TextureFormat.DXT3 => "DXT3", TextureFormat.DXT5 => "DXT5", TextureFormat.RGBA32 => "RGBA32", _ => "Texture",
    };
    static string CString(byte[] raw, int at, int n) {
        var end = at;
        while (end < at + n && raw[end] != 0) end++;
        return Encoding.ASCII.GetString(raw, at, end - at);
    }
    static bool Next(byte[] data, ref int at, int end, out uint type, out int body, out int bodyEnd) {
        type = 0; body = at; bodyEnd = at;
        if (end - at < 12) return false;
        type = U32(data, at);
        var size = U32(data, at + 4);
        if (size > int.MaxValue || (long)at + 12 + size > end) throw new FormatException("Binary_Txd: truncated");
        body = at + 12;
        bodyEnd = body + (int)size;
        at = bodyEnd;
        return true;
    }
    static byte[] Take(byte[] data, ref int at, int n) {
        if (n < 0 || at < 0 || data.Length - at < n) throw new FormatException("Binary_Txd: truncated");
        var bytes = new byte[n];
        Buffer.BlockCopy(data, at, bytes, 0, n);
        at += n;
        return bytes;
    }
    static uint U32(byte[] data, int at) {
        if (at < 0 || data.Length - at < 4) throw new FormatException("Binary_Txd: truncated");
        return (uint)data[at] | ((uint)data[at + 1] << 8) | ((uint)data[at + 2] << 16) | ((uint)data[at + 3] << 24);
    }
    static int U16(byte[] data, int at) {
        if (at < 0 || data.Length - at < 2) throw new FormatException("Binary_Txd: truncated");
        return data[at] | (data[at + 1] << 8);
    }
}

#endregion

// A clump is type 16. A frame is 56 bytes: right, up, at, pos, parent, flags.
// Geometry below 0x34000 stores 12 bytes of surface color, then prelit colors, uvs, and triangles.
// Every morph, including 3.1 and 3.3, then stores a sphere and hasVertices, hasNormals.
// Triangles are uint16 v2, v1, material, v3. A native geometry is left empty.

#region Binary_Dff

/// <summary>
/// Binary_Dff
/// </summary>
public class Binary_Dff : IHaveMetaInfo {
    public int Version;
    public Frame[] Frames = [];
    public Geom[] Geoms = [];
    public Atomic[] Atomics = [];
    public string BinPath = "";

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Dff: truncated");
        var dff = Read(data);
        dff.BinPath = f?.Path ?? "";
        return Task.FromResult<object>(dff);
    }

    public static Binary_Dff Read(byte[] data) {
        if (data == null || data.Length < 12) throw new FormatException("Binary_Dff: truncated");
        var at = 0;
        if (!Next(data, ref at, data.Length, out var type, out var body, out var bodyEnd, out var lib)) throw new FormatException("Binary_Dff: truncated");
        if (type != 16) throw new FormatException("Binary_Dff: bad magic");
        at = body;
        var frames = new List<Frame>();
        var geoms = new List<Geom>();
        var atomics = new List<Atomic>();
        while (Next(data, ref at, bodyEnd, out var child, out var childBody, out var childEnd, out _)) {
            if (child == 14) frames.AddRange(ReadFrames(data, childBody, childEnd));
            else if (child == 26) geoms.AddRange(ReadGeomList(data, childBody, childEnd));
            else if (child == 20) atomics.Add(ReadAtomic(data, childBody, childEnd));
        }
        return new Binary_Dff { Version = VersionOf(lib), Frames = [.. frames], Geoms = [.. geoms], Atomics = [.. atomics] };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var verts = 0;
        var tris = 0;
        foreach (var g in Geoms) { verts += g.Positions.Length; tris += g.Indices.Length / 3; }
        return [
            new(null, new MetaContent { Type = "Object", Name = file != null ? Path.GetFileName(file.Path) : "dff", Value = this }),
            new("Model", items: [
                new($"Geometries: {Geoms.Length}"),
                new($"Frames: {Frames.Length}"),
                new($"Atomics: {Atomics.Length}"),
                new($"Vertices: {verts}"),
                new($"Triangles: {tris}"),
            ]),
        ];
    }

    public sealed class Frame {
        public Vector3 Right, Up, At, Pos;
        public int Parent;
        public uint Flags;
    }

    public sealed class Material {
        public string Texture = "";
        public uint Color;
    }

    public sealed class Geom {
        public uint Flags;
        public int Version;
        public Vector3[] Positions = [];
        public Vector3[] Normals = [];
        public Vector2[] UVs = [];
        public int[] Indices = [];
        public int[] MatIds = [];
        public Material[] Materials = [];
    }

    public sealed class Atomic {
        public int Frame;
        public int Geom;
        public uint Flags;
    }

    static Frame[] ReadFrames(byte[] data, int body, int end) {
        var at = body;
        if (!Next(data, ref at, end, out var type, out var st, out var stEnd, out _) || type != 1) throw new FormatException("Binary_Dff: truncated");
        var count = (int)U32(data, st);
        if (count < 0 || (long)count * 56 + 4 > stEnd - st) throw new FormatException("Binary_Dff: truncated");
        var frames = new Frame[count];
        for (var i = 0; i < count; i++) {
            var o = st + 4 + i * 56;
            frames[i] = new Frame {
                Right = V3(data, o), Up = V3(data, o + 12), At = V3(data, o + 24), Pos = V3(data, o + 36),
                Parent = I32(data, o + 48), Flags = U32(data, o + 52),
            };
        }
        return frames;
    }

    static Geom[] ReadGeomList(byte[] data, int body, int end) {
        var list = new List<Geom>();
        var at = body;
        while (Next(data, ref at, end, out var type, out var child, out var childEnd, out var lib))
            if (type == 15) list.Add(ReadGeom(data, child, childEnd, VersionOf(lib)));
        return [.. list];
    }

    static Geom ReadGeom(byte[] data, int body, int end, int version) {
        byte[] structured = null;
        var structVer = version;
        var mats = new List<Material>();
        var at = body;
        while (Next(data, ref at, end, out var type, out var child, out var childEnd, out var lib)) {
            if (type == 1 && structured == null) { structured = Slice(data, child, childEnd - child); structVer = VersionOf(lib); }
            else if (type == 8) mats.AddRange(ReadMaterials(data, child, childEnd));
        }
        if (structured == null) throw new FormatException("Binary_Dff: truncated");
        var geom = ReadGeomStruct(structured, structVer);
        geom.Materials = [.. mats];
        return geom;
    }

    static Geom ReadGeomStruct(byte[] st, int version) {
        if (st.Length < 16) throw new FormatException("Binary_Dff: geometry");
        var flags = U32(st, 0);
        var numTri = (int)U32(st, 4);
        var numVert = (int)U32(st, 8);
        var numMorph = (int)U32(st, 12);
        var geom = new Geom { Flags = flags, Version = version };
        if ((flags & 0x01000000) != 0 || numTri < 0 || numVert < 0 || numMorph < 0) {
            if ((flags & 0x01000000) != 0) return geom;
            throw new FormatException("Binary_Dff: geometry");
        }
        var o = 16;
        if (version < 0x34000) o = Skip(st, o, 12);
        if ((flags & 8) != 0) o = Skip(st, o, (long)numVert * 4);
        if ((flags & 4) != 0) {
            o = Skip(st, o, (long)numVert * 8);
            var uvs = new Vector2[numVert];
            var u = o - numVert * 8;
            for (var i = 0; i < numVert; i++) uvs[i] = new Vector2(F32(st, u + i * 8), F32(st, u + i * 8 + 4));
            geom.UVs = uvs;
        }
        if ((flags & 0x80) != 0) o = Skip(st, o, (long)numVert * 8);
        o = Skip(st, o, (long)numTri * 8);
        var indices = new int[numTri * 3];
        var mats = new int[numTri];
        var tri = o - numTri * 8;
        for (var i = 0; i < numTri; i++) {
            var v2 = U16(st, tri); var v1 = U16(st, tri + 2); var mat = U16(st, tri + 4); var v3 = U16(st, tri + 6);
            tri += 8;
            if (v1 >= numVert || v2 >= numVert || v3 >= numVert) throw new FormatException("Binary_Dff: geometry");
            indices[i * 3] = v2; indices[i * 3 + 1] = v1; indices[i * 3 + 2] = v3;
            mats[i] = mat;
        }
        geom.Indices = indices;
        geom.MatIds = mats;
        Vector3[] pos = [], nrm = [];
        for (var m = 0; m < numMorph; m++) {
            o = Skip(st, o, 16);
            o = Skip(st, o, 8);
            var hasV = I32(st, o - 8);
            var hasN = I32(st, o - 4);
            if (hasV is not (0 or 1) || hasN is not (0 or 1)) throw new FormatException("Binary_Dff: geometry");
            if (hasV != 0) {
                o = Skip(st, o, (long)numVert * 12);
                if (m == 0) {
                    pos = new Vector3[numVert];
                    var p = o - numVert * 12;
                    for (var i = 0; i < numVert; i++) pos[i] = V3(st, p + i * 12);
                }
            }
            if (hasN != 0) {
                o = Skip(st, o, (long)numVert * 12);
                if (m == 0) {
                    nrm = new Vector3[numVert];
                    var p = o - numVert * 12;
                    for (var i = 0; i < numVert; i++) nrm[i] = V3(st, p + i * 12);
                }
            }
        }
        if (o != st.Length) throw new FormatException("Binary_Dff: geometry");
        geom.Positions = pos;
        geom.Normals = nrm;
        return geom;
    }

    static List<Material> ReadMaterials(byte[] data, int body, int end) {
        var list = new List<Material>();
        var at = body;
        while (Next(data, ref at, end, out var type, out var child, out var childEnd, out var lib))
            if (type == 7) list.Add(ReadMaterial(data, child, childEnd, VersionOf(lib)));
        return list;
    }

    static Material ReadMaterial(byte[] data, int body, int end, int version) {
        byte[] st = null;
        var texBody = -1;
        var texEnd = 0;
        var at = body;
        while (Next(data, ref at, end, out var type, out var child, out var childEnd, out _)) {
            if (type == 1 && st == null) st = Slice(data, child, childEnd - child);
            else if (type == 6 && texBody < 0) { texBody = child; texEnd = childEnd; }
        }
        if (st == null || st.Length < 16 || (version >= 0x30400 && st.Length < 28)) throw new FormatException("Binary_Dff: truncated");
        var name = "";
        if ((int)U32(st, 12) != 0 && texBody >= 0) name = FirstString(data, texBody, texEnd);
        return new Material { Texture = name, Color = U32(st, 4) };
    }

    static string FirstString(byte[] data, int body, int end) {
        var at = body;
        while (Next(data, ref at, end, out var type, out var child, out var childEnd, out _))
            if (type == 2) return CString(data, child, childEnd - child);
        return "";
    }

    static Atomic ReadAtomic(byte[] data, int body, int end) {
        var at = body;
        if (!Next(data, ref at, end, out var type, out var st, out var stEnd, out _) || type != 1 || stEnd - st < 16) throw new FormatException("Binary_Dff: truncated");
        return new Atomic { Frame = (int)U32(data, st), Geom = (int)U32(data, st + 4), Flags = U32(data, st + 8) };
    }

    static int VersionOf(uint lib) => (lib & 0xFFFF0000) != 0
        ? (int)((((lib >> 14) & 0x3FF00) + 0x30000) | ((lib >> 16) & 0x3F))
        : (int)(lib << 8);

    static int Skip(byte[] st, int o, long n) {
        if (n < 0 || o < 0 || n > st.Length - o) throw new FormatException("Binary_Dff: geometry");
        return o + (int)n;
    }
    static byte[] Slice(byte[] data, int at, int n) {
        if (n < 0 || at < 0 || data.Length - at < n) throw new FormatException("Binary_Dff: truncated");
        var bytes = new byte[n];
        Buffer.BlockCopy(data, at, bytes, 0, n);
        return bytes;
    }
    static bool Next(byte[] data, ref int at, int end, out uint type, out int body, out int bodyEnd, out uint lib) {
        type = 0; body = at; bodyEnd = at; lib = 0;
        if (end - at < 12) return false;
        type = U32(data, at);
        var size = U32(data, at + 4);
        lib = U32(data, at + 8);
        if (size > int.MaxValue || (long)at + 12 + size > end) throw new FormatException("Binary_Dff: truncated");
        body = at + 12;
        bodyEnd = body + (int)size;
        at = bodyEnd;
        return true;
    }
    static uint U32(byte[] data, int at) {
        if (at < 0 || data.Length - at < 4) throw new FormatException("Binary_Dff: truncated");
        return (uint)data[at] | ((uint)data[at + 1] << 8) | ((uint)data[at + 2] << 16) | ((uint)data[at + 3] << 24);
    }
    static int I32(byte[] data, int at) => (int)U32(data, at);
    static int U16(byte[] data, int at) {
        if (at < 0 || data.Length - at < 2) throw new FormatException("Binary_Dff: truncated");
        return data[at] | (data[at + 1] << 8);
    }
    static float F32(byte[] data, int at) => BitConverter.Int32BitsToSingle(I32(data, at));
    static Vector3 V3(byte[] data, int at) => new(F32(data, at), F32(data, at + 4), F32(data, at + 8));
    static string CString(byte[] raw, int at, int n) {
        var end = at;
        while (end < at + n && raw[end] != 0) end++;
        return Encoding.ASCII.GetString(raw, at, end - at);
    }
}

#endregion

// COLL is version 1, packed back to back. Three Vice City peds are one byte short, so the counts sit at 71.
// cop's box count does not fit in the model; the vertices and faces after that count do. COL2, COL3, and COL4 are rejected.

#region Binary_Col

/// <summary>
/// Binary_Col
/// </summary>
public class Binary_Col : IHaveMetaInfo {
    public Model[] Models = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Col: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Col Read(byte[] data) {
        if (data == null || data.Length < 8) throw new FormatException("Binary_Col: truncated");
        var offs = new List<int>();
        for (var i = 0; i + 4 <= data.Length; i++) {
            if (data[i] != (byte)'C' || data[i + 1] != (byte)'O' || data[i + 2] != (byte)'L') continue;
            var kind = data[i + 3];
            if (kind == (byte)'L' || kind == (byte)'2' || kind == (byte)'3' || kind == (byte)'4') offs.Add(i);
        }
        if (offs.Count == 0 || offs[0] != 0) throw new FormatException("Binary_Col: bad magic");
        var models = new Model[offs.Count];
        for (var n = 0; n < offs.Count; n++) {
            var at = offs[n];
            var end = n + 1 < offs.Count ? offs[n + 1] : data.Length;
            if (data[at + 3] != (byte)'L') throw new FormatException("Binary_Col: version");
            models[n] = ReadModel(data, at, end);
        }
        return new Binary_Col { Models = models };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var spheres = 0; var boxes = 0; var lines = 0; var verts = 0; var faces = 0;
        foreach (var m in Models) {
            spheres += m.Spheres.Length; boxes += m.Boxes.Length; lines += m.Lines.Length; verts += m.Vertices.Length; faces += m.Faces.Length;
        }
        return [
            new("Collision", items: [
                new($"Models: {Models.Length}"),
                new($"Spheres: {spheres}"),
                new($"Boxes: {boxes}"),
                new($"Lines: {lines}"),
                new($"Vertices: {verts}"),
                new($"Faces: {faces}"),
            ]),
        ];
    }

    public sealed class Model {
        public string Name = "";
        public int ModelId;
        public float Radius;
        public Vector3 Center, Min, Max;
        public Sphere[] Spheres = [];
        public Box[] Boxes = [];
        public Line[] Lines = [];
        public Vector3[] Vertices = [];
        public Face[] Faces = [];
    }

    public sealed class Sphere {
        public float Radius;
        public Vector3 Center;
        public uint Surface;
    }

    public sealed class Box {
        public Vector3 Min, Max;
        public uint Surface;
    }

    public sealed class Line {
        public Vector3 A, B;
    }

    public sealed class Face {
        public int A, B, C;
        public uint Surface;
    }

    static Model ReadModel(byte[] data, int at, int end) {
        if (TryModel(data, at, end, 72, out var model)) return model;
        if (TryModel(data, at, end, 71, out model)) return model;
        throw new FormatException("Binary_Col: truncated");
    }

    static bool TryModel(byte[] data, int at, int end, int countsAt, out Model model) {
        model = null;
        if (end - at < countsAt) return false;
        if (!ReadBody(data, at + countsAt, end, out var spheres, out var lines, out var boxes, out var verts, out var faces)) return false;
        var bounds = at + countsAt - 40;
        model = new Model {
            Name = Name(data, at + 8),
            ModelId = I16(data, at + countsAt - 42),
            Radius = F32(data, bounds),
            Center = V3(data, bounds + 4),
            Min = V3(data, bounds + 16),
            Max = V3(data, bounds + 28),
            Spheres = spheres,
            Lines = lines,
            Boxes = boxes,
            Vertices = verts,
            Faces = faces,
        };
        return true;
    }

    static bool ReadBody(byte[] data, int o, int end, out Sphere[] spheres, out Line[] lines, out Box[] boxes, out Vector3[] verts, out Face[] faces) {
        spheres = []; lines = []; boxes = []; verts = []; faces = [];
        if (!TryU32(data, ref o, end, out var ns) || !Fit(o, end, ns, 20)) return false;
        spheres = new Sphere[ns];
        for (var i = 0; i < ns; i++) { spheres[i] = new Sphere { Radius = F32(data, o), Center = V3(data, o + 4), Surface = U32(data, o + 16) }; o += 20; }
        if (!TryU32(data, ref o, end, out var nl) || !Fit(o, end, nl, 24)) return false;
        lines = new Line[nl];
        for (var i = 0; i < nl; i++) { lines[i] = new Line { A = V3(data, o), B = V3(data, o + 12) }; o += 24; }
        if (!TryU32(data, ref o, end, out var nb)) return false;
        if (Fit(o, end, nb, 28)) {
            boxes = new Box[nb];
            for (var i = 0; i < nb; i++) { boxes[i] = new Box { Min = V3(data, o), Max = V3(data, o + 12), Surface = U32(data, o + 24) }; o += 28; }
        }
        if (!TryU32(data, ref o, end, out var nv) || !Fit(o, end, nv, 12)) return false;
        verts = new Vector3[nv];
        for (var i = 0; i < nv; i++) { verts[i] = V3(data, o); o += 12; }
        if (!TryU32(data, ref o, end, out var nf) || !Fit(o, end, nf, 16)) return false;
        faces = new Face[nf];
        for (var i = 0; i < nf; i++) { faces[i] = new Face { A = (int)U32(data, o), B = (int)U32(data, o + 4), C = (int)U32(data, o + 8), Surface = U32(data, o + 12) }; o += 16; }
        return o == end;
    }

    static bool Fit(int o, int end, uint count, int stride) => o <= end && (long)count * stride <= end - o;
    static bool TryU32(byte[] data, ref int o, int end, out uint v) {
        v = 0;
        if (o < 0 || end - o < 4 || data.Length - o < 4) return false;
        v = U32(data, o);
        o += 4;
        return true;
    }
    static uint U32(byte[] data, int at) {
        if (at < 0 || data.Length - at < 4) throw new FormatException("Binary_Col: truncated");
        return (uint)data[at] | ((uint)data[at + 1] << 8) | ((uint)data[at + 2] << 16) | ((uint)data[at + 3] << 24);
    }
    static int I16(byte[] data, int at) {
        if (at < 0 || data.Length - at < 2) throw new FormatException("Binary_Col: truncated");
        return (short)(data[at] | (data[at + 1] << 8));
    }
    static float F32(byte[] data, int at) => BitConverter.Int32BitsToSingle((int)U32(data, at));
    static Vector3 V3(byte[] data, int at) => new(F32(data, at), F32(data, at + 4), F32(data, at + 8));
    static string Name(byte[] data, int at) {
        var end = at;
        while (end < at + 22 && end < data.Length && NameByte(data[end])) end++;
        return Encoding.ASCII.GetString(data, at, end - at);
    }
    static bool NameByte(byte c) => c is (>= (byte)'0' and <= (byte)'9') or (>= (byte)'A' and <= (byte)'Z') or (>= (byte)'a' and <= (byte)'z') or (byte)'_';
}

#endregion

// ANPK is version 1. A NAME chunk is padded to 4 bytes. Each keyframe ends with its time.
// KR00 is rotation, KRT0 adds position, and KRTS adds scale. ANP3 is rejected.

#region Binary_Ifp

/// <summary>
/// Binary_Ifp
/// </summary>
public class Binary_Ifp : IHaveMetaInfo {
    public string Name = "";
    public Anim[] Anims = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Ifp: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Ifp Read(byte[] data) {
        if (data == null || data.Length < 8) throw new FormatException("Binary_Ifp: truncated");
        var magic = Encoding.ASCII.GetString(data, 0, 4);
        if (magic == "ANP3") throw new FormatException("Binary_Ifp: version");
        if (magic != "ANPK") throw new FormatException("Binary_Ifp: bad magic");
        var size = U32(data, 4);
        if (size > int.MaxValue - 8 || 8 + size != (uint)data.Length) throw new FormatException("Binary_Ifp: truncated");
        var o = 8;
        var info = Chunk(data, ref o, data.Length, "INFO");
        if (info.Length < 4) throw new FormatException("Binary_Ifp: truncated");
        var count = (int)U32(info, 0);
        if (count < 0) throw new FormatException("Binary_Ifp: truncated");
        var anims = new Anim[count];
        for (var i = 0; i < count; i++) {
            var named = Chunk(data, ref o, data.Length, "NAME");
            anims[i] = ReadAnim(Chunk(data, ref o, data.Length, "DGAN"), CString(named, 0));
        }
        if (o != data.Length) throw new FormatException("Binary_Ifp: truncated");
        return new Binary_Ifp { Name = CString(info, 4), Anims = anims };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var bones = 0; var frames = 0;
        foreach (var anim in Anims) {
            bones += anim.Bones.Length;
            foreach (var bone in anim.Bones) frames += bone.Frames.Length;
        }
        return [
            new("Animation", items: [
                new($"Name: {Name}"),
                new($"Anims: {Anims.Length}"),
                new($"Bones: {bones}"),
                new($"Frames: {frames}"),
            ]),
        ];
    }

    static Anim ReadAnim(byte[] data, string name) {
        var o = 0;
        var info = Chunk(data, ref o, data.Length, "INFO");
        if (info.Length < 8) throw new FormatException("Binary_Ifp: truncated");
        var bones = (int)U32(info, 0);
        if (bones < 0) throw new FormatException("Binary_Ifp: truncated");
        var list = new Bone[bones];
        for (var i = 0; i < bones; i++) list[i] = ReadBone(Chunk(data, ref o, data.Length, "CPAN"));
        if (o != data.Length) throw new FormatException("Binary_Ifp: truncated");
        return new Anim { Name = name, Unknown = (int)U32(info, 4), Bones = list };
    }

    static Bone ReadBone(byte[] data) {
        var o = 0;
        var anim = Chunk(data, ref o, data.Length, "ANIM");
        if (anim.Length < 44) throw new FormatException("Binary_Ifp: truncated");
        var (kind, raw) = Take(data, ref o, data.Length);
        var stride = kind == "KR00" ? 20 : kind == "KRT0" ? 32 : kind == "KRTS" ? 44 : 0;
        var frames = (int)U32(anim, 28);
        if (stride == 0 || frames < 0 || (long)frames * stride != raw.Length || o != data.Length) throw new FormatException("Binary_Ifp: frame");
        var list = new Frame[frames];
        for (var i = 0; i < frames; i++) {
            var at = i * stride;
            list[i] = new Frame {
                Rot = new Vector4(F32(raw, at), F32(raw, at + 4), F32(raw, at + 8), F32(raw, at + 12)),
                Pos = stride >= 32 ? V3(raw, at + 16) : default,
                Scale = stride >= 44 ? V3(raw, at + 28) : Vector3.One,
                Time = F32(raw, at + stride - 4),
            };
        }
        return new Bone { Name = CString(anim, 0), Frames = list, Unknown = (int)U32(anim, 32), Next = (int)U32(anim, 36), Prev = (int)U32(anim, 40), Kind = kind };
    }

    public sealed class Anim {
        public string Name = "";
        public int Unknown;
        public Bone[] Bones = [];
    }

    public sealed class Bone {
        public string Name = "";
        public int Unknown, Next, Prev;
        public string Kind = "";
        public Frame[] Frames = [];
    }

    public sealed class Frame {
        public Vector4 Rot;
        public Vector3 Pos, Scale;
        public float Time;
    }

    static byte[] Chunk(byte[] data, ref int o, int end, string expect) {
        var (id, payload) = Take(data, ref o, end);
        if (id != expect) throw new FormatException("Binary_Ifp: bad magic");
        return payload;
    }

    static (string Id, byte[] Payload) Take(byte[] data, ref int o, int end) {
        if (o < 0 || end - o < 8 || data.Length - o < 8) throw new FormatException("Binary_Ifp: truncated");
        var id = Encoding.ASCII.GetString(data, o, 4);
        var size = U32(data, o + 4);
        if ((long)o + 8 + size > end) throw new FormatException("Binary_Ifp: truncated");
        var payload = new byte[size];
        Buffer.BlockCopy(data, o + 8, payload, 0, (int)size);
        o += 8 + (int)size;
        if ((o & 3) != 0) {
            var aligned = (o + 3) & ~3;
            if (aligned > end) { if (o != end) throw new FormatException("Binary_Ifp: truncated"); }
            else o = aligned;
        }
        return (id, payload);
    }

    static uint U32(byte[] data, int at) {
        if (at < 0 || data.Length - at < 4) throw new FormatException("Binary_Ifp: truncated");
        return (uint)data[at] | ((uint)data[at + 1] << 8) | ((uint)data[at + 2] << 16) | ((uint)data[at + 3] << 24);
    }
    static float F32(byte[] data, int at) => BitConverter.Int32BitsToSingle((int)U32(data, at));
    static Vector3 V3(byte[] data, int at) => new(F32(data, at), F32(data, at + 4), F32(data, at + 8));
    static string CString(byte[] data, int at) {
        var end = at;
        while (end < data.Length && data[end] != 0) end++;
        return Encoding.ASCII.GetString(data, at, end - at);
    }
}

#endregion

// A TABL file is Vice City. MAIN points at TKEY. Every other table is an 8-byte name, then TKEY. Strings are UTF-16.

#region Binary_Gxt

/// <summary>
/// Binary_Gxt
/// </summary>
public class Binary_Gxt : IHaveMetaInfo {
    public Table[] Tables = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Gxt: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Gxt Read(byte[] data) {
        if (data == null || data.Length < 8 || Encoding.ASCII.GetString(data, 0, 4) != "TABL") throw new FormatException("Binary_Gxt: bad magic");
        var size = U32(data, 4);
        if (size % 12 != 0 || 8L + size > data.Length) throw new FormatException("Binary_Gxt: truncated");
        var count = (int)(size / 12);
        var tables = new Table[count];
        for (var i = 0; i < count; i++) {
            var at = 8 + i * 12;
            var name = Name8(data, at);
            var offset = (int)U32(data, at + 8);
            if (offset < 0 || offset > data.Length) throw new FormatException("Binary_Gxt: truncated");
            var pos = offset;
            if (name != "MAIN") {
                if (pos > data.Length - 8 || Name8(data, pos) != name) throw new FormatException("Binary_Gxt: table");
                pos += 8;
            }
            if (pos > data.Length - 8 || Encoding.ASCII.GetString(data, pos, 4) != "TKEY") throw new FormatException("Binary_Gxt: bad magic");
            var keySize = U32(data, pos + 4);
            if (keySize % 12 != 0 || (long)pos + 8 + keySize > data.Length) throw new FormatException("Binary_Gxt: truncated");
            var keys = (int)(keySize / 12);
            var entries = new Entry[keys];
            for (var k = 0; k < keys; k++) {
                var row = pos + 8 + k * 12;
                entries[k] = new Entry { Key = Name8(data, row + 4), Offset = (int)U32(data, row) };
            }
            var dataAt = pos + 8 + (int)keySize;
            if (dataAt > data.Length - 8 || Encoding.ASCII.GetString(data, dataAt, 4) != "TDAT") throw new FormatException("Binary_Gxt: bad magic");
            var dataSize = (int)U32(data, dataAt + 4);
            var textAt = dataAt + 8;
            if (dataSize < 0 || (long)textAt + dataSize > data.Length) throw new FormatException("Binary_Gxt: truncated");
            foreach (var entry in entries) entry.Text = Utf16(data, textAt, textAt + dataSize, entry.Offset);
            var end = textAt + dataSize;
            if (i + 1 < count) {
                var next = (int)U32(data, 8 + (i + 1) * 12 + 8);
                if (next < end || next - end > 3) throw new FormatException("Binary_Gxt: truncated");
            } else if (end != data.Length) throw new FormatException("Binary_Gxt: truncated");
            tables[i] = new Table { Name = name, Entries = entries };
        }
        return new Binary_Gxt { Tables = tables };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var entries = 0;
        foreach (var table in Tables) entries += table.Entries.Length;
        return [
            new("Text", items: [
                new($"Tables: {Tables.Length}"),
                new($"Entries: {entries}"),
            ]),
        ];
    }

    public sealed class Table {
        public string Name = "";
        public Entry[] Entries = [];
    }

    public sealed class Entry {
        public string Key = "";
        public string Text = "";
        public int Offset;
    }

    static string Utf16(byte[] data, int start, int end, int offset) {
        var o = start + offset;
        if (offset < 0 || o > end) throw new FormatException("Binary_Gxt: truncated");
        var chars = new char[end - o];
        var n = 0;
        while (o + 1 < end) {
            var c = (char)(data[o] | (data[o + 1] << 8));
            o += 2;
            if (c == '\0') return new string(chars, 0, n);
            chars[n++] = c;
        }
        throw new FormatException("Binary_Gxt: truncated");
    }

    static string Name8(byte[] data, int at) {
        var n = 0;
        while (n < 8 && data[at + n] != 0) n++;
        return Encoding.ASCII.GetString(data, at, n);
    }

    static uint U32(byte[] data, int at) {
        if (at < 0 || data.Length - at < 4) throw new FormatException("Binary_Gxt: truncated");
        return (uint)data[at] | ((uint)data[at + 1] << 8) | ((uint)data[at + 2] << 16) | ((uint)data[at + 3] << 24);
    }
}

#endregion

// IDE and IPL are the text sections of a level. A line that starts a block is the section name, and end closes it.

#region Binary_Ide

/// <summary>
/// Binary_Ide
/// </summary>
public class Binary_Ide : IHaveMetaInfo {
    public Section[] Sections = [];
    public Obj[] Objs = [];
    public Tobj[] Tobjs = [];
    public Weap[] Weaps = [];
    public Hier[] Hiers = [];
    public Ped[] Peds = [];
    public Car[] Cars = [];
    public Fx[] Fxs = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Ide: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Ide Read(byte[] data) {
        var sections = SectionsOf(data, "Binary_Ide: truncated");
        var objs = new List<Obj>();
        var tobjs = new List<Tobj>();
        var weaps = new List<Weap>();
        var hiers = new List<Hier>();
        var peds = new List<Ped>();
        var cars = new List<Car>();
        var fxs = new List<Fx>();
        foreach (var section in sections) {
            if (section.Name.Equals("objs", StringComparison.OrdinalIgnoreCase)) {
                foreach (var row in section.Rows)
                    if (TryObj(row, out var obj)) objs.Add(obj);
            } else if (section.Name.Equals("tobj", StringComparison.OrdinalIgnoreCase)) {
                foreach (var row in section.Rows)
                    if (TryTobj(row, out var tobj)) tobjs.Add(tobj);
            } else if (section.Name.Equals("weap", StringComparison.OrdinalIgnoreCase)) {
                foreach (var row in section.Rows)
                    if (TryWeap(row, out var weap)) weaps.Add(weap);
            } else if (section.Name.Equals("hier", StringComparison.OrdinalIgnoreCase)) {
                foreach (var row in section.Rows)
                    if (TryHier(row, out var hier)) hiers.Add(hier);
            } else if (section.Name.Equals("peds", StringComparison.OrdinalIgnoreCase)) {
                var got = new List<Ped>();
                var ok = true;
                foreach (var row in section.Rows) {
                    if (!TryPed(row, out var ped)) { ok = false; break; }
                    got.Add(ped);
                }
                if (ok) peds.AddRange(got);
            } else if (section.Name.Equals("cars", StringComparison.OrdinalIgnoreCase)) {
                if (!CarsComment(section.Comments)) continue;
                foreach (var row in section.Rows)
                    if (TryCar(row, out var car)) cars.Add(car);
            } else if (section.Name.Equals("2dfx", StringComparison.OrdinalIgnoreCase)) {
                var got = new List<Fx>();
                var ok = true;
                foreach (var row in section.Rows) {
                    if (!TryFx(row, out var fx)) { ok = false; break; }
                    got.Add(fx);
                }
                if (ok) fxs.AddRange(got);
            }
        }
        return new Binary_Ide { Sections = sections, Objs = objs.ToArray(), Tobjs = tobjs.ToArray(), Weaps = weaps.ToArray(), Hiers = hiers.ToArray(), Peds = peds.ToArray(), Cars = cars.ToArray(), Fxs = fxs.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Objs: {Objs.Length}"), new($"Tobjs: {Tobjs.Length}"), new($"Weaps: {Weaps.Length}"), new($"Hiers: {Hiers.Length}"), new($"Peds: {Peds.Length}"), new($"Cars: {Cars.Length}"), new($"Fxs: {Fxs.Length}") };
        foreach (var section in Sections) items.Add(new($"{section.Name}: {section.Rows.Length}"));
        return [new("Definitions", items: items)];
    }

    public sealed class Section {
        public string Name = "";
        public string[][] Rows = [];
        public string[] Comments = [];
    }

    internal static Section[] SectionsOf(byte[] data, string error) {
        if (data == null) throw new FormatException(error);
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        var list = new List<Section>();
        Section cur = null;
        var rows = new List<string[]>();
        var comments = new List<string>();
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line[0] == '#') { if (cur != null) comments.Add(line); continue; }
            if (cur == null) { cur = new Section { Name = line }; rows.Clear(); comments.Clear(); }
            else if (line.Equals("end", StringComparison.OrdinalIgnoreCase)) {
                cur.Rows = rows.ToArray();
                cur.Comments = comments.ToArray();
                list.Add(cur);
                cur = null;
                rows = new List<string[]>();
                comments = new List<string>();
            } else {
                var parts = line.Split(',');
                for (var i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim();
                rows.Add(parts);
            }
        }
        if (cur != null) throw new FormatException(error);
        return list.ToArray();
    }

    // objs is id, model, texture, the count of draw distances, those distances, and flags. tobj adds time on and time off.

    public sealed class Obj {
        public int Id, Flags;
        public string Model = "", Texture = "";
        public float[] DrawDistances = [];
    }

    public sealed class Tobj {
        public int Id, Flags, TimeOn, TimeOff;
        public string Model = "", Texture = "";
        public float[] DrawDistances = [];
    }

    // weap is id, model, texture, an animation name, a count, one draw distance, and flags.

    public sealed class Weap {
        public int Id, Count, DrawDistance, Flags;
        public string Model = "", Texture = "", Anim = "";
    }

    // hier is id, model, and texture.

    public sealed class Hier {
        public int Id;
        public string Model = "", Texture = "";
    }

    static bool TryObj(string[] row, out Obj obj) {
        obj = null;
        if (!TryBody(row, 1, out var id, out var model, out var texture, out var distances, out var flags, out _)) return false;
        obj = new Obj { Id = id, Model = model, Texture = texture, DrawDistances = distances, Flags = flags };
        return true;
    }

    static bool TryTobj(string[] row, out Tobj tobj) {
        tobj = null;
        if (!TryBody(row, 3, out var id, out var model, out var texture, out var distances, out var flags, out var tail)) return false;
        tobj = new Tobj { Id = id, Model = model, Texture = texture, DrawDistances = distances, Flags = flags, TimeOn = tail[1], TimeOff = tail[2] };
        return true;
    }

    static bool TryWeap(string[] row, out Weap weap) {
        weap = null;
        if (row.Length != 7) return false;
        if (!TryI(row[0], out var id) || !TryI(row[4], out var count) || !TryI(row[5], out var draw) || !TryI(row[6], out var flags)) return false;
        weap = new Weap { Id = id, Model = row[1], Texture = row[2], Anim = row[3], Count = count, DrawDistance = draw, Flags = flags };
        return true;
    }

    static bool TryHier(string[] row, out Hier hier) {
        hier = null;
        if (row.Length != 3) return false;
        if (!TryI(row[0], out var id)) return false;
        hier = new Hier { Id = id, Model = row[1], Texture = row[2] };
        return true;
    }

    static bool TryBody(string[] row, int tailCount, out int id, out string model, out string texture, out float[] distances, out int flags, out int[] tail) {
        id = 0; model = ""; texture = ""; distances = []; flags = 0; tail = [];
        if (tailCount < 1 || row.Length < 5 + tailCount) return false;
        if (!TryI(row[0], out id) || !TryI(row[3], out var count) || count < 1 || row.Length != 4 + count + tailCount) return false;
        model = row[1];
        texture = row[2];
        distances = new float[count];
        for (var i = 0; i < count; i++)
            if (!TryF(row[4 + i], out distances[i])) return false;
        tail = new int[tailCount];
        for (var i = 0; i < tailCount; i++)
            if (!TryI(row[4 + count + i], out tail[i])) return false;
        flags = tail[0];
        return true;
    }

    // peds is ten columns. Column 7 stays text. One row that is not those ten columns leaves the section raw.

    public sealed class Ped {
        public int Id, Radio1, Radio2;
        public string Model = "", Texture = "", PedType = "", Stat = "", Anim = "", Mask = "", AnimFile = "";
    }

    static bool TryPed(string[] row, out Ped ped) {
        ped = null;
        if (row.Length != 10) return false;
        if (!TryI(row[0], out var id) || !TryI(row[8], out var radio1) || !TryI(row[9], out var radio2)) return false;
        ped = new Ped { Id = id, Model = row[1], Texture = row[2], PedType = row[3], Stat = row[4], Anim = row[5], Mask = row[6], AnimFile = row[7], Radio1 = radio1, Radio2 = radio2 };
        return true;
    }

    // cars is the eleven names in the cars comment. Type car and bike add wheel id and wheel scale. Type plane adds a lod model id. Without that comment the section stays raw.

    public sealed class Car {
        public int Id, Frq, Lvl;
        public string Model = "", Texture = "", Type = "", Handling = "", Game = "", Anim = "", Class = "", Comprules = "";
        public int? WheelId, LodId;
        public float? WheelScale;
    }

    static bool CarsComment(string[] comments) {
        var wheels = false;
        var plane = false;
        foreach (var line in comments) {
            if (line.Contains("wheelmodelId", StringComparison.Ordinal) && line.Contains("wheel scale", StringComparison.Ordinal)) wheels = true;
            if (line.Contains("one extra field", StringComparison.Ordinal) && line.Contains("low level of detail", StringComparison.Ordinal)) plane = true;
        }
        return wheels && plane;
    }

    static bool TryCar(string[] row, out Car car) {
        car = null;
        if (row.Length < 11) return false;
        if (!TryI(row[0], out var id) || !TryI(row[8], out var frq) || !TryI(row[9], out var lvl)) return false;
        var type = row[3];
        int? wheelId = null;
        float? wheelScale = null;
        int? lodId = null;
        if (type.Equals("car", StringComparison.OrdinalIgnoreCase) || type.Equals("bike", StringComparison.OrdinalIgnoreCase)) {
            if (row.Length != 13 || !TryI(row[11], out var wid) || !TryF(row[12], out var scale)) return false;
            wheelId = wid;
            wheelScale = scale;
        } else if (type.Equals("plane", StringComparison.OrdinalIgnoreCase)) {
            if (row.Length != 12 || !TryI(row[11], out var lod)) return false;
            lodId = lod;
        } else if (row.Length != 11) return false;
        car = new Car { Id = id, Model = row[1], Texture = row[2], Type = type, Handling = row[4], Game = row[5], Anim = row[6], Class = row[7], Frq = frq, Lvl = lvl, Comprules = row[10], WheelId = wheelId, WheelScale = wheelScale, LodId = lodId };
        return true;
    }

    // 2dfx kind is the ninth column. Kind 0 has 20 columns, 1 has 14, 3 has 16, and 4 has 10. One row that breaks that leaves the section raw.

    public sealed class Fx {
        public int Id, N4, N5, N6, N7, Kind;
        public float X, Y, Z;
        public string[] Text = [];
        public float[] Values = [];
    }

    static int FxWidth(int kind) => kind switch { 0 => 20, 1 => 14, 3 => 16, 4 => 10, _ => -1 };

    static bool TryFx(string[] row, out Fx fx) {
        fx = null;
        if (row.Length < 9 || !TryI(row[8], out var kind) || row.Length != FxWidth(kind)) return false;
        if (!TryI(row[0], out var id)) return false;
        if (!TryF(row[1], out var x) || !TryF(row[2], out var y) || !TryF(row[3], out var z)) return false;
        if (!TryI(row[4], out var n4) || !TryI(row[5], out var n5) || !TryI(row[6], out var n6) || !TryI(row[7], out var n7)) return false;
        var text = new List<string>();
        var values = new List<float>();
        for (var i = 9; i < row.Length; i++) {
            var cell = row[i];
            if (cell.Length == 0) { if (i != row.Length - 1) return false; continue; }
            if (cell.Length >= 2 && cell[0] == '"' && cell[cell.Length - 1] == '"') { text.Add(cell.Substring(1, cell.Length - 2)); continue; }
            if (!TryF(cell, out var n)) return false;
            values.Add(n);
        }
        fx = new Fx { Id = id, X = x, Y = y, Z = z, N4 = n4, N5 = n5, N6 = n6, N7 = n7, Kind = kind, Text = text.ToArray(), Values = values.ToArray() };
        return true;
    }

    static bool TryI(string s, out int v) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

    static bool TryF(string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
}

#endregion

#region Binary_Ipl

/// <summary>
/// Binary_Ipl
/// </summary>
public class Binary_Ipl : IHaveMetaInfo {
    public Binary_Ide.Section[] Sections = [];
    public Inst[] Instances = [];
    public Cull[] Culls = [];
    public Occl[] Occls = [];
    public PathGroup[] Paths = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Ipl: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Ipl Read(byte[] data) {
        var sections = Binary_Ide.SectionsOf(data, "Binary_Ipl: truncated");
        var insts = new List<Inst>();
        var culls = new List<Cull>();
        var occls = new List<Occl>();
        var paths = new List<PathGroup>();
        foreach (var section in sections) {
            if (section.Name.Equals("inst", StringComparison.OrdinalIgnoreCase)) {
                foreach (var row in section.Rows)
                    if (TryInst(row, out var inst)) insts.Add(inst);
            } else if (section.Name.Equals("cull", StringComparison.OrdinalIgnoreCase)) {
                foreach (var row in section.Rows)
                    if (TryCull(row, out var cull)) culls.Add(cull);
            } else if (section.Name.Equals("occl", StringComparison.OrdinalIgnoreCase)) {
                foreach (var row in section.Rows)
                    if (TryOccl(row, out var occl)) occls.Add(occl);
            } else if (section.Name.Equals("path", StringComparison.OrdinalIgnoreCase)) {
                if (TryPaths(section.Rows, out var groups)) paths.AddRange(groups);
            }
        }
        return new Binary_Ipl { Sections = sections, Instances = insts.ToArray(), Culls = culls.ToArray(), Occls = occls.ToArray(), Paths = paths.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Instances: {Instances.Length}"), new($"Culls: {Culls.Length}"), new($"Occls: {Occls.Length}"), new($"Paths: {Paths.Length}") };
        foreach (var section in Sections) items.Add(new($"{section.Name}: {section.Rows.Length}"));
        var name = file?.Path != null ? Path.GetFileName(file.Path) : "ipl";
        return [
            new(null, new MetaContent { Type = "Level", Name = name, Value = this }),
            new("Level", items: items),
        ];
    }

    public sealed class Inst {
        public int Id, Interior;
        public string Model = "";
        public Vector3 Position, Scale;
        public Vector4 Rotation;
    }

    static bool TryInst(string[] row, out Inst inst) {
        inst = null;
        if (row.Length < 13) return false;
        if (!int.TryParse(row[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) return false;
        if (!int.TryParse(row[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var interior)) return false;
        if (!TryF(row[3], out var x) || !TryF(row[4], out var y) || !TryF(row[5], out var z)) return false;
        if (!TryF(row[6], out var sx) || !TryF(row[7], out var sy) || !TryF(row[8], out var sz)) return false;
        if (!TryF(row[9], out var rx) || !TryF(row[10], out var ry) || !TryF(row[11], out var rz) || !TryF(row[12], out var rw)) return false;
        inst = new Inst { Id = id, Model = row[1], Interior = interior, Position = new Vector3(x, y, z), Scale = new Vector3(sx, sy, sz), Rotation = new Vector4(rx, ry, rz, rw) };
        return true;
    }

    // cull is a center, a lower corner, an upper corner, flags, and one trailing integer.

    public sealed class Cull {
        public Vector3 Center, Min, Max;
        public int Flags;
    }

    static bool TryCull(string[] row, out Cull cull) {
        cull = null;
        if (row.Length != 11) return false;
        if (!TryF(row[0], out var cx) || !TryF(row[1], out var cy) || !TryF(row[2], out var cz)) return false;
        if (!TryF(row[3], out var x0) || !TryF(row[4], out var y0) || !TryF(row[5], out var z0)) return false;
        if (!TryF(row[6], out var x1) || !TryF(row[7], out var y1) || !TryF(row[8], out var z1)) return false;
        if (!int.TryParse(row[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out var flags)) return false;
        if (!int.TryParse(row[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) return false;
        cull = new Cull { Center = new Vector3(cx, cy, cz), Min = new Vector3(x0, y0, z0), Max = new Vector3(x1, y1, z1), Flags = flags };
        return true;
    }

    // occl is a position, three positive sizes, and a rotation.

    public sealed class Occl {
        public Vector3 Position, Size;
        public float Rotation;
    }

    static bool TryOccl(string[] row, out Occl occl) {
        occl = null;
        if (row.Length != 7) return false;
        if (!TryF(row[0], out var x) || !TryF(row[1], out var y) || !TryF(row[2], out var z)) return false;
        if (!TryF(row[3], out var sx) || !TryF(row[4], out var sy) || !TryF(row[5], out var sz)) return false;
        if (!TryF(row[6], out var rotation)) return false;
        occl = new Occl { Position = new Vector3(x, y, z), Size = new Vector3(sx, sy, sz), Rotation = rotation };
        return true;
    }

    // path is one two-column header and the twelve point rows after it. A two-column row in those twelve leaves the section raw.

    public sealed class PathGroup {
        public int A, B;
        public PathPoint[] Points = [];
    }

    public sealed class PathPoint {
        public int N0, N1, N2, N7, N8, N9, N10;
        public float N3, N4, N5, N6, N11;
    }

    static bool TryPaths(string[][] rows, out PathGroup[] groups) {
        groups = [];
        if (rows.Length % 13 != 0) return false;
        var list = new List<PathGroup>();
        for (var i = 0; i < rows.Length; i += 13) {
            var head = rows[i];
            if (head.Length != 2 || !TryI(head[0], out var a) || !TryI(head[1], out var b)) return false;
            var points = new PathPoint[12];
            for (var n = 0; n < 12; n++)
                if (!TryPoint(rows[i + 1 + n], out points[n])) return false;
            list.Add(new PathGroup { A = a, B = b, Points = points });
        }
        groups = list.ToArray();
        return true;
    }

    static bool TryPoint(string[] row, out PathPoint point) {
        point = null;
        if (row.Length != 12) return false;
        if (!TryI(row[0], out var n0) || !TryI(row[1], out var n1) || !TryI(row[2], out var n2)) return false;
        if (!TryF(row[3], out var n3) || !TryF(row[4], out var n4) || !TryF(row[5], out var n5) || !TryF(row[6], out var n6)) return false;
        if (!TryI(row[7], out var n7) || !TryI(row[8], out var n8) || !TryI(row[9], out var n9) || !TryI(row[10], out var n10)) return false;
        if (!TryF(row[11], out var n11)) return false;
        point = new PathPoint { N0 = n0, N1 = n1, N2 = n2, N3 = n3, N4 = n4, N5 = n5, N6 = n6, N7 = n7, N8 = n8, N9 = n9, N10 = n10, N11 = n11 };
        return true;
    }

    static bool TryI(string s, out int v) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

    static bool TryF(string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
}

#endregion

#region Binary_Scm

/// <summary>
/// Binary_Scm
/// </summary>
public class Binary_Scm : IHaveMetaInfo {
    public byte Game;
    public int Globals;
    public string[] Models = [];
    public int Main, Largest, Exclusive;
    public int[] Offsets = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Scm: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Scm Read(byte[] data) {
        if (data == null || data.Length < 8 || data[0] != 0x02 || data[1] != 0x00 || data[2] != 0x01) throw new FormatException("Binary_Scm: bad magic");
        var target1 = (long)U32(data, 3);
        if (target1 < 8 || target1 > data.Length) throw new FormatException("Binary_Scm: truncated");
        var game = data[7];
        var globals = (int)target1 - 8;
        if (!IsGoto(data, target1)) throw new FormatException(target1 + 7 > data.Length ? "Binary_Scm: truncated" : "Binary_Scm: bad magic");
        if (target1 > data.Length - 12) throw new FormatException("Binary_Scm: truncated");
        var target2 = (long)U32(data, target1 + 3);
        if (data[(int)target1 + 7] != 0) throw new FormatException("Binary_Scm: version");
        var modelCount = U32(data, target1 + 8);
        if (modelCount > (uint)int.MaxValue) throw new FormatException("Binary_Scm: truncated");
        var namesAt = target1 + 12;
        var namesEnd = namesAt + (long)modelCount * 24;
        if (namesEnd > data.Length) throw new FormatException("Binary_Scm: truncated");
        if (namesEnd != target2) throw new FormatException("Binary_Scm: version");
        var models = new string[(int)modelCount];
        for (var i = 0; i < models.Length; i++) models[i] = Name24(data, namesAt + (long)i * 24);
        if (!IsGoto(data, target2)) throw new FormatException(target2 + 7 > data.Length ? "Binary_Scm: truncated" : "Binary_Scm: bad magic");
        if (target2 > data.Length - 20) throw new FormatException("Binary_Scm: truncated");
        var target3 = (long)U32(data, target2 + 3);
        if (data[(int)target2 + 7] != 0) throw new FormatException("Binary_Scm: version");
        var main = U32(data, target2 + 8);
        var largest = U32(data, target2 + 12);
        var missionCount = U16(data, target2 + 16);
        var exclusive = U16(data, target2 + 18);
        var tableEnd = target2 + 20 + (long)missionCount * 4;
        if (tableEnd > data.Length) throw new FormatException("Binary_Scm: truncated");
        if (tableEnd != target3) throw new FormatException("Binary_Scm: version");
        if (main > (uint)int.MaxValue || largest > (uint)int.MaxValue || target3 + main > data.Length) throw new FormatException("Binary_Scm: truncated");
        var offsets = new int[missionCount];
        for (var i = 0; i < offsets.Length; i++) {
            var off = U32(data, target2 + 20 + (long)i * 4);
            if (off >= (uint)data.Length) throw new FormatException("Binary_Scm: truncated");
            offsets[i] = (int)off;
        }
        return new Binary_Scm { Game = game, Globals = globals, Models = models, Main = (int)main, Largest = (int)largest, Exclusive = exclusive, Offsets = offsets };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> {
            new($"Game: {GameText(Game)}"),
            new($"Globals: {Globals}"),
            new($"Models: {Models.Length}"),
        };
        foreach (var name in Models) if (name.Length != 0) { items.Add(new($"Model: {name}")); break; }
        items.Add(new($"Missions: {Offsets.Length}"));
        items.Add(new($"Exclusive: {Exclusive}"));
        items.Add(new($"Main: {Main}"));
        items.Add(new($"Largest: {Largest}"));
        return [new("Script", items: items)];
    }

    static bool IsGoto(byte[] data, long at) {
        if (at < 0 || at + 7 > data.Length) return false;
        var i = (int)at;
        return data[i] == 0x02 && data[i + 1] == 0x00 && data[i + 2] == 0x01;
    }

    static string Name24(byte[] data, long at) {
        var i = (int)at;
        var n = 0;
        while (n < 24 && data[i + n] != 0) n++;
        var chars = new char[n];
        for (var c = 0; c < n; c++) chars[c] = (char)data[i + c];
        return new string(chars);
    }

    static string GameText(byte b) => b >= 32 && b < 127 ? ((char)b).ToString() : b.ToString();

    static uint U32(byte[] data, long at) {
        if (at < 0 || at > data.Length - 4) throw new FormatException("Binary_Scm: truncated");
        var i = (int)at;
        return (uint)data[i] | ((uint)data[i + 1] << 8) | ((uint)data[i + 2] << 16) | ((uint)data[i + 3] << 24);
    }

    static ushort U16(byte[] data, long at) {
        if (at < 0 || at > data.Length - 2) throw new FormatException("Binary_Scm: truncated");
        var i = (int)at;
        return (ushort)(data[i] | (data[i + 1] << 8));
    }
}

#endregion

// handling.cfg is space-separated text. A line whose first character is ; is a comment. ;the end stops the file.

#region Binary_Handling

/// <summary>
/// Binary_Handling
/// </summary>
public class Binary_Handling : IHaveMetaInfo {
    public Vehicle[] Vehicles = [];
    public Boat[] Boats = [];
    public Bike[] Bikes = [];
    public Flying[] Aircraft = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Handling: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Handling Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Handling: truncated");
        var vehicles = new List<Vehicle>();
        var boats = new List<Boat>();
        var bikes = new List<Bike>();
        var aircraft = new List<Flying>();
        var ended = false;
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            if (line == ";the end") { ended = true; break; }
            if (line.Length == 0 || line[0] == ';') continue;
            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            var mark = parts[0];
            if (mark == "%" || mark == "!" || mark == "$") {
                if (mark == "%" && parts.Length == 16) boats.Add(BoatOf(parts));
                else if (mark == "!" && parts.Length == 17) bikes.Add(BikeOf(parts));
                else if (mark == "$" && parts.Length == 20) aircraft.Add(AircraftOf(parts));
                else throw new FormatException("Binary_Handling: line");
            } else if (parts.Length == 33) vehicles.Add(VehicleOf(parts));
            else throw new FormatException("Binary_Handling: line");
        }
        if (!ended) throw new FormatException("Binary_Handling: truncated");
        return new Binary_Handling { Vehicles = vehicles.ToArray(), Boats = boats.ToArray(), Bikes = bikes.ToArray(), Aircraft = aircraft.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> {
            new($"Vehicles: {Vehicles.Length}"),
            new($"Boats: {Boats.Length}"),
            new($"Bikes: {Bikes.Length}"),
            new($"Aircraft: {Aircraft.Length}"),
        };
        if (Vehicles.Length != 0) {
            items.Add(new($"Vehicle: {Vehicles[0].Id}"));
            items.Add(new($"Mass: {Vehicles[0].Mass.ToString(CultureInfo.InvariantCulture)}"));
        }
        return [new("Handling", items: items)];
    }

    public sealed class Vehicle {
        public string Id = "";
        public float Mass;
        public Vector3 Dimensions, CentreOfMass;
        public int PercentSubmerged;
        public float TractionMultiplier, TractionLoss, TractionBias;
        public int Gears;
        public float MaxVelocity, EngineAcceleration;
        public string Drive = "", Engine = "";
        public float BrakeDeceleration, BrakeBias;
        public int Abs;
        public float SteeringLock, SuspensionForce, SuspensionDamping, SeatOffset, CollisionDamage;
        public int Monetary;
        public float SuspensionUpper, SuspensionLower, SuspensionBias, AntiDive;
        public int Flags, FrontLights, RearLights;
    }

    public sealed class Boat {
        public string Id = "";
        public float ThrustY, ThrustZ, ThrustAppZ, AqPlaneForce, AqPlaneLimit, AqPlaneOffset, WaveAudioMult;
        public Vector3 MoveRes, TurnRes;
        public float LookLRBehindCamHeight;
    }

    public sealed class Bike {
        public string Id = "";
        public float LeanFwdCOM, LeanFwdForce, LeanBakCOM, LeanBackForce, MaxLean, FullAnimLean, DesLean, SpeedSteer, SlipSteer, NoPlayerCOMz;
        public float WheelieAng, StoppieAng, WheelieSteer, WheelieStabMult, StoppieStabMult;
    }

    public sealed class Flying {
        public string Id = "";
        public float Thrust, ThrustFallOff, Yaw, YawStab, SideSlip, Roll, RollStab, Pitch, PitchStab, FormLift, AttackLift, MoveRes;
        public Vector3 TurnRes, SpeedRes;
    }

    static Vehicle VehicleOf(string[] p) => new() {
        Id = p[0], Mass = F(p[1]), Dimensions = V(p[2], p[3], p[4]), CentreOfMass = V(p[5], p[6], p[7]),
        PercentSubmerged = I(p[8]), TractionMultiplier = F(p[9]), TractionLoss = F(p[10]), TractionBias = F(p[11]),
        Gears = I(p[12]), MaxVelocity = F(p[13]), EngineAcceleration = F(p[14]), Drive = p[15], Engine = p[16],
        BrakeDeceleration = F(p[17]), BrakeBias = F(p[18]), Abs = I(p[19]), SteeringLock = F(p[20]),
        SuspensionForce = F(p[21]), SuspensionDamping = F(p[22]), SeatOffset = F(p[23]), CollisionDamage = F(p[24]),
        Monetary = I(p[25]), SuspensionUpper = F(p[26]), SuspensionLower = F(p[27]), SuspensionBias = F(p[28]),
        AntiDive = F(p[29]), Flags = H(p[30]), FrontLights = I(p[31]), RearLights = I(p[32]),
    };

    static Boat BoatOf(string[] p) => new() {
        Id = p[1], ThrustY = F(p[2]), ThrustZ = F(p[3]), ThrustAppZ = F(p[4]), AqPlaneForce = F(p[5]),
        AqPlaneLimit = F(p[6]), AqPlaneOffset = F(p[7]), WaveAudioMult = F(p[8]), MoveRes = V(p[9], p[10], p[11]),
        TurnRes = V(p[12], p[13], p[14]), LookLRBehindCamHeight = F(p[15]),
    };

    static Bike BikeOf(string[] p) => new() {
        Id = p[1], LeanFwdCOM = F(p[2]), LeanFwdForce = F(p[3]), LeanBakCOM = F(p[4]), LeanBackForce = F(p[5]),
        MaxLean = F(p[6]), FullAnimLean = F(p[7]), DesLean = F(p[8]), SpeedSteer = F(p[9]), SlipSteer = F(p[10]),
        NoPlayerCOMz = F(p[11]), WheelieAng = F(p[12]), StoppieAng = F(p[13]), WheelieSteer = F(p[14]),
        WheelieStabMult = F(p[15]), StoppieStabMult = F(p[16]),
    };

    static Flying AircraftOf(string[] p) => new() {
        Id = p[1], Thrust = F(p[2]), ThrustFallOff = F(p[3]), Yaw = F(p[4]), YawStab = F(p[5]), SideSlip = F(p[6]),
        Roll = F(p[7]), RollStab = F(p[8]), Pitch = F(p[9]), PitchStab = F(p[10]), FormLift = F(p[11]), AttackLift = F(p[12]),
        MoveRes = F(p[13]), TurnRes = V(p[14], p[15], p[16]), SpeedRes = V(p[17], p[18], p[19]),
    };

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Handling: line");
        return v;
    }

    static int I(string s) {
        if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Handling: line");
        return v;
    }

    static int H(string s) {
        if (s.Length == 0 || s.Length > 8) throw new FormatException("Binary_Handling: line");
        var v = 0;
        foreach (var c in s) {
            var d = c is >= '0' and <= '9' ? c - '0' : c is >= 'A' and <= 'F' ? c - 'A' + 10 : c is >= 'a' and <= 'f' ? c - 'a' + 10 : -1;
            if (d < 0 || v > 0x07FFFFFF) throw new FormatException("Binary_Handling: line");
            v = (v << 4) + d;
        }
        return v;
    }

    static Vector3 V(string a, string b, string c) => new(F(a), F(b), F(c));
}

#endregion

// water.dat is comma-separated text. A line whose first character is ; is a comment. A line whose first character is * stops the file.

#region Binary_Water

/// <summary>
/// Binary_Water
/// </summary>
public class Binary_Water : IHaveMetaInfo {
    public WaterPlane[] Planes = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Water: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Water Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Water: truncated");
        var planes = new List<WaterPlane>();
        var ended = false;
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            if (line.Length == 0 || line[0] == ';') continue;
            if (line[0] == '*') { ended = true; break; }
            var tokens = new List<string>();
            foreach (var part in line.Split(',')) {
                var token = part.Trim();
                if (token.Length != 0) tokens.Add(token);
            }
            if (tokens.Count == 0) continue;
            if (tokens.Count != 5) throw new FormatException("Binary_Water: line");
            planes.Add(new WaterPlane { Level = F(tokens[0]), XLeft = F(tokens[1]), YBottom = F(tokens[2]), XRight = F(tokens[3]), YTop = F(tokens[4]) });
        }
        if (!ended) throw new FormatException("Binary_Water: truncated");
        return new Binary_Water { Planes = planes.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Rects: {Planes.Length}") };
        if (Planes.Length != 0) items.Add(new($"Level: {Planes[0].Level.ToString(CultureInfo.InvariantCulture)}"));
        return [new("Water", items: items)];
    }

    public sealed class WaterPlane {
        public float Level, XLeft, YBottom, XRight, YTop;
    }

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Water: line");
        return v;
    }
}

#endregion

// weapon.dat is whitespace-separated text. A line whose first character is # is a comment. ENDWEAPONDATA stops the file.
// A row is a name, a fire type, twelve numbers, an animation, nine numbers, a hex flag, and a slot.

#region Binary_Weapon

/// <summary>
/// Binary_Weapon
/// </summary>
public class Binary_Weapon : IHaveMetaInfo {
    public Weapon[] Weapons = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Weapon: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Weapon Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Weapon: truncated");
        var weapons = new List<Weapon>();
        var ended = false;
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            if (line.Length == 0 || line[0] == '#') continue;
            var word = line.Trim();
            if (word.Length == 0) continue;
            if (word.Equals("ENDWEAPONDATA", StringComparison.OrdinalIgnoreCase)) { ended = true; break; }
            var tokens = word.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length != 26) throw new FormatException("Binary_Weapon: line");
            weapons.Add(WeaponOf(tokens));
        }
        if (!ended) throw new FormatException("Binary_Weapon: truncated");
        return new Binary_Weapon { Weapons = weapons.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Weapons: {Weapons.Length}") };
        if (Weapons.Length != 0) {
            items.Add(new($"Weapon: {Weapons[0].Name}"));
            items.Add(new($"Fire: {Weapons[0].FireType}"));
            items.Add(new($"Slot: {Weapons[0].Slot.ToString(CultureInfo.InvariantCulture)}"));
        }
        return [new("Weapons", items: items)];
    }

    public sealed class Weapon {
        public string Name = "", FireType = "", Anim = "";
        public float Range, Speed, Radius, LifeSpan, Spread;
        public int FiringRate, Reload, Ammo, Damage;
        public Vector3 FireOffset;
        public int AnimLoopStart, AnimLoopEnd, AnimFire, Anim2LoopStart, Anim2LoopEnd, Anim2Fire, Breakout, ModelId, Model2Id, Flags, Slot;
    }

    static Weapon WeaponOf(string[] p) => new() {
        Name = p[0], FireType = p[1], Range = F(p[2]), FiringRate = I(p[3]), Reload = I(p[4]), Ammo = I(p[5]), Damage = I(p[6]),
        Speed = F(p[7]), Radius = F(p[8]), LifeSpan = F(p[9]), Spread = F(p[10]), FireOffset = V(p[11], p[12], p[13]), Anim = p[14],
        AnimLoopStart = I(p[15]), AnimLoopEnd = I(p[16]), AnimFire = I(p[17]), Anim2LoopStart = I(p[18]), Anim2LoopEnd = I(p[19]),
        Anim2Fire = I(p[20]), Breakout = I(p[21]), ModelId = I(p[22]), Model2Id = I(p[23]), Flags = H(p[24]), Slot = I(p[25]),
    };

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Weapon: line");
        return v;
    }

    static int I(string s) {
        if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Weapon: line");
        return v;
    }

    static int H(string s) {
        if (!int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Weapon: line");
        return v;
    }

    static Vector3 V(string a, string b, string c) => new(F(a), F(b), F(c));
}

#endregion

// A .zon file is one zone section. A row is a name, a type, two corners, and a level. end closes it.

#region Binary_Zone

/// <summary>
/// Binary_Zone
/// </summary>
public class Binary_Zone : IHaveMetaInfo {
    public Zone[] Zones = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Zone: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Zone Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Zone: truncated");
        var zones = new List<Zone>();
        var opened = false;
        var ended = false;
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
            var word = line.Trim();
            if (word.Length == 0) continue;
            if (!opened) {
                if (word.Equals("zone", StringComparison.OrdinalIgnoreCase)) { opened = true; continue; }
                throw new FormatException("Binary_Zone: bad magic");
            }
            if (word.Equals("end", StringComparison.OrdinalIgnoreCase)) { ended = true; break; }
            var parts = word.Split(',');
            if (parts.Length != 9) throw new FormatException("Binary_Zone: line");
            for (var i = 0; i < parts.Length; i++) {
                parts[i] = parts[i].Trim();
                if (parts[i].Length == 0) throw new FormatException("Binary_Zone: line");
            }
            zones.Add(new Zone { Name = parts[0], Type = I(parts[1]), Min = V(parts[2], parts[3], parts[4]), Max = V(parts[5], parts[6], parts[7]), Level = I(parts[8]) });
        }
        if (!opened) throw new FormatException("Binary_Zone: bad magic");
        if (!ended) throw new FormatException("Binary_Zone: truncated");
        return new Binary_Zone { Zones = zones.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Zones: {Zones.Length}") };
        if (Zones.Length != 0) {
            items.Add(new($"Zone: {Zones[0].Name}"));
            items.Add(new($"Type: {Zones[0].Type.ToString(CultureInfo.InvariantCulture)}"));
        }
        return [new("Zones", items: items)];
    }

    public sealed class Zone {
        public string Name = "";
        public int Type;
        public Vector3 Min, Max;
        public int Level;
    }

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Zone: line");
        return v;
    }

    static int I(string s) {
        if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Zone: line");
        return v;
    }

    static Vector3 V(string a, string b, string c) => new(F(a), F(b), F(c));
}

#endregion
