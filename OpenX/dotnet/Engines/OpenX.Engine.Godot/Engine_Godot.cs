using Godot;
using OpenX.Client;
using OpenX.Gfx;
using OpenX.Gfx.Godot;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using static OpenX.Gfx.TextureFormat;
using XShader = Godot.Shader;
#pragma warning disable CS0649, CS0169

[assembly: InternalsVisibleTo("OpenX.GfxTests")]

namespace OpenX;

#region Client

public class GodotClientHost : IClientHost, ISceneHost {
    readonly Func<ClientBase> _client;
    readonly string[] _args;
    Process _proc;

    public Control Canvas { get; }
    public ClientBase Client { get; private set; }
    public SceneBase Scene { get; private set; }
    public Action TickHook;
    public Action PaintHook;
    public Action<SceneBase> SceneHook;

    public GodotClientHost(Func<ClientBase> client = null, string[] args = null, object canvas = null) {
        _client = client;
        _args = args ?? [];
        Canvas = (Control)canvas;
    }

    bool _disposed;

    public void Dispose() {
        if (_disposed) return;
        _disposed = true;
        try { _proc?.Kill(entireProcessTree: true); } catch { }
        _proc?.Dispose();
        _proc = null;
        Scene?.Dispose();
        Client?.Dispose();
        Scene = null;
        Client = null;
    }

    public void Run() {
        if (Canvas != null) {
            Client = _client();
            Client.Host = this;
            Client.LoadContent().GetAwaiter().GetResult();
            return;
        }
        var exe = FindGodot();
        var project = FindApp();
        var info = new ProcessStartInfo {
            FileName = exe,
            UseShellExecute = false,
        };
        info.ArgumentList.Add("--path");
        info.ArgumentList.Add(project);
        if (_args.Length > 0) {
            info.ArgumentList.Add("--");
            foreach (var a in _args) info.ArgumentList.Add(a);
        }
        _proc = Process.Start(info) ?? throw new InvalidOperationException($"Godot did not start: {exe}");
        _proc.WaitForExit();
    }

    public void SetScene(SceneBase scene) {
        Scene?.Dispose();
        Scene = scene;
        SceneHook?.Invoke(scene);
        Scene?.Load();
    }

    public void Tick() {
        var now = (uint)Time.GetTicksMsec();
        GlobalTime.Delta = GlobalTime.Ticks == 0 ? 0.016f : (now - GlobalTime.Ticks) / 1000f;
        GlobalTime.Ticks = now;
        TickHook?.Invoke();
        Scene?.Update();
        Scene?.Draw();
        Canvas?.QueueRedraw();
    }

    public void Paint() => PaintHook?.Invoke();

    static string FindGodot() {
        var env = System.Environment.GetEnvironmentVariable("GODOT");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
        var exe = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles), "Godot_v4.8", "Godot_v4.8-stable_mono_win64.exe");
        if (File.Exists(exe)) return exe;
        throw new FileNotFoundException("Godot 4.8 mono was not at Program Files\\Godot_v4.8.");
    }

    static string FindApp() {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) {
            var project = Path.Combine(d.FullName, "dotnet", "Apps", "GameX.App.Godot", "project.godot");
            if (File.Exists(project)) return Path.GetDirectoryName(project);
        }
        throw new FileNotFoundException("dotnet/Apps/GameX.App.Godot/project.godot was not found.");
    }
}

#endregion

#region Engine

// GodotObjectBuilder : MISSING
class GodotGfxModelBuilder : GfxModelBuilder<Node, Material, Texture2D> {
    Node _prefabObj;

    public override Node Instance(Node src, Node parent) {
        if (src == null) return null;
        var s = src.Duplicate();
        if (parent != null) parent.AddChild(s);
        else {
            var tree = Godot.Engine.GetMainLoop() as SceneTree;
            var root = tree?.CurrentScene ?? tree?.Root;
            root?.AddChild(s);
        }
        return s;
    }

    public async override Task<Node> Create(ISource source, object path, bool isStatic, MaterialManager<Material, Texture2D> materialManager) {
        var builder = GodotX.BuildersByType[path.GetType()];
        var s = await builder(source, path, isStatic, materialManager);
        s.Reparent(_prefabObj);
        //s.transform.parent = _prefabObj.transform;
        // Add LOD support to the prefab.
        //var lod = s.AddComponent<LODGroup>();
        //lod.SetLODs([new(0.015f, s.GetComponentsInChildren<UnityEngine.Renderer>())]);
        return s;
    }

    public override void Ensure() {
        if (_prefabObj != null) return;
        _prefabObj = new Node3D { Name = "_Prefabs" };
        //_prefabObj.Visible = false;
    }
}

// GodotShaderBuilder : MISSING

// GodotTextureBuilder
class GodotTextureBuilder : TextureBuilder<Texture2D> {
    Texture2D _defaultTexture;
    public override Texture2D Default => _defaultTexture ??= CreateDefaultTexture();

    public void Release() {
        if (_defaultTexture != null) { /*DeleteTexture(_defaultTexture);*/ _defaultTexture = null; }
    }

    Texture2D CreateDefaultTexture() => CreateSolid(4, 4, [
        0.9f, 0.2f, 0.8f, 1f,
        0f, 0.9f, 0f, 1f,
        0.9f, 0.2f, 0.8f, 1f,
        0f, 0.9f, 0f, 1f,

        0f, 0.9f, 0f, 1f,
        0.9f, 0.2f, 0.8f, 1f,
        0f, 0.9f, 0f, 1f,
        0.9f, 0.2f, 0.8f, 1f,

        0.9f, 0.2f, 0.8f, 1f,
        0f, 0.9f, 0f, 1f,
        0.9f, 0.2f, 0.8f, 1f,
        0f, 0.9f, 0f, 1f,

        0f, 0.9f, 0f, 1f,
        0.9f, 0.2f, 0.8f, 1f,
        0f, 0.9f, 0f, 1f,
        0.9f, 0.2f, 0.8f, 1f,
    ]);

    public override Texture2D CreateNormalMap(Texture2D src, float strength) => throw new NotImplementedException();
    public override Texture2D CreateSolid(int width, int height, float[] rgbas) {
        var img = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        img.Fill(new Color(rgbas[0], rgbas[1], rgbas[2], rgbas[3]));
        var tex = ImageTexture.CreateFromImage(img);
        return tex;
    }
    // https://docs.godotengine.org/en/stable/classes/class_image.html
    public override Texture2D Create(Texture2D reuse, ITexture src, System.Range? range = null) => src.Create("GD", x => {
        switch (x) {
            case TextureAsBytes t:
                if (t.Bytes == null) return Default;
                else if (t.Format is ValueTuple<TextureFormat, TexturePixel> z) {
                    var (format, pixel) = z;
                    bool s = (pixel & TexturePixel.Signed) != 0, f = (pixel & TexturePixel.Float) != 0;
                    var imageFormat = format switch {
                        DXT1 => Image.Format.Dxt1,
                        //DXT1A => default,
                        DXT3 => Image.Format.Dxt3,
                        DXT5 => Image.Format.Dxt5,
                        BC4 => Image.Format.RgtcR,
                        BC5 => Image.Format.RgtcRg,
                        //BC6H => default,
                        //BC7 => default,
                        //ETC2 => default,
                        //ETC2_EAC => default,
                        //I8 => default,
                        L8 => Image.Format.L8,
                        R8 => Image.Format.R8,
                        R16 => f ? Image.Format.Rh : s ? Image.Format.R16 : Image.Format.R16I,
                        RG16 => f ? Image.Format.Rgf : s ? Image.Format.Rg16 : Image.Format.Rg16I,
                        RGB24 => f ? Image.Format.Rgbf : s ? Image.Format.Rgb8 : Image.Format.Rgb8,
                        RGB565 => Image.Format.Rgb565,
                        RGBA32 => f ? Image.Format.Rgbaf : s ? Image.Format.Rgba8 : Image.Format.Rgba8,
                        //ARGB32 => default,
                        BGRA32 => Image.Format.Rgbaf,
                        //BGRA1555 => default,
                        _ => throw new ArgumentOutOfRangeException("format", $"{format}")
                    };
                    var img = Image.CreateFromData(src.Width, src.Height, src.MipMaps > 1, imageFormat, t.Bytes);
                    Log.Info("Pre Save");
                    var err = img.SavePng("user://Test.png");
                    Log.Info($"Post Save {err}");
                    return null;
                    //var tex = ImageTexture.CreateFromImage(img) ?? throw new Exception($"Unable to create texture: {img}"); tex.ResourceName = "tex";
                    //return tex;
                }
                else throw new ArgumentOutOfRangeException(nameof(t.Format), $"{t.Format}");
            default: throw new ArgumentOutOfRangeException(nameof(x), $"{x}");
        }
    });
    public override void Delete(Texture2D src) => src.TakeOverPath(null);
}

class GodotMaterialBuilder(TextureManager<Texture2D> textureManager) : MaterialBuilder<Material, Texture2D>(textureManager) {
    Material _defaultMaterial;
    public override Material Default => _defaultMaterial ??= new StandardMaterial3D();

    Material _terrainMaterial;
    public override Material Terrain => _terrainMaterial ??= new StandardMaterial3D();

    public override async Task<Material> Create(ISource source, object path) {
        switch (path) {
            case MaterialStdProp p: {
                    var m = new StandardMaterial3D();
                    //m.AlbedoColor = new Color(1, 0, 0);
                    //m.Roughness = 0.5f;

                    //if (p.AlphaBlended) m.SetFloat(Cutoff, 0.5f);
                    //else if (p.AlphaTest) m.EnableKeyword("_ALPHATEST_ON");
                    var mainTex = p.Textures.TryGetValue("Main", out var z) ? z : default;
                    if (mainTex != null) {
                        m.AlbedoTexture = (await TextureManager.Create(source, mainTex)).tex;
                        var bumpTex = p.Textures.TryGetValue("Bump", out z) ? z : default;
                        if (bumpTex != null)
                            m.NormalTexture = (await TextureManager.Create(source, bumpTex)).tex;
                    }
                    return m;
                }
            default: throw new ArgumentOutOfRangeException(nameof(path));
        }
    }
}

// GodotGfxApi
public class GodotGfxApi : IOpenGfxApi<Node3D, Material> {
    public void Parent(Node3D source, Node3D parent) => parent.AddChild(source);
    public void Transform(Node3D source, System.Numerics.Vector3 position, System.Numerics.Quaternion rotation, System.Numerics.Vector3 localScale) {
        var transform = new Transform3D { Origin = position.ToGodot() };
        source.Transform = transform;
    }
    public void Transform(Node3D source, System.Numerics.Vector3 position, System.Numerics.Matrix4x4 rotation, System.Numerics.Vector3 localScale) {
        var transform = new Transform3D { Origin = position.ToGodot() };
        source.Transform = transform;
    }
    public void AddMissingMeshCollidersRecursively(Node3D source, bool isStatic) => source.AddMissingMeshCollidersRecursively(isStatic);
    public void SetLayerRecursively(Node3D source, int layer) { }
    public object CreateMesh(object mesh) => throw new NotImplementedException();
    public Node3D CreateObject(string name, string tag = null, Node3D parent = null) => throw new NotImplementedException();
    public void AddMeshRenderer(Node3D source, object mesh, Material material, bool enabled, bool isStatic) {
        //source.AddComponent<MeshFilter>().mesh = (Mesh)mesh;
        //var meshRenderer = source.AddComponent<MeshRenderer>();
        //meshRenderer.material = material;
        //meshRenderer.enabled = enabled;
        //source.isStatic = isStatic;
    }
    public void AddSkinnedMeshRenderer(Node3D source, object mesh, Material material, bool enabled, bool isStatic) {
        //var skin = source.AddComponent<SkinnedMeshRenderer>();
        //skin.sharedMesh = (Mesh)mesh;
        //skin.bones = null;
        //skin.rootBone = null;
        //skin.sharedMaterial = material;
        //skin.enabled = enabled;
        //source.isStatic = isStatic;
    }
    public void AddMeshCollider(Node3D source, object mesh, bool isKinematic, bool isStatic) {
        //if (!isStatic)
        //{
        //    source.AddComponent<BoxCollider>();
        //    source.AddComponent<Rigidbody>().isKinematic = isKinematic;
        //}
        //else source.AddComponent<MeshCollider>().sharedMesh = (Mesh)mesh;
    }
    public void Attach(GfxAttach method, Node3D src, params object[] args) => throw new NotImplementedException();
    public void SetVisible(Node3D src, bool visible) => throw new NotImplementedException();
    public void Destroy(Node3D src) => throw new NotImplementedException();
}

// GodotGfxSprite
public class GodotGfxSprite : IOpenGfxSprite<Node, Sprite2D> {
    readonly SpriteManager<Sprite2D> _spriteManager;
    public GodotGfxSprite() {
        //_spriteManager = new SpriteManager<Sprite2D>(source, new GodotSpriteBuilder());
    }

    public SpriteManager<Sprite2D> SpriteManager => _spriteManager;
    public void Preload(ISource source, object path) => _spriteManager.Preload(source, path);
    public Task<(Sprite2D spr, object tag)> Create(ISource source, object path, Node parent = default) => _spriteManager.Create(source, path);
    public (Sprite2D sprite, GfxSpriteSheet.Frame frame) Frame(object texture, GfxSpriteSheet sheet, int index) {
        var frame = sheet.Frames[index];
        var atlas = new AtlasTexture { Atlas = (Texture2D)texture, Region = new Rect2(frame.X, frame.Y, frame.Width, frame.Height) };
        return (new Sprite2D { Texture = atlas, Offset = new Vector2(frame.Pivot.X * frame.Width, frame.Pivot.Y * frame.Height) }, frame);
    }
}

// GodotGfxSpriteAlt
public class GodotGfxSpriteAlt : IOpenGfxSprite<Node, Sprite3D> {
    readonly SpriteManager<Sprite3D> _spriteManager;
    public GodotGfxSpriteAlt() {
        //_spriteManager = new SpriteManager<Sprite2D>(source, new GodotSpriteBuilder());
    }

    public SpriteManager<Sprite3D> SpriteManager => _spriteManager;
    public void Preload(ISource source, object path) => _spriteManager.Preload(source, path);
    public Task<(Sprite3D spr, object tag)> Create(ISource source, object path, Node parent = default) => _spriteManager.Create(source, path);
    public (Sprite3D sprite, GfxSpriteSheet.Frame frame) Frame(object texture, GfxSpriteSheet sheet, int index) {
        var frame = sheet.Frames[index];
        var atlas = new AtlasTexture { Atlas = (Texture2D)texture, Region = new Rect2(frame.X, frame.Y, frame.Width, frame.Height) };
        return (new Sprite3D { Texture = atlas, Offset = new Vector2(frame.Pivot.X * frame.Width, frame.Pivot.Y * frame.Height) }, frame);
    }
}

// GodotGfxModel
public class GodotGfxModel : IOpenGfxModel<Node, Material, Texture2D, XShader> {
    readonly MaterialManager<Material, Texture2D> _materialManager;
    readonly GfxModelManager<Node, Material, Texture2D> _objectManager;
    readonly ShaderManager<XShader> _shaderManager;
    readonly TextureManager<Texture2D> _textureManager;
    public GodotGfxModel() {
        _textureManager = new TextureManager<Texture2D>(new GodotTextureBuilder());
        _materialManager = new MaterialManager<Material, Texture2D>(_textureManager, new GodotMaterialBuilder(_textureManager));
        _objectManager = new GfxModelManager<Node, Material, Texture2D>(_materialManager, new GodotGfxModelBuilder());
        //_shaderManager = new ShaderManager<int>(source, new GodotShaderBuilder());
    }

    public MaterialManager<Material, Texture2D> MaterialManager => _materialManager;
    public GfxModelManager<Node, Material, Texture2D> ObjectManager => _objectManager;
    public ShaderManager<XShader> ShaderManager => throw new NotImplementedException(); //_shaderManager;
    public TextureManager<Texture2D> TextureManager => _textureManager;
    public void Preload(ISource source, object path) => _objectManager.Preload(source, path);
    public void PreloadTexture(ISource source, object path) => _textureManager.Preload(source, path);
    public Task<(Node obj, object tag)> Create(ISource source, object path, bool isStatic, Node parent = default) => throw new NotImplementedException();
    public Task<(XShader sha, object tag)> CreateShader(ISource source, object path, Dictionary<string, bool> args = null) => throw new NotImplementedException();
    public Task<(Texture2D tex, object tag)> CreateTexture(ISource source, object path, System.Range? level = null) => _textureManager.Create(source, path, level);
    public void Post(Node src, System.Numerics.Vector3 position, System.Numerics.Vector3 eulerAngles, float? scale, Node parent) => throw new NotImplementedException();
}

// GodotSfx
public class GodotSfx : SystemSfx { }

// GodotEngine
public class GodotEngine : Engine {
    public static readonly Engine This = new GodotEngine();
    GodotEngine() : base("GD", "Godot") {
        Caps = EngineX.Caps.Drawing;
        GfxFactory = () => [new GodotGfxApi(), new GodotGfxSprite(), new GodotGfxSpriteAlt(), new GodotGfxModel(), null, null];
        SfxFactory = () => [new GodotSfx()];
        LogFunc = a => {
            var s = a?.Replace("\r", "");
            GD.Print(s);
#if LOGCAT
            Console.WriteLine(s);
#endif
        };
    }
}

// GodotShellEngine
public class GodotShellEngine : Engine {
    public static readonly Engine This = new GodotShellEngine();
    GodotShellEngine() : base("GD", "Godot") { }
}

#endregion