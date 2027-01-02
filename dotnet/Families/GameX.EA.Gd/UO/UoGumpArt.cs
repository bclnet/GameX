using GameX;
using GameX.EA.Clients.UO;
using GameX.EA.UO;
using Godot;
using OpenX;
using OpenX.Client;
using System;
using System.Collections.Generic;
using GdControl = Godot.Control;

namespace GameX.EA.Gd.UO;

/// <summary>
/// Uploads UO gump pixels to ImageTexture and draws them on a Control. Lives here because
/// GameX.EA and GameX.EA.UO are netstandard2.1 and do not reference GodotSharp. Not an OpenX type.
/// </summary>
public sealed class UoGumpArt : IGumpArt {
    readonly GdControl _canvas;
    readonly Dictionary<ushort, ImageTexture> _cache = [];
    readonly Dictionary<int, ImageTexture> _raw = [];
    readonly Dictionary<(ushort graphic, ushort hue), ImageTexture> _tinted = [];
    readonly List<Cmd> _cmds = [];

    struct Cmd {
        public Texture2D Tex;
        public Rect2 Dest;
        public Rect2 Src;
        public Color Color;
        public bool Tile;
        public string Text;
    }

    public UoGumpArt(GdControl canvas) => _canvas = canvas;

    public static bool Attach(IClientHost host) {
        var canvas = host.GetType().GetProperty("Canvas")?.GetValue(host) as GdControl ?? host as GdControl;
        if (canvas == null) return false;
        var art = new UoGumpArt(canvas);
        GumpArt.Sink = art;
        UoMouse.Attach(canvas);
        UoKeys.Attach(canvas);
        var t = host.GetType();
        var client = t.GetProperty("Client")?.GetValue(host);
        if (client != null)
            client.GetType().GetField("LoginFactory")?.SetValue(client, (Func<SceneBase>)(() => UOLogin.Create((GameClient)client)));
        t.GetField("TickHook")?.SetValue(host, (Action)UoKeys.Poll);
        t.GetField("PaintHook")?.SetValue(host, (Action)(() => art.Paint(canvas)));
        t.GetField("SceneHook")?.SetValue(host, (Action<SceneBase>)(s => UoKeys.Scene = s));
        GameController.ApplyHostVideo();
        return true;
    }

    public static void SetRefreshRate(int rate) {
        if (rate < 12) rate = 12;
        else if (rate > 250) rate = 250;
        Godot.Engine.MaxFps = rate;
    }

    public static void SetWindowBorderless(bool borderless) =>
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, borderless);

    public static void SetReduceFPSWhenInactive(bool reduce) { }

    public static void SetMouseVisible(bool visible) =>
        Input.MouseMode = visible ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Hidden;

    public static void SetWindowTitle(string title) {
        if (string.IsNullOrEmpty(title)) return;
        DisplayServer.WindowSetTitle(title);
    }

    public static void SetAllowUserResizing(bool allow) =>
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.ResizeDisabled, !allow);

    public static bool IsWindowMaximized() =>
        DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Maximized;

    public static void RestoreWindow() => DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);

    public static void MaximizeWindow() => DisplayServer.WindowSetMode(DisplayServer.WindowMode.Maximized);

    public void Begin() => _cmds.Clear();

    public void End() => _canvas?.QueueRedraw();

    public void Paint(GdControl canvas) {
        var face = ThemeDB.FallbackFont;
        foreach (var c in _cmds) {
            if (c.Text != null) {
                face?.DrawString(canvas.GetCanvasItem(), new Vector2(c.Dest.Position.X, c.Dest.Position.Y + 12), c.Text, HorizontalAlignment.Left, -1, 12, c.Color);
                continue;
            }
            if (c.Tex == null) continue;
            if (c.Tile) DrawTiled(canvas, c);
            else canvas.DrawTextureRectRegion(c.Tex, c.Dest, c.Src, c.Color);
        }
    }

    public void Draw(ushort graphic, int x, int y, int destWidth, int destHeight, byte[] pixels1555, int srcWidth, int srcHeight, bool tile, ushort hue = 0) {
        if (destWidth <= 0 || destHeight <= 0) return;
        ImageTexture tex;
        var color = Colors.White;
        if (hue != 0 && _tinted.TryGetValue((graphic, hue), out tex)) { }
        else if (hue != 0 && TryUploadTinted(graphic, hue, pixels1555, srcWidth, srcHeight, out tex)) { }
        else {
            if (!_cache.TryGetValue(graphic, out tex)) {
                tex = Upload(pixels1555, srcWidth, srcHeight);
                if (tex == null) return;
                _cache[graphic] = tex;
            }
            color = HueColor(hue);
        }
        _cmds.Add(new Cmd {
            Tex = tex,
            Dest = new Rect2(x, y, destWidth, destHeight),
            Src = new Rect2(0, 0, tex.GetWidth(), tex.GetHeight()),
            Color = color,
            Tile = tile,
        });
    }

    public void DrawRaw(int key, int x, int y, int destWidth, int destHeight, byte[] pixels1555, int srcWidth, int srcHeight) {
        if (destWidth <= 0 || destHeight <= 0) return;
        if (!_raw.TryGetValue(key, out var tex)) {
            tex = Upload(pixels1555, srcWidth, srcHeight);
            if (tex == null) return;
            _raw[key] = tex;
        }
        _cmds.Add(new Cmd {
            Tex = tex,
            Dest = new Rect2(x, y, destWidth, destHeight),
            Src = new Rect2(0, 0, tex.GetWidth(), tex.GetHeight()),
            Color = Colors.White,
        });
    }

    public void DrawText(int x, int y, string text, ushort hue, byte font = 1) {
        if (string.IsNullOrEmpty(text)) return;
        _cmds.Add(new Cmd {
            Dest = new Rect2(x, y, 0, 0),
            Color = HueColor(hue),
            Text = text,
        });
    }

    public int MeasureText(string text, byte font = 1) {
        if (string.IsNullOrEmpty(text)) return 0;
        var face = ThemeDB.FallbackFont;
        if (face == null) return text.Length * 6;
        return (int)face.GetStringSize(text, HorizontalAlignment.Left, -1, 12).X;
    }

    ImageTexture Upload(byte[] pixels1555, int srcWidth, int srcHeight) {
        if (pixels1555 == null || srcWidth <= 0 || srcHeight <= 0) return null;
        var count = srcWidth * srcHeight;
        if (pixels1555.Length < count * 2) return null;
        var bytes = new byte[count * 4];
        for (var i = 0; i < count; i++) {
            var c = (ushort)(pixels1555[i * 2] | (pixels1555[i * 2 + 1] << 8));
            bytes[i * 4] = (byte)(((c >> 10) & 31) * 255 / 31);
            bytes[i * 4 + 1] = (byte)(((c >> 5) & 31) * 255 / 31);
            bytes[i * 4 + 2] = (byte)((c & 31) * 255 / 31);
            bytes[i * 4 + 3] = (c & 0x8000) != 0 ? (byte)255 : (byte)0;
        }
        var img = Image.CreateFromData(srcWidth, srcHeight, false, Image.Format.Rgba8, bytes);
        return ImageTexture.CreateFromImage(img);
    }

    bool TryUploadTinted(ushort graphic, ushort hue, byte[] pixels1555, int srcWidth, int srcHeight, out ImageTexture tex) {
        tex = null;
        var uo = UltimaOnline.Current;
        if (uo == null || pixels1555 == null || srcWidth <= 0 || srcHeight <= 0 || pixels1555.Length < srcWidth * srcHeight * 2 || !uo.TryHueRamp(hue & 0x3FFF, out var ramp)) return false;
        tex = Upload(RemapHue(pixels1555, srcWidth, srcHeight, ramp, (hue & 0x8000) != 0), srcWidth, srcHeight);
        if (tex == null) return false;
        _tinted[(graphic, hue)] = tex;
        return true;
    }

    static byte[] RemapHue(byte[] pixels1555, int width, int height, ushort[] ramp, bool partial) {
        var count = width * height;
        var dest = new byte[count * 2];
        for (var i = 0; i < count; i++) {
            var c = (ushort)(pixels1555[i * 2] | (pixels1555[i * 2 + 1] << 8));
            if (c != 0) {
                var r = (c >> 10) & 31;
                var g = (c >> 5) & 31;
                var b = c & 31;
                if (!partial || r == g && g == b) {
                    c = ramp[Math.Max(r, Math.Max(g, b))];
                    if (c != 0) c |= 0x8000;
                }
            }
            dest[i * 2] = (byte)c;
            dest[i * 2 + 1] = (byte)(c >> 8);
        }
        return dest;
    }

    static Color HueColor(ushort hue) {
        if (hue == 0) return Colors.White;
        var scale = (hue & 31) / 31f;
        return new Color(scale, scale, scale, 1);
    }

    static void DrawTiled(GdControl canvas, Cmd c) {
        var srcW = c.Src.Size.X;
        var srcH = c.Src.Size.Y;
        if (srcW <= 0 || srcH <= 0) return;
        var destRight = c.Dest.Position.X + c.Dest.Size.X;
        var destBottom = c.Dest.Position.Y + c.Dest.Size.Y;
        for (var py = c.Dest.Position.Y; py < destBottom; py += srcH) {
            var th = Mathf.Min(srcH, destBottom - py);
            for (var px = c.Dest.Position.X; px < destRight; px += srcW) {
                var tw = Mathf.Min(srcW, destRight - px);
                canvas.DrawTextureRectRegion(c.Tex, new Rect2(px, py, tw, th), new Rect2(0, 0, tw, th), c.Color);
            }
        }
    }
}
