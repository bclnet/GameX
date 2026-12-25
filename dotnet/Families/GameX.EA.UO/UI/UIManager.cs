// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System.Collections.Generic;
using System.IO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO UIManager for the login gumps. Not a second host.
/// Mouse and keyboard from the scene are forwarded here. The host does not reference this type.
/// </summary>
public static class UIManager {
    // Index is the mouse button: 1 left, 2 middle, 3 right.
    static readonly Control[] _pressed = new Control[4];
    static Control _keyboardFocus;
    // ClassicUO UIManager._lastFocus. Mouse down focuses the enabled visible control under the mouse.
    static Control _lastFocus;
    // ClassicUO UIManager.MouseOverControl. Enter and exit compare this with the control under the pointer.
    static Control _mouseOver;
    static Mouse.Point _dragOrigin;
    static bool _isDraggingControl;
    static Binary_TileData.ItemData[] _tiles;
    static bool _tilesMiss;
    static readonly List<UOEquipState> _equip = [];
    static readonly List<UOContainedState> _rows = [];
    static readonly List<uint> _bags = [];
    static readonly HashSet<uint> _seen = [];
    // ClassicUO UIManager._gumpPositionCache. Setting 3 stores the closed container Location.
    static readonly Dictionary<uint, Mouse.Point> _gumpPositionCache = [];

    public static LinkedList<Gump> Gumps { get; } = new();
    public static int MouseX { get; private set; }
    public static int MouseY { get; private set; }
    public static Control MouseOverControl => HitTest(MouseX, MouseY);
    public static Control DraggingControl { get; private set; }
    /// <summary>ClassicUO UIManager.IsModalOpen. True while any gump has IsModal.</summary>
    public static bool IsModalOpen => IsModalControlOpen();
    // ClassicUO UIManager.ContainerScale. GameScene sets ContainersScale / 100.
    public static float ContainerScale = 1f;

    public static Control KeyboardFocusControl {
        get => _keyboardFocus;
        set {
            if (_keyboardFocus == value) return;
            _keyboardFocus?.OnFocusLost();
            _keyboardFocus = value;
            if (value != null && value.AcceptKeyboardInput && !value.IsFocused)
                value.OnFocusEnter();
        }
    }

    public static void Add(Gump gump, bool front = true) {
        if (gump == null || gump.IsDisposed) return;
        if (front) Gumps.AddFirst(gump);
        else Gumps.AddLast(gump);
    }

    public static T GetGump<T>() where T : Gump {
        for (var n = Gumps.First; n != null; n = n.Next)
            if (!n.Value.IsDisposed && n.Value is T t) return t;
        return null;
    }

    public static T GetGump<T>(uint serial) where T : Gump {
        for (var n = Gumps.First; n != null; n = n.Next)
            if (!n.Value.IsDisposed && n.Value is T t && t.ServerSerial == serial) return t;
        return null;
    }

    public static void Update() {
        if (_keyboardFocus != null && _keyboardFocus.IsDisposed) _keyboardFocus = null;
        if (_lastFocus != null && _lastFocus.IsDisposed) _lastFocus = null;
        for (var i = 1; i <= 3; i++)
            if (_pressed[i] != null && _pressed[i].IsDisposed) _pressed[i] = null;
        var node = Gumps.First;
        while (node != null) {
            var next = node.Next;
            var g = node.Value;
            if (g.IsDisposed) Gumps.Remove(node);
            else {
                g.Update();
                if (g.IsDisposed) Gumps.Remove(node);
            }
            node = next;
        }
        // ClassicUO UIManager.Update ends with HandleMouseInput.
        HandleMouseInput();
    }

    /// <summary>Back to front: Under, Default, Over. Returns how many gumps drew.</summary>
    public static int Draw() {
        var n = 0;
        n += DrawLayer(UILayer.Under);
        n += DrawLayer(UILayer.Default);
        n += DrawLayer(UILayer.Over);
        return n;
    }

    public static void Clear() {
        foreach (var g in Gumps) g.Dispose();
        Gumps.Clear();
        _keyboardFocus = null;
        _lastFocus = null;
        _mouseOver = null;
        _pressed[1] = _pressed[2] = _pressed[3] = null;
        DraggingControl = null;
        _isDraggingControl = false;
    }

    public static void OnMouseMove(int x, int y) {
        MouseX = x;
        MouseY = y;
        HandleMouseInput();
    }

    public static bool OnMouseDown(int button, int x, int y) {
        MouseX = x;
        MouseY = y;
        // ClassicUO OnMouseButtonDown runs HandleMouseInput before the press.
        HandleMouseInput();
        var hit = HitTest(x, y);
        if ((uint)button < 4) _pressed[button] = hit;
        if (hit != null) {
            // ClassicUO OnMouseButtonDown focuses the enabled visible control before the press.
            if (hit.IsEnabled && hit.IsVisible) {
                if (_lastFocus != hit) {
                    _lastFocus?.OnFocusLost();
                    hit.OnFocusEnter();
                    _lastFocus = hit;
                }
            }
            // ClassicUO OnMouseButtonDown raises the clicked gump before the control sees the press.
            MakeTopMostGump(hit);
            hit.OnMouseDown(x, y, button);
            var gump = GumpOf(hit);
            // ClassicUO MapGump.OnMouseDown runs for the gump and checks MouseOverControl.
            if (gump != null && gump != hit) gump.OnMouseDown(x, y, button);
            if (hit.AcceptKeyboardInput) KeyboardFocusControl = hit;
        }
        else {
            for (var node = Gumps.First; node != null; node = node.Next) {
                var g = node.Value;
                if (g.IsModal && g.ModalClickOutsideAreaClosesThisControl) {
                    g.Dispose();
                    // ClassicUO UIManager.OnMouseButtonDown cancels the double-click after that dispose.
                    Mouse.CancelDoubleClick = true;
                }
            }
        }
        // ClassicUO closes the popup on any button outside it.
        var popup = GetGump<PopupMenuGump>();
        if (popup != null && !popup.IsDisposed && (x < popup.X || y < popup.Y || x >= popup.X + popup.Width || y >= popup.Y + popup.Height))
            popup.Dispose();
        return hit != null;
    }

    /// <summary>ClassicUO UIManager.MakeTopMostGump. Under stays in front of the last under gump. Any other layer moves to the front.</summary>
    public static void MakeTopMostGump(Control control) {
        var gump = GumpOf(control);
        if (gump == null) return;
        for (var start = Gumps.First; start != null; start = start.Next) {
            if (start.Value != gump) continue;
            if (gump.LayerOrder == UILayer.Under) {
                if (start != Gumps.Last) {
                    Gumps.Remove(gump);
                    Gumps.AddBefore(Gumps.Last, start);
                }
            }
            else {
                Gumps.Remove(gump);
                Gumps.AddFirst(start);
            }
            break;
        }
    }

    public static bool OnMouseUp(int button, int x, int y) {
        EndDragControl();
        MouseX = x;
        MouseY = y;
        // ClassicUO OnMouseButtonUp runs HandleMouseInput after the drag ends.
        HandleMouseInput();
        var hit = HitTest(x, y);
        var down = TakePressed(button);
        // ClassicUO OnMouseButtonUp: mouse-up goes to MouseOverControl when the down control is that control, or an item is held. Otherwise it goes to the down control.
        Control up = null;
        if (hit != null) {
            if ((down != null && hit == down) || UOLoginNet.Holding) up = hit;
            else if (down != null && hit != down && !down.IsDisposed) up = down;
        }
        else if (down != null && !down.IsDisposed) up = down;
        if (up != null) {
            up.OnMouseUp(x, y, button);
            var upGump = GumpOf(up);
            // ClassicUO Control.OnMouseUp bubbles to the parent. GameX forwards to the gump.
            if (upGump != null && upGump != up) upGump.OnMouseUp(x, y, button);
        }
        if (button == 3) {
            var gump = GumpOf(hit);
            // ClassicUO closes only when the release is still on the same control. LoginBackground and LoginGump set CanCloseWithRightClick false.
            if (gump != null && !gump.IsDisposed && gump.CanCloseWithRightClick && hit == down) {
                gump.CloseWithRightClick();
                if (_keyboardFocus != null && _keyboardFocus.IsDisposed) _keyboardFocus = null;
                return true;
            }
        }
        else if (button == 1 && down is UseLabel src && src != hit && src.Serial != 0 && !UOLoginNet.HasTarget && !UOLoginNet.Holding) {
            // ClassicUO GameActions.PickUp returns false when the player is dead.
            if (PlayerDead()) return true;
            // A stack opens one split gump when HoldShiftToSplitStack equals Shift, and does not pick the pile up.
            if (UOSettings.GetBool("HoldShiftToSplitStack", false) == GameController.Shift && UOLoginNet.AmountOf(src.Serial) > 1 && Stackable(src.Serial)) {
                if (GetGump<SplitMenuGump>(src.Serial) == null) {
                    var split = new SplitMenuGump(src.Serial);
                    Add(split);
                    // ClassicUO GameActions.PickUp calls AttemptDragControl(gump, true) after Add.
                    AttemptDragControl(split, true);
                }
                return true;
            }
            UOLoginNet.Lift(src.Serial);
            if (UOLoginNet.Holding) {
                // ClassicUO ItemGump.AttemptPickUp stores the relative grab only for a container item.
                if (src.RootParent is ContainerGump bag) bag.NoteRelativeDrag(src);
                else GameCursor.SetHoldOffset(0, 0);
                if (DropHeldOn(hit)) return true;
                return false;
            }
        }
        else if (button == 1 && hit != null && hit == down) {
            if (hit is Button b) b.OnButtonClick(b.ButtonID);
            else if (hit is Checkbox box) box.IsChecked = !box.IsChecked;
            else hit.OnMouseClick(x, y);
        }
        // An already-held release lands on the control under the cursor. LoginScene drops onto the world.
        if (button == 1 && UOLoginNet.Holding && DropHeldOn(hit)) return true;
        return hit != null;
    }

    /// <summary>A drag releases into a bag, onto a paperdoll, or into a trade box. False leaves the hold for the ground.</summary>
    static bool DropHeldOn(Control hit) {
        for (var p = hit; p != null; p = p.Parent) {
            if (p is ContainerGump bag) return bag.DropHeld();
            if (p is PaperdollGump doll) return DropHeldOnPaperdoll(hit, doll);
            if (p is TradingGump trade) return trade.DropHeld(MouseX, MouseY);
        }
        return false;
    }

    // ClassicUO PaperdollGump.OnMouseUp. CanLift or the player doll. A backpack or container drops into that item. A wearable equips an empty layer.
    static bool DropHeldOnPaperdoll(Control hit, PaperdollGump doll) {
        if (!doll.CanLift && doll.ServerSerial != UOLoginNet.PlayerSerial) return false;
        var serial = HitSerial(hit, doll);
        if (serial != 0 && TryHitItem(doll, serial, out var layer, out var graphic) && (layer == 0x15 || TileContainer(graphic))) {
            UOLoginNet.DropHeld(0xFFFF, 0xFFFF, 0, serial);
            Mouse.CancelDoubleClick = true;
            return true;
        }
        if (!LookupHeld(UOLoginNet.HeldSerial, doll.World, out var held) || !TryTile(held, out var data) || !data.IsWearable) return false;
        var wear = data.Quality < 0 || data.Quality > byte.MaxValue ? (byte)0 : (byte)data.Quality;
        if (LayerTaken(doll.ServerSerial, wear)) return false;
        var container = doll.ServerSerial != UOLoginNet.PlayerSerial ? doll.ServerSerial : UOLoginNet.PlayerSerial;
        UOLoginNet.EquipHeld(wear, container);
        Mouse.CancelDoubleClick = true;
        return true;
    }

    static uint HitSerial(Control hit, PaperdollGump doll) {
        if (hit is UseLabel label) return label.Serial;
        if (hit == null || hit == doll) return 0;
        var serial = hit.LocalSerial;
        return serial == 0 || serial == doll.ServerSerial ? 0 : serial;
    }

    static bool TryHitItem(PaperdollGump doll, uint serial, out byte layer, out ushort graphic) {
        layer = 0;
        graphic = 0;
        if (serial == 0) return false;
        UOLoginNet.CopyEquip(doll.ServerSerial, _equip);
        for (var i = 0; i < _equip.Count; i++) {
            if (_equip[i].Serial != serial) continue;
            layer = _equip[i].Layer;
            graphic = (ushort)(_equip[i].Graphic & 0x7FFF);
            return graphic != 0;
        }
        var world = doll.World;
        if (world != null && world.Items.TryGetValue(serial, out var obj) && obj is Item item) {
            layer = item.Layer;
            graphic = (ushort)(item.Graphic & 0x7FFF);
            return graphic != 0;
        }
        return LookupHeld(serial, world, out graphic);
    }

    static bool LayerTaken(uint mobile, byte layer) {
        UOLoginNet.CopyEquip(mobile, _equip);
        // ClassicUO FindItemByLayer misses the lifted item after World.RemoveItem. CopyEquip still returns that row.
        var held = UOLoginNet.HeldSerial;
        for (var i = 0; i < _equip.Count; i++)
            if (_equip[i].Layer == layer && _equip[i].Serial != 0 && _equip[i].Serial != held) return true;
        return false;
    }

    // World.Items first, then the contained and worn rows GameCursor.Lookup walks.
    static bool LookupHeld(uint serial, World world, out ushort graphic) {
        graphic = 0;
        if (serial == 0) return false;
        if (world != null && world.Items.TryGetValue(serial, out var obj) && obj is Item item) {
            graphic = (ushort)(item.Graphic & 0x7FFF);
            return graphic != 0;
        }
        if (InContents(serial, world, out graphic)) return true;
        return InEquip(serial, world, out graphic);
    }

    static bool InContents(uint serial, World world, out ushort graphic) {
        graphic = 0;
        _bags.Clear();
        _seen.Clear();
        for (var n = Gumps.First; n != null; n = n.Next)
            if (!n.Value.IsDisposed && n.Value is ContainerGump bag) Seed(bag.ServerSerial);
        Seed(UOLoginNet.PlayerBackpack);
        SeedWorn(UOLoginNet.PlayerSerial);
        if (world != null)
            foreach (var kv in world.Mobiles) SeedWorn(kv.Key);
        for (var n = Gumps.First; n != null; n = n.Next)
            if (!n.Value.IsDisposed && n.Value is PaperdollGump doll) SeedWorn(doll.ServerSerial);
        if (world != null)
            foreach (var kv in world.Items) Seed(kv.Key);
        for (var i = 0; i < _bags.Count; i++) {
            UOLoginNet.CopyContents(_bags[i], _rows);
            foreach (var it in _rows) {
                if (it.Serial == serial) {
                    graphic = (ushort)(it.Graphic & 0x7FFF);
                    return graphic != 0;
                }
                Seed(it.Serial);
            }
        }
        return false;
    }

    static bool InEquip(uint serial, World world, out ushort graphic) {
        graphic = 0;
        if (MatchEquip(UOLoginNet.PlayerSerial, serial, out graphic)) return true;
        if (world != null)
            foreach (var kv in world.Mobiles)
                if (kv.Key != UOLoginNet.PlayerSerial && MatchEquip(kv.Key, serial, out graphic)) return true;
        for (var n = Gumps.First; n != null; n = n.Next)
            if (!n.Value.IsDisposed && n.Value is PaperdollGump doll && MatchEquip(doll.ServerSerial, serial, out graphic))
                return true;
        return false;
    }

    static bool MatchEquip(uint parent, uint serial, out ushort graphic) {
        graphic = 0;
        if (parent == 0) return false;
        UOLoginNet.CopyEquip(parent, _equip);
        foreach (var e in _equip)
            if (e.Serial == serial) {
                graphic = (ushort)(e.Graphic & 0x7FFF);
                return graphic != 0;
            }
        return false;
    }

    static void SeedWorn(uint parent) {
        if (parent == 0) return;
        UOLoginNet.CopyEquip(parent, _equip);
        for (var i = 0; i < _equip.Count; i++) Seed(_equip[i].Serial);
    }

    static void Seed(uint id) {
        if (id == 0 || !_seen.Add(id)) return;
        _bags.Add(id);
    }

    static bool TileContainer(ushort graphic) => TryTile(graphic, out var data) && data.IsContainer;

    /// <summary>ClassicUO Mobile.IsDead. Ghost graphics, or the 0xBF dead flag.</summary>
    static bool PlayerDead() {
        var body = UOLoginNet.PlayerBody;
        if (body == 0x0192 || body == 0x0193 || body == 0x025F || body == 0x0260 || body == 0x02B6 || body == 0x02B7) return true;
        return UOLoginNet.IsDead(UOLoginNet.PlayerSerial);
    }

    /// <summary>ClassicUO ItemData.IsStackable. A missing tile row keeps the split, matching ContainerGump.Stackable.</summary>
    static bool Stackable(uint serial) {
        World world = null;
        for (var n = Gumps.First; n != null; n = n.Next)
            if (!n.Value.IsDisposed && n.Value.World != null) { world = n.Value.World; break; }
        if (!LookupHeld(serial, world, out var graphic)) return true;
        return !TryTile(graphic, out var data) || data.IsGeneric;
    }

    static bool TryTile(ushort graphic, out Binary_TileData.ItemData data) {
        var tiles = Tiles();
        graphic = (ushort)(graphic & 0x7FFF);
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

    public static bool OnMouseDoubleClick(int button, int x, int y) {
        MouseX = x;
        MouseY = y;
        // ClassicUO OnMouseDoubleClick runs HandleMouseInput before the control.
        HandleMouseInput();
        var hit = HitTest(x, y);
        if (hit == null) return false;
        // ClassicUO UIManager.OnMouseDoubleClick invokes the control for any button. Control bubbles to the parent.
        var handled = hit.OnMouseDoubleClick(x, y, button);
        // ClassicUO clears the delayed click only when a left double-click was handled.
        if (handled && button == 1) GumpOf(hit)?.World?.DelayedObjectClickManager.Clear();
        return handled;
    }

    public static Control LastControlMouseDown(int button) => (uint)button < 4 ? _pressed[button] : null;

    public static void OnMouseDragging() {
        // ClassicUO OnMouseDragging runs HandleMouseInput first.
        HandleMouseInput();
        // ClassicUO OnMouseDragging. HoldAltToMoveGumps is off, or Alt is held.
        if (_pressed[1] != null && (!UOSettings.GetBool("HoldAltToMoveGumps", false) || GameController.Alt))
            AttemptDragControl(_pressed[1], true);
        if (_isDraggingControl) DoDragControl();
    }

    public static void OnMouseWheel(bool up) {
        var hit = MouseOverControl;
        if (hit != null && hit.AcceptMouseInput) hit.OnMouseWheel(up);
    }

    // ClassicUO AttemptDragControl. Holding refuses the drag. GameX does not store IsFixedPosition.
    public static void AttemptDragControl(Control control, bool attemptAlwaysSuccessful = false) {
        if ((_isDraggingControl && !attemptAlwaysSuccessful) || UOLoginNet.Holding) return;
        var dragTarget = control;
        if (!dragTarget.CanMove) return;
        while (dragTarget.Parent != null) dragTarget = dragTarget.Parent;
        if (!dragTarget.CanMove) return;
        if (attemptAlwaysSuccessful || !_isDraggingControl) {
            DraggingControl = dragTarget;
            _dragOrigin = Mouse.LClickPosition;
            _pressed[1] = _pressed[2] = _pressed[3] = null;
        }
        var delta = Mouse.Position - _dragOrigin;
        if (attemptAlwaysSuccessful || delta.X != 0 || delta.Y != 0) _isDraggingControl = true;
    }

    static void DoDragControl() {
        if (DraggingControl == null) return;
        var delta = Mouse.Position - _dragOrigin;
        DraggingControl.X += delta.X;
        DraggingControl.Y += delta.Y;
        _dragOrigin = Mouse.Position;
    }

    /// <summary>ClassicUO UIManager.SavePosition. The key is the container serial.</summary>
    public static void SavePosition(uint serverSerial, int x, int y) {
        _gumpPositionCache[serverSerial] = new Mouse.Point { X = x, Y = y };
    }

    /// <summary>ClassicUO UIManager.RemovePosition. OpenContainer drops the cached point after the gump is added.</summary>
    public static bool RemovePosition(uint serverSerial) => _gumpPositionCache.Remove(serverSerial);

    /// <summary>ClassicUO UIManager.GetGumpCachePosition. A hit places the container and skips the override.</summary>
    public static bool GetGumpCachePosition(uint id, out int x, out int y) {
        if (_gumpPositionCache.TryGetValue(id, out var pos)) {
            x = pos.X;
            y = pos.Y;
            return true;
        }
        x = y = 0;
        return false;
    }

    static void EndDragControl() {
        if (_isDraggingControl) DoDragControl();
        // ClassicUO ContainerGump.OnDragEnd writes the gump center, then calls base.OnDragEnd.
        if (DraggingControl is ContainerGump bag
            && UOSettings.GetBool("OverrideContainerLocation", false)
            && UOSettings.GetInt("OverrideContainerLocationSetting", 0) >= 2)
            UOSettings.Set("OverrideContainerLocationPosition", $"{bag.X + (bag.Width >> 1)},{bag.Y + (bag.Height >> 1)}");
        // ClassicUO UIManager.EndDragControl calls InvokeDragEnd, which runs Gump.OnDragEnd.
        if (DraggingControl is Gump gump) gump.OnDragEnd();
        // ClassicUO TopBarGump.OnDragEnd writes TopbarGumpPosition after base.OnDragEnd.
        if (DraggingControl is TopBarGump bar) bar.SavePosition();
        DraggingControl = null;
        _isDraggingControl = false;
    }

    /// <summary>SDL keycode. Escape does not close the process.</summary>
    public static bool OnKeyDown(int key, int mod) {
        if (key == 27) return false;
        // ClassicUO GameController sends the key to KeyboardFocusControl. StbTextBox.OnKeyDown is that path.
        if (KeyboardFocusControl is StbTextBox stb && stb.AcceptKeyboardInput) {
            stb.OnKeyDown(key, mod);
            if ((mod & 0x00C0) != 0) return true;
            return key == 8 || key == 9 || key == 13 || key == 127
                || key == 1073741897 || key == 1073741898 || key == 1073741901
                || key == 1073741903 || key == 1073741904 || key == 1073741905 || key == 1073741906
                || key == 1073741912;
        }
        if (KeyboardFocusControl is not TextBox box || !box.AcceptKeyboardInput) return false;
        switch (key) {
            case 8: // backspace
                if (box.Text.Length > 0) box.Text = box.Text[..^1];
                return true;
            case 13: // return
                box.Parent?.OnKeyboardReturn(0, box.Text);
                return true;
            case 9: // tab
                FocusNextTextBox(box);
                return true;
            default:
                return false;
        }
    }

    public static bool OnKeyUp(int key, int mod) {
        if (KeyboardFocusControl != null) return KeyboardFocusControl.OnKeyUp(key, mod);
        return false;
    }

    public static void OnTextInput(string text) {
        if (string.IsNullOrEmpty(text)) return;
        if (KeyboardFocusControl is StbTextBox stb && stb.AcceptKeyboardInput) {
            stb.OnTextInput(text);
            return;
        }
        if (KeyboardFocusControl is not TextBox box || !box.AcceptKeyboardInput) return;
        foreach (var ch in text) {
            if (char.IsControl(ch)) continue;
            if (box.MaxLength >= 0 && box.Text.Length >= box.MaxLength) break;
            box.Text += ch;
        }
    }

    static int DrawLayer(UILayer layer) {
        var n = 0;
        for (var node = Gumps.Last; node != null; node = node.Previous) {
            var g = node.Value;
            if (g.LayerOrder != layer || g.IsDisposed || !g.IsVisible) continue;
            if (g.Draw(g.X, g.Y)) n++;
        }
        return n;
    }

    // Front to back is Draw reversed: Over, Default, Under, each list from First.
    // ClassicUO HitTest: parent bounds, then this control, then children in list order.
    static Control HitTest(int x, int y) {
        var hit = HitLayer(UILayer.Over, x, y);
        if (hit != null) return hit;
        hit = HitLayer(UILayer.Default, x, y);
        if (hit != null) return hit;
        return HitLayer(UILayer.Under, x, y);
    }

    static bool IsModalControlOpen() {
        for (var node = Gumps.First; node != null; node = node.Next)
            if (node.Value.IsModal) return true;
        return false;
    }

    // ClassicUO UIManager.HandleMouseInput. Exit the old control, then enter the new one, including each root when the root changes.
    static void HandleMouseInput() {
        var gump = HitTest(MouseX, MouseY);
        if (_mouseOver != null && gump != _mouseOver) {
            if (!_mouseOver.IsDisposed) _mouseOver.OnMouseExit(MouseX, MouseY);
            var oldRoot = _mouseOver.RootParent;
            if (oldRoot != null && (gump == null || gump.RootParent != oldRoot) && !oldRoot.IsDisposed)
                oldRoot.OnMouseExit(MouseX, MouseY);
        }
        if (gump != null && gump != _mouseOver) {
            gump.OnMouseEnter(MouseX, MouseY);
            var root = gump.RootParent;
            if (root != null && (_mouseOver == null || root != _mouseOver.RootParent))
                root.OnMouseEnter(MouseX, MouseY);
        }
        _mouseOver = gump;
    }

    static Control HitLayer(UILayer layer, int x, int y) {
        var modal = IsModalControlOpen();
        for (var node = Gumps.First; node != null; node = node.Next) {
            var g = node.Value;
            if (g.LayerOrder != layer || g.IsDisposed || !g.IsVisible) continue;
            // ClassicUO GetMouseOverControl skips every non-modal gump while a modal gump is open.
            if (modal && !g.IsModal) continue;
            var hit = Hit(g, g.X, g.Y, x, y);
            if (hit != null) return hit;
        }
        return null;
    }

    static Control Hit(Control c, int sx, int sy, int x, int y) => Hit(c, sx, sy, x, y, null);

    static Control Hit(Control c, int sx, int sy, int x, int y, Control res) {
        if (c.IsDisposed || !c.IsVisible || !c.IsEnabled) return res;
        if (x < sx || y < sy || x >= sx + c.Width || y >= sy + c.Height) return res;
        // ClassicUO HitTest walks children only after Contains. Coordinates stay screen; Contains gets local.
        if (!c.Contains(x - sx, y - sy)) return res;
        if (c.AcceptMouseInput && (res == null || res.Priority >= c.Priority))
            res = c;
        var children = c.Children;
        var scrollY = c is ScrollArea area ? -area.ScrollValue + area.ScissorRectangle.Y : 0;
        for (var i = 0; i < children.Count; i++) {
            var child = children[i];
            if (child.Page != 0 && child.Page != c.ActivePage) continue;
            var childY = sy + child.Y;
            if (i > 0) childY += scrollY;
            res = Hit(child, sx + child.X, childY, x, y, res);
        }
        return res;
    }

    static Control TakePressed(int button) {
        if ((uint)button > 3) return null;
        var c = _pressed[button];
        _pressed[button] = null;
        return c;
    }

    static Gump GumpOf(Control c) {
        for (var p = c; p != null; p = p.Parent)
            if (p is Gump g) return g;
        return null;
    }

    static void FocusNextTextBox(TextBox current) {
        var gump = GumpOf(current);
        if (gump == null) return;
        var boxes = new List<TextBox>();
        CollectTextBoxes(gump, boxes);
        var n = boxes.Count;
        if (n == 0) return;
        var i = boxes.IndexOf(current);
        KeyboardFocusControl = boxes[(i + 1) % n];
    }

    static void CollectTextBoxes(Control c, List<TextBox> boxes) {
        if (c.IsDisposed || !c.IsVisible) return;
        if (c is TextBox box && box.AcceptKeyboardInput) boxes.Add(box);
        var children = c.Children;
        for (var i = 0; i < children.Count; i++) {
            var child = children[i];
            if (child.Page != 0 && child.Page != c.ActivePage) continue;
            CollectTextBoxes(child, boxes);
        }
    }
}
