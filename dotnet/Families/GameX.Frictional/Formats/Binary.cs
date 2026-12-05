using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Frictional.Formats;

#region Binary_Abc

public class Binary_Abc : IHaveMetaInfo {
    public Binary_Abc() { }
    public Binary_Abc(BinaryReader r) => Read(r);

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new MetaInfo("BinaryPak", items: [
            //new($"Type: {Type}"),
        ])
    ];

    public unsafe void Read(BinaryReader r)
        => throw new NotImplementedException();
}

#endregion

#region Binary_Hpl

public unsafe class Binary_Hpl : ArcBinary<Binary_Hpl> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var files = source.Files = [];

        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        throw new NotImplementedException();
    }
}

#endregion

#region Binary_Msh

// HPL2 version 7 and HPL3 version 8. Magic is 0x76034569. Penumbra has no .msh.
public class Binary_Msh : IHaveMetaInfo {
    public const uint Magic = 0x76034569;

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Msh(r));

    public readonly uint Version;
    public readonly int Submeshes;
    public readonly int Vertices;
    public readonly int Indices;
    public readonly int Bones;
    public readonly int Nodes;
    public readonly int Animations;
    public readonly int Frames;

    public Binary_Msh(BinaryReader r) {
        var magic = HplBinary.U32(r, "Binary_Msh");
        if (magic != Magic) throw new FormatException($"Binary_Msh: unknown magic {magic:X8}");
        Version = HplBinary.U32(r, "Binary_Msh");
        if (Version != 7 && Version != 8) throw new FormatException($"Binary_Msh: unknown version {Version}");
        var flags = Version > 7 ? HplBinary.U32(r, "Binary_Msh") : 0;
        Submeshes = HplBinary.Count(r, "Binary_Msh");
        HplBinary.U32(r, "Binary_Msh");
        var bones = 0;
        var nodes = 0;
        if (HplBinary.U8(r, "Binary_Msh") != 0) bones = HplBinary.Bones(r, HplBinary.Count(r, "Binary_Msh"));
        nodes = HplBinary.Nodes(r, HplBinary.Count(r, "Binary_Msh"));
        var vertices = 0;
        var indices = 0;
        for (var i = 0; i < Submeshes; i++) HplBinary.Submesh(r, Version, ref vertices, ref indices);
        Animations = HplBinary.Count(r, "Binary_Msh");
        var frames = 0;
        var hasBox = Version > 7 && (flags & 3) != 0;
        for (var i = 0; i < Animations; i++) frames += HplBinary.Animation(r, hasBox, "Binary_Msh");
        Bones = bones;
        Nodes = nodes;
        Vertices = vertices;
        Indices = indices;
        Frames = frames;
        HplBinary.End(r, "Binary_Msh");
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new MetaInfo("Mesh", items: [
            new MetaInfo($"Version: {Version}"),
            new MetaInfo($"Submeshes: {Submeshes}"),
            new MetaInfo($"Vertices: {Vertices}"),
            new MetaInfo($"Indices: {Indices}"),
            new MetaInfo($"Bones: {Bones}"),
            new MetaInfo($"Nodes: {Nodes}"),
            new MetaInfo($"Animations: {Animations}"),
            new MetaInfo($"Frames: {Frames}"),
        ]),
    ];
}

#endregion

#region Binary_Anm

// Same magic as a mesh. Version 7 is HPL2, 8 is an HPL3 clip without bounds, 10 stores bounds.
public class Binary_Anm : IHaveMetaInfo {
    public const uint Magic = Binary_Msh.Magic;

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Anm(r));

    public readonly uint Version;
    public readonly int Tracks;
    public readonly int Frames;
    public readonly int BoundingBoxes;

    public Binary_Anm(BinaryReader r) {
        var magic = HplBinary.U32(r, "Binary_Anm");
        if (magic != Magic) throw new FormatException($"Binary_Anm: unknown magic {magic:X8}");
        Version = HplBinary.U32(r, "Binary_Anm");
        if (Version != 7 && Version != 8 && Version != 10) throw new FormatException($"Binary_Anm: unknown version {Version}");
        var boxes = 0;
        (Tracks, Frames, boxes) = HplBinary.AnimationCounts(r, Version == 10, "Binary_Anm");
        BoundingBoxes = boxes;
        HplBinary.End(r, "Binary_Anm");
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new MetaInfo("Animation", items: [
            new MetaInfo($"Version: {Version}"),
            new MetaInfo($"Tracks: {Tracks}"),
            new MetaInfo($"Frames: {Frames}"),
            new MetaInfo($"BoundingBoxes: {BoundingBoxes}"),
        ]),
    ];
}

#endregion

#region Binary_MapCache

// Magic 0xF441451F. Version 10 is HPL2. Versions 20 and 24 are HPL3 and add three header counts.
public class Binary_MapCache : IHaveMetaInfo {
    public const uint Magic = 0xF441451F;

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_MapCache(r));

    public readonly uint Version;
    public readonly int MeshBodies;
    public readonly int ShapeBodies;
    public readonly int MeshEntities;
    public readonly int Materials;
    public readonly int VertexBuffers;
    public readonly int Extra;

    public Binary_MapCache(BinaryReader r) {
        var magic = HplBinary.U32(r, "Binary_MapCache");
        if (magic != Magic) throw new FormatException($"Binary_MapCache: unknown magic {magic:X8}");
        Version = HplBinary.U32(r, "Binary_MapCache");
        if (Version != 10 && Version != 11 && Version != 20 && Version != 24) throw new FormatException($"Binary_MapCache: unknown version {Version}");
        MeshBodies = HplBinary.Count(r, "Binary_MapCache");
        ShapeBodies = HplBinary.Count(r, "Binary_MapCache");
        MeshEntities = HplBinary.Count(r, "Binary_MapCache");
        if (Version > 11) {
            Materials = HplBinary.Count(r, "Binary_MapCache");
            VertexBuffers = HplBinary.Count(r, "Binary_MapCache");
            Extra = HplBinary.Count(r, "Binary_MapCache");
        }
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> {
            new($"Version: {Version}"),
            new($"MeshBodies: {MeshBodies}"),
            new($"ShapeBodies: {ShapeBodies}"),
            new($"MeshEntities: {MeshEntities}"),
        };
        if (Version > 11) {
            items.Add(new MetaInfo($"Materials: {Materials}"));
            items.Add(new MetaInfo($"VertexBuffers: {VertexBuffers}"));
            items.Add(new MetaInfo($"Extra: {Extra}"));
        }
        return [new MetaInfo("MapCache", items: items)];
    }
}

#endregion

static class HplBinary {
    public static uint U32(BinaryReader r, string who) {
        if (r.BaseStream.Length - r.BaseStream.Position < 4) throw new FormatException($"{who}: truncated");
        return r.ReadUInt32();
    }

    public static ushort U16(BinaryReader r, string who) {
        if (r.BaseStream.Length - r.BaseStream.Position < 2) throw new FormatException($"{who}: truncated");
        return r.ReadUInt16();
    }

    public static byte U8(BinaryReader r, string who) {
        if (r.BaseStream.Position >= r.BaseStream.Length) throw new FormatException($"{who}: truncated");
        return r.ReadByte();
    }

    public static int Count(BinaryReader r, string who) {
        var n = U32(r, who);
        if (n > int.MaxValue) throw new FormatException($"{who}: truncated");
        return (int)n;
    }

    public static void Skip(BinaryReader r, long count, int size, string who) {
        var n = count * size;
        if (count < 0 || n < 0 || r.BaseStream.Length - r.BaseStream.Position < n) throw new FormatException($"{who}: truncated");
        r.BaseStream.Position += n;
    }

    public static void SkipCString(BinaryReader r, string who) {
        var left = r.BaseStream.Length - r.BaseStream.Position;
        for (var i = 0L; i < left; i++) if (r.ReadByte() == 0) return;
        throw new FormatException($"{who}: truncated");
    }

    public static void End(BinaryReader r, string who) {
        var left = r.BaseStream.Length - r.BaseStream.Position;
        if (left != 0) throw new FormatException($"{who}: {left} bytes left");
    }

    public static int Bones(BinaryReader r, int count) {
        var n = 0;
        for (var i = 0; i < count; i++) {
            SkipCString(r, "Binary_Msh");
            SkipCString(r, "Binary_Msh");
            Skip(r, 16, 4, "Binary_Msh");
            n += 1 + Bones(r, Count(r, "Binary_Msh"));
        }
        return n;
    }

    public static int Nodes(BinaryReader r, int count) {
        var n = 0;
        for (var i = 0; i < count; i++) {
            SkipCString(r, "Binary_Msh");
            Skip(r, 16, 4, "Binary_Msh");
            U32(r, "Binary_Msh");
            n += 1 + Nodes(r, Count(r, "Binary_Msh"));
        }
        return n;
    }

    public static void Submesh(BinaryReader r, uint version, ref int vertices, ref int indices) {
        SkipCString(r, "Binary_Msh");
        SkipCString(r, "Binary_Msh");
        Skip(r, 16, 4, "Binary_Msh");
        Skip(r, 3, 4, "Binary_Msh");
        U8(r, "Binary_Msh");
        var colliders = Count(r, "Binary_Msh");
        for (var i = 0; i < colliders; i++) {
            U16(r, "Binary_Msh");
            Skip(r, 16, 4, "Binary_Msh");
            Skip(r, 3, 4, "Binary_Msh");
            U8(r, "Binary_Msh");
        }
        var pairs = Count(r, "Binary_Msh");
        Skip(r, pairs, 12, "Binary_Msh");
        var verts = Count(r, "Binary_Msh");
        var arrays = Count(r, "Binary_Msh");
        vertices += verts;
        for (var i = 0; i < arrays; i++) {
            U16(r, "Binary_Msh");
            var format = U16(r, "Binary_Msh");
            U32(r, "Binary_Msh");
            var components = Count(r, "Binary_Msh");
            if (format > 2) throw new FormatException($"Binary_Msh: unknown element format {format}");
            Skip(r, (long)verts * components, 4, "Binary_Msh");
        }
        if (version > 7) {
            var lods = Count(r, "Binary_Msh");
            for (var i = 0; i < lods; i++) {
                var n = Count(r, "Binary_Msh");
                Skip(r, 1, 4, "Binary_Msh");
                Skip(r, n, 4, "Binary_Msh");
                indices += n;
            }
        } else {
            var n = Count(r, "Binary_Msh");
            Skip(r, n, 4, "Binary_Msh");
            indices += n;
        }
    }

    public static int Animation(BinaryReader r, bool hasBox, string who) {
        var (_, frames, _) = AnimationCounts(r, hasBox, who);
        return frames;
    }

    public static (int tracks, int frames, int boxes) AnimationCounts(BinaryReader r, bool hasBox, string who) {
        SkipCString(r, who);
        Skip(r, 1, 4, who);
        var tracks = Count(r, who);
        var boxes = hasBox ? Count(r, who) : 0;
        var frames = 0;
        for (var i = 0; i < tracks; i++) {
            SkipCString(r, who);
            U16(r, who);
            var n = Count(r, who);
            Skip(r, n, 32, who);
            frames += n;
        }
        Skip(r, boxes, 28, who);
        return (tracks, frames, boxes);
    }
}