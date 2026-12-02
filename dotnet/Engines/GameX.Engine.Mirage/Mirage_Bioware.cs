using GameX.Bioware.Formats.Wed;
using Mirage;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.Mirage;
using System.Threading.Tasks;
using static GameX.Bioware.Engines.WedObjectBuilder;

namespace GameX.Engines.Mirage;

/// <summary>
/// A WED becomes a Node. One child mesh per PVRZ page. Cells sit on the XY plane.
/// </summary>
public static class MirageWedObjectBuilder {
    public static async Task<Node> BuildObject(ISource source, object path, bool isStatic, MaterialManager<Material, Texture> materialManager) {
        var wed = (Binary_Wed)path;
        var name = "wed";
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in GetTexturePaths(wed)) textureManager.Preload(source, texturePath);
        var data = ToGeometry(wed);
        var gobj = new Node(name) { IsStatic = isStatic };
        for (var i = 0; i < data.Submeshes.Length; i++) {
            var sub = data.Submeshes[i];
            var mesh = MirageEngine.Tree.Resources.Add(new Mesh {
                Name = $"{name}#{sub.Page}",
                Vertices = data.Vertices,
                Normals = data.Normals,
                UVs = data.UVs,
                Triangles = sub.Triangles,
            });
            mesh.RecalculateBounds();
            var (material, _) = await materialManager.Create(source, ToMaterialProp(sub.Texture));
            var child = gobj.AddChild($"tex{sub.Page}");
            child.AddComponent(new MeshRenderer { Mesh = mesh, Material = material });
        }
        return gobj;
    }
}
