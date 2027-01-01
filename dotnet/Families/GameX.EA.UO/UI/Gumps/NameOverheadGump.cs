// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;
using System.IO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO NameOverheadGump. One plate per serial. LocalSerial is that serial and ServerSerial stays 0.
/// The plate is a solid pixel, not a gump graphic: ClassicUO uses AlphaBlendControl. BGRA1555 has no
/// partial alpha, so the 0.7 fill stays opaque. The fill hue is the same as the text: a mobile is
/// Notoriety.GetHue and an item is 0x0481. Text is clipped to 100 pixels.
/// The hit bar is drawn when NameOverheadShowHpBar is on and a status has HitsMax.
/// A mobile plate uses ClassicUO GetAnimationDimensions of group 0, direction 0, frame 0.
/// An item plate uses ClassicUO GetRealArtBounds Height >> 1. A scan with no opaque pixel keeps the 36-pixel fallback.
/// An item name is the property text, otherwise the tiledata name with ClassicUO plural and capital words, otherwise cliloc 1020000 plus the graphic.
/// A mobile plate locks its place while the pointer stays on it.
/// A right-click closes that serial until the handles turn off. 0xD6 is not requested.
/// A mobile drag opens MobileHealthGump, or HealthBarGumpCustom when CustomBarsToggled is on. A damageable item drag opens that same bar. Any other item drag lifts that serial the same way LoginScene.PickUpWorld does.
/// </summary>
public class NameOverheadGump : Gump {
    const int PlateW = 104;
    const int PlateH = 22;
    const int BarH = 3;
    const int TextW = 100;
    const byte Font = 1;
    const int Above = 36;
    const int FillKey = 0x57410001;
    const int BlackKey = 0x57410002;
    const int GreenKey = 0x57410003;
    const int YellowGreenKey = 0x57410004;
    const int YellowKey = 0x57410005;
    const int RedKey = 0x57410006;

    // r = g = b = 4, opaque. Stand-in for AlphaBlendControl(0.7).
    static readonly byte[] Dark = { 0x84, 0x90 };
    static readonly byte[] Black = { 0x00, 0x80 };
    static readonly byte[] Green = { 0xE0, 0x83 };
    static readonly byte[] YellowGreen = { 0xE0, 0xC3 };
    static readonly byte[] Yellow = { 0xE0, 0xFF };
    static readonly byte[] Red = { 0x00, 0xFC };

    static readonly List<UOMobileState> Mobiles = new List<UOMobileState>();
    static readonly List<UOItemState> Items = new List<UOItemState>();
    static readonly List<UOEquipState> Equip = new List<UOEquipState>();
    static readonly List<NameOverheadGump> Live = new List<NameOverheadGump>();
    static readonly HashSet<uint> Want = new HashSet<uint>();
    static readonly HashSet<uint> Closed = new HashSet<uint>();
    static int _copiedTick = int.MinValue;
    static int _syncTick = int.MinValue;
    static Binary_TileData.ItemData[] _tiles;
    static bool _tilesMiss;

    string _text = "";
    ushort _hue;
    int _hp;
    int _ax, _ay, _az;
    int _adir;
    bool _showHp;
    Mouse.Point _lastLeftMousePositionDown;
    bool _leftMouseIsDown;
    bool _positionLocked;
    int _lockX, _lockY;

    public NameOverheadGump(World world, uint serial) : base(world, serial, 0) {
        CanMove = false;
        AcceptMouseInput = true;
        CanCloseWithRightClick = true;
        WantUpdateSize = false;
        LayerOrder = UILayer.Over;
        Width = PlateW;
        Height = PlateH;
        if (!Alive()) Dispose();
        else SetTooltip(serial);
    }

    /// <summary>Plates for every allowed mobile and item while the handler is open or Stay Active is on.</summary>
    public static void Sync(World world) {
        if (world == null) return;
        var tick = Environment.TickCount;
        if (tick == _syncTick) return;
        _syncTick = tick;
        if (!NameOverHeadHandlerGump.Showing()) {
            Closed.Clear();
            Collect();
            for (var i = 0; i < Live.Count; i++) Live[i].Dispose();
            return;
        }
        var mgr = NameOverHeadHandlerGump.Manager(world);
        Copy();
        Want.Clear();
        for (var i = 0; i < Mobiles.Count; i++) {
            var m = Mobiles[i];
            if (m.Serial == 0 || Closed.Contains(m.Serial)) continue;
            if (!mgr.IsAllowed(m.Serial, (NotorietyFlag)m.Notoriety)) continue;
            Want.Add(m.Serial);
        }
        for (var i = 0; i < Items.Count; i++) {
            var it = Items[i];
            if (it.Serial == 0 || Closed.Contains(it.Serial)) continue;
            // IsAllowed treats every item as Items. A corpse is not a separate check.
            if (!mgr.IsAllowed(it.Serial, NotorietyFlag.Unknown)) continue;
            // ClassicUO UpdateObjectHandles: corpse, or a non-multi that is unlocked or a locked container.
            var corpse = it.Graphic == 0x2006;
            var multi = it.Graphic >= 0x4000 || UOLoginNet.IsMulti(it.Serial);
            var locked = false;
            var container = false;
            var tiles = TargetTiles();
            var shown = (ushort)(it.Graphic & 0x7FFF);
            if (tiles != null && shown < tiles.Length) {
                var data = tiles[shown];
                locked = (it.Flags & 0x20) == 0 && data.Weight > 90;
                container = data.IsContainer;
            }
            if (!(corpse || (!multi && (!locked || locked && container)))) continue;
            Want.Add(it.Serial);
        }
        Collect();
        for (var i = 0; i < Live.Count; i++)
            if (!Want.Contains(Live[i].LocalSerial)) Live[i].Dispose();
        foreach (var serial in Want) {
            var found = false;
            for (var i = 0; i < Live.Count; i++) {
                if (Live[i].IsDisposed || Live[i].LocalSerial != serial) continue;
                found = true;
                break;
            }
            if (!found) {
                UIManager.Add(new NameOverheadGump(world, serial), false);
                // ClassicUO Entity.Update: object handles open on a mobile send Send_NameRequest.
                if (UOLoginNet.IsMobile(serial))
                    UOLoginNet.Send(OutgoingPackets.Send_NameRequest(serial));
            }
        }
    }

    internal static bool ShowingPlate(uint serial) {
        for (var i = 0; i < Live.Count; i++)
            if (!Live[i].IsDisposed && Live[i].LocalSerial == serial) return true;
        return false;
    }

    public override void Update() {
        if (IsDisposed) return;
        Sync(World);
        if (IsDisposed) return;
        if (!Alive()) {
            Dispose();
            return;
        }
        IsVisible = SetName();
        // ClassicUO Update writes the notoriety or item hue onto the AlphaBlendControl background. _hue is that hue.
        // ClassicUO OnMouseOver locks a mobile plate. OnMouseExit clears the lock. GameX has no OnMouseOver, so Update uses MouseOverControl.
        var over = UIManager.MouseOverControl == this;
        if (!over) _positionLocked = false;
        if (IsVisible) Place();
        if (IsVisible && over && !_positionLocked && UOLoginNet.IsMobile(LocalSerial)) {
            // ClassicUO stores the live screen point before Camera.WorldToScreen. Place already subtracted peek.
            WorldGump.PeekOffset(out var lockPeekX, out var lockPeekY);
            _lockX = X + (Width >> 1) + lockPeekX;
            _lockY = Y + (Height >> 1) + lockPeekY;
            _positionLocked = true;
        }
        if (IsVisible && OutsideView()) IsVisible = false;
        if (_leftMouseIsDown && Mouse.LButtonPressed && UIManager.MouseOverControl == this) DoDrag();
        base.Update();
    }

    public override bool Draw(int x, int y) {
        if (IsDisposed || !IsVisible) return false;
        if (!SetName()) return false;
        var sink = GumpArt.Sink;
        // ClassicUO AlphaBlendControl(0.7). Hue uses the same minus-one ramp. Shade 4 is the opaque stand-in.
        sink?.DrawRaw(unchecked(FillKey + _hue), x, y, Width, Height, FillPx(_hue), 1, 1);
        var last = World != null && World.TargetManager.LastTargetInfo.Serial == LocalSerial;
        var borderKey = last ? RedKey : BlackKey;
        var border = last ? Red : Black;
        sink?.DrawRaw(borderKey, x - 1, y - 1, Width + 2, 1, border, 1, 1);
        sink?.DrawRaw(borderKey, x - 1, y + Height, Width + 2, 1, border, 1, 1);
        sink?.DrawRaw(borderKey, x - 1, y, 1, Height, border, 1, 1);
        sink?.DrawRaw(borderKey, x + Width, y, 1, Height, border, 1, 1);
        var tw = sink?.MeasureText(_text, Font) ?? _text.Length * 6;
        var tx = x + 2 + Math.Max(0, Width - tw - 4) / 2;
        sink?.DrawText(tx, y + 2, _text, _hue, Font);
        if (_showHp) {
            var by = y + Height - BarH;
            sink?.DrawRaw(BlackKey, x, by, Width, BarH, Black, 1, 1);
            var fill = Width * _hp / 100;
            if (fill > 0) {
                HpPixels(out var key, out var px);
                sink?.DrawRaw(key, x, by, fill, BarH, px, 1, 1);
            }
        }
        return true;
    }

    public override void OnMouseDown(int x, int y, int button) {
        if (button == (int)MouseButtonType.Left) {
            _lastLeftMousePositionDown = Mouse.Position;
            _leftMouseIsDown = true;
        }
        base.OnMouseDown(x, y, button);
    }

    public override void OnMouseUp(int x, int y, int button) {
        if (button == (int)MouseButtonType.Left) _leftMouseIsDown = false;
        base.OnMouseUp(x, y, button);
    }

    void DoDrag() {
        var delta = Mouse.Position - _lastLeftMousePositionDown;
        if (Math.Abs(delta.X) <= 0 && Math.Abs(delta.Y) <= 0) return;
        _leftMouseIsDown = false;
        _positionLocked = false;
        if (!UOLoginNet.IsMobile(LocalSerial) && !UOLoginNet.IsDamageable(LocalSerial)) {
            // ClassicUO NameOverheadGump.DoDrag: GameActions.PickUp(World, LocalSerial, 0, 0). LoginScene.PickUpWorld is the world drag lift.
            if (PlayerDead() || UOLoginNet.Holding) return;
            if (!UOLoginNet.HasItem(LocalSerial) || UOLoginNet.IsMulti(LocalSerial)) return;
            ushort graphic = 0;
            var onGround = UOLoginNet.TryGroundItem(LocalSerial, out var ground);
            if (onGround) graphic = (ushort)(ground.Graphic & 0x7FFF);
            else if (World != null && World.Items.TryGetValue(LocalSerial, out var raw) && raw is Item item) graphic = (ushort)(item.Graphic & 0x7FFF);
            var tiles = TargetTiles();
            if (onGround) {
                var weight = tiles != null && graphic < tiles.Length ? tiles[graphic].Weight : 0;
                if ((ground.Flags & 0x20) == 0 && weight > 90) return;
                if (Math.Max(Math.Abs(ground.X - UOLoginNet.RangeX), Math.Abs(ground.Y - UOLoginNet.RangeY)) > 3) return;
            }
            var generic = tiles != null && graphic < tiles.Length && tiles[graphic].IsGeneric;
            if (UOSettings.GetBool("HoldShiftToSplitStack", false) == GameController.Shift && UOLoginNet.AmountOf(LocalSerial) > 1 && generic) {
                if (UIManager.GetGump<SplitMenuGump>(LocalSerial) != null) return;
                var split = new SplitMenuGump(LocalSerial);
                UIManager.Add(split);
                // ClassicUO GameActions.PickUp calls AttemptDragControl(gump, true) after Add.
                UIManager.AttemptDragControl(split, true);
                return;
            }
            UOLoginNet.Lift(LocalSerial);
            return;
        }
        // ClassicUO UIManager.IsDragging. GameX has no public IsDragging; DraggingControl is the open drag.
        if (UIManager.DraggingControl != null) return;
        UIManager.GetGump<MobileHealthGump>(LocalSerial)?.Dispose();
        UIManager.GetGump<HealthBarGumpCustom>(LocalSerial)?.Dispose();
        if (LocalSerial == UOLoginNet.PlayerSerial && UOSettings.GetBool("StatusGumpBarMutuallyExclusive", true))
            StatusGumpOld.FindOpen()?.Dispose();
        Gump bar;
        if (UOSettings.GetBool("CustomBarsToggled", false)) {
            bar = new HealthBarGumpCustom(World, LocalSerial);
            bar.X = Mouse.Position.X - (bar.Width >> 1);
            bar.Y = Mouse.Position.Y - (bar.Height >> 1);
        }
        else {
            bar = new MobileHealthGump(World, LocalSerial);
            bar.X = Mouse.LClickPosition.X - (bar.Width >> 1);
            bar.Y = Mouse.LClickPosition.Y - (bar.Height >> 1);
        }
        UIManager.Add(bar);
        UIManager.AttemptDragControl(bar, true);
    }

    /// <summary>ClassicUO Mobile.IsDead. Ghost graphics, or the 0xBF dead flag.</summary>
    static bool PlayerDead() {
        var body = UOLoginNet.PlayerBody;
        if (body == 0x0192 || body == 0x0193 || body == 0x025F || body == 0x0260 || body == 0x02B6 || body == 0x02B7) return true;
        return UOLoginNet.IsDead(UOLoginNet.PlayerSerial);
    }

    public override void OnMouseClick(int x, int y) {
        if (LocalSerial == 0) return;
        // ClassicUO OnMouseUp returns when the left drag moved, unless an item is held.
        if (!UOLoginNet.Holding) {
            var off = Mouse.LDragOffset;
            var ax = off.X < 0 ? -off.X : off.X;
            var ay = off.Y < 0 ? -off.Y : off.Y;
            if ((ax > ay ? ax : ay) >= 1) {
                _positionLocked = false;
                return;
            }
        }
        if (World.TargetManager.IsTargeting) {
            if (!Read(out _, out var graphic, out _)) return;
            switch (World.TargetManager.TargetingState) {
                case CursorTarget.Position:
                case CursorTarget.Object:
                case CursorTarget.Grab:
                case CursorTarget.SetGrabBag:
                case CursorTarget.CallbackTarget:
                    World.TargetManager.Target(LocalSerial, graphic, _ax, _ay, (sbyte)_az);
                    Mouse.LastLeftButtonClickTime = 0;
                    return;
                case CursorTarget.SetTargetClientSide:
                    World.TargetManager.Target(LocalSerial, graphic, _ax, _ay, (sbyte)_az);
                    Mouse.LastLeftButtonClickTime = 0;
                    object obj = null;
                    if (World.Mobiles.TryGetValue(LocalSerial, out var mob)) obj = mob;
                    else if (World.Items.TryGetValue(LocalSerial, out var it)) obj = it;
                    if (obj != null) UIManager.Add(new InspectorGump(World, obj));
                    return;
                case CursorTarget.HueCommandTarget:
                    World.CommandManager.OnHueTarget(LocalSerial);
                    return;
            }
            return;
        }
        if (UOLoginNet.Holding) {
            if (!Read(out var mobile, out var graphic, out _)) return;
            uint drop_container = 0xFFFFFFFF;
            var can_drop = false;
            var dropX = 0;
            var dropY = 0;
            var dropZ = 0;
            can_drop = Math.Max(Math.Abs(_ax - UOLoginNet.RangeX), Math.Abs(_ay - UOLoginNet.RangeY)) <= 3;
            if (can_drop) {
                if (mobile) {
                    dropX = 0xFFFF;
                    dropY = 0xFFFF;
                    dropZ = 0;
                    drop_container = LocalSerial;
                }
                else {
                    var tiles = TargetTiles();
                    var shown = (ushort)(graphic & 0x7FFF);
                    if (tiles != null && shown < tiles.Length) {
                        var data = tiles[shown];
                        if (data.IsContainer) {
                            dropX = 0xFFFF;
                            dropY = 0xFFFF;
                            dropZ = 0;
                            drop_container = LocalSerial;
                        }
                        else if (data.IsSurface || data.IsGeneric && TryHeldGraphic(out var heldGraphic) && Displayed(graphic, UOLoginNet.AmountOf(LocalSerial)) == heldGraphic) {
                            dropX = _ax;
                            dropY = _ay;
                            dropZ = _az;
                            if (data.IsSurface) dropZ += data.Height == 0xFF ? 0 : data.Height;
                            else drop_container = LocalSerial;
                        }
                    }
                }
            }
            else GameController.PlaySound(0x0051);
            if (can_drop) {
                if (drop_container == 0xFFFFFFFF && dropX == 0 && dropY == 0) can_drop = false;
                if (can_drop) UOLoginNet.DropHeld(dropX, dropY, dropZ, drop_container);
            }
            return;
        }
        if (UOLoginNet.HasTarget) {
            UOLoginNet.TargetSerial(LocalSerial);
            return;
        }
        if (World != null && !World.DelayedObjectClickManager.IsEnabled)
            World.DelayedObjectClickManager.Set(LocalSerial, Mouse.Position.X, Mouse.Position.Y, Time.Ticks + Mouse.MOUSE_DELAY_DOUBLE_CLICK);
    }

    public override bool OnMouseDoubleClick(int x, int y, int button) {
        if (button != 1) return false;
        if (LocalSerial == 0) return true;
        if (UOLoginNet.HasTarget || UOLoginNet.TargetedJustNow) {
            if (UOLoginNet.HasTarget) UOLoginNet.TargetSerial(LocalSerial);
            return true;
        }
        if (UOLoginNet.IsMobile(LocalSerial) && UOLoginNet.InWarMode) {
            // ClassicUO GameActions.Attack. The question returns before LastAttack is stored.
            if (UOSettings.GetBool("EnabledCriminalActionQuery", true)
                && LocalSerial != UOLoginNet.PlayerSerial
                && UOLoginNet.HasMobile(LocalSerial)
                && ((NotorietyFlag)UOLoginNet.Notoriety == NotorietyFlag.Innocent || (NotorietyFlag)UOLoginNet.Notoriety == NotorietyFlag.Ally)
                && (NotorietyFlag)UOLoginNet.MobileNotoriety(LocalSerial) == NotorietyFlag.Innocent) {
                UIManager.Add(new QuestionGump(World, "This may flag\nyou criminal!", s => {
                    if (s) UOLoginNet.Attack(LocalSerial);
                }));
            }
            else {
                World.TargetManager.NewTargetSystemSerial = LocalSerial;
                World.TargetManager.LastAttack = LocalSerial;
                UOLoginNet.Attack(LocalSerial);
            }
        }
        else {
            if (SerialHelper.IsItem(LocalSerial) && World.Items.TryGetValue(LocalSerial, out var corpseRaw) && corpseRaw is Item corpse && corpse.IsCorpse)
                World.ManualOpenedCorpses.Add(LocalSerial);
            UOLoginNet.Use(LocalSerial);
            World.Macros.NoteLastObject(LocalSerial);
            ushort body = 0;
            if (World.Mobiles.TryGetValue(LocalSerial, out var humanRaw) && humanRaw is Mobile human) body = human.Body;
            else if (LocalSerial == UOLoginNet.PlayerSerial) body = UOLoginNet.PlayerBody;
            if (SerialHelper.IsMobile(LocalSerial) && MacroManager.Human(body))
                World.TargetManager.NewTargetSystemSerial = LocalSerial;
        }
        return true;
    }

    public override void CloseWithRightClick() {
        if (!CanCloseWithRightClick || IsDisposed) return;
        Closed.Add(LocalSerial);
        base.CloseWithRightClick();
    }

    bool SetName() {
        if (!Read(out var mobile, out var graphic, out var noto)) return false;
        string t;
        if (mobile) {
            t = UOLoginNet.NameOf(LocalSerial);
            if (string.IsNullOrEmpty(t)) return false;
            _hue = Notoriety.GetHue(noto);
        }
        else {
            _hue = 0x0481;
            if (UOLoginNet.TryProperties(LocalSerial, out var prop, out _) && !string.IsNullOrEmpty(prop)) t = prop;
            else {
                // ClassicUO SetName when OPL has no name. The tiledata name is pluralized, otherwise cliloc 1020000 plus the graphic.
                t = "";
                var amount = UOLoginNet.AmountOf(LocalSerial);
                if (graphic != 0x2006 && amount > 1) t = amount + " ";
                var shown = (ushort)(graphic & 0x7FFF);
                var tiles = TargetTiles();
                var tileName = tiles != null && shown < tiles.Length ? tiles[shown].Name : "";
                if (string.IsNullOrEmpty(tileName)) {
                    var id = 1020000 + shown;
                    var cliloc = UOGamePackets.ClilocText(id);
                    if (string.IsNullOrEmpty(cliloc) || cliloc == "#" + id || cliloc.StartsWith("MegaCliloc: missing " + id)) cliloc = t;
                    t += CapitalizeAllWords(cliloc);
                }
                else t += CapitalizeAllWords(Plural(tileName, amount > 1));
            }
            if (string.IsNullOrEmpty(t)) return false;
        }
        _text = Fit(t, TextW);
        Width = PlateW;
        _showHp = false;
        _hp = 0;
        if (mobile && UOSettings.GetBool("NameOverheadShowHpBar", true) && UOLoginNet.TryStatus(LocalSerial, out var st) && st.HitsMax > 0) {
            _showHp = true;
            _hp = st.Hits * 100 / st.HitsMax;
            if (_hp > 100) _hp = 100;
            if (_hp < 0) _hp = 0;
        }
        Height = PlateH + (_showHp ? BarH + 1 : 0);
        WantUpdateSize = false;
        return true;
    }

    void Place() {
        if (!Read(out var mobile, out var graphic, out _)) return;
        var dx = _ax - UOLoginNet.PlayerX;
        var dy = _ay - UOLoginNet.PlayerY;
        var dz = _az - UOLoginNet.PlayerZ;
        WorldGump.ViewCenter(out var cx, out var cy);
        var sx = cx + (dx - dy) * 22;
        var sy = cy + (dx + dy) * 22 - dz * 4;
        // BoatMovingManager.TryOffset is the stored boat slide. WalkSlide is the walk offset AddBody already applies.
        if (mobile) {
            var sox = 0;
            var soy = 0;
            var worldGump = UIManager.GetGump<WorldGump>();
            if (worldGump != null) worldGump.WalkSlide(LocalSerial, _adir, _ax, _ay, out sox, out soy);
            sx += sox;
            sy += soy;
        }
        if (World != null) {
            World.BoatMovingManager.TryOffset(LocalSerial, out var box, out var boy, out var boz);
            sx += box;
            sy += boy - boz;
        }
        WorldGump.PeekOffset(out var peekX, out var peekY);
        if (mobile) {
            // ClassicUO NameOverheadGump.AddToRenderLists. GameX sx/sy are RealScreen + 22 at zoom 1 and Offset 0.
            // GetAnimationDimensions dir 0 remaps to anim slot 3. GameX direction 3 is that slot. Mirror does not change height or centerY.
            if (_positionLocked) {
                X = _lockX - (Width >> 1) - peekX;
                Y = _lockY - (Height >> 1) - peekY;
                return;
            }
            var mounted = Mounted();
            var height = mounted ? 100 : 60;
            var centerY = 0;
            var assets = UltimaOnline.Current?.Assets;
            var body = AnimGraphic(graphic);
            if (assets != null && assets.TryBodyFrame(body, 0, 3, 0, out _, out _, out var frameH, out _, out var frameCy) && frameH > 0) {
                height = frameH;
                centerY = frameCy;
            }
            // ClassicUO: -22 when IsGargoyle && IsFlying, else 22 when not mounted, else 0.
            var ver = UltimaOnline.Current?.Version ?? default;
            var gargoyle = (ver >= ClientVersion.CV_7000 && graphic == 0x029A) || graphic == 0x029B;
            var flying = ver >= ClientVersion.CV_7000 && (UOLoginNet.MobileFlags(LocalSerial) & 0x04) != 0;
            var lift = gargoyle && flying ? -22 : !mounted ? 22 : 0;
            X = sx + 5 - (Width >> 1) - peekX;
            Y = sy - (height + centerY + 40) + lift - (Height >> 1) - peekY;
            return;
        }
        // ClassicUO item plate: RealScreen.X + 22 + 5, then minus half the width. GameX sx is RealScreen.X + 22.
        // ClassicUO item Y is RealScreen.Y + Offset.Y - Offset.Z + (bounds.Height >> 1). GameX sy is RealScreen.Y + 22.
        X = sx + 5 - (Width >> 1) - peekX;
        if (TryRealArtHeight(graphic, out var realHeight)) Y = sy - 22 + (realHeight >> 1) - (Height >> 1) - peekY;
        else Y = sy - Height - Above - peekY;
    }

    // ClassicUO AddToRenderLists returns false when the plate is outside Camera.Bounds. GameX world is the backbuffer.
    bool OutsideView() {
        var s = Mouse.Current;
        var w = s.BufW > 0 ? s.BufW : 640;
        var h = s.BufH > 0 ? s.BufH : 480;
        return X < 0 || Y < 0 || X + Width > w || Y + Height > h;
    }

    // ClassicUO Arts.GetRealArtBounds: opaque min/max, Height is maxY - minY. BGRA1555 is opaque when (c & 0x8000) != 0.
    static bool TryRealArtHeight(ushort graphic, out int height) {
        height = 0;
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null || !assets.TryArtPixels(graphic + 0x4000, out var px, out var w, out var h) || px == null || w <= 0 || h <= 0 || px.Length < w * h * 2) return false;
        var minY = h;
        var maxY = 0;
        var found = false;
        for (var y = 0; y < h; y++) {
            for (var x = 0; x < w; x++) {
                var i = (y * w + x) * 2;
                var c = (ushort)(px[i] | (px[i + 1] << 8));
                if ((c & 0x8000) == 0) continue;
                found = true;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (!found) return false;
        height = maxY - minY;
        return true;
    }

    // ClassicUO Mobile.GetGraphicForAnimation remaps ghosts before the anim lookup.
    static ushort AnimGraphic(ushort body) {
        if (body == 0x0192 || body == 0x0193) return (ushort)(body - 2);
        if (body == 0x02B6) return 667;
        if (body == 0x02B7) return 666;
        return body;
    }

    // ClassicUO Mobile.IsMounted: mount layer, not the boat, and Item.GetGraphicForAnimation is not 0xFFFF.
    bool Mounted() {
        UOLoginNet.CopyEquip(LocalSerial, Equip);
        for (var i = 0; i < Equip.Count; i++) {
            var worn = Equip[i];
            if (worn.Serial == 0 || worn.Layer != 0x19) continue;
            if (worn.Graphic == 0x3E96) return false;
            return MountAnim(worn.Graphic) != 0xFFFF;
        }
        return false;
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
        var items = TargetTiles();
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

    bool Read(out bool mobile, out ushort graphic, out NotorietyFlag noto) {
        mobile = false;
        graphic = 0;
        noto = NotorietyFlag.Unknown;
        Copy();
        for (var i = 0; i < Mobiles.Count; i++) {
            if (Mobiles[i].Serial != LocalSerial) continue;
            mobile = true;
            graphic = Mobiles[i].Body;
            noto = (NotorietyFlag)Mobiles[i].Notoriety;
            _ax = Mobiles[i].X;
            _ay = Mobiles[i].Y;
            _az = Mobiles[i].Z;
            _adir = Mobiles[i].Direction;
            return true;
        }
        for (var i = 0; i < Items.Count; i++) {
            if (Items[i].Serial != LocalSerial) continue;
            graphic = Items[i].Graphic;
            _ax = Items[i].X;
            _ay = Items[i].Y;
            _az = Items[i].Z;
            return true;
        }
        return false;
    }

    bool Alive() => Read(out _, out _, out _);

    // ClassicUO Item.DisplayedGraphic. Coin graphics 0x0EEA, 0x0EED, 0x0EF0 bump by 1 when Amount > 1 and by 2 when Amount > 5.
    static ushort Displayed(ushort graphic, ushort amount) {
        var shown = (ushort)(graphic & 0x7FFF);
        if (shown != 0x0EEA && shown != 0x0EED && shown != 0x0EF0) return shown;
        if (amount > 5) return (ushort)(shown + 2);
        if (amount > 1) return (ushort)(shown + 1);
        return shown;
    }

    bool TryHeldGraphic(out ushort graphic) {
        graphic = 0;
        var serial = UOLoginNet.HeldSerial;
        if (serial == 0) return false;
        Copy();
        for (var i = 0; i < Items.Count; i++) {
            if (Items[i].Serial != serial) continue;
            graphic = Displayed(Items[i].Graphic, UOLoginNet.AmountOf(serial));
            return true;
        }
        for (var i = 0; i < Mobiles.Count; i++) {
            if (Mobiles[i].Serial != serial) continue;
            graphic = (ushort)(Mobiles[i].Body & 0x7FFF);
            return true;
        }
        return false;
    }

    static Binary_TileData.ItemData[] TargetTiles() {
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

    // AlphaBlendControl.Solid at shade 4. A nonzero hue reads hues.mul at (hue & 0x3FFF) minus one.
    static byte[] FillPx(ushort hue) {
        if (hue == 0) return Dark;
        ushort c;
        const int index = 4;
        var rampIndex = hue & 0x3FFF;
        if (rampIndex != 0) rampIndex--;
        if (rampIndex != 0 && UltimaOnline.Current != null && UltimaOnline.Current.TryHueRamp(rampIndex, out var ramp) && ramp != null && (uint)index < (uint)ramp.Length)
            c = (ushort)(ramp[index] | 0x8000);
        else {
            var g = index * (hue & 31) / 31;
            c = (ushort)(0x8000 | (g << 10) | (g << 5) | g);
        }
        return new[] { (byte)c, (byte)(c >> 8) };
    }

    void HpPixels(out int key, out byte[] px) {
        if (_hp >= 80) { key = GreenKey; px = Green; return; }
        if (_hp >= 50) { key = YellowGreenKey; px = YellowGreen; return; }
        if (_hp >= 30) { key = YellowKey; px = Yellow; return; }
        key = RedKey;
        px = Red;
    }

    // ClassicUO StringHelper.CapitalizeAllWords. The next letter rises after a space.
    static string CapitalizeAllWords(string str) {
        if (string.IsNullOrEmpty(str)) return "";
        var chars = str.ToCharArray();
        var cap = true;
        for (var i = 0; i < chars.Length; i++) {
            if (cap) chars[i] = char.ToUpper(chars[i]);
            if (!char.IsWhiteSpace(chars[i]))
                cap = i + 1 < chars.Length && char.IsWhiteSpace(chars[i + 1]);
        }
        return new string(chars);
    }

    // ClassicUO StringHelper.GetPluralAdjustedString. A name with no % stays as it is.
    static string Plural(string str, bool plural) {
        if (str.IndexOf('%') < 0) return str;
        var parts = str.Split(new[] { '%' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return str;
        var text = parts[0];
        if (parts[1].IndexOf('/') >= 0) {
            var pluralparts = parts[1].Split('/');
            if (plural) text += pluralparts[0];
            else if (pluralparts.Length > 1) text += pluralparts[1];
        }
        else if (plural) text += parts[1];
        if (parts.Length == 3) text += parts[2];
        return text;
    }

    static string Fit(string text, int maxPx) {
        if (string.IsNullOrEmpty(text)) return "";
        var sink = GumpArt.Sink;
        if (sink == null) {
            var n = maxPx / 6;
            if (n < 1) n = 1;
            return text.Length <= n ? text : text.Substring(0, n);
        }
        if (sink.MeasureText(text, Font) <= maxPx) return text;
        var cut = text.Length;
        while (cut > 1 && sink.MeasureText(text.Substring(0, cut), Font) > maxPx) cut--;
        return text.Substring(0, cut);
    }

    static void Copy() {
        var tick = Environment.TickCount;
        if (tick == _copiedTick) return;
        _copiedTick = tick;
        UOLoginNet.CopyActors(Mobiles, Items);
    }

    static void Collect() {
        Live.Clear();
        foreach (var g in UIManager.Gumps)
            if (g is NameOverheadGump n && !n.IsDisposed) Live.Add(n);
    }
}
