using GameX.EA;
using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using OpenX;
using System.Threading.Tasks;

namespace GameX.Origin.UO;

/// <summary>
/// Ultima Online asset slot. ClassicUO's UltimaOnline, without loading mul/uop
/// files itself and without constructing FNA Texture2D objects.
/// Not the process entry. UOGameClient.LoadContent is the bootstrap.
/// </summary>
public class UltimaOnline {
    /// <summary>
    /// The slot filled when UOGameClient boots. Not a second client.
    /// </summary>
    public static UltimaOnline Current { get; internal set; }

    /// <summary>
    /// Asset loaders. ClassicUO's FileManager slot. Not a second mul reader.
    /// </summary>
    public Assets Assets { get; set; }

    // ClassicUO renderer slots. Not constructed here (no Texture2D):
    // Animations, Arts, Gumps, Texmaps, Lights, MultiMaps, Sounds.
    // World in this project is only the login scene's entity lists. GameCursor draws from LoginScene.
    // Protocol is ClassicUO ClientFlags. GameX's ClientFlags is internal.

    /// <summary>
    /// Client version. UOGame.Version is internal, so this stays unset.
    /// Assets.Load reads the version inside Origin.
    /// </summary>
    public ClientVersion Version { get; set; }

    /// <summary>
    /// Version string from FamilyGame.Options clientVersion, then version, then client.exe.
    /// </summary>
    public string VersionText { get; set; }

    /// <summary>
    /// Install directory. Set from FamilyGame.Found.Root, which is public.
    /// </summary>
    public string ClientPath { get; set; }

    /// <summary>Login host from FamilyGame.Options ip.</summary>
    public string Host { get; set; }

    /// <summary>Login port from FamilyGame.Options port.</summary>
    public int Port { get; set; }

    /// <summary>True when FamilyGame.Options encryption is 0. The 0x80 stays clear.</summary>
    public bool Plain { get; set; }

    /// <summary>FamilyGame.Options, the yaml on the UO game.</summary>
    public YamlDict Settings { get; set; }

    /// <summary>
    /// ClassicUO folders and the GameX home for each. Not a port of those trees.
    /// </summary>
    public static readonly string[] Map = [
        "ClassicUO.Assets and ClassicUO.IO -> stay in GameX.EA formats (already the resource parsers). Do not re-port them here.",
        "ClassicUO.Client Game/ scenes and UI -> GameX.Origin.UO. LoginScene builds LoginBackground and LoginGump. Login gump art is handed to the host. Text, music, and the socket are not in yet.",
        "ClassicUO.Renderer -> GameX.Engine.Mg, later.",
        "ClassicUO.Utility -> only if a later slice needs a specific helper; not copied now.",
    ];

    /// <summary>
    /// Not a port of LoadUOFiles, and not the bootstrap. UOGameClient.LoadContent already calls Assets.Load
    /// and then MgClientHost.SetScene. Call this only when a caller wants the slot filled without that boot.
    /// Renderer objects (hue sampler 512x1024, lights sampler 32x63) are still not constructed here.
    /// </summary>
    public async Task Load(Archive archive, UOGameClient ctx) {
        var game = (UOGame)archive.Game;
        ClientPath = game.Found?.Root;
        var assets = new Assets(game);
        Assets = assets;
        await assets.Load(archive, ctx);
    }

    public bool TryAsciiGlyph(int fontIndex, int ch, out int width, out int height, out byte[] pixels1555) {
        if (Assets == null) { width = height = 0; pixels1555 = null; return false; }
        return Assets.TryAsciiGlyph(fontIndex, ch, out width, out height, out pixels1555);
    }

    public bool TryHueRamp(int hueIndex, out ushort[] colors) {
        if (Assets == null) { colors = null; return false; }
        return Assets.TryHueRamp(hueIndex, out colors);
    }
}
