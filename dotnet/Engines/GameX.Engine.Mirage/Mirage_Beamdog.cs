using GameX.Embracer.Engines;
using GameX.Embracer.Formats;
using Mirage;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.Mirage;
using System.Threading.Tasks;
using static GameX.Embracer.Engines.ModObjectBuilder;

namespace GameX.Engines.Mirage;

/// <summary>
/// An MDK2 model becomes a Node. One child mesh per material. Positions stay as stored.
/// </summary>
public static class MirageModObjectBuilder {
    public static async Task<Node> BuildObject(ISource source, object path, bool isStatic, MaterialManager<Material, Texture> materialManager) {
        var mod = (Binary_Mod)path;
        var name = "mod";
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in GetTexturePaths(mod)) textureManager.Preload(source, texturePath);
        var data = ToGeometry(mod);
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
            var (material, _) = await materialManager.Create(source, ToMaterialProp(mod, sub.MatId));
            var child = gobj.AddChild($"mat{sub.MatId}");
            child.AddComponent(new MeshRenderer { Mesh = mesh, Material = material });
        }
        return gobj;
    }
}
