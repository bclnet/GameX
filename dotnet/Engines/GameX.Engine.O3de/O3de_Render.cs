using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.O3de;
using GameX.ZeniMax.Formats.Danae;
using GameX.ZeniMax.Formats.IdTech;
using GameX.Gamebase.Formats.Gamebryo;
#pragma warning disable CS9113, CS0169

using GameX.EA.Formats.Wed;

namespace GameX.Engines.O3de;

public static class O3deRenderer {
    static O3deRenderer() {
        O3deX.BuildersByType[typeof(Binary_Nif)] = O3deNifObjectBuilder.BuildObject;
        O3deX.BuildersByType[typeof(Binary_Ftl)] = O3deFtlObjectBuilder.BuildObject;
        O3deX.BuildersByType[typeof(Binary_Fts)] = O3deFtsObjectBuilder.BuildObject;
        O3deX.BuildersByType[typeof(Binary_BspX)] = O3deBspObjectBuilder.BuildObject;
        O3deX.BuildersByType[typeof(Binary_Wed)] = O3deWedObjectBuilder.BuildObject;
    }
    public static Renderer CreateRenderer(object parent, IOpenGfx[] gfx, ISource source, object obj, string type) {
        if (obj is IHaveSource z) source = z.Source;
        return type switch {
            "TestTri" => new TestTriRenderer(gfx, source, obj),
            "Texture" => new TextureRenderer(gfx, source, obj, 0..),
            "Object" => new ObjectRenderer(gfx, source, obj),
            //"Cell" => new CellRenderer(gfx, source, obj),
            //"Engine" => new EngineRenderer(gfx, source, obj),
            _ => default
        };
    }
}

public class ViewInfo {
    static ViewInfo() => EngineX.Activate(O3deEngine.This);

    public string FamilyId = "Bethesda";
    public string ArcUri = "game:/Morrowind.bsa#Morrowind";
    public string Type = "Texture";
    public string Path = "bookart/boethiah_256.dds";
    //public string Path = "meshes/x/ex_common_balcony_01.nif";

    protected Family Family;
    protected Archive Source;
    protected O3deGfxModel Gfx;
    Renderer Renderer;

    //public override void _Ready()
    //{
    //    if (string.IsNullOrEmpty(FamilyId)) return;
    //    Family = FamilyManager.GetFamily(FamilyId);
    //    if (!string.IsNullOrEmpty(ArcUri)) Archives.Add(Family.OpenArchive(new Uri(ArcUri)));
    //    var first = Archives.FirstOrDefault();
    //    Gfx = (IO3deGfx3d)first?.Gfx;
    //    Renderer = O3deRenderer.CreateRenderer(this, Gfx, Param1, ViewKind.ToString());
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
