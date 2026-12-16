// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO's standard HealthBarGump. The static HealthBarGump is the world hits line, so this window
/// is MobileHealthGump. GumpType is HealthBar and the anchor is HEALTHBAR.
/// A party member is 115 by 55, with heal buttons 0x0938 (spell 29) and 0x0939 (spell 11), and lines 0x0028 and 0x0029.
/// The player bar is 0x0807 in war and 0x0803 in peace. Another mobile is 0x0804, or 0x0807 when flag 0x40 is set.
/// Hits, mana, and stamina are clipped with GumpArtDraw.Pic the same way the static hits line clips 0x0805.
/// Poison is 0x0808 and yellow is 0x0809, from TryHealthBar. A party overlay uses hue 63 or 353.
/// The name is a label. IsRenamable is not stored, and StbTextBox is not given keys, so rename is not sent.
/// Out of range is Chebyshev distance past ViewRange. CloseHealthBarType 1 disposes an unanchored bar when the mobile is gone, and 2 when a present mobile is dead or a gone mobile's corpse exists.
/// Party members stay open. The first out-of-range frame of a gone mobile calls CloseStatus unless that serial is LastAttack.
/// </summary>
public sealed class MobileHealthGump : AnchorableGump {
    const ushort BackPeace = 0x0803;
    const ushort BackOther = 0x0804;
    const ushort BackWar = 0x0807;
    const ushort LineRed = 0x0805;
    const ushort LineBlue = 0x0806;
    const ushort LinePoison = 0x0808;
    const ushort LineYellow = 0x0809;
    const ushort PartyRed = 0x0028;
    const ushort PartyBlue = 0x0029;
    const int Heal1 = 1;
    const int Heal2 = 2;

    GumpPic _background;
    Label _nameLabel;
    Button _heal1, _heal2;
    bool _inParty, _isDead, _outOfRange, _canChangeName, _seen;
    bool _triple, _hitsRed, _manaRed, _stamRed;
    string _name = "";
    ushort _red, _blue, _lineHue, _hitsFillGraphic, _hitsFillHue;
    int _hx, _hy, _mx, _my, _sx, _sy, _barMax;
    int _hitsFill, _manaFill, _stamFill;

    public MobileHealthGump(World world, uint serial) : base(world, serial, serial) {
        GumpType = GameX.EA.UO.GumpType.HealthBar;
        CanMove = true;
        AcceptMouseInput = true;
        CanCloseWithRightClick = true;
        WantUpdateSize = false;
        // IsRenamable is not on the mobile or the status block.
        _canChangeName = false;
        if (serial != 0) UOLoginNet.Send(OutgoingPackets.Send_StatusRequest(serial));
        Build();
    }

    public GumpType GumpType { get; private set; }

    public bool IsInactive => (_isDead || _outOfRange) && !_canChangeName;

    public override void Update() {
        if (IsDisposed) return;
        if (World.Party.Contains(LocalSerial) != _inParty) Build();
        else Refresh();
        base.Update();
    }

    public override bool Draw(int x, int y) {
        if (!base.Draw(x, y)) return false;
        Bar(x, y, _hx, _hy, _hitsRed, _hitsFillGraphic, _hitsFillHue, _hitsFill);
        if (_triple) {
            Bar(x, y, _mx, _my, _manaRed, _blue, 0, _manaFill);
            Bar(x, y, _sx, _sy, _stamRed, _blue, 0, _stamFill);
        }
        return true;
    }

    public override void OnMouseClick(int x, int y) {
        if (UOLoginNet.HasTarget || World.TargetManager.IsTargeting) {
            UOLoginNet.TargetSerial(LocalSerial);
            Mouse.LastLeftButtonClickTime = 0;
        }
        base.OnMouseClick(x, y);
    }

    public override bool OnMouseDoubleClick(int x, int y) {
        if (LocalSerial == UOLoginNet.PlayerSerial) {
            if (UIManager.GetGump<StatusGump>() == null)
                UIManager.Add(new StatusGump(World) { X = X, Y = Y });
            if (UOSettings.GetBool("StatusGumpBarMutuallyExclusive", true)) Dispose();
            return true;
        }
        if (!World.Mobiles.ContainsKey(LocalSerial)) return true;
        if (UOLoginNet.InWarMode) UOLoginNet.Attack(LocalSerial);
        else {
            var corpse = World.CorpseManager.GetCorpseObject(LocalSerial);
            UOLoginNet.Use(corpse != 0 ? corpse : LocalSerial);
        }
        return true;
    }

    public override void OnButtonClick(int buttonID) {
        if (!World.Party.Contains(LocalSerial)) return;
        var spell = buttonID == Heal1 ? 29 : buttonID == Heal2 ? 11 : 0;
        if (spell == 0) return;
        World.Party.PartyHealTimer = (long)Time.Ticks + 50;
        World.Party.PartyHealTarget = LocalSerial;
        UOLoginNet.CastSpell(spell);
        Mouse.CancelDoubleClick = true;
        Mouse.LastLeftButtonClickTime = 0;
    }

    void Build() {
        ClearChildren();
        _background = null;
        _nameLabel = null;
        _heal1 = _heal2 = null;
        _inParty = World.Party.Contains(LocalSerial);
        var player = LocalSerial == UOLoginNet.PlayerSerial;
        var graphic = BackGraphic();
        var hue = BackHue();
        _background = new GumpPic(0, 0, graphic, hue) { AcceptMouseInput = false };
        if (!_background.IsDisposed) Add(_background);
        if (_inParty) {
            ApplySize(115, 55);
            _red = PartyRed;
            _blue = PartyBlue;
            _barMax = 96;
            _triple = true;
            _hx = 18; _hy = 20;
            _mx = 18; _my = 33;
            _sx = 18; _sy = 45;
            _name = player ? "[* SELF *]" : CurrentName();
            _nameLabel = new Label(_name, false, NameHue(), 3) { X = 0, Y = -2 };
            Add(_nameLabel);
            _heal1 = new Button(Heal1, 0x0938, 0x093A, 0x0938) { X = 0, Y = 20, ButtonAction = ButtonAction.Activate };
            _heal2 = new Button(Heal2, 0x0939, 0x093A, 0x0939) { X = 0, Y = 33, ButtonAction = ButtonAction.Activate };
            Add(_heal1);
            Add(_heal2);
        }
        else if (player) {
            _red = LineRed;
            _blue = LineBlue;
            _barMax = 109;
            _triple = true;
            _hx = 34; _hy = 12;
            _mx = 34; _my = 25;
            _sx = 34; _sy = 38;
            FitBackground();
        }
        else {
            _red = LineRed;
            _blue = LineBlue;
            _barMax = 109;
            _triple = false;
            _hx = 34; _hy = 38;
            _name = CurrentName();
            _nameLabel = new Label(_name, false, NameHue(), 1) { X = 16, Y = 14 };
            Add(_nameLabel);
            FitBackground();
        }
        if (AnchorType == ANCHOR_TYPE.NONE) AnchorType = ANCHOR_TYPE.HEALTHBAR;
        Refresh();
    }

    void Refresh() {
        var wasOut = _outOfRange;
        var present = TryMobile(out var mobile);
        var close = UOSettings.GetInt("CloseHealthBarType", 0);
        if (!present) {
            if (LocalSerial != UOLoginNet.PlayerSerial && !World.Party.Contains(LocalSerial) && (close == 1 || (close == 2 && World.CorpseManager.Exists(0, LocalSerial | 0x80000000)))) {
                if (CheckIfAnchoredElseDispose()) return;
            }
            _isDead = false;
            if (!_outOfRange) {
                _outOfRange = true;
                if (UOLoginNet.LastAttack != LocalSerial) UOLoginNet.CloseStatus(LocalSerial);
            }
        }
        else {
            if (!_isDead && LocalSerial != UOLoginNet.PlayerSerial && !World.Party.Contains(LocalSerial) && UOLoginNet.IsDead(LocalSerial) && close == 2) {
                if (CheckIfAnchoredElseDispose()) return;
            }
            var dx = mobile.X - UOLoginNet.PlayerX;
            var dy = mobile.Y - UOLoginNet.PlayerY;
            if (dx < 0) dx = -dx;
            if (dy < 0) dy = -dy;
            _outOfRange = (dx > dy ? dx : dy) > UOLoginNet.ViewRange;
            _isDead = UOLoginNet.IsDead(LocalSerial);
        }
        var found = UOLoginNet.TryStatus(LocalSerial, out var st);
        if (_seen && wasOut && !_outOfRange && LocalSerial != 0 && (!found || st.HitsMax == 0))
            UOLoginNet.Send(OutgoingPackets.Send_StatusRequest(LocalSerial));
        _seen = true;

        var graphic = BackGraphic();
        if (_background != null && !_background.IsDisposed && _background.Graphic != graphic) {
            _background.Graphic = graphic;
            if (!_inParty && !_background.IsDisposed) FitBackground();
        }
        if (_background != null && !_background.IsDisposed) _background.Hue = BackHue();

        _lineHue = _outOfRange ? (_inParty ? (ushort)912 : (ushort)0x0386) : (ushort)0;
        _hitsRed = found && st.HitsMax > 0;
        _manaRed = _stamRed = _triple;
        if (_heal1 != null) _heal1.IsVisible = _inParty && !_outOfRange;
        if (_heal2 != null) _heal2.IsVisible = _inParty && !_outOfRange;

        _hitsFill = 0;
        _manaFill = 0;
        _stamFill = 0;
        _hitsFillGraphic = _blue;
        _hitsFillHue = 0;
        if (!_outOfRange && found) {
            if (_hitsRed) _hitsFill = CalculatePercents(st.HitsMax, st.Hits, _barMax);
            if (_triple) {
                _manaFill = CalculatePercents(st.ManaMax, st.Mana, _barMax);
                _stamFill = CalculatePercents(st.StamMax, st.Stam, _barMax);
            }
            if (UOLoginNet.TryHealthBar(LocalSerial, out var poisoned, out var yellow)) {
                if (poisoned) {
                    if (_inParty) _hitsFillHue = 63;
                    else _hitsFillGraphic = LinePoison;
                }
                else if (yellow) {
                    if (_inParty) _hitsFillHue = 353;
                    else _hitsFillGraphic = LineYellow;
                }
            }
        }

        if (_nameLabel != null) {
            var name = _inParty && LocalSerial == UOLoginNet.PlayerSerial ? "[* SELF *]" : CurrentName();
            if (!string.IsNullOrEmpty(name) && name != _name) {
                _name = name;
                _nameLabel.Text = name;
            }
            var hue = NameHue();
            if (_nameLabel.Hue != hue) _nameLabel.Hue = hue;
        }
    }

    bool CheckIfAnchoredElseDispose() {
        if (Anchors[this] == null && LocalSerial != UOLoginNet.PlayerSerial) {
            Dispose();
            return true;
        }
        return false;
    }

    ushort BackGraphic() {
        var war = (LocalSerial == UOLoginNet.PlayerSerial && UOLoginNet.InWarMode) || (Flags() & 0x40) != 0;
        if (war) return BackWar;
        if (!_inParty && LocalSerial != UOLoginNet.PlayerSerial) return BackOther;
        return BackPeace;
    }

    ushort BackHue() {
        if (_outOfRange || !TryMobile(out var mobile) || LocalSerial == UOLoginNet.PlayerSerial) return 0;
        var noto = (NotorietyFlag)mobile.Notoriety;
        if (noto == NotorietyFlag.Criminal || noto == NotorietyFlag.Gray) return 0;
        return Notoriety.GetHue(noto);
    }

    ushort NameHue() {
        if (_outOfRange) return _inParty ? (ushort)912 : (ushort)0x0386;
        if (_inParty && TryMobile(out var mobile)) return Notoriety.GetHue((NotorietyFlag)mobile.Notoriety);
        if (_inParty) return Notoriety.GetHue(NotorietyFlag.Gray);
        return 0x0386;
    }

    string CurrentName() {
        if (UOLoginNet.TryStatus(LocalSerial, out var st) && !string.IsNullOrEmpty(st.Name)) return st.Name;
        var name = UOLoginNet.NameOf(LocalSerial);
        return string.IsNullOrEmpty(name) ? _name : name;
    }

    byte Flags() => TryMobile(out var mobile) ? mobile.Flags : (byte)0;

    bool TryMobile(out Mobile mobile) {
        if (World.Mobiles.TryGetValue(LocalSerial, out var raw) && raw is Mobile found) {
            mobile = found;
            return true;
        }
        mobile = null;
        return false;
    }

    void FitBackground() {
        if (_background == null || _background.IsDisposed) return;
        ApplySize(_background.Width, _background.Height);
    }

    void ApplySize(int w, int h) {
        Width = w;
        Height = h;
        GroupMatrixWidth = w;
        GroupMatrixHeight = h;
    }

    void Bar(int x, int y, int ox, int oy, bool red, ushort fillGraphic, ushort fillHue, int fill) {
        if (!red && fill <= 0) return;
        if (red) GumpArtDraw.Pic(_red, x + ox, y + oy, 0, 0, false, _lineHue);
        if (fill > 0) GumpArtDraw.Pic(fillGraphic, x + ox, y + oy, fill, 0, true, fillHue);
    }

    static int CalculatePercents(int max, int current, int maxValue) {
        if (max > 0) {
            max = current * 100 / max;
            if (max > 100) max = 100;
            if (max > 1) max = maxValue * max / 100;
        }
        return max;
    }

    void ClearChildren() {
        while (Children.Count > 0) {
            var c = Children[Children.Count - 1];
            c.Parent = null;
            c.Dispose();
        }
    }
}
