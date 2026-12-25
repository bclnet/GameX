// SPDX-License-Identifier: BSD-2-Clause

using System;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO JournalGump, the gump OpenJournal adds. ResizableJournal is the other journal and is not used here.
/// Scroll art is ExpandableScroll 0x1F40 with title 0x82A, minimize 0x82D or 0x830, and ScrollFlag 0x0828.
/// A journal row is JournalManager.Entries. An empty name is the text. Any other name is "Name: text".
/// Dark mode is the Dark mode checkbox. JournalDarkMode tints the scroll hue 903. System, Objects, Client, and Guild sit on the filter row and hide while minimized.
/// Label rows stay one unwrapped line. The list height follows Height - (98 + DiffY). The wheel calls ScrollFlag.
/// </summary>
public sealed class JournalGump : Gump {
    const int DiffY = 22;
    const int ViewH = 300;
    const int TextX = 25;
    const int TextY = DiffY + 36;
    const int RowH = 16;
    // JournalManager caps Entries at 100. Each passing line is one Label.
    const int Rows = 100;
    const ushort ScrollGraphic = 0x1F40;
    const ushort TitleGraphic = 0x82A;
    const ushort OpenGraphic = 0x82D;
    const ushort ClosedGraphic = 0x830;
    const ushort DarkModeHue = 903;
    const string DarkModeText = "Dark mode";

    readonly MinPic _minPic;
    readonly MinHit _minHit;
    readonly ExpandableScroll _background;
    readonly ScrollFlag _scrollBar;
    readonly Label[] _rows;
    readonly Label[] _hours;
    readonly Checkbox[] _filters = new Checkbox[4];
    readonly Checkbox _darkMode;
    int _rev = -1;
    int _pass;
    int _textH = ViewH - (98 + DiffY);
    bool _minimized;

    public JournalGump(World world) : base(world, 0, 0) {
        Height = ViewH;
        CanMove = true;
        CanCloseWithRightClick = true;
        X = 64;
        Y = 64;
        _minPic = new MinPic(this);
        Keep(_minPic);
        // ClassicUO JournalGump adds ExpandableScroll at 0, DiffY, Height - DiffY, 0x1F40, title 0x82A.
        _background = new ExpandableScroll(0, DiffY, Height - DiffY, ScrollGraphic) {
            TitleGumpID = TitleGraphic
        };
        Keep(_background);
        _rows = new Label[Rows];
        _hours = new Label[Rows];
        for (var i = 0; i < Rows; i++) {
            _hours[i] = new Label("", true, 1150, 1) { X = TextX, Y = TextY + i * RowH, IsVisible = false };
            Add(_hours[i]);
            _rows[i] = new Label("", false, 0, 3) { X = TextX, Y = TextY + i * RowH, IsVisible = false };
            Add(_rows[i]);
        }
        // ClassicUO JournalGump ScrollFlag at -25, DiffY + 36, Height - DiffY, true.
        _scrollBar = new ScrollFlag(-25, TextY, Height - DiffY, true);
        Keep(_scrollBar);
        var cx = 43;
        var dist = 75;
        _filters[0] = new Checkbox(0x00D2, 0x00D3, "System", 6, 0x0386, false) {
            X = cx,
            LocalSerial = 1,
            IsChecked = UOSettings.GetBool("ShowJournalSystem", true)
        };
        _filters[1] = new Checkbox(0x00D2, 0x00D3, "Objects", 6, 0x0386, false) {
            X = cx + dist,
            LocalSerial = 2,
            IsChecked = UOSettings.GetBool("ShowJournalObjects", true)
        };
        _filters[2] = new Checkbox(0x00D2, 0x00D3, "Client", 6, 0x0386, false) {
            X = cx + dist * 2,
            LocalSerial = 0,
            IsChecked = UOSettings.GetBool("ShowJournalClient", true)
        };
        _filters[3] = new Checkbox(0x00D2, 0x00D3, "Guild", 6, 0x0386, false) {
            X = cx + dist * 3,
            LocalSerial = 3,
            IsChecked = UOSettings.GetBool("ShowJournalGuildAlly", true)
        };
        for (var i = 0; i < _filters.Length; i++) {
            _filters[i].ValueChanged += OnFilter;
            Keep(_filters[i]);
        }
        var darkTextW = GumpArt.Sink?.MeasureText(DarkModeText, 6) ?? DarkModeText.Length * 6;
        var backW = _background != null && !_background.IsDisposed ? _background.Width : 0;
        if (backW <= 0) GumpMetrics.TrySize((ushort)(ScrollGraphic + 2), out backW, out _);
        _darkMode = new Checkbox(0x00D2, 0x00D3, DarkModeText, 6, 0x0288, false) {
            X = backW - darkTextW - 2,
            Y = DiffY + 7,
            IsChecked = UOSettings.GetBool("JournalDarkMode", false)
        };
        _darkMode.ValueChanged += OnDarkMode;
        Keep(_darkMode);
        Hue = (ushort)(UOSettings.GetBool("JournalDarkMode", false) ? DarkModeHue : 0);
        _minHit = new MinHit(this);
        Add(_minHit);
        Place();
    }

    public ushort Hue {
        get => _background == null || _background.IsDisposed ? (ushort)0 : _background.Hue;
        set {
            if (_background != null && !_background.IsDisposed) _background.Hue = value;
        }
    }

    public override void Update() {
        var rev = Stamp();
        if (rev != _rev) {
            _rev = rev;
            Fill();
        }
        Place();
        WantUpdateSize = true;
        base.Update();
        // ClassicUO JournalGump.Update. ExpandableScroll.Update does not call the parent, so Height follows SpecialHeight here.
        if (_background != null && !_background.IsDisposed) {
            Height = DiffY + _background.SpecialHeight;
            _textH = Height - (98 + DiffY);
            if (_textH < 0) _textH = 0;
            for (var i = 0; i < _filters.Length; i++) {
                var box = _filters[i];
                if (box.IsDisposed) continue;
                box.Y = _background.Height - box.Height - DiffY + 10;
            }
        }
        PlaceRows();
    }

    public override void OnMouseWheel(bool up) {
        if (_scrollBar != null && !_scrollBar.IsDisposed) _scrollBar.OnMouseWheel(up);
    }

    void Keep(Control c) {
        if (!c.IsDisposed) Add(c);
    }

    void Fill() {
        var n = 0;
        foreach (var entry in JournalManager.Entries) {
            if (n >= Rows) break;
            if (entry == null) continue;
            if (!string.IsNullOrEmpty(entry.Name) && IgnoreManager.Instance.IgnoredCharsList.Contains(entry.Name)) continue;
            if (!CanBeDrawn(entry.TextType)) continue;
            var row = _rows[n];
            var hour = _hours[n];
            // ClassicUO JournalGump.AddEntry draws the time as font 1, unicode, hue 1150, then the line after that width.
            hour.Font = 1;
            hour.IsUnicode = true;
            hour.Hue = 1150;
            hour.Text = $"{entry.Time:t} ";
            row.Font = entry.Font;
            row.IsUnicode = entry.IsUnicode;
            row.Text = string.IsNullOrEmpty(entry.Name) ? entry.Text : $"{entry.Name}: {entry.Text}";
            row.Hue = entry.Hue;
            n++;
        }
        _pass = n;
        for (; n < Rows; n++) {
            _rows[n].IsVisible = false;
            _hours[n].IsVisible = false;
        }
        PlaceRows();
    }

    static int Stamp() {
        var hash = JournalManager.Entries.Count;
        foreach (var entry in JournalManager.Entries) {
            if (entry == null) continue;
            hash = unchecked(hash * 31 + (entry.Text != null ? entry.Text.GetHashCode() : 0));
            hash = unchecked(hash * 31 + (entry.Name != null ? entry.Name.GetHashCode() : 0));
            hash = unchecked(hash * 31 + entry.Time.GetHashCode());
            hash = unchecked(hash * 31 + entry.Hue);
            hash = unchecked(hash * 31 + entry.TextType);
            hash = unchecked(hash * 31 + entry.Font);
            hash = unchecked(hash * 31 + (entry.IsUnicode ? 1 : 0));
            hash = unchecked(hash * 31 + (int)entry.MessageType);
        }
        return hash;
    }

    void Place() {
        var backH = _background != null && !_background.IsDisposed ? _background.Height : Height - DiffY;
        if (backH <= 0) backH = Height - DiffY;
        for (var i = 0; i < _filters.Length; i++) {
            var box = _filters[i];
            if (box.IsDisposed) continue;
            box.Y = backH - box.Height - DiffY + 10;
        }
        if (_darkMode != null && !_darkMode.IsDisposed) {
            var darkTextW = GumpArt.Sink?.MeasureText(DarkModeText, 6) ?? DarkModeText.Length * 6;
            var darkBackW = _background != null && !_background.IsDisposed && _background.Width > 0 ? _background.Width : 0;
            if (darkBackW <= 0) GumpMetrics.TrySize((ushort)(ScrollGraphic + 2), out darkBackW, out _);
            _darkMode.X = darkBackW - darkTextW - 2;
            _darkMode.Y = DiffY + 7;
        }
        PlaceRows();
        if (_minimized) HideForMin();
        else ShowChrome();
    }

    void PlaceRows() {
        // ClassicUO RenderedTextList.Update places the flag from the list width. Label rows stay 16 tall and are not clipped.
        var textH = _textH;
        if (textH < 0) textH = 0;
        var backW = _background != null && !_background.IsDisposed ? _background.Width : 0;
        if (_scrollBar != null && !_scrollBar.IsDisposed) {
            var listW = backW - (_scrollBar.Width >> 1) - 5;
            _scrollBar.X = TextX + listW - (_scrollBar.Width >> 1) + 5;
            _scrollBar.Y = TextY;
            _scrollBar.Height = textH;
            var atEnd = _scrollBar.Value >= _scrollBar.MaxValue;
            var content = _pass * RowH;
            var max = content - textH;
            if (max > 0) {
                _scrollBar.MaxValue = max;
                if (atEnd) _scrollBar.Value = _scrollBar.MaxValue;
            }
            else {
                _scrollBar.MaxValue = 0;
                _scrollBar.Value = 0;
            }
            _scrollBar.IsVisible = !_minimized && _scrollBar.MaxValue > _scrollBar.MinValue;
        }
        var scroll = _scrollBar != null && !_scrollBar.IsDisposed ? _scrollBar.Value : 0;
        for (var i = 0; i < _pass && i < Rows; i++) {
            var row = _rows[i];
            var hour = _hours[i];
            var y = TextY + i * RowH - scroll;
            hour.X = TextX;
            hour.Y = y;
            row.X = TextX + hour.Width;
            row.Y = y;
            var show = !_minimized && y >= TextY && y + RowH <= TextY + textH;
            hour.IsVisible = show;
            row.IsVisible = show;
        }
    }

    void ShowChrome() {
        if (_background != null) Show(_background);
        Show(_minPic);
        Show(_minHit);
        for (var i = 0; i < _filters.Length; i++) Show(_filters[i]);
        if (_darkMode != null) Show(_darkMode);
        PlaceRows();
    }

    void HideForMin() {
        foreach (var c in Children)
            if (c != _minPic) c.IsVisible = false;
        if (!_minPic.IsDisposed) _minPic.IsVisible = true;
    }

    void Show(Control c) {
        if (!c.IsDisposed) c.IsVisible = true;
    }

    void OnFilter(object sender, EventArgs e) {
        if (sender is not Checkbox box) return;
        switch (box.LocalSerial) {
            case 0: UOSettings.Set("ShowJournalClient", box.IsChecked); break;
            case 1: UOSettings.Set("ShowJournalSystem", box.IsChecked); break;
            case 2: UOSettings.Set("ShowJournalObjects", box.IsChecked); break;
            case 3: UOSettings.Set("ShowJournalGuildAlly", box.IsChecked); break;
        }
        Fill();
    }

    void OnDarkMode(object sender, EventArgs e) {
        if (sender is not Checkbox box) return;
        UOSettings.Set("JournalDarkMode", box.IsChecked);
        Hue = (ushort)(box.IsChecked ? DarkModeHue : 0);
    }

    // CLIENT 0, SYSTEM 1, OBJECT 2, GUILD_ALLY 3. The stored JournalEntry.TextType is the filter.
    static bool CanBeDrawn(byte type) {
        if (type == 0 && !UOSettings.GetBool("ShowJournalClient", true)) return false;
        if (type == 1 && !UOSettings.GetBool("ShowJournalSystem", true)) return false;
        if (type == 2 && !UOSettings.GetBool("ShowJournalObjects", true)) return false;
        if (type == 3 && !UOSettings.GetBool("ShowJournalGuildAlly", true)) return false;
        return true;
    }

    public bool Minimized {
        get => _minimized;
        set {
            if (_minimized == value) return;
            _minimized = value;
            if (!_minPic.IsDisposed) {
                _minPic.Graphic = value ? ClosedGraphic : OpenGraphic;
                _minPic.X = value ? 0 : 160;
            }
            if (value) HideForMin();
            else {
                ShowChrome();
                Fill();
            }
            WantUpdateSize = true;
        }
    }

    sealed class MinPic : GumpPic {
        readonly JournalGump _owner;

        public MinPic(JournalGump owner) : base(160, 0, OpenGraphic, 0) => _owner = owner;

        public override bool OnMouseDoubleClick(int x, int y, int button) {
            // ClassicUO journal restore sets Result. A miss leaves the GumpPic default bubble.
            if (button == 1 && _owner.Minimized) {
                _owner.Minimized = false;
                return true;
            }
            return base.OnMouseDoubleClick(x, y, button);
        }
    }

    sealed class MinHit : Control {
        readonly JournalGump _owner;

        public MinHit(JournalGump owner) {
            _owner = owner;
            X = 160;
            Y = 0;
            Width = 23;
            Height = 24;
            AcceptMouseInput = true;
        }

        public override void OnMouseClick(int x, int y) {
            if (!_owner.Minimized) _owner.Minimized = true;
        }
    }
}
