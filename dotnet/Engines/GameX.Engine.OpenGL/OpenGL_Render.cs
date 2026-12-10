using GameX.ZeniMax.Formats.Danae;
using GameX.Embracer.Formats;
using GameX.ZeniMax.Formats.IdTech;
using GameX.Gamebryo.Formats.Nif;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.OpenGL;

using GameX.EA.Formats.Wed;
using GameX.RenderWare.Formats.RenderWare;

namespace GameX.Engines.OpenGL;

public static class OpenGLRenderer {
    static OpenGLRenderer() {
        OpenGLX.BuildersByType[typeof(Binary_Nif)] = OpenGLNifObjectBuilder.BuildObject;
        OpenGLX.BuildersByType[typeof(Binary_Ftl)] = OpenGLFtlObjectBuilder.BuildObject;
        OpenGLX.BuildersByType[typeof(Binary_Fts)] = OpenGLFtsObjectBuilder.BuildObject;
        OpenGLX.BuildersByType[typeof(Binary_BspX)] = OpenGLBspObjectBuilder.BuildObject;
        OpenGLX.BuildersByType[typeof(Binary_Wed)] = OpenGLWedObjectBuilder.BuildObject;
        OpenGLX.BuildersByType[typeof(Binary_Mod)] = OpenGLModObjectBuilder.BuildObject;
        OpenGLX.BuildersByType[typeof(Binary_Srm)] = OpenGLSrmObjectBuilder.BuildObject;
        OpenGLX.BuildersByType[typeof(Binary_Dff)] = OpenGLDffObjectBuilder.BuildObject;
        OpenGLX.BuildersByType[typeof(Binary_Ipl)] = OpenGLIplObjectBuilder.BuildObject;
    }
    public static Renderer CreateRenderer(object parent, IOpenGfx[] gfx, ISource source, object obj, string type) {
        if (obj is IHaveSource z) source = z.Source;
        return type switch {
            "TestTri" => new TestTriRenderer(gfx, source, obj),
            "Texture" or "VideoTexture" => new TextureRenderer(gfx, source, obj, 0.., false),
            "Object" or "Level" => new ObjectRenderer(gfx, source, obj),
            "Material" => new MaterialRenderer(gfx, source, obj),
            "Particle" => new ParticleRenderer(gfx, source, obj),
            //"World" => new OpenGLWorldRenderer(gfx, source,obj),
            "Engine" => new EngineRenderer(gfx, source, obj),
            _ => default,
        };
    }
}
