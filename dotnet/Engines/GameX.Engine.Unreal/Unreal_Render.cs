using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.Unreal;
using GameX.ZeniMax.Formats.Danae;
using GameX.ZeniMax.Formats.IdTech;
using GameX.Gamebase.Formats.Gamebryo;
using System.Collections.Generic;
#pragma warning disable CS9113, CS0169

using GameX.EA.Formats.Wed;

namespace GameX.Engines.Unreal;

public static class UnrealRenderer {
    static UnrealRenderer() {
        UnrealEngine.BuildersByType[typeof(Binary_Nif)] = UnrealNifObjectBuilder.BuildObject;
        UnrealEngine.BuildersByType[typeof(Binary_Ftl)] = UnrealFtlObjectBuilder.BuildObject;
        UnrealEngine.BuildersByType[typeof(Binary_Fts)] = UnrealFtsObjectBuilder.BuildObject;
        UnrealEngine.BuildersByType[typeof(Binary_BspX)] = UnrealBspObjectBuilder.BuildObject;
        UnrealEngine.BuildersByType[typeof(Binary_Wed)] = UnrealWedObjectBuilder.BuildObject;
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
    static ViewInfo() => EngineX.Activate(UnrealEngine.This);

    public enum Kind { Texture, TextureCursor, Object, Cell, Engine }

    public string FamilyId = "Bethesda";
    public string ArcUri = "game:/Morrowind.bsa#Morrowind";

    public Kind ViewKind = Kind.Texture;
    public string Param1 = "bookart/boethiah_256.dds";
    //public string Param1 = "meshes/x/ex_common_balcony_01.nif";

    protected Family Family;
    protected List<Archive> Archives = [];
    protected UnrealGfxModel Gfx;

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
