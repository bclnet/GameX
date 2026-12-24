// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

/// <summary>ClassicUO GumpPicBase. Size comes from the gump index, not a texture.</summary>
public abstract class GumpPicBase : Control {
    ushort _graphic;

    protected GumpPicBase() {
        CanMove = true;
        AcceptMouseInput = true;
    }

    public ushort Graphic {
        get => _graphic;
        set {
            _graphic = value;
            if (!GumpMetrics.TrySize(_graphic, out var w, out var h)) {
                Dispose();
                return;
            }
            Width = w;
            Height = h;
        }
    }

    public ushort Hue { get; set; }
    public bool IsPartialHue { get; set; }

    public override bool Contains(int x, int y) {
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null || !assets.TryGumpPixels(_graphic, out var px, out var w, out var h) || px == null) return false;
        if ((uint)x < (uint)w && (uint)y < (uint)h) {
            var i = (y * w + x) * 2;
            if (i + 1 < px.Length && (px[i + 1] & 0x80) != 0) return true;
        }
        for (var i = 0; i < Children.Count; i++) {
            var c = Children[i];
            // might be wrong x, y. They should be calculated by position
            if (c.Contains(x, y)) return true;
        }
        return false;
    }
}

/// <summary>ClassicUO GumpPic. Draw hands the graphic to GumpArt.Sink.</summary>
public class GumpPic : GumpPicBase {
    public GumpPic(int x, int y, ushort graphic, ushort hue) {
        X = x;
        Y = y;
        Graphic = graphic;
        Hue = hue;
    }

    public bool ContainsByBounds { get; set; }

    public override bool Contains(int x, int y) => ContainsByBounds || base.Contains(x, y);

    public override bool Draw(int x, int y) {
        if (IsDisposed || !IsVisible) return false;
        GumpArtDraw.Pic(Graphic, x, y, Width, Height, false, Hue);
        return base.Draw(x, y);
    }
}

/// <summary>ClassicUO VirtueGumpPic. Double-click sends the virtue gump response.</summary>
public class VirtueGumpPic : GumpPic {
    public VirtueGumpPic(int x, int y, ushort graphic, ushort hue) : base(x, y, graphic, hue) { }

    public override bool OnMouseDoubleClick(int x, int y, int button) {
        if (button == 1) {
            UOLoginNet.Send(OutgoingPackets.Send_VirtueGumpResponse(UOLoginNet.PlayerSerial, Graphic));
            return true;
        }
        return base.OnMouseDoubleClick(x, y, button);
    }
}
