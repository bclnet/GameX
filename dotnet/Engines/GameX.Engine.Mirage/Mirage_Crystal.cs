using GameX.Embracer.Engines;
using GameX.Embracer.Formats;
using Mirage;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.Mirage;
using System.Threading.Tasks;
using static GameX.Embracer.Engines.SrmObjectBuilder;

namespace GameX.Engines.Mirage;

/// <summary>
/// A Soul Reaver model becomes a Node. One child mesh per material. Positions stay as stored.
/// </summary>
public static class MirageSrmObjectBuilder {
    public static async Task<Node> BuildObject(ISource source, object path, bool isStatic, MaterialManager<Material, Texture> materialManager) {
        var srm = (Binary_Srm)path;
        var name = "srm";
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in GetTexturePaths(srm)) textureManager.Preload(source, texturePath);
        var data = ToGeometry(srm);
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
            var (material, _) = await materialManager.Create(source, ToMaterialProp(srm, sub.MatId));
            var child = gobj.AddChild($"mat{sub.MatId}");
            child.AddComponent(new MeshRenderer { Mesh = mesh, Material = material });
        }
        return gobj;
    }
}
