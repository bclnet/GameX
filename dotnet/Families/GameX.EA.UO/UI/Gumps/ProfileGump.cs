// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO ProfileGump. Header, the 0x005C rule, body, the 0x005F rule, then the footer.
/// Scroll 0x0820 starts at y 22. Height is 300 plus that 22. The minimize pic is 0x82D at 143, 0, or 0x9D4 at 0, 0.
/// The hit is 23 by 24 on that pic. A left mouse up minimizes. A double-click restores.
/// The player serial is editable. Dispose sends Send_ProfileUpdate when that text changed.
/// ScrollArea sits at 22, 32 plus 22. Header, rules, text, and the footer DataBox are children of that area.
/// Update sets the scroll area height to Height minus 96 plus 22, and the databox Y to the text box bottom plus 3.
/// Height is not copied from ExpandableScroll.SpecialHeight.
/// </summary>
public sealed class ProfileGump : Gump {
    const ushort Scroll = 0x0820;
    const int DiffY = 22;
    const int Special = 300;

    readonly MinPic _pic;
    readonly ExpandableScroll _background;
    readonly ScrollArea _scrollArea;
    readonly DataBox _databox;
    readonly GumpPic _ruleLeft, _ruleRight, _footLeft, _footRight;
    readonly GumpPicTiled _ruleMid, _footMid;
    readonly Label _header, _footer;
    readonly HitBox _hit;
    readonly StbTextBox _textBox;
    string _originalText;
    bool _minimized;

    public ProfileGump(World world, UOProfileState state) : base(world, state.Serial, state.Serial) {
        Height = Special + DiffY;
        CanMove = true;
        CanCloseWithRightClick = true;
        AcceptKeyboardInput = true;
        _pic = new MinPic(this);
        Add(_pic);
        // ClassicUO ProfileGump adds ExpandableScroll at 0, DiffY, Height - DiffY, 0x0820.
        _background = new ExpandableScroll(0, DiffY, Height - DiffY, Scroll);
        Add(_background);
        // ClassicUO ProfileGump ScrollArea at 22, 32 + DiffY, 272 - 22, Height - (96 + DiffY), normalScrollbar false.
        _scrollArea = new ScrollArea(22, 32 + DiffY, 272 - 22, Height - (96 + DiffY), false);
        _header = new Label("", true, 0, 1) { X = 53, Y = 6 };
        _scrollArea.Add(_header);
        var offsetY = _header.Height - 15;
        _ruleLeft = new GumpPic(4, offsetY, 0x005C, 0);
        _ruleMid = new GumpPicTiled(56, offsetY, 138, 0, 0x005D);
        _ruleRight = new GumpPic(194, offsetY, 0x005E, 0);
        Keep(_scrollArea, _ruleLeft);
        Keep(_scrollArea, _ruleMid);
        Keep(_scrollArea, _ruleRight);
        offsetY += 44;
        _textBox = new StbTextBox(1, -1, 220) {
            Width = 220,
            X = 4,
            Y = offsetY,
            IsEditable = state.Serial == UOLoginNet.PlayerSerial,
            Multiline = true
        };
        _originalText = state.Body ?? "";
        _textBox.TextChanged += TextBoxChanged;
        _textBox.SetText(_originalText);
        _scrollArea.Add(_textBox);
        _databox = new DataBox(4, _textBox.Height + 3, 1, 1) { WantUpdateSize = true };
        _footLeft = new GumpPic(4, 0, 0x005F, 0);
        _footMid = new GumpPicTiled(13, 0 + 9, 197, 0, 0x0060);
        _footRight = new GumpPic(210, 0, 0x0061, 0);
        Keep(_databox, _footLeft);
        Keep(_databox, _footMid);
        Keep(_databox, _footRight);
        _footer = new Label("", true, 0, 1) { X = 2, Y = 26 };
        _databox.Add(_footer);
        Add(_scrollArea);
        _scrollArea.Add(_databox);
        _hit = new MinHit(this);
        Add(_hit);
        Show(state);
    }

    public static void Open(World world, UOProfileState state) {
        // ClassicUO CharacterProfile disposes an open ProfileGump, then adds a new one. Dispose sends Send_ProfileUpdate when the text changed.
        UIManager.GetGump<ProfileGump>(state.Serial)?.Dispose();
        UIManager.Add(new ProfileGump(world, state));
    }

    public bool Minimized {
        get => _minimized;
        set {
            if (_minimized == value) return;
            _minimized = value;
            if (!_pic.IsDisposed) {
                _pic.Graphic = value ? (ushort)0x9D4 : (ushort)0x82D;
                _pic.X = value ? 0 : 143;
            }
            foreach (var c in Children) c.IsVisible = !value;
            if (!_pic.IsDisposed) _pic.IsVisible = true;
            WantUpdateSize = true;
        }
    }

    public override void Update() {
        Layout();
        base.Update();
    }

    public override void OnButtonClick(int buttonID) {
        if (buttonID == 0x7FBEEF) return;
    }

    public override void Dispose() {
        if (_textBox != null && !_textBox.IsDisposed && _originalText != _textBox.Text && UOLoginNet.PlayerSerial != 0)
            UOLoginNet.Send(OutgoingPackets.Send_ProfileUpdate(LocalSerial, _textBox.Text));
        base.Dispose();
    }

    void TextBoxChanged(object sender, EventArgs e) {
        if (_textBox == null || _textBox.IsDisposed) return;
        var text = _textBox.Text ?? "";
        var lines = 1;
        for (var i = 0; i < text.Length; i++) if (text[i] == '\n') lines++;
        var h = lines * 16 + 5;
        _textBox.Height = h < 20 ? 20 : h;
        WantUpdateSize = true;
    }

    void Show(UOProfileState state) {
        _header.Text = state.Header ?? "";
        _footer.Text = state.Footer ?? "";
        WantUpdateSize = true;
        if (_textBox != null && !_textBox.IsDisposed) {
            _textBox.IsEditable = state.Serial == UOLoginNet.PlayerSerial;
            _originalText = state.Body ?? "";
            _textBox.SetText(_originalText);
        }
        Layout();
        if (!_minimized) return;
        foreach (var c in Children)
            if (c != _pic) c.IsVisible = false;
        if (!_pic.IsDisposed) _pic.IsVisible = true;
    }

    void Keep(Control parent, Control c) {
        if (c != null && !c.IsDisposed) parent.Add(c);
    }

    void Layout() {
        // ClassicUO ProfileGump.Update. Height stays Special + DiffY. It is not copied from ExpandableScroll.SpecialHeight.
        if (_scrollArea != null && !_scrollArea.IsDisposed)
            _scrollArea.Height = Height - (96 + DiffY);
        if (_databox != null && !_databox.IsDisposed && _textBox != null && !_textBox.IsDisposed) {
            _databox.Y = _textBox.Y + _textBox.Height + 3;
            _databox.WantUpdateSize = true;
        }
        WantUpdateSize = true;
    }

    sealed class MinPic : GumpPic {
        readonly ProfileGump _owner;

        public MinPic(ProfileGump owner) : base(143, 0, 0x82D, 0) => _owner = owner;

        public override bool OnMouseDoubleClick(int x, int y, int button) {
            // ClassicUO profile restore does not set Result. The GumpPic default still bubbles.
            if (button == (int)MouseButtonType.Left && _owner.Minimized) _owner.Minimized = false;
            return base.OnMouseDoubleClick(x, y, button);
        }
    }

    sealed class MinHit : HitBox {
        readonly ProfileGump _owner;

        public MinHit(ProfileGump owner) : base(143, 0, 23, 24) => _owner = owner;

        public override void OnMouseUp(int x, int y, int button) {
            // ClassicUO ProfileGump._hitBox_MouseUp. Left up minimizes when the gump is open.
            if (button == (int)MouseButtonType.Left && !_owner.Minimized) _owner.Minimized = true;
            base.OnMouseUp(x, y, button);
        }
    }
}
