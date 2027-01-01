using GameX.EA.Gd.UO;
using Godot;
using System;

/// <summary>Canvas for UO gumps inside the App SubViewport.</summary>
public partial class UoClient : Control {
    UoClientHost _host;
    bool _started;

    public override async void _Ready() {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;
        ProcessMode = ProcessModeEnum.Always;
        GrabFocus();
        _host = new UoClientHost(this);
        try {
            await _host.Start();
            _started = true;
        }
        catch (Exception e) {
            GD.PrintErr("[App] UO start: ", e);
        }
    }

    public override void _Process(double delta) {
        if (_started) _host?.Tick();
    }

    public override void _Draw() => _host?.Paint();

    public override void _ExitTree() => _host?.Dispose();
}
