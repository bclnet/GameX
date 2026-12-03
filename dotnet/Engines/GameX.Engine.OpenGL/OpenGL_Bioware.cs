using GameX.Bioware.Engines;
using GameX.Bioware.Formats.Wed;
using OpenTK.Graphics.OpenGL;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.OpenGL;
using System;
using System.Numerics;
using System.Threading.Tasks;
using static GameX.Bioware.Engines.WedObjectBuilder;

namespace GameX.Engines.OpenGL;

/// <summary>
/// A WED. Each page is one submesh. The first draw uploads that page, once a GL context exists.
/// A missing page stays the gray a BSP uses. <see cref="GlMeshDraw"/> is unchanged.
/// </summary>
public class OpenGLWedObject : IGlDrawable {
    public string Name;
    public bool IsStatic;
    public WedObjectBuilder.WedMesh Data;
    public MaterialStd2Prop[] Materials = [];
    public ISource Source;
    public TextureManager<int> Manager;
    int[] _textures;
    GlWedDraw _draw;

    public void DrawGl() {
        if (_textures == null) _textures = LoadTextures();
        if (_draw == null) _draw = new GlWedDraw(Data);
        _draw.Draw(_textures);
    }

    int[] LoadTextures() {
        var subs = Data?.Submeshes;
        if (subs == null || subs.Length == 0) return [];
        var textures = new int[subs.Length];
        if (Manager == null || Source == null) return textures;
        for (var i = 0; i < subs.Length; i++) {
            var path = subs[i]?.Texture;
            if (string.IsNullOrEmpty(path)) continue;
            try {
                var made = Manager.Create(ArchiveFor(Source, path), path).GetAwaiter().GetResult();
                textures[i] = made.tex;
            }
            catch (Exception e) { Console.WriteLine($"wed texture {path}: {e.GetBaseException().Message}"); }
        }
        return textures;
    }

    /// <summary>
    /// The explorer source is the game. A page path is a file inside one pak, usually the key.
    /// A single-pak game is that key already.
    /// </summary>
    static ISource ArchiveFor(ISource source, string path) {
        if (source is GameX.MultiArchive multi)
            foreach (var arc in multi.Archives)
                try { if (arc != null && arc.Contains(path)) return arc; }
                catch { }
        return source;
    }
}

/// <summary>
/// One WED in clip space. Positions match <see cref="GlMeshDraw"/>. UVs sample the page, and v is flipped.
/// </summary>
sealed class GlWedDraw {
    readonly Vector3[] _vertices;
    readonly Vector2[] _uvs;
    readonly (int first, int count)[] _ranges;
    readonly int[] _indices;
    int _vao;
    bool _ready;
    static int _program;
    static int _hasTex;
    static int _texLoc;

    public GlWedDraw(WedMesh data) {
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
                GL.TexParameteri(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
                GL.TexParameteri(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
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

public static class OpenGLWedObjectBuilder {
    public static Task<object> BuildObject(ISource source, object path, bool isStatic, MaterialManager<GLRenderMaterial, int> materialManager) {
        var wed = (Binary_Wed)path;
        var textureManager = materialManager.TextureManager;
        foreach (var texturePath in GetTexturePaths(wed)) textureManager.Preload(source, texturePath);
        var data = ToGeometry(wed);
        var materials = new MaterialStd2Prop[data.Submeshes.Length];
        for (var i = 0; i < data.Submeshes.Length; i++)
            materials[i] = ToMaterialProp(data.Submeshes[i].Texture);
        return Task.FromResult<object>(new OpenGLWedObject { Name = "wed", IsStatic = isStatic, Data = data, Materials = materials, Source = source, Manager = textureManager });
    }
}
