using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.Ogre;
using GameX.ZeniMax.Formats.Danae;
using GameX.ZeniMax.Formats.IdTech;
using GameX.Gamebase.Formats.Gamebryo;
#pragma warning disable CS9113, CS0169

using GameX.EA.Formats.Wed;

namespace GameX.Engines.Ogre;

public static class OgreRenderer {
    static OgreRenderer() {
        OgreX.BuildersByType[typeof(Binary_Nif)] = OgreNifObjectBuilder.BuildObject;
        OgreX.BuildersByType[typeof(Binary_Ftl)] = OgreFtlObjectBuilder.BuildObject;
        OgreX.BuildersByType[typeof(Binary_Fts)] = OgreFtsObjectBuilder.BuildObject;
        OgreX.BuildersByType[typeof(Binary_BspX)] = OgreBspObjectBuilder.BuildObject;
        OgreX.BuildersByType[typeof(Binary_Wed)] = OgreWedObjectBuilder.BuildObject;
    }
    public static Renderer CreateRenderer(object parent, IOpenGfx[] gfx, ISource source, object obj, string type) {
        if (obj is IHaveSource z) source = z.Source;
        return type switch {
            "TestTri" => new TestTriRenderer(gfx, source, obj),
            "Texture" => new TextureRenderer(gfx, source, obj, 0..),
            "Object" => new ObjectRenderer(gfx, source, obj),
            //"Cell" => new CellRenderer(gfx, source, obj),
            //"Engine" => new EngineRenderer(gfx, source, obj),
            _ => default,
        };
    }
}

public class ViewInfo {
    static ViewInfo() => EngineX.Activate(OgreEngine.This);

    public string FamilyId = "Bethesda";
    public string ArcUri = "game:/Morrowind.bsa#Morrowind";
    public string Type = "Texture";
    public string Path = "bookart/boethiah_256.dds";
    //public string Path = "meshes/x/ex_common_balcony_01.nif";

    protected Family Family;
    protected Archive Source;
    protected OgreGfxModel Gfx;
    Renderer Renderer;

    //public override void _Ready()
    //{
    //    if (string.IsNullOrEmpty(FamilyId)) return;
    //    Family = FamilyManager.GetFamily(FamilyId);
    //    if (!string.IsNullOrEmpty(ArcUri)) Archives.Add(Family.OpenArchive(new Uri(ArcUri)));
    //    var first = Archives.FirstOrDefault();
    //    Gfx = (IOgreGfx3d)first?.Gfx;
    //    Renderer = OgreRenderer.CreateRenderer(this, Gfx, Param1, ViewKind.ToString());
    //    Renderer?.Start();
    //}

    //public override void _Process(double delta) => Renderer?.Update((float)delta);

    //public override void _Notification(int what)
    //{
    //    base._Notification(what);
    //    switch ((long)what)
    //    {
    //        case NotificationPredelete:
    //            //Renderer?.Dispose();
    //            foreach (var archive in Archives) archive.Dispose();
    //            Archives.Clear();
    //            break;
    //    }
    //}
}
