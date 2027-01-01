using GameX.EA.UO;
using Godot;
using OpenX.Client;
using GdControl = Godot.Control;

namespace GameX.EA.Gd.UO;

/// <summary>
/// LoginScene walks on SDL keycodes. Godot Key values for letters match ASCII; arrows are mapped.
/// </summary>
static class UoKeys {
    public static int Wheel;
    public static SceneBase Scene;

    public static void Attach(GdControl canvas) => canvas.GuiInput += OnGuiInput;

    static void OnGuiInput(InputEvent ev) {
        if (ev is InputEventMouseButton mb) {
            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed) Wheel += 120;
            else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed) Wheel -= 120;
            return;
        }
        if (ev is not InputEventKey key) return;
        var code = Map(key.Keycode);
        var mod = Mod();
        if (key.Pressed && !key.Echo) GameController.KeyDown(Scene, code, mod);
        else if (!key.Pressed) GameController.KeyUp(Scene, code, mod);
        if (key.Pressed && key.Unicode != 0) GameController.TextInput(Scene, (char)key.Unicode);
    }

    static int Map(Key key) => key switch {
        Key.Up => 1073741906,
        Key.Down => 1073741905,
        Key.Right => 1073741903,
        Key.Left => 1073741904,
        Key.Kp8 => 1073741920,
        Key.Kp2 => 1073741914,
        Key.Kp4 => 1073741916,
        Key.Kp6 => 1073741918,
        Key.Kp7 => 1073741919,
        Key.Kp9 => 1073741921,
        Key.Kp1 => 1073741913,
        Key.Kp3 => 1073741915,
        _ => (int)key,
    };

    static int Mod() {
        var mod = 0;
        if (Input.IsKeyPressed(Key.Shift)) mod |= 3;
        if (Input.IsKeyPressed(Key.Ctrl)) mod |= 0x00C0;
        if (Input.IsKeyPressed(Key.Alt)) mod |= 0x0300;
        return mod;
    }
}
