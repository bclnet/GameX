// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using GameX.EA.Structs.UO;
using System;
using System.Xml;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO UseSpellButtonGump. The graphic is SpellDefinition.GumpIconSmallID.
/// Hue is 38 while IsSpellActive is true, and 0 otherwise. CastSpell is unchanged.
/// Magery is 0x08C0, necromancy 0x5000, chivalry 0x5100, bushido 0x5420, ninjitsu 0x5320,
/// spellweaving 0x59D8, mysticism 0x5DC0, each plus the 0-based index in that book.
/// Bushido and ninjitsu are 0x20 past the page icons. Mastery is 0x0945 for 701 through 706 and 0x9B8B after.
/// CastSpellsByOneClick casts on a left click that moved fewer than 5 pixels. With the flag off, a double-click casts that spell id, the index the book already passes.
/// UIManager does not drag a child off its parent. A Shift-click on the book icon creates one of these
/// at the mouse, 22 pixels up and left, the offset ClassicUO uses. A second Shift-click of that id
/// shows the existing one instead of adding another.
/// The gump tooltip is ClilocText of GetSpellTooltip(SpellID), max width 80. Cliloc 0 clears it.
/// The button is an AnchorableGump. After the icon is added, WantUpdateSize is true, GroupMatrixWidth and GroupMatrixHeight are 44, and AnchorType is SPELL.
/// Gump has no GumpType property. This gump stores GumpType.SpellButton.
/// </summary>
public sealed class UseSpellButtonGump : AnchorableGump {
    readonly GumpPic _pic;

    public UseSpellButtonGump(World world, int spellId) : base(world, 0, 0) {
        SpellID = spellId;
        GumpType = GameX.EA.UO.GumpType.SpellButton;
        CanMove = true;
        AcceptMouseInput = true;
        CanCloseWithRightClick = true;
        var graphic = SmallIcon(spellId);
        if (graphic == 0) return;
        var hue = UOLoginNet.IsSpellActive(spellId) ? (ushort)38 : (ushort)0;
        _pic = new GumpPic(0, 0, graphic, hue) { AcceptMouseInput = false, CanMove = false };
        if (_pic.IsDisposed) {
            _pic = null;
            return;
        }
        Add(_pic);
        Width = _pic.Width;
        Height = _pic.Height;
        var cliloc = GetSpellTooltip(SpellID);
        if (cliloc != 0) SetTooltip(UOGamePackets.ClilocText(cliloc), 80);
        else ClearTooltip();
        WantUpdateSize = true;
        AcceptMouseInput = true;
        GroupMatrixWidth = 44;
        GroupMatrixHeight = 44;
        AnchorType = ANCHOR_TYPE.SPELL;
        SetInScreen();
    }

    public GumpType GumpType { get; }

    public int SpellID { get; }

    public override void Save(XmlTextWriter writer) {
        base.Save(writer);
        writer.WriteAttributeString("id", SpellID.ToString());
    }

    static int GetSpellTooltip(int id) {
        if (id >= 1 && id <= 64) return 3002011 + (id - 1);
        if (id >= 101 && id <= 117) return 1060509 + (id - 101);
        if (id >= 201 && id <= 210) return 1060585 + (id - 201);
        if (id >= 401 && id <= 406) return 1060595 + (id - 401);
        if (id >= 501 && id <= 508) return 1060610 + (id - 501);
        if (id >= 601 && id <= 616) return 1071026 + (id - 601);
        if (id >= 678 && id <= 693) return 1031678 + (id - 678);
        if (id >= 701 && id <= 706) return 1115612 + (id - 701);
        if (id >= 707 && id <= 745) return 1155896 + (id - 707);
        return 0;
    }

    public override void Update() {
        if (_pic != null && !_pic.IsDisposed) {
            var hue = UOLoginNet.IsSpellActive(SpellID) ? (ushort)38 : (ushort)0;
            if (_pic.Hue != hue) _pic.Hue = hue;
        }
        base.Update();
    }

    public override bool Draw(int x, int y) {
        if (!base.Draw(x, y)) return false;
        if (ShowEdit && GumpMetrics.TrySize(0x1086, out var gw, out _) && gw > 0) {
            var over = UIManager.MouseOverControl;
            var hue = over != null && (over == this || over.RootParent == this) ? (ushort)34 : (ushort)0;
            GumpArtDraw.Pic(0x1086, x + (Width - gw), y, 0, 0, false, hue);
        }
        return true;
    }

    public override void OnMouseClick(int x, int y) {
        base.OnMouseClick(x, y);
        var off = Mouse.LDragOffset;
        if (SpellID > 0
            && UOSettings.GetBool("CastSpellsByOneClick", false)
            && Math.Abs(off.X) < 5
            && Math.Abs(off.Y) < 5)
            UOLoginNet.CastSpell(SpellID);
    }

    public override bool OnMouseDoubleClick(int x, int y, int button) {
        if (UOSettings.GetBool("CastSpellsByOneClick", false) || button != (int)MouseButtonType.Left) return false;
        if (SpellID > 0) UOLoginNet.CastSpell(SpellID);
        return true;
    }

    bool ShowEdit => GameController.Ctrl && GameController.Alt && UOSettings.GetBool("FastSpellsAssign", false);

    int GetSpellsId() {
        var raw = SpellID % 100;
        if (raw > 78) return raw - 78;
        return raw;
    }

    string SpellNameOf() {
        if (SpellID >= 1 && SpellID <= 64) {
            var def = SpellsMagery.GetSpell(SpellID);
            if (def.Name != null) return def.Name;
        }
        if (SpellID >= 101 && SpellID <= 117) {
            var def = SpellsNecromancy.GetSpell(SpellID - 100);
            if (def.Name != null) return def.Name;
        }
        if (SpellID >= 701 && SpellID <= 745) {
            var def = SpellsMastery.GetSpell(SpellID - 700);
            if (def.Name != null) return def.Name;
        }
        return "";
    }

    public override void OnMouseUp(int x, int y, int button) {
        base.OnMouseUp(x, y, button);
        if (button == (int)MouseButtonType.Left && ShowEdit) {
            var name = SpellNameOf();
            var mCast = Macro.CreateFastMacro(name, MacroType.CastSpell, (MacroSubType)GetSpellsId() + SpellBookDefinition.GetSpellsGroup(SpellID));
            if (World.Macros.FindMacro(name) == null) World.Macros.MoveToBack(mCast);
            MacroGump.OpenMacroGump(World, name);
        }
    }

    /// <summary>One button per spell id. Brings that one to the front.</summary>
    public static bool ShowExisting(int spellId) {
        var list = UIManager.Gumps;
        for (var n = list.First; n != null; n = n.Next) {
            if (!(n.Value is UseSpellButtonGump g) || g.IsDisposed || g.SpellID != spellId) continue;
            g.IsVisible = true;
            if (n != list.First) {
                list.Remove(n);
                list.AddFirst(g);
            }
            return true;
        }
        return false;
    }

    static ushort SmallIcon(int id) {
        if (id >= 1 && id <= 64) return (ushort)(0x08C0 + (id - 1));
        if (id >= 101 && id <= 117) return (ushort)(0x5000 + (id - 101));
        if (id >= 201 && id <= 210) return (ushort)(0x5100 + (id - 201));
        if (id >= 401 && id <= 406) return (ushort)(0x5420 + (id - 401));
        if (id >= 501 && id <= 508) return (ushort)(0x5320 + (id - 501));
        if (id >= 601 && id <= 616) return (ushort)(0x59D8 + (id - 601));
        if (id >= 678 && id <= 693) return (ushort)(0x5DC0 + (id - 678));
        if (id >= 701 && id <= 706) return (ushort)(0x0945 + (id - 701));
        if (id >= 707 && id <= 745) return (ushort)(0x9B8B + (id - 707));
        return 0;
    }
}
