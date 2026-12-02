using GameX.Bioware.Engines;
using GameX.Bioware.Formats.Wed;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.OpenGL;
using System;
using System.Threading.Tasks;
using static GameX.Bioware.Engines.WedObjectBuilder;

namespace GameX.Engines.OpenGL;

/// <summary>
/// A WED drawn through the same clip-space mesh OpenGL already uses for a BSP.
/// </summary>
public class OpenGLWedObject : IGlDrawable {
    public string Name;
    public bool IsStatic;
    public WedObjectBuilder.WedMesh Data;
    public MaterialStd2Prop[] Materials = [];
    GlMeshDraw _draw;

    public void DrawGl() {
        if (_draw == null) _draw = new GlMeshDraw(Data?.Vertices, Cat(Data?.Submeshes));
        _draw.DrawGl();
    }

    static int[] Cat(WedObjectBuilder.WedSubmesh[] subs) {
        if (subs == null || subs.Length == 0) return [];
        var n = 0;
        foreach (var s in subs) n += s?.Triangles?.Length ?? 0;
        var all = new int[n];
        var o = 0;
        foreach (var s in subs) {
            if (s?.Triangles == null) continue;
            Array.Copy(s.Triangles, 0, all, o, s.Triangles.Length);
            o += s.Triangles.Length;
        }
        return all;
    }
}

public static class OpenGLWedObjectBuilder {
    public static Task<object> BuildObject(ISource source, object path, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager) {
        var wed = (Binary_Wed)path;
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in GetTexturePaths(wed)) textureManager.Preload(source, texturePath);
        var data = ToGeometry(wed);
        var materials = new MaterialStd2Prop[data.Submeshes.Length];
        for (var i = 0; i < data.Submeshes.Length; i++)
            materials[i] = ToMaterialProp(data.Submeshes[i].Texture);
        return Task.FromResult<object>(new OpenGLWedObject { Name = "wed", IsStatic = isStatic, Data = data, Materials = materials });
    }
}
