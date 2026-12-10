using GameX.RenderWare.Engines;
using GameX.RenderWare.Formats.RenderWare;
using OpenX;
using OpenX.Gfx;
using System.Threading.Tasks;
using UnityEngine;
using static GameX.RenderWare.Engines.DffObjectBuilder;
using Object = UnityEngine.GameObject;

namespace GameX.Engines.Unity;

/// <summary>
/// A RenderWare clump becomes one mesh. Faces are split by material. Positions are in world space.
/// </summary>
public static class UnityDffObjectBuilder {
    public static async Task<Object> BuildObject(ISource source, object path, bool isStatic, MaterialManager<Material, Texture2D> materialManager) {
        var dff = (Binary_Dff)path;
        var name = "dff";
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in GetTexturePaths(dff)) textureManager.Preload(source, texturePath);
        var data = ToGeometry(dff);
        var gobj = new Object(name) { isStatic = isStatic };
        var mesh = new Mesh { name = name };
        mesh.vertices = ToV3(data.Vertices);
        if (data.Normals.Length > 0) mesh.normals = ToV3(data.Normals);
        if (data.UVs.Length > 0) mesh.uv = ToV2(data.UVs);
        mesh.subMeshCount = data.Submeshes.Length;
        var materials = new Material[data.Submeshes.Length];
        for (var i = 0; i < data.Submeshes.Length; i++) {
            var sub = data.Submeshes[i];
            mesh.SetTriangles(sub.Triangles, i);
            (materials[i], _) = await materialManager.Create(source, ToMaterialProp(data, sub.MatId));
        }
        if (data.Vertices.Length > 0) mesh.RecalculateBounds();
        gobj.AddComponent<MeshFilter>().mesh = mesh;
        gobj.AddComponent<MeshRenderer>().materials = materials;
        return gobj;
    }

    static Vector3[] ToV3(System.Numerics.Vector3[] s) {
        var d = new Vector3[s.Length];
        for (var i = 0; i < s.Length; i++) d[i] = new Vector3(s[i].X, s[i].Y, s[i].Z);
        return d;
    }

    static Vector2[] ToV2(System.Numerics.Vector2[] s) {
        var d = new Vector2[s.Length];
        for (var i = 0; i < s.Length; i++) d[i] = new Vector2(s[i].X, s[i].Y);
        return d;
    }
}

/// <summary>
/// One opened IPL becomes one mesh. Faces are split by material.
/// </summary>
public static class UnityIplObjectBuilder {
    public static async Task<Object> BuildObject(ISource source, object path, bool isStatic, MaterialManager<Material, Texture2D> materialManager) {
        var ipl = (Binary_Ipl)path;
        var name = "ipl";
        var data = await IplObjectBuilder.Load(source, ipl);
        var gobj = new Object(name) { isStatic = isStatic };
        var mesh = new Mesh { name = name };
        mesh.vertices = ToV3(data.Vertices);
        if (data.Normals.Length > 0) mesh.normals = ToV3(data.Normals);
        if (data.UVs.Length > 0) mesh.uv = ToV2(data.UVs);
        mesh.subMeshCount = data.Submeshes.Length;
        var materials = new Material[data.Submeshes.Length];
        for (var i = 0; i < data.Submeshes.Length; i++) {
            var sub = data.Submeshes[i];
            mesh.SetTriangles(sub.Triangles, i);
            (materials[i], _) = await materialManager.Create(source, ToMaterialProp(data, sub.MatId));
        }
        if (data.Vertices.Length > 0) mesh.RecalculateBounds();
        gobj.AddComponent<MeshFilter>().mesh = mesh;
        gobj.AddComponent<MeshRenderer>().materials = materials;
        return gobj;
    }

    static Vector3[] ToV3(System.Numerics.Vector3[] s) {
        var d = new Vector3[s.Length];
        for (var i = 0; i < s.Length; i++) d[i] = new Vector3(s[i].X, s[i].Y, s[i].Z);
        return d;
    }

    static Vector2[] ToV2(System.Numerics.Vector2[] s) {
        var d = new Vector2[s.Length];
        for (var i = 0; i < s.Length; i++) d[i] = new Vector2(s[i].X, s[i].Y);
        return d;
    }
}
