// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO TipNoticeGump. Flag 1 is the stop and opens nothing.
/// Scroll 0x0820. A tip (flag 0) titles 0x9CA and uses prev 0x9CC and next 0x9CD. A notice titles 0x9D2.
/// Flag 0 sits at 200, 100. Any other flag sits at 20, 20. Height is 300.
/// Prev sends Send_TipRequest with flag 0 and next with flag 1, then disposes.
/// Update sets Height from ExpandableScroll.SpecialHeight and the scroll area to that scroll's Height minus 96.
/// </summary>
public sealed class TipNoticeGump : Gump {
    const ushort Scroll = 0x0820;
    const int Special = 300;

    readonly ExpandableScroll _background;
    readonly ScrollArea _scrollArea;
    readonly StbTextBox _textBox;
    readonly GumpPic _title;
    readonly Button _prev, _next;
    byte _flag;

    public TipNoticeGump(World world, UOTipState tip) : base(world, tip.Tip, tip.Tip) {
        Height = Special;
        CanMove = true;
        CanCloseWithRightClick = true;
        X = tip.Flag == 0 ? 200 : 20;
        Y = tip.Flag == 0 ? 100 : 20;
        _scrollArea = new ScrollArea(0, 32, 272, Height - 96, false);
        _textBox = new StbTextBox(6, -1, 220, false) {
            Height = 20,
            X = 35,
            Y = 0,
            Width = 220,
            IsEditable = false
        };
        _background = new ExpandableScroll(0, 0, Height, Scroll);
        Add(_background);
        _scrollArea.Add(_textBox);
        Add(_scrollArea);
        _title = new GumpPic(0, 0, 0x09CA, 0);
        _prev = new Button(1, 0x09CC, 0x09CC) { X = 35, ButtonAction = ButtonAction.Activate, ContainsByBounds = true };
        _next = new Button(2, 0x09CD, 0x09CD) { X = 240, ButtonAction = ButtonAction.Activate, ContainsByBounds = true };
        Add(_title);
        Add(_prev);
        Add(_next);
        Show(tip);
    }

    public static void Open(World world, UOTipState tip) {
        if (tip.Flag == 1) return;
        var open = UIManager.GetGump<TipNoticeGump>(tip.Tip);
        if (open == null) UIManager.Add(new TipNoticeGump(world, tip));
        else open.Show(tip);
    }

    public override void Update() {
        base.Update();
        // ClassicUO TipNoticeGump.Update. ExpandableScroll.Update does not call the parent, so Height follows SpecialHeight here.
        if (_background != null && !_background.IsDisposed) {
            Height = _background.SpecialHeight;
            if (_scrollArea != null && !_scrollArea.IsDisposed)
                _scrollArea.Height = _background.Height - 96;
        }
    }

    public override void OnButtonClick(int buttonID) {
        switch (buttonID) {
            case 1:
                UOLoginNet.Send(OutgoingPackets.Send_TipRequest((ushort)LocalSerial, 0));
                Dispose();
                break;
            case 2:
                UOLoginNet.Send(OutgoingPackets.Send_TipRequest((ushort)LocalSerial, 1));
                Dispose();
                break;
        }
    }

    void Show(UOTipState tip) {
        _flag = tip.Flag;
        WantUpdateSize = true;
        if (_title != null && !_title.IsDisposed) _title.Graphic = _flag == 0 ? (ushort)0x09CA : (ushort)0x09D2;
        var on = _flag == 0;
        if (_prev != null && !_prev.IsDisposed) _prev.IsVisible = on;
        if (_next != null && !_next.IsDisposed) _next.IsVisible = on;
        if (_textBox != null && !_textBox.IsDisposed) _textBox.SetText(tip.Text ?? "");
    }
}
