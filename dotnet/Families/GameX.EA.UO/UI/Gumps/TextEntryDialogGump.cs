// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO TextEntryDialogGump. Background 0x0474, field 0x0477, OK 0x047B, cancel 0x0478.
/// OK sends 0xAC with the flag set. Cancel sends it clear. Both then dispose.
/// The reply is UOLoginNet.ReplyText. No new packet.
/// Variant 2 sets NumbersOnly on the StbTextBox.
/// IsModal is set. UIManager skips the other gumps while this one is open.
/// </summary>
public class TextEntryDialogGump : Gump {
    readonly StbTextBox _box;

    public TextEntryDialogGump(World world, uint serial, int x, int y, byte variant, int maxlen, string text, string description, byte buttonid, byte parentid)
        : base(world, serial, 0) {
        CanMove = false;
        IsFromServer = true;
        IsModal = true;
        X = x;
        Y = y;
        var background = new GumpPic(0, 0, 0x0474, 0);
        Add(background);
        Add(new Label(text, false, 0x0386, 2) { X = 60, Y = 50 });
        Add(new Label(description, false, 0x0386, 2) { X = 60, Y = 108 });
        Add(new GumpPic(60, 130, 0x0477, 0));
        _box = new StbTextBox(1, maxCharCount: maxlen, isUnicode: false, hue: 0x0386) {
            X = 71,
            Y = 137,
            Width = 250,
            NumbersOnly = variant == 2,
        };
        Add(_box);
        Add(new Button((int)ButtonType.Ok, 0x047B, 0x047C, 0x047D) {
            X = 117,
            Y = 190,
            ButtonAction = ButtonAction.Activate,
        });
        Add(new Button((int)ButtonType.Cancel, 0x0478, 0x0478, 0x047A) {
            X = 204,
            Y = 190,
            ButtonAction = ButtonAction.Activate,
        });
        ButtonID = buttonid;
        ParentID = parentid;
        UIManager.KeyboardFocusControl = _box;
        _box.SetKeyboardFocus();
    }

    public byte ParentID { get; }
    public byte ButtonID { get; }

    public override void OnButtonClick(int buttonID) {
        switch ((ButtonType)buttonID) {
            case ButtonType.Ok:
                Reply(true);
                break;
            case ButtonType.Cancel:
                Reply(false);
                break;
        }
    }

    void Reply(bool ok) {
        if (IsDisposed) return;
        UOLoginNet.ReplyText(LocalSerial, ParentID, ButtonID, _box != null ? _box.Text : "", ok);
        Dispose();
    }

    enum ButtonType { Ok, Cancel }
}
