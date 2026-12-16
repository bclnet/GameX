// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using OpenX.Client;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO GameController mouse, text, and audio path. Not a second Game. MgClientHost stays the host.
/// LoginScene.Update calls this before UIManager.Update. No plugin calls.
/// </summary>
public static class GameController {
    static int _x, _y, _scroll;
    static bool _seen, _scrollReady, _ignoreNextText;
    static AudioManager Audio;

    /// <summary>SDL shift bits. LoginScene uses this same mask for the run bit.</summary>
    public static bool Shift { get; private set; }

    /// <summary>SDL ctrl bits. LoginScene uses this same mask.</summary>
    public static bool Ctrl { get; private set; }

    /// <summary>SDL alt bits. LoginScene uses this for follow.</summary>
    public static bool Alt { get; private set; }

    public static void Update(SceneBase scene) {
        if (scene != null && Audio == null) {
            Audio = new AudioManager();
            Audio.Initialize();
        }
        if (scene == null || !scene.IsLoaded || scene.IsDestroyed) return;
        // ClassicUO ticks Audio every frame. A missing mouse sample does not skip it.
        Audio.Update();
        while (UOLoginNet.TakeSound(out ushort index, out ushort sx, out ushort sy, out bool positioned)) {
            if (positioned) {
                var world = (scene as LoginScene)?.World;
                if (world != null) Audio.PlaySoundWithDistance(world, index, sx, sy);
                else Audio.PlaySound(index);
            }
            else Audio.PlaySound(index);
        }
        while (UOLoginNet.TakeMusic(out byte music, out bool stop)) {
            if (stop) Audio.StopMusic();
            else Audio.PlayMusic(music);
        }
        if (UOLoginNet.TakeDeathMusic()) Audio.PlayMusic(Audio.DeathMusicIndex, true);
        Mouse.Update();
        if (!Mouse.HasSample) return;

        int x = Mouse.Position.X, y = Mouse.Position.Y;
        scene.OnMouseMove(x, y);
        // Motion. IsDragging is still the buttons from the previous poll.
        if (_seen && (x != _x || y != _y) && Mouse.IsDragging)
            if (!scene.OnMouseDragging()) UIManager.OnMouseDragging();
        _x = x;
        _y = y;
        _seen = true;

        var s = Mouse.Current;
        Button(scene, MouseButtonType.Left, s.Left);
        Button(scene, MouseButtonType.Middle, s.Middle);
        Button(scene, MouseButtonType.Right, s.Right);
        Button(scene, MouseButtonType.XButton1, s.X1);
        Button(scene, MouseButtonType.XButton2, s.X2);
        Wheel(scene, s.Wheel);
    }

    /// <summary>ClassicUO GameScene.Unload stops the song and the sounds.</summary>
    public static void StopAudio() {
        Audio?.StopMusic();
        Audio?.StopSounds();
    }

    /// <summary>WorldGump plays a sound by index. Zero and a missing player return.</summary>
    public static void PlaySound(int index) {
        if (index == 0 || Audio == null) return;
        Audio.PlaySound(index);
    }

    /// <summary>
    /// ClassicUO KEY_DOWN with no plugin. A handled key suppresses the text event that follows it.
    /// </summary>
    public static void KeyDown(SceneBase scene, int key, int mod) {
        Shift = (mod & 3) != 0;
        Ctrl = (mod & 0x00C0) != 0;
        Alt = (mod & 0x0300) != 0;
        if (scene == null || !scene.IsLoaded || scene.IsDestroyed) { _ignoreNextText = false; return; }
        // ClassicUO GameSceneInputHandler. Arms the macro. Macros.Update runs the body.
        Macro macro = null;
        var macros = (scene as LoginScene)?.World?.Macros;
        if (macros != null) {
            macro = macros.FindMacro(key, Alt, Ctrl, Shift);
            if (macro != null) macros.SetMacroToExecute(macro.Items as MacroObject);
        }
        _ignoreNextText = macro != null || scene.OnKeyDown(key, mod);
    }

    public static void KeyUp(SceneBase scene, int key, int mod) {
        Shift = (mod & 3) != 0;
        Ctrl = (mod & 0x00C0) != 0;
        Alt = (mod & 0x0300) != 0;
        if (scene == null || !scene.IsLoaded || scene.IsDestroyed) return;
        ClearPeek(scene, key, null);
        scene.OnKeyUp(key, mod);
    }

    /// <summary>ClassicUO TEXT_INPUT. The focused box reads it through the scene.</summary>
    public static void TextInput(SceneBase scene, char c) {
        if (_ignoreNextText) { _ignoreNextText = false; return; }
        if (c == '\0' || scene == null || !scene.IsLoaded || scene.IsDestroyed) return;
        scene.OnTextInput(c.ToString());
    }

    static void Button(SceneBase scene, MouseButtonType button, bool pressed) {
        int index = (int)button;
        if ((uint)index >= 6 || pressed == _held[index]) return;
        _held[index] = pressed;
        if (pressed) ButtonDown(scene, button);
        else ButtonUp(scene, button);
    }

    static readonly bool[] _held = new bool[6];

    static void ButtonDown(SceneBase scene, MouseButtonType button) {
        uint lastClickTime = LastClick(button);
        Mouse.ButtonPress(button);
        Mouse.Update();
        int x = Mouse.Position.X, y = Mouse.Position.Y;
        uint ticks = GlobalTime.Ticks;
        if (lastClickTime + Mouse.MOUSE_DELAY_DOUBLE_CLICK >= ticks) {
            lastClickTime = 0;
            bool res = scene.OnMouseDoubleClick((int)button, x, y) || UIManager.OnMouseDoubleClick((int)button, x, y);
            if (!res) {
                if (!ButtonMacro(scene, button) && !scene.OnMouseDown((int)button, x, y))
                    UIManager.OnMouseDown((int)button, x, y);
            }
            else lastClickTime = 0xFFFF_FFFF;
        }
        else {
            if (!ButtonMacro(scene, button) && !scene.OnMouseDown((int)button, x, y))
                UIManager.OnMouseDown((int)button, x, y);
            lastClickTime = Mouse.CancelDoubleClick ? 0 : ticks;
        }
        SetLastClick(button, lastClickTime);
    }

    static void ButtonUp(SceneBase scene, MouseButtonType button) {
        ClearPeek(scene, 0, button);
        int x = Mouse.Position.X, y = Mouse.Position.Y;
        if (LastClick(button) != 0xFFFF_FFFF) {
            if (!scene.OnMouseUp((int)button, x, y) || UIManager.LastControlMouseDown((int)button) != null)
                UIManager.OnMouseUp((int)button, x, y);
        }
        Mouse.ButtonRelease(button);
        Mouse.Update();
    }

    static void Wheel(SceneBase scene, int wheel) {
        if (!_scrollReady) { _scroll = wheel; _scrollReady = true; return; }
        while (wheel >= _scroll + 120) { _scroll += 120; OneWheel(scene, true); }
        while (wheel <= _scroll - 120) { _scroll -= 120; OneWheel(scene, false); }
    }

    /// <summary>
    /// ClassicUO OnExtraMouseDown. Middle, X1, and X2 already come through ButtonDown.
    /// A macro for that button is this press. KeyDown keeps keyboard macros.
    /// </summary>
    /// <summary>ClassicUO clears the peek and PeekBackwards when the LookAtMouse key or button goes up.</summary>
    static void ClearPeek(SceneBase scene, int key, MouseButtonType? button) {
        if (!WorldGump.PeekingToMouse) return;
        var macros = (scene as LoginScene)?.World?.Macros;
        if (macros == null) return;
        var macro = button.HasValue ? macros.FindMacro(button.Value, Alt, Ctrl, Shift) : macros.FindMacro(key, Alt, Ctrl, Shift);
        if (macro?.Items is MacroObject mac && mac.Code == MacroType.LookAtMouse)
            WorldGump.PeekingToMouse = WorldGump.PeekBackwards = false;
    }

    static bool ButtonMacro(SceneBase scene, MouseButtonType button) {
        if (button != MouseButtonType.Middle && button != MouseButtonType.XButton1 && button != MouseButtonType.XButton2) return false;
        var macros = (scene as LoginScene)?.World?.Macros;
        if (macros == null) return false;
        var macro = macros.FindMacro(button, Alt, Ctrl, Shift);
        if (macro != null && macro.Items is MacroObject mac) {
            macros.SetMacroToExecute(mac);
            return true;
        }
        return false;
    }

    static void OneWheel(SceneBase scene, bool up) {
        Mouse.Update();
        // ClassicUO OnMouseWheel. A wheel macro is this notch.
        var macros = (scene as LoginScene)?.World?.Macros;
        if (macros != null) {
            var macro = macros.FindMacro(up, Alt, Ctrl, Shift);
            if (macro != null && macro.Items is MacroObject mac) {
                macros.SetMacroToExecute(mac);
                return;
            }
        }
        if (!scene.OnMouseWheel(up)) UIManager.OnMouseWheel(up);
    }

    static uint LastClick(MouseButtonType button) => button switch {
        MouseButtonType.Left => Mouse.LastLeftButtonClickTime,
        MouseButtonType.Middle => Mouse.LastMidButtonClickTime,
        MouseButtonType.Right => Mouse.LastRightButtonClickTime,
        _ => 0,
    };

    static void SetLastClick(MouseButtonType button, uint ticks) {
        switch (button) {
            case MouseButtonType.Left: Mouse.LastLeftButtonClickTime = ticks; break;
            case MouseButtonType.Middle: Mouse.LastMidButtonClickTime = ticks; break;
            case MouseButtonType.Right: Mouse.LastRightButtonClickTime = ticks; break;
        }
    }
}
