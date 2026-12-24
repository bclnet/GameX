// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO BulletinBoardGump. Command 0 is the board, 0x087A, name centered at 159, 36.
/// Command 1 is a summary row, 0x1523, in a ScrollArea at 127, 159, nine rows of 18.
/// Command 2 is the message. The hit at 15, 170 opens a new post.
/// Remove sends 0x71 command 6 and closes. A row double-click sends command 3.
/// Post sends 0x71 command 5 from the subject and the multiline body, then closes.
/// Reply only opens the local composer. A second board open disposes the open gump and adds a new one.
/// The scroll on a message is 0x0820 at height 408. Author, Date, and Title use the ClassicUO words.
/// Closing the board disposes every BulletinBoardItem.
/// </summary>
public sealed class BulletinBoardGump : Gump {
    readonly Label _name;
    readonly DataBox _databox;
    readonly List<BoardRow> _rows = [];

    public BulletinBoardGump(World world, uint serial, string name) : base(world, serial, serial) {
        WorldGump.ViewCenter(out var cx, out var cy);
        X = cx - 245;
        Y = cy - 205;
        CanMove = true;
        CanCloseWithRightClick = true;
        Add(new GumpPic(0, 0, 0x087A, 0));
        _name = new Label("", true, 1, 1) { Y = 36 };
        Add(_name);
        SetName(name);
        Add(new PostHit(this));
        var area = new ScrollArea(127, 159, 241, 18 * 9, false);
        Add(area);
        _databox = new DataBox(0, 0, 1, 1);
        _databox.WantUpdateSize = true;
        area.Add(_databox);
    }

    public static void Open(World world, UOBulletin row) {
        switch (row.Command) {
            case 0: OpenBoard(world, row); break;
            case 1: Summary(row); break;
            case 2: Message(world, row); break;
        }
    }

    public override void Dispose() {
        var extra = new List<Gump>();
        foreach (var gump in UIManager.Gumps)
            if (gump is BulletinBoardItem) extra.Add(gump);
        foreach (var gump in extra) gump.Dispose();
        base.Dispose();
    }

    public void Compose() {
        // ClassicUO GetGump matches LocalSerial. The item stores the board there and the message on ServerSerial.
        for (var n = UIManager.Gumps.First; n != null; n = n.Next) {
            if (n.Value.IsDisposed || n.Value is not BulletinBoardItem item || item.LocalSerial != ServerSerial) continue;
            item.Dispose();
            break;
        }
        var name = UOLoginNet.NameOf(UOLoginNet.PlayerSerial);
        UIManager.Add(new BulletinBoardItem(World, ServerSerial, 0, name, "", "Date/Time", "", 0) { X = 400, Y = 335 });
    }

    static void OpenBoard(World world, UOBulletin row) {
        // ClassicUO opens the board only when world.Items.Get finds that serial.
        if (!UOLoginNet.HasItem(row.Board)) return;
        var open = UIManager.GetGump<BulletinBoardGump>(row.Board);
        open?.Dispose();
        UIManager.Add(new BulletinBoardGump(world, row.Board, row.Name));
        UOLoginNet.NoteOpened(row.Board);
    }

    static void Summary(UOBulletin row) {
        var open = UIManager.GetGump<BulletinBoardGump>(row.Board);
        if (open == null) return;
        open.AddObject(row.Serial, row.Poster + " - " + row.Subject + " - " + row.Time);
    }

    static void Message(World world, UOBulletin row) {
        if (UIManager.GetGump<BulletinBoardGump>(row.Board) == null) return;
        var body = row.Lines == null || row.Lines.Length == 0 ? "" : string.Join("\n", row.Lines);
        if (body.Length > 0 && body[body.Length - 1] != '\n') body += "\n";
        body = body.TrimStart();
        var mine = UOLoginNet.NameOf(UOLoginNet.PlayerSerial);
        var variant = (byte)(1 + (row.Poster == mine ? 1 : 0));
        UIManager.Add(new BulletinBoardItem(world, row.Board, row.Serial, row.Poster, row.Subject, row.Time, body, variant) { X = 40, Y = 40 });
    }

    void SetName(string name) {
        _name.Text = name ?? "";
        _name.X = 159 + (170 - _name.Width) / 2;
        _name.Y = 36;
    }

    void AddObject(uint serial, string text) {
        for (var i = 0; i < _rows.Count; i++) {
            if (_rows[i].Serial != serial) continue;
            _rows[i].Parent = null;
            _rows[i].Dispose();
            _rows.RemoveAt(i);
            break;
        }
        var row = new BoardRow(serial, text);
        _rows.Add(row);
        _databox.Add(row);
        Reflow();
    }

    public void RemoveBulletinObject(uint serial) {
        for (var i = 0; i < _rows.Count; i++) {
            if (_rows[i].Serial != serial) continue;
            _rows[i].Parent = null;
            _rows[i].Dispose();
            _rows.RemoveAt(i);
            Reflow();
            return;
        }
    }

    void Reflow() {
        _databox.WantUpdateSize = true;
        _databox.ReArrangeChildren();
    }

    sealed class PostHit : Control {
        readonly BulletinBoardGump _owner;

        public PostHit(BulletinBoardGump owner) {
            _owner = owner;
            X = 15;
            Y = 170;
            Width = 80;
            Height = 80;
            AcceptMouseInput = true;
        }

        public override void OnMouseClick(int x, int y) => _owner.Compose();
    }

    sealed class BoardRow : Control {
        public BoardRow(uint serial, string text) {
            Serial = serial;
            CanMove = true;
            AcceptMouseInput = true;
            Width = 230;
            Height = 18;
            WantUpdateSize = false;
            var pic = new GumpPic(0, 0, 0x1523, 0) { AcceptMouseInput = false };
            if (!pic.IsDisposed) Add(pic);
            var useUnicode = (UltimaOnline.Current?.Version ?? default) >= ClientVersion.CV_305D;
            Add(new Label(text ?? "", useUnicode, useUnicode ? (ushort)0 : (ushort)0x0386, useUnicode ? (byte)1 : (byte)9) { X = 23, Y = 1 });
        }

        public uint Serial { get; }

        public override bool OnMouseDoubleClick(int x, int y, int button) {
            if (button != (int)MouseButtonType.Left) return false;
            Control root = this;
            while (root.Parent != null) root = root.Parent;
            if (root is not BulletinBoardGump board) return false;
            UOLoginNet.Send(OutgoingPackets.Send_BulletinBoardRequestMessage(board.LocalSerial, Serial));
            return true;
        }
    }
}

/// <summary>
/// ClassicUO BulletinBoardItem. Variant 0 posts (0x0883, 0x0886), 1 replies (0x0884), 2 removes (0x0885).
/// ServerSerial is the message. The board serial is stored beside it, because GetGump matches ServerSerial.
/// </summary>
public sealed class BulletinBoardItem : Gump {
    const ushort Scroll = 0x0820;
    const int Special = 408;

    readonly ExpandableScroll _articleContainer;
    readonly ScrollArea _area;
    readonly DataBox _databox;
    readonly GumpPic _head;
    readonly GumpPicTiled _rule;
    readonly Button _post, _reply, _remove;
    readonly StbTextBox _subject;
    readonly StbTextBox _textBox;
    readonly List<Label> _lines = [];
    readonly string _time;
    string _subjectText;

    public BulletinBoardItem(World world, uint board, uint message, string poster, string subject, string time, string body, byte variant)
        : base(world, board, message) {
        BoardSerial = board;
        _time = time ?? "";
        Height = Special;
        AcceptKeyboardInput = true;
        CanMove = true;
        CanCloseWithRightClick = true;
        _articleContainer = new ExpandableScroll(0, 0, Special, Scroll) {
            TitleGumpID = Scroll,
            AcceptMouseInput = true
        };
        Keep(_articleContainer);
        _area = new ScrollArea(0, 120, 272, 224, false);
        Add(_area);
        _databox = new DataBox(0, 0, 1, 1);
        _area.Add(_databox);
        _head = new GumpPic(97, 12, 0x0883, 0);
        _rule = new GumpPicTiled(30, 106, 235, 4, 0x0835);
        if (!_rule.IsDisposed) Add(_rule);
        var useUnicode = (UltimaOnline.Current?.Version ?? default) >= ClientVersion.CV_305D;
        _subject = new StbTextBox(useUnicode ? (byte)1 : (byte)9, -1, 150, useUnicode, 0) { Width = 150 };
        Add(_subject);
        ushort textColor = useUnicode ? (ushort)0 : (ushort)0x0386;
        _textBox = new StbTextBox(useUnicode ? (byte)1 : (byte)9, -1, 220, useUnicode, textColor) {
            X = 40,
            Y = 0,
            Width = 220,
            Height = 300,
            Multiline = true
        };
        _textBox.TextChanged += TextBoxChanged;
        _databox.Add(_textBox);
        _databox.WantUpdateSize = true;
        _databox.ReArrangeChildren();
        _post = new Button((int)ItemButton.Post, 0x0886, 0x0886) { X = 37, Y = Special - 50, ButtonAction = ButtonAction.Activate, ContainsByBounds = true };
        _reply = new Button((int)ItemButton.Reply, 0x0884, 0x0884) { X = 37, Y = Special - 50, ButtonAction = ButtonAction.Activate, ContainsByBounds = true };
        _remove = new Button((int)ItemButton.Remove, 0x0885, 0x0885) { X = 235, Y = Special - 50, ButtonAction = ButtonAction.Activate, ContainsByBounds = true };
        Keep(_post);
        Keep(_reply);
        Keep(_remove);
        Show(poster, subject, time, body, variant);
    }

    public uint BoardSerial { get; }

    public override void Update() {
        Place();
        var y = Height > 50 ? Height - 50 : Special - 50;
        if (_post != null && !_post.IsDisposed) _post.Y = y;
        if (_reply != null && !_reply.IsDisposed) _reply.Y = y;
        if (_remove != null && !_remove.IsDisposed) _remove.Y = y;
        base.Update();
    }

    public override void OnButtonClick(int buttonID) {
        if (_subject == null) return;
        switch ((ItemButton)buttonID) {
            case ItemButton.Post:
                UOLoginNet.Send(OutgoingPackets.Send_BulletinBoardPostMessage(BoardSerial, ServerSerial, _subject.Text ?? "", _textBox?.Text ?? ""));
                Dispose();
                break;
            case ItemButton.Remove:
                UOLoginNet.Send(OutgoingPackets.Send_BulletinBoardRemoveMessage(BoardSerial, ServerSerial));
                Dispose();
                break;
            case ItemButton.Reply:
                var name = UOLoginNet.NameOf(UOLoginNet.PlayerSerial);
                var next = new BulletinBoardItem(World, BoardSerial, ServerSerial, name, "RE: " + _subject.Text, _time, "", 0) { X = 400, Y = 335 };
                Dispose();
                UIManager.Add(next);
                break;
        }
    }

    public void Show(string poster, string subject, string time, string body, byte variant) {
        _subjectText = subject ?? "";
        WantUpdateSize = true;
        foreach (var line in _lines) {
            line.Parent = null;
            line.Dispose();
        }
        _lines.Clear();
        var useUnicode = (UltimaOnline.Current?.Version ?? default) >= ClientVersion.CV_305D;
        var offset = useUnicode ? -6 : 0;
        ushort hue = useUnicode ? (ushort)0 : (ushort)0x0386;
        byte headFont = useUnicode ? (byte)1 : (byte)6;
        byte valueFont = useUnicode ? (byte)1 : (byte)9;
        var author = new Label("Author:", useUnicode, hue, headFont) { X = 30, Y = 40 };
        Add(author);
        _lines.Add(author);
        var who = new Label(poster ?? "", useUnicode, hue, valueFont) { X = 30 + author.Width, Y = 46 + offset };
        Add(who);
        _lines.Add(who);
        var date = new Label("Date:", useUnicode, hue, headFont) { X = 30, Y = 58 };
        Add(date);
        _lines.Add(date);
        var when = new Label(time ?? "", useUnicode, hue, valueFont) { X = 32 + date.Width, Y = 64 + offset };
        Add(when);
        _lines.Add(when);
        var title = new Label("Title:", useUnicode, hue, headFont) { X = 30, Y = 77 };
        Add(title);
        _lines.Add(title);
        _subject.Hue = variant == 0 ? (ushort)0x0008 : hue;
        _subject.X = 30 + title.Width;
        _subject.Y = 83 + offset;
        _subject.SetText(_subjectText);
        _subject.IsEditable = variant == 0;
        if (_textBox != null && !_textBox.IsDisposed) {
            _textBox.IsEditable = variant == 0;
            _textBox.SetText((body ?? "").Replace("\r", ""));
        }
        var post = variant == 0;
        var reply = variant == 1;
        var remove = variant == 2;
        Show(_head, post);
        Show(_post, post);
        Show(_reply, reply);
        Show(_remove, remove);
        Place();
    }

    static void Show(Control c, bool on) {
        if (c == null || c.IsDisposed) return;
        c.IsVisible = on;
    }

    void Keep(Control c) {
        if (c != null && !c.IsDisposed) Add(c);
    }

    void TextBoxChanged(object sender, EventArgs e) {
        if (_textBox == null || _textBox.IsDisposed) return;
        var text = _textBox.Text ?? "";
        var lines = 1;
        for (var i = 0; i < text.Length; i++) if (text[i] == '\n') lines++;
        var h = lines * 16 + 5;
        _textBox.Height = h < 20 ? 20 : h;
        _databox.WantUpdateSize = true;
        _databox.ReArrangeChildren();
    }

    void Place() {
        // ClassicUO OnPageChanged. ExpandableScroll.Update does not call the parent, so this runs from Update.
        if (_articleContainer == null || _articleContainer.IsDisposed) return;
        Height = _articleContainer.SpecialHeight;
        if (_area != null && !_area.IsDisposed) _area.Height = _articleContainer.SpecialHeight - 184;
        if (_databox != null && !_databox.IsDisposed) _databox.Height = _articleContainer.SpecialHeight - 184;
    }

    enum ItemButton { Post, Remove, Reply }
}
