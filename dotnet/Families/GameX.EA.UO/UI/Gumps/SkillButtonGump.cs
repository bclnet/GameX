// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System.Xml;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO SkillButtonGump. The frame is ResizePic 0x24B8, 88 by 44.
/// The name is unicode, hue 0, font 1, centered in the frame.
/// Left click calls UOLoginNet.UseSkill with the same index the skills window sends.
/// Right-click closes. CanMove is set. One button exists per index.
/// Gump has no GumpType property. This gump stores GumpType.SkillButton.
/// </summary>
public sealed class SkillButtonGump : AnchorableGump {
    readonly int _index;

    public SkillButtonGump(World world, int index, string name, int x, int y) : base(world, 0, 0) {
        _index = index;
        X = x;
        Y = y;
        GumpType = GameX.EA.UO.GumpType.SkillButton;
        CanMove = true;
        AcceptMouseInput = true;
        CanCloseWithRightClick = true;
        Width = 88;
        Height = 44;
        WantUpdateSize = false;
        WidthMultiplier = 2;
        HeightMultiplier = 1;
        GroupMatrixWidth = 44;
        GroupMatrixHeight = 44;
        AnchorType = ANCHOR_TYPE.SPELL;
        Add(new ResizePic(0x24B8) { Width = Width, Height = Height, AcceptMouseInput = false, CanMove = true });
        var label = new Label(name, true, 0, 1) { CanMove = true };
        var lx = (Width - label.Width) >> 1;
        if (lx < 4) lx = 4;
        label.X = lx;
        label.Y = (Height >> 1) - (label.Height >> 1);
        Add(label);
    }

    public GumpType GumpType { get; }

    public int Index => _index;

    public override void Save(XmlTextWriter writer) {
        base.Save(writer);
        writer.WriteAttributeString("id", _index.ToString());
    }

    public static SkillButtonGump Find(int index) {
        for (var n = UIManager.Gumps.Last; n != null; n = n.Previous)
            if (n.Value is SkillButtonGump g && !g.IsDisposed && g.Index == index) return g;
        return null;
    }

    /// <summary>The button is already open. Bring it to the front.</summary>
    public void Show() {
        if (IsDisposed) return;
        IsVisible = true;
        UIManager.Gumps.Remove(this);
        UIManager.Add(this);
    }

    public override void OnMouseClick(int x, int y) {
        if (UOSettings.GetBool("CastSpellsByOneClick", false) && !GameController.Alt)
            UOLoginNet.UseSkill(_index);
    }

    public override bool OnMouseDoubleClick(int x, int y, int button) {
        if (UOSettings.GetBool("CastSpellsByOneClick", false) || button != 1 || GameController.Alt)
            return false;
        UOLoginNet.UseSkill(_index);
        return true;
    }
}
