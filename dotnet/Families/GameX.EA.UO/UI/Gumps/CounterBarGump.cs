// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO CounterBarGump. The slot list lives on this gump. No profile and no settings file.
/// ResizableGump draws the 0x0A8C and 0x0A8D border and the hittable 0x0837 grip.
/// Cell size is CounterBarCellSize, clamped from 30 through 80. An empty bar is six cells wide and shows the drop help.
/// Count walks layers 1 through 0x18 (ClassicUO OneHanded through Legs). A non-empty container,
/// and the backpack, are CopyContents trees. AmountOf supplies each row. A worn non-container counts as 1.
/// A click while Holding, whose container row is still public and whose graphic is not 0, records that graphic unless the bar is read-only, and DropHeld puts it back.
/// Double-click calls Use on the matching serial. A click with nothing held does nothing.
/// CounterItem is the cell. A move of four pixels or more lifts it onto DraggableGump.
/// A drop on a cell inserts, a drop on the bar appends, and a drop outside disposes that cell.
/// There is no context-menu host and no profile file. Compare, hue, and read-only stay on that menu.
/// Highlight on change is the profile default: an opaque hue for five seconds. Right-click closes.
/// Amount text follows CompareTo, and abbreviated counts and the red low-amount frame read the saved counter keys.
/// BGRA1555 has no partial alpha, so the 0.7 black fill is an opaque dark pixel.
/// </summary>
public sealed partial class CounterBarGump : ResizableGump {
    const int MIN_SIZE = 30;
    const int MAX_SIZE = 80;
    int Cell;
    const int Pad = 2;
    const int Columns = 6;
    const ushort HelpHue = 0x32;
    const int FillKey = 0x57200011;
    const int GrayKey = 0x57200012;
    const int YellowKey = 0x57200013;
    const int RedKey = 0x57200014;
    const int ArtBase = 0x57300000;

    // r = g = b = 4, opaque. Stand-in for AlphaBlendControl(0.7).
    static readonly byte[] Dark = { 0x84, 0x90 };
    static readonly byte[] GrayPx = { 0x10, 0xC2 };
    static readonly byte[] YellowPx = { 0xE0, 0xFF };
    static readonly byte[] RedPx = { 0x00, 0xFC };

    static readonly List<UOEquipState> Equip = new List<UOEquipState>();
    static readonly List<UOContainedState> Rows = new List<UOContainedState>();
    static readonly List<uint> Stack = new List<uint>();
    static readonly HashSet<uint> Seen = new HashSet<uint>();
    static readonly List<SeenItem> Bag = new List<SeenItem>();
    static readonly Dictionary<long, int> Totals = new Dictionary<long, int>();
    static readonly Dictionary<long, int> ArtSlots = new Dictionary<long, int>();
    static readonly Dictionary<long, byte[]> Hued = new Dictionary<long, byte[]>();
    static int BuiltRev = -2;

    readonly List<Slot> _slots = new List<Slot>();
    readonly Label _help1;
    readonly Label _help2;
    CounterMenu _barMenu;

    public CounterBarGump(World world) : base(world, 50, 50, 0, 0, 0, 0) {
        CanMove = true;
        CanCloseWithRightClick = false;
        AcceptMouseInput = true;
        AcceptKeyboardInput = false;
        WantUpdateSize = false;
        X = 200;
        Y = 200;
        ResizeCompleted += CounterBarGump_ResizeCompleted;
        _help1 = new Label("Drop an item here to", true, HelpHue, 1) { X = Pad * 4, Y = Pad * 4 };
        _help2 = new Label("start your first counter", true, HelpHue, 1) { X = Pad * 4, Y = Pad * 4 + 16 };
        Add(_help1);
        Add(_help2);
        SetCellSize(UOSettings.GetInt("CounterBarCellSize", 40));
        ResizeWindow(new Point(Width, Height));
        SnapToGrid();
        OnResize();
        IsEnabled = IsVisible = UOSettings.GetBool("CounterBarEnabled", false);
    }

    void CounterBarGump_ResizeCompleted(object sender, ResizeCompletedEventArgs e) => SnapToGrid();

    void SnapToGrid() {
        if (Cell < 1) return;
        var desiredWidth = Width;
        var desiredHeight = Height;
        if (_help1 != null && _help1.IsVisible)
            desiredWidth = Math.Max(desiredWidth, Columns * Cell + Pad + Pad);
        var tooWide = (desiredWidth - BoderSize * 2) % Cell;
        var tooHigh = (desiredHeight - BoderSize * 2) % Cell;
        if (tooWide > 0 || tooHigh > 0) {
            var size = ResizeWindow(new Point(desiredWidth - tooWide, desiredHeight - tooHigh));
            Width = size.X;
            Height = size.Y;
        }
    }

    /// <summary>ClassicUO SetCellSize. Clamps 30 through 80, sets MinW and MinH, then snaps and lays out the cells.</summary>
    public void SetCellSize(int size) {
        if (size == Cell) return;
        if (size < MIN_SIZE) size = MIN_SIZE;
        else if (size > MAX_SIZE) size = MAX_SIZE;
        Cell = size;
        MinH = size + BoderSize * 2;
        MinW = size + BoderSize * 2;
        SnapToGrid();
        SetupLayout();
    }

    /// <summary>One gump. A second call disposes it and does not add another. World may be null.</summary>
    public static void Toggle(World world) {
        var open = UIManager.GetGump<CounterBarGump>();
        if (open != null) {
            open.Dispose();
            return;
        }
        UIManager.Add(new CounterBarGump(world));
    }

    public override void Update() {
        Layout();
        base.Update();
        for (var i = 0; i < Children.Count; i++) {
            if (Children[i] is not CounterItem item || item.IsDisposed) continue;
            var text = item.Graphic == 0 ? "" : CalculateDisplayAmountText(Total(item.Graphic, item.Hue), item.CompareTo);
            SetAmountLabel(item, text);
        }
    }

    public override bool Draw(int x, int y) {
        if (IsDisposed || !IsVisible) return false;
        var sink = GumpArt.Sink;
        var innerW = Width - BoderSize * 2;
        var innerH = Height - BoderSize * 2;
        if (sink != null && innerW > 0 && innerH > 0)
            sink.DrawRaw(FillKey, x + BoderSize, y + BoderSize, innerW, innerH, Dark, 1, 1);
        if (sink != null) {
            for (var i = 0; i < _slots.Count; i++) {
                var s = _slots[i];
                if (s.IsDisposed || !s.IsVisible) continue;
                var sx = x + s.X;
                var sy = y + s.Y;
                var hot = UIManager.MouseOverControl == s;
                var low = !hot && LowAmount(s.Graphic, s.Graphic == 0 ? 0 : Total(s.Graphic, s.Hue), s.CompareTo);
                Frame(sink, hot ? YellowKey : low ? RedKey : GrayKey, hot ? YellowPx : low ? RedPx : GrayPx, sx, sy, s.Width, s.Height);
                if (s.Graphic != 0 && ArtOf(s.Graphic, s.Hue ?? 0, out var key, out var px, out var w, out var h))
                    Blit(sink, key, px, w, h, sx, sy, s.Width, s.Height);
            }
        }
        var drew = base.Draw(x, y);
        if (sink != null) {
            for (var i = 0; i < Children.Count; i++) {
                if (Children[i] is not CounterItem item || item.IsDisposed || !item.IsVisible) continue;
                var hot = UIManager.MouseOverControl == item;
                if (hot || !LowAmount(item.Graphic, item.Graphic == 0 ? 0 : Total(item.Graphic, item.Hue), item.CompareTo)) continue;
                Frame(sink, RedKey, RedPx, x + item.X, y + item.Y, item.Width, item.Height);
            }
        }
        return drew;
    }

    public override void OnMouseClick(int x, int y) {
        if (!UOLoginNet.Holding || !TryHeld(out var graphic, out var hue, out var px, out var py, out var container) || graphic == 0) return;
        if (!ReadOnly) AddSlot(graphic, hue);
        UOLoginNet.DropHeld(px, py, 0, container);
    }

    public override bool OnMouseDoubleClick(int x, int y, int button) {
        if (button == 1) {
            ToggleReadOnly();
            return true;
        }
        return false;
    }

    public override void OnMouseUp(int x, int y, int button) {
        // ClassicUO right-up with no modifier shows the bar menu. A cell already opened its own menu.
        if (button != 3 || GameController.Alt || GameController.Shift || GameController.Ctrl) return;
        if (UIManager.MouseOverControl is CounterItem) return;
        if (_barMenu != null && !_barMenu.IsDisposed) _barMenu.Dispose();
        _barMenu = new CounterMenu(World);
        ConfigureContextMenu(_barMenu);
        _barMenu.Open(UIManager.MouseX, UIManager.MouseY);
    }

    /// <summary>ClassicUO UseSlot. The index is 1-based. A hit calls the same Use a click calls.</summary>
    public void UseSlot(string slotString) {
        if (!string.IsNullOrEmpty(slotString) && ushort.TryParse(slotString, out var slot)) {
            // slot index is 1-based since we have to assume the average user is non-technical
            CounterItem item = null;
            var left = slot > 0 ? slot - 1 : 0;
            for (var i = 0; i < Children.Count; i++) {
                if (Children[i] is not CounterItem cell || cell.IsDisposed) continue;
                if (left == 0) {
                    item = cell;
                    break;
                }
                left--;
            }
            if (item != null) item.Use();
            else Say(string.Format("Counter Bar: Slot number '{0}' could not be found", slotString));
        }
        else Say(string.Format("Counter Bar: Slot '{0}' is not a valid number", slotString));

        void Say(string message) => World?.MessageManager.HandleMessage(null, message, "System", 946, MessageType.Regular, 3, 1, true);
    }

    void AddSlot(ushort graphic, ushort hue) {
        Add(new CounterItem(this, graphic, hue, 0));
        Layout();
    }

    public override void OnResize() {
        base.OnResize();
        if (_help1 != null) SetupLayout();
    }

    void Layout() {
        if (_help1 == null || Cell < 1) return;
        var count = _slots.Count;
        for (var i = 0; i < Children.Count; i++)
            if (Children[i] is CounterItem item && !item.IsDisposed) count++;
        var inner = Width - BoderSize * 2;
        var x = 0;
        var y = 0;
        void Place(Control s) {
            s.X = BoderSize + x + Pad;
            s.Y = BoderSize + y + Pad;
            s.Width = Cell - Pad * 2;
            s.Height = Cell - Pad * 2;
            x += Cell;
            if (x + Cell > inner) {
                x = 0;
                y += Cell;
            }
        }
        for (var i = 0; i < _slots.Count; i++) Place(_slots[i]);
        for (var i = 0; i < Children.Count; i++)
            if (Children[i] is CounterItem item && !item.IsDisposed) Place(item);
        var empty = count == 0;
        var helpShown = _help1.IsVisible;
        _help1.IsVisible = empty;
        _help2.IsVisible = empty;
        if (empty && !helpShown) SnapToGrid();
    }

    static string CalculateDisplayAmountText(int amount, int compareTo) {
        var displayAmount = amount - compareTo;
        var prefix = CalculateAmountPrefix(displayAmount, compareTo);
        if (string.IsNullOrEmpty(prefix) && displayAmount == 1) return "";
        var displayText = prefix + displayAmount.ToString();
        if (UOSettings.GetBool("CounterBarDisplayAbbreviatedAmount", false)
            && Math.Abs(displayAmount) >= UOSettings.GetInt("CounterBarAbbreviatedAmount", 1000))
            displayText = prefix + IntToAbbreviatedString(displayAmount);
        return displayText;
    }

    static string CalculateAmountPrefix(int displayAmount, int compareTo) {
        if (compareTo == 0) return "";
        if (displayAmount == 0) return "\u00B1";
        if (displayAmount > 0) return "+";
        return "";
    }

    /// <summary>ClassicUO StringHelper.IntToAbbreviatedString. GameX has no equivalent.</summary>
    static string IntToAbbreviatedString(int num) {
        if (num > 999999 || num < -999999) return string.Format("{0}M+", num / 1000000);
        if (num > 999 || num < -999) return string.Format("{0}K+", num / 1000);
        return num.ToString();
    }

    static bool LowAmount(ushort graphic, int amount, int compareTo) =>
        graphic != 0
        && UOSettings.GetBool("CounterBarHighlightOnAmount", false)
        && amount - compareTo < UOSettings.GetInt("CounterBarHighlightAmount", 5);

    static void SetAmountLabel(Control root, string text) {
        for (var i = 0; i < root.Children.Count; i++) {
            var c = root.Children[i];
            if (c is Label label) {
                if (label.Text != text) label.Text = text;
                return;
            }
            SetAmountLabel(c, text);
        }
    }

    static void Frame(IGumpArt sink, int key, byte[] px, int x, int y, int w, int h) {
        if (w < 1 || h < 1) return;
        sink.DrawRaw(key, x, y, w, 1, px, 1, 1);
        if (h > 1) sink.DrawRaw(key, x, y + h - 1, w, 1, px, 1, 1);
        sink.DrawRaw(key, x, y, 1, h, px, 1, 1);
        if (w > 1) sink.DrawRaw(key, x + w - 1, y, 1, h, px, 1, 1);
    }

    static void Blit(IGumpArt sink, int key, byte[] px, int w, int h, int x, int y, int cw, int ch) {
        var dw = w;
        var dh = h;
        if (dw > cw && dw > 0) {
            dh = dh * cw / dw;
            dw = cw;
        }
        if (dh > ch && dh > 0) {
            dw = dw * ch / dh;
            dh = ch;
        }
        if (dw < 1) dw = 1;
        if (dh < 1) dh = 1;
        sink.DrawRaw(key, x + (cw - dw) / 2, y + (ch - dh) / 2, dw, dh, px, w, h);
    }

    static int Total(ushort graphic, ushort? hue) {
        Ensure();
        var key = ((long)graphic << 17) | (hue == null ? 0x10000L : hue.Value);
        if (Totals.TryGetValue(key, out var n)) return n;
        n = 0;
        for (var i = 0; i < Bag.Count; i++) {
            var it = Bag[i];
            if (it.Graphic != graphic) continue;
            if (hue != null && it.Hue != hue.Value) continue;
            n += it.Amount;
        }
        Totals[key] = n;
        return n;
    }

    static uint FindSerial(ushort graphic, ushort hue) {
        Ensure();
        uint found = 0;
        var best = int.MaxValue;
        var any = hue == 0xFFFF;
        for (var i = 0; i < Bag.Count; i++) {
            var it = Bag[i];
            if (it.Serial == 0 || it.Graphic != graphic) continue;
            if (any) {
                if (it.Hue < best) {
                    best = it.Hue;
                    found = it.Serial;
                }
            }
            else if (it.Hue == hue) found = it.Serial;
        }
        return found;
    }

    static bool TryHeld(out ushort graphic, out ushort hue, out int x, out int y, out uint container) {
        graphic = 0;
        hue = 0;
        x = 0;
        y = 0;
        container = 0;
        var serial = UOLoginNet.HeldSerial;
        if (serial == 0) return false;
        if (UOLoginNet.TryContained(serial, out var row)) {
            graphic = row.Graphic;
            hue = row.Hue;
            x = row.X;
            y = row.Y;
            container = row.Container;
            return true;
        }
        UOLoginNet.CopyEquip(UOLoginNet.PlayerSerial, Equip);
        for (var i = 0; i < Equip.Count; i++) {
            var e = Equip[i];
            if (e.Serial != serial) continue;
            graphic = e.Graphic;
            hue = e.Hue;
            return true;
        }
        if (!UOLoginNet.TryGroundItem(serial, out var item)) return false;
        graphic = item.Graphic;
        hue = item.Hue;
        x = item.X;
        y = item.Y;
        return true;
    }

    /// <summary>Layers 1..0x18. Backpack is 0x15. Shop and mount layers are above Legs and stay out.</summary>
    static void Ensure() {
        var rev = UOLoginNet.WorldRevision;
        if (rev == BuiltRev) return;
        BuiltRev = rev;
        Bag.Clear();
        Totals.Clear();
        var pack = UOLoginNet.PlayerBackpack;
        var sawPack = pack == 0;
        UOLoginNet.CopyEquip(UOLoginNet.PlayerSerial, Equip);
        var equip = Equip.ToArray();
        for (var i = 0; i < equip.Length; i++) {
            var e = equip[i];
            if (e.Layer < 1 || e.Layer > 0x18) continue;
            // ClassicUO GetTotalAmountOfItem walks Player.Items. PickUp removes the held item from that list.
            if (e.Serial == UOLoginNet.HeldSerial) continue;
            if (e.Serial == pack) sawPack = true;
            UOLoginNet.CopyContents(e.Serial, Rows);
            if (Rows.Count == 0 && e.Layer != 0x15) {
                Bag.Add(new SeenItem {
                    Serial = e.Serial,
                    Graphic = e.Graphic,
                    Hue = e.Hue,
                    Amount = 1,
                });
                continue;
            }
            Collect(e.Serial);
        }
        // A held backpack is off Player.Items, so its contents leave the count with it.
        if (!sawPack && pack != UOLoginNet.HeldSerial) Collect(pack);
    }

    static void Collect(uint root) {
        Seen.Clear();
        Stack.Clear();
        if (root == 0 || !Seen.Add(root)) return;
        Stack.Add(root);
        while (Stack.Count > 0) {
            var c = Stack[Stack.Count - 1];
            Stack.RemoveAt(Stack.Count - 1);
            UOLoginNet.CopyContents(c, Rows);
            var batch = Rows.ToArray();
            for (var i = 0; i < batch.Length; i++) {
                var it = batch[i];
                if (it.Serial == UOLoginNet.HeldSerial) continue;
                Bag.Add(new SeenItem {
                    Serial = it.Serial,
                    Graphic = it.Graphic,
                    Hue = it.Hue,
                    Amount = UOLoginNet.AmountOf(it.Serial),
                    X = it.X,
                    Y = it.Y,
                    Container = it.Container,
                });
                if (it.Serial != 0 && Seen.Add(it.Serial)) Stack.Add(it.Serial);
            }
        }
    }

    static bool ArtOf(ushort graphic, ushort hue, out int key, out byte[] pixels, out int w, out int h) {
        key = 0;
        pixels = null;
        w = h = 0;
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null || graphic == 0) return false;
        var file = graphic + 0x4000;
        if (file > 0xFFFF || !assets.TryArtPixels(file, out var src, out w, out h)) return false;
        if (src == null || w <= 0 || h <= 0 || src.Length < w * h * 2) return false;
        var index = hue & 0x3FFF;
        var onlyGray = (hue & 0x8000) != 0;
        var rampIndex = index;
        if (rampIndex != 0) rampIndex--;
        if (rampIndex != 0 && assets.TryHueRamp(rampIndex, out var ramp)) {
            var id = (long)graphic | ((long)index << 16) | (onlyGray ? 1L << 32 : 0);
            if (!Hued.TryGetValue(id, out pixels)) Hued[id] = pixels = Tint(src, w, h, ramp, onlyGray);
            key = ArtKey(id);
            return pixels != null;
        }
        pixels = src;
        key = ArtKey(graphic);
        return true;
    }

    static int ArtKey(long id) {
        if (!ArtSlots.TryGetValue(id, out var n)) {
            n = ArtSlots.Count;
            ArtSlots[id] = n;
        }
        return ArtBase + n;
    }

    /// <summary>Same remap as container art. 0x8000 recolors a gray pixel only.</summary>
    static byte[] Tint(byte[] src, int width, int height, ushort[] ramp, bool onlyGray) {
        var count = width * height;
        var dest = new byte[count * 2];
        for (var i = 0; i < count; i++) {
            var c = (ushort)(src[i * 2] | (src[i * 2 + 1] << 8));
            if (c != 0) {
                var r = (c >> 10) & 31;
                var g = (c >> 5) & 31;
                var b = c & 31;
                if (!onlyGray || (r == g && g == b)) {
                    c = ramp[r > g ? (r > b ? r : b) : (g > b ? g : b)];
                    if (c != 0) c |= 0x8000;
                }
            }
            dest[i * 2] = (byte)c;
            dest[i * 2 + 1] = (byte)(c >> 8);
        }
        return dest;
    }

    struct SeenItem {
        public uint Serial;
        public ushort Graphic;
        public ushort Hue;
        public int Amount;
        public int X;
        public int Y;
        public uint Container;
    }

    sealed class Slot : Control {
        readonly Label _count;

        public Slot(ushort graphic, ushort hue) {
            Graphic = graphic;
            Hue = hue;
            AcceptMouseInput = true;
            CanMove = false;
            WantUpdateSize = false;
            _count = new Label("", true, 0x35, 1) { X = 2, AcceptMouseInput = false };
            Add(_count);
        }

        public ushort Graphic { get; private set; }
        public ushort? Hue { get; private set; }
        public int CompareTo { get; private set; }

        public override void Update() {
            var text = "";
            if (Graphic != 0) text = CalculateDisplayAmountText(Total(Graphic, Hue), CompareTo);
            if (_count.Text != text) _count.Text = text;
            _count.X = 2;
            _count.Y = Height > 15 ? Height - 15 : 0;
            base.Update();
        }

        public override void OnMouseClick(int x, int y) {
            if (!UOLoginNet.Holding || !TryHeld(out var graphic, out var hue, out var px, out var py, out var container)) return;
            if (graphic != 0) {
                Graphic = graphic;
                Hue = hue;
            }
            UOLoginNet.DropHeld(px, py, 0, container);
        }

        public override bool OnMouseDoubleClick(int x, int y, int button) {
            if (button == 1 && !UOSettings.GetBool("CastSpellsByOneClick", false) && Graphic != 0) {
                var serial = FindSerial(Graphic, Hue ?? 0xFFFF);
                if (serial != 0) UOLoginNet.Use(serial);
            }
            return true;
        }
    }
}
