using GameX.Embracer.Engines;
using GameX.Embracer.Formats;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.OpenGL;
using System;
using System.Threading.Tasks;
using static GameX.Embracer.Engines.SrmObjectBuilder;

namespace GameX.Engines.OpenGL;

/// <summary>
/// A Soul Reaver model kept as the shared mesh. Positions stay as stored.
/// </summary>
public class OpenGLSrmObject : IGlDrawable {
    public string Name;
    public bool IsStatic;
    public SrmMesh Data;
    public MaterialStd2Prop[] Materials = [];
    GlMeshDraw _draw;

    public void DrawGl() {
        if (_draw == null) _draw = new GlMeshDraw(Data?.Vertices, Cat(Data?.Submeshes));
        _draw.DrawGl();
    }

    static int[] Cat(SrmSubmesh[] subs) {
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

public static class OpenGLSrmObjectBuilder {
    public static Task<object> BuildObject(ISource source, object path, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager) {
        var srm = (Binary_Srm)path;
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in GetTexturePaths(srm)) textureManager.Preload(source, texturePath);
        var data = ToGeometry(srm);
        var materials = new MaterialStd2Prop[data.Submeshes.Length];
        for (var i = 0; i < data.Submeshes.Length; i++) materials[i] = ToMaterialProp(srm, data.Submeshes[i].MatId);
        return Task.FromResult<object>(new OpenGLSrmObject { Name = "srm", IsStatic = isStatic, Data = data, Materials = materials });
    }
}
