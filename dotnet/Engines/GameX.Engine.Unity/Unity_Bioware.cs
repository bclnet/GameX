using GameX.Bioware.Formats.Wed;
using OpenX;
using OpenX.Gfx;
using System.Threading.Tasks;
using UnityEngine;
using static GameX.Bioware.Engines.WedObjectBuilder;
using Object = UnityEngine.GameObject;

namespace GameX.Engines.Unity;

/// <summary>
/// A WED becomes one mesh. Faces are split by PVRZ page. Cells sit on the XY plane.
/// </summary>
public static class UnityWedObjectBuilder {
    public static async Task<Object> BuildObject(ISource source, object path, bool isStatic, MaterialManager<Material, Texture2D> materialManager) {
        var wed = (Binary_Wed)path;
        var name = "wed";
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in GetTexturePaths(wed)) textureManager.Preload(source, texturePath);
        var data = ToGeometry(wed);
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
            (materials[i], _) = await materialManager.Create(source, ToMaterialProp(sub.Texture));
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
