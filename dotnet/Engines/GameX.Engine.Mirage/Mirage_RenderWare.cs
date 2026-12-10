using GameX.RenderWare.Engines;
using GameX.RenderWare.Formats.RenderWare;
using Mirage;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.Mirage;
using System.Threading.Tasks;
using static GameX.RenderWare.Engines.DffObjectBuilder;

namespace GameX.Engines.Mirage;

/// <summary>
/// A RenderWare clump becomes a Node. One child mesh per material. Positions are in world space.
/// </summary>
public static class MirageDffObjectBuilder {
    public static async Task<Node> BuildObject(ISource source, object path, bool isStatic, MaterialManager<Material, Texture> materialManager) {
        var dff = (Binary_Dff)path;
        var name = "dff";
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in GetTexturePaths(dff)) textureManager.Preload(source, texturePath);
        var data = ToGeometry(dff);
        var gobj = new Node(name) { IsStatic = isStatic };
        for (var i = 0; i < data.Submeshes.Length; i++) {
            var sub = data.Submeshes[i];
            var mesh = MirageEngine.Tree.Resources.Add(new Mesh {
                Name = $"{name}#{sub.MatId}",
                Vertices = data.Vertices,
                Normals = data.Normals,
                UVs = data.UVs,
                Triangles = sub.Triangles,
            });
            mesh.RecalculateBounds();
            var (material, _) = await materialManager.Create(source, ToMaterialProp(data, sub.MatId));
            var child = gobj.AddChild($"mat{sub.MatId}");
            child.AddComponent(new MeshRenderer { Mesh = mesh, Material = material });
        }
        return gobj;
    }
}

/// <summary>
/// One opened IPL becomes a Node named ipl. One child mesh per material.
/// </summary>
public static class MirageIplObjectBuilder {
    public static async Task<Node> BuildObject(ISource source, object path, bool isStatic, MaterialManager<Material, Texture> materialManager) {
        var ipl = (Binary_Ipl)path;
        var name = "ipl";
        var data = await IplObjectBuilder.Load(source, ipl);
        var gobj = new Node(name) { IsStatic = isStatic };
        for (var i = 0; i < data.Submeshes.Length; i++) {
            var sub = data.Submeshes[i];
            var mesh = MirageEngine.Tree.Resources.Add(new Mesh {
                Name = $"{name}#{sub.MatId}",
                Vertices = data.Vertices,
                Normals = data.Normals,
                UVs = data.UVs,
                Triangles = sub.Triangles,
            });
            mesh.RecalculateBounds();
            var (material, _) = await materialManager.Create(source, ToMaterialProp(data, sub.MatId));
            var child = gobj.AddChild($"mat{sub.MatId}");
            child.AddComponent(new MeshRenderer { Mesh = mesh, Material = material });
        }
        return gobj;
    }
}
