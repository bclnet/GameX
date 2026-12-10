using GameX.Embracer.Formats;
using OpenX.Gfx;
using System.Collections.Generic;
using System.Numerics;

namespace GameX.Embracer.Engines;

/// <summary>
/// Shared mesh for a Soul Reaver model. Positions stay as stored.
/// </summary>
public static class SrmObjectBuilder {
    public class SrmSubmesh {
        public int MatId;
        public int[] Triangles;
    }

    public class SrmMesh {
        public Vector3[] Vertices = [];
        public Vector3[] Normals = [];
        public Vector2[] UVs = [];
        public SrmSubmesh[] Submeshes = [];
    }

    public static IEnumerable<string> GetTexturePaths(Binary_Srm srm) {
        if (srm?.Textures == null) yield break;
        foreach (var path in srm.Textures)
            if (!string.IsNullOrEmpty(path)) yield return path;
    }

    public static MaterialStd2Prop ToMaterialProp(Binary_Srm srm, int matId) {
        var mp = new MaterialStd2Prop();
        if (srm?.Textures != null && matId >= 0 && matId < srm.Textures.Length && !string.IsNullOrEmpty(srm.Textures[matId]))
            mp.Textures["Main"] = srm.Textures[matId];
        return mp;
    }

    public static SrmMesh ToGeometry(Binary_Srm srm) {
        var verts = srm?.Positions ?? [];
        var uvs = srm?.UVs ?? [];
        var indices = srm?.Indices ?? [];
        var normals = new Vector3[verts.Length];
        var ranges = srm?.Ranges ?? [];
        if (ranges.Length == 0 && indices.Length > 0) ranges = [(0, indices.Length)];
        var subs = new List<SrmSubmesh>();
        var matCount = srm?.Materials?.Length ?? 0;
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
            subs.Add(new SrmSubmesh { MatId = m < matCount ? m : 0, Triangles = tris });
        }
        for (var i = 0; i < normals.Length; i++) {
            var len = normals[i].Length();
            if (len > 1e-8f) normals[i] /= len;
        }
        return new SrmMesh { Vertices = verts, Normals = normals, UVs = uvs, Submeshes = [.. subs] };
    }
}
