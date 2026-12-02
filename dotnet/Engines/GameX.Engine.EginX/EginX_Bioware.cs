using GameX.Bioware.Formats.Wed;
using static GameX.Bioware.Engines.WedObjectBuilder;

namespace GameX.Engines.EginX;

/// <summary>
/// A WED kept as the shared mesh. The EginX runtime is not built yet, so nothing is uploaded.
/// </summary>
public static class EginXWedObjectBuilder {
    public static object BuildObject(object path, bool isStatic, object materialManager) {
        var wed = (Binary_Wed)path;
        foreach (var texturePath in GetTexturePaths(wed))
            if (materialManager != null) _ = texturePath;
        var mesh = ToGeometry(wed);
        var materials = new object[mesh.Submeshes.Length];
        for (var i = 0; i < mesh.Submeshes.Length; i++)
            materials[i] = ToMaterialProp(mesh.Submeshes[i].Texture);
        return new EginXObjectHolder {
            Name = "wed",
            IsStatic = isStatic,
            Mesh = mesh,
            Materials = materials,
        };
    }
}
