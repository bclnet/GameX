using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.Sdl;
using GameX.ZeniMax.Formats.Danae;
using GameX.ZeniMax.Formats.IdTech;
using GameX.Gamebase.Formats.Gamebryo;
#pragma warning disable CS9113

using GameX.EA.Formats.Wed;

namespace GameX.Engines.Sdl;

public static class SdlRenderer {
    static SdlRenderer() {
        SdlX.BuildersByType[typeof(Binary_Nif)] = SdlNifObjectBuilder.BuildObject;
        SdlX.BuildersByType[typeof(Binary_Ftl)] = SdlFtlObjectBuilder.BuildObject;
        SdlX.BuildersByType[typeof(Binary_Fts)] = SdlFtsObjectBuilder.BuildObject;
        SdlX.BuildersByType[typeof(Binary_BspX)] = SdlBspObjectBuilder.BuildObject;
        SdlX.BuildersByType[typeof(Binary_Wed)] = SdlWedObjectBuilder.BuildObject;
    }
    public static Renderer CreateRenderer(object parent, IOpenGfx[] gfx, ISource source, object obj, string type) {
        if (obj is IHaveSource z) source = z.Source;
        return type switch {
            "TestTri" => new TestTriRenderer(gfx, source, obj),
            "Texture" => new SpriteRenderer(gfx, source, obj),
            "Object" => new ObjectRenderer(gfx, source, obj),
            _ => default,
        };
    }
}
