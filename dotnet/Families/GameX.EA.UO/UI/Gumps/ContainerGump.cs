// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;
using System.IO;

namespace GameX.EA.UO;

/// <summary>
/// Opened by 0x24. Each 0x3C or 0x25 row is drawn at its stored X,Y, clamped into the container bounds, on the ClassicUO container gump.
/// A count above 1 draws that art again at +5,+5, unless the coin pile graphic already changed.
/// Double-click sends 0x06. A drag is the UseLabel hit, so mouse up calls Lift.
/// ClassicUO draws each row as ItemGump, whose constructor SetTooltip(serial). Hover paints hue 0x0035.
/// Spellbook 0xFFFF and vendor 0x0030 are not opened here.
/// </summary>
public sealed class ContainerGump : TextContainerGump {
    const ushort CorpseGump = 0x0009;
    const ushort ChessGump = 0x091A;
    const ushort BackgammonGump = 0x092E;
    const int ItemGumpOffset = 11369;
    const int ArtKeyBase = 0x52000000;
    const int BoundsKey = 0x52FF0000;
    const int MinPickupDrag = 5;
    static readonly byte[] BoundsPx = { 0x00, 0xFC };

    ushort _gump;
    GumpPic _back;
    GumpPic _eye;
    readonly List<UOContainedState> _items = [];
    readonly List<UOContainedState> _dropRows = [];
    readonly List<UOEquipState> _dropEquip = [];
    readonly List<UOCorpseEquip> _worn = [];
    readonly List<Control> _added = [];
    readonly List<Stamp> _art = [];
    int _rev = -1;
    int _eyeAt;
    int _eyeFrame;
    bool _minimized;
    bool _hideIfEmpty;

    struct Stamp {
        public int Key, X, Y, W, H;
        public byte[] Px;
        public uint Serial;
        public ushort Shown;
    }

    public ContainerGump(World world, uint serial, ushort gump) : base(world, serial, serial) {
        _gump = gump;
        // New Backpack gumps. Client Version 7.0.53.1
        if (serial == UOLoginNet.PlayerBackpack && (UltimaOnline.Current?.Version ?? default) >= ClientVersion.CV_705301)
            _gump = BackpackGraphic(_gump);
        CanCloseWithRightClick = true;
        CanMove = true;
        WantUpdateSize = false;
        X = 380;
        Y = 40;
        BuildGump();
        if (_gump == CorpseGump) {
            _eyeAt = Environment.TickCount + 750;
            if (World.ManualOpenedCorpses.Contains(LocalSerial)) World.ManualOpenedCorpses.Remove(LocalSerial);
            else if (World.OpenedCorpses.Contains(LocalSerial) && UOSettings.GetBool("SkipEmptyCorpse", false)) {
                IsVisible = false;
                _hideIfEmpty = true;
            }
        }
        SetInScreen();
    }

    /// <summary>ClassicUO BuildGump. Recreates the bag, minimizer, and corpse eye at GetScale.</summary>
    void BuildGump() {
        var data = World.ContainerManager.Get(_gump);
        var scale = GetScale();
        _back?.Dispose();
        _eye?.Dispose();
        _back = new BagPic(this, data.Graphic);
        Add(_back);
        if (!_back.IsDisposed) {
            _back.Width = (int)(_back.Width * scale);
            _back.Height = (int)(_back.Height * scale);
            Width = _back.Width;
            Height = _back.Height;
        }
        if (data.MinimizerX != 0 || data.MinimizerY != 0)
            Add(new MinHit(this, (int)(data.MinimizerX * scale), (int)(data.MinimizerY * scale), (int)(16 * scale), (int)(16 * scale)));
        if (_gump == CorpseGump) {
            _eye = new GumpPic((int)(45 * scale), (int)(30 * scale), 0x0045, 0);
            if (!_eye.IsDisposed) {
                _eye.Width = (int)(_eye.Width * scale);
                _eye.Height = (int)(_eye.Height * scale);
            }
            Add(_eye);
        }
        else {
            _eye = null;
            if (UOSettings.GetBool("HueContainerGumps", true) && _back != null && !_back.IsDisposed)
                _back.Hue = BagHue();
        }
    }

    /// <summary>ClassicUO UpdateContents. Rebuilds chrome, restores Minimized, then Fill.</summary>
    protected override void UpdateContents() {
        for (var i = 0; i < Children.Count; i++) Children[i].Dispose();
        Children.Clear();
        _added.Clear();
        _art.Clear();
        BuildGump();
        Minimized = Minimized;
        Fill();
    }

    /// <summary>ClassicUO CloseWithRightClick. A zero closed sound is the containers.txt token and stays silent.</summary>
    public override void CloseWithRightClick() {
        base.CloseWithRightClick();
        var sound = World.ContainerManager.Get(_gump).ClosedSound;
        if (sound != 0) GameController.PlaySound(sound);
    }

    /// <summary>ClassicUO Dispose. Contents serials come from CopyContents. A child bag gump is disposed with this one.</summary>
    public override void Dispose() {
        if (IsDisposed) return;
        // ClassicUO Dispose saves Location when the item exists, the player exists, and the setting is 3.
        if (World != null && UOLoginNet.HasItem(ServerSerial) && World.Mobiles.ContainsKey(UOLoginNet.PlayerSerial)
            && UOSettings.GetInt("OverrideContainerLocationSetting", 0) == 3)
            UIManager.SavePosition(LocalSerial, X, Y);
        if (World != null && UOLoginNet.HasItem(ServerSerial)) {
            UOLoginNet.CopyContents(ServerSerial, _items);
            for (var i = 0; i < _items.Count; i++) {
                if (_items[i].Container != ServerSerial) continue;
                UIManager.GetGump<ContainerGump>(_items[i].Serial)?.Dispose();
            }
        }
        base.Dispose();
    }

    public bool Minimized {
        get => _minimized;
        set {
            _minimized = value;
            var data = World.ContainerManager.Get(_gump);
            if (_back != null && !_back.IsDisposed)
                _back.Graphic = value ? data.IconizedGraphic : _gump;
            if (_back != null && !_back.IsDisposed) {
                var scale = GetScale();
                Width = _back.Width = (int)(_back.Width * scale);
                Height = _back.Height = (int)(_back.Height * scale);
            }
            for (var i = 0; i < Children.Count; i++)
                Children[i].IsVisible = !value;
            if (_back != null && !_back.IsDisposed) _back.IsVisible = true;
            SetInScreen();
        }
    }

    /// <summary>ClassicUO GetScale. Chess 0x091A and backgammon 0x092E stay 1. Default ContainersScale is 100.</summary>
    float GetScale() => _gump == ChessGump || _gump == BackgammonGump ? 1f : UIManager.ContainerScale;

    /// <summary>
    /// ClassicUO ContainerGump.OnMouseUp held drop. UIManager calls this. IsFixedPosition is not stored, so UOLoginNet.Holding is the hold.
    /// RelativeDragAndDropItems adds GameCursor.HoldOffset when that grab stored one.
    /// </summary>
    public bool DropHeld() {
        if (!UOLoginNet.Holding || IsDisposed) return false;
        if (!UOLoginNet.HasItem(ServerSerial)) return false;
        // ClassicUO returns when the item or its root is missing. The hold stays.
        if (!TryRootTile(ServerSerial, out var rootX, out var rootY)) return false;
        var candrop = Math.Max(Math.Abs(rootX - UOLoginNet.RangeX), Math.Abs(rootY - UOLoginNet.RangeY)) <= 3;
        var dropcontainer = ServerSerial;
        var serial = HitSerial();
        var x = 0;
        var y = 0;
        var placed = false;
        if (candrop && SerialHelper.IsValid(serial) && TryDropItem(serial, out var graphic, out var ix, out var iy)) {
            if (TryTile(graphic, out var data) && data.IsContainer) {
                dropcontainer = serial;
                x = 0xFFFF;
                y = 0xFFFF;
                placed = true;
            }
            else if (TryHeldGraphic(out var heldGraphic) && TryTile(graphic, out data) && data.IsGeneric && graphic == heldGraphic) {
                dropcontainer = serial;
                x = ix;
                y = iy;
                placed = true;
            }
            else {
                switch (graphic) {
                    case 0x0EFA:
                    case 0x2253:
                    case 0x2252:
                    case 0x238C:
                    case 0x23A0:
                    case 0x2D50:
                        dropcontainer = serial;
                        x = ix;
                        y = iy;
                        placed = true;
                        break;
                }
            }
        }
        if (!candrop) {
            GameController.PlaySound(0x0051);
            return false;
        }
        if (!placed) {
            x = Mouse.Position.X - X;
            y = Mouse.Position.Y - Y;
            var dest = UIManager.GetGump<ContainerGump>(dropcontainer);
            var nested = SerialHelper.IsValid(serial) && TryDropItem(serial, out var hitGraphic, out _, out _) && TryTile(hitGraphic, out var hitData) && hitData.IsContainer;
            // ClassicUO skips place math when the dest gump is missing, then still drops at the mouse-up x,y.
            if (dest != null && !nested) {
                if (dest._gump == ChessGump) y += 20;
                var bounds = World.ContainerManager.Get(dest._gump);
                var bx = bounds.X;
                var by = bounds.Y;
                var bw = bounds.Width;
                var bh = bounds.Height;
                var scale = GetScale();
                bx = (int)(bx * scale);
                by = (int)(by * scale);
                bw = (int)(bw * scale);
                bh = (int)((bh + (dest._gump == ChessGump ? 20 : 0)) * scale);
                if (TryHeldArt(dest._gump == ChessGump || dest._gump == BackgammonGump, out var textureW, out var textureH)) {
                    if (UOSettings.GetBool("ScaleItemsInsideContainers", false)) {
                        textureW = (int)(textureW * scale);
                        textureH = (int)(textureH * scale);
                    }
                    if (UOSettings.GetBool("RelativeDragAndDropItems", false)) {
                        x += GameCursor.HoldOffsetX;
                        y += GameCursor.HoldOffsetY;
                    }
                    x -= textureW >> 1;
                    y -= textureH >> 1;
                    if (x + textureW > bw) x = bw - textureW;
                    if (y + textureH > bh) y = bh - textureH;
                }
                if (x < bx) x = bx;
                if (y < by) y = by;
                x = (int)(x / scale);
                y = (int)(y / scale);
            }
        }
        UOLoginNet.DropHeld(x, y, 0, dropcontainer);
        Mouse.CancelDoubleClick = true;
        return true;
    }

    uint HitSerial() {
        for (var p = UIManager.MouseOverControl; p != null && p != this; p = p.Parent) {
            if (p is UseLabel hit && hit.Serial != 0 && _added.Contains(hit)) return hit.Serial;
            if (p is GumpPic pic && pic.LocalSerial != 0 && _added.Contains(pic)) return pic.LocalSerial;
        }
        return 0;
    }

    bool TryHeldGraphic(out ushort graphic) {
        graphic = 0;
        var serial = UOLoginNet.HeldSerial;
        if (serial == 0) return false;
        if (World.Items.TryGetValue(serial, out var obj) && obj is Item item) {
            graphic = (ushort)(item.Graphic & 0x7FFF);
            return true;
        }
        if (UOLoginNet.TryGroundItem(serial, out var ground)) {
            graphic = (ushort)(ground.Graphic & 0x7FFF);
            return true;
        }
        if (TryContained(serial, out var row)) {
            graphic = (ushort)(row.Graphic & 0x7FFF);
            return true;
        }
        UOLoginNet.CopyEquip(UOLoginNet.PlayerSerial, _dropEquip);
        for (var i = 0; i < _dropEquip.Count; i++) {
            if (_dropEquip[i].Serial != serial) continue;
            graphic = (ushort)(_dropEquip[i].Graphic & 0x7FFF);
            return true;
        }
        return false;
    }

    bool TryHeldArt(bool board, out int w, out int h) {
        w = h = 0;
        if (!TryHeldGraphic(out var graphic)) return false;
        var shown = Shown(graphic, UOLoginNet.AmountOf(UOLoginNet.HeldSerial));
        if (board) return GumpMetrics.TrySize((ushort)(shown - ItemGumpOffset), out w, out h) && w > 0 && h > 0;
        var assets = UltimaOnline.Current?.Assets;
        return assets != null && ArtPixels(assets, shown, 0, false, out _, out _, out w, out h);
    }

    bool TryDropItem(uint serial, out ushort graphic, out int x, out int y) {
        graphic = 0;
        x = y = 0;
        if (World.Items.TryGetValue(serial, out var obj) && obj is Item item) {
            graphic = (ushort)(item.Graphic & 0x7FFF);
            x = item.X;
            y = item.Y;
            return true;
        }
        if (TryContained(serial, out var row)) {
            graphic = (ushort)(row.Graphic & 0x7FFF);
            x = row.X;
            y = row.Y;
            return true;
        }
        if (UOLoginNet.TryGroundItem(serial, out var ground)) {
            graphic = (ushort)(ground.Graphic & 0x7FFF);
            x = ground.X;
            y = ground.Y;
            return true;
        }
        return false;
    }

    bool TryContained(uint serial, out UOContainedState row) {
        row = default;
        UOLoginNet.CopyContents(ServerSerial, _dropRows);
        for (var i = 0; i < _dropRows.Count; i++) {
            if (_dropRows[i].Serial != serial) continue;
            row = _dropRows[i];
            return true;
        }
        var pack = UOLoginNet.PlayerBackpack;
        if (pack != 0 && pack != ServerSerial && FindContained(pack, serial, out row)) return true;
        for (var n = UIManager.Gumps.First; n != null; n = n.Next) {
            if (n.Value.IsDisposed || n.Value is not ContainerGump bag || bag.ServerSerial == ServerSerial) continue;
            if (FindContained(bag.ServerSerial, serial, out row)) return true;
        }
        return false;
    }

    bool FindContained(uint container, uint serial, out UOContainedState row) {
        row = default;
        UOLoginNet.CopyContents(container, _dropRows);
        var n = _dropRows.Count;
        var rows = new UOContainedState[n];
        for (var i = 0; i < n; i++) rows[i] = _dropRows[i];
        for (var i = 0; i < n; i++) {
            if (rows[i].Serial == serial) {
                row = rows[i];
                return true;
            }
            if (FindContained(rows[i].Serial, serial, out row)) return true;
        }
        return false;
    }

    bool TryRootTile(uint serial, out int x, out int y) {
        x = y = 0;
        for (var guard = 0; serial != 0 && guard < 64; guard++) {
            if (UOLoginNet.TryGroundItem(serial, out var ground)) {
                x = ground.X;
                y = ground.Y;
                return true;
            }
            if (World.Mobiles.TryGetValue(serial, out var raw) && raw is Mobile mobile) {
                x = mobile.X;
                y = mobile.Y;
                return true;
            }
            if (World.Items.TryGetValue(serial, out var obj) && obj is Item item) {
                if (item.OnGround) {
                    x = item.X;
                    y = item.Y;
                    return true;
                }
                if (SerialHelper.IsMobile(item.Container) && World.Mobiles.TryGetValue(item.Container, out raw) && raw is Mobile wearer) {
                    x = wearer.X;
                    y = wearer.Y;
                    return true;
                }
                if (SerialHelper.IsItem(item.Container)) {
                    serial = item.Container;
                    continue;
                }
            }
            if (TryWearer(serial, out var parent) && World.Mobiles.TryGetValue(parent, out raw) && raw is Mobile worn) {
                x = worn.X;
                y = worn.Y;
                return true;
            }
            if (!TryParent(serial, out serial)) return false;
        }
        return false;
    }

    bool TryWearer(uint serial, out uint parent) {
        parent = 0;
        if (WornOn(UOLoginNet.PlayerSerial, serial)) {
            parent = UOLoginNet.PlayerSerial;
            return true;
        }
        foreach (var kv in World.Mobiles) {
            if (kv.Key == UOLoginNet.PlayerSerial || !WornOn(kv.Key, serial)) continue;
            parent = kv.Key;
            return true;
        }
        return false;
    }

    bool WornOn(uint mobile, uint serial) {
        if (mobile == 0 || serial == 0) return false;
        UOLoginNet.CopyEquip(mobile, _dropEquip);
        for (var i = 0; i < _dropEquip.Count; i++)
            if (_dropEquip[i].Serial == serial) return true;
        return false;
    }

    bool TryParent(uint serial, out uint parent) {
        parent = 0;
        var pack = UOLoginNet.PlayerBackpack;
        if (pack != 0 && FindParent(pack, serial, out parent)) return true;
        for (var n = UIManager.Gumps.First; n != null; n = n.Next) {
            if (n.Value.IsDisposed || n.Value is not ContainerGump bag) continue;
            if (FindParent(bag.ServerSerial, serial, out parent)) return true;
        }
        foreach (var kv in World.Items) {
            if (kv.Value is not Item item) continue;
            if (FindParent(item.Serial, serial, out parent)) return true;
        }
        foreach (var kv in World.Mobiles) {
            UOLoginNet.CopyEquip(kv.Key, _dropEquip);
            for (var i = 0; i < _dropEquip.Count; i++)
                if (FindParent(_dropEquip[i].Serial, serial, out parent)) return true;
        }
        return false;
    }

    bool FindParent(uint container, uint serial, out uint parent) {
        parent = 0;
        UOLoginNet.CopyContents(container, _dropRows);
        var n = _dropRows.Count;
        var rows = new UOContainedState[n];
        for (var i = 0; i < n; i++) rows[i] = _dropRows[i];
        for (var i = 0; i < n; i++) {
            if (rows[i].Serial == serial) {
                parent = container;
                return true;
            }
            if (FindParent(rows[i].Serial, serial, out parent)) return true;
        }
        return false;
    }

    public override void Update() {
        base.Update();
        if (IsDisposed) return;
        // ClassicUO closes when World.Items.Get is null or the item is destroyed. IsDestroyed is not stored.
        if (!UOLoginNet.HasItem(ServerSerial)) {
            Dispose();
            return;
        }
        // ClassicUO AddItemToContainer sets Opened while this gump is open. Gump.Dispose clears it.
        UOLoginNet.NoteOpened(ServerSerial);
        var rev = UOLoginNet.WorldRevision;
        if (rev != _rev) {
            _rev = rev;
            Fill();
        }
        if (_eye != null && !_eye.IsDisposed && unchecked(Environment.TickCount - _eyeAt) >= 0) {
            _eyeFrame = _eyeFrame == 0 ? 1 : 0;
            _eyeAt = Environment.TickCount + 750;
            _eye.Graphic = (ushort)(0x0045 + _eyeFrame);
            var eyeScale = GetScale();
            _eye.Width = (int)(_eye.Width * eyeScale);
            _eye.Height = (int)(_eye.Height * eyeScale);
        }
    }

    public override bool Draw(int x, int y) {
        PaintBoardHover();
        if (!base.Draw(x, y)) return false;
        if (_minimized) return true;
        var sink = GumpArt.Sink;
        if (sink == null) return true;
        var assets = UltimaOnline.Current?.Assets;
        foreach (var s in _art) {
            var key = s.Key;
            var px = s.Px;
            var w = s.W;
            var h = s.H;
            // ClassicUO ItemGump paints hue 0x0035 and clears partial hue while the pointer is over the row.
            if (Hovered(s.Serial) && assets != null && ArtPixels(assets, s.Shown, 0x0035, false, out key, out px, out w, out h)) { }
            sink.DrawRaw(key, x + s.X, y + s.Y, s.W, s.H, px, w, h);
        }
        // ClassicUO AddToRenderLists. Bounds Width and Height are the right and bottom edges.
        if (CommandManager.Debug && !Minimized) {
            var bounds = World.ContainerManager.Get(_gump);
            var scale = GetScale();
            var boundX = (int)(bounds.X * scale);
            var boundY = (int)(bounds.Y * scale);
            var boundWidth = (int)(bounds.Width * scale);
            var boundHeight = (int)(bounds.Height * scale);
            var rw = boundWidth - boundX;
            var rh = boundHeight - boundY;
            if (rw > 0 && rh > 0) {
                sink.DrawRaw(BoundsKey, x + boundX, y + boundY, rw, 1, BoundsPx, 1, 1);
                if (rh > 1) sink.DrawRaw(BoundsKey, x + boundX, y + boundY + rh - 1, rw, 1, BoundsPx, 1, 1);
                sink.DrawRaw(BoundsKey, x + boundX, y + boundY, 1, rh, BoundsPx, 1, 1);
                if (rw > 1) sink.DrawRaw(BoundsKey, x + boundX + rw - 1, y + boundY, 1, rh, BoundsPx, 1, 1);
            }
        }
        DrawTextLines(x, y);
        return true;
    }

    /// <summary>
    /// ClassicUO ItemGump.AttemptPickUp. RelativeDragAndDropItems stores center minus the grab point on the art.
    /// Chess and backgammon use the gump size. ScaleItemsInsideContainers scales that center.
    /// </summary>
    internal void NoteRelativeDrag(UseLabel src) {
        GameCursor.SetHoldOffset(0, 0);
        if (src == null || !UOSettings.GetBool("RelativeDragAndDropItems", false)) return;
        if (!TryHeldArt(_gump == ChessGump || _gump == BackgammonGump, out var w, out var h)) return;
        var centerX = w >> 1;
        var centerY = h >> 1;
        if (UOSettings.GetBool("ScaleItemsInsideContainers", false)) {
            var scale = UIManager.ContainerScale;
            centerX = (int)(centerX * scale);
            centerY = (int)(centerY * scale);
        }
        var sx = 0;
        var sy = 0;
        for (Control p = src; p != null; p = p.Parent) { sx += p.X; sy += p.Y; }
        GameCursor.SetHoldOffset(centerX - (Mouse.Position.X - sx), centerY - (Mouse.Position.Y - sy));
    }

    void PaintBoardHover() {
        if (_gump != ChessGump && _gump != BackgammonGump) return;
        for (var i = 0; i < _added.Count; i++) {
            if (_added[i] is not GumpPic pic || pic.LocalSerial == 0) continue;
            ushort hue = 0;
            for (var n = 0; n < _items.Count; n++)
                if (_items[n].Serial == pic.LocalSerial) { hue = _items[n].Hue; break; }
            if (Hovered(pic.LocalSerial)) hue = 0x0035;
            pic.Hue = hue;
        }
    }

    bool Hovered(uint serial) => UIManager.MouseOverControl is UseLabel hit && hit.Serial == serial && _added.Contains(hit);

    void Fill() {
        for (var i = 0; i < _added.Count; i++) _added[i].Dispose();
        _added.Clear();
        _art.Clear();
        UOLoginNet.CopyContents(ServerSerial, _items);
        UOLoginNet.CopyCorpseEquip(ServerSerial, _worn);
        var chess = _gump == ChessGump;
        var board = chess || _gump == BackgammonGump;
        var assets = UltimaOnline.Current?.Assets;
        var scale = GetScale();
        var scaleItems = UOSettings.GetBool("ScaleItemsInsideContainers", false);
        foreach (var it in _items) {
            if (it.Amount <= 0 || WornHidden(it.Serial, it.Graphic) || it.Serial == UOLoginNet.HeldSerial) continue;
            // ClassicUO ItemsOnAdded: wearable tiledata whose layer is Face, Beard, or Hair stays out of the container.
            if (TryTile(it.Graphic, out var wear) && wear.IsWearable && (wear.Quality == 0x0F || wear.Quality == 0x10 || wear.Quality == 0x0B)) continue;
            var shown = Shown(it.Graphic, it.Amount);
            var ix = (int)(short)it.X;
            var iy = (int)(short)it.Y;
            if (board) {
                var artW = 0;
                var artH = 0;
                GumpMetrics.TrySize((ushort)(shown - ItemGumpOffset), out artW, out artH);
                // ClassicUO CheckItemControlPosition. UOContainedState X,Y are read-only, so the clamp is on the drawn point.
                ClampItem(ref ix, ref iy, artW, artH, chess, scale);
                // ClassicUO ItemsOnAdded: chess subtracts 20 before the scale.
                var px = (int)(ix * scale);
                var py = (int)((iy - (chess ? 20 : 0)) * scale);
                var pic = new GumpPic(px, py, (ushort)(shown - ItemGumpOffset), it.Hue) { LocalSerial = it.Serial };
                if (pic.IsDisposed) continue;
                if (scaleItems) {
                    pic.Width = (int)(pic.Width * scale);
                    pic.Height = (int)(pic.Height * scale);
                }
                pic.IsVisible = !_minimized;
                Add(pic);
                _added.Add(pic);
                AddHit(it.Serial, px, py, pic.Width, pic.Height);
                continue;
            }
            // ClassicUO ItemGump.IsPartialHue is tiledata. ShaderHueTranslator still forces partial when hue bit 0x8000 is set.
            var partial = TryTile(shown, out var hueTile) && hueTile.IsPartialHue;
            if (assets == null || !ArtPixels(assets, shown, it.Hue, partial, out var key, out var pix, out var w, out var h)) continue;
            ClampItem(ref ix, ref iy, w, h, chess, scale);
            var x = (int)(ix * scale);
            var y = (int)((iy - (chess ? 20 : 0)) * scale);
            if (scaleItems) {
                w = (int)(w * scale);
                h = (int)(h * scale);
            }
            _art.Add(new Stamp { Key = key, X = x, Y = y, W = w, H = h, Px = pix, Serial = it.Serial, Shown = shown });
            var hitW = w;
            var hitH = h;
            // ItemGump's second blit. Coins already switched graphic. IsMulti is not on Item. When the tile row exists, IsGeneric is ClassicUO IsStackable. A missing table keeps the stamp.
            if (it.Amount > 1 && shown == it.Graphic && Stackable(it.Graphic)) {
                _art.Add(new Stamp { Key = key, X = x + 5, Y = y + 5, W = w, H = h, Px = pix, Serial = it.Serial, Shown = shown });
                hitW += 5;
                hitH += 5;
            }
            AddHit(it.Serial, x, y, hitW, hitH);
        }
        // ClassicUO container.IsEmpty is Items == null. 0x89 equipment is pushed onto the corpse, so a worn row counts even when the gump does not draw that layer.
        if (_gump == CorpseGump && _hideIfEmpty && !IsVisible && (_items.Count > 0 || _worn.Count > 0)) IsVisible = true;
    }

    static bool Stackable(ushort graphic) {
        if (TryTile(graphic, out var data)) return data.IsGeneric;
        return true;
    }

    static Binary_TileData.ItemData[] _tiles;
    static bool _tilesMiss;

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

    void AddHit(uint serial, int x, int y, int w, int h) {
        if (w <= 0 || h <= 0) return;
        var hit = new UseLabel("", 0) { Serial = serial, X = x, Y = y, Width = w, Height = h, IsVisible = !_minimized };
        // ClassicUO ItemGump constructor SetTooltip(serial). The hit is the UseLabel, so the tooltip sits there.
        hit.SetTooltip(serial);
        Add(hit);
        _added.Add(hit);
    }

    /// <summary>
    /// ClassicUO CheckItemControlPosition. Width and Height are the right and bottom edges. Chess adds 20 to that bottom edge.
    /// A loaded art size is divided by the container scale and subtracted before the X,Y clamp.
    /// </summary>
    void ClampItem(ref int x, ref int y, int artW, int artH, bool chess, float scale) {
        var data = World.ContainerManager.Get(_gump);
        var boundX = data.X;
        var boundY = data.Y;
        var boundWidth = data.Width;
        var boundHeight = data.Height + (chess ? 20 : 0);
        if (artW > 0 && artH > 0) {
            boundWidth -= (int)(artW / scale);
            boundHeight -= (int)(artH / scale);
        }
        if (x < boundX) x = boundX;
        else if (x > boundWidth) x = boundWidth;
        if (y < boundY) y = boundY;
        else if (y > boundHeight) y = boundHeight;
    }

    /// <summary>
    /// 0x89. The stored layer is the packet byte minus one. ClassicUO hides when that worn layer is above 0 and tiledata Quality indexes a false BAD_CONTAINER_LAYERS slot.
    /// A missing tiledata row still indexes the table with the packet byte. False there is hair, face, beard, backpack, mount, and the shop layers.
    /// </summary>
    bool WornHidden(uint serial, ushort graphic) {
        for (var i = 0; i < _worn.Count; i++) {
            if (_worn[i].Serial != serial) continue;
            if (TryTile(graphic, out var data)) {
                if (_worn[i].Layer <= 0) return false;
                var layer = data.Quality;
                if ((uint)layer >= BadContainerLayers.Length) return false;
                return !BadContainerLayers[layer];
            }
            var packet = _worn[i].Layer + 1;
            if ((uint)packet >= BadContainerLayers.Length) return false;
            return !BadContainerLayers[packet];
        }
        return false;
    }

    /// <summary>ClassicUO Constants.BAD_CONTAINER_LAYERS. True still draws on a corpse.</summary>
    static readonly bool[] BadContainerLayers = [
        false,
        true, true, true, true, true, true, true, true,
        true, true, false, true, true, true, false, false,
        true, true, true, true,
        false,
        true, true, true, false, false, false, false, false,
    ];

    static ushort Shown(ushort graphic, ushort amount) {
        if (graphic != 0x0EEA && graphic != 0x0EED && graphic != 0x0EF0) return graphic;
        if (amount > 5) return (ushort)(graphic + 2);
        if (amount > 1) return (ushort)(graphic + 1);
        return graphic;
    }

    static readonly Dictionary<long, int> Slots = [];
    static readonly Dictionary<long, byte[]> Hued = [];

    static bool ArtPixels(Assets assets, ushort graphic, ushort hue, bool partial, out int key, out byte[] pixels, out int w, out int h) {
        key = 0;
        pixels = null;
        w = h = 0;
        // Arts.GetArt adds 0x4000 to the packet graphic. 0x3C does not set the world 0x1A hue bit.
        var file = graphic + 0x4000;
        if (file > 0xFFFF || !assets.TryArtPixels(file, out var src, out w, out h)) return false;
        if (src == null || w <= 0 || h <= 0 || src.Length < w * h * 2) return false;
        var index = hue & 0x3FFF;
        // ClassicUO GetHueVector: tiledata partial, or hue bit 0x8000.
        var onlyGray = partial || (hue & 0x8000) != 0;
        var rampIndex = index;
        if (rampIndex != 0) rampIndex--;
        if (rampIndex != 0 && assets.TryHueRamp(rampIndex, out var ramp)) {
            var id = (long)graphic | ((long)index << 16) | (onlyGray ? 1L << 32 : 0);
            if (!Hued.TryGetValue(id, out pixels)) Hued[id] = pixels = Tint(src, w, h, ramp, onlyGray);
            key = Slot(id);
            return pixels != null;
        }
        pixels = src;
        key = Slot(graphic);
        return true;
    }

    static int Slot(long id) {
        if (!Slots.TryGetValue(id, out var n)) {
            n = Slots.Count;
            Slots[id] = n;
        }
        return ArtKeyBase + n;
    }

    /// <summary>Same remap as the cursor and gump art. 0x8000 recolors a gray pixel only. The ramp is hues.mul.</summary>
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
                    c = ramp[Math.Max(r, Math.Max(g, b))];
                    if (c != 0) c |= 0x8000;
                }
            }
            dest[i * 2] = (byte)c;
            dest[i * 2 + 1] = (byte)(c >> 8);
        }
        return dest;
    }

    sealed class BagPic : GumpPic {
        readonly ContainerGump _owner;

        public BagPic(ContainerGump owner, ushort graphic) : base(0, 0, graphic, 0) => _owner = owner;

        public override bool OnMouseDoubleClick(int x, int y, int button) {
            // ClassicUO container restore sets Result. A miss leaves the GumpPic default bubble.
            if (button != (int)MouseButtonType.Left || !_owner.Minimized) return base.OnMouseDoubleClick(x, y, button);
            _owner.Minimized = false;
            return true;
        }

        public override bool Contains(int x, int y) {
            float scale =
                Graphic == 0x091A || Graphic == 0x092E ? 1f : UIManager.ContainerScale;

            x = (int)(x / scale);
            y = (int)(y / scale);

            return base.Contains(x, y);
        }
    }

    sealed class MinHit : Control {
        readonly ContainerGump _owner;

        public MinHit(ContainerGump owner, int x, int y, int w, int h) {
            _owner = owner;
            X = x;
            Y = y;
            Width = w;
            Height = h;
            AcceptMouseInput = true;
        }

        public override void OnMouseClick(int x, int y) {
            if (_owner.Minimized || UOLoginNet.Holding) return;
            var off = Mouse.LDragOffset;
            if (Math.Abs(off.X) >= MinPickupDrag || Math.Abs(off.Y) >= MinPickupDrag) return;
            _owner.Minimized = true;
        }
    }

    /// <summary>
    /// ClassicUO ContainerData. X and Y are the left and top.
    /// Width and Height are the right and bottom edges, not a size.
    /// </summary>
    readonly struct ContainerData {
        public readonly ushort Graphic;
        public readonly ushort OpenSound;
        public readonly ushort ClosedSound;
        public readonly int X, Y, Width, Height;
        public readonly ushort IconizedGraphic;
        public readonly int MinimizerX, MinimizerY;

        public ContainerData(ushort graphic, ushort openSound, ushort closedSound, int x, int y, int width, int height, ushort iconizedGraphic = 0, int minimizerX = 0, int minimizerY = 0) {
            Graphic = graphic;
            OpenSound = openSound;
            ClosedSound = closedSound;
            X = x;
            Y = y;
            Width = width;
            Height = height;
            IconizedGraphic = iconizedGraphic;
            MinimizerX = minimizerX;
            MinimizerY = minimizerY;
        }
    }

    static ushort BackpackGraphic(ushort current) {
        ushort want;
        switch (UOSettings.GetInt("BackpackStyle", 0)) {
            case 1: want = 0x775E; break;
            case 2: want = 0x7760; break;
            case 3: want = 0x7762; break;
            default: want = 0x003C; break;
        }
        return HasGump(want) ? want : current;
    }

    static bool HasGump(ushort graphic) => GumpMetrics.TrySize(graphic, out var w, out var h) && w > 0 && h > 0;

    ushort BagHue() {
        if (World.Items.TryGetValue(ServerSerial, out var obj) && obj is Item item) return item.Hue;
        foreach (var gump in UIManager.Gumps) {
            if (gump.IsDisposed || gump is not ContainerGump) continue;
            UOLoginNet.CopyContents(gump.ServerSerial, _items);
            for (var i = 0; i < _items.Count; i++) {
                if (_items[i].Serial != ServerSerial) continue;
                var hue = _items[i].Hue;
                _items.Clear();
                return hue;
            }
        }
        _items.Clear();
        return 0;
    }

    static ContainerData Content(ushort graphic) {
        if (Table.TryGetValue(graphic, out var data)) return data;
        return new ContainerData(graphic, 0, 0, 44, 65, 186, 159);
    }

    /// <summary>ClassicUO ContainerManager.MakeDefault.</summary>
    static readonly Dictionary<ushort, ContainerData> Table = new Dictionary<ushort, ContainerData> {
        [0x0007] = new ContainerData(0x0007, 0x0000, 0x0000, 30, 30, 270, 170),
        [0x0009] = new ContainerData(0x0009, 0x0000, 0x0000, 20, 85, 124, 196),
        [0x003C] = new ContainerData(0x003C, 0x0048, 0x0058, 44, 65, 186, 159, 0x0050, 105, 162),
        [0x003D] = new ContainerData(0x003D, 0x0048, 0x0058, 29, 34, 137, 128),
        [0x003E] = new ContainerData(0x003E, 0x002F, 0x002E, 33, 36, 142, 148),
        [0x003F] = new ContainerData(0x003F, 0x004F, 0x0058, 19, 47, 182, 123),
        [0x0040] = new ContainerData(0x0040, 0x002D, 0x002C, 16, 38, 152, 125),
        [0x0041] = new ContainerData(0x0041, 0x004F, 0x0058, 40, 30, 139, 123),
        [0x0042] = new ContainerData(0x0042, 0x002D, 0x002C, 18, 105, 162, 178),
        [0x0043] = new ContainerData(0x0043, 0x002D, 0x002C, 16, 51, 184, 124),
        [0x0044] = new ContainerData(0x0044, 0x002D, 0x002C, 20, 10, 170, 100),
        [0x0047] = new ContainerData(0x0047, 0x0000, 0x0000, 16, 10, 148, 138),
        [0x0048] = new ContainerData(0x0048, 0x002F, 0x002E, 16, 10, 154, 94),
        [0x0049] = new ContainerData(0x0049, 0x002D, 0x002C, 18, 105, 162, 178),
        [0x004A] = new ContainerData(0x004A, 0x002D, 0x002C, 18, 105, 162, 178),
        [0x004B] = new ContainerData(0x004B, 0x002D, 0x002C, 16, 51, 184, 124),
        [0x004C] = new ContainerData(0x004C, 0x002D, 0x002C, 46, 74, 196, 184),
        [0x004D] = new ContainerData(0x004D, 0x002F, 0x002E, 76, 12, 140, 68),
        [0x004E] = new ContainerData(0x004E, 0x002D, 0x002C, 24, 18, 100, 152),
        [0x004F] = new ContainerData(0x004F, 0x002D, 0x002C, 24, 18, 100, 152),
        [0x0051] = new ContainerData(0x0051, 0x002F, 0x002E, 16, 10, 154, 94),
        [0x0052] = new ContainerData(0x0052, 0x0000, 0x0000, 0, 0, 110, 62),
        [0x0102] = new ContainerData(0x0102, 0x004F, 0x0058, 35, 10, 190, 95),
        [0x0103] = new ContainerData(0x0103, 0x0048, 0x0058, 41, 21, 173, 104),
        [0x0104] = new ContainerData(0x0104, 0x002F, 0x002E, 10, 10, 160, 105),
        [0x0105] = new ContainerData(0x0105, 0x002F, 0x002E, 10, 10, 160, 105),
        [0x0106] = new ContainerData(0x0106, 0x002F, 0x002E, 10, 10, 160, 105),
        [0x0107] = new ContainerData(0x0107, 0x002F, 0x002E, 10, 10, 160, 105),
        [0x0108] = new ContainerData(0x0108, 0x004F, 0x0058, 10, 10, 160, 105),
        [0x0109] = new ContainerData(0x0109, 0x002D, 0x002C, 10, 10, 160, 105),
        [0x010A] = new ContainerData(0x010A, 0x002D, 0x002C, 10, 10, 160, 105),
        [0x010B] = new ContainerData(0x010B, 0x002D, 0x002C, 10, 10, 160, 105),
        [0x010C] = new ContainerData(0x010C, 0x002F, 0x002E, 10, 10, 160, 105),
        [0x010D] = new ContainerData(0x010D, 0x002F, 0x002E, 10, 10, 160, 105),
        [0x010E] = new ContainerData(0x010E, 0x002F, 0x002E, 10, 10, 160, 105),
        [0x0116] = new ContainerData(0x0116, 0x0000, 0x0000, 40, 25, 140, 110),
        [0x011A] = new ContainerData(0x011A, 0x0000, 0x0000, 10, 65, 125, 160),
        [0x011B] = new ContainerData(0x011B, 0x0000, 0x0000, 45, 10, 175, 95),
        [0x011C] = new ContainerData(0x011C, 0x0000, 0x0000, 37, 10, 175, 105),
        [0x011D] = new ContainerData(0x011D, 0x0000, 0x0000, 43, 10, 165, 110),
        [0x011E] = new ContainerData(0x011E, 0x0000, 0x0000, 30, 22, 263, 106),
        [0x011F] = new ContainerData(0x011F, 0x0000, 0x0000, 45, 10, 175, 95),
        [0x0120] = new ContainerData(0x0120, 0x0000, 0x0000, 56, 30, 160, 107),
        [0x0121] = new ContainerData(0x0121, 0x0000, 0x0000, 77, 32, 162, 107),
        [0x0123] = new ContainerData(0x0123, 0x0000, 0x0000, 36, 19, 111, 157),
        [0x0484] = new ContainerData(0x0484, 0x0000, 0x0000, 0, 45, 175, 125),
        [0x058E] = new ContainerData(0x058E, 0x0000, 0x0000, 50, 150, 348, 250),
        [0x06D3] = new ContainerData(0x06D3, 0x0000, 0x0000, 10, 65, 125, 160),
        [0x06D4] = new ContainerData(0x06D4, 0x0000, 0x0000, 10, 65, 125, 160),
        [0x06D5] = new ContainerData(0x06D5, 0x0000, 0x0000, 10, 65, 125, 160),
        [0x06D6] = new ContainerData(0x06D6, 0x0000, 0x0000, 10, 65, 125, 160),
        [0x06E5] = new ContainerData(0x06E5, 0x0000, 0x0000, 66, 74, 306, 520),
        [0x06E6] = new ContainerData(0x06E6, 0x0000, 0x0000, 66, 74, 306, 520),
        [0x06E7] = new ContainerData(0x06E7, 0x0000, 0x0000, 50, 60, 548, 308),
        [0x06E8] = new ContainerData(0x06E8, 0x0000, 0x0000, 50, 60, 548, 308),
        [0x06E9] = new ContainerData(0x06E9, 0x0000, 0x0000, 60, 80, 318, 324),
        [0x06EA] = new ContainerData(0x06EA, 0x0000, 0x0000, 50, 60, 548, 308),
        [0x091A] = new ContainerData(0x091A, 0x0000, 0x0000, 0, 0, 282, 230),
        [0x092E] = new ContainerData(0x092E, 0x0000, 0x0000, 0, 0, 282, 210),
        [0x266A] = new ContainerData(0x266A, 0x0000, 0x0000, 16, 51, 184, 124),
        [0x266B] = new ContainerData(0x266B, 0x0000, 0x0000, 16, 51, 184, 124),
        [0x2A63] = new ContainerData(0x2A63, 0x0187, 0x01C9, 60, 33, 460, 348),
        [0x4D0C] = new ContainerData(0x4D0C, 0x0000, 0x0000, 25, 65, 220, 155),
        [0x775E] = new ContainerData(0x775E, 0x0048, 0x0058, 44, 65, 186, 159, 0x775F, 105, 178),
        [0x7760] = new ContainerData(0x7760, 0x0048, 0x0058, 44, 65, 186, 159, 0x7761, 105, 178),
        [0x7762] = new ContainerData(0x7762, 0x0048, 0x0058, 44, 65, 186, 159, 0x7763, 105, 178),
        [0x777A] = new ContainerData(0x777A, 0x0000, 0x0000, 32, 40, 184, 116),
        [0x9CD9] = new ContainerData(0x9CD9, 0x0000, 0x0000, 10, 10, 160, 105),
        [0x9CDB] = new ContainerData(0x9CDB, 0x0000, 0x0000, 50, 60, 548, 308),
        [0x9CDD] = new ContainerData(0x9CDD, 0x0000, 0x0000, 50, 60, 548, 308),
        [0x9CDF] = new ContainerData(0x9CDF, 0x0000, 0x0000, 50, 60, 548, 308),
        [0x9CE3] = new ContainerData(0x9CE3, 0x0000, 0x0000, 50, 60, 548, 308),
        [0x9CE4] = new ContainerData(0x9CE4, 0x0000, 0x0000, 44, 65, 186, 159),
        [0x9CE5] = new ContainerData(0x9CE5, 0x0000, 0x0000, 44, 65, 186, 159),
        [0x9CE7] = new ContainerData(0x9CE7, 0x0000, 0x0000, 44, 65, 186, 159),
    };
}
