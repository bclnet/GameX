using OpenX.Gfx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace GameX.RenderWare.Formats.RenderWare;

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
