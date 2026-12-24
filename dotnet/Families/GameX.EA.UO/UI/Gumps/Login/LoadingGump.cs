// SPDX-License-Identifier: BSD-2-Clause

using System;
using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO LoadingGump for the connecting steps. The label is the ClassicUO sentence.
/// Connecting and VerifyingAccount show Cancel, which calls LoginScene.StepBack.
/// The frame is resize pic 0x0A28. No music, no socket.
/// </summary>
public class LoadingGump : Gump {
    readonly LoginScene _scene;
    readonly Action<int> _buttonClick;

    /// <summary>ClassicUO LoadingGump text, buttons, and callback. Character delete uses OK and Cancel.</summary>
    public LoadingGump(World world, string labelText, bool ok, bool cancel, Action<int> buttonClick) : base(world, 0, 0) {
        _buttonClick = buttonClick;
        CanCloseWithRightClick = false;
        CanCloseWithEsc = false;
        AcceptKeyboardInput = false;
        Add(new ResizePic(0x0A28) { X = 142, Y = 134, Width = 366, Height = 212 });
        var lang = UOSettings.Get("Language", "ENU");
        var asian = string.Compare(lang, "CHT", StringComparison.OrdinalIgnoreCase) == 0
            || string.Compare(lang, "KOR", StringComparison.OrdinalIgnoreCase) == 0
            || string.Compare(lang, "JPN", StringComparison.OrdinalIgnoreCase) == 0;
        // ClassicUO centers this label in width 326. Label has no max width, so the sentence stays at the same origin as the connecting gump.
        Add(new Label(labelText ?? "", asian, (ushort)(asian ? 0xFFFF : 0x0386), (byte)(asian ? 1 : 2)) { X = 162, Y = 178 });
        if (ok && cancel) {
            Add(new Button(2, 0x0481, 0x0483, 0x0482) { X = 264, Y = 304, ButtonAction = ButtonAction.Activate });
            Add(new Button(4, 0x047E, 0x0480, 0x047F) { X = 348, Y = 304, ButtonAction = ButtonAction.Activate });
        }
        else if (ok)
            Add(new Button(2, 0x0481, 0x0483, 0x0482) { X = 306, Y = 304, ButtonAction = ButtonAction.Activate });
        else if (cancel)
            Add(new Button(4, 0x047E, 0x0480, 0x047F) { X = 306, Y = 304, ButtonAction = ButtonAction.Activate });
    }

    public LoadingGump(World world, LoginScene scene) : base(world, 0, 0) {
        _scene = scene;
        CanCloseWithRightClick = false;
        CanCloseWithEsc = false;
        AcceptKeyboardInput = false;
        Add(new ResizePic(0x0A28) { X = 142, Y = 134, Width = 366, Height = 212 });
        // ClassicUO LoadingGump switches the label to unicode font 1 hue 0xFFFF for CHT, KOR, and JPN.
        var lang = UOSettings.Get("Language", "ENU");
        var asian = string.Compare(lang, "CHT", StringComparison.OrdinalIgnoreCase) == 0
            || string.Compare(lang, "KOR", StringComparison.OrdinalIgnoreCase) == 0
            || string.Compare(lang, "JPN", StringComparison.OrdinalIgnoreCase) == 0;
        Add(new Label(StepText(scene.CurrentLoginStep), asian, (ushort)(asian ? 0xFFFF : 0x0386), (byte)(asian ? 1 : 2)) { X = 162, Y = 178 });
        // ClassicUO Connecting and VerifyingAccount pass LoginButtons.Cancel.
        if (scene.CurrentLoginStep == LoginSteps.Connecting || scene.CurrentLoginStep == LoginSteps.VerifyingAccount) {
            Add(new Button(1, 0x047E, 0x0480, 0x047F) {
                X = 306, Y = 304, ButtonAction = ButtonAction.Activate,
            });
        }
    }

    public override void OnButtonClick(int buttonID) {
        if (_buttonClick != null) {
            _buttonClick(buttonID);
            return;
        }
        if (buttonID == 1) _scene.StepBack();
    }

    /// <summary>ClassicUO GetLoadingScreen sentences. A missing cliloc keeps the English fallback.</summary>
    static string StepText(LoginSteps step) {
        switch (step) {
            case LoginSteps.Connecting: return Cliloc(3000002, "Connecting...");
            case LoginSteps.VerifyingAccount: return Cliloc(3000003, "Verifying Account...");
            case LoginSteps.LoginInToServer: return Cliloc(3000053, "Logging into Shard");
            case LoginSteps.EnteringBritania: return Cliloc(3000001, "Entering Britannia...");
            case LoginSteps.CharacterCreationDone: return "Creating character...";
            default: return step.ToString();
        }
    }

    static string Cliloc(int id, string fallback) {
        var text = UOGamePackets.ClilocText(id);
        if (string.IsNullOrEmpty(text) || text.StartsWith("MegaCliloc: missing", StringComparison.Ordinal)) return fallback;
        return text;
    }
}