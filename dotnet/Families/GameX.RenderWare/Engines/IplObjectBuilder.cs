using GameX.RenderWare.Formats.RenderWare;
using OpenX;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using static GameX.RenderWare.Engines.DffObjectBuilder;

namespace GameX.RenderWare.Engines;

/// <summary>
/// Places model meshes at IPL instances. Scale is applied on the model axes, then the quaternion, then the position.
/// v' = right * v.x + up * v.y + at * v.z + pos. Normals use the same rotation without the scale.
/// A missing model, or a model with no vertices, is skipped. The model name match ignores case.
/// </summary>
public static class IplObjectBuilder {
    public static DffMesh Place(Binary_Ipl ipl, Func<string, DffMesh> model) =>
        PlaceAll(ipl == null ? null : new[] { ipl }, model);

    /// <summary>Places every instance in list order. The districts share one model cache.</summary>
    public static DffMesh PlaceAll(IEnumerable<Binary_Ipl> ipls, Func<string, DffMesh> model) {
        if (ipls == null || model == null) return new DffMesh();
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs = new List<Vector2>();
        var subs = new List<DffSubmesh>();
        var cache = new Dictionary<string, DffMesh>(StringComparer.OrdinalIgnoreCase);
        foreach (var ipl in ipls) {
            if (ipl?.Instances == null) continue;
            foreach (var inst in ipl.Instances) {
                if (inst == null || string.IsNullOrEmpty(inst.Model)) continue;
                if (!cache.TryGetValue(inst.Model, out var src)) {
                    src = model(inst.Model);
                    cache[inst.Model] = src;
                }
                if (src?.Vertices == null || src.Vertices.Length == 0) continue;
                var place = InstanceFrame(inst.Rotation, inst.Scale, inst.Position);
                var spin = InstanceFrame(inst.Rotation, Vector3.One, Vector3.Zero);
                var baseV = verts.Count;
                for (var i = 0; i < src.Vertices.Length; i++) {
                    verts.Add(MulPoint(place, src.Vertices[i]));
                    var n = src.Normals != null && i < src.Normals.Length ? src.Normals[i] : Vector3.Zero;
                    norms.Add(Unit(MulDir(spin, n)));
                    uvs.Add(src.UVs != null && i < src.UVs.Length ? src.UVs[i] : Vector2.Zero);
                }
                if (src.Submeshes == null) continue;
                foreach (var sub in src.Submeshes) {
                    if (sub?.Triangles == null) continue;
                    var tris = new int[sub.Triangles.Length];
                    for (var t = 0; t < tris.Length; t++) tris[t] = sub.Triangles[t] + baseV;
                    subs.Add(new DffSubmesh { MatId = subs.Count, Triangles = tris, Texture = sub.Texture ?? "", Txd = sub.Txd ?? "" });
                }
            }
        }
        return new DffMesh { Vertices = [.. verts], Normals = [.. norms], UVs = [.. uvs], Submeshes = [.. subs] };
    }

    /// <summary>Loads each model from models/gta3.img and places this district. A missing archive returns an empty mesh.</summary>
    public static async Task<DffMesh> Load(ISource source, Binary_Ipl ipl) {
        if (source == null || ipl?.Instances == null) return new DffMesh();
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var inst in ipl.Instances) {
            if (inst == null || string.IsNullOrEmpty(inst.Model)) continue;
            if (seen.Add(inst.Model)) names.Add(inst.Model);
        }
        var loaded = new Dictionary<string, DffMesh>(StringComparer.OrdinalIgnoreCase);
        var map = await TxdLookup.Models(source);
        foreach (var name in names) loaded[name] = await Model(source, name, map);
        return Place(ipl, n => loaded.TryGetValue(n, out var m) ? m : null);
    }

    static async Task<DffMesh> Model(ISource source, string name, Dictionary<string, string> map) {
        var path = "models/gta3.img:" + name + ".dff";
        try {
            if (source is Archive arc && !arc.Contains(path)) return null;
            var obj = await source.GetAsset<Binary_Dff>(path, throwOnError: false);
            if (obj == null) return null;
            var mesh = ToGeometry(obj);
            TxdLookup.Stamp(mesh, TxdLookup.ForModel(map, name));
            return mesh;
        }
        catch { return null; }
    }

    /// <summary>Right, up, and at are the scaled quaternion axes. w is the real part.</summary>
    public static Frame InstanceFrame(Vector4 q, Vector3 scale, Vector3 pos) {
        var x = q.X; var y = q.Y; var z = q.Z; var w = q.W;
        var x2 = x + x; var y2 = y + y; var z2 = z + z;
        var xx = x * x2; var xy = x * y2; var xz = x * z2;
        var yy = y * y2; var yz = y * z2; var zz = z * z2;
        var wx = w * x2; var wy = w * y2; var wz = w * z2;
        return new Frame {
            Right = new Vector3(1f - (yy + zz), xy + wz, xz - wy) * scale.X,
            Up = new Vector3(xy - wz, 1f - (xx + zz), yz + wx) * scale.Y,
            At = new Vector3(xz + wy, yz - wx, 1f - (xx + yy)) * scale.Z,
            Pos = pos,
        };
    }

    static Vector3 Unit(Vector3 v) { var len = v.Length(); return len > 1e-8f ? v / len : v; }
}
