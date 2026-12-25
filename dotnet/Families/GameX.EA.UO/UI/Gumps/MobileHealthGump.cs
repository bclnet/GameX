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
/// The name is an StbTextBox. Rename is stored from TryStatus Renamable and sent with Send_RenameRequest.
/// Out of range is a missing mobile. CloseHealthBarType 1 disposes an unanchored bar when the mobile is gone, and 2 when a present mobile is dead or a gone mobile's corpse exists.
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
    StbTextBox _textBox;
    Button _heal1, _heal2;
    bool _inParty, _isDead, _outOfRange, _canChangeName, _seen, _targetBroke;
    bool _triple, _hitsRed, _manaRed, _stamRed;
    string _name = "";
    ushort _red, _blue, _lineHue, _hitsFillGraphic, _hitsFillHue;
    int _hx, _hy, _mx, _my, _sx, _sy, _barMax;
    int _hitsFill, _manaFill, _stamFill;

    public MobileHealthGump(World world, uint serial) : base(world, serial, serial) {
        GumpType = GameX.EA.UO.GumpType.HealthBar;
        CanMove = true;
        CanCloseWithRightClick = true;
        WantUpdateSize = false;
        _canChangeName = UOLoginNet.TryStatus(serial, out var renameSt) && renameSt.Renamable;
        if (serial != 0) UOLoginNet.RequestMobileStatus(serial, true);
        _isDead = DeadOf();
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
        if (World.TargetManager.IsTargeting) {
            if (TryMobile(out var targetMobile))
                World.TargetManager.Target(LocalSerial, targetMobile.Body, targetMobile.X, targetMobile.Y, (sbyte)targetMobile.Z);
            Mouse.LastLeftButtonClickTime = 0;
        }
        else if (UOLoginNet.HasTarget) {
            UOLoginNet.TargetSerial(LocalSerial);
            Mouse.LastLeftButtonClickTime = 0;
        }
        base.OnMouseClick(x, y);
    }

    public override void OnMouseDown(int x, int y, int button) {
        if (button != 1) return;
        if (World.TargetManager.IsTargeting || UOLoginNet.HasTarget) {
            _targetBroke = true;
            if (World.TargetManager.IsTargeting) {
                if (TryMobile(out var targetMobile))
                    World.TargetManager.Target(LocalSerial, targetMobile.Body, targetMobile.X, targetMobile.Y, (sbyte)targetMobile.Z);
                Mouse.LastLeftButtonClickTime = 0;
            }
            else if (UOLoginNet.HasTarget) {
                UOLoginNet.TargetSerial(LocalSerial);
                Mouse.LastLeftButtonClickTime = 0;
            }
        }
        else if (_canChangeName) {
            if (_textBox != null) _textBox.IsEditable = false;
            RestoreSay();
        }
        base.OnMouseDown(x, y, button);
    }

    /// <summary>ClassicUO HealthBarGump.OnDragEnd. A drag while targeting resets the double-click timer.</summary>
    public override void OnDragEnd() {
        if (World.TargetManager.IsTargeting) {
            Mouse.LastLeftButtonClickTime = 0;
            Mouse.CancelDoubleClick = true;
        }
        base.OnDragEnd();
    }

    public override bool OnMouseDoubleClick(int x, int y, int button) {
        if (button != 1) return false;
        if (_canChangeName) {
            if (_textBox != null) _textBox.IsEditable = false;
            RestoreSay();
        }
        if (LocalSerial == UOLoginNet.PlayerSerial) {
            if (StatusGumpOld.FindOpen() == null) {
                var status = StatusGumpOld.Create(World);
                status.X = X;
                status.Y = Y;
                UIManager.Add(status);
            }
            if (UOSettings.GetBool("StatusGumpBarMutuallyExclusive", true)) Dispose();
            return true;
        }
        // ClassicUO HealthBarGump.OnMouseDoubleClick returns when World.Get is null. The socket map is that presence test.
        if (!UOLoginNet.HasMobile(LocalSerial) && !UOLoginNet.DamageableBar(LocalSerial)) return true;
        if (UOLoginNet.InWarMode) {
            // ClassicUO GameActions.Attack. The question returns before LastAttack is stored.
            if (UOSettings.GetBool("EnabledCriminalActionQuery", true)
                && UOLoginNet.HasMobile(LocalSerial)
                && ((NotorietyFlag)UOLoginNet.Notoriety == NotorietyFlag.Innocent || (NotorietyFlag)UOLoginNet.Notoriety == NotorietyFlag.Ally)
                && (NotorietyFlag)UOLoginNet.MobileNotoriety(LocalSerial) == NotorietyFlag.Innocent) {
                UIManager.Add(new QuestionGump(World, "This may flag\nyou criminal!", s => {
                    if (s) UOLoginNet.Attack(LocalSerial);
                }));
            }
            else {
                World.TargetManager.NewTargetSystemSerial = LocalSerial;
                World.TargetManager.LastAttack = LocalSerial;
                UOLoginNet.Attack(LocalSerial);
            }
        }
        else {
            // ClassicUO HealthBarGump.OnMouseDoubleClick calls OpenCorpse, then DoubleClick on the bar serial. OpenCorpse returns false for a mobile.
            UOLoginNet.Use(LocalSerial);
            World.Macros.NoteLastObject(LocalSerial);
            if (TryMobile(out var usedMobile) && MacroManager.Human(usedMobile.Body))
                World.TargetManager.NewTargetSystemSerial = LocalSerial;
        }
        return true;
    }

    public override void OnKeyboardReturn(int textID, string text) {
        if (_textBox == null || !_textBox.IsEditable) return;
        if (!World.Mobiles.ContainsKey(LocalSerial) && LocalSerial != UOLoginNet.PlayerSerial) return;
        UOLoginNet.Send(OutgoingPackets.Send_RenameRequest(LocalSerial, text));
        RestoreSay();
        _textBox.IsEditable = false;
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
        _textBox = null;
        _heal1 = _heal2 = null;
        _inParty = World.Party.Contains(LocalSerial);
        var player = LocalSerial == UOLoginNet.PlayerSerial;
        var graphic = BackGraphic();
        var hue = BackHue();
        _background = new BackPic(graphic, hue);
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
            var partyWidth = player ? 120 : 109;
            _textBox = new NameBox(3, 32, partyWidth, false, NameHue()) {
                X = 0, Y = -2, Width = partyWidth, Height = 50, IsEditable = false, CanMove = true
            };
            Add(_textBox);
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
            _canChangeName = UOLoginNet.TryStatus(LocalSerial, out var renameSt) && renameSt.Renamable;
            _textBox = new NameBox(1, 32, 120, false, NameHue()) {
                X = 16, Y = 14, Width = 120, Height = 15, IsEditable = false,
                AcceptMouseInput = _canChangeName, WantUpdateSize = false, CanMove = true
            };
            _textBox.AcceptKeyboardInput = _canChangeName;
            Add(_textBox);
            FitBackground();
        }
        if (_textBox != null) _textBox.SetText(_name);
        if (AnchorType == ANCHOR_TYPE.NONE) AnchorType = ANCHOR_TYPE.HEALTHBAR;
        Refresh();
    }

    void Refresh() {
        var wasOut = _outOfRange;
        var present = TryMobile(out _) || UOLoginNet.DamageableBar(LocalSerial);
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
            if (!_isDead && LocalSerial != UOLoginNet.PlayerSerial && !World.Party.Contains(LocalSerial) && DeadOf() && close == 2) {
                if (CheckIfAnchoredElseDispose()) return;
            }
            _outOfRange = false;
            // ClassicUO HealthBarGump.Update clears _isDead when the mobile is no longer dead. It does not set it again.
            if (!DeadOf()) _isDead = false;
        }
        var found = UOLoginNet.TryStatus(LocalSerial, out var st);
        if (_seen && wasOut && !_outOfRange && LocalSerial != 0 && (!found || st.HitsMax == 0))
            UOLoginNet.Send(OutgoingPackets.Send_StatusRequest(LocalSerial));
        var renamable = found && st.Renamable;
        if (_canChangeName != renamable) {
            _canChangeName = renamable;
            if (_textBox != null) {
                _textBox.AcceptMouseInput = _canChangeName;
                _textBox.AcceptKeyboardInput = _canChangeName;
            }
            if (!_canChangeName && _textBox != null) _textBox.IsEditable = false;
        }
        if (wasOut && !_outOfRange)
            _canChangeName = !_inParty && renamable;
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

        if (_textBox != null) {
            var name = _inParty && LocalSerial == UOLoginNet.PlayerSerial ? "[* SELF *]" : CurrentName();
            if (!string.IsNullOrEmpty(name) && name != _name) {
                _name = name;
                _textBox.SetText(name);
            }
            var hue = NameHue();
            if (_textBox.Hue != hue) _textBox.Hue = hue;
            if (_outOfRange && !_inParty) _textBox.IsEditable = false;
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
        var present = TryMobile(out var mobile);
        // ClassicUO HealthBarGump.Update: out of range, the player, a missing mobile, Criminal, and Gray use background hue 0.
        if (_outOfRange || !present || LocalSerial == UOLoginNet.PlayerSerial) return 0;
        var noto = (NotorietyFlag)mobile.Notoriety;
        if (noto == NotorietyFlag.Criminal || noto == NotorietyFlag.Gray) return 0;
        return Notoriety.GetHue(noto);
    }

    ushort NameHue() {
        if (_outOfRange) return _inParty ? (ushort)912 : (ushort)0x0386;
        if (_inParty && TryMobile(out var mobile)) return Notoriety.GetHue((NotorietyFlag)mobile.Notoriety);
        if (_inParty) return Notoriety.GetHue(NotorietyFlag.Gray);
        return _canChangeName ? (ushort)0x000E : (ushort)0x0386;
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

    /// <summary>ClassicUO Mobile.IsDead. Ghost graphics, or the 0xBF dead flag.</summary>
    bool DeadOf() {
        if (UOLoginNet.IsDead(LocalSerial)) return true;
        if (!TryMobile(out var mobile)) return false;
        var body = mobile.Body;
        return body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x2B6 || body == 0x02B7;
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

    void TextBoxOnMouseUp(int button) {
        if (button != 1) return;
        if (!World.Mobiles.ContainsKey(LocalSerial) && LocalSerial != UOLoginNet.PlayerSerial) return;
        var p = Mouse.LDragOffset;
        var ax = p.X < 0 ? -p.X : p.X;
        var ay = p.Y < 0 ? -p.Y : p.Y;
        if ((ax > ay ? ax : ay) >= 1) return;
        if (World.TargetManager.IsTargeting) {
            if (TryMobile(out var targetMobile))
                World.TargetManager.Target(LocalSerial, targetMobile.Body, targetMobile.X, targetMobile.Y, (sbyte)targetMobile.Z);
            Mouse.LastLeftButtonClickTime = 0;
        }
        else if (UOLoginNet.HasTarget) {
            UOLoginNet.TargetSerial(LocalSerial);
            Mouse.LastLeftButtonClickTime = 0;
        }
        else if (_canChangeName && !_targetBroke && _textBox != null) {
            _textBox.IsEditable = true;
            _textBox.SetKeyboardFocus();
        }
        _targetBroke = false;
    }

    void RestoreSay() {
        UIManager.KeyboardFocusControl = null;
        var say = UIManager.GetGump<WorldGump>()?.Say;
        if (say != null) say.SetKeyboardFocus();
    }

    void ClearChildren() {
        while (Children.Count > 0) {
            var c = Children[Children.Count - 1];
            c.Parent = null;
            c.Dispose();
        }
    }

    sealed class BackPic : GumpPic {
        public BackPic(ushort graphic, ushort hue) : base(0, 0, graphic, hue) { ContainsByBounds = true; }

        public override void OnMouseClick(int x, int y) => Parent?.OnMouseClick(x, y);
    }

    sealed class NameBox : StbTextBox {
        public NameBox(byte font, int maxCharCount, int maxWidth, bool isUnicode, ushort hue)
            : base(font, maxCharCount, maxWidth, isUnicode, hue) { }

        public override void OnMouseClick(int x, int y) => Parent?.OnMouseClick(x, y);

        public override bool OnMouseDoubleClick(int x, int y, int button) => Parent?.OnMouseDoubleClick(x, y, button) ?? false;

        public override void OnMouseUp(int x, int y, int button) {
            if (Parent is MobileHealthGump gump) gump.TextBoxOnMouseUp(button);
        }
    }
}
