using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace GameX.EA.Formats.RenderWare;

// timecyc.dat is whitespace-separated text. A line whose first two characters are // is a comment.
// More than two slashes and a name is a weather banner. Each weather has 24 data lines.
// The first column comment names the fields. Nine unmarked columns are RGB, later unmarked columns are one number,
// a name ending in RGB is three numbers, and RGBA is four. Sky top and Sky bot stay one column.

#region Binary_Timecyc

/// <summary>
/// Binary_Timecyc
/// </summary>
public class Binary_Timecyc : IHaveMetaInfo {
    public string[] Columns = [];
    public Weather[] Weathers = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Timecyc: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Timecyc Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Timecyc: truncated");
        var weathers = new List<Weather>();
        string[] columns = null;
        int[] widths = null;
        string weather = null;
        var hours = new List<Hour>();
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            if (line.Length == 0) continue;
            if (line.Length >= 2 && line[0] == '/' && line[1] == '/') {
                if (Banner(line, out var name)) {
                    if (weather != null) {
                        if (hours.Count != 24) throw new FormatException("Binary_Timecyc: truncated");
                        weathers.Add(new Weather { Name = weather, Hours = hours.ToArray() });
                    }
                    weather = name;
                    hours = new List<Hour>();
                    continue;
                }
                if (columns == null) {
                    var names = HeaderNames(CommentText(line));
                    if (names.Length > 1) {
                        columns = names;
                        widths = Widths(names);
                    }
                }
                continue;
            }
            var word = line.Trim();
            if (word.Length == 0) continue;
            if (columns == null || widths == null || weather == null) throw new FormatException("Binary_Timecyc: line");
            var tokens = word.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            var count = 0;
            for (var i = 0; i < widths.Length; i++) count += widths[i];
            if (tokens.Length != count) throw new FormatException("Binary_Timecyc: line");
            var cells = new float[widths.Length][];
            var at = 0;
            for (var i = 0; i < widths.Length; i++) {
                var cell = new float[widths[i]];
                for (var j = 0; j < cell.Length; j++) cell[j] = F(tokens[at++]);
                cells[i] = cell;
            }
            hours.Add(new Hour { Values = cells });
        }
        if (weather == null || hours.Count != 24) throw new FormatException("Binary_Timecyc: truncated");
        weathers.Add(new Weather { Name = weather, Hours = hours.ToArray() });
        return new Binary_Timecyc { Columns = columns, Weathers = weathers.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Weathers: {Weathers.Length}") };
        if (Weathers.Length != 0) {
            items.Add(new($"Weather: {Weathers[0].Name}"));
            items.Add(new($"Hours: {Weathers[0].Hours.Length.ToString(CultureInfo.InvariantCulture)}"));
        }
        return [new("Timecyc", items: items)];
    }

    public sealed class Weather {
        public string Name = "";
        public Hour[] Hours = [];
    }

    public sealed class Hour {
        public float[][] Values = [];
    }

    static bool Banner(string line, out string name) {
        var n = 0;
        while (n < line.Length && line[n] == '/') n++;
        name = n > 2 ? line[n..].Trim() : "";
        return name.Length != 0;
    }

    static string CommentText(string line) {
        var n = 0;
        while (n < line.Length && line[n] == '/') n++;
        return line[n..].Trim();
    }

    static string[] HeaderNames(string text) {
        var tokens = text.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        var names = new List<string>();
        for (var i = 0; i < tokens.Length; i++) {
            if (i + 1 < tokens.Length && tokens[i].Equals("Sky", StringComparison.OrdinalIgnoreCase) &&
                (tokens[i + 1].Equals("top", StringComparison.OrdinalIgnoreCase) || tokens[i + 1].Equals("bot", StringComparison.OrdinalIgnoreCase))) {
                names.Add(tokens[i] + " " + tokens[i + 1]);
                i++;
            } else names.Add(tokens[i]);
        }
        return names.ToArray();
    }

    static int[] Widths(string[] names) {
        var widths = new int[names.Length];
        var plain = 0;
        for (var i = 0; i < names.Length; i++) widths[i] = Width(names[i], ref plain);
        return widths;
    }

    static int Width(string name, ref int plain) {
        if (name.EndsWith("RGBA", StringComparison.OrdinalIgnoreCase)) return 4;
        if (name.EndsWith("RGB", StringComparison.OrdinalIgnoreCase)) return 3;
        if (plain < 9) { plain++; return 3; }
        return 1;
    }

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Timecyc: line");
        return v;
    }
}

#endregion
