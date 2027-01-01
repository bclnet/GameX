using Godot;
using UoPointer = GameX.EA.UO.Mouse;
using GdControl = Godot.Control;

namespace GameX.EA.Gd.UO;

/// <summary>
/// Window pointer for GameX.EA.UO.Mouse. GameX.EA.UO is netstandard2.1 and cannot reference GodotSharp.
/// </summary>
static class UoMouse {
    public static void Attach(GdControl canvas) => UoPointer.Read = () => Read(canvas);

    static UoPointer.Sample Read(GdControl canvas) {
        var pos = canvas.GetLocalMousePosition();
        var size = canvas.Size;
        var vp = canvas.GetViewportRect().Size;
        return new UoPointer.Sample {
            X = (int)pos.X,
            Y = (int)pos.Y,
            WinW = (int)size.X,
            WinH = (int)size.Y,
            BufW = (int)vp.X,
            BufH = (int)vp.Y,
            Wheel = UoKeys.Wheel,
            Left = Input.IsMouseButtonPressed(MouseButton.Left),
            Middle = Input.IsMouseButtonPressed(MouseButton.Middle),
            Right = Input.IsMouseButtonPressed(MouseButton.Right),
            X1 = Input.IsMouseButtonPressed(MouseButton.Xbutton1),
            X2 = Input.IsMouseButtonPressed(MouseButton.Xbutton2),
            InWindow = pos.X >= 0 && pos.Y >= 0 && pos.X < size.X && pos.Y < size.Y,
        };
    }
}
