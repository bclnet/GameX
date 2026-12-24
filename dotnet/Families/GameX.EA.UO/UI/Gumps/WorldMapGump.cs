// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO WorldMapGump. This client has no facet texture, so the window is
/// MiniMapGump's radarcol land and statics. The start size is 400 by 400 and the grip resizes it.
/// Zoom is ClassicUO's ten steps. Index 4 is 1, which is the minimap pixel step
/// (sx - sy, sx + sy). The center is the player tile. A drag pans until the button
/// comes up, then the center returns to the player unless free view is on. Wheel over the gump changes the step.
/// User markers are MarkerFiles, plotted in the marker color when the file is shown and MapId is this facet.
/// Guild rows that are not party members stamp lime. A party member stamps yellow when WorldMapShowParty is on,
/// the mobile is in the copied nearby list, and GetEntity returns a row. Another facet stamps gray.
/// Pins, zones, and Profile are not read. Marker icons are not loaded. House bounds are not drawn.
/// Ctrl+left opens UserMarkersGump on the userMarkers file. Holding skips that click.
/// The sink key is 0x56100000, beside MiniMapGump's 0x55000000. DrawRaw keeps the first upload.
/// </summary>
public sealed class WorldMapGump : ResizableGump {
    const int CacheKey = 0x56100000;
    const int PlayerDot = CacheKey | 0x00FFFFFE;
    const int MobileDot = CacheKey | 0x00FFFFFF;
    const int GuildDot = CacheKey | 0x00FFFFFD;
    const int PartyDot = CacheKey | 0x00FFFFFC;
    const int OtherFacetDot = CacheKey | 0x00FFFFFB;
    const int MarkerRed = CacheKey | 0x00FFFFFA;
    const int MarkerGreen = CacheKey | 0x00FFFFF9;
    const int MarkerBlue = CacheKey | 0x00FFFFF8;
    const int MarkerPurple = CacheKey | 0x00FFFFF7;
    const int MarkerBlack = CacheKey | 0x00FFFFF6;
    const int MarkerYellow = CacheKey | 0x00FFFFF5;
    const int MarkerWhite = CacheKey | 0x00FFFFF4;
    const int HpBlack = CacheKey | 0x00FFFFF3;
    const int HpRed = CacheKey | 0x00FFFFF2;
    const int HpBlue = CacheKey | 0x00FFFFF1;
    const int Margin = 4;
    const int Dot = 4;
    const int FontH = 16;
    const int BarMax = 25;

    static readonly float[] Zooms = [0.125f, 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f, 4f, 6f, 8f];
    static readonly byte[] WhiteDot = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
    static readonly byte[] RedDot = [0x00, 0xFC, 0x00, 0xFC, 0x00, 0xFC, 0x00, 0xFC];
    // ClassicUO Color.LimeGreen 50,205,50, Color.Yellow 255,255,0, Color.DarkGray 169,169,169. BGRA1555, bit 15 opaque.
    static readonly byte[] LimeDot = [0x26, 0x9B, 0x26, 0x9B, 0x26, 0x9B, 0x26, 0x9B];
    static readonly byte[] YellowDot = [0xE0, 0xFF, 0xE0, 0xFF, 0xE0, 0xFF, 0xE0, 0xFF];
    static readonly byte[] GrayDot = [0xB5, 0xD6, 0xB5, 0xD6, 0xB5, 0xD6, 0xB5, 0xD6];
    // ClassicUO GetColor: Green 0,128,0, Blue 0,0,255, Purple 128,0,128, Black. BGRA1555, bit 15 opaque.
    static readonly byte[] GreenDot = [0x00, 0x82, 0x00, 0x82, 0x00, 0x82, 0x00, 0x82];
    static readonly byte[] BlueDot = [0x1F, 0x80, 0x1F, 0x80, 0x1F, 0x80, 0x1F, 0x80];
    static readonly byte[] PurpleDot = [0x10, 0xC0, 0x10, 0xC0, 0x10, 0xC0, 0x10, 0xC0];
    static readonly byte[] BlackDot = [0x00, 0x80, 0x00, 0x80, 0x00, 0x80, 0x00, 0x80];
    static readonly byte[] BlackPx = [0x00, 0x80];
    static readonly byte[] RedPx = [0x00, 0xFC];
    // ClassicUO Color.CornflowerBlue 100,149,237. BGRA1555, bit 15 opaque.
    static readonly byte[] CornflowerPx = [0x5D, 0xB2];
    // ClassicUO Color.Aquamarine 127,255,212. BGRA1555, bit 15 opaque.
    static readonly byte[] AquaDot = [0xFA, 0xBF, 0xFA, 0xBF, 0xFA, 0xBF, 0xFA, 0xBF];
    const int GotoDot = CacheKey | 0x00FFFFF0;

    readonly List<UOMobileState> _mobiles = [];
    readonly List<UOItemState> _items = [];
    readonly List<(ushort graphic, sbyte z)> _statics = [];
    readonly Dictionary<long, int> _slots = [];
    readonly Label _coords;
    readonly Label _mouse;
    byte[] _pixels;
    int _centerX, _centerY, _lastX, _lastY, _playerX, _playerY, _playerZ, _lastPaintX, _lastPaintY;
    int _facet = -1, _zoomIndex = 4, _zoomPainted = -1, _wheel, _slotCount, _paintW, _paintH;
    bool _hasPlayer, _centered, _scrolling, _hover, _painted, _leftDown, _freeView;
    WMapMarker _gotoMarker;
    WMapMarker _lastMarker;

    public WorldMapGump(World world) : base(world, 400, 400, 100, 100, 0, 0) {
        CanMove = true;
        AcceptMouseInput = true;
        CanCloseWithRightClick = false;
        X = 100;
        Y = 100;
        _coords = new Label("", false, 0, 1) { X = 6, Y = 6 };
        Add(_coords);
        _mouse = new Label("", false, 0, 1) { X = 6, Y = Height - 22, IsVisible = false };
        Add(_mouse);
        World?.WMapManager.SetEnable(UOSettings.GetBool("WorldMapShowParty", true));
    }

    /// <summary>ClassicUO OpenWorldMap. An open map stays. SetInScreen and BringOnTop stay out.</summary>
    public static void Toggle(World world) {
        if (UIManager.GetGump<WorldMapGump>() != null) return;
        UIManager.Add(new WorldMapGump(world));
    }

    public override void Update() {
        base.Update();
        World?.WMapManager.RequestServerPartyGuildInfo();
        SyncCenter();
        Wheel();
        Coords();
        MarkerClick();
    }

    public override void Dispose() {
        World?.WMapManager.SetEnable(false);
        base.Dispose();
    }

    public override void OnResize() {
        base.OnResize();
        _pixels = null;
        _painted = false;
        _slots?.Clear();
    }

    /// <summary>ClassicUO GoToMarker. Free view stays on. The map is not opened from here.</summary>
    public void GoToMarker(int x, int y, bool isManualType) {
        _freeView = true;
        _gotoMarker = new WMapMarker {
            MapId = UOLoginNet.MapIndex,
            Name = isManualType ? $"Go to: {x}, {y}" : "",
            X = x,
            Y = y,
            ZoomIndex = 1
        };
        _centerX = x;
        _centerY = y;
        _centered = true;
    }

    public override bool Draw(int x, int y) {
        if (IsDisposed) return false;
        var sink = GumpArt.Sink;
        if (sink != null && Build() && _pixels != null) {
            sink.DrawRaw(CacheKey | Slot(), x, y, Width, Height, _pixels, Width, Height);
            DrawDots(sink, x, y);
        }
        return base.Draw(x, y);
    }

    bool Build() {
        SyncCenter();
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null || !_hasPlayer) return false;
        if (_pixels == null || _pixels.Length != Width * Height * 2) {
            _pixels = new byte[Width * Height * 2];
            _painted = false;
        }
        var facet = UOLoginNet.MapIndex;
        if (_painted && _centerX == _lastPaintX && _centerY == _lastPaintY && _facet == facet && _zoomPainted == _zoomIndex && _paintW == Width && _paintH == Height)
            return true;
        _paintW = Width;
        _paintH = Height;
        _lastPaintX = _centerX;
        _lastPaintY = _centerY;
        _facet = facet;
        _zoomPainted = _zoomIndex;
        _painted = true;
        Fill();
        Paint(assets);
        return true;
    }

    void SyncCenter() {
        if (!Player(out var px, out var py, out var pz)) {
            _hasPlayer = false;
            return;
        }
        _hasPlayer = true;
        _playerX = px;
        _playerY = py;
        _playerZ = pz;
        var drag = Drag();
        if (drag == 2) _freeView = true;
        if (drag == 0) {
            _scrolling = false;
            if (!_freeView) {
                _centerX = px;
                _centerY = py;
            }
            _centered = true;
            CanMove = true;
            return;
        }
        if (!_centered) {
            _centerX = px;
            _centerY = py;
            _centered = true;
        }
        if (!_scrolling) {
            _scrolling = true;
            _lastX = _centerX;
            _lastY = _centerY;
            CanMove = false;
        }
        var off = drag == 1 ? Mouse.LDragOffset : Mouse.MDragOffset;
        var zoom = Zooms[_zoomIndex];
        var u = off.X / zoom;
        var v = off.Y / zoom;
        _centerX = _lastX - (int)Math.Round((u + v) / 2.0);
        _centerY = _lastY - (int)Math.Round((v - u) / 2.0);
        if (_centerX < 0) _centerX = 0;
        if (_centerY < 0) _centerY = 0;
        UserMarkersGump.MapSize(UOLoginNet.MapIndex, out var mapW, out var mapH);
        if (_centerX > mapW) _centerX = mapW;
        if (_centerY > mapH) _centerY = mapH;
    }

    bool Player(out int x, out int y, out int z) {
        x = y = z = 0;
        var serial = UOLoginNet.PlayerSerial;
        if (serial == 0) return false;
        UOLoginNet.CopyActors(_mobiles, _items);
        for (var i = 0; i < _mobiles.Count; i++) {
            if (_mobiles[i].Serial != serial) continue;
            x = _mobiles[i].X;
            y = _mobiles[i].Y;
            z = _mobiles[i].Z;
            return true;
        }
        return false;
    }

    int Drag() {
        // ClassicUO WorldMapGump.OnMouseDown starts a pan only when ItemHold is not enabled.
        if (UOLoginNet.Holding) return 0;
        var lx = UIManager.MouseX - X;
        var ly = UIManager.MouseY - Y;
        if (lx <= 4 || lx >= Width - 8 || ly <= 4 || ly >= Height - 8) return 0;
        if (Mouse.LButtonPressed && (GameController.Alt || _freeView) && UIManager.LastControlMouseDown(1) == this) return 1;
        if (Mouse.MButtonPressed && UIManager.LastControlMouseDown(2) == this) return 2;
        return 0;
    }

    void Wheel() {
        if (!Hover()) {
            _hover = false;
            return;
        }
        var w = Mouse.Current.Wheel;
        if (!_hover) {
            _hover = true;
            _wheel = w;
            return;
        }
        while (w >= _wheel + 120) {
            _wheel += 120;
            if (_zoomIndex < Zooms.Length - 1) _zoomIndex++;
        }
        while (w <= _wheel - 120) {
            _wheel -= 120;
            if (_zoomIndex > 0) _zoomIndex--;
        }
    }

    bool Hover() {
        for (var c = UIManager.MouseOverControl; c != null; c = c.Parent)
            if (c == this) return true;
        return false;
    }

    void Coords() {
        if (!_hasPlayer) {
            if (_coords.Text.Length != 0) _coords.Text = "";
            _mouse.IsVisible = false;
            return;
        }
        var text = $"{_playerX}, {_playerY} ({_playerZ}) [{_zoomIndex}]";
        if (_coords.Text != text) _coords.Text = text;
        if (!Hover()) {
            _mouse.IsVisible = false;
            return;
        }
        ScreenToWorld(UIManager.MouseX - X, UIManager.MouseY - Y, out var wx, out var wy);
        var mouse = $"{wx} {wy}";
        if (_mouse.Text != mouse) _mouse.Text = mouse;
        _mouse.Y = Height - 6 - _mouse.Height;
        _mouse.IsVisible = true;
    }

    void ScreenToWorld(int lx, int ly, out int wx, out int wy) {
        var zoom = Zooms[_zoomIndex];
        var u = (lx - (Width >> 1)) / zoom;
        var v = (ly - (Height >> 1)) / zoom;
        wx = _centerX + (int)Math.Round((u + v) / 2.0);
        wy = _centerY + (int)Math.Round((v - u) / 2.0);
    }

    /// <summary>Ctrl+left on this gump. Drag still starts from Drag. World is required by UserMarkersGump.</summary>
    void MarkerClick() {
        var down = Mouse.LButtonPressed && UIManager.LastControlMouseDown(1) == this;
        if (!down) {
            _leftDown = false;
            return;
        }
        if (_leftDown) return;
        _leftDown = true;
        if (!GameController.Ctrl) return;
        if (UOLoginNet.Holding) return;
        var lx = UIManager.MouseX - X;
        var ly = UIManager.MouseY - Y;
        ScreenToWorld(lx, ly, out var wx, out var wy);
        WMapMarkerFile userFile = null;
        var files = MarkersManagerGump.MarkerFiles;
        for (var i = 0; i < files.Count; i++)
            if (files[i].Name == MarkersManagerGump.UserFileName) { userFile = files[i]; break; }
        if (userFile == null) return;
        if (World == null) return;
        var existing = UIManager.GetGump<UserMarkersGump>();
        existing?.Dispose();
        UIManager.Add(new UserMarkersGump(World, wx, wy, userFile.Markers));
    }

    void Fill() {
        var pixels = _pixels;
        for (var i = 0; i < pixels.Length; i += 2) {
            pixels[i] = 0;
            pixels[i + 1] = 0x80;
        }
    }

    void Paint(Assets assets) {
        var zoom = Zooms[_zoomIndex];
        var step = zoom < 1f ? Math.Max(1, (int)Math.Round(1.0 / zoom)) : 1;
        var footW = zoom <= 1f ? 1 : (int)Math.Ceiling(zoom);
        var footH = zoom < 1f ? 1 : zoom <= 1f ? 2 : footW;
        var lim = (int)Math.Ceiling((Width * 0.5) / zoom) + step;
        var x0 = _centerX - lim;
        var y0 = _centerY - lim;
        var x1 = _centerX + lim;
        var y1 = _centerY + lim;
        if (x0 < 0) x0 = 0;
        if (y0 < 0) y0 = 0;
        if (step > 1) {
            x0 -= x0 % step;
            y0 -= y0 % step;
        }
        var originX = Width >> 1;
        var originY = Height >> 1;
        for (var wy = y0; wy <= y1; wy += step) {
            var ry = wy - _centerY;
            for (var wx = x0; wx <= x1; wx += step) {
                var rx = wx - _centerX;
                var isoX = rx - ry;
                var isoY = rx + ry;
                if (isoX < -lim || isoX > lim || isoY < -lim || isoY > lim) continue;
                if (!MapPatches.TryLand(wx, wy, out ushort tile, out sbyte landZ) && !assets.TryLandTile(wx, wy, out tile, out landZ)) continue;
                var index = (int)tile;
                sbyte topZ = sbyte.MinValue;
                ushort top = 0;
                _statics.Clear();
                if (!MapPatches.CopyPathStatics(wx, wy, _statics)) assets.CopyStatics(wx, wy, _statics);
                HouseManager.CopyDrawnPieces(wx, wy, _statics);
                for (var s = 0; s < _statics.Count; s++) {
                    var graphic = _statics[s].graphic;
                    var z = _statics[s].z;
                    // ClassicUO LoadMap keeps a static when Color is not 0 or 0xFFFF and GameObject.CanBeDrawn.
                    if (graphic == 0 || graphic == 0xFFFF || !WorldGump.CanBeDrawn(graphic)) continue;
                    if (topZ < z) {
                        topZ = z;
                        top = graphic;
                    }
                }
                if (top != 0 && topZ >= landZ) index = top + 0x4000;
                if (!assets.TryRadarColor(index, out var color)) continue;
                Stamp(originX + (int)(isoX * zoom), originY + (int)(isoY * zoom), footW, footH, color);
            }
        }
    }

    void Stamp(int gx, int gy, int fw, int fh, ushort color) {
        var x1 = gx + fw;
        var y1 = gy + fh;
        if (gx < 0) gx = 0;
        if (gy < 0) gy = 0;
        if (x1 > Width) x1 = Width;
        if (y1 > Height) y1 = Height;
        if (gx >= x1 || gy >= y1) return;
        var lo = (byte)color;
        var hi = (byte)(color >> 8);
        var pixels = _pixels;
        var w = Width;
        for (var y = gy; y < y1; y++) {
            var i = (y * w + gx) * 2;
            for (var x = gx; x < x1; x++) {
                pixels[i++] = lo;
                pixels[i++] = hi;
            }
        }
    }

    void DrawDots(IGumpArt sink, int x, int y) {
        var serial = UOLoginNet.PlayerSerial;
        for (var i = 0; i < _mobiles.Count; i++) {
            var m = _mobiles[i];
            if (m.Serial == serial) continue;
            if (m.Notoriety != (byte)NotorietyFlag.Ally) Stamp(sink, MobileDot, RedDot, m.X, m.Y, x, y);
            else {
                var dx = Math.Abs(m.X - UOLoginNet.RangeX);
                var dy = Math.Abs(m.Y - UOLoginNet.RangeY);
                if ((dx > dy ? dx : dy) <= UOLoginNet.ViewRange && World != null) {
                    var wme = World.WMapManager.GetEntity(m.Serial);
                    var mobName = UOLoginNet.NameOf(m.Serial);
                    if (wme != null) {
                        if (string.IsNullOrEmpty(wme.Name) && !string.IsNullOrEmpty(mobName)) wme.Name = mobName;
                    }
                    else {
                        Stamp(sink, GuildDot, LimeDot, m.X, m.Y, x, y);
                        DrawMobileLabel(sink, m.Serial, m.X, m.Y, m.Notoriety, true, x, y);
                    }
                }
            }
        }
        DrawEntities(sink, x, y);
        DrawMarkers(sink, x, y);
        Stamp(sink, PlayerDot, WhiteDot, _playerX, _playerY, x, y);
        DrawMobileLabel(sink, serial, _playerX, _playerY, UOLoginNet.Notoriety, false, x, y);
    }

    void DrawEntities(IGumpArt sink, int x, int y) {
        if (World == null) return;
        var facet = _facet < 0 ? UOLoginNet.MapIndex : _facet;
        foreach (var entity in World.WMapManager.Entities.Values) {
            if (!entity.IsGuild || World.Party.Contains(entity.Serial)) continue;
            StampEntity(sink, entity, entity.X, entity.Y, true, facet, x, y);
            DrawEntityLabel(sink, entity, entity.X, entity.Y, facet, x, y);
        }
        if (!UOSettings.GetBool("WorldMapShowParty", true)) return;
        var members = World.Party.Members;
        for (var i = 0; i < members.Length; i++) {
            var partyMember = members[i];
            if (partyMember == null || !SerialHelper.IsValid(partyMember.Serial)) continue;
            if (TryNearby(partyMember.Serial, out var mob)) {
                var dx = Math.Abs(mob.X - UOLoginNet.RangeX);
                var dy = Math.Abs(mob.Y - UOLoginNet.RangeY);
                if ((dx > dy ? dx : dy) <= UOLoginNet.ViewRange) {
                    var wme = World.WMapManager.GetEntity(mob.Serial);
                    if (wme != null && string.IsNullOrEmpty(wme.Name) && !string.IsNullOrEmpty(partyMember.Name)) wme.Name = partyMember.Name;
                    Stamp(sink, PartyDot, YellowDot, mob.X, mob.Y, x, y);
                    DrawMobileLabel(sink, mob.Serial, mob.X, mob.Y, mob.Notoriety, true, x, y);
                    continue;
                }
            }
            var far = World.WMapManager.GetEntity(partyMember.Serial);
            if (far == null || far.IsGuild) continue;
            StampEntity(sink, far, far.X, far.Y, false, facet, x, y);
            DrawEntityLabel(sink, far, far.X, far.Y, facet, x, y);
        }
    }

    void StampEntity(IGumpArt sink, WMapEntity entity, int wx, int wy, bool guild, int facet, int x, int y) {
        if (entity.Map != facet) Stamp(sink, OtherFacetDot, GrayDot, wx, wy, x, y);
        else if (guild) Stamp(sink, GuildDot, LimeDot, wx, wy, x, y);
        else Stamp(sink, PartyDot, YellowDot, wx, wy, x, y);
    }

    bool TryNearby(uint serial, out UOMobileState mob) {
        for (var i = 0; i < _mobiles.Count; i++) {
            if (_mobiles[i].Serial != serial) continue;
            mob = _mobiles[i];
            return true;
        }
        UOLoginNet.CopyActors(_mobiles, _items);
        for (var i = 0; i < _mobiles.Count; i++) {
            if (_mobiles[i].Serial != serial) continue;
            mob = _mobiles[i];
            return true;
        }
        mob = default;
        return false;
    }

    void DrawMarkers(IGumpArt sink, int x, int y) {
        _lastMarker = null;
        var files = MarkersManagerGump.MarkerFiles;
        for (var i = 0; i < files.Count; i++) {
            var file = files[i];
            if (file.Hidden) continue;
            var markers = file.Markers;
            for (var j = 0; j < markers.Count; j++) {
                if (DrawMarker(sink, markers[j], x, y, false)) _lastMarker = markers[j];
            }
        }
        if (_lastMarker != null) DrawMarkerName(sink, _lastMarker, x, y);
        if (_gotoMarker != null) DrawMarker(sink, _gotoMarker, x, y, true);
    }

    /// <summary>ClassicUO DrawMarker. A marker outside the map rect is skipped. none draws no dot.</summary>
    bool DrawMarker(IGumpArt sink, WMapMarker marker, int ox, int oy, bool gotoMark) {
        if (marker.MapId != _facet) return false;
        var colorName = marker.ColorName ?? "";
        if (!gotoMark && _zoomIndex < marker.ZoomIndex && colorName == "none") return false;
        DotCenter(marker.X, marker.Y, ox, oy, out var cx, out var cy);
        if (cx < ox + Margin || cx > ox + Width - 8 || cy < oy + Margin || cy > oy + Height - 8) return false;
        if (gotoMark || colorName != "none") {
            if (gotoMark) sink.DrawRaw(GotoDot, cx - (Dot >> 1), cy - (Dot >> 1), Dot, Dot, AquaDot, 2, 2);
            else {
                MarkerPx(colorName, out var key, out var px);
                sink.DrawRaw(key, cx - (Dot >> 1), cy - (Dot >> 1), Dot, Dot, px, 2, 2);
            }
        }
        var name = marker.Name ?? "";
        var showMarkerName = name.Length != 0 && _zoomIndex > 5;
        var drawSingleName = false;
        var mx = UIManager.MouseX;
        var my = UIManager.MouseY;
        if (mx >= cx - Dot && mx <= cx + (Dot >> 1) && my >= cy - Dot && my <= cy + (Dot >> 1))
            drawSingleName = true;
        if (showMarkerName) {
            DrawMarkerName(sink, marker, ox, oy);
            drawSingleName = false;
        }
        return drawSingleName;
    }

    void DrawMarkerName(IGumpArt sink, WMapMarker marker, int ox, int oy) {
        var name = marker.Name ?? "";
        if (name.Length == 0) return;
        DotCenter(marker.X, marker.Y, ox, oy, out var cx, out var cy);
        var tw = sink.MeasureText(name, 1);
        ClampName(ox, oy, tw, ref cx, ref cy);
        var xx = cx - (tw >> 1);
        var yy = cy - FontH - 5;
        sink.DrawText(xx + 1, yy + 1, name, 0, 1);
        sink.DrawText(xx, yy, name, 0, 1);
    }

    void DrawMobileLabel(IGumpArt sink, uint serial, int wx, int wy, byte notoriety, bool isparty, int ox, int oy) {
        MobileCenter(wx, wy, ox, oy, out var cx, out var cy);
        ClampDot(ox, oy, ref cx, ref cy);
        var name = UOLoginNet.NameOf(serial);
        if (!string.IsNullOrEmpty(name)) {
            var tw = sink.MeasureText(name, 1);
            ClampName(ox, oy, tw, ref cx, ref cy);
            var xx = cx - (tw >> 1);
            var yy = cy - FontH;
            var hue = isparty ? (ushort)0x0034 : Notoriety.GetHue((NotorietyFlag)notoriety);
            sink.DrawText(xx + 1, yy + 1, name, 0, 1);
            sink.DrawText(xx, yy, name, hue, 1);
        }
        var hp = 0;
        if (UOLoginNet.TryStatus(serial, out var st) && st.HitsMax > 0) {
            hp = st.Hits * 100 / st.HitsMax;
            if (hp > 100) hp = 100;
            else if (hp < 1) hp = 0;
        }
        DrawHpBar(sink, cx, cy + Dot + 1, hp);
    }

    void DrawEntityLabel(IGumpArt sink, WMapEntity entity, int wx, int wy, int facet, int ox, int oy) {
        MobileCenter(wx, wy, ox, oy, out var cx, out var cy);
        ClampDot(ox, oy, ref cx, ref cy);
        var name = entity.Name ?? "Out of range";
        var tw = sink.MeasureText(entity.Name ?? name, 1);
        ClampName(ox, oy, tw, ref cx, ref cy);
        var xx = cx - (tw >> 1);
        var yy = cy - FontH;
        ushort hue;
        if (entity.IsGuild) hue = 0x0044;
        else hue = 0x0034;
        if (entity.Map != facet) hue = 992;
        sink.DrawText(xx + 1, yy + 1, name, 0, 1);
        sink.DrawText(xx, yy, name, hue, 1);
        DrawHpBar(sink, cx, cy + Dot + 1, entity.HP);
    }

    void DrawHpBar(IGumpArt sink, int x, int y, int hp) {
        sink.DrawRaw(HpBlack, x - BarMax / 2 - 1, y - 1 - 1, BarMax + 2, 3 + 2, BlackPx, 1, 1);
        sink.DrawRaw(HpRed, x - BarMax / 2, y - 1, BarMax, 3, RedPx, 1, 1);
        var max = 100;
        var current = hp;
        if (max > 0) {
            max = current * 100 / max;
            if (max > 100) max = 100;
            if (max > 1) max = BarMax * max / 100;
        }
        if (max > 0) sink.DrawRaw(HpBlue, x - BarMax / 2, y - 1, max, 3, CornflowerPx, 1, 1);
    }

    void DotCenter(int wx, int wy, int ox, int oy, out int cx, out int cy) {
        Rotated(wx, wy, out var px, out var py);
        var hx = (Width - 8) / 2;
        var hy = (Height - 8) / 2;
        cx = ox + Margin + hx + px;
        cy = oy + Margin + hy + py;
    }

    void MobileCenter(int wx, int wy, int ox, int oy, out int cx, out int cy) {
        Rotated(wx, wy, out var px, out var py);
        var hx = (Width - 8) / 2;
        var hy = (Height - 8) / 2;
        AdjustPosition(px, py, hx - 4, hy - 4, out px, out py);
        cx = ox + Margin + hx + px;
        cy = oy + Margin + hy + py;
    }

    void Rotated(int wx, int wy, out int px, out int py) {
        var zoom = Zooms[_zoomIndex];
        var rx = wx - _centerX;
        var ry = wy - _centerY;
        px = (int)((rx - ry) * zoom);
        py = (int)((rx + ry) * zoom);
    }

    /// <summary>ClassicUO WorldMapGump.AdjustPosition. Pulls a dot onto the map rect.</summary>
    static void AdjustPosition(int x, int y, int centerX, int centerY, out int newX, out int newY) {
        var offset = GetOffset(x, y, centerX, centerY);
        var currX = x;
        var currY = y;
        while (offset != 0) {
            if ((offset & 1) != 0) {
                currY = centerY;
                currX = x * currY / y;
            }
            else if ((offset & 2) != 0) {
                currY = -centerY;
                currX = x * currY / y;
            }
            else if ((offset & 4) != 0) {
                currX = centerX;
                currY = y * currX / x;
            }
            else if ((offset & 8) != 0) {
                currX = -centerX;
                currY = y * currX / x;
            }
            x = currX;
            y = currY;
            offset = GetOffset(x, y, centerX, centerY);
        }
        newX = x;
        newY = y;
    }

    static int GetOffset(int x, int y, int centerX, int centerY) {
        if (y > centerY) return 1;
        if (y < -centerY) return 2;
        if (x > centerX) return 4;
        if (x >= -centerX) return 0;
        return 8;
    }

    void ClampDot(int ox, int oy, ref int cx, ref int cy) {
        var minX = ox + Margin;
        var minY = oy + Margin;
        var maxX = ox + Width - 8;
        var maxY = oy + Height - 8;
        if (cx < minX) cx = minX;
        if (cy < minY) cy = minY;
        if (cx > maxX) cx = maxX;
        if (cy > maxY) cy = maxY;
    }

    void ClampName(int ox, int oy, int tw, ref int cx, ref int cy) {
        var x = ox + Margin;
        var y = oy + Margin;
        if (cx + tw / 2 > x + Width - 8) cx = x + Width - 8 - tw / 2;
        else if (cx - tw / 2 < x) cx = x + tw / 2;
        if (cy + FontH > y + Height) cy = y + Height - FontH;
        else if (cy - FontH < y) cy = y + FontH;
    }

    static void MarkerPx(string name, out int key, out byte[] px) {
        switch (name) {
            case "red": key = MarkerRed; px = RedDot; return;
            case "green": key = MarkerGreen; px = GreenDot; return;
            case "blue": key = MarkerBlue; px = BlueDot; return;
            case "purple": key = MarkerPurple; px = PurpleDot; return;
            case "black": key = MarkerBlack; px = BlackDot; return;
            case "yellow": key = MarkerYellow; px = YellowDot; return;
            case "white": key = MarkerWhite; px = WhiteDot; return;
            default: key = MarkerWhite; px = WhiteDot; return;
        }
    }

    void Stamp(IGumpArt sink, int key, byte[] px, int wx, int wy, int ox, int oy) {
        MobileCenter(wx, wy, ox, oy, out var cx, out var cy);
        ClampDot(ox, oy, ref cx, ref cy);
        sink.DrawRaw(key, cx - (Dot >> 1), cy - (Dot >> 1), Dot, Dot, px, 2, 2);
    }

    int Slot() {
        var id = ((long)_centerX << 32) | (uint)_centerY | ((long)_facet << 48) | ((long)_zoomIndex << 56);
        if (!_slots.TryGetValue(id, out var n)) {
            n = _slotCount++;
            if ((uint)n >= 0x000FFFFEu) n = 0x000FFFFD;
            _slots[id] = n;
        }
        return n;
    }

}
