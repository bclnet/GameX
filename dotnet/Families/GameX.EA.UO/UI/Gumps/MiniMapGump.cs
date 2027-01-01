// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO MiniMapGump. 5010 is the small gump and 5011 the large one. Double-click toggles them.
/// The center is the actor CopyActors returns for UOLoginNet.PlayerSerial.
/// Zoom matches ClassicUO: the block window is Width/4 by Height/4, and each tile is two pixels at
/// (px - py, px + py) with px = tileX - playerX + Width/2 and py = tileY - playerY.
/// The color is radarcol at the land id, or at graphic + 0x4000 when a static or unhued multi wins.
/// A hued multi on land samples hues.mul slot 16 of that hue.
/// The sink key is 0x55000000. DrawRaw keeps the first upload, so each cell adds a slot under that key.
/// </summary>
public sealed class MiniMapGump : Gump {
    const ushort SmallMap = 5010;
    const ushort BigMap = 5011;
    const int CacheKey = 0x55000000;
    const int PlayerDot = CacheKey | 0x00FFFFFE;
    // Not a gump id this map draws. The sink hues the red 2x2; DrawRaw cannot take a hue.
    const ushort MobileDot = 0xFFFF;
    // ClassicUO's hole is 0xFF080808 (16-bit 0x8421). Binary_Gump flips bit 15, so the stored pixel is 0x0421.
    const ushort Hole = 0x0421;

    readonly List<UOMobileState> _mobiles = [];
    readonly List<UOItemState> _items = [];
    readonly List<(ushort graphic, sbyte z)> _statics = [];
    readonly Dictionary<long, int> _slots = [];
    byte[] _frame;
    byte[] _pixels;
    ushort _graphic;
    int _px, _py, _facet = -1, _lastMap = -1, _timeMs, _slotCount;
    bool _large, _dots, _painted;

    static readonly byte[] WhiteDot = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
    static readonly byte[] RedDot = [0x00, 0xFC, 0x00, 0xFC, 0x00, 0xFC, 0x00, 0xFC];

    public MiniMapGump(World world) : base(world, 0, 0) {
        CanMove = true;
        AcceptMouseInput = true;
        CanCloseWithRightClick = true;
        WantUpdateSize = false;
        CreateMap();
    }

    public override void Update() {
        if (UOLoginNet.PlayerSerial == 0) return;
        base.Update();
        var map = UOLoginNet.MapIndex;
        if (_lastMap != map) {
            _lastMap = map;
            CreateMap();
        }
        var now = Environment.TickCount;
        if (_timeMs < now) {
            _dots = !_dots;
            _timeMs = now + 500;
        }
    }

    public override bool Draw(int x, int y) {
        if (IsDisposed) return false;
        var graphic = _large ? BigMap : SmallMap;
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null || !assets.TryGumpPixels(graphic, out var src, out var w, out var h) || src == null || w <= 0 || h <= 0 || src.Length < w * h * 2) {
            Dispose();
            return false;
        }
        var sink = GumpArt.Sink;
        if (sink != null && Build(false) && _pixels != null) {
            sink.DrawRaw(0x55000000 | Slot(), x, y, Width, Height, _pixels, Width, Height);
            if (_dots) DrawDots(sink, x, y);
        }
        if (IsDisposed) return false;
        return base.Draw(x, y);
    }

    public override bool OnMouseDoubleClick(int x, int y, int button) {
        if (button == 1) {
            ToggleSize();
            return true;
        }
        return false;
    }

    public bool ToggleSize(bool? large = null) {
        if (large.HasValue) _large = large.Value;
        else _large = !_large;
        CreateMap();
        SetInScreen();
        BringOnTop();
        return _large;
    }

    protected override void UpdateContents() => CreateMap();

    void CreateMap() => Build(true);

    bool Build(bool force) {
        var graphic = _large ? BigMap : SmallMap;
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null || !assets.TryGumpPixels(graphic, out var src, out var w, out var h)) { Dispose(); return false; }
        if (src == null || w <= 0 || h <= 0 || src.Length < w * h * 2) { Dispose(); return false; }
        if (_graphic != graphic || _pixels == null || Width != w || Height != h) {
            _graphic = graphic;
            Width = w;
            Height = h;
            _frame = new byte[w * h * 2];
            Buffer.BlockCopy(src, 0, _frame, 0, _frame.Length);
            _pixels = new byte[_frame.Length];
            _painted = false;
            force = true;
        }
        var facet = UOLoginNet.MapIndex;
        if (facet != _facet) {
            _facet = facet;
            force = true;
        }
        if (!Player(out var px, out var py)) return false;
        if (!force && _painted && px == _px && py == _py) return true;
        _px = px;
        _py = py;
        _painted = true;
        Buffer.BlockCopy(_frame, 0, _pixels, 0, _frame.Length);
        Paint(assets, px, py);
        return true;
    }

    bool Player(out int x, out int y) {
        x = y = 0;
        var serial = UOLoginNet.PlayerSerial;
        if (serial == 0) return false;
        UOLoginNet.CopyActors(_mobiles, _items);
        for (var i = 0; i < _mobiles.Count; i++) {
            if (_mobiles[i].Serial != serial) continue;
            x = _mobiles[i].X;
            y = _mobiles[i].Y;
            return true;
        }
        return false;
    }

    void Paint(Assets assets, int lastX, int lastY) {
        var blockOffsetX = Width >> 2;
        var blockOffsetY = Height >> 2;
        var centerX = Width >> 1;
        var minBlockX = ((lastX - blockOffsetX) >> 3) - 1;
        var minBlockY = ((lastY - blockOffsetY) >> 3) - 1;
        var maxBlockX = ((lastX + blockOffsetX) >> 3) + 1;
        var maxBlockY = ((lastY + blockOffsetY) >> 3) + 1;
        if (minBlockX < 0) minBlockX = 0;
        if (minBlockY < 0) minBlockY = 0;
        for (var bx = minBlockX; bx <= maxBlockX; bx++) {
            var ox = bx << 3;
            for (var by = minBlockY; by <= maxBlockY; by++) {
                var oy = by << 3;
                for (var tx = 0; tx < 8; tx++) {
                    var wx = ox + tx;
                    for (var ty = 0; ty < 8; ty++) {
                        var wy = oy + ty;
                        if (!MapPatches.TryLand(wx, wy, out ushort tile, out sbyte landZ) && !assets.TryLandTile(wx, wy, out tile, out landZ)) continue;
                        var color = (int)tile;
                        var isLand = true;
                        sbyte topZ = sbyte.MinValue;
                        ushort top = 0;
                        _statics.Clear();
                        if (!MapPatches.CopyPathStatics(wx, wy, _statics)) assets.CopyStatics(wx, wy, _statics);
                        HouseManager.CopyDrawnPieces(wx, wy, _statics);
                        for (var s = 0; s < _statics.Count; s++) {
                            var graphic = _statics[s].graphic;
                            var z = _statics[s].z;
                            if (graphic == 0 || graphic == 0xFFFF || !WorldGump.CanBeDrawn(graphic)) continue;
                            if (topZ < z) {
                                topZ = z;
                                top = graphic;
                            }
                        }
                        if (top != 0 && topZ >= landZ) {
                            color = top;
                            isLand = false;
                        }
                        var foundMulti = false;
                        var multiZ = int.MinValue;
                        ushort multiGraphic = 0, multiHue = 0;
                        for (var i = 0; i < _items.Count; i++) {
                            var it = _items[i];
                            if (it.X != wx || it.Y != wy || !UOLoginNet.IsMulti(it.Serial)) continue;
                            if (foundMulti && it.Z <= multiZ) continue;
                            foundMulti = true;
                            multiZ = it.Z;
                            multiGraphic = it.Graphic;
                            multiHue = it.Hue;
                        }
                        if (foundMulti) {
                            if (multiHue == 0) {
                                color = multiGraphic;
                                isLand = false;
                            } else color = multiHue + 0x4000;
                        }
                        if (!isLand) color += 0x4000;
                        ushort pixel;
                        if (isLand && color > 0x4000) {
                            var hue = color - 0x4000;
                            if (hue != 0 && assets.TryHueRamp(hue - 1, out var ramp) && ramp != null && ramp.Length > 16)
                                pixel = (ushort)(ramp[16] | 0x8000);
                            else pixel = 0xC000;
                        } else if (!assets.TryRadarColor(color, out pixel)) continue;
                        var px = wx - lastX + centerX;
                        var py = wy - lastY;
                        Plot(px - py, px + py, pixel);
                    }
                }
            }
        }
    }

    void Plot(int gx, int gy, ushort color) {
        if (MissedY(gx, gy, color)) return;
        MissedY(gx, gy + 1, color);
    }

    bool MissedY(int gx, int gy, ushort color) {
        if ((uint)gx >= (uint)Width) return false;
        if ((uint)gy >= (uint)Height) return true;
        var i = (gy * Width + gx) * 2;
        var cur = (ushort)(_pixels[i] | (_pixels[i + 1] << 8));
        if ((cur & 0x7FFF) != Hole) return false;
        _pixels[i] = (byte)color;
        _pixels[i + 1] = (byte)(color >> 8);
        return false;
    }

    void DrawDots(IGumpArt sink, int x, int y) {
        var serial = UOLoginNet.PlayerSerial;
        var cx = x + (Width >> 1);
        var cy = y + (Height >> 1);
        for (var i = 0; i < _mobiles.Count; i++) {
            var m = _mobiles[i];
            if (m.Serial == serial) continue;
            var xx = m.X - _px;
            var yy = m.Y - _py;
            sink.Draw(MobileDot, cx + xx - yy, cy + xx + yy, 2, 2, RedDot, 2, 2, false, Notoriety.GetHue((NotorietyFlag)m.Notoriety));
        }
        sink.DrawRaw(PlayerDot, cx, cy, 2, 2, WhiteDot, 2, 2);
    }

    int Slot() {
        var id = ((long)_px << 32) | (uint)_py | ((long)_facet << 48);
        if (_large) id |= 1L << 62;
        if (!_slots.TryGetValue(id, out var n)) {
            n = _slotCount++;
            if ((uint)n >= 0x00FFFFFEu) n = 0x00FFFFFD;
            _slots[id] = n;
        }
        return n;
    }

    public override bool Contains(int x, int y) {
        if (_frame == null) return false;
        if (x >= 0 && y >= 0 && x < Width && y < Height) {
            var pos = (y * Width) + x;
            var i = pos * 2;
            if (i + 1 < _frame.Length)
                return (ushort)(_frame[i] | (_frame[i + 1] << 8)) != 0;
        }
        return false;
    }
}
