// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using OpenX.Client;
using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO GameController mouse, text, and audio path. Not a second Game. MgClientHost stays the host.
/// LoginScene.Update calls this before UIManager.Update. No plugin calls.
/// </summary>
public static class GameController {
    static GameController() => RuntimeHelpers.RunClassConstructor(typeof(UOLogin).TypeHandle);

    static int _x, _y, _scroll;
    static bool _seen, _scrollReady, _ignoreNextText;
    static AudioManager Audio;
    static readonly HotkeysManager Hotkeys = new HotkeysManager();
    static readonly Random WarRng = new Random();

    /// <summary>ClassicUO PlayerMobile.DeathScreenTimer. GlobalTime.Ticks plus 1500 while the death text is up. 0 when idle.</summary>
    public static uint DeathScreenTimer;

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
        if (UOLoginNet.TakeDeathMusic()) {
            Audio.PlayMusic(Audio.DeathMusicIndex, true);
            // ClassicUO 0x2C then RequestWarMode(false). UOLoginNet already sent war off.
            RequestWarMode(false);
        }
        // ClassicUO PacketHandlers.DeathScreen sets DeathScreenTimer only when EnableDeathScreen is on.
        if (UOLoginNet.TakeDeathScreen() && UOSettings.GetBool("EnableDeathScreen", true))
            DeathScreenTimer = GlobalTime.Ticks + 1500;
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

    /// <summary>ClassicUO AudioManager subscribes to Game.Activated. The Mg host calls this.</summary>
    public static void OnWindowActivated() {
        if (Audio == null) {
            Audio = new AudioManager();
            Audio.Initialize();
        }
        Audio.OnWindowActivated();
    }

    /// <summary>ClassicUO AudioManager subscribes to Game.Deactivated. The Mg host calls this.</summary>
    public static void OnWindowDeactivated() {
        if (Audio == null) {
            Audio = new AudioManager();
            Audio.Initialize();
        }
        Audio.OnWindowDeactivated();
    }

    /// <summary>ClassicUO GameScene constructor and Options Apply. GameX.EA.UO cannot reference MonoGame.</summary>
    public static void ApplyHostVideo() {
        try {
            var t = FindGumpArt();
            t?.GetMethod("SetRefreshRate")?.Invoke(null, new object[] { UOSettings.GetInt("Fps", 60) });
            t?.GetMethod("SetWindowBorderless")?.Invoke(null, new object[] { UOSettings.GetBool("WindowBorderless", false) });
            t?.GetMethod("SetReduceFPSWhenInactive")?.Invoke(null, new object[] { UOSettings.GetBool("ReduceFPSWhenInactive", true) });
            t?.GetMethod("SetMouseVisible")?.Invoke(null, new object[] { UOSettings.GetBool("RunMouseInSeparateThread", false) });
        }
        catch { }
    }

    /// <summary>ClassicUO GameController.SetWindowTitle. GameX.EA.UO cannot reference MonoGame. An empty name leaves the host title.</summary>
    public static void SetWindowTitle(string title) {
        if (string.IsNullOrEmpty(title)) return;
        try {
            FindGumpArt()?.GetMethod("SetWindowTitle")?.Invoke(null, new object[] { title });
        }
        catch { }
    }

    /// <summary>ClassicUO GameScene.Unload clears borderless.</summary>
    public static void ClearHostBorderless() {
        try {
            FindGumpArt()?.GetMethod("SetWindowBorderless")?.Invoke(null, new object[] { false });
        }
        catch { }
    }

    /// <summary>ClassicUO LoginScene.Load and GameScene.Load set Window.AllowUserResizing. GameX.EA.UO cannot reference MonoGame.</summary>
    public static void SetAllowUserResizing(bool allow) {
        try {
            FindGumpArt()?.GetMethod("SetAllowUserResizing")?.Invoke(null, new object[] { allow });
        }
        catch { }
    }

    /// <summary>ClassicUO LoginScene.Load restores a maximized host window.</summary>
    public static void RestoreHostWindowIfMaximized() {
        try {
            var t = FindGumpArt();
            if (t?.GetMethod("IsWindowMaximized")?.Invoke(null, null) is true)
                t.GetMethod("RestoreWindow")?.Invoke(null, null);
        }
        catch { }
    }

    /// <summary>ClassicUO GameScene.Unload stores IsWindowMaximized from the live host window.</summary>
    public static void SaveHostMaximized() {
        try {
            var t = FindGumpArt();
            if (t?.GetMethod("IsWindowMaximized")?.Invoke(null, null) is bool maximized)
                UOSettings.Set("is_win_maximized", maximized);
        }
        catch { }
    }

    /// <summary>ClassicUO GameScene.Load maximizes when the saved flag is set and the window is not borderless. The default matches ClassicUO.</summary>
    public static void MaximizeHostWindowIfSaved() {
        if (UOSettings.GetBool("WindowBorderless", false)) return;
        if (!UOSettings.GetBool("is_win_maximized", true)) return;
        try {
            FindGumpArt()?.GetMethod("MaximizeWindow")?.Invoke(null, null);
        }
        catch { }
    }

    /// <summary>ClassicUO LoginScene.Unload and GameScene.Unload call Audio.StopMusic.</summary>
    public static void StopHostMusic() {
        try {
            FindUoMusic()?.GetMethod("Stop")?.Invoke(null, null);
        }
        catch { }
    }

    /// <summary>ClassicUO LoginScene.Load plays the login song again after logout.</summary>
    public static void AllowLoginMusic() {
        try {
            FindUoMusic()?.GetMethod("AllowLogin")?.Invoke(null, null);
        }
        catch { }
    }

    // Origin.UO cannot reference GameX.EA.Mg or GameX.EA.Gd. Same lookup LoginGump uses for UoMusic.
    static Type FindGumpArt() => FindPainterType("UoGumpArt");

    static Type FindUoMusic() => FindPainterType("UoMusic");

    static Type FindPainterType(string typeName) {
        var sink = GumpArt.Sink;
        if (sink != null) {
            var ns = sink.GetType().Namespace;
            if (!string.IsNullOrEmpty(ns)) {
                var paired = sink.GetType().Assembly.GetType(ns + "." + typeName);
                if (paired != null) return paired;
            }
        }
        foreach (var (asmName, ns) in new[] { ("GameX.EA.Mg", "GameX.EA.Mg.UO"), ("GameX.EA.Gd", "GameX.EA.Gd.UO") }) {
            Assembly asm = null;
            foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
                if (loaded.GetName().Name == asmName) { asm = loaded; break; }
            if (asm == null) {
                var file = Path.Combine(AppContext.BaseDirectory, asmName + ".dll");
                if (!File.Exists(file)) continue;
                asm = Assembly.LoadFrom(file);
            }
            var t = asm.GetType(ns + "." + typeName);
            if (t != null) return t;
        }
        return null;
    }

    /// <summary>WorldGump plays a sound by index. Zero and a missing player return.</summary>
    public static void PlaySound(int index) {
        if (index == 0 || Audio == null) return;
        Audio.PlaySound(index);
    }

    /// <summary>ClassicUO Weather.PlaySound. Distance is from the player tile. A missing world plays at full volume.</summary>
    public static void PlaySoundWithDistance(World world, int index, int x, int y) {
        if (index == 0 || Audio == null) return;
        if (world != null) Audio.PlaySoundWithDistance(world, index, x, y);
        else Audio.PlaySound(index);
    }

    /// <summary>A missing player returns. EnableMusic is read inside PlayMusic.</summary>
    public static void PlayMusic(int music, bool iswarmode = false, bool is_login = false) {
        if (Audio == null) return;
        Audio.PlayMusic(music, iswarmode, is_login);
    }

    /// <summary>ClassicUO OpenStatusBar and peace war mode stop the combat song.</summary>
    public static void StopWarMusic() {
        if (Audio == null) return;
        Audio.StopWarMusic();
    }

    /// <summary>ClassicUO Options Apply updates the playing song volume.</summary>
    public static void UpdateCurrentMusicVolume() {
        if (Audio == null) return;
        Audio.UpdateCurrentMusicVolume();
    }

    /// <summary>ClassicUO Options Apply updates the playing sound volumes.</summary>
    public static void UpdateCurrentSoundsVolume() {
        if (Audio == null) return;
        Audio.UpdateCurrentSoundsVolume();
    }

    /// <summary>ClassicUO Options Apply stops the song when music is off.</summary>
    public static void StopMusic() {
        if (Audio == null) return;
        Audio.StopMusic();
    }

    /// <summary>ClassicUO Options Apply stops the sounds when sound is off.</summary>
    public static void StopSounds() {
        if (Audio == null) return;
        Audio.StopSounds();
    }

    /// <summary>
    /// ClassicUO RequestWarMode music half. Mobile.IsDead skips it: ghost graphics, or the 0xBF dead flag.
    /// War plays 38, 39, or 40. Peace stops the combat song. The caller still sends the packet.
    /// </summary>
    public static void RequestWarMode(bool war) {
        if (Audio == null) return;
        var body = UOLoginNet.PlayerBody;
        if (body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x2B6 || body == 0x02B7) return;
        if (UOLoginNet.IsDead(UOLoginNet.PlayerSerial)) return;
        if (war) {
            if (Audio.EnableMusic) Audio.PlayMusic((WarRng.Next(0, 4) % 3) + 38, true);
        }
        else Audio.StopWarMusic();
    }

    /// <summary>
    /// ClassicUO KEY_DOWN with no plugin. A handled key suppresses the text event that follows it.
    /// </summary>
    public static void KeyDown(SceneBase scene, int key, int mod) {
        Shift = (mod & 3) != 0;
        Ctrl = (mod & 0x00C0) != 0;
        Alt = (mod & 0x0300) != 0;
        if (scene == null || !scene.IsLoaded || scene.IsDestroyed) { _ignoreNextText = false; return; }
        // ClassicUO HotkeysManager.TryExecuteIfBinded.
        if (Hotkeys.TryExecuteIfBinded(key, mod, out Action bound)) {
            bound();
            _ignoreNextText = true;
            return;
        }
        // ClassicUO GameSceneInputHandler. Arms the macro. Macros.Update runs the body.
        Macro macro = null;
        var macros = (scene as LoginScene)?.World?.Macros;
        if (macros != null && CanExecuteMacro()) {
            macro = macros.FindMacro(key, Alt, Ctrl, Shift);
            if (macro != null) {
                var mac = macro.Items as MacroObject;
                if (mac != null && mac.Code == MacroType.Walk) {
                    if (scene is LoginScene login) login.HoldMacroWalk(mac.SubCode, true);
                }
                else {
                    macros.SetMacroToExecute(mac);
                    macros.WaitingBandageTarget = false;
                    macros.WaitForTargetTimer = 0;
                    macros.Update();
                }
            }
        }
        _ignoreNextText = macro != null || scene.OnKeyDown(key, mod);
    }

    public static void KeyUp(SceneBase scene, int key, int mod) {
        Shift = (mod & 3) != 0;
        Ctrl = (mod & 0x00C0) != 0;
        Alt = (mod & 0x0300) != 0;
        if (scene == null || !scene.IsLoaded || scene.IsDestroyed) return;
        ClearPeek(scene, key, null);
        var macros = (scene as LoginScene)?.World?.Macros;
        if (macros != null && CanExecuteMacro()) {
            var macro = macros.FindMacro(key, Alt, Ctrl, Shift);
            if (macro != null && macro.Items is MacroObject mac && mac.Code == MacroType.Walk) {
                ((LoginScene)scene).HoldMacroWalk(mac.SubCode, false);
                macros.SetMacroToExecute(mac);
                macros.WaitForTargetTimer = 0;
                macros.Update();
            }
        }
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
        if (!CanExecuteMacro()) return false;
        var macros = (scene as LoginScene)?.World?.Macros;
        if (macros == null) return false;
        var macro = macros.FindMacro(button, Alt, Ctrl, Shift);
        if (macro != null && macro.Items is MacroObject mac) {
            macros.SetMacroToExecute(mac);
            macros.WaitingBandageTarget = false;
            macros.WaitForTargetTimer = 0;
            macros.Update();
            return true;
        }
        return false;
    }

    static void OneWheel(SceneBase scene, bool up) {
        Mouse.Update();
        // ClassicUO GameController: if (!Scene.OnMouseWheel(up)) UIManager.OnMouseWheel(up).
        if (!scene.OnMouseWheel(up)) UIManager.OnMouseWheel(up);
    }

    /// <summary>ClassicUO CanExecuteMacro. WorldGump.Say stands in for the unconstructed system chat box.</summary>
    internal static bool CanExecuteMacro() {
        var say = UIManager.GetGump<WorldGump>()?.Say;
        return say != null && UIManager.KeyboardFocusControl == say;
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
