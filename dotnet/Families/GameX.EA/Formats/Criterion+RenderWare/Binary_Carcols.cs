using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace GameX.EA.Formats.RenderWare;

// carcols.dat is text. A line whose first character is # is a comment. Blank lines are skipped.
// col and car introduce sections. end closes a section and is not required.
// A col row is r, g, b, then # index and a name, then the radio chat name.
// A car row is a model name and colour indices.

#region Binary_Carcols

/// <summary>
/// Binary_Carcols
/// </summary>
public class Binary_Carcols : IHaveMetaInfo {
    public Colour[] Colours = [];
    public Car[] Cars = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Carcols: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Carcols Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Carcols: truncated");
        var colours = new List<Colour>();
        var cars = new List<Car>();
        string section = null;
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            if (line.Length == 0 || line[0] == '#') continue;
            var word = line.Trim();
            if (word.Length == 0) continue;
            if (word.Equals("col", StringComparison.OrdinalIgnoreCase)) { section = "col"; continue; }
            if (word.Equals("car", StringComparison.OrdinalIgnoreCase)) { section = "car"; continue; }
            if (word.Equals("end", StringComparison.OrdinalIgnoreCase)) { section = null; continue; }
            if (section == "col") colours.Add(ColourOf(word));
            else if (section == "car") cars.Add(CarOf(word));
            else throw new FormatException("Binary_Carcols: line");
        }
        return new Binary_Carcols { Colours = colours.ToArray(), Cars = cars.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Colours: {Colours.Length}"), new($"Cars: {Cars.Length}") };
        if (Colours.Length != 0) {
            items.Add(new($"Colour: {Colours[0].Name}"));
            items.Add(new($"Index: {Colours[0].Index.ToString(CultureInfo.InvariantCulture)}"));
            items.Add(new($"Radio: {Colours[0].Radio}"));
        }
        if (Cars.Length != 0) items.Add(new($"Car: {Cars[0].Name}"));
        return [new("Carcols", items: items)];
    }

    public sealed class Colour {
        public int Index, R, G, B;
        public string Name = "", Radio = "";
    }

    public sealed class Car {
        public string Name = "";
        public int[] Colours = [];
    }

    static Colour ColourOf(string line) {
        var fields = Fields(line);
        if (fields.Length != 3) throw new FormatException("Binary_Carcols: line");
        var rgb = fields[0].Split(',');
        if (rgb.Length != 3) throw new FormatException("Binary_Carcols: line");
        var hash = fields[1];
        if (hash.Length == 0 || hash[0] != '#') throw new FormatException("Binary_Carcols: line");
        var rest = hash[1..].Trim();
        var splitAt = rest.IndexOfAny([' ', '\t']);
        if (splitAt <= 0) throw new FormatException("Binary_Carcols: line");
        var name = rest[(splitAt + 1)..].Trim();
        if (name.Length == 0 || fields[2].Length == 0) throw new FormatException("Binary_Carcols: line");
        return new Colour { Index = I(rest[..splitAt]), R = I(rgb[0]), G = I(rgb[1]), B = I(rgb[2]), Name = name, Radio = fields[2] };
    }

    static Car CarOf(string line) {
        var tokens = line.Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 3 || ((tokens.Length - 1) & 1) != 0) throw new FormatException("Binary_Carcols: line");
        var colours = new int[tokens.Length - 1];
        for (var i = 1; i < tokens.Length; i++) colours[i - 1] = I(tokens[i]);
        return new Car { Name = tokens[0], Colours = colours };
    }

    static string[] Fields(string line) {
        var parts = line.Split('\t');
        var fields = new List<string>(parts.Length);
        foreach (var part in parts) {
            var field = part.Trim();
            if (field.Length != 0) fields.Add(field);
        }
        return fields.ToArray();
    }

    static int I(string s) {
        if (!int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Carcols: line");
        return v;
    }
}

#endregion
