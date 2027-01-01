// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO StatusGumpModern. Client 7.0.113 is past 3.0.8z, so this is not StatusGumpOld (gump 0x0802).
/// Background 0x2A6C. The gumpartLegacyMUL.uop layout: name 90,50, stats 80, values 150 minus 5.
/// Hits stay. Str, dex, int, stamina, and mana stay hidden when HasStats is false.
/// Locks sit beside those three at x 28, y 76, 102, and 132: gump 0x0984 up, 0x0986 down, or 0x082C locked.
/// A missing gumpart keeps the word up, down, or locked. A click sends Send_StatLockStateRequest and cycles 0, 1, 2.
/// Gold, weight, resists, luck, damage, followers, and the UOP combat rows come from the 0x11 player block.
/// The buff icon opens BuffGump when none is open.
/// The UOP corner HitBox is 16 by 16 at 540, 180. A left-up there opens one MobileHealthGump, or HealthBarGumpCustom when CustomBarsToggled is on.
/// </summary>
public sealed class StatusGump : Gump {
    const ushort StatHue = 0x0386;
    const int BuffIcon = 0;
    readonly Label _name, _hits, _hitsMax, _str, _dex, _intel, _stam, _stamMax, _mana, _manaMax, _buffs;
    readonly Label _hitChance, _defense, _lowerMana, _statCap, _luck, _weight, _weightMax, _damageInc, _swing, _gold, _damage, _followers;
    readonly Label _lowerReagent, _spellDamage, _fasterCast, _fasterRecovery, _ar, _rf, _rc, _rp, _re;
    readonly List<UOBuffState> _buffRows = [];
    readonly StatLock _strLock, _dexLock, _intLock;
    byte _strL, _dexL, _intL, _seenStr, _seenDex, _seenInt;
    bool _seenLocks, _showStats;
    int _rev = -1;

    public StatusGump(World world) : base(world, 0, 0) {
        if (UOSettings.GetBool("StatusGumpBarMutuallyExclusive", true)) {
            UIManager.GetGump<MobileHealthGump>(UOLoginNet.PlayerSerial)?.Dispose();
            UIManager.GetGump<HealthBarGumpCustom>(UOLoginNet.PlayerSerial)?.Dispose();
        }
        CanCloseWithRightClick = true;
        CanMove = true;
        Add(new GumpPic(0, 0, 0x2A6C, 0));
        Add(new Button(BuffIcon, 0x7538, 0x7539, 0x7539) { X = 40, Y = 50, ButtonAction = ButtonAction.Activate });
        _name = Add(new Label("", false, StatHue, 1) { X = 90, Y = 50 });
        _str = Add(Slot(80, 77));
        _dex = Add(Slot(80, 105));
        _intel = Add(Slot(80, 133));
        _strLock = Add(new StatLock(this, 0, 28, 76));
        _dexLock = Add(new StatLock(this, 1, 28, 102));
        _intLock = Add(new StatLock(this, 2, 28, 132));
        var valueX = 150 - 5;
        _hits = Add(Slot(valueX, 70));
        _hitsMax = Add(Slot(valueX, 83));
        _stam = Add(Slot(valueX, 98));
        _stamMax = Add(Slot(valueX, 111));
        _mana = Add(Slot(valueX, 126));
        _manaMax = Add(Slot(valueX, 139));
        // ClassicUO StatusGumpModern, UseUOPGumps. Label has no center align, so the value sits on the ClassicUO x.
        Add(new Line(150, 82, 35, 1, 0xFF383838));
        Add(new Line(150, 110, 35, 1, 0xFF383838));
        Add(new Line(150, 138, 35, 1, 0xFF383838));
        _hitChance = Add(Slot(80, 161));
        _defense = Add(Slot(150, 161));
        _lowerMana = Add(Slot(240, 162));
        _statCap = Add(Slot(240, 77));
        _luck = Add(Slot(240, 105));
        _weight = Add(Slot(230, 126));
        _weightMax = Add(Slot(230, 139));
        Add(new Line(236, 138, 34, 1, 0xFF383838));
        _damageInc = Add(Slot(320, 105));
        _swing = Add(Slot(320, 161));
        _damage = Add(Slot(320, 77));
        _followers = Add(Slot(320, 133));
        _lowerReagent = Add(Slot(400, 77));
        _spellDamage = Add(Slot(400, 105));
        _fasterCast = Add(Slot(400, 133));
        _fasterRecovery = Add(Slot(400, 161));
        _gold = Add(Slot(480, 161));
        _ar = Add(Slot(475, 74));
        _rf = Add(Slot(475, 92));
        _rc = Add(Slot(475, 106));
        _rp = Add(Slot(475, 120));
        _re = Add(Slot(475, 134));
        Tip(58, 70, 59, 24, 1061146, "Strength");
        Tip(58, 98, 59, 24, 1061147, "Dexterity");
        Tip(58, 126, 59, 24, 1061148, "Intelligence");
        Tip(58, 154, 59, 24, 1075616, "Hit Chance Increase");
        Tip(124, 70, 59, 24, 1061149, "Hit Points");
        Tip(124, 98, 59, 24, 1061150, "Stamina");
        Tip(124, 126, 59, 24, 1061151, "Mana");
        Tip(124, 154, 59, 24, 1075620, "Defense Chance Increase");
        Tip(205, 70, 65, 24, 1061152, "Maximum Stats");
        Tip(205, 98, 65, 24, 1061153, "Luck");
        Tip(205, 126, 65, 24, 1061154, "Weight");
        Tip(205, 154, 65, 24, 1075621, "Lower Mana Cost");
        Tip(285, 70, 69, 24, 1061155, "Damage");
        Tip(285, 98, 69, 24, 1075619, "Weapon Damage Increase");
        Tip(285, 126, 69, 24, 1061157, "Followers");
        Tip(285, 154, 69, 24, 1075629, "Swing Speed Increase");
        Tip(365, 70, 55, 24, 1075625, "Lower Reagent Cost");
        Tip(365, 98, 55, 24, 1075628, "Spell Damage Increase");
        Tip(365, 126, 55, 24, 1075617, "Faster Casting");
        Tip(365, 154, 55, 24, 1075618, "Faster Cast Recovery");
        Tip(445, 154, 55, 24, 1061156, "Gold");
        Tip(445, 76, 40, 14, 1061158, "Physical Resistance");
        Tip(445, 92, 40, 14, 1061159, "Fire Resistance");
        Tip(445, 106, 40, 14, 1061160, "Cold Resistance");
        Tip(445, 120, 40, 14, 1061161, "Poison Resistance");
        Tip(445, 134, 40, 14, 1061162, "Energy Resistance");
        // ClassicUO StatusGumpModern, UseUOPGumps. Alpha 0. The tooltip is Minimize or Open Health Bar.
        var cornerTip = UOSettings.GetBool("StatusGumpBarMutuallyExclusive", true) ? "Minimize" : "Open Health Bar";
        Add(new HitBox(540, 180, 16, 16, cornerTip, 0) { CanMove = true });
        _buffs = Add(new Label("", false, StatHue, 1) { X = 40, Y = 170, IsVisible = false });
    }

    void Tip(int x, int y, int w, int h, int cliloc, string fallback) {
        var text = UOGamePackets.ClilocText(cliloc);
        if (string.IsNullOrEmpty(text) || text == "#" + cliloc || text.StartsWith("MegaCliloc: missing " + cliloc)) text = fallback;
        // ClassicUO StatusGumpModern HitBox alpha is 0.
        Add(new HitBox(x, y, w, h, text, 0) { CanMove = true });
    }

    public override void OnMouseUp(int x, int y, int button) {
        if (button != 1) return;
        var lx = x - X;
        var ly = y - Y;
        if (World.TargetManager.IsTargeting) {
            World.TargetManager.Target(UOLoginNet.PlayerSerial, UOLoginNet.PlayerBody, UOLoginNet.PlayerX, UOLoginNet.PlayerY, (sbyte)UOLoginNet.PlayerZ);
            Mouse.LastLeftButtonClickTime = 0;
            return;
        }
        else if (UOLoginNet.HasTarget) {
            UOLoginNet.TargetSerial(UOLoginNet.PlayerSerial);
            Mouse.LastLeftButtonClickTime = 0;
            return;
        }
        // StatusGumpModern, UseUOPGumps. The corner is the open-bar hit. ClassicUO opens from OnMouseUp.
        if (lx < 540 || ly < 180 || lx > Width + 16 || ly > Height + 16) return;
        var off = Mouse.LDragOffset;
        var ax = off.X < 0 ? -off.X : off.X;
        var ay = off.Y < 0 ? -off.Y : off.Y;
        if (ax >= 5 || ay >= 5) return;
        var player = UOLoginNet.PlayerSerial;
        UIManager.GetGump<MobileHealthGump>(player)?.Dispose();
        UIManager.GetGump<HealthBarGumpCustom>(player)?.Dispose();
        if (UOSettings.GetBool("CustomBarsToggled", false))
            UIManager.Add(new HealthBarGumpCustom(World, player) { X = X, Y = Y });
        else
            UIManager.Add(new MobileHealthGump(World, player) { X = X, Y = Y });
        if (UOSettings.GetBool("StatusGumpBarMutuallyExclusive", true)) Dispose();
    }

    public override void OnMouseDown(int x, int y, int button) {
        if (World.TargetManager.IsTargeting) {
            World.TargetManager.Target(UOLoginNet.PlayerSerial, UOLoginNet.PlayerBody, UOLoginNet.PlayerX, UOLoginNet.PlayerY, (sbyte)UOLoginNet.PlayerZ);
            Mouse.LastLeftButtonClickTime = 0;
        }
        else if (UOLoginNet.HasTarget) {
            UOLoginNet.TargetSerial(UOLoginNet.PlayerSerial);
            Mouse.LastLeftButtonClickTime = 0;
        }
    }

    public override void OnButtonClick(int buttonID) {
        if (buttonID != BuffIcon) return;
        var gump = UIManager.GetGump<BuffGump>();
        if (gump == null) UIManager.Add(new BuffGump(World));
        else {
            gump.SetInScreen();
            gump.BringOnTop();
        }
    }

    static Label Slot(int x, int y) => new Label("", false, StatHue, 1) { X = x, Y = y, IsVisible = false };

    public override void Update() {
        var rev = UOLoginNet.WorldRevision;
        if (rev != _rev) {
            _rev = rev;
            Apply();
        }
        ShowLocks();
        base.Update();
    }

    void Apply() {
        var found = UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var status);
        var name = found && !string.IsNullOrEmpty(status.Name) ? status.Name : UOLoginNet.NameOf(UOLoginNet.PlayerSerial);
        _name.Text = name;
        if (found) {
            Show(_hits, status.Hits);
            Show(_hitsMax, status.HitsMax);
        }
        else {
            _hits.IsVisible = false;
            _hitsMax.IsVisible = false;
        }
        var extra = found && status.HasStats;
        _showStats = extra;
        if (extra) {
            Show(_str, status.Str);
            Show(_dex, status.Dex);
            Show(_intel, status.Int);
            Show(_stam, status.Stam);
            Show(_stamMax, status.StamMax);
            Show(_mana, status.Mana);
            Show(_manaMax, status.ManaMax);
        }
        else {
            _str.IsVisible = false;
            _dex.IsVisible = false;
            _intel.IsVisible = false;
            _stam.IsVisible = false;
            _stamMax.IsVisible = false;
            _mana.IsVisible = false;
            _manaMax.IsVisible = false;
        }
        UOPlayerStats stats = default;
        var rows = extra && UOLoginNet.TryPlayerStats(out stats);
        if (rows) {
            ShowText(_hitChance, stats.HitChance.ToString());
            ShowText(_defense, stats.Defense + "/" + stats.MaxDefense);
            ShowText(_lowerMana, stats.LowerMana.ToString());
            ShowText(_statCap, stats.StatsCap.ToString());
            ShowText(_luck, stats.Luck.ToString());
            ShowText(_weight, stats.Weight.ToString());
            ShowText(_weightMax, stats.WeightMax.ToString());
            ShowText(_damageInc, stats.DamageInc.ToString());
            ShowText(_swing, stats.Swing.ToString());
            ShowText(_gold, stats.Gold.ToString());
            ShowText(_damage, stats.DamageMin + "-" + stats.DamageMax);
            ShowText(_followers, stats.Followers + "/" + stats.FollowersMax);
            ShowText(_lowerReagent, stats.LowerReagent.ToString());
            ShowText(_spellDamage, stats.SpellDamage.ToString());
            ShowText(_fasterCast, stats.FasterCast.ToString());
            ShowText(_fasterRecovery, stats.FasterRecovery.ToString());
            ShowText(_ar, stats.Physical + "/" + stats.MaxPhys);
            ShowText(_rf, stats.Fire + "/" + stats.MaxFire);
            ShowText(_rc, stats.Cold + "/" + stats.MaxCold);
            ShowText(_rp, stats.Poison + "/" + stats.MaxPoison);
            ShowText(_re, stats.Energy + "/" + stats.MaxEnergy);
        }
        else HideRows();
        _buffRows.Clear();
        UOLoginNet.CopyBuffs(_buffRows);
        // The UOP combat row sits on y 161. The buff name line stays only while those rows are hidden.
        if (rows || _buffRows.Count == 0) _buffs.IsVisible = false;
        else {
            var text = "";
            foreach (var buff in _buffRows) {
                var bit = string.IsNullOrEmpty(buff.Text) ? buff.Graphic.ToString() : buff.Text;
                text = text.Length == 0 ? bit : text + "  " + bit;
                if (text.Length > 80) break;
            }
            _buffs.Text = text;
            _buffs.IsVisible = true;
        }
    }

    static void Show(Label label, ushort value) {
        label.Text = value.ToString();
        label.IsVisible = true;
    }

    static void ShowText(Label label, string text) {
        label.Text = text;
        label.IsVisible = true;
    }

    void HideRows() {
        _hitChance.IsVisible = false;
        _defense.IsVisible = false;
        _lowerMana.IsVisible = false;
        _statCap.IsVisible = false;
        _luck.IsVisible = false;
        _weight.IsVisible = false;
        _weightMax.IsVisible = false;
        _damageInc.IsVisible = false;
        _swing.IsVisible = false;
        _gold.IsVisible = false;
        _damage.IsVisible = false;
        _followers.IsVisible = false;
        _lowerReagent.IsVisible = false;
        _spellDamage.IsVisible = false;
        _fasterCast.IsVisible = false;
        _fasterRecovery.IsVisible = false;
        _ar.IsVisible = false;
        _rf.IsVisible = false;
        _rc.IsVisible = false;
        _rp.IsVisible = false;
        _re.IsVisible = false;
    }

    void ShowLocks() {
        UOLoginNet.StatLocks(out var str, out var dex, out var intel);
        if (!_seenLocks || str != _seenStr || dex != _seenDex || intel != _seenInt) {
            _strL = _seenStr = str;
            _dexL = _seenDex = dex;
            _intL = _seenInt = intel;
            _seenLocks = true;
        }
        if (_showStats) {
            _strLock.ShowState(_strL);
            _dexLock.ShowState(_dexL);
            _intLock.ShowState(_intL);
        }
        else {
            _strLock.IsVisible = false;
            _dexLock.IsVisible = false;
            _intLock.IsVisible = false;
        }
    }

    void CycleLock(byte stat) {
        var cur = stat == 0 ? _strL : stat == 1 ? _dexL : _intL;
        var next = (byte)((cur + 1) % 3);
        if (stat == 0) _strL = next;
        else if (stat == 1) _dexL = next;
        else _intL = next;
        UOLoginNet.Send(OutgoingPackets.Send_StatLockStateRequest(stat, next));
        if (!_showStats) return;
        if (stat == 0) _strLock.ShowState(next);
        else if (stat == 1) _dexLock.ShowState(next);
        else _intLock.ShowState(next);
    }

    static ushort LockGraphic(byte state) => state == 1 ? (ushort)0x0986 : state == 2 ? (ushort)0x082C : (ushort)0x0984;

    static string LockWord(byte state) => state == 1 ? "down" : state == 2 ? "locked" : "up";

    sealed class StatLock : Control {
        readonly StatusGump _owner;
        readonly byte _stat;
        readonly GumpPic _pic;
        readonly Label _word;

        public StatLock(StatusGump owner, byte stat, int x, int y) {
            _owner = owner;
            _stat = stat;
            X = x;
            Y = y;
            AcceptMouseInput = true;
            IsVisible = false;
            var graphic = LockGraphic(0);
            // GumpPic disposes when GumpMetrics.TrySize fails.
            if (GumpMetrics.TrySize(graphic, out _, out _)) {
                var pic = new GumpPic(0, 0, graphic, 0) { AcceptMouseInput = false, CanMove = false };
                if (!pic.IsDisposed) {
                    _pic = pic;
                    Width = pic.Width;
                    Height = pic.Height;
                    Add(pic);
                }
            }
            if (_pic == null) {
                _word = new Label("", false, StatHue, 1);
                Add(_word);
            }
        }

        public void ShowState(byte state) {
            if (_pic != null && !_pic.IsDisposed) {
                _pic.Graphic = LockGraphic(state);
                if (!_pic.IsDisposed) {
                    Width = _pic.Width;
                    Height = _pic.Height;
                }
            }
            else if (_word != null) _word.Text = LockWord(state);
            IsVisible = true;
        }

        public override void OnMouseClick(int x, int y) => _owner.CycleLock(_stat);
    }
}
