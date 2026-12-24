// SPDX-License-Identifier: BSD-2-Clause

using System;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO popup on the login path. OK returns to Main. No socket.
/// </summary>
public class PopupMessageGump : Gump {
    readonly LoginScene _scene;
    readonly bool _stay;

    public PopupMessageGump(World world, LoginScene scene, bool stay = false) : base(world, 0, 0) {
        _scene = scene;
        _stay = stay;
        CanCloseWithRightClick = false;
        CanCloseWithEsc = false;
        AcceptKeyboardInput = false;
        Add(new ResizePic(0x0A28) { X = 142, Y = 134, Width = 366, Height = 212 });
        // ClassicUO LoadingGump switches the label to unicode font 1 hue 0xFFFF for CHT, KOR, and JPN.
        var lang = UOSettings.Get("Language", "ENU");
        var asian = string.Compare(lang, "CHT", StringComparison.OrdinalIgnoreCase) == 0
            || string.Compare(lang, "KOR", StringComparison.OrdinalIgnoreCase) == 0
            || string.Compare(lang, "JPN", StringComparison.OrdinalIgnoreCase) == 0;
        Add(new Label(scene.PopupMessage ?? "", asian, (ushort)(asian ? 0xFFFF : 0x0386), (byte)(asian ? 1 : 2)) { X = 162, Y = 178 });
        // ClassicUO PopUpMessage is LoadingGump with LoginButtons.OK at 306, 304.
        Add(new Button((int)Buttons.Ok, 0x0481, 0x0483, 0x0482) {
            X = 306, Y = 304, ButtonAction = ButtonAction.Activate,
        });
    }

    public override void OnButtonClick(int buttonID) {
        if (buttonID != (int)Buttons.Ok) return;
        // ClassicUO UpdateCharacterList OK only disposes the modal loading gump.
        if (_stay) Dispose();
        else _scene.StepBack();
    }

    enum Buttons { Ok }
}
