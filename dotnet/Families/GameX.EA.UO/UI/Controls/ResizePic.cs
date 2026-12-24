// SPDX-License-Identifier: BSD-2-Clause

using System;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO ResizePic. Pieces is how many of the nine graphics have an index size.
/// Draw paints the nine-slice through GumpArt.Sink.
/// </summary>
public class ResizePic : Control {
    public ResizePic(ushort graphic) {
        CanMove = true;
        CanCloseWithRightClick = true;
        AcceptMouseInput = true;
        Graphic = graphic;
        for (Pieces = 0; Pieces < 9; Pieces++)
            if (!GumpMetrics.TrySize((ushort)(graphic + Pieces), out _, out _)) break;
    }

    public ushort Graphic { get; }
    public int Pieces { get; }

    public override bool Contains(int x, int y) {
        Size(0, out var b0w, out var b0h);
        Size(1, out var b1w, out var b1h);
        Size(2, out var b2w, out var b2h);
        Size(3, out var b3w, out var b3h);
        Size(5, out var b4w, out var b4h);
        Size(6, out var b5w, out var b5h);
        Size(7, out var b6w, out var b6h);
        Size(8, out var b7w, out var b7h);
        Size(4, out var b8w, out var b8h);
        var offsetTop = Math.Max(b0h, b2h) - b1h;
        var offsetBottom = Math.Max(b5h, b7h) - b6h;
        var offsetLeft = Math.Abs(Math.Max(b0w, b5w) - b2w);
        var offsetRight = Math.Max(b2w, b7w) - b4w;
        if (PixelsInXY(b0w, b0h, Graphic, x, y)) return true;
        var DW = Width - b0w - b2w;
        if (DW >= 1 && PixelsInXY(b1w, b1h, (ushort)(Graphic + 1), x - b0w, y, DW)) return true;
        if (PixelsInXY(b2w, b2h, (ushort)(Graphic + 2), x - (Width - b2w), y - offsetTop)) return true;
        var DH = Height - b0h - b5h;
        if (DH >= 1 && PixelsInXY(b3w, b3h, (ushort)(Graphic + 3), x, y - b0h, 0, DH)) return true;
        DH = Height - b2h - b7h;
        if (DH >= 1 && PixelsInXY(b4w, b4h, (ushort)(Graphic + 5), x - (Width - b4w), y - b2h, 0, DH)) return true;
        if (PixelsInXY(b5w, b5h, (ushort)(Graphic + 6), x, y - (Height - b5h))) return true;
        DW = Width - b5w - b2w;
        if (DH >= 1 && PixelsInXY(b6w, b6h, (ushort)(Graphic + 7), x - b5w, y - (Height - b6h - offsetBottom), DW)) return true;
        if (PixelsInXY(b7w, b7h, (ushort)(Graphic + 8), x - (Width - b7w), y - (Height - b7h))) return true;
        DW = Width - b0w - b2w;
        DW += offsetLeft + offsetRight;
        DH = Height - b2h - b7h;
        if (DW >= 1 && DH >= 1 && PixelsInXY(b8w, b8h, (ushort)(Graphic + 4), x - b0w, y - b0h, DW, DH)) return true;
        return false;
    }

    bool PixelsInXY(int bw, int bh, ushort graphic, int x, int y, int width = 0, int height = 0) {
        if (x < 0 || y < 0 || width > 0 && x >= width || height > 0 && y >= height) return false;
        if (bw == 0 || bh == 0) return false;
        var textureWidth = bw;
        var textureHeight = bh;
        if (width == 0) width = textureWidth;
        if (height == 0) height = textureHeight;
        while (x >= textureWidth && width >= textureWidth) {
            x -= textureWidth;
            width -= textureWidth;
        }
        if (x < 0 || x > width) return false;
        while (y >= textureHeight && height >= textureHeight) {
            y -= textureHeight;
            height -= textureHeight;
        }
        if (y < 0 || y > height) return false;
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null || !assets.TryGumpPixels(graphic, out var px, out var gw, out var gh) || px == null) return false;
        if ((uint)x >= (uint)gw || (uint)y >= (uint)gh) return false;
        var i = (y * gw + x) * 2;
        if (i + 1 >= px.Length) return false;
        return (px[i + 1] & 0x80) != 0;
    }

    public override bool Draw(int x, int y) {
        if (IsDisposed || !IsVisible) return false;
        Size(0, out var tlW, out var tlH);
        Size(1, out _, out var tH);
        Size(2, out var trW, out var trH);
        Size(3, out var lW, out _);
        Size(5, out var rW, out _);
        Size(6, out var blW, out var blH);
        Size(7, out _, out var bH);
        Size(8, out var brW, out var brH);
        var offsetTop = Math.Max(tlH, trH) - tH;
        var offsetBottom = Math.Max(blH, brH) - bH;
        var offsetLeft = Math.Abs(Math.Max(tlW, blW) - trW);
        var offsetRight = Math.Max(trW, brW) - rW;
        Pic(0, x, y, tlW, tlH, false);
        Pic(1, x + tlW, y, Width - tlW - trW, tH, true);
        Pic(2, x + Width - trW, y + offsetTop, trW, trH, false);
        Pic(3, x, y + tlH, lW, Height - tlH - blH, true);
        Pic(5, x + Width - rW, y + trH, rW, Height - trH - brH, true);
        Pic(6, x, y + Height - blH, blW, blH, false);
        Pic(7, x + blW, y + Height - bH - offsetBottom, Width - blW - brW, bH, true);
        Pic(8, x + Width - brW, y + Height - brH, brW, brH, false);
        Pic(4, x + tlW, y + tlH, Width - tlW - trW + offsetLeft + offsetRight, Height - trH - brH, true);
        return base.Draw(x, y);
    }

    void Size(int n, out int w, out int h) {
        w = h = 0;
        if (n >= Pieces) return;
        GumpMetrics.TrySize((ushort)(Graphic + n), out w, out h);
    }

    void Pic(int n, int x, int y, int dw, int dh, bool tile) {
        if (n >= Pieces || dw < 1 || dh < 1) return;
        GumpArtDraw.Pic((ushort)(Graphic + n), x, y, dw, dh, tile);
    }
}
