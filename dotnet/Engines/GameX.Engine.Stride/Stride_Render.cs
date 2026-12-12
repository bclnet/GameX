using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.Stride;
using GameX.ZeniMax.Formats.Danae;
using GameX.ZeniMax.Formats.IdTech;
using GameX.Gamebase.Formats.Gamebryo;
#pragma warning disable CS9113

using GameX.EA.Formats.Wed;

namespace GameX.Engines.Stride;

public static class StrideRenderer {
    static StrideRenderer() {
        StrideX.BuildersByType[typeof(Binary_Nif)] = StrideNifObjectBuilder.BuildObject;
        StrideX.BuildersByType[typeof(Binary_Ftl)] = StrideFtlObjectBuilder.BuildObject;
        StrideX.BuildersByType[typeof(Binary_Fts)] = StrideFtsObjectBuilder.BuildObject;
        StrideX.BuildersByType[typeof(Binary_BspX)] = StrideBspObjectBuilder.BuildObject;
        StrideX.BuildersByType[typeof(Binary_Wed)] = StrideWedObjectBuilder.BuildObject;
    }
    public static Renderer CreateRenderer(object parent, IOpenGfx[] gfx, ISource source, object obj, string type) {
        if (obj is IHaveSource z) source = z.Source;
        return type switch {
            "TestTri" => new TestTriRenderer(gfx, source, obj),
            //"Material" => new MaterialRenderer(gfx, source, obj),
            //"Particle" => new ParticleRenderer(gfx, source, obj),
            "Texture" or "VideoTexture" => new TextureRenderer(gfx, source, obj, 0..),
            "Object" => new ObjectRenderer(gfx, source, obj),
            //"Cell" => new CellRenderer(gfx, source, obj),
            //"World" => throw new NotImplementedException(),
            //"Engine" => new EngineRenderer(gfx, source, obj),
            _ => default,
        };
    }
}
