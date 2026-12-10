using GameX.RenderWare.Engines;
using GameX.RenderWare.Formats.RenderWare;
using OpenTK.Graphics.OpenGL;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.OpenGL;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using static GameX.RenderWare.Engines.DffObjectBuilder;

namespace GameX.Engines.OpenGL;

/// <summary>
/// A RenderWare clump kept as the shared mesh. Positions are in world space.
/// Each submesh samples one face of its dictionary. A missing face stays gray. <see cref="GlMeshDraw"/> is unchanged.
/// </summary>
public class OpenGLDffObject : IGlDrawable {
    public string Name;
    public bool IsStatic;
    public DffMesh Data;
    public MaterialStd2Prop[] Materials = [];
    public ISource Source;
    public TextureManager<int> Manager;
    int[] _textures;
    GlDffDraw _draw;

    public void DrawGl() {
        if (_textures == null) _textures = LoadTextures();
        if (_draw == null) _draw = new GlDffDraw(Data);
        _draw.Draw(_textures);
    }

    int[] LoadTextures() {
        var subs = Data?.Submeshes;
        if (subs == null || subs.Length == 0) return [];
        var textures = new int[subs.Length];
        if (Manager == null || Source == null) return textures;
        var opened = new Dictionary<string, Binary_Txd>(StringComparer.OrdinalIgnoreCase);
        var cache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < subs.Length; i++) {
            var txd = subs[i]?.Txd;
            var raster = subs[i]?.Texture;
            if (string.IsNullOrEmpty(txd) || string.IsNullOrEmpty(raster)) continue;
            var key = txd + "\n" + raster;
            if (cache.TryGetValue(key, out var id)) { textures[i] = id; continue; }
            var tex = 0;
            try {
                if (!opened.TryGetValue(txd, out var dict)) {
                    dict = TxdLookup.Open(Source, txd).GetAwaiter().GetResult();
                    opened[txd] = dict;
                }
                if (dict != null && dict.TryFace(raster, out var index)) {
                    var made = Manager.Create(Source, new FaceView(dict, index)).GetAwaiter().GetResult();
                    tex = made.tex;
                }
            }
            catch (Exception e) { Console.WriteLine($"dff texture {txd} {raster}: {e.GetBaseException().Message}"); }
            cache[key] = tex;
            textures[i] = tex;
        }
        return textures;
    }
}

/// <summary>One face of a shared dictionary. The manager caches by this object, so each face is its own key.</summary>
sealed class FaceView : ITexture {
    readonly Binary_Txd Txd;
    readonly int Index;
    public int Width { get; }
    public int Height { get; }
    public int Depth => 0;
    public int MipMaps => 1;
    public TextureFlags TexFlags => 0;

    public FaceView(Binary_Txd txd, int index) {
        Txd = txd;
        Index = index;
        txd.Select(index);
        Width = txd.Width;
        Height = txd.Height;
    }

    public T Create<T>(string platform, Func<object, T> func) {
        Txd.Select(Index);
        return Txd.Create(platform, func);
    }
}

/// <summary>
/// One clump or district in clip space. Positions match <see cref="GlMeshDraw"/>. UVs sample the face, and v is flipped.
/// </summary>
sealed class GlDffDraw {
    readonly Vector3[] _vertices;
    readonly Vector2[] _uvs;
    readonly (int first, int count)[] _ranges;
    readonly int[] _indices;
    int _vao;
    bool _ready;
    static int _program;
    static int _hasTex;
    static int _texLoc;

    public GlDffDraw(DffMesh data) {
        _vertices = data?.Vertices ?? [];
        _uvs = data?.UVs ?? [];
        var subs = data?.Submeshes;
        if (subs == null || subs.Length == 0 || _uvs.Length != _vertices.Length) { _ranges = []; _indices = []; return; }
        var n = 0;
        foreach (var s in subs) n += s?.Triangles?.Length ?? 0;
        var indices = new int[n];
        var ranges = new (int first, int count)[subs.Length];
        var o = 0;
        for (var i = 0; i < subs.Length; i++) {
            var tris = subs[i]?.Triangles;
            var len = tris?.Length ?? 0;
            ranges[i] = (o, len);
            if (tris != null && len > 0) { Array.Copy(tris, 0, indices, o, len); o += len; }
        }
        _ranges = ranges;
        _indices = indices;
    }

    public void Draw(int[] textures) {
        if (!_ready) Upload();
        if (_vao == 0 || _indices.Length == 0) return;
        GL.UseProgram(_program);
        GL.Uniform1i(_texLoc, 0);
        GL.BindVertexArray(_vao);
        GL.ActiveTexture(TextureUnit.Texture0);
        for (var i = 0; i < _ranges.Length; i++) {
            var (first, count) = _ranges[i];
            if (count <= 0) continue;
            var tex = textures != null && i < textures.Length ? textures[i] : 0;
            if (tex != 0) {
                GL.BindTexture(TextureTarget.Texture2D, tex);
                GL.TexParameteri(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
                GL.TexParameteri(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
                GL.TexParameteri(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
                GL.TexParameteri(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
                GL.Uniform1i(_hasTex, 1);
            }
            else {
                GL.BindTexture(TextureTarget.Texture2D, 0);
                GL.Uniform1i(_hasTex, 0);
            }
            GL.DrawElements(PrimitiveType.Triangles, count, DrawElementsType.UnsignedInt, first * 4);
        }
        GL.BindVertexArray(0);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        GL.UseProgram(0);
    }

    void Upload() {
        _ready = true;
        if (_vertices.Length == 0 || _indices.Length == 0 || _uvs.Length != _vertices.Length) return;
        var min = _vertices[0];
        var max = _vertices[0];
        for (var i = 1; i < _vertices.Length; i++) {
            min = Vector3.Min(min, _vertices[i]);
            max = Vector3.Max(max, _vertices[i]);
        }
        var center = (min + max) * 0.5f;
        var ext = Vector3.Max(max - center, center - min);
        var scale = Math.Max(ext.X, Math.Max(ext.Y, ext.Z));
        if (scale < 1e-6f) scale = 1f;
        scale = 0.8f / scale;
        var packed = new float[_vertices.Length * 5];
        for (var i = 0; i < _vertices.Length; i++) {
            var p = (_vertices[i] - center) * scale;
            var o = i * 5;
            packed[o] = p.X * 0.9f + p.Z * 0.35f;
            packed[o + 1] = p.Y * 0.9f - p.Z * 0.2f;
            packed[o + 2] = 0f;
            packed[o + 3] = _uvs[i].X;
            packed[o + 4] = 1f - _uvs[i].Y;
        }
        _vao = GL.GenVertexArray();
        GL.BindVertexArray(_vao);
        var vbo = GL.GenBuffer();
        GL.BindBuffer(BufferTarget.ArrayBuffer, vbo);
        GL.BufferData(BufferTarget.ArrayBuffer, packed.Length * sizeof(float), packed, BufferUsage.StaticDraw);
        GL.EnableVertexAttribArray(0);
        GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 20, 0);
        GL.EnableVertexAttribArray(1);
        GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 20, 12);
        var ibo = GL.GenBuffer();
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, ibo);
        GL.BufferData(BufferTarget.ElementArrayBuffer, _indices.Length * sizeof(int), _indices, BufferUsage.StaticDraw);
        GL.BindVertexArray(0);
        Program();
    }

    static void Program() {
        if (_program != 0) return;
        var vs = GL.CreateShader(ShaderType.VertexShader);
        GL.ShaderSource(vs, "#version 330 core\nlayout(location=0) in vec3 a;\nlayout(location=1) in vec2 u;\nout vec2 v;\nvoid main(){ gl_Position = vec4(a, 1.0); v = u; }\n");
        GL.CompileShader(vs);
        var fs = GL.CreateShader(ShaderType.FragmentShader);
        GL.ShaderSource(fs, "#version 330 core\nin vec2 v;\nuniform sampler2D tex;\nuniform int hasTex;\nout vec4 c;\nvoid main(){ c = hasTex == 1 ? texture(tex, v) : vec4(0.75, 0.78, 0.82, 1.0); }\n");
        GL.CompileShader(fs);
        var program = GL.CreateProgram();
        GL.AttachShader(program, vs);
        GL.AttachShader(program, fs);
        GL.LinkProgram(program);
        GL.GetShaderi(vs, ShaderParameterName.CompileStatus, out var vsStatus);
        if (vsStatus != 1) { GL.GetShaderInfoLog(vs, out var vsInfo); Console.WriteLine(vsInfo); }
        GL.GetShaderi(fs, ShaderParameterName.CompileStatus, out var fsStatus);
        if (fsStatus != 1) { GL.GetShaderInfoLog(fs, out var fsInfo); Console.WriteLine(fsInfo); }
        GL.DeleteShader(vs);
        GL.DeleteShader(fs);
        GL.GetProgrami(program, ProgramProperty.LinkStatus, out var linkStatus);
        if (linkStatus != 1) { GL.GetProgramInfoLog(program, out var linkInfo); Console.WriteLine(linkInfo); }
        _program = program;
        _hasTex = GL.GetUniformLocation(program, "hasTex");
        _texLoc = GL.GetUniformLocation(program, "tex");
    }
}

public static class OpenGLDffObjectBuilder {
    public static async Task<object> BuildObject(ISource source, object path, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager) {
        var dff = (Binary_Dff)path;
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in GetTexturePaths(dff)) textureManager.Preload(source, texturePath);
        var data = ToGeometry(dff);
        var map = await TxdLookup.Models(source);
        TxdLookup.Stamp(data, TxdLookup.ForModel(map, TxdLookup.Stem(dff?.BinPath)));
        var materials = new MaterialStd2Prop[data.Submeshes.Length];
        for (var i = 0; i < data.Submeshes.Length; i++) materials[i] = ToMaterialProp(data, data.Submeshes[i].MatId);
        return new OpenGLDffObject { Name = "dff", IsStatic = isStatic, Data = data, Materials = materials, Source = source, Manager = textureManager };
    }
}

/// <summary>
/// One opened IPL placed from models/gta3.img. Each submesh samples the dictionary Load stamped.
/// </summary>
public static class OpenGLIplObjectBuilder {
    public static async Task<object> BuildObject(ISource source, object path, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager) {
        var ipl = (Binary_Ipl)path;
        var data = await IplObjectBuilder.Load(source, ipl);
        var materials = new MaterialStd2Prop[data.Submeshes.Length];
        for (var i = 0; i < data.Submeshes.Length; i++) materials[i] = ToMaterialProp(data, data.Submeshes[i].MatId);
        return new OpenGLDffObject { Name = "ipl", IsStatic = isStatic, Data = data, Materials = materials, Source = source, Manager = materialManager.TextureManager };
    }
}
