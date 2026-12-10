using GameX.RenderWare.Formats.RenderWare;
using OpenX;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using static GameX.RenderWare.Engines.DffObjectBuilder;

namespace GameX.RenderWare.Engines;

/// <summary>
/// Names the texture dictionary for a model. IDE column 2 is the dictionary. A missing row uses the model name.
/// The dictionary is opened from the img, then models, then generic, then txd. A miss stays empty.
/// </summary>
public static class TxdLookup {
    static readonly string[] Sections = ["objs", "tobj", "anim", "cars", "weap", "hier", "peds"];

    /// <summary>Model name to dictionary name. The first IDE row wins. A source that is not an archive is empty.</summary>
    public static async Task<Dictionary<string, string>> Models(ISource source) {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (source is not BinaryArchive arc || arc.Files == null) return map;
        foreach (var file in arc.Files) {
            var path = file?.Path;
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".ide", StringComparison.OrdinalIgnoreCase)) continue;
            try {
                if (!arc.Contains(path)) continue;
                var ide = await source.GetAsset<Binary_Ide>(path, throwOnError: false);
                if (ide?.Sections == null) continue;
                foreach (var section in ide.Sections) {
                    if (section?.Rows == null || !IsModel(section.Name)) continue;
                    foreach (var row in section.Rows) {
                        if (row == null || row.Length < 3) continue;
                        var model = row[1];
                        var txd = row[2];
                        if (string.IsNullOrEmpty(model) || string.IsNullOrEmpty(txd)) continue;
                        if (!map.ContainsKey(model)) map[model] = txd;
                    }
                }
            }
            catch { }
        }
        return map;
    }

    static bool IsModel(string name) {
        if (string.IsNullOrEmpty(name)) return false;
        foreach (var section in Sections)
            if (name.Equals(section, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Opens one dictionary. The first path that contains it wins. A miss returns null.</summary>
    public static async Task<Binary_Txd> Open(ISource source, string name) {
        if (source == null || string.IsNullOrEmpty(name)) return null;
        string[] paths = [
            "models/gta3.img:" + name + ".txd",
            "models/" + name + ".txd",
            "models/generic/" + name + ".txd",
            "txd/" + name + ".txd",
        ];
        foreach (var path in paths) {
            try {
                if (source is Archive arc && !arc.Contains(path)) continue;
                var obj = await source.GetAsset<Binary_Txd>(path, throwOnError: false);
                if (obj != null) return obj;
            }
            catch { }
        }
        return null;
    }

    /// <summary>The IDE dictionary, or the model name when the row is missing.</summary>
    public static string ForModel(IReadOnlyDictionary<string, string> map, string name) {
        if (string.IsNullOrEmpty(name)) return null;
        if (map != null && map.TryGetValue(name, out var txd) && !string.IsNullOrEmpty(txd)) return txd;
        return name;
    }

    /// <summary>The file stem after the last archive colon.</summary>
    public static string Stem(string path) {
        if (string.IsNullOrEmpty(path)) return "";
        var name = path.Replace('\\', '/');
        var colon = name.LastIndexOf(':');
        if (colon >= 0) name = name[(colon + 1)..];
        return Path.GetFileNameWithoutExtension(name) ?? "";
    }

    /// <summary>Fills an empty dictionary name. A name that is already set stays.</summary>
    public static void Stamp(DffMesh mesh, string txd) {
        if (mesh?.Submeshes == null || string.IsNullOrEmpty(txd)) return;
        foreach (var sub in mesh.Submeshes)
            if (sub != null && string.IsNullOrEmpty(sub.Txd)) sub.Txd = txd;
    }
}
