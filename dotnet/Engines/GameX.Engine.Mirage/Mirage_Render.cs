using GameX.ZeniMax.Formats.Danae;
using GameX.Embracer.Formats;
using GameX.ZeniMax.Formats.IdTech;
using GameX.Gamebryo.Formats.Nif;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.Mirage;

using GameX.EA.Formats.Wed;
using GameX.RenderWare.Formats.RenderWare;

namespace GameX.Engines.Mirage;

/// <summary>
/// MirageRenderer - the GameX entry point for the Mirage engine (code "MR"). Same shape as OpenGLRenderer, but the result is a scene tree you can read as text.
/// </summary>
public static class MirageRenderer {
    static MirageRenderer() {
        MirageX.BuildersByType[typeof(Binary_Nif)] = MirageNifObjectBuilder.BuildObject;
        MirageX.BuildersByType[typeof(Binary_Ftl)] = MirageFtlObjectBuilder.BuildObject;
        MirageX.BuildersByType[typeof(Binary_Fts)] = MirageFtsObjectBuilder.BuildObject;
        MirageX.BuildersByType[typeof(Binary_BspX)] = MirageBspObjectBuilder.BuildObject;
        MirageX.BuildersByType[typeof(Binary_Wed)] = MirageWedObjectBuilder.BuildObject;
        MirageX.BuildersByType[typeof(Binary_Mod)] = MirageModObjectBuilder.BuildObject;
        MirageX.BuildersByType[typeof(Binary_Srm)] = MirageSrmObjectBuilder.BuildObject;
        MirageX.BuildersByType[typeof(Binary_Dff)] = MirageDffObjectBuilder.BuildObject;
        MirageX.BuildersByType[typeof(Binary_Ipl)] = MirageIplObjectBuilder.BuildObject;
    }

    /// <summary>
    /// Forces the static constructor, so the builders are registered before anything asks for them.
    /// </summary>
    public static void Register() { }

    public static Renderer CreateRenderer(object parent, IOpenGfx[] gfx, ISource source, object obj, string type) {
        if (obj is IHaveSource z) source = z.Source;
        return type switch {
            "TestTri" => new TestTriRenderer(gfx, source, obj),
            "Texture" or "VideoTexture" => new TextureRenderer(gfx, source, obj, 0.., false),
            "Sprite" => new SpriteRenderer(gfx, source, obj),
            "SpriteSheet" => new SpriteSheetRenderer(gfx, source, obj),
            "Object" => new ObjectRenderer(gfx, source, obj),
            "Model" => new ModelRenderer(gfx, source, obj),
            "Level" => new LevelRenderer(gfx, source, obj),
            "Material" => new MaterialRenderer(gfx, source, obj),
            "Audio" => new AudioRenderer(EngineX.Sfx, source, obj),
            _ => default,
        };
    }
}
