using GameX.Bioware.Formats.Wed;
using OpenX.Gfx;
using System.Collections.Generic;
using static GameX.Bioware.Engines.WedObjectBuilder;

namespace GameX.Engines.Diligent;

/// <summary>
/// A WED kept as this engine's object. Cells sit on the XY plane. No GPU upload.
/// </summary>
public static class DiligentWedObjectBuilder {
    public static object BuildObject(object path, bool isStatic, object materialManager) {
        _ = materialManager;
        var wed = (Binary_Wed)path;
        var mesh = ToGeometry(wed);
        var paths = new List<string>();
        foreach (var texturePath in GetTexturePaths(wed)) paths.Add(texturePath);
        var props = new MaterialStd2Prop[mesh.Submeshes.Length];
        for (var i = 0; i < mesh.Submeshes.Length; i++)
            props[i] = ToMaterialProp(mesh.Submeshes[i].Texture);
        return new DiligentObject {
            Name = "wed",
            IsStatic = isStatic,
            Mesh = mesh,
            Materials = new DiligentObjectMaterials { Paths = paths.ToArray(), Props = props },
        };
    }
}
