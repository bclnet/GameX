using GameX.Bioware.Formats.Wed;
using Stride.Engine;
using static GameX.Bioware.Engines.WedObjectBuilder;

namespace GameX.Engines.Stride;

/// <summary>
/// A WED kept as the shared mesh on a Stride entity. Cells sit on the XY plane.
/// </summary>
public static class StrideWedObjectBuilder {
    public static Entity BuildObject(object path, bool isStatic, object materialManager) {
        var wed = (Binary_Wed)path;
        foreach (var texturePath in GetTexturePaths(wed))
            if (materialManager != null) _ = texturePath;
        var mesh = ToGeometry(wed);
        var materials = new object[mesh.Submeshes.Length];
        for (var i = 0; i < mesh.Submeshes.Length; i++)
            materials[i] = ToMaterialProp(mesh.Submeshes[i].Texture);
        var holder = new StrideObjectHolder {
            Name = "wed",
            IsStatic = isStatic,
            Mesh = mesh,
            Materials = materials,
        };
        var entity = new Entity(holder.Name);
        entity.Add(holder);
        return entity;
    }
}
