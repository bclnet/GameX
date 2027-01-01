// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System.Collections.Generic;
using System.IO;

namespace GameX.EA.UO;

/// <summary>A label whose click answers 0x6C and whose double-click sends 0x06, or 0x05 in war mode.</summary>
public sealed class UseLabel : Label {
    public UseLabel(string text, ushort hue, byte font = 5) : base(text, false, hue, font) {
        AcceptMouseInput = true;
    }

    public uint Serial { get; set; }

    public override void OnMouseClick(int x, int y) {
        if (Serial == 0) return;
        PaperdollGump doll = null;
        for (var p = Parent; p != null; p = p.Parent)
            if (p is PaperdollGump g) { doll = g; break; }
        if (doll != null) {
            var world = doll.World;
            if (world != null && world.TargetManager.IsTargeting) {
                doll.ClickWorn(Serial);
                Mouse.LastLeftButtonClickTime = 0;
                return;
            }
            if (UOLoginNet.HasTarget) UOLoginNet.TargetSerial(Serial);
            else if (world != null && !world.DelayedObjectClickManager.IsEnabled) {
                var off = Mouse.LDragOffset;
                int sx = 0, sy = 0;
                for (Control p = doll; p != null; p = p.Parent) { sx += p.X; sy += p.Y; }
                world.DelayedObjectClickManager.Set(Serial, Mouse.Position.X - off.X - sx, Mouse.Position.Y - off.Y - sy, Time.Ticks + Mouse.MOUSE_DELAY_DOUBLE_CLICK);
            }
            return;
        }
        World aim = null;
        TradingGump trade = null;
        ContainerGump bag = null;
        for (var p = Parent; p != null; p = p.Parent) {
            if (p is TradingGump t) trade = t;
            if (p is ContainerGump c) bag = c;
            if (aim == null && p is Gump g) aim = g.World;
        }
        // ClassicUO ContainerGump.OnMouseUp targets only when ItemHold is off. TradingGump.OnMouseUp does not check hold.
        if (aim != null && aim.TargetManager.IsTargeting && SerialHelper.IsValid(Serial) && (trade != null || !UOLoginNet.Holding)) {
            var state = aim.TargetManager.TargetingState;
            ushort graphic = 0;
            int tx = 0, ty = 0;
            sbyte tz = 0;
            object inspect = null;
            Item item = null;
            if (aim.Items.TryGetValue(Serial, out var raw) && raw is Item stored) item = stored;
            if (aim.Mobiles.TryGetValue(Serial, out var mobRaw) && mobRaw is Mobile seen) inspect = seen;
            else if (item != null) inspect = item;
            if (item != null) {
                graphic = item.Graphic;
                tx = item.X;
                ty = item.Y;
                tz = (sbyte)item.Z;
            }
            else {
                var worn = new List<UOEquipState>();
                foreach (var pair in aim.Mobiles) {
                    if (pair.Value is not Mobile nearby) continue;
                    UOLoginNet.CopyEquip(nearby.Serial, worn);
                    var hit = false;
                    for (var i = 0; i < worn.Count; i++) {
                        if (worn[i].Serial != Serial) continue;
                        graphic = worn[i].Graphic;
                        tx = nearby.X;
                        ty = nearby.Y;
                        tz = (sbyte)nearby.Z;
                        inspect ??= worn[i];
                        hit = true;
                        break;
                    }
                    if (hit) break;
                }
                if (inspect == null) {
                    var rows = new List<UOContainedState>();
                    var hit = false;
                    UOContainedState row = default;
                    if (bag != null) hit = TakeRow(bag.ServerSerial, rows, Serial, out row);
                    if (!hit && trade != null) hit = TakeRow(trade.ID1, rows, Serial, out row) || TakeRow(trade.ID2, rows, Serial, out row);
                    var pack = UOLoginNet.PlayerBackpack;
                    if (!hit && pack != 0) hit = TakeRow(pack, rows, Serial, out row);
                    if (hit) {
                        graphic = row.Graphic;
                        inspect = row;
                        tx = row.X;
                        ty = row.Y;
                        tz = 0;
                    }
                    else return;
                }
            }
            aim.TargetManager.Target(Serial, graphic, tx, ty, tz);
            Mouse.CancelDoubleClick = true;
            Mouse.LastLeftButtonClickTime = 0;
            if (state == CursorTarget.SetTargetClientSide && inspect != null) UIManager.Add(new InspectorGump(aim, inspect));
            return;
        }
        if (UOLoginNet.HasTarget) UOLoginNet.TargetSerial(Serial);
        else {
            var delayed = false;
            Control host = null;
            for (var p = Parent; p != null; p = p.Parent)
                if (p is ContainerGump || p is TradingGump) { host = p; delayed = true; break; }
            if (delayed) {
                World world = null;
                for (var p = Parent; p != null; p = p.Parent)
                    if (p is Gump g) { world = g.World; break; }
                if (world != null && !world.DelayedObjectClickManager.IsEnabled) {
                    var off = Mouse.LDragOffset;
                    int sx = 0, sy = 0;
                    for (var p = host; p != null; p = p.Parent) { sx += p.X; sy += p.Y; }
                    world.DelayedObjectClickManager.Set(Serial, Mouse.Position.X - off.X - sx, Mouse.Position.Y - off.Y - sy, Time.Ticks + Mouse.MOUSE_DELAY_DOUBLE_CLICK);
                }
            }
            else if (!UOSettings.GetBool("HoldShiftForContext", false) || GameController.Shift)
                UOLoginNet.RequestPopup(Serial);
        }
    }

    public override bool OnMouseDoubleClick(int x, int y, int button) {
        if (button != 1) return false;
        if (Serial == 0) return true;
        if (UOLoginNet.HasTarget || UOLoginNet.TargetedJustNow) {
            if (UOLoginNet.HasTarget) UOLoginNet.TargetSerial(Serial);
            return true;
        }
        World world = null;
        ContainerGump bag = null;
        for (var p = Parent; p != null; p = p.Parent) {
            if (bag == null && p is ContainerGump c) bag = c;
            if (world == null && p is Gump g) world = g.World;
        }
        // ClassicUO ItemGump grabs when Ctrl is up, the loot option is on, the item exists, is not a container, IsEmpty, and RootContainer is not the backpack.
        if (bag != null && world != null && TryLoot(world, bag, Serial)) return true;
        if (Serial != UOLoginNet.PlayerSerial && UOLoginNet.IsMobile(Serial) && UOLoginNet.InWarMode) {
            UOLoginNet.RequestMobileStatus(Serial);
            // ClassicUO GameActions.Attack runs after RequestMobileStatus. A declined question still requested status.
            if (world != null && UOSettings.GetBool("EnabledCriminalActionQuery", true)
                && UOLoginNet.HasMobile(Serial)
                && ((NotorietyFlag)UOLoginNet.Notoriety == NotorietyFlag.Innocent || (NotorietyFlag)UOLoginNet.Notoriety == NotorietyFlag.Ally)
                && (NotorietyFlag)UOLoginNet.MobileNotoriety(Serial) == NotorietyFlag.Innocent) {
                UIManager.Add(new QuestionGump(world, "This may flag\nyou criminal!", s => {
                    if (s) UOLoginNet.Attack(Serial);
                }));
            }
            else {
                if (world != null) {
                    world.TargetManager.NewTargetSystemSerial = Serial;
                    world.TargetManager.LastAttack = Serial;
                }
                UOLoginNet.Attack(Serial);
            }
        }
        else UOLoginNet.Use(Serial);
        if (world != null) {
            world.Macros.NoteLastObject(Serial);
            ushort body = 0;
            if (world.Mobiles.TryGetValue(Serial, out var raw) && raw is Mobile mobile) body = mobile.Body;
            else if (Serial == UOLoginNet.PlayerSerial) body = UOLoginNet.PlayerBody;
            if (SerialHelper.IsItem(Serial) || (SerialHelper.IsMobile(Serial) && MacroManager.Human(body))) {
                if (SerialHelper.IsMobile(Serial))
                    world.TargetManager.NewTargetSystemSerial = Serial;
            }
        }
        return true;
    }

    static Binary_TileData.ItemData[] _tiles;
    static bool _tilesMiss;

    /// <summary>ClassicUO ItemGump loot. True when the double-click grabbed instead of using.</summary>
    internal static bool TryLoot(World world, ContainerGump bag, uint serial) {
        if (GameController.Ctrl || !UOSettings.GetBool("DoubleClickToLootInsideContainers", false)) return false;
        if (!UOLoginNet.HasItem(serial)) return false;
        var rows = new List<UOContainedState>();
        if (!TakeRow(bag.ServerSerial, rows, serial, out var row)) return false;
        var graphic = (ushort)(row.Graphic & 0x7FFF);
        if (!TryTile(graphic, out var data) || data.IsContainer) return false;
        // ClassicUO Item.IsEmpty is Items == null. CopyContents is empty when that bag has no rows.
        UOLoginNet.CopyContents(serial, rows);
        if (rows.Count != 0) return false;
        var root = RootContainer(row, world);
        // ClassicUO Items.Get(RootContainer) is null for a mobile root, and the backpack itself is not looted.
        if (root == 0 || !SerialHelper.IsItem(root) || !UOLoginNet.HasItem(root) || root == UOLoginNet.PlayerBackpack) return false;
        var amount = row.Amount != 0 ? row.Amount : UOLoginNet.AmountOf(serial);
        Grab(world, serial, amount);
        return true;
    }

    /// <summary>ClassicUO Item.RootContainer. Each parent Container comes from the ground row, the worn parent, or CopyContents.</summary>
    static uint RootContainer(UOContainedState row, World world) {
        var item = row.Serial;
        var container = row.Container;
        while (SerialHelper.IsItem(container)) {
            if (!TryParent(container, world, out var parentSerial, out var next)) return 0;
            item = parentSerial;
            container = next;
        }
        return SerialHelper.IsMobile(container) ? container : item;
    }

    static bool TryParent(uint serial, World world, out uint self, out uint container) {
        self = serial;
        container = 0;
        if (!UOLoginNet.HasItem(serial)) return false;
        if (UOLoginNet.TryGroundItem(serial, out _)) return true;
        var worn = new List<UOEquipState>();
        if (TryWorn(serial, UOLoginNet.PlayerSerial, worn, out var eq)) {
            container = eq.Parent;
            return true;
        }
        if (world != null) {
            foreach (var pair in world.Mobiles) {
                if (pair.Key == UOLoginNet.PlayerSerial) continue;
                if (!TryWorn(serial, pair.Key, worn, out eq)) continue;
                container = eq.Parent;
                return true;
            }
        }
        if (!FindParentRow(serial, world, out var row)) return false;
        container = row.Container;
        return true;
    }

    static bool TryWorn(uint serial, uint parent, List<UOEquipState> worn, out UOEquipState row) {
        row = default;
        if (parent == 0) return false;
        UOLoginNet.CopyEquip(parent, worn);
        for (var i = 0; i < worn.Count; i++) {
            if (worn[i].Serial != serial) continue;
            row = worn[i];
            return true;
        }
        return false;
    }

    static bool FindParentRow(uint serial, World world, out UOContainedState row) {
        row = default;
        var rows = new List<UOContainedState>();
        var pack = UOLoginNet.PlayerBackpack;
        if (pack != 0 && FindContained(pack, serial, rows, out row)) return true;
        for (var n = UIManager.Gumps.First; n != null; n = n.Next) {
            if (n.Value.IsDisposed || n.Value is not ContainerGump bag) continue;
            if (FindContained(bag.ServerSerial, serial, rows, out row)) return true;
        }
        if (world != null) {
            foreach (var pair in world.Items)
                if (FindContained(pair.Key, serial, rows, out row)) return true;
            foreach (var pair in world.Mobiles) {
                var worn = new List<UOEquipState>();
                UOLoginNet.CopyEquip(pair.Key, worn);
                for (var i = 0; i < worn.Count; i++)
                    if (FindContained(worn[i].Serial, serial, rows, out row)) return true;
            }
        }
        var mine = new List<UOEquipState>();
        UOLoginNet.CopyEquip(UOLoginNet.PlayerSerial, mine);
        for (var i = 0; i < mine.Count; i++)
            if (FindContained(mine[i].Serial, serial, rows, out row)) return true;
        return false;
    }

    static bool FindContained(uint container, uint serial, List<UOContainedState> rows, out UOContainedState row) {
        row = default;
        if (container == 0) return false;
        UOLoginNet.CopyContents(container, rows);
        var n = rows.Count;
        var copy = new UOContainedState[n];
        for (var i = 0; i < n; i++) copy[i] = rows[i];
        for (var i = 0; i < n; i++) {
            if (copy[i].Serial == serial) {
                row = copy[i];
                return true;
            }
            if (FindContained(copy[i].Serial, serial, rows, out row)) return true;
        }
        return false;
    }

    /// <summary>ClassicUO GameActions.GrabItem. Lift takes the amount, so SplitMenuGump stays closed, then the hold drops into the grab bag.</summary>
    static void Grab(World world, uint serial, ushort amount) {
        var backpack = UOLoginNet.PlayerBackpack;
        if (backpack == 0) return;
        uint.TryParse(UOSettings.Get("GrabBagSerial", "0"), out var stored);
        var bag = stored != 0 ? stored : backpack;
        // ClassicUO world.Items.Contains(bag). World.Items is ground, worn, and direct backpack rows, so a nested bag uses HasItem.
        if (!UOLoginNet.HasItem(bag)) {
            world.MessageManager.HandleMessage(null, "Grab Bag not found, setting to Backpack.", "System", 946, MessageType.Regular, 3, 1, true);
            UOSettings.Set("GrabBagSerial", 0u);
            bag = backpack;
        }
        if (!PlayerDead() && !UOLoginNet.Holding && UOLoginNet.HasItem(serial) && !UOLoginNet.IsMulti(serial)) {
            var blocked = false;
            if (UOLoginNet.TryGroundItem(serial, out var groundItem)) {
                var tiles = Tiles();
                var tileGraphic = (ushort)(groundItem.Graphic & 0x7FFF);
                var weight = tiles != null && tileGraphic < tiles.Length ? tiles[tileGraphic].Weight : 0;
                if ((groundItem.Flags & 0x20) == 0 && weight > 90) blocked = true;
                else if (System.Math.Max(System.Math.Abs(groundItem.X - UOLoginNet.RangeX), System.Math.Abs(groundItem.Y - UOLoginNet.RangeY)) > 3) blocked = true;
            }
            if (!blocked) UOLoginNet.Lift(serial, amount);
        }
        if (UOLoginNet.HeldSerial == serial) UOLoginNet.DropHeld(0xFFFF, 0xFFFF, 0, bag);
    }

    static bool PlayerDead() {
        var body = UOLoginNet.PlayerBody;
        if (body == 0x0192 || body == 0x0193 || body == 0x025F || body == 0x0260 || body == 0x02B6 || body == 0x02B7) return true;
        return UOLoginNet.IsDead(UOLoginNet.PlayerSerial);
    }

    static bool TryTile(ushort graphic, out Binary_TileData.ItemData data) {
        var tiles = Tiles();
        if (tiles == null || graphic >= tiles.Length) {
            data = default;
            return false;
        }
        data = tiles[graphic];
        return true;
    }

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
            _tiles = new Binary_TileData(r).ItemDatas;
        }
        catch { _tiles = null; }
        return _tiles;
    }

    static bool TakeRow(uint container, List<UOContainedState> rows, uint serial, out UOContainedState row) {
        row = default;
        if (container == 0) return false;
        UOLoginNet.CopyContents(container, rows);
        for (var i = 0; i < rows.Count; i++) {
            if (rows[i].Serial != serial) continue;
            row = rows[i];
            return true;
        }
        return false;
    }
}
