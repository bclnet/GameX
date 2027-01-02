using GameX;
using Godot;
using OpenX;
using OpenX.Client;
using System;
using System.Threading.Tasks;
using TelemetryLib;
using static GameX.FamilyManager;

/// <summary>Canvas for the game client inside the App SubViewport. Parses the same flags as GameX.App.Client.</summary>
public partial class AppBoot : Control {
    record RunArgs {
        public string[] Argv;
        public string[] Args;
        public string Platform;
        public string Family;
        public string Game;
        public string Edition;
    }

    public static IClientHost ClientHost;

    public override async void _Ready() {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;
        ProcessMode = ProcessModeEnum.Always;
        GrabFocus();
        AppLog.Attach();
        AppLog.Listen(QueueRedraw);
        if (OS.HasFeature("android")) {
            OS.RequestPermissions();
            OS.RequestPermission("android.permission.MANAGE_EXTERNAL_STORAGE");
            GD.Print("granted: ", string.Join(", ", OS.GetGrantedPermissions() ?? []));
        }
        Store.RefreshLocal();
        System.Reflection.Assembly.Load("GameX.EA.Gd");
        System.Reflection.Assembly.Load("GameX.EA.UO");
        var args = UserArgs();

        if (args == null || args.Length == 0) args = ["-e", "GD", "-f", "EA", "-g", "UO"];

        await Run(Parse(args));
        //try {
        //}
        //catch (Exception e) {
        //    GD.PrintErr("Exception: ", e);
        //    for (var inner = e.InnerException; inner != null; inner = inner.InnerException)
        //        GD.PrintErr("Exception: ", inner.GetType().Name, " ", inner.Message);
        //    AppTelemetry.Uo?.Invoke(new LogEvent(TelemetryLevel.Error, "start", "failed") { Message = e.Message });
        //}
    }

    static RunArgs Parse(string[] args) {
        var platform = Option.Engine;
        var family = Option.Family;
        var game = Option.Game;
        var edition = Option.Edition;
        var rest = new string[args.Length];
        var n = 0;
        for (var i = 0; i < args.Length; i++) {
            var a = args[i];
            if (i + 1 < args.Length && a is "-e" or "--engine") platform = args[++i];
            else if (i + 1 < args.Length && a is "-f" or "--family") family = args[++i];
            else if (i + 1 < args.Length && a is "-g" or "--game") game = args[++i];
            else if (i + 1 < args.Length && a is "--edition") edition = args[++i];
            else rest[n++] = a;
        }
        if (n != rest.Length) Array.Resize(ref rest, n);
        return new() { Argv = args, Args = rest, Platform = platform, Family = family, Game = game, Edition = edition };
    }

    static Func<ClientBase> CreateClient(string family, Uri uri, string[] args, object tag) {
        var archive = GetFamily(family).GetArchive(uri);
        return () => archive.Game.GetClient(new ClientState(archive, args, tag));
    }

    async Task<int> Run(RunArgs args) {
        Log.Trace("Running game...");
        using (ClientHost = new GodotClientHost(CreateClient(args.Family, FamilyGame.ToUri(args.Game, args.Edition), args.Args, null), args.Argv, this)) {
            AppTelemetry.Uo?.Invoke(new LogEvent(TelemetryLevel.Info, "start", "ok"));
            ClientHost.Run();
            await ToSignal(this, Node.SignalName.TreeExiting);
        }
        Log.Trace("Exiting game...");
        return 0;
    }

    static string[] UserArgs() {
        var packed = OS.GetCmdlineUserArgs();
        var args = new System.Collections.Generic.List<string>();
        foreach (string a in packed) args.Add(a);
        return [.. args];
    }

    public override void _Process(double delta) {
        if (ClientHost is GodotClientHost host) host.Tick();
        if (!HasFocus()) GrabFocus();
    }

    public override void _UnhandledInput(InputEvent ev) {
        if (ev is InputEventKey) GetViewport()?.SetInputAsHandled();
    }

    public override void _Draw() {
        if (ClientHost is GodotClientHost host) host.Paint();
        else DrawRect(GetRect(), new Color(0.12f, 0.14f, 0.18f));
        if (!AppLog.Open) return;
        var font = ThemeDB.FallbackFont;
        var size = 12;
        var step = size + 4;
        var max = Math.Max(1, (int)((Size.Y - 16) / step));
        var lines = AppLog.Overlay(max);
        var height = 14 + lines.Length * step + 6;
        DrawRect(new Rect2(0, 0, Size.X, height), new Color(0.04f, 0.05f, 0.07f, 0.92f));
        var y = 16f;
        var width = Size.X - 24;
        foreach (var line in lines) {
            DrawString(font, new Vector2(12, y), line, HorizontalAlignment.Left, width, size, Colors.White);
            y += step;
        }
    }

    public override void _ExitTree() {
        AppLog.Unlisten(QueueRedraw);
        ClientHost?.Dispose();
        ClientHost = null;
    }
}
