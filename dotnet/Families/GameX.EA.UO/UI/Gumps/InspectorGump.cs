// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO InspectorGump. Rows are the fields this client stores: world actors, worn items,
/// the player backpack, status, the 0x88 title, the property text, and the stored pick fields
/// for land, static, and multi. Distance is Chebyshev from RangeX/RangeY. Land, static, and multi
/// Graphics are the season graphic. Race prints for every mobile: the player uses PlayerRace, and another mobile uses CheckGraphicChange on the body. Land IsFlat, normals, MinZ,
/// AvgZ, and YOffsets are computed from ApplyStretch. PriorityZ follows Chunk.AddGameObject for land, statics, mobiles, corpses, and non-multi items. AllowedToDraw follows ClassicUO: land season graphic greater than 2, static and house multi CanBeDrawn, mobile true, corpse true, and a non-multi item CanBeDrawn. ClassicUO AlphaHue,
/// Multi.State, a house multi PriorityZ, and a multi item AllowedToDraw and PriorityZ stay out. House multi IsMovable comes from StaticFilters.IsMultiMovable on the foundation graphic. Map static hue comes from MapPatches, the same skip as the static copy.
/// Dump writes dump_gameobject.txt under AppContext.BaseDirectory. SDL clipboard is not used. No profile file.
/// </summary>
public sealed class InspectorGump : Gump {
    const int WidthPx = 500;
    const int MinHeight = 400;

    readonly object _obj;
    readonly List<UOMobileState> _mobiles = [];
    readonly List<UOItemState> _items = [];
    readonly List<UOEquipState> _equip = [];
    readonly List<UOContainedState> _contents = [];

    public InspectorGump(World world, object obj) : base(world, 0, 0) {
        _obj = obj;
        X = 200;
        Y = 100;
        CanMove = true;
        AcceptMouseInput = true;
        CanCloseWithRightClick = true;
        WantUpdateSize = false;
        Width = WidthPx;
        Height = MinHeight;
        Build();
    }

    public override bool Draw(int x, int y) {
        if (IsDisposed || !IsVisible) return false;
        GumpArtDraw.Pic(0x0A40, x + 4, y + 4, Width - 8, Height - 8, true);
        GumpArtDraw.Pic(0x0A8C, x, y, Width, 4, true);
        GumpArtDraw.Pic(0x0A8C, x, y + Height - 4, Width, 4, true);
        GumpArtDraw.Pic(0x0A8D, x, y, 4, Height, true);
        GumpArtDraw.Pic(0x0A8D, x + Width - 4, y, 4, Height, true);
        return base.Draw(x, y);
    }

    void Build() {
        var rows = new List<(string Key, string Value)>();
        Read(_obj, rows);
        rows.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.Ordinal));
        Add(new Label("Object Information", true, 1153, 3) { X = 20, Y = 10 });
        Add(new DumpHit(this) { X = WidthPx - 115, Y = 5 });
        var y = 35;
        for (var i = 0; i < rows.Count; i++) {
            var row = new Row(rows[i].Key, rows[i].Value) { X = 25, Y = y };
            Add(row);
            y += row.Height;
        }
        Height = y + 16;
        if (Height < MinHeight) Height = MinHeight;
    }

    void Dump() {
        var rows = new List<(string Key, string Value)>();
        Read(_obj, rows);
        rows.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.Ordinal));
        Trace.WriteLine("###################################################");
        Trace.WriteLine("OBJECT TYPE: " + (_obj == null ? "null" : _obj.GetType().ToString()));
        for (var i = 0; i < rows.Count; i++)
            Trace.WriteLine(rows[i].Key + " = " + rows[i].Value);
        Trace.WriteLine("###################################################");
        try {
            var version = "";
            var current = UltimaOnline.Current;
            if (current != null) {
                version = current.VersionText;
                if (string.IsNullOrEmpty(version)) version = current.Version.ToString();
            }
            using var writer = new StreamWriter(Path.Combine(AppContext.BaseDirectory, "dump_gameobject.txt"), false);
            writer.WriteLine("###################################################");
            writer.WriteLine("CUO version: " + version);
            writer.WriteLine("OBJECT TYPE: " + (_obj == null ? "null" : _obj.GetType().ToString()));
            for (var i = 0; i < rows.Count; i++)
                writer.WriteLine(rows[i].Key + " = " + rows[i].Value);
            writer.WriteLine("###################################################");
            writer.WriteLine();
        }
        catch { }
    }

    void Read(object obj, List<(string Key, string Value)> rows) {
        if (obj == null) {
            Put(rows, "Object", "null");
            return;
        }
        var seen = new Seen();
        switch (obj) {
            case Mobile mobile:
                seen.Mobile = true;
                seen.HasSerial = true;
                seen.Serial = mobile.Serial;
                seen.HasGraphic = true;
                seen.Graphic = mobile.Body;
                seen.HasPos = true;
                seen.X = mobile.X;
                seen.Y = mobile.Y;
                seen.Z = mobile.Z;
                seen.HasDirection = true;
                seen.Direction = mobile.Direction;
                seen.HasHue = true;
                seen.Hue = mobile.Hue;
                seen.HasFlags = true;
                seen.Flags = mobile.Flags;
                seen.HasNoto = true;
                seen.Noto = mobile.Notoriety;
                break;
            case Item item:
                seen.HasSerial = true;
                seen.Serial = item.Serial;
                seen.HasGraphic = true;
                seen.Graphic = item.Graphic;
                seen.HasPos = true;
                seen.X = item.X;
                seen.Y = item.Y;
                seen.Z = item.Z;
                seen.HasHue = true;
                seen.Hue = item.Hue;
                seen.HasAmount = true;
                seen.Amount = item.Amount;
                seen.HasContainer = true;
                seen.Container = item.Container;
                seen.HasLayer = true;
                seen.Layer = item.Layer;
                break;
            case UOMobileState mob:
                seen.Mobile = true;
                seen.HasSerial = true;
                seen.Serial = mob.Serial;
                seen.HasGraphic = true;
                seen.Graphic = mob.Body;
                seen.HasPos = true;
                seen.X = mob.X;
                seen.Y = mob.Y;
                seen.Z = mob.Z;
                seen.HasDirection = true;
                seen.Direction = mob.Direction;
                seen.HasFlags = true;
                seen.Flags = mob.Flags;
                seen.HasNoto = true;
                seen.Noto = mob.Notoriety;
                seen.HasHue = true;
                seen.Hue = mob.Hue;
                break;
            case UOItemState it:
                seen.HasSerial = true;
                seen.Serial = it.Serial;
                seen.HasGraphic = true;
                seen.Graphic = it.Graphic;
                seen.HasPos = true;
                seen.X = it.X;
                seen.Y = it.Y;
                seen.Z = it.Z;
                seen.HasHue = true;
                seen.Hue = it.Hue;
                seen.HasAmount = true;
                seen.Amount = it.Count;
                seen.HasDirection = true;
                seen.Direction = it.Direction;
                seen.HasFlags = true;
                seen.Flags = it.Flags;
                break;
            case UOContainedState contained:
                seen.HasSerial = true;
                seen.Serial = contained.Serial;
                seen.HasGraphic = true;
                seen.Graphic = contained.Graphic;
                seen.HasHue = true;
                seen.Hue = contained.Hue;
                seen.HasAmount = true;
                seen.Amount = contained.Amount;
                seen.HasContainer = true;
                seen.Container = contained.Container;
                seen.HasPrice = true;
                seen.Price = contained.Price;
                seen.HasGrid = true;
                seen.GridX = contained.X;
                seen.GridY = contained.Y;
                break;
            case UOEquipState equip:
                seen.HasSerial = true;
                seen.Serial = equip.Serial;
                seen.HasGraphic = true;
                seen.Graphic = equip.Graphic;
                seen.HasHue = true;
                seen.Hue = equip.Hue;
                seen.HasLayer = true;
                seen.Layer = equip.Layer;
                seen.HasContainer = true;
                seen.Container = equip.Parent;
                break;
            case UseLabel label:
                seen.HasSerial = true;
                seen.Serial = label.Serial;
                break;
            case uint serial:
                seen.HasSerial = true;
                seen.Serial = serial;
                break;
            case WorldGump.WorldPickHit hit:
                if (hit.Kind == 0 || hit.Kind == 1) {
                    ReadPick(hit, rows);
                    return;
                }
                if ((hit.Kind == 2 || hit.Kind == 3) && hit.Serial != 0) {
                    seen.HasSerial = true;
                    seen.Serial = hit.Serial;
                    seen.HasGraphic = true;
                    seen.Graphic = hit.Graphic;
                    seen.HasPos = true;
                    seen.X = hit.X;
                    seen.Y = hit.Y;
                    seen.Z = hit.Z;
                    if (hit.Kind == 3) seen.Mobile = true;
                    break;
                }
                Put(rows, "Type", obj.GetType().Name);
                Put(rows, "Value", obj.ToString());
                return;
            default:
                Put(rows, "Type", obj.GetType().Name);
                Put(rows, "Value", obj.ToString());
                return;
        }
        if (seen.HasSerial) {
            LocalSerial = seen.Serial;
            Fill(seen);
        }
        Emit(obj, seen, rows);
    }

    void ReadPick(WorldGump.WorldPickHit hit, List<(string Key, string Value)> rows) {
        if (hit.Kind == 0) {
            var mapGraphic = hit.Graphic;
            var landZ = (sbyte)hit.Z;
            var assets = UltimaOnline.Current?.Assets;
            if (MapPatches.TryLand(hit.X, hit.Y, out var tile, out var tz) || (assets != null && assets.TryLandTile(hit.X, hit.Y, out tile, out tz))) {
                mapGraphic = tile;
                landZ = tz;
            }
            var seasonGraphic = SeasonManager.GetLandSeasonGraphic(SeasonManager.Season, mapGraphic);
            Put(rows, "Type", "Land");
            Put(rows, "Graphics", $"0x{seasonGraphic:X4}");
            Put(rows, "Hue", "0x0000");
            Put(rows, "Position", $"X={hit.X}, Y={hit.Y}, Z={hit.Z}");
            PutPickDistance(hit, rows);
            // ClassicUO Land.UpdateGraphicBySeason: AllowedToDraw = Graphic > 2.
            Put(rows, "AllowedToDraw", (seasonGraphic > 2).ToString());
            PutLandStretch(hit.X, hit.Y, landZ, mapGraphic, seasonGraphic, rows);
            return;
        }
        var pieces = new List<(ushort graphic, sbyte z)>();
        HouseManager.CopyDrawnPieces(hit.X, hit.Y, pieces);
        var hues = new List<ushort>();
        HouseManager.CopyPieceHues(hit.X, hit.Y, hues);
        var serials = new List<uint>();
        HouseManager.CopyDrawnPieceSerials(hit.X, hit.Y, serials);
        for (var i = 0; i < pieces.Count; i++) {
            if (pieces[i].z != hit.Z) continue;
            // The stamp graphic is the season graphic. Match the stored piece by the raw graphic or that season graphic.
            if (pieces[i].graphic != hit.Graphic && SeasonManager.GetSeasonGraphic(SeasonManager.Season, pieces[i].graphic) != hit.Graphic) continue;
            var pieceGraphic = pieces[i].graphic;
            var pieceSeason = SeasonManager.GetSeasonGraphic(SeasonManager.Season, pieceGraphic);
            Put(rows, "Type", "Multi");
            Put(rows, "Graphics", $"0x{pieceSeason:X4}");
            Put(rows, "Position", $"X={hit.X}, Y={hit.Y}, Z={hit.Z}");
            if (i < hues.Count) Put(rows, "Hue", $"0x{hues[i]:X4}");
            PutPickDistance(hit, rows);
            // ClassicUO Multi.Create: AllowedToDraw = CanBeDrawn on the season graphic.
            Put(rows, "AllowedToDraw", WorldGump.CanBeDrawn(pieceSeason).ToString());
            // ClassicUO Multi.IsMovable comes from the foundation tiledata IsMultiMovable. Multi.State stays out.
            ushort foundationGraphic = 0;
            if (i < serials.Count) HouseManager.TryPlacedGraphic(serials[i], out foundationGraphic);
            Put(rows, "IsMovable", StaticFilters.IsMultiMovable(foundationGraphic).ToString());
            return;
        }
        Put(rows, "Type", "Static");
        Put(rows, "Position", $"X={hit.X}, Y={hit.Y}, Z={hit.Z}");
        // ClassicUO Static.UpdateGraphicBySeason sets IsVegetation from the season graphic. A TreeToStumps stamp is 0x0E59; the map static keeps its hue.
        var staticGraphic = hit.Graphic;
        var mapStatics = new List<(ushort graphic, sbyte z)>();
        var staticHues = new List<ushort>();
        if (!MapPatches.CopyPathStatics(hit.X, hit.Y, mapStatics)) {
            UltimaOnline.Current?.Assets?.CopyStatics(hit.X, hit.Y, mapStatics);
            MapPatches.CopyStaticHues(hit.X, hit.Y, staticHues);
        }
        else MapPatches.CopyPathStaticHues(hit.X, hit.Y, staticHues);
        var hueIndex = -1;
        if (hit.Graphic == 0x0E59 && UOSettings.GetBool("TreeToStumps", false)) {
            for (var i = 0; i < mapStatics.Count; i++) {
                if (mapStatics[i].z != hit.Z) continue;
                var season = SeasonManager.GetSeasonGraphic(SeasonManager.Season, mapStatics[i].graphic);
                if (!StaticFilters.IsTree(season, out _)) continue;
                staticGraphic = mapStatics[i].graphic;
                hueIndex = i;
                break;
            }
        }
        if (hueIndex < 0) {
            for (var i = 0; i < mapStatics.Count; i++) {
                if (mapStatics[i].z != hit.Z) continue;
                // The stamp graphic is the season graphic. Match the map row by the raw graphic or that season graphic.
                if (mapStatics[i].graphic != hit.Graphic && SeasonManager.GetSeasonGraphic(SeasonManager.Season, mapStatics[i].graphic) != hit.Graphic) continue;
                staticGraphic = mapStatics[i].graphic;
                hueIndex = i;
                break;
            }
        }
        var staticSeason = SeasonManager.GetSeasonGraphic(SeasonManager.Season, staticGraphic);
        Put(rows, "Graphics", $"0x{staticSeason:X4}");
        Put(rows, "Hue", hueIndex >= 0 && hueIndex < staticHues.Count ? $"0x{staticHues[hueIndex]:X4}" : "0x0000");
        Put(rows, "IsVegetation", StaticFilters.IsVegetation(staticSeason).ToString());
        PutPickDistance(hit, rows);
        // ClassicUO Chunk.AddGameObject default static PriorityZ uses the season graphic.
        Put(rows, "PriorityZ", WorldGump.StaticPriorityZ(staticSeason, (sbyte)hit.Z).ToString());
        // ClassicUO Static.UpdateGraphicBySeason: AllowedToDraw = CanBeDrawn on the season graphic.
        Put(rows, "AllowedToDraw", WorldGump.CanBeDrawn(staticSeason).ToString());
    }

    static void PutPickDistance(WorldGump.WorldPickHit hit, List<(string Key, string Value)> rows) {
        if (UOLoginNet.PlayerSerial == 0) return;
        var dx = hit.X - UOLoginNet.RangeX;
        var dy = hit.Y - UOLoginNet.RangeY;
        if (dx < 0) dx = -dx;
        if (dy < 0) dy = -dy;
        Put(rows, "Distance", (dx > dy ? dx : dy).ToString());
    }

    void Fill(Seen seen) {
        if (seen.Serial == 0) return;
        UOLoginNet.CopyActors(_mobiles, _items);
        for (var i = 0; i < _mobiles.Count; i++) {
            var mob = _mobiles[i];
            if (mob.Serial != seen.Serial) continue;
            seen.Mobile = true;
            if (!seen.HasGraphic) { seen.HasGraphic = true; seen.Graphic = mob.Body; }
            if (!seen.HasPos) { seen.HasPos = true; seen.X = mob.X; seen.Y = mob.Y; seen.Z = mob.Z; }
            if (!seen.HasDirection) { seen.HasDirection = true; seen.Direction = mob.Direction; }
            if (!seen.HasFlags) { seen.HasFlags = true; seen.Flags = mob.Flags; }
            if (!seen.HasNoto) { seen.HasNoto = true; seen.Noto = mob.Notoriety; }
            if (!seen.HasHue) { seen.HasHue = true; seen.Hue = mob.Hue; }
            break;
        }
        // A GameX Item already carries the graphic. Ground Direction and Flags still come from the stored row.
        if (!seen.Mobile && (!seen.HasGraphic || !seen.HasDirection || !seen.HasFlags)) {
            for (var i = 0; i < _items.Count; i++) {
                var it = _items[i];
                if (it.Serial != seen.Serial) continue;
                if (!seen.HasGraphic) { seen.HasGraphic = true; seen.Graphic = it.Graphic; }
                if (!seen.HasPos) { seen.HasPos = true; seen.X = it.X; seen.Y = it.Y; seen.Z = it.Z; }
                if (!seen.HasHue) { seen.HasHue = true; seen.Hue = it.Hue; }
                if (!seen.HasAmount) { seen.HasAmount = true; seen.Amount = it.Count; }
                if (!seen.HasDirection) { seen.HasDirection = true; seen.Direction = it.Direction; }
                if (!seen.HasFlags) { seen.HasFlags = true; seen.Flags = it.Flags; }
                break;
            }
        }
        if (World != null && !seen.Mobile && World.Mobiles.TryGetValue(seen.Serial, out var rawMob) && rawMob is Mobile mobile) {
            seen.Mobile = true;
            if (!seen.HasGraphic) { seen.HasGraphic = true; seen.Graphic = mobile.Body; }
            if (!seen.HasPos) { seen.HasPos = true; seen.X = mobile.X; seen.Y = mobile.Y; seen.Z = mobile.Z; }
            if (!seen.HasDirection) { seen.HasDirection = true; seen.Direction = mobile.Direction; }
            if (!seen.HasHue) { seen.HasHue = true; seen.Hue = mobile.Hue; }
            if (!seen.HasFlags) { seen.HasFlags = true; seen.Flags = mobile.Flags; }
            if (!seen.HasNoto) { seen.HasNoto = true; seen.Noto = mobile.Notoriety; }
        }
        if (World != null && !seen.Mobile && World.Items.TryGetValue(seen.Serial, out var rawItem) && rawItem is Item item) {
            if (!seen.HasGraphic) { seen.HasGraphic = true; seen.Graphic = item.Graphic; }
            if (!seen.HasPos) { seen.HasPos = true; seen.X = item.X; seen.Y = item.Y; seen.Z = item.Z; }
            if (!seen.HasHue) { seen.HasHue = true; seen.Hue = item.Hue; }
            if (!seen.HasAmount) { seen.HasAmount = true; seen.Amount = item.Amount; }
            if (!seen.HasContainer) { seen.HasContainer = true; seen.Container = item.Container; }
            if (!seen.HasLayer) { seen.HasLayer = true; seen.Layer = item.Layer; }
        }
        if (!seen.HasGraphic) {
            for (var i = 0; i < _mobiles.Count; i++) {
                UOLoginNet.CopyEquip(_mobiles[i].Serial, _equip);
                for (var e = 0; e < _equip.Count; e++) {
                    var worn = _equip[e];
                    if (worn.Serial != seen.Serial) continue;
                    seen.HasGraphic = true;
                    seen.Graphic = worn.Graphic;
                    if (!seen.HasHue) { seen.HasHue = true; seen.Hue = worn.Hue; }
                    seen.HasLayer = true;
                    seen.Layer = worn.Layer;
                    seen.HasContainer = true;
                    seen.Container = worn.Parent;
                    break;
                }
                if (seen.HasGraphic) break;
            }
        }
        var pack = UOLoginNet.PlayerBackpack;
        if (!seen.HasGraphic && pack != 0) {
            UOLoginNet.CopyContents(pack, _contents);
            for (var i = 0; i < _contents.Count; i++) {
                var row = _contents[i];
                if (row.Serial != seen.Serial) continue;
                seen.HasGraphic = true;
                seen.Graphic = row.Graphic;
                if (!seen.HasHue) { seen.HasHue = true; seen.Hue = row.Hue; }
                if (!seen.HasAmount) { seen.HasAmount = true; seen.Amount = row.Amount; }
                seen.HasContainer = true;
                seen.Container = row.Container;
                seen.HasPrice = true;
                seen.Price = row.Price;
                seen.HasGrid = true;
                seen.GridX = row.X;
                seen.GridY = row.Y;
                break;
            }
        }
    }

    void Emit(object obj, Seen seen, List<(string Key, string Value)> rows) {
        Put(rows, "Type", obj.GetType().Name);
        if (seen.HasGraphic) Put(rows, "Graphics", $"0x{seen.Graphic:X4}");
        if (seen.HasHue) Put(rows, "Hue", $"0x{seen.Hue:X4}");
        if (seen.HasPos) Put(rows, "Position", $"X={seen.X}, Y={seen.Y}, Z={seen.Z}");
        if (seen.HasGrid) Put(rows, "Grid", $"X={seen.GridX}, Y={seen.GridY}");
        if (seen.HasDirection) Put(rows, "Direction", Dir(seen.Direction));
        if (!seen.HasSerial) return;
        Put(rows, "Serial", $"0x{seen.Serial:X8}");
        var named = UOLoginNet.NameOf(seen.Serial);
        if (UOLoginNet.TryStatus(seen.Serial, out var st)) {
            if (!string.IsNullOrEmpty(st.Name)) named = st.Name;
            Put(rows, "HP", $"{st.Hits}/{st.HitsMax}");
            if (st.HasStats) {
                Put(rows, "Mana", $"{st.Mana}/{st.ManaMax}");
                Put(rows, "Stamina", $"{st.Stam}/{st.StamMax}");
            }
        }
        // ClassicUO prints HP for every item and mobile. A missing status row is 0/0.
        else Put(rows, "HP", "0/0");
        if (UOLoginNet.TryProperties(seen.Serial, out var propName, out var data)) {
            if (!string.IsNullOrEmpty(propName) && string.IsNullOrEmpty(named)) named = propName;
            if (!string.IsNullOrEmpty(data))
                Put(rows, "Properties", data.Replace("\r\n", " ").Replace("\r\n", " | "));
        }
        if (!string.IsNullOrEmpty(named)) Put(rows, "Name", named);
        if (seen.Mobile) {
            Put(rows, "Title", UOLoginNet.TitleOf(seen.Serial));
            if (!seen.HasFlags) { seen.HasFlags = true; seen.Flags = UOLoginNet.MobileFlags(seen.Serial); }
            if (!seen.HasNoto) { seen.HasNoto = true; seen.Noto = UOLoginNet.MobileNotoriety(seen.Serial); }
            // ClassicUO Mobile.IsDead. Ghost graphics, or the 0xBF dead flag.
            var dead = UOLoginNet.IsDead(seen.Serial);
            if (!dead && seen.HasGraphic) {
                var body = seen.Graphic;
                dead = body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x2B6 || body == 0x02B7;
            }
            Put(rows, "IsDead", dead.ToString());
            UOLoginNet.CopyEquip(seen.Serial, _equip);
            var driving = false;
            var mounted = false;
            for (var i = 0; i < _equip.Count; i++) {
                var worn = _equip[i];
                if (worn.Serial == 0 || worn.Layer != 0x19) continue;
                driving = worn.Graphic == 0x3E96;
                // ClassicUO Mobile.IsMounted: not the boat, and Item.GetGraphicForAnimation is not 0xFFFF.
                mounted = !driving && MountAnim(worn.Graphic) != 0xFFFF;
                break;
            }
            Put(rows, "IsDrivingABoat", driving.ToString());
            Put(rows, "IsMounted", mounted.ToString());
            if (seen.Serial == UOLoginNet.PlayerSerial) {
                Put(rows, "SpeedMode", UOLoginNet.SpeedMode.ToString());
                Put(rows, "Race", RaceName(UOLoginNet.PlayerRace));
            }
            else Put(rows, "Race", RaceName(RaceOf(seen.Graphic)));
            var renamable = false;
            if (UOLoginNet.TryStatus(seen.Serial, out var status)) renamable = status.Renamable;
            Put(rows, "IsRenamable", renamable.ToString());
        }
        if (seen.HasFlags) Put(rows, "Flags", $"0x{seen.Flags:X2}");
        if (seen.HasNoto) Put(rows, "Notoriety", seen.Noto.ToString());
        if (UOLoginNet.TryHealthBar(seen.Serial, out var poisoned, out var yellow)) {
            Put(rows, "Poisoned", poisoned.ToString());
            Put(rows, "YellowHits", yellow.ToString());
        }
        if (!seen.HasAmount) {
            var amount = UOLoginNet.AmountOf(seen.Serial);
            if (amount != 0) { seen.HasAmount = true; seen.Amount = amount; }
        }
        if (seen.HasAmount) Put(rows, "Amount", seen.Amount.ToString());
        // ClassicUO Inspector item dump. IsCoin is the three gold graphics. IsMulti is the kind-2 set. MultiGraphic stays out.
        if (!seen.Mobile && seen.HasGraphic) {
            var coin = seen.Graphic == 0x0EEA || seen.Graphic == 0x0EED || seen.Graphic == 0x0EF0;
            Put(rows, "IsCoins", coin.ToString());
            Put(rows, "IsMulti", UOLoginNet.IsMulti(seen.Serial).ToString());
        }
        if (seen.HasContainer) Put(rows, "Container", $"0x{seen.Container:X8}");
        if (seen.HasLayer) Put(rows, "Layer", $"0x{seen.Layer:X2}");
        if (seen.HasPrice) Put(rows, "Price", seen.Price.ToString());
        if (seen.HasPos && UOLoginNet.PlayerSerial != 0) {
            var dx = seen.X - UOLoginNet.RangeX;
            var dy = seen.Y - UOLoginNet.RangeY;
            if (dx < 0) dx = -dx;
            if (dy < 0) dy = -dy;
            Put(rows, "Distance", (dx > dy ? dx : dy).ToString());
        }
        // ClassicUO Chunk.AddGameObject: a mobile or corpse is Z plus 1. A non-multi item uses the default static formula. A multi item uses MultiGraphic, which stays out.
        if (seen.HasPos && seen.Mobile) Put(rows, "PriorityZ", WorldGump.LiftPriorityZ((sbyte)seen.Z).ToString());
        else if (seen.HasPos && seen.HasGraphic && seen.Graphic == 0x2006) Put(rows, "PriorityZ", WorldGump.LiftPriorityZ((sbyte)seen.Z).ToString());
        else if (seen.HasPos && seen.HasGraphic && !seen.Mobile && !UOLoginNet.IsMulti(seen.Serial)) Put(rows, "PriorityZ", WorldGump.StaticPriorityZ(seen.Graphic, (sbyte)seen.Z).ToString());
        // ClassicUO View.AllowedToDraw defaults true. Mobile never clears it. Item.CheckGraphicChange sets a corpse true and a non-multi item from CanBeDrawn. A multi item uses MultiGraphic, which stays out.
        if (seen.Mobile) Put(rows, "AllowedToDraw", true.ToString());
        else if (seen.HasGraphic) {
            if (seen.Graphic == 0x2006) Put(rows, "AllowedToDraw", true.ToString());
            else if (!UOLoginNet.IsMulti(seen.Serial)) Put(rows, "AllowedToDraw", WorldGump.CanBeDrawn(seen.Graphic).ToString());
        }
    }

    // ClassicUO Item.GetGraphicForAnimation for layer Mount. Ethereal ids return before the table. AnimID wins after it.
    static ushort MountAnim(ushort graphic) {
        if (graphic == 0x3E9B || graphic == 0x3E9D) return 0x00C0;
        if (graphic == 0x3E9C) return 0x00BF;
        var body = graphic;
        if (TryMount(graphic, out var anim)) body = anim;
        var id = AnimId(graphic);
        if (id != 0) body = id;
        return body;
    }

    static ushort AnimId(ushort graphic) {
        var items = Tiles();
        if (items == null || graphic >= items.Length) return 0;
        return (ushort)items[graphic].AnimID;
    }

    static bool TryMount(ushort graphic, out ushort anim) {
        anim = 0;
        switch (graphic) {
            case 0x3E90: anim = 0x0114; return true;
            case 0x3E91: anim = 0x0115; return true;
            case 0x3E92: anim = 0x011C; return true;
            case 0x3E94: anim = 0x00F3; return true;
            case 0x3E95: anim = 0x00A9; return true;
            case 0x3E97: anim = 0x00C3; return true;
            case 0x3E98: anim = 0x00C2; return true;
            case 0x3E9A: anim = 0x00C1; return true;
            case 0x3E9B: anim = 0x00C0; return true;
            case 0x3E9C: anim = 0x00BF; return true;
            case 0x3E9D: anim = 0x00C0; return true;
            case 0x3E9E: anim = 0x00BE; return true;
            case 0x3EA0: anim = 0x00E2; return true;
            case 0x3EA1: anim = 0x00E4; return true;
            case 0x3EA2: anim = 0x00CC; return true;
            case 0x3EA3: anim = 0x00D2; return true;
            case 0x3EA4: anim = 0x00DA; return true;
            case 0x3EA5: anim = 0x00DB; return true;
            case 0x3EA6: anim = 0x00DC; return true;
            case 0x3EA7: anim = 0x0074; return true;
            case 0x3EA8: anim = 0x0075; return true;
            case 0x3EA9: anim = 0x0072; return true;
            case 0x3EAA: anim = 0x0073; return true;
            case 0x3EAB: anim = 0x00AA; return true;
            case 0x3EAC: anim = 0x00AB; return true;
            case 0x3EAD: anim = 0x0084; return true;
            case 0x3EAF: anim = 0x0078; return true;
            case 0x3EB0: anim = 0x0079; return true;
            case 0x3EB1: anim = 0x0077; return true;
            case 0x3EB2: anim = 0x0076; return true;
            case 0x3EB3: anim = 0x0090; return true;
            case 0x3EB4: anim = 0x007A; return true;
            case 0x3EB5: anim = 0x00B1; return true;
            case 0x3EB6: anim = 0x00B2; return true;
            case 0x3EB7: anim = 0x00B3; return true;
            case 0x3EB8: anim = 0x00BC; return true;
            case 0x3EBA: anim = 0x00BB; return true;
            case 0x3EBB: anim = 0x0319; return true;
            case 0x3EBC: anim = 0x0317; return true;
            case 0x3EBD: anim = 0x031A; return true;
            case 0x3EBE: anim = 0x031F; return true;
            case 0x3EC3: anim = 0x02D4; return true;
            case 0x3EC5: anim = 0x00D5; return true;
            case 0x3EC6: anim = 0x01B0; return true;
            case 0x3EC7: anim = 0x04E6; return true;
            case 0x3EC8: anim = 0x04E7; return true;
            case 0x3EC9: anim = 0x042D; return true;
            case 0x3ECA: anim = 0x0579; return true;
            case 0x3ECB: anim = 0x057F; return true;
            case 0x3ECC: anim = 0x0582; return true;
            case 0x3ECD: anim = 0x0580; return true;
            case 0x3ECE: anim = 0x059A; return true;
            case 0x3ECF: anim = 0x05A0; return true;
            case 0x3ED0: anim = 0x05A1; return true;
            case 0x3ED1: anim = 0x05E6; return true;
            case 0x3ED2: anim = 0x05F6; return true;
            case 0x3ED3: anim = 0x05F7; return true;
            case 0x3ED4: anim = 0x060A; return true;
            case 0x3ED5: anim = 0x060B; return true;
            case 0x3ED6: anim = 0x060C; return true;
            case 0x3ED7: anim = 0x060D; return true;
            case 0x3ED8: anim = 0x060F; return true;
            case 0x3ED9: anim = 0x0610; return true;
            case 0x3EDA: anim = 0x0590; return true;
            case 0x3EDB: anim = 0x0611; return true;
            case 0x3EDC: anim = 0x0666; return true;
            case 0x3EDD: anim = 0x0581; return true;
            case 0x3EDE: anim = 0x0673; return true;
            case 0x3EDF: anim = 0x0674; return true;
            case 0x3EE0: anim = 0x0675; return true;
            case 0x3EE1: anim = 0x0678; return true;
            case 0x3EE2: anim = 0x0679; return true;
            case 0x3EE4: anim = 0x06C1; return true;
            case 0x3F3A: anim = 0x00D5; return true;
            default: return false;
        }
    }

    static Binary_TileData.ItemData[] _tiles;
    static Binary_TileData.LandData[] _lands;
    static bool _tilesMiss;
    static byte[] _texidx;
    static int[] _texTerr;
    static bool _texMiss;

    static Binary_TileData.ItemData[] Tiles() {
        if (_tiles != null || _tilesMiss) return _tiles;
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return null;
        _tilesMiss = true;
        try {
            var path = Path.Combine(root, "tiledata.mul");
            if (!File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var r = new BinaryReader(fs);
            var data = new Binary_TileData(r);
            _tiles = data.ItemDatas;
            _lands = data.LandDatas;
        }
        catch { _tiles = null; _lands = null; }
        return _tiles;
    }

    static Binary_TileData.LandData LandRow(ushort graphic) {
        Tiles();
        if (_lands != null && graphic < _lands.Length) return _lands[graphic];
        return default;
    }

    static string RaceName(byte race) {
        if (race == 1) return "HUMAN";
        if (race == 2) return "ELF";
        if (race == 3) return "GARGOYLE";
        return race.ToString();
    }

    /// <summary>ClassicUO Mobile.CheckGraphicChange. A body outside the racial graphics leaves Race at 0.</summary>
    static byte RaceOf(ushort body) {
        if (body == 0x0190 || body == 0x0191 || body == 0x0192 || body == 0x0193) return 1;
        if (body == 0x025D || body == 0x025E) return 2;
        if (body == 0x029A || body == 0x029B) return 3;
        return 0;
    }

    static void PutLandStretch(int x, int y, sbyte z, ushort mapGraphic, ushort seasonGraphic, List<(string Key, string Value)> rows) {
        var created = LandRow(mapGraphic);
        var createdStretched = created.TextureID == 0 && created.IsWet;
        var season = LandRow(seasonGraphic);
        ApplyStretch(x, y, z, createdStretched, season.TextureID,
            out var isStretched, out var minZ, out var averageZ,
            out var yTop, out var yRight, out var yLeft, out var yBottom,
            out var nTopX, out var nTopY, out var nTopZ,
            out var nRightX, out var nRightY, out var nRightZ,
            out var nLeftX, out var nLeftY, out var nLeftZ,
            out var nBottomX, out var nBottomY, out var nBottomZ);
        Put(rows, "IsFlat", (!isStretched).ToString());
        Put(rows, "NormalLeft", $"{nLeftX}, {nLeftY}, {nLeftZ}");
        Put(rows, "NormalRight", $"{nRightX}, {nRightY}, {nRightZ}");
        Put(rows, "NormalTop", $"{nTopX}, {nTopY}, {nTopZ}");
        Put(rows, "NormalBottom", $"{nBottomX}, {nBottomY}, {nBottomZ}");
        Put(rows, "MinZ", minZ.ToString());
        Put(rows, "AvgZ", averageZ.ToString());
        Put(rows, "YOffsets", $"Top={yTop}, Right={yRight}, Left={yLeft}, Bottom={yBottom}");
        // ClassicUO Chunk.AddGameObject land PriorityZ uses AverageZ when the tile is stretched.
        Put(rows, "PriorityZ", WorldGump.LandPriorityZ(z, averageZ, isStretched).ToString());
    }

    static void ApplyStretch(int x, int y, sbyte z, bool createdStretched, short texId,
        out bool isStretched, out sbyte minZ, out sbyte averageZ,
        out int yTop, out int yRight, out int yLeft, out int yBottom,
        out float nTopX, out float nTopY, out float nTopZ,
        out float nRightX, out float nRightY, out float nRightZ,
        out float nLeftX, out float nLeftY, out float nLeftZ,
        out float nBottomX, out float nBottomY, out float nBottomZ) {
        yTop = yRight = yLeft = yBottom = 0;
        nTopX = nTopY = nTopZ = 0;
        nRightX = nRightY = nRightZ = 0;
        nLeftX = nLeftY = nLeftZ = 0;
        nBottomX = nBottomY = nBottomZ = 0;
        if (createdStretched || TexmapLength(texId) <= 0) {
            isStretched = false;
            averageZ = z;
            minZ = z;
            return;
        }
        sbyte zTop = z;
        sbyte zRight = GetTileZ(x + 1, y);
        sbyte zLeft = GetTileZ(x, y + 1);
        sbyte zBottom = GetTileZ(x + 1, y + 1);
        yTop = zTop * 4;
        yRight = zRight * 4;
        yLeft = zLeft * 4;
        yBottom = zBottom * 4;
        if (Math.Abs(zTop - zBottom) <= Math.Abs(zLeft - zRight)) averageZ = (sbyte)((zTop + zBottom) >> 1);
        else averageZ = (sbyte)((zLeft + zRight) >> 1);
        minZ = (sbyte)Math.Min(zTop, Math.Min(zRight, Math.Min(zLeft, zBottom)));
        sbyte t10 = GetTileZ(x, y - 1);
        sbyte t20 = GetTileZ(x + 1, y - 1);
        sbyte t01 = GetTileZ(x - 1, y);
        sbyte t21 = zRight;
        sbyte t31 = GetTileZ(x + 2, y);
        sbyte t02 = GetTileZ(x - 1, y + 1);
        sbyte t12 = zLeft;
        sbyte t22 = zBottom;
        sbyte t32 = GetTileZ(x + 2, y + 1);
        sbyte t13 = GetTileZ(x, y + 2);
        sbyte t23 = GetTileZ(x + 1, y + 2);
        isStretched = false;
        isStretched |= CalculateNormal(z, t10, t21, t12, t01, out nTopX, out nTopY, out nTopZ);
        isStretched |= CalculateNormal(t21, t20, t31, t22, z, out nRightX, out nRightY, out nRightZ);
        isStretched |= CalculateNormal(t22, t21, t32, t23, t12, out nBottomX, out nBottomY, out nBottomZ);
        isStretched |= CalculateNormal(t12, z, t22, t13, t02, out nLeftX, out nLeftY, out nLeftZ);
    }

    static bool CalculateNormal(sbyte tile, sbyte top, sbyte right, sbyte bottom, sbyte left, out float nx, out float ny, out float nz) {
        if (tile == top && tile == right && tile == bottom && tile == left) {
            nx = 0;
            ny = 0;
            nz = 1f;
            return false;
        }
        float ux, uy, uz, vx, vy, vz, rx, ry, rz, cx, cy, cz;
        ux = -22; uy = -22; uz = (left - tile) * 4;
        vx = -22; vy = 22; vz = (bottom - tile) * 4;
        rx = vy * uz - vz * uy;
        ry = vz * ux - vx * uz;
        rz = vx * uy - vy * ux;
        ux = -22; uy = 22; uz = (bottom - tile) * 4;
        vx = 22; vy = 22; vz = (right - tile) * 4;
        cx = vy * uz - vz * uy;
        cy = vz * ux - vx * uz;
        cz = vx * uy - vy * ux;
        rx += cx; ry += cy; rz += cz;
        ux = 22; uy = 22; uz = (right - tile) * 4;
        vx = 22; vy = -22; vz = (top - tile) * 4;
        cx = vy * uz - vz * uy;
        cy = vz * ux - vx * uz;
        cz = vx * uy - vy * ux;
        rx += cx; ry += cy; rz += cz;
        ux = 22; uy = -22; uz = (top - tile) * 4;
        vx = -22; vy = -22; vz = (left - tile) * 4;
        cx = vy * uz - vz * uy;
        cy = vz * ux - vx * uz;
        cz = vx * uy - vy * ux;
        rx += cx; ry += cy; rz += cz;
        var len = (float)Math.Sqrt(rx * rx + ry * ry + rz * rz);
        if (len > 0) { nx = rx / len; ny = ry / len; nz = rz / len; }
        else { nx = rx; ny = ry; nz = rz; }
        return true;
    }

    static sbyte GetTileZ(int x, int y) {
        if (x < 0 || y < 0) return -125;
        if (MapPatches.TryLand(x, y, out _, out var z)) return z;
        var assets = UltimaOnline.Current?.Assets;
        if (assets != null && assets.TryLandTile(x, y, out _, out z)) return z;
        return -125;
    }

    static int TexmapLength(int texId) {
        EnsureTex();
        if (_texidx == null || texId < 0) return 0;
        if (_texTerr != null && texId < _texTerr.Length && _texTerr[texId] >= 0) texId = _texTerr[texId];
        var at = texId * 12;
        if (at < 0 || at + 8 > _texidx.Length) return 0;
        var offset = (uint)(_texidx[at] | (_texidx[at + 1] << 8) | (_texidx[at + 2] << 16) | (_texidx[at + 3] << 24));
        var length = _texidx[at + 4] | (_texidx[at + 5] << 8) | (_texidx[at + 6] << 16) | (_texidx[at + 7] << 24);
        if (length <= 0 || offset == 0xFFFFFFFF) return 0;
        return length;
    }

    static void EnsureTex() {
        if (_texidx != null || _texMiss) return;
        _texMiss = true;
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return;
        try {
            var path = Path.Combine(root, "texidx.mul");
            if (!File.Exists(path)) return;
            _texidx = File.ReadAllBytes(path);
            _texTerr = new int[0x4000];
            for (var i = 0; i < _texTerr.Length; i++) _texTerr[i] = -1;
            var def = Path.Combine(root, "TexTerr.def");
            if (!File.Exists(def)) return;
            foreach (var raw in File.ReadAllLines(def)) {
                var line = raw.Trim();
                if (line.Length <= 0 || line[0] == '#' || !char.IsNumber(line[0])) continue;
                var comment = line.IndexOf('#');
                if (comment >= 0) line = line.Substring(0, comment);
                var brace = line.IndexOf('{');
                var end = line.IndexOf('}');
                if (brace < 0 || end <= brace) continue;
                var head = line.Substring(0, brace).Trim();
                if (!int.TryParse(head, out var index) || index < 0 || index >= _texTerr.Length) continue;
                var group = line.Substring(brace + 1, end - brace - 1).Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                for (var g = 0; g < group.Length; g++) {
                    if (!int.TryParse(group[g], out var check) || check < 0 || check >= _texTerr.Length) continue;
                    _texTerr[index] = check;
                }
            }
        }
        catch { _texidx = null; _texTerr = null; }
    }

    static void Put(List<(string Key, string Value)> rows, string key, string value) {
        for (var i = 0; i < rows.Count; i++)
            if (rows[i].Key == key) {
                rows[i] = (key, value ?? "");
                return;
            }
        rows.Add((key, value ?? ""));
    }

    static string Dir(byte direction) {
        var name = ((Direction)(direction & 7)).ToString();
        if ((direction & 0x80) != 0) return name + " Running";
        return name;
    }

    sealed class Seen {
        public uint Serial, Container, Price;
        public ushort Graphic, Hue, Amount;
        public int X, Y, Z, GridX, GridY;
        public byte Direction, Flags, Noto, Layer;
        public bool HasSerial, HasGraphic, HasPos, HasDirection, HasHue, HasAmount, HasContainer, HasLayer, HasPrice, HasFlags, HasNoto, HasGrid, Mobile;
    }

    sealed class DumpHit : Label {
        readonly InspectorGump _owner;

        public DumpHit(InspectorGump owner) : base("Dump", true, 0xFFFF, 1) {
            _owner = owner;
            AcceptMouseInput = true;
        }

        public override void OnMouseClick(int x, int y) => _owner.Dump();
    }

    sealed class Row : Control {
        public Row(string key, string value) {
            AcceptMouseInput = false;
            var caption = new Label((key ?? "") + ":", true, 33, 1);
            Add(caption);
            var h = AddValue(value, 200, 230);
            if (caption.Height > h) h = caption.Height;
            Width = 435;
            Height = h + 4;
        }

        public override bool Draw(int x, int y) {
            if (!base.Draw(x, y)) return false;
            GumpArtDraw.Pic(0x0A8C, x, y + Height - 2, Width, 1, true);
            return true;
        }

        int AddValue(string text, int x, int maxW) {
            var src = text ?? "";
            if (src.Length == 0) {
                Add(new Label("", true, 1153, 1) { X = x, Y = 0 });
                return 16;
            }
            var y = 0;
            var i = 0;
            while (i < src.Length) {
                var n = src.Length - i;
                while (n > 1 && WidthOf(src.Substring(i, n)) > maxW) {
                    var sp = src.LastIndexOf(' ', i + n - 1, n);
                    if (sp > i) n = sp - i;
                    else n--;
                }
                if (n <= 0) n = 1;
                var piece = src.Substring(i, n).Trim();
                if (piece.Length > 0)
                    Add(new Label(piece, true, 1153, 1) { X = x, Y = y });
                y += 16;
                i += n;
                while (i < src.Length && src[i] == ' ') i++;
            }
            return y;
        }

        static int WidthOf(string text) =>
            GumpArt.Sink?.MeasureText(text, 1) ?? (string.IsNullOrEmpty(text) ? 0 : text.Length * 6);
    }
}
