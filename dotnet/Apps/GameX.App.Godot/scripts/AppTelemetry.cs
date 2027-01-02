using Godot;
using System;
using System.IO;
using System.Threading.Tasks;
using TelemetryLib;

/// <summary>
/// TelemetryLib host for GameX.App.Godot. Records locally; uploads only when GAMEX_TELEMETRY_KEY is set.
/// </summary>
public static class AppTelemetry {
    public static Telemetry Client { get; private set; }
    public static Action<LogEvent> App { get; private set; }
    public static Action<LogEvent> Xr { get; private set; }
    public static Action<LogEvent> Uo { get; private set; }

    public static void Start() {
        if (Client != null) return;
        try {
            var android = OS.HasFeature("android") || OS.HasFeature("quest");
            Client = new Telemetry(new TelemetryOptions {
                App = "gamex",
                Version = typeof(AppTelemetry).Assembly.GetName().Version?.ToString() ?? "0.0",
                Environment = OS.IsDebugBuild() ? "debug" : "release",
                Role = android ? "headset" : "desktop",
                Platform = android ? "android" : OS.GetName().ToLowerInvariant(),
                Endpoint = "https://telemetry.apphaus.us",
                Key = System.Environment.GetEnvironmentVariable("GAMEX_TELEMETRY_KEY"),
                Allow = new[] { "gamex." },
                Storage = new FileTelemetryStorage(Path.Combine(OS.GetUserDataDir(), "telemetry")),
            });
            App = Client.Logger("app");
            Xr = Client.Logger("xr");
            Uo = Client.Logger("uo");
            App(new LogEvent(TelemetryLevel.Info, "", "launch"));
        }
        catch (Exception e) {
            GD.PrintErr("[App] telemetry: ", e);
        }
    }

    public static Task Paused() => Client == null ? Task.CompletedTask : Client.PausedAsync();

    public static Task Shutdown() => Client == null ? Task.CompletedTask : Client.ShutdownAsync();
}
