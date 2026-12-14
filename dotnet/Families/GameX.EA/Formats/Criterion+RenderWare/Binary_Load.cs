using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace GameX.EA.Formats.RenderWare;

// A load list is whitespace-separated text. A line whose first character is # is a comment.
// A row is a keyword and a path. COLFILE is a keyword, a level, and a path.
// Any other line that is not two tokens throws. Level is -1 when the line has no level.
// This lists paths. It does not read IDE sections.

#region Binary_Load

/// <summary>
/// Binary_Load
/// </summary>
public class Binary_Load : IHaveMetaInfo {
    public Entry[] Entries = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Load: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Load Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Load: truncated");
        var entries = new List<Entry>();
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            if (line.Length == 0 || line[0] == '#') continue;
            var word = line.Trim();
            if (word.Length == 0) continue;
            var tokens = word.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 2) entries.Add(new Entry { Keyword = tokens[0], Path = tokens[1] });
            else if (tokens.Length == 3 && tokens[0].Equals("COLFILE", StringComparison.OrdinalIgnoreCase))
                entries.Add(new Entry { Keyword = tokens[0], Path = tokens[2], Level = I(tokens[1]) });
            else throw new FormatException("Binary_Load: line");
        }
        return new Binary_Load { Entries = entries.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Loads: {Entries.Length}") };
        if (Entries.Length != 0) {
            items.Add(new($"Load: {Entries[0].Keyword}"));
            items.Add(new($"Path: {Entries[0].Path}"));
        }
        return [new("Loads", items: items)];
    }

    public sealed class Entry {
        public string Keyword = "", Path = "";
        public int Level = -1;
    }

    static int I(string s) {
        if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Load: line");
        return v;
    }
}

#endregion
