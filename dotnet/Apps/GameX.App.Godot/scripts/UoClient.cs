using GameX;
using GameX.EA.Gd.UO;
using Godot;
using System;
using System.Threading.Tasks;
using TelemetryLib;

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
        AppLog.Attach();
        AppLog.Listen(QueueRedraw);
        AppTelemetry.Start();
        if (OS.HasFeature("android")) {
            OS.RequestPermissions();
            OS.RequestPermission("android.permission.MANAGE_EXTERNAL_STORAGE");
            GD.Print("[App] granted: ", string.Join(", ", OS.GetGrantedPermissions() ?? System.Array.Empty<string>()));
        }
        Store.RefreshLocal();
        _host = new UoClientHost(this);
        await TryStart();
    }

    public override void _Notification(int what) {
        if (what == NotificationApplicationFocusIn && !_started) _ = TryStart();
    }

    async Task TryStart() {
        if (_started || _host == null) return;
        Store.RefreshLocal();
        try {
            await _host.Start();
            _started = true;
            AppTelemetry.Uo?.Invoke(new LogEvent(TelemetryLevel.Info, "start", "ok"));
        }
        catch (Exception e) {
            GD.PrintErr("[App] start: ", e);
            AppTelemetry.Uo?.Invoke(new LogEvent(TelemetryLevel.Error, "start", "failed") { Message = e.Message });
            QueueRedraw();
        }
    }

    public override void _Process(double delta) {
        if (_started) _host?.Tick();
        if (!HasFocus()) GrabFocus();
    }

    public override void _UnhandledInput(InputEvent ev) {
        UoKeys.OnEvent(ev);
        if (ev is InputEventKey) GetViewport()?.SetInputAsHandled();
    }

    public override void _Draw() {
        if (_started) _host?.Paint();
        else DrawRect(GetRect(), new Color(0.12f, 0.14f, 0.18f));
        if (!AppLog.Open) return;
        var font = ThemeDB.FallbackFont;
        var size = 11;
        var step = size + 2;
        var max = Math.Max(1, (int)((Size.Y - 16) / step));
        var lines = AppLog.Overlay(max);
        var height = 12 + lines.Length * step + 4;
        DrawRect(new Rect2(0, 0, Size.X, height), new Color(0.08f, 0.09f, 0.12f, 0.85f));
        var y = 12f;
        var width = Size.X - 24;
        foreach (var line in lines) {
            DrawString(font, new Vector2(12, y), line, HorizontalAlignment.Left, width, size);
            y += step;
        }
    }

    public override void _ExitTree() {
        AppLog.Unlisten(QueueRedraw);
        _host?.Dispose();
    }
}
