using GameX.Bioware.Formats.Wed;
using OpenX.Gfx;
using System.Collections.Generic;
using System.Numerics;

namespace GameX.Bioware.Engines;

/// <summary>
/// Shared mesh for an Infinity WED. Cells sit on the XY plane, one quad per cell, one submesh per PVRZ page.
/// UVs address the 1024 page. Page -1 is left out. Quake's Y/Z swap is not used.
/// </summary>
public static class WedObjectBuilder {
    public class WedSubmesh {
        public int Page;
        public string Texture;
        public int[] Triangles;
    }

    public class WedMesh {
        public Vector3[] Vertices = [];
        public Vector3[] Normals = [];
        public Vector2[] UVs = [];
        public WedSubmesh[] Submeshes = [];
    }

    public static IEnumerable<string> GetTexturePaths(Binary_Wed wed) {
        if (wed?.Pages == null) yield break;
        foreach (var path in wed.Pages)
            if (!string.IsNullOrEmpty(path)) yield return path;
    }

    public static MaterialStd2Prop ToMaterialProp(string texture) {
        var mp = new MaterialStd2Prop();
        if (!string.IsNullOrEmpty(texture)) mp.Textures["Main"] = texture;
        return mp;
    }

    public static WedMesh ToGeometry(Binary_Wed wed) {
        var mesh = new WedMesh();
        if (wed?.Tiles == null || wed.Width <= 0 || wed.Height <= 0) return mesh;
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new Dictionary<int, List<int>>();
        var order = new List<int>();
        var normal = new Vector3(0, 0, 1);
        var page = (float)Binary_Wed.PageSize;
        var tile = Binary_Wed.Tile;
        for (var ty = 0; ty < wed.Height; ty++)
            for (var tx = 0; tx < wed.Width; tx++) {
                var cell = wed.Tiles[ty * wed.Width + tx];
                if (cell.Page < 0) continue;
                if (!tris.TryGetValue(cell.Page, out var list)) { list = []; tris[cell.Page] = list; order.Add(cell.Page); }
                var b = vertices.Count;
                var x0 = tx * tile;
                var y0 = ty * tile;
                vertices.Add(new Vector3(x0, y0, 0));
                vertices.Add(new Vector3(x0 + tile, y0, 0));
                vertices.Add(new Vector3(x0 + tile, y0 + tile, 0));
                vertices.Add(new Vector3(x0, y0 + tile, 0));
                for (var n = 0; n < 4; n++) normals.Add(normal);
                var u0 = cell.X / page;
                var v0 = cell.Y / page;
                var u1 = (cell.X + tile) / page;
                var v1 = (cell.Y + tile) / page;
                uvs.Add(new Vector2(u0, v0));
                uvs.Add(new Vector2(u1, v0));
                uvs.Add(new Vector2(u1, v1));
                uvs.Add(new Vector2(u0, v1));
                list.Add(b);
                list.Add(b + 1);
                list.Add(b + 2);
                list.Add(b);
                list.Add(b + 2);
                list.Add(b + 3);
            }
        order.Sort();
        var sub = new WedSubmesh[order.Count];
        for (var i = 0; i < order.Count; i++) {
            var id = order[i];
            var texture = id >= 0 && id < wed.Pages.Length ? wed.Pages[id] : null;
            if (string.IsNullOrEmpty(texture)) texture = Binary_Wed.PageFile(wed.Tileset, id);
            sub[i] = new WedSubmesh { Page = id, Texture = texture, Triangles = [.. tris[id]] };
        }
        mesh.Vertices = [.. vertices];
        mesh.Normals = [.. normals];
        mesh.UVs = [.. uvs];
        mesh.Submeshes = sub;
        return mesh;
    }
}
