using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.EginX;
using GameX.ZeniMax.Formats.Danae;
using GameX.ZeniMax.Formats.IdTech;
using GameX.Gamebase.Formats.Gamebryo;
#pragma warning disable CS9113

using GameX.EA.Formats.Wed;

namespace GameX.Engines.EginX;

public static class EginXRenderer {
    static EginXRenderer() {
        OpenX.Gfx.EginX.EginX.BuildersByType[typeof(Binary_Nif)] = EginXNifObjectBuilder.BuildObject;
        OpenX.Gfx.EginX.EginX.BuildersByType[typeof(Binary_Ftl)] = EginXFtlObjectBuilder.BuildObject;
        OpenX.Gfx.EginX.EginX.BuildersByType[typeof(Binary_Fts)] = EginXFtsObjectBuilder.BuildObject;
        OpenX.Gfx.EginX.EginX.BuildersByType[typeof(Binary_BspX)] = EginXBspObjectBuilder.BuildObject;
        OpenX.Gfx.EginX.EginX.BuildersByType[typeof(Binary_Wed)] = EginXWedObjectBuilder.BuildObject;
    }
    public static Renderer CreateRenderer(object parent, IOpenGfx[] gfx, ISource source, object obj, string type) {
        if (obj is IHaveSource z) source = z.Source;
        return type switch {
            "TestTri" => new TestTriRenderer(gfx, source, obj),
            "Texture" => new SpriteRenderer(gfx, source, obj),
            "Object" => new ObjectRenderer(gfx, source, obj),
            _ => default
        };
    }
}
