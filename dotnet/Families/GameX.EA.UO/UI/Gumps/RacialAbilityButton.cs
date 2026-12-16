// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO RacialAbilityButton. One gump per graphic. The picture is that graphic at hue 0.
/// Right-click closes. CanMove is set. Shift-click from the book creates it 20 pixels up and left of the mouse.
/// A second Shift-click of the same graphic shows this one instead of adding another.
/// Double-click sends Send_ToggleGargoyleFlying when the graphic is 0x5DDA. It does not read the body.
/// Any other graphic does not send. The picture shows Tooltip while the mouse is over it and the mouse is not dragging.
/// The text is Binary_StringTable.GetString of cliloc 1112198 plus Graphic minus 0x5DD0, max width 150. An empty string clears the tip and does not draw.
/// </summary>
public sealed class RacialAbilityButton : Gump {
    readonly Tooltip _tip;

    public RacialAbilityButton(World world, ushort graphic) : base(world, 0, 0) {
        _tip = new Tooltip(world);
        Graphic = graphic;
        CanMove = true;
        AcceptMouseInput = true;
        CanCloseWithRightClick = true;
        var pic = new GumpPic(0, 0, graphic, 0) { AcceptMouseInput = false, CanMove = true };
        if (pic.IsDisposed) return;
        Add(pic);
        Width = pic.Width;
        Height = pic.Height;
    }

    public ushort Graphic { get; }

    public override bool Draw(int x, int y) {
        var drawn = base.Draw(x, y);
        if (drawn) ShowTip();
        return drawn;
    }

    // ClassicUO sets the picture tooltip to cliloc 1112198 + (Graphic - 0x5DD0).
    void ShowTip() {
        string text = null;
        if (!Mouse.IsDragging) {
            for (var c = UIManager.MouseOverControl; c != null; c = c.Parent) {
                if (c != this) continue;
                text = Binary_StringTable.GetString(1112198 + (Graphic - 0x5DD0));
                break;
            }
        }
        if (string.IsNullOrEmpty(text)) {
            _tip.Clear();
            return;
        }
        if (_tip.IsEmpty || _tip.Text != text) _tip.SetText(text, 150);
        _tip.Draw(UIManager.MouseX, UIManager.MouseY + 24);
    }

    /// <summary>One button per graphic. Brings that one to the front.</summary>
    public static bool ShowExisting(ushort graphic) {
        var list = UIManager.Gumps;
        for (var n = list.First; n != null; n = n.Next) {
            if (!(n.Value is RacialAbilityButton g) || g.IsDisposed || g.Graphic != graphic) continue;
            g.IsVisible = true;
            if (n != list.First) {
                list.Remove(n);
                list.AddFirst(g);
            }
            return true;
        }
        return false;
    }

    public override bool OnMouseDoubleClick(int x, int y) {
        if (Graphic != 0x5DDA) return false;
        UOLoginNet.Send(OutgoingPackets.Send_ToggleGargoyleFlying());
        return true;
    }
}
