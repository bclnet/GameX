// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System.Xml;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO RacialAbilityButton. One gump per graphic. The picture is that graphic at hue 0.
/// Right-click closes. CanMove is set. Shift-click from the book creates it 20 pixels up and left of the mouse.
/// A second Shift-click of the same graphic shows this one instead of adding another.
/// Double-click sends Send_ToggleGargoyleFlying when the graphic is 0x5DDA and PlayerRace is 3, matching ClassicUO RaceType.GARGOYLE.
/// Any other graphic does not send. The pic tooltip is Binary_StringTable.GetString of cliloc 1112198 plus Graphic minus 0x5DD0, max width 200. An empty string clears the tip.
/// Gump has no GumpType property. This gump stores GumpType.RacialButton. ClassicUO RacialAbilityButton stays a plain Gump.
/// </summary>
public sealed class RacialAbilityButton : Gump {
    public RacialAbilityButton(World world, ushort graphic) : base(world, 0, 0) {
        Graphic = graphic;
        GumpType = GameX.EA.UO.GumpType.RacialButton;
        CanMove = true;
        CanCloseWithRightClick = true;
        var pic = new GumpPic(0, 0, graphic, 0);
        if (pic.IsDisposed) return;
        Add(pic);
        Width = pic.Width;
        Height = pic.Height;
        var text = Binary_StringTable.GetString(1112198 + (Graphic - 0x5DD0));
        if (string.IsNullOrEmpty(text)) pic.ClearTooltip();
        else pic.SetTooltip(text, 200);
    }

    public GumpType GumpType { get; }

    public ushort Graphic { get; }

    public override void Save(XmlTextWriter writer) {
        base.Save(writer);
        writer.WriteAttributeString("graphic", Graphic.ToString());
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

    public override bool OnMouseDoubleClick(int x, int y, int button) {
        // ClassicUO RacialAbilityButton.OnMouseDoubleClick sends the flying toggle, otherwise returns base.
        if (Graphic != 0x5DDA || UOLoginNet.PlayerRace != 3) return base.OnMouseDoubleClick(x, y, button);
        UOLoginNet.Send(OutgoingPackets.Send_ToggleGargoyleFlying());
        return true;
    }
}
