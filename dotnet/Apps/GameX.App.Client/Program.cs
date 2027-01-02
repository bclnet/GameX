using OpenX;
using OpenX.Client;
using System;
using static GameX.FamilyManager;

namespace GameX.App.Client;

record RunArgs {
    public string[] Argv;
    public string[] Args;
    public string Platform;
    public string Family;
    public string Game;
    public string Edition;
}

// test
partial class Program {
    [STAThread]
    public static int Main(string[] args) {
        // debug: _Config family defines are off. Same shape as GameX.Cli's args override.
        //if (args.Length == 0) // && string.IsNullOrEmpty(Option.Family))

        if (args.Length == 0) args = ["-e", "GD", "-f", "EA", "-g", "UO"];
        //if (args.Length == 0) args = ["-e", "MG", "-f", "EA", "-g", "UO"];

        return Run(Parse(args));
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

    public static IClientHost ClientHost;

    // factory
    public static Func<ClientBase> CreateClient(string family, Uri uri, string[] args, object tag) {
        var archive = GetFamily(family).GetArchive(uri);
        return () => archive.Game.GetClient(new ClientState(archive, args, tag));
    }

    public static IClientHost CreateClientHost(string platform, Func<ClientBase> client, string[] argv = null) => platform switch {
        "EX" => new ExClientHost(client),
        "GL" or "MG" => new MgClientHost(client),
        "GD" => new GodotClientHost(client, argv),
        _ => throw new ArgumentOutOfRangeException(nameof(platform))
    };

    static int Run(RunArgs args) {
        Log.Trace("Running game...");
        using (ClientHost = CreateClientHost(args.Platform, CreateClient(args.Family, FamilyGame.ToUri(args.Game, args.Edition), args.Args, null), args.Argv)) ClientHost.Run();
        Log.Trace("Exiting game...");
        return 0;
    }
}
