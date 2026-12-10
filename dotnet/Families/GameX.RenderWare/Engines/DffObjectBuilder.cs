using GameX.RenderWare.Formats.RenderWare;
using OpenX.Gfx;
using System.Collections.Generic;
using System.Numerics;

namespace GameX.RenderWare.Engines;

/// <summary>
/// Shared mesh for a RenderWare clump. A child frame is parent * child.
/// v' = right * v.x + up * v.y + at * v.z + pos. Each atomic copies its geometry.
/// </summary>
public static class DffObjectBuilder {
    public class DffSubmesh {
        public int MatId;
        public int[] Triangles;
        public string Texture = "";
        public string Txd = "";
    }

    public class DffMesh {
        public Vector3[] Vertices = [];
        public Vector3[] Normals = [];
        public Vector2[] UVs = [];
        public DffSubmesh[] Submeshes = [];
    }

    public static IEnumerable<string> GetTexturePaths(Binary_Dff dff) {
        if (dff?.Geoms == null) yield break;
        foreach (var geom in dff.Geoms)
            if (geom?.Materials != null)
                foreach (var mat in geom.Materials)
                    if (!string.IsNullOrEmpty(mat?.Texture)) yield return mat.Texture;
    }

    public static MaterialStd2Prop ToMaterialProp(DffMesh mesh, int matId) {
        var mp = new MaterialStd2Prop();
        if (mesh?.Submeshes != null && matId >= 0 && matId < mesh.Submeshes.Length && !string.IsNullOrEmpty(mesh.Submeshes[matId].Texture))
            mp.Textures["Main"] = mesh.Submeshes[matId].Texture;
        return mp;
    }

    public static DffMesh ToGeometry(Binary_Dff dff) {
        var world = Worlds(dff?.Frames);
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs = new List<Vector2>();
        var subs = new List<DffSubmesh>();
        if (dff?.Atomics == null || dff.Geoms == null) return new DffMesh();
        foreach (var atomic in dff.Atomics) {
            if (atomic == null || (atomic.Flags & 4) == 0) continue;
            if ((uint)atomic.Geom >= (uint)dff.Geoms.Length || (uint)atomic.Frame >= (uint)world.Length) continue;
            var geom = dff.Geoms[atomic.Geom];
            if (geom?.Positions == null || geom.Positions.Length == 0) continue;
            var frame = world[atomic.Frame];
            var baseV = verts.Count;
            for (var i = 0; i < geom.Positions.Length; i++) {
                verts.Add(MulPoint(frame, geom.Positions[i]));
                var n = geom.Normals != null && i < geom.Normals.Length ? geom.Normals[i] : Vector3.Zero;
                norms.Add(Unit(MulDir(frame, n)));
                uvs.Add(geom.UVs != null && i < geom.UVs.Length ? geom.UVs[i] : Vector2.Zero);
            }
            var nTri = geom.Indices == null ? 0 : geom.Indices.Length / 3;
            var buckets = new Dictionary<int, List<int>>();
            var order = new List<int>();
            for (var t = 0; t < nTri; t++) {
                var mat = geom.MatIds != null && t < geom.MatIds.Length ? geom.MatIds[t] : 0;
                if (!buckets.TryGetValue(mat, out var list)) { list = []; buckets[mat] = list; order.Add(mat); }
                list.Add(baseV + geom.Indices[t * 3]);
                list.Add(baseV + geom.Indices[t * 3 + 1]);
                list.Add(baseV + geom.Indices[t * 3 + 2]);
            }
            foreach (var mat in order) {
                var tex = geom.Materials != null && (uint)mat < (uint)geom.Materials.Length ? geom.Materials[mat].Texture : "";
                subs.Add(new DffSubmesh { MatId = subs.Count, Triangles = [.. buckets[mat]], Texture = tex ?? "" });
            }
        }
        return new DffMesh { Vertices = [.. verts], Normals = [.. norms], UVs = [.. uvs], Submeshes = [.. subs] };
    }

    /// <summary>World frame of each node. A parent outside the list leaves the local matrix.</summary>
    public static Frame[] Worlds(Binary_Dff.Frame[] frames) {
        frames ??= [];
        var world = new Frame[frames.Length];
        for (var i = 0; i < frames.Length; i++) WorldAt(frames, i, world, 0);
        return world;
    }

    static Frame WorldAt(Binary_Dff.Frame[] frames, int i, Frame[] world, int depth) {
        if (world[i] != null) return world[i];
        var local = frames[i] ?? new Binary_Dff.Frame { Right = Vector3.UnitX, Up = Vector3.UnitY, At = Vector3.UnitZ };
        Frame w;
        var p = local.Parent;
        if ((uint)p >= (uint)frames.Length || p == i || depth > frames.Length) w = Copy(local);
        else w = Mul(WorldAt(frames, p, world, depth + 1), local);
        world[i] = w;
        return w;
    }

    public static Frame Mul(Frame parent, Binary_Dff.Frame child) => new() {
        Right = MulDir(parent, child.Right),
        Up = MulDir(parent, child.Up),
        At = MulDir(parent, child.At),
        Pos = MulPoint(parent, child.Pos),
    };

    public static Vector3 MulPoint(Frame f, Vector3 v) => f.Right * v.X + f.Up * v.Y + f.At * v.Z + f.Pos;
    public static Vector3 MulDir(Frame f, Vector3 v) => f.Right * v.X + f.Up * v.Y + f.At * v.Z;

    static Frame Copy(Binary_Dff.Frame f) => new() { Right = f.Right, Up = f.Up, At = f.At, Pos = f.Pos };
    static Vector3 Unit(Vector3 v) { var len = v.Length(); return len > 1e-8f ? v / len : v; }

    public class Frame {
        public Vector3 Right, Up, At, Pos;
    }
}
