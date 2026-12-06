using GameX.Embracer.Engines;
using GameX.Embracer.Formats;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.OpenGL;
using System;
using System.Threading.Tasks;
using static GameX.Embracer.Engines.ModObjectBuilder;

namespace GameX.Engines.OpenGL;

/// <summary>
/// An MDK2 model kept as the shared mesh. Positions stay as stored.
/// </summary>
public class OpenGLModObject : IGlDrawable {
    public string Name;
    public bool IsStatic;
    public ModMesh Data;
    public MaterialStd2Prop[] Materials = [];
    GlMeshDraw _draw;

    public void DrawGl() {
        if (_draw == null) _draw = new GlMeshDraw(Data?.Vertices, Cat(Data?.Submeshes));
        _draw.DrawGl();
    }

    static int[] Cat(ModSubmesh[] subs) {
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

public static class OpenGLModObjectBuilder {
    public static Task<object> BuildObject(ISource source, object path, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager) {
        var mod = (Binary_Mod)path;
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in GetTexturePaths(mod)) textureManager.Preload(source, texturePath);
        var data = ToGeometry(mod);
        var materials = new MaterialStd2Prop[data.Submeshes.Length];
        for (var i = 0; i < data.Submeshes.Length; i++) materials[i] = ToMaterialProp(mod, data.Submeshes[i].MatId);
        return Task.FromResult<object>(new OpenGLModObject { Name = "mod", IsStatic = isStatic, Data = data, Materials = materials });
    }
}
