// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO HealthBarGumpCustom. Solid-color bars through LineCHB, which draws GumpArt.Sink.DrawRaw
/// for LineWidth by Height. Packed color is XNA Color.PackedValue (R in the low byte).
/// Party and the player are 120 by 60 with three bars. Another mobile is 120 by 36 with hits only.
/// SelectedObject is omitted. FontStyle and TS_CENTER are omitted because StbTextBox has none.
/// </summary>
public sealed class HealthBarGumpCustom : AnchorableGump {
    public const int HPB_WIDTH = 120;
    public const int HPB_HEIGHT_MULTILINE = 60;
    public const int HPB_HEIGHT_SINGLELINE = 36;
    const int HPB_BORDERSIZE = 1;
    const int HPB_OUTLINESIZE = 1;
    public const int HPB_BAR_WIDTH = 100;
    const int HPB_BAR_HEIGHT = 8;
    const int HPB_BAR_SPACELEFT = (HPB_WIDTH - HPB_BAR_WIDTH) / 2;

    const uint HPB_COLOR_DRAW_RED = 0xFF0000FF;
    const uint HPB_COLOR_DRAW_BLUE = 0xFFFF901E;
    const uint HPB_COLOR_DRAW_BLACK = 0xFF000000;
    const uint HPB_COLOR_BLUE = 0xFFFF901E;
    const uint HPB_COLOR_GRAY = 0xFF808080;
    const uint HPB_COLOR_RED = 0xFF0000FF;
    const uint HPB_COLOR_YELLOW = 0xFF00A5FF;
    const uint HPB_COLOR_POISON = 0xFF32CD32;
    const uint HPB_COLOR_BLACK = 0xFF000000;

    readonly LineCHB[] _bars = new LineCHB[3];
    readonly LineCHB[] _border = new LineCHB[4];
    LineCHB _hpLineRed, _manaLineRed, _stamLineRed, _outline;
    AlphaBlendControl _background;
    StbTextBox _textBox;
    bool _oldWarMode, _normalHits, _poisoned, _yellowHits;
    bool _isDead, _outOfRange, _canChangeName, _targetBroke;
    string _name = "";

    public HealthBarGumpCustom(World world, uint serial) : base(world, serial, serial) {
        GumpType = GameX.EA.UO.GumpType.HealthBar;
        CanMove = true;
        CanCloseWithRightClick = true;
        WantUpdateSize = false;
        AnchorType = ANCHOR_TYPE.HEALTHBAR;
        _canChangeName = UOLoginNet.TryStatus(serial, out var renameSt) && renameSt.Renamable;
        if (serial != 0) UOLoginNet.RequestMobileStatus(serial, true);
        _isDead = DeadOf();
        _name = CurrentName();
        BuildGump();
    }

    public HealthBarGumpCustom(World world) : base(world, 0, 0) {
        GumpType = GameX.EA.UO.GumpType.HealthBar;
        CanMove = true;
        CanCloseWithRightClick = true;
        WantUpdateSize = false;
        AnchorType = ANCHOR_TYPE.HEALTHBAR;
    }

    public GumpType GumpType { get; private set; }

    public override int GroupMatrixWidth {
        get => Width;
        protected set { }
    }

    public override int GroupMatrixHeight {
        get => Height;
        protected set { }
    }

    public bool IsInactive => (_isDead || _outOfRange) && !_canChangeName;

    public override bool Contains(int x, int y) => true;

    protected override void UpdateContents() {
        ClearChildren();
        _background = null;
        _hpLineRed = _manaLineRed = _stamLineRed = null;
        _outline = null;
        _textBox = null;
        _bars[0] = _bars[1] = _bars[2] = null;
        _border[0] = _border[1] = _border[2] = _border[3] = null;
        BuildGump();
    }

    public override void Update() {
        base.Update();
        if (IsDisposed) return;

        var inparty = World.Party.Contains(LocalSerial);
        ushort textColor = 0x0386;
        TryMobile(out var mobile);
        var backpackItem = World.Items.TryGetValue(LocalSerial, out var itemObj) && itemObj is Item it && it.Layer == 0 && it.Container == UOLoginNet.PlayerSerial;
        var present = !backpackItem && (mobile != null || UOLoginNet.DamageableBar(LocalSerial));

        if (!present) {
            if (LocalSerial != UOLoginNet.PlayerSerial && (UOSettings.GetInt("CloseHealthBarType", 0) == 1 || UOSettings.GetInt("CloseHealthBarType", 0) == 2 && World.CorpseManager.Exists(0, LocalSerial | 0x80000000))) {
                if (!inparty && CheckIfAnchoredElseDispose()) return;
            }
            if (_isDead) _isDead = false;
            if (!_outOfRange) {
                _outOfRange = true;
                textColor = 912;
                if (UOLoginNet.LastAttack != LocalSerial) UOLoginNet.CloseStatus(LocalSerial);
                if (inparty) {
                    if (_textBox != null && _textBox.Hue != textColor) _textBox.Hue = textColor;
                    if (_bars.Length >= 2 && _bars[1] != null) {
                        _bars[1].IsVisible = false;
                        _bars[2].IsVisible = false;
                    }
                }
                else if (_textBox != null) {
                    if (_textBox.Hue != textColor) _textBox.Hue = textColor;
                    _textBox.IsEditable = false;
                }
                if (_background != null && _background.Hue != 912) _background.Hue = 912;
                if (_hpLineRed != null && _hpLineRed.LineColor != HPB_COLOR_GRAY) {
                    _hpLineRed.LineColor = HPB_COLOR_GRAY;
                    _border[0].LineColor = _border[1].LineColor = _border[2].LineColor = _border[3].LineColor = HPB_COLOR_BLACK;
                    if (_manaLineRed != null && _stamLineRed != null)
                        _manaLineRed.LineColor = _stamLineRed.LineColor = HPB_COLOR_GRAY;
                }
                if (_bars[0] != null) _bars[0].IsVisible = false;
            }
        }

        if (present) {
            var found = UOLoginNet.TryStatus(LocalSerial, out var st);
            if (_hpLineRed != null) _hpLineRed.IsVisible = found && st.HitsMax > 0;
            if (!_isDead && LocalSerial != UOLoginNet.PlayerSerial && mobile != null && DeadOf() && UOSettings.GetInt("CloseHealthBarType", 0) == 2) {
                if (!inparty && CheckIfAnchoredElseDispose()) return;
            }
            var renamable = found && st.Renamable;
            if (mobile != null && _canChangeName != renamable) {
                _canChangeName = renamable;
                if (_textBox != null) {
                    _textBox.AcceptMouseInput = _canChangeName;
                    _textBox.AcceptKeyboardInput = _canChangeName;
                    if (!_canChangeName) _textBox.IsEditable = false;
                }
            }
            if (!(mobile != null && DeadOf()) && _isDead) _isDead = false;
            var name = CurrentName();
            if (!string.IsNullOrEmpty(name) && _name != name) {
                _name = name;
                if (_textBox != null) _textBox.SetText(_name);
            }
            if (_outOfRange) {
                if (!found || st.HitsMax == 0) UOLoginNet.Send(OutgoingPackets.Send_StatusRequest(LocalSerial));
                _outOfRange = false;
                _canChangeName = mobile != null && renamable;
                if (_canChangeName) textColor = 0x000E;
                if (inparty && _bars.Length >= 2 && _bars[1] != null) {
                    _bars[1].IsVisible = true;
                    _bars[2].IsVisible = true;
                }
                if (_hpLineRed != null && _hpLineRed.LineColor != HPB_COLOR_RED) {
                    _hpLineRed.LineColor = HPB_COLOR_RED;
                    _border[0].LineColor = _border[1].LineColor = _border[2].LineColor = _border[3].LineColor = HPB_COLOR_BLACK;
                    if (_manaLineRed != null && _stamLineRed != null)
                        _manaLineRed.LineColor = _stamLineRed.LineColor = HPB_COLOR_RED;
                }
                if (_bars[0] != null) _bars[0].IsVisible = true;
            }
            if (World.TargetManager.LastTargetInfo.Serial != UOLoginNet.PlayerSerial && !_outOfRange && mobile != null) {
                if (mobile.Serial == World.TargetManager.LastTargetInfo.Serial) {
                    _border[0].LineColor = HPB_COLOR_RED;
                    if (_border.Length >= 3)
                        _border[1].LineColor = _border[2].LineColor = _border[3].LineColor = HPB_COLOR_RED;
                }
                else {
                    _border[0].LineColor = HPB_COLOR_BLACK;
                    if (_border.Length >= 3)
                        _border[1].LineColor = _border[2].LineColor = _border[3].LineColor = HPB_COLOR_BLACK;
                }
            }
            if (mobile != null) textColor = Notoriety.GetHue((NotorietyFlag)mobile.Notoriety);
            if (_textBox != null && _textBox.Hue != textColor) _textBox.Hue = textColor;
            ushort barColor = mobile != null ? Notoriety.GetHue((NotorietyFlag)mobile.Notoriety) : (ushort)912;
            if (_background != null && _background.Hue != barColor) {
                if (mobile != null && DeadOf()) _background.Hue = 912;
                else if (!UOSettings.GetBool("CBBlackBGToggled", false)) _background.Hue = barColor;
            }
            if (_background != null && (mobile != null && DeadOf() || UOSettings.GetBool("CBBlackBGToggled", false))) {
                if (_background.Hue != 912) _background.Hue = 912;
            }
            if (mobile != null && UOLoginNet.TryHealthBar(LocalSerial, out var poisoned, out var yellow)) {
                if (poisoned && !_poisoned) {
                    _bars[0].LineColor = HPB_COLOR_POISON;
                    _poisoned = true;
                    _normalHits = false;
                }
                else if (yellow && !_yellowHits) {
                    _bars[0].LineColor = HPB_COLOR_YELLOW;
                    _yellowHits = true;
                    _normalHits = false;
                }
                else if (!_normalHits && !poisoned && !yellow && (_poisoned || _yellowHits)) {
                    _bars[0].LineColor = HPB_COLOR_BLUE;
                    _poisoned = false;
                    _yellowHits = false;
                    _normalHits = true;
                }
            }
            if (found && _bars[0] != null) {
                var hits = CalculatePercents(st.HitsMax, st.Hits, HPB_BAR_WIDTH);
                if (hits != _bars[0].LineWidth) _bars[0].LineWidth = hits;
            }
            if ((inparty || LocalSerial == UOLoginNet.PlayerSerial) && found && _bars != null) {
                var mana = CalculatePercents(st.ManaMax, st.Mana, HPB_BAR_WIDTH);
                var stam = CalculatePercents(st.StamMax, st.Stam, HPB_BAR_WIDTH);
                if (_bars.Length >= 2 && _bars[1] != null && mana != _bars[1].LineWidth) _bars[1].LineWidth = mana;
                if (_bars.Length >= 2 && _bars[2] != null && stam != _bars[2].LineWidth) _bars[2].LineWidth = stam;
            }
        }

        if (LocalSerial == UOLoginNet.PlayerSerial) {
            if (UOLoginNet.InWarMode != _oldWarMode) {
                _oldWarMode = !_oldWarMode;
                if (UOLoginNet.InWarMode) {
                    _border[0].LineColor = HPB_COLOR_RED;
                    if (_border.Length >= 3)
                        _border[1].LineColor = _border[2].LineColor = _border[3].LineColor = HPB_COLOR_RED;
                }
                else {
                    _border[0].LineColor = HPB_COLOR_BLACK;
                    if (_border.Length >= 3)
                        _border[1].LineColor = _border[2].LineColor = _border[3].LineColor = HPB_COLOR_BLACK;
                }
            }
        }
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
        if (!UOLoginNet.HasMobile(LocalSerial) && !UOLoginNet.DamageableBar(LocalSerial)) return true;
        if (UOLoginNet.InWarMode) {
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

    void BuildGump() {
        WantUpdateSize = false;
        TryMobile(out var mobile);
        if (World.Party.Contains(LocalSerial)) {
            Height = HPB_HEIGHT_MULTILINE;
            Width = HPB_WIDTH;
            Add(_background = new AlphaBlendControl(0.7f) { Width = Width, Height = Height, AcceptMouseInput = true, CanMove = true });
            var hue = LocalSerial == UOLoginNet.PlayerSerial
                ? Notoriety.GetHue((NotorietyFlag)(TryMobile(out var player) ? player.Notoriety : 0))
                : Notoriety.GetHue(mobile != null ? (NotorietyFlag)mobile.Notoriety : NotorietyFlag.Gray);
            Add(_textBox = new NameBox(1, 32, HPB_WIDTH, true, hue) {
                X = 0, Y = 3, Width = HPB_BAR_WIDTH, IsEditable = false, CanMove = true
            });
            Add(_outline = new LineCHB(HPB_BAR_SPACELEFT - HPB_OUTLINESIZE, 27 - HPB_OUTLINESIZE, HPB_BAR_WIDTH + HPB_OUTLINESIZE * 2, HPB_BAR_HEIGHT * 3 + 2 + HPB_OUTLINESIZE * 2, HPB_COLOR_DRAW_BLACK));
            Add(_hpLineRed = new LineCHB(HPB_BAR_SPACELEFT, 27, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_RED));
            Add(_manaLineRed = new LineCHB(HPB_BAR_SPACELEFT, 36, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_RED));
            Add(_stamLineRed = new LineCHB(HPB_BAR_SPACELEFT, 45, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_RED));
            Add(_bars[0] = new LineCHB(HPB_BAR_SPACELEFT, 27, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_BLUE) { LineWidth = 0 });
            Add(_bars[1] = new LineCHB(HPB_BAR_SPACELEFT, 36, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_BLUE) { LineWidth = 0 });
            Add(_bars[2] = new LineCHB(HPB_BAR_SPACELEFT, 45, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_BLUE) { LineWidth = 0 });
            AddBorders(HPB_HEIGHT_MULTILINE);
        }
        else if (LocalSerial == UOLoginNet.PlayerSerial) {
            _oldWarMode = UOLoginNet.InWarMode;
            Height = HPB_HEIGHT_MULTILINE;
            Width = HPB_WIDTH;
            Add(_background = new AlphaBlendControl(0.7f) { Width = Width, Height = Height, AcceptMouseInput = true, CanMove = true });
            Add(_textBox = new NameBox(1, 32, Width, true, Notoriety.GetHue(mobile != null ? (NotorietyFlag)mobile.Notoriety : NotorietyFlag.Gray)) {
                X = 0, Y = 3, Width = HPB_BAR_WIDTH, IsEditable = false, CanMove = true
            });
            Add(_outline = new LineCHB(HPB_BAR_SPACELEFT - HPB_OUTLINESIZE, 27 - HPB_OUTLINESIZE, HPB_BAR_WIDTH + HPB_OUTLINESIZE * 2, HPB_BAR_HEIGHT * 3 + 2 + HPB_OUTLINESIZE * 2, HPB_COLOR_DRAW_BLACK));
            Add(_hpLineRed = new LineCHB(HPB_BAR_SPACELEFT, 27, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_RED));
            Add(new LineCHB(HPB_BAR_SPACELEFT, 36, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_RED));
            Add(new LineCHB(HPB_BAR_SPACELEFT, 45, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_RED));
            Add(_bars[0] = new LineCHB(HPB_BAR_SPACELEFT, 27, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_BLUE) { LineWidth = 0 });
            Add(_bars[1] = new LineCHB(HPB_BAR_SPACELEFT, 36, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_BLUE) { LineWidth = 0 });
            Add(_bars[2] = new LineCHB(HPB_BAR_SPACELEFT, 45, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_BLUE) { LineWidth = 0 });
            AddBorders(HPB_HEIGHT_MULTILINE);
            _border[0].LineColor = _border[1].LineColor = _border[2].LineColor = _border[3].LineColor = _oldWarMode ? HPB_COLOR_RED : HPB_COLOR_BLACK;
        }
        else {
            if (mobile != null) _canChangeName = UOLoginNet.TryStatus(LocalSerial, out var renameSt) && renameSt.Renamable;
            Height = HPB_HEIGHT_SINGLELINE;
            Width = HPB_WIDTH;
            Add(_background = new AlphaBlendControl(0.7f) { Width = Width, Height = Height, AcceptMouseInput = true, CanMove = true });
            Add(_outline = new LineCHB(HPB_BAR_SPACELEFT - HPB_OUTLINESIZE, 21 - HPB_OUTLINESIZE, HPB_BAR_WIDTH + HPB_OUTLINESIZE * 2, HPB_BAR_HEIGHT + HPB_OUTLINESIZE * 2, HPB_COLOR_DRAW_BLACK));
            Add(_hpLineRed = new LineCHB(HPB_BAR_SPACELEFT, 21, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_RED));
            Add(_bars[0] = new LineCHB(HPB_BAR_SPACELEFT, 21, HPB_BAR_WIDTH, HPB_BAR_HEIGHT, HPB_COLOR_DRAW_BLUE) { LineWidth = 0 });
            AddBorders(HPB_HEIGHT_SINGLELINE);
            Add(_textBox = new NameBox(1, 32, HPB_WIDTH, true, Notoriety.GetHue(mobile != null ? (NotorietyFlag)mobile.Notoriety : NotorietyFlag.Gray)) {
                X = 0, Y = 0, Width = HPB_WIDTH, Height = 15, IsEditable = false,
                AcceptMouseInput = _canChangeName, WantUpdateSize = false, CanMove = true
            });
            _textBox.AcceptKeyboardInput = _canChangeName;
        }
        if (_textBox != null) _textBox.SetText(_name);
        if (!TryMobile(out _) && !UOLoginNet.DamageableBar(LocalSerial)) {
            if (_textBox != null) _textBox.Hue = 912;
            if (_background != null) _background.Hue = 912;
            if (_hpLineRed != null && _hpLineRed.LineColor != HPB_COLOR_GRAY) {
                _hpLineRed.LineColor = HPB_COLOR_GRAY;
                _border[0].LineColor = _border[1].LineColor = _border[2].LineColor = _border[3].LineColor = HPB_COLOR_BLACK;
                if (_manaLineRed != null && _stamLineRed != null)
                    _manaLineRed.LineColor = _stamLineRed.LineColor = HPB_COLOR_GRAY;
            }
        }
    }

    void AddBorders(int height) {
        Add(_border[0] = new LineCHB(0, 0, HPB_WIDTH, HPB_BORDERSIZE, HPB_COLOR_DRAW_BLACK));
        Add(_border[1] = new LineCHB(0, height - HPB_BORDERSIZE, HPB_WIDTH, HPB_BORDERSIZE, HPB_COLOR_DRAW_BLACK));
        Add(_border[2] = new LineCHB(0, 0, HPB_BORDERSIZE, height, HPB_COLOR_DRAW_BLACK));
        Add(_border[3] = new LineCHB(HPB_WIDTH - HPB_BORDERSIZE, 0, HPB_BORDERSIZE, height, HPB_COLOR_DRAW_BLACK));
    }

    bool CheckIfAnchoredElseDispose() {
        if (Anchors[this] == null && LocalSerial != UOLoginNet.PlayerSerial) {
            Dispose();
            return true;
        }
        return false;
    }

    string CurrentName() {
        if (UOLoginNet.TryStatus(LocalSerial, out var st) && !string.IsNullOrEmpty(st.Name)) return st.Name;
        var name = UOLoginNet.NameOf(LocalSerial);
        return string.IsNullOrEmpty(name) ? _name : name;
    }

    bool TryMobile(out Mobile mobile) {
        if (World.Mobiles.TryGetValue(LocalSerial, out var raw) && raw is Mobile found) {
            mobile = found;
            return true;
        }
        mobile = null;
        return false;
    }

    bool DeadOf() {
        if (UOLoginNet.IsDead(LocalSerial)) return true;
        if (!TryMobile(out var mobile)) return false;
        var body = mobile.Body;
        return body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x2B6 || body == 0x02B7;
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

    sealed class NameBox : StbTextBox {
        public NameBox(byte font, int maxCharCount, int maxWidth, bool isUnicode, ushort hue)
            : base(font, maxCharCount, maxWidth, isUnicode, hue) { }

        public override void OnMouseClick(int x, int y) => Parent?.OnMouseClick(x, y);

        public override bool OnMouseDoubleClick(int x, int y, int button) => Parent?.OnMouseDoubleClick(x, y, button) ?? false;

        public override void OnMouseUp(int x, int y, int button) {
            if (Parent is HealthBarGumpCustom gump) gump.TextBoxOnMouseUp(button);
        }
    }

    /// <summary>
    /// ClassicUO LineCHB. LineColor is the packed RGB uint GameX Line already draws through DrawRaw.
    /// LineWidth is the fill width. Texture2D and ShaderHueTranslator stay out.
    /// </summary>
    sealed class LineCHB : Line {
        public LineCHB(int x, int y, int w, int h, uint color) : base(x, y, w, h, color) {
            LineWidth = w;
            LineColor = color;
            CanMove = true;
        }

        public int LineWidth { get; set; }
        public uint LineColor { get; set; }

        public override bool Draw(int x, int y) {
            if (IsDisposed || !IsVisible) return false;
            var a = (int)((LineColor >> 24) & 0xFF);
            if (a != 0 && Alpha > 0 && LineWidth > 0 && Height > 0) {
                var r = (int)((LineColor & 0xFF) * 31 / 255);
                var g = (int)(((LineColor >> 8) & 0xFF) * 31 / 255);
                var b = (int)(((LineColor >> 16) & 0xFF) * 31 / 255);
                if (a < 255) {
                    r = r * a / 255;
                    g = g * a / 255;
                    b = b * a / 255;
                }
                if (Alpha < 1f) {
                    r = (int)(r * Alpha);
                    g = (int)(g * Alpha);
                    b = (int)(b * Alpha);
                }
                if (r < 0) r = 0;
                if (g < 0) g = 0;
                if (b < 0) b = 0;
                if (r > 31) r = 31;
                if (g > 31) g = 31;
                if (b > 31) b = 31;
                var pixel = (ushort)(0x8000 | (r << 10) | (g << 5) | b);
                var px = new[] { (byte)pixel, (byte)(pixel >> 8) };
                var key = unchecked((int)(0x5F300000u ^ LineColor ^ (uint)(Alpha * 255f)));
                GumpArt.Sink?.DrawRaw(key, x, y, LineWidth, Height, px, 1, 1);
            }
            return true;
        }
    }
}
