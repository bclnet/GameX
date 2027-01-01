// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO StatusGumpOld. Background 0x0802. Name 86,42. Str, dex, and int at 86 y 62, 74, and 86.
/// Hits, mana, and stamina are current/max at 171 y 62, 74, and 86. Sex and AR sit under the stats. Gold and weight sit under the vitals.
/// Locks sit at x 28, the gumpartLegacyMUL.uop column StatusGump already uses: gump 0x0984 up, 0x0986 down, or 0x082C locked.
/// A missing gumpart keeps the word up, down, or locked. A click sends Send_StatLockStateRequest and cycles 0, 1, 2.
/// Labels refresh every 250 ms. A missing status or player block draws 0.
/// The buff icon opens BuffGump when none is open, from client 5.0.2.0.
/// A click in the corner (244, 112) opens one MobileHealthGump, or HealthBarGumpCustom when CustomBarsToggled is on.
/// </summary>
public sealed class StatusGumpOld : Gump {
    const ushort StatHue = 0x0386;
    const int BuffIcon = 0;
    const int OpenBarX = 244;
    const int OpenBarY = 112;
    readonly Label _name, _str, _dex, _intel, _sex, _ar, _hits, _mana, _stam, _gold, _weight;
    readonly StatLock _strLock, _dexLock, _intLock;
    byte _strL, _dexL, _intL, _seenStr, _seenDex, _seenInt;
    bool _seenLocks;
    uint _refreshTime;

    public StatusGumpOld(World world) : base(world, 0, 0) {
        if (UOSettings.GetBool("StatusGumpBarMutuallyExclusive", true)) {
            UIManager.GetGump<MobileHealthGump>(UOLoginNet.PlayerSerial)?.Dispose();
            UIManager.GetGump<HealthBarGumpCustom>(UOLoginNet.PlayerSerial)?.Dispose();
        }
        CanCloseWithRightClick = true;
        CanMove = true;
        Add(new GumpPic(0, 0, 0x0802, 0));
        _name = Add(new Label("", false, StatHue, 1) { X = 86, Y = 42 });
        var version = UltimaOnline.Current?.Version ?? default;
        if (version >= ClientVersion.CV_5020)
            Add(new Button(BuffIcon, 0x7538, 0x7539, 0x7539) { X = 20, Y = 42, ButtonAction = ButtonAction.Activate });
        _strLock = Add(new StatLock(this, 0, 28, 62));
        _str = Add(new Label("", false, StatHue, 1) { X = 86, Y = 62 });
        _dexLock = Add(new StatLock(this, 1, 28, 74));
        _dex = Add(new Label("", false, StatHue, 1) { X = 86, Y = 74 });
        _intLock = Add(new StatLock(this, 2, 28, 86));
        _intel = Add(new Label("", false, StatHue, 1) { X = 86, Y = 86 });
        _sex = Add(new Label("", false, StatHue, 1) { X = 86, Y = 98 });
        _ar = Add(new Label("", false, StatHue, 1) { X = 86, Y = 110 });
        _hits = Add(new Label("", false, StatHue, 1) { X = 171, Y = 62 });
        _mana = Add(new Label("", false, StatHue, 1) { X = 171, Y = 74 });
        _stam = Add(new Label("", false, StatHue, 1) { X = 171, Y = 86 });
        _gold = Add(new Label("", false, StatHue, 1) { X = 171, Y = 98 });
        _weight = Add(new Label("", false, StatHue, 1) { X = 171, Y = 110 });
        Tip(86, 61, 34, 12, 3000077, "Strength");
        Tip(86, 73, 34, 12, 3000078, "Dex");
        Tip(86, 85, 34, 12, 3000079, "Intelligence");
        Tip(86, 97, 34, 12, 3000076, "Sex");
        Tip(86, 109, 34, 12, 1062760, "Armor");
        Tip(171, 61, 66, 12, 3000080, "Hits");
        Tip(171, 73, 66, 12, 1061151, "Mana");
        Tip(171, 85, 66, 12, 1061150, "Stamina");
        Tip(171, 97, 66, 12, 1061156, "Gold");
        Tip(171, 109, 66, 12, 1061154, "Weight");
        Apply();
        ShowLocks();
    }

    /// <summary>ClassicUO GetStatusGump. The flag alone picks the open gump.</summary>
    public static Gump FindOpen() {
        Gump gump = UOSettings.GetBool("UseOldStatusGump", false) ? UIManager.GetGump<StatusGumpOld>() : UIManager.GetGump<StatusGump>();
        gump?.SetInScreen();
        return gump;
    }

    /// <summary>ClassicUO AddStatusGump. The caller sets X and Y.</summary>
    public static Gump Create(World world) {
        var version = UltimaOnline.Current?.Version ?? default;
        if (version < ClientVersion.CV_308Z || UOSettings.GetBool("UseOldStatusGump", false))
            return new StatusGumpOld(world);
        return new StatusGump(world);
    }

    void Tip(int x, int y, int w, int h, int cliloc, string fallback) {
        var text = UOGamePackets.ClilocText(cliloc);
        if (string.IsNullOrEmpty(text) || text == "#" + cliloc || text.StartsWith("MegaCliloc: missing " + cliloc)) text = fallback;
        // ClassicUO StatusGumpOld HitBox alpha is 0.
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
        // StatusGumpOld. The corner is the open-bar hit.
        if (lx < OpenBarX || ly < OpenBarY || lx > Width + 16 || ly > Height + 16) return;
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

    public override void Update() {
        if (IsDisposed) return;
        if (_refreshTime < Time.Ticks) {
            _refreshTime = Time.Ticks + 250;
            Apply();
        }
        ShowLocks();
        base.Update();
    }

    void Apply() {
        var found = UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var status);
        var name = found && !string.IsNullOrEmpty(status.Name) ? status.Name : UOLoginNet.NameOf(UOLoginNet.PlayerSerial);
        _name.Text = name ?? "";
        var hits = found ? status.Hits : (ushort)0;
        var hitsMax = found ? status.HitsMax : (ushort)0;
        var mana = found ? status.Mana : (ushort)0;
        var manaMax = found ? status.ManaMax : (ushort)0;
        var stam = found ? status.Stam : (ushort)0;
        var stamMax = found ? status.StamMax : (ushort)0;
        _str.Text = (found ? status.Str : (ushort)0).ToString();
        _dex.Text = (found ? status.Dex : (ushort)0).ToString();
        _intel.Text = (found ? status.Int : (ushort)0).ToString();
        _hits.Text = hits + "/" + hitsMax;
        _mana.Text = mana + "/" + manaMax;
        _stam.Text = stam + "/" + stamMax;
        var hasPlayer = UOLoginNet.TryPlayerStats(out var stats);
        // ClassicUO StatusGump reads World.Player.IsFemale. 0x11 writes that only when type > 0; otherwise CheckGraphicChange keeps the body.
        var female = hasPlayer ? stats.Female : found && status.HasStats ? status.Female : UOLoginNet.PlayerBody == 0x0191 || UOLoginNet.PlayerBody == 0x0193 || UOLoginNet.PlayerBody == 0x025E || UOLoginNet.PlayerBody == 0x029B;
        _sex.Text = female ? "F" : "M";
        _ar.Text = (hasPlayer ? stats.Physical : (short)0).ToString();
        _gold.Text = (hasPlayer ? stats.Gold : 0u).ToString();
        var weight = hasPlayer ? stats.Weight : (ushort)0;
        var weightMax = hasPlayer ? stats.WeightMax : (ushort)0;
        _weight.Text = weight + "/" + weightMax;
    }

    void ShowLocks() {
        UOLoginNet.StatLocks(out var str, out var dex, out var intel);
        if (!_seenLocks || str != _seenStr || dex != _seenDex || intel != _seenInt) {
            _strL = _seenStr = str;
            _dexL = _seenDex = dex;
            _intL = _seenInt = intel;
            _seenLocks = true;
        }
        _strLock.ShowState(_strL);
        _dexLock.ShowState(_dexL);
        _intLock.ShowState(_intL);
    }

    void CycleLock(byte stat) {
        var cur = stat == 0 ? _strL : stat == 1 ? _dexL : _intL;
        var next = (byte)((cur + 1) % 3);
        if (stat == 0) _strL = next;
        else if (stat == 1) _dexL = next;
        else _intL = next;
        UOLoginNet.Send(OutgoingPackets.Send_StatLockStateRequest(stat, next));
        if (stat == 0) _strLock.ShowState(next);
        else if (stat == 1) _dexLock.ShowState(next);
        else _intLock.ShowState(next);
    }

    static ushort LockGraphic(byte state) => state == 1 ? (ushort)0x0986 : state == 2 ? (ushort)0x082C : (ushort)0x0984;

    static string LockWord(byte state) => state == 1 ? "down" : state == 2 ? "locked" : "up";

    sealed class StatLock : Control {
        readonly StatusGumpOld _owner;
        readonly byte _stat;
        readonly GumpPic _pic;
        readonly Label _word;

        public StatLock(StatusGumpOld owner, byte stat, int x, int y) {
            _owner = owner;
            _stat = stat;
            X = x;
            Y = y;
            AcceptMouseInput = true;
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
