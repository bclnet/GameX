// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System.Xml;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO Gump. The 0xB1 reply lives on ServerGump. Dispose clears Opened when the item exists.
/// World.Items is a typed item list now.
/// </summary>
public class Gump : Control {
    public Gump(World world, uint local, uint server) {
        World = world;
        LocalSerial = local;
        ServerSerial = server;
        AcceptMouseInput = false;
        AcceptKeyboardInput = false;
    }

    public World World { get; }
    public bool InvalidateContents { get; set; }
    public bool IsFromServer { get; set; }

    public void RequestUpdateContents() => InvalidateContents = true;

    /// <summary>Right-click close. A server gump replies before it disposes.</summary>
    public virtual void CloseWithRightClick() {
        if (!CanCloseWithRightClick || IsDisposed) return;
        Dispose();
    }

    public override void Update() {
        if (InvalidateContents) {
            UpdateContents();
            InvalidateContents = false;
        }
        if (ActivePage == 0) ActivePage = 1;
        base.Update();
    }

    public override bool Draw(int x, int y) => IsVisible && base.Draw(x, y);

    /// <summary>ClassicUO Gump.Save. type, x, y, serial. Subclasses add extra attributes.</summary>
    public virtual void Save(XmlTextWriter writer) {
        if (writer == null) return;
        writer.WriteAttributeString("type", ((int)GumpLayout.TypeOf(this)).ToString());
        writer.WriteAttributeString("x", X.ToString());
        writer.WriteAttributeString("y", Y.ToString());
        writer.WriteAttributeString("serial", LocalSerial.ToString());
    }

    /// <summary>ClassicUO Gump.Restore. Empty unless a subclass stores extra attributes.</summary>
    public virtual void Restore(XmlElement xml) { }

    /// <summary>ClassicUO Gump.OnDragEnd. A quarter of the gump stays on screen. This client has no Camera, so the backbuffer is ClientBounds.</summary>
    public virtual void OnDragEnd() {
        var s = Mouse.Current;
        var bw = s.BufW > 0 ? s.BufW : 640;
        var bh = s.BufH > 0 ? s.BufH : 480;
        var halfWidth = Width - (Width >> 2);
        var halfHeight = Height - (Height >> 2);
        if (X < -halfWidth) X = -halfWidth;
        if (Y < -halfHeight) Y = -halfHeight;
        if (X > bw - (Width - halfWidth)) X = bw - (Width - halfWidth);
        if (Y > bh - (Height - halfHeight)) Y = bh - (Height - halfHeight);
    }

    public override void Dispose() {
        if (IsDisposed) return;
        if ((World.Items.ContainsKey(LocalSerial) || UOLoginNet.HasItem(LocalSerial)) && UOLoginNet.IsOpened(LocalSerial))
            UOLoginNet.ClearOpened(LocalSerial);
        base.Dispose();
    }

    protected virtual void UpdateContents() { }
}
