using OpenX.Gfx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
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

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Dff: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Dff Read(byte[] data) {
        if (data == null || data.Length < 12) throw new FormatException("Binary_Dff: truncated");
        var at = 0;
        if (!Next(data, ref at, data.Length, out var type, out var body, out var bodyEnd, out var lib)) throw new FormatException("Binary_Dff: truncated");
        if (type != 16) throw new FormatException("Binary_Dff: bad magic");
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
