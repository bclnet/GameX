// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO BuffGump. Icons are UOLoginNet.CopyBuffs. One gump, not one per icon.
/// Background starts at 0x7580. The button is 0x7585 / 0x7589 and cycles 0x757F through 0x7582.
/// Opened at 100, 100, which is where ClassicUO adds it from the status button.
/// A buff icon tooltip is the stored text plus "\nID: " and the BuffIconType name. When remaining time is > 0 the tooltip uses ClassicUO TimeLeft on a 1000 ms gate. Hours are TimeSpan.Hours. The buff text is a line under the bar. Timer text on the icon follows UOSettings BuffBarTime.
/// </summary>
public sealed class BuffGump : Gump {
    static readonly List<UOBuffState> Copy = [];

    readonly GumpPic _back;
    readonly Button _button;
    readonly List<Control> _icons = [];
    readonly List<UOBuffState> _shown = [];
    // One slot per _shown row, in Rebuild's loop order. A missing graphic is null.
    readonly List<GumpPic> _pics = [];
    readonly List<Label> _timers = [];
    readonly Dictionary<ushort, ushort> _packet = [];
    readonly Dictionary<ushort, uint> _expire = [];
    Dir _direction;
    ushort _graphic;
    int _shiftX, _shiftY;
    uint _nextTimerText;
    uint _updateTooltipTime;

    public BuffGump(World world) : base(world, 0, 0) {
        X = 100;
        Y = 100;
        CanMove = true;
        CanCloseWithRightClick = true;
        AcceptMouseInput = true;
        _direction = Dir.LeftHorizontal;
        _graphic = 0x7580;
        _back = new GumpPic(0, 0, _graphic, 0) { LocalSerial = 1 };
        if (!_back.IsDisposed) Add(_back);
        _button = new Button(0, 0x7585, 0x7589, 0x7589) { ButtonAction = ButtonAction.Activate };
        if (!_button.IsDisposed) Add(_button);
        PlaceChrome();
        SetInScreen();
    }

    static string _sig = "";

    public static void Refresh(World world) {
        UOLoginNet.CopyBuffs(Copy);
        var open = UIManager.GetGump<BuffGump>();
        var sig = Sig(Copy);
        // A closed bar stays closed until the icon list changes. CopyBuffs is every frame, not a Take.
        if (open == null) {
            if (Copy.Count == 0 || sig == _sig) return;
            UIManager.Add(open = new BuffGump(world));
        }
        open.Apply(Copy);
        _sig = sig;
    }

    public override void OnButtonClick(int buttonID) {
        if (buttonID != 0) return;
        _graphic++;
        if (_graphic > 0x7582) _graphic = 0x757F;
        _direction = _graphic switch {
            0x7580 => Dir.LeftHorizontal,
            0x7581 => Dir.RightVertical,
            0x7582 => Dir.RightHorizontal,
            _ => Dir.LeftVertical,
        };
        PlaceChrome();
        Rebuild();
    }

    void Apply(List<UOBuffState> rows) {
        if (Same(rows)) return;
        NoteExpire(rows);
        _shown.Clear();
        foreach (var row in rows) _shown.Add(row);
        Rebuild();
    }

    // Packet Timer <= 0 is no countdown. Otherwise the expire tick is Time.Ticks + packetTimer * 1000.
    // An unchanged packet Timer keeps the expire already stored, so the countdown does not freeze.
    void NoteExpire(List<UOBuffState> rows) {
        foreach (var row in rows) {
            if (_packet.TryGetValue(row.Type, out var prev) && prev == row.Timer) continue;
            _packet[row.Type] = row.Timer;
            _expire[row.Type] = row.Timer <= 0 ? 0xFFFF_FFFFu : Time.Ticks + (uint)row.Timer * 1000u;
        }
        var drop = new List<ushort>();
        foreach (var type in _packet.Keys) {
            var keep = false;
            foreach (var row in rows) if (row.Type == type) { keep = true; break; }
            if (!keep) drop.Add(type);
        }
        foreach (var type in drop) {
            _packet.Remove(type);
            _expire.Remove(type);
        }
    }

    int Remaining(ushort type) {
        if (!_expire.TryGetValue(type, out var expire) || expire == 0xFFFF_FFFFu) return 0;
        if (Time.Ticks >= expire) return 0;
        return (int)(expire - Time.Ticks);
    }

    bool Same(List<UOBuffState> rows) {
        if (rows.Count != _shown.Count) return false;
        for (var i = 0; i < rows.Count; i++) {
            var a = rows[i];
            var b = _shown[i];
            if (a.Type != b.Type || a.Graphic != b.Graphic || a.Timer != b.Timer || a.Text != b.Text) return false;
        }
        return true;
    }

    void PlaceChrome() {
        if (_back != null && !_back.IsDisposed) {
            _back.Graphic = _graphic;
            _back.X = 0;
            _back.Y = 0;
        }
        if (_button == null || _button.IsDisposed) return;
        switch (_direction) {
            case Dir.LeftHorizontal: _button.X = -2; _button.Y = 36; break;
            case Dir.RightVertical: _button.X = 34; _button.Y = 78; break;
            case Dir.RightHorizontal: _button.X = 76; _button.Y = 36; break;
            default: _button.X = 0; _button.Y = 0; break;
        }
    }

    void Rebuild() {
        // Undo previous shift to restore anchor position
        X -= _shiftX;
        Y -= _shiftY;
        _shiftX = 0;
        _shiftY = 0;
        PlaceChrome();
        foreach (var icon in _icons) {
            icon.Parent = null;
            icon.Dispose();
        }
        _icons.Clear();
        _pics.Clear();
        _timers.Clear();
        WantUpdateSize = true;
        var textY = (_back == null || _back.IsDisposed ? 48 : _back.Height) + 8;
        for (var i = 0; i < _shown.Count; i++) {
            var buff = _shown[i];
            var pic = new GumpPic(0, 0, buff.Graphic, 0) { CanMove = true };
            PlaceIcon(pic, i);
            if (!pic.IsDisposed) {
                Add(pic);
                _icons.Add(pic);
                _pics.Add(pic);
                pic.SetTooltip(buff.Text + "\nID: " + BuffId(buff.Type));
            }
            else _pics.Add(null);
            _timers.Add(null);
            var plain = Plain(buff.Text);
            if (plain.Length == 0) plain = buff.Type.ToString();
            var parts = plain.Replace("\r", "").Split('\n');
            foreach (var part in parts) {
                if (part.Length == 0) continue;
                var label = new Label(part, true, 0x0386, 1) { X = 8, Y = textY };
                Add(label);
                _icons.Add(label);
                textY += 16;
            }
        }
        ShiftIcons();
        for (var i = 0; i < _pics.Count; i++) {
            var pic = _pics[i];
            if (pic == null || pic.IsDisposed) continue;
            var timer = new Label("", true, 0xFFFF, 2) { X = pic.X - 3, Y = pic.Y + pic.Height / 2 - 3, IsVisible = false };
            Add(timer);
            _icons.Add(timer);
            _timers[i] = timer;
        }
        _nextTimerText = 0;
        _updateTooltipTime = 0;
        TickTimers();
    }

    void ShiftIcons() {
        int minX = 0, minY = 0;
        foreach (var pic in _pics) {
            if (pic == null || pic.IsDisposed) continue;
            if (pic.X < minX) minX = pic.X;
            if (pic.Y < minY) minY = pic.Y;
        }
        if (minX >= 0 && minY >= 0) return;
        int shiftX = minX < 0 ? -minX : 0;
        int shiftY = minY < 0 ? -minY : 0;
        foreach (var pic in _pics) {
            if (pic == null || pic.IsDisposed) continue;
            pic.X += shiftX;
            pic.Y += shiftY;
        }
        if (_back != null && !_back.IsDisposed) {
            _back.X += shiftX;
            _back.Y += shiftY;
        }
        if (_button != null && !_button.IsDisposed) {
            _button.X += shiftX;
            _button.Y += shiftY;
        }
        _shiftX = -shiftX;
        _shiftY = -shiftY;
        X += _shiftX;
        Y += _shiftY;
    }

    public override void Update() {
        base.Update();
        TickTimers();
        if (_updateTooltipTime < Time.Ticks) {
            _updateTooltipTime = Time.Ticks + 1000;
            for (var i = 0; i < _shown.Count && i < _pics.Count; i++) {
                var pic = _pics[i];
                if (pic == null || pic.IsDisposed) continue;
                var buff = _shown[i];
                var remain = Remaining(buff.Type);
                var head = buff.Text + "\nID: " + BuffId(buff.Type);
                if (remain <= 0) continue;
                var hours = remain / 3600000 % 24;
                var minutes = remain / 60000 % 60;
                var seconds = remain / 1000 % 60;
                pic.SetTooltip(string.Format("{0}\nTime left: {1:00}:{2:00}:{3:00}", head, hours, minutes, seconds));
            }
        }
    }

    void TickTimers() {
        var show = UOSettings.GetBool("BuffBarTime", false);
        var refresh = Time.Ticks >= _nextTimerText;
        if (refresh) _nextTimerText = Time.Ticks + 1000;
        for (var i = 0; i < _shown.Count && i < _timers.Count; i++) {
            var label = _timers[i];
            if (label == null || label.IsDisposed) continue;
            var pic = i < _pics.Count ? _pics[i] : null;
            if (pic != null && !pic.IsDisposed) {
                label.X = pic.X - 3;
                label.Y = pic.Y + pic.Height / 2 - 3;
            }
            var remain = Remaining(_shown[i].Type);
            if (!show || remain <= 0) {
                label.IsVisible = false;
                continue;
            }
            label.IsVisible = true;
            if (refresh || label.Text.Length == 0) label.Text = TimerText(remain);
        }
    }

    static string TimerText(int remain) {
        var hours = remain / 3600000 % 24;
        var minutes = remain / 60000 % 60;
        var seconds = remain / 1000 % 60;
        if (hours > 0) return string.Format("+{0}hr", hours);
        if (minutes > 0) return minutes + ":" + seconds.ToString("00");
        return seconds.ToString("00") + "s";
    }

    void PlaceIcon(GumpPic pic, int index) {
        var offset = index * 31;
        var bw = _back == null || _back.IsDisposed ? 0 : _back.Width;
        var bh = _back == null || _back.IsDisposed ? 0 : _back.Height;
        switch (_direction) {
            case Dir.LeftVertical: pic.X = 25; pic.Y = 26 + offset; break;
            case Dir.LeftHorizontal: pic.X = 26 + offset; pic.Y = 5; break;
            case Dir.RightVertical: pic.X = 5; pic.Y = bh - 48 - offset; break;
            default: pic.X = bw - 48 - offset; pic.Y = 5; break;
        }
    }

    static string Sig(List<UOBuffState> rows) {
        var parts = new string[rows.Count];
        for (var i = 0; i < rows.Count; i++) {
            var row = rows[i];
            parts[i] = row.Type + ":" + row.Graphic + ":" + row.Timer + ":" + row.Text;
        }
        System.Array.Sort(parts, System.StringComparer.Ordinal);
        return string.Join("\n", parts);
    }

    static string Plain(string text) {
        if (string.IsNullOrEmpty(text)) return "";
        return text.Replace("<left>", "").Replace("</left>", "");
    }

    // ClassicUO prints icon.Type, which is BuffIconType. An undefined value prints the number.
    static string BuffId(ushort type) => ((BuffIconType)type).ToString();

    enum Dir { LeftVertical, LeftHorizontal, RightVertical, RightHorizontal }
}
