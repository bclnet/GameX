// SPDX-License-Identifier: BSD-2-Clause

using GameX;
using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using OpenX.Gfx;
using System;
using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO MapGump. 0x90 or 0xF5 opens it. 0x56 updates it.
/// Frame 0x1432, plot 0x1398, stop 0x1399, clear 0x139A, pin 0x139B, mark 0x139D.
/// The picture is Binary_MultiMap from the UO archive. Create returns the BGRA1555 pixels.
/// DrawRaw paints them at (24, 31) for the packet width and height, ClassicUO's hit box.
/// A 0xF5, or a client at 3.0.8z or newer, uses the facet file when that index exists.
/// Otherwise the picture is Multimap.rle and the packet bounds are shifted right by 1.
/// The sink key is 0x56200000. DrawRaw keeps the first upload, so a new picture takes the next slot.
/// Plot and stop queue Send_MapMessage action 6 with the plot state. Clear queues action 5 with pin 0. Both send x -24 and y -31.
/// </summary>
public sealed class MapGump : Gump {
    const byte ActionAdd = 1;
    const byte ActionClear = 5;
    const byte ActionPlot = 7;
    const int CacheKey = 0x56200000;
    const int LineKey = 0x56300000;
    const int MapX = 24;
    const int MapY = 31;
    static readonly byte[] White = [0xFF, 0xFF];

    static readonly Dictionary<string, Binary_MultiMap> _maps = new(StringComparer.OrdinalIgnoreCase);
    static string[] _facets;
    static int _nextKey;

    readonly ResizePic _frame;
    readonly Button _plot, _stop, _clear;
    readonly GumpPic _mark;
    readonly List<Control> _pins = [];
    Control _currentPin;
    Mouse.Point _lastPoint;
    int _pinTimer;
    byte[] _pixels;
    int _width, _height, _plotState, _srcW, _srcH, _key;

    public MapGump(World world, UOMapState state) : base(world, state.Serial, state.Serial) {
        CanMove = true;
        CanCloseWithRightClick = true;
        AcceptMouseInput = false;
        WantUpdateSize = false;
        _frame = new ResizePic(0x1432);
        Add(_frame);
        _plot = new Button((int)MapButton.PlotCourse, 0x1398, 0x1398) { ButtonAction = ButtonAction.Activate };
        _stop = new Button((int)MapButton.StopPlotting, 0x1399, 0x1399) { ButtonAction = ButtonAction.Activate };
        _clear = new Button((int)MapButton.ClearCourse, 0x139A, 0x139A) { ButtonAction = ButtonAction.Activate };
        if (!_plot.IsDisposed) Add(_plot);
        if (!_stop.IsDisposed) Add(_stop);
        if (!_clear.IsDisposed) Add(_clear);
        _mark = new GumpPic(0, 0, 0x139D, 0);
        if (!_mark.IsDisposed) Add(_mark);
        Show(state);
    }

    /// <summary>One map for this serial. A second 0x90 replaces the size and clears the pins.</summary>
    public static void Open(World world, UOMapState state) {
        var open = UIManager.GetGump<MapGump>(state.Serial);
        if (open == null) UIManager.Add(new MapGump(world, state));
        else open.Show(state);
        if (UOLoginNet.HasItem(state.Serial)) UOLoginNet.NoteOpened(state.Serial);
    }

    /// <summary>0x56. Ignored when that map is not open, which is what ClassicUO does.</summary>
    public static void OnData(UOMapData data) {
        var open = UIManager.GetGump<MapGump>(data.Serial);
        if (open == null) return;
        switch (data.Action) {
            case ActionAdd: open.AddPin(data.X, data.Y); break;
            case ActionClear: open.ClearPins(); break;
            case ActionPlot: open.SetPlotState(data.PlotState); break;
        }
    }

    public int PlotState => _plotState;

    public override void OnButtonClick(int buttonID) {
        switch ((MapButton)buttonID) {
            case MapButton.PlotCourse:
            case MapButton.StopPlotting:
                UOLoginNet.Send(OutgoingPackets.Send_MapMessage(LocalSerial, 6, (byte)_plotState, unchecked((ushort)-24), unchecked((ushort)-31)));
                SetPlotState(_plotState == 0 ? 1 : 0);
                break;
            case MapButton.ClearCourse:
                UOLoginNet.Send(OutgoingPackets.Send_MapMessage(LocalSerial, 5, 0, unchecked((ushort)-24), unchecked((ushort)-31)));
                ClearPins();
                break;
        }
    }

    /// <summary>ClassicUO MapGump.Update. A held pin follows LDragOffset and stays inside the picture. No packet.</summary>
    public override void Update() {
        base.Update();
        if (_currentPin == null) return;
        var off = Mouse.LDragOffset;
        if ((off.X == 0 && off.Y == 0) || (off.X == _lastPoint.X && off.Y == _lastPoint.Y)) return;
        _currentPin.X += off.X - _lastPoint.X;
        _currentPin.Y += off.Y - _lastPoint.Y;
        if (_currentPin.X < MapX) _currentPin.X = MapX;
        else if (_currentPin.X >= _width) _currentPin.X = _width;
        if (_currentPin.Y < MapY) _currentPin.Y = MapY;
        else if (_currentPin.Y >= _height) _currentPin.Y = _height;
        _lastPoint = off;
    }

    /// <summary>ClassicUO MapGump.OnMouseDown. Screen x,y. A pin is the GumpPic or a child whose Parent is that pin.</summary>
    public override void OnMouseDown(int x, int y, int button) {
        _pinTimer = (int)(Time.Ticks + 300);
        if (_plotState == 0) return;
        var over = UIManager.MouseOverControl;
        if (over == null) return;
        if (_pins.Contains(over)) _currentPin = over;
        else if (over.Parent != null && _pins.Contains(over.Parent)) _currentPin = over.Parent;
    }

    /// <summary>ClassicUO hit-box mouse up plus MapGump.OnMouseUp. Screen x,y become picture-local lx, ly.</summary>
    public override void OnMouseUp(int x, int y, int button) {
        var lx = x - X - MapX;
        var ly = y - Y - MapY;
        if (lx >= 0 && ly >= 0 && lx < _width && ly < _height) {
            var off = Mouse.LDragOffset;
            if (Math.Abs(off.X) < 5 && Math.Abs(off.Y) < 5 && _plotState != 0 && _currentPin == null && _pinTimer > Time.Ticks) {
                UOLoginNet.Send(OutgoingPackets.Send_MapMessage(LocalSerial, ActionAdd, 0, (ushort)(lx + 5), (ushort)ly));
                AddPin(lx + 5, ly);
            }
        }
        _currentPin = null;
        _lastPoint = default;
    }

    void Show(UOMapState state) {
        _width = state.Width;
        _height = state.Height;
        Width = _width;
        Height = _height;
        if (!_frame.IsDisposed) {
            _frame.Width = _width + 44;
            _frame.Height = _height + 61;
        }
        Place(_plot, (_width - 100) >> 1, 5);
        Place(_stop, (_width - 70) >> 1, 5);
        Place(_clear, (_width - 66) >> 1, _height + 37);
        if (!_mark.IsDisposed) {
            _mark.X = _width - 20;
            _mark.Y = _height - 20;
        }
        LoadPicture(state);
        ClearPins();
        SetPlotState(0);
    }

    static void Place(Button button, int x, int y) {
        if (button == null || button.IsDisposed) return;
        button.X = x;
        button.Y = y;
    }

    void AddPin(int x, int y) {
        var pin = new GumpPic(x, y, 0x139B, 0);
        if (pin.IsDisposed) return;
        // ClassicUO PinControl.CanMove is false, so a pin press does not drag the map.
        pin.CanMove = false;
        pin.X += pin.Width + 5;
        pin.Y += pin.Height;
        var text = new Label((_pins.Count + 1).ToString(), false, 0, 0);
        text.X = -text.Width - 1;
        pin.Add(text);
        Add(pin);
        _pins.Add(pin);
    }

    void ClearPins() {
        foreach (var pin in _pins) {
            pin.Parent = null;
            pin.Dispose();
        }
        _pins.Clear();
    }

    void SetPlotState(int state) {
        _plotState = state;
        var plot = _plotState == 0;
        var edit = _plotState == 1;
        Show(_plot, plot);
        Show(_stop, edit);
        Show(_clear, edit);
    }

    static void Show(Button button, bool on) {
        if (button == null || button.IsDisposed) return;
        button.IsVisible = on;
        button.IsEnabled = on;
    }

    /// <summary>Frame first, then the map, then the course, then the buttons and pins so they stay above the picture.</summary>
    public override bool Draw(int x, int y) {
        if (IsDisposed || !IsVisible) return false;
        var n = Children.Count;
        if (n > 0 && Children[0] is ResizePic frame && frame.IsVisible && (frame.Page == 0 || frame.Page == ActivePage))
            frame.Draw(x + frame.X, y + frame.Y);
        var sink = GumpArt.Sink;
        if (sink != null && _pixels != null && _srcW > 0 && _srcH > 0 && _width > 0 && _height > 0)
            sink.DrawRaw(_key, x + MapX, y + MapY, _width, _height, _pixels, _srcW, _srcH);
        if (sink != null) DrawCourse(sink, x, y);
        var over = UIManager.MouseOverControl;
        for (var i = 0; i < _pins.Count; i++) {
            if (_pins[i] is GumpPic pin)
                pin.Hue = over == pin || (over != null && over.Parent == pin) ? (ushort)0x35 : (ushort)0;
        }
        for (var i = 1; i < n; i++) {
            var c = Children[i];
            if (c.IsVisible && (c.Page == 0 || c.Page == ActivePage))
                c.Draw(x + c.X, y + c.Y);
        }
        return true;
    }

    /// <summary>ClassicUO MapGump.AddToRenderLists. White width-1 line from pin i to pin i+1.</summary>
    void DrawCourse(IGumpArt sink, int x, int y) {
        for (var i = 0; i + 1 < _pins.Count; i++) {
            var c0 = _pins[i];
            var c1 = _pins[i + 1];
            PlotLine(sink, x + c0.X, y + c0.Y, x + c1.X, y + c1.Y);
        }
    }

    void PlotLine(IGumpArt sink, int x1, int y1, int x2, int y2) {
        var dx = x2 - x1;
        var dy = y2 - y1;
        var steps = (int)Math.Sqrt(dx * dx + dy * dy);
        if (steps < 1) return;
        for (var i = 0; i <= steps; i++) {
            var t = i / (float)steps;
            sink.DrawRaw(LineKey, (int)(x1 + dx * t), (int)(y1 + dy * t), 1, 1, White, 1, 1);
        }
    }

    void LoadPicture(UOMapState state) {
        _pixels = null;
        _srcW = _srcH = 0;
        try {
            var ver = UltimaOnline.Current != null ? UltimaOnline.Current.Version : default;
            var useFacet = state.Packet == 0xF5 || ver >= ClientVersion.CV_308Z;
            Binary_MultiMap map = null;
            var half = true;
            if (useFacet) {
                var names = FacetNames();
                if (state.Facet < names.Length) {
                    map = Decoded(names[state.Facet]);
                    if (map != null) half = false;
                }
            }
            if (map == null) map = Decoded("Multimap.rle");
            if (map == null) return;
            var raw = map.Create<byte[]>("", o => o is TextureAsBytes b ? b.Bytes : null);
            if (raw == null) return;
            var x0 = (int)state.StartX;
            var y0 = (int)state.StartY;
            var x1 = (int)state.EndX;
            var y1 = (int)state.EndY;
            if (half) { x0 >>= 1; y0 >>= 1; x1 >>= 1; y1 >>= 1; }
            else {
                if (x1 <= 0) x1 = state.Width;
                if (y1 <= 0) y1 = state.Height;
            }
            if (x1 <= x0) x1 = x0 + 1;
            if (y1 <= y0) y1 = y0 + 1;
            _pixels = Crop(raw, map.Width, map.Height, x0, y0, x1, y1, out _srcW, out _srcH);
            if (_pixels != null) _key = CacheKey | (_nextKey++ & 0x000FFFFF);
        }
        catch { _pixels = null; }
    }

    static Binary_MultiMap Decoded(string path) {
        if (string.IsNullOrEmpty(path)) return null;
        if (_maps.TryGetValue(path, out var hit)) return hit;
        try {
            var arc = Database.Archive;
            if (arc == null || !arc.Contains(path)) return null;
            var map = arc.GetAsset<Binary_MultiMap>(path, throwOnError: false).GetAwaiter().GetResult();
            if (map == null || map.Width <= 0 || map.Height <= 0) return null;
            _maps[path] = map;
            return map;
        }
        catch { return null; }
    }

    /// <summary>Top-level facet0*.mul, in path order, matching ClassicUO's facet list.</summary>
    static string[] FacetNames() {
        if (_facets != null) return _facets;
        var names = new List<string>();
        try {
            var arc = Database.Archive;
            if (arc != null)
                foreach (var file in EachFile(arc)) {
                    var path = file.Path;
                    if (string.IsNullOrEmpty(path)) continue;
                    if (path.IndexOf('/') >= 0 || path.IndexOf('\\') >= 0) continue;
                    if (!path.EndsWith(".mul", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!path.StartsWith("facet0", StringComparison.OrdinalIgnoreCase)) continue;
                    names.Add(path);
                }
        }
        catch { }
        names.Sort(StringComparer.Ordinal);
        return _facets = names.ToArray();
    }

    static IEnumerable<FileSource> EachFile(Archive arc) {
        if (arc is MultiArchive multi) {
            foreach (var child in multi.Archives)
                foreach (var file in EachFile(child))
                    yield return file;
            yield break;
        }
        if (arc is BinaryArchive bin && bin.Files != null)
            foreach (var file in bin.Files)
                if (file != null) yield return file;
    }

    static byte[] Crop(byte[] src, int srcW, int srcH, int x0, int y0, int x1, int y1, out int w, out int h) {
        w = h = 0;
        if (src == null || srcW <= 0 || srcH <= 0 || (long)srcW * srcH * 2 > src.Length) return null;
        if (x0 < 0) x0 = 0;
        if (y0 < 0) y0 = 0;
        if (x0 > srcW) x0 = srcW;
        if (y0 > srcH) y0 = srcH;
        if (x1 > srcW) x1 = srcW;
        if (y1 > srcH) y1 = srcH;
        w = x1 - x0;
        h = y1 - y0;
        if (w <= 0 || h <= 0) { w = h = 0; return null; }
        if (x0 == 0 && y0 == 0 && w == srcW && h == srcH) return src;
        var pixels = new byte[w * h * 2];
        var row = w * 2;
        for (var y = 0; y < h; y++) {
            var srcOfs = (int)(((long)(y0 + y) * srcW + x0) * 2);
            Buffer.BlockCopy(src, srcOfs, pixels, y * row, row);
        }
        return pixels;
    }

    enum MapButton { PlotCourse, StopPlotting, ClearCourse }
}
