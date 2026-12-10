using GameX.RenderWare.Engines;
using GameX.RenderWare.Formats.RenderWare;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.OpenGL;
using System;
using System.Threading.Tasks;
using static GameX.RenderWare.Engines.DffObjectBuilder;

namespace GameX.Engines.OpenGL;

/// <summary>
/// A RenderWare clump kept as the shared mesh. Positions are in world space.
/// </summary>
public class OpenGLDffObject : IGlDrawable {
    public string Name;
    public bool IsStatic;
    public DffMesh Data;
    public MaterialStd2Prop[] Materials = [];
    GlMeshDraw _draw;

    public void DrawGl() {
        if (_draw == null) _draw = new GlMeshDraw(Data?.Vertices, Cat(Data?.Submeshes));
        _draw.DrawGl();
    }

    static int[] Cat(DffSubmesh[] subs) {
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

public static class OpenGLDffObjectBuilder {
    public static Task<object> BuildObject(ISource source, object path, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager) {
        var dff = (Binary_Dff)path;
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in GetTexturePaths(dff)) textureManager.Preload(source, texturePath);
        var data = ToGeometry(dff);
        var materials = new MaterialStd2Prop[data.Submeshes.Length];
        for (var i = 0; i < data.Submeshes.Length; i++) materials[i] = ToMaterialProp(data, data.Submeshes[i].MatId);
        return Task.FromResult<object>(new OpenGLDffObject { Name = "dff", IsStatic = isStatic, Data = data, Materials = materials });
    }
}

/// <summary>
/// One opened IPL placed from models/gta3.img. The draw is the same gray mesh as a clump.
/// </summary>
public static class OpenGLIplObjectBuilder {
    public static async Task<object> BuildObject(ISource source, object path, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager) {
        var ipl = (Binary_Ipl)path;
        var data = await IplObjectBuilder.Load(source, ipl);
        var materials = new MaterialStd2Prop[data.Submeshes.Length];
        for (var i = 0; i < data.Submeshes.Length; i++) materials[i] = ToMaterialProp(data, data.Submeshes[i].MatId);
        return new OpenGLDffObject { Name = "ipl", IsStatic = isStatic, Data = data, Materials = materials };
    }
}
