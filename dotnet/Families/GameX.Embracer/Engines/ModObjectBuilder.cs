using GameX.Embracer.Formats;
using OpenX.Gfx;
using System.Collections.Generic;
using System.Numerics;

namespace GameX.Embracer.Engines;

/// <summary>
/// Shared mesh for an MDK2 model. Positions stay as stored.
/// </summary>
public static class ModObjectBuilder {
    public class ModSubmesh {
        public int MatId;
        public int[] Triangles;
    }

    public class ModMesh {
        public Vector3[] Vertices = [];
        public Vector3[] Normals = [];
        public Vector2[] UVs = [];
        public ModSubmesh[] Submeshes = [];
    }

    public static IEnumerable<string> GetTexturePaths(Binary_Mod mod) {
        if (mod?.Textures == null) yield break;
        foreach (var path in mod.Textures)
            if (!string.IsNullOrEmpty(path)) yield return path;
    }

    public static MaterialStd2Prop ToMaterialProp(Binary_Mod mod, int matId) {
        var mp = new MaterialStd2Prop();
        if (mod?.Textures != null && matId >= 0 && matId < mod.Textures.Length && !string.IsNullOrEmpty(mod.Textures[matId]))
            mp.Textures["Main"] = mod.Textures[matId];
        return mp;
    }

    public static ModMesh ToGeometry(Binary_Mod mod) {
        var verts = mod?.Positions ?? [];
        var uvs = mod?.UVs ?? [];
        var indices = mod?.Indices ?? [];
        var normals = new Vector3[verts.Length];
        var ranges = mod?.Ranges ?? [];
        if (ranges.Length == 0 && indices.Length > 0) ranges = [(0, indices.Length)];
        var subs = new List<ModSubmesh>();
        var matCount = mod?.Materials?.Length ?? 0;
        for (var m = 0; m < ranges.Length; m++) {
            var (start, count) = ranges[m];
            if (count <= 0 || start < 0 || start + count > indices.Length) continue;
            var tris = new int[count];
            for (var i = 0; i < count; i++) tris[i] = indices[start + i];
            for (var i = 0; i + 2 < count; i += 3) {
                var a = tris[i];
                var b = tris[i + 1];
                var c = tris[i + 2];
                if ((uint)a >= (uint)verts.Length || (uint)b >= (uint)verts.Length || (uint)c >= (uint)verts.Length) continue;
                var n = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
                normals[a] += n;
                normals[b] += n;
                normals[c] += n;
            }
            subs.Add(new ModSubmesh { MatId = m < matCount ? m : 0, Triangles = tris });
        }
        for (var i = 0; i < normals.Length; i++) {
            var len = normals[i].Length();
            if (len > 1e-8f) normals[i] /= len;
        }
        return new ModMesh { Vertices = verts, Normals = normals, UVs = uvs, Submeshes = [.. subs] };
    }
}
