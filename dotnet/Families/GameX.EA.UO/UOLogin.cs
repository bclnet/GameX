using GameX;
using GameX.EA;
using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using OpenX;
using OpenX.Client;
using System;
using System.IO;
using System.Reflection;

namespace GameX.EA.UO;

/// <summary>
/// Builds the login scene for UOGameClient.LoadContent. Not a host and not a second client.
/// File path is UOGame.Found.Root, not ClassicUO settings.json.
/// </summary>
public static class UOLogin {
    static UOLogin() => UOGameClient.CreateLogin = c => Create(c);

    public static SceneBase Create(GameClient client) {
        var game = client.Archive.Game as UOGame;
        var root = game?.Found?.Root;
        var options = game?.Options;
        var versionText = Opt(options, "clientVersion") ?? Opt(options, "version");
        if (string.IsNullOrWhiteSpace(versionText) && !string.IsNullOrEmpty(root))
            versionText = ClientVersionHelper.ParseFromFile(Path.Combine(root, "client.exe"));
        versionText = string.IsNullOrWhiteSpace(versionText) ? null : versionText.Trim();
        var enc = Opt(options, "encryption");
        var assets = (client as UOGameClient)?.Assets ?? client.GetType().GetProperty("Assets")?.GetValue(client) as Assets;
        UltimaOnline.Current = new UltimaOnline {
            Assets = assets,
            ClientPath = root,
            VersionText = versionText,
            Version = ClientVersionHelper.ValidateClientVersion(versionText) ?? default,
            Host = Opt(options, "ip"),
            Port = int.TryParse(Opt(options, "port"), out var port) ? port : 0,
            Plain = enc == null || enc == "0",
            Settings = options as YamlDict,
        };
        UOLoginNet.StepHeight = (x, y, z) => assets != null ? assets.StepZ(x, y, z) : z;
        UOLoginNet.FacetSwitch = map => assets?.UseFacet(map);
        TryAttachMusic();
        return new LoginScene(new World());
    }

    static string Opt(System.Collections.Generic.IDictionary<string, object> options, string key) {
        if (options == null || !options.TryGetValue(key, out var v) || v == null) return null;
        var s = (v as string ?? v.ToString())?.Trim();
        return string.IsNullOrEmpty(s) ? null : s;
    }

    // Origin.UO cannot reference GameX.EA.Mg because that project is net10.0. Music lives there because this project has no MediaPlayer.
    static void TryAttachMusic() {
        try {
            Assembly asm = null;
            foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
                if (loaded.GetName().Name == "GameX.EA.Mg") { asm = loaded; break; }
            if (asm == null) {
                var file = Path.Combine(AppContext.BaseDirectory, "GameX.EA.Mg.dll");
                if (!File.Exists(file)) return;
                asm = Assembly.LoadFrom(file);
            }
            asm.GetType("GameX.EA.Mg.UO.UoMusic")?.GetMethod("Attach")?.Invoke(null, null);
        }
        catch { }
    }
}
