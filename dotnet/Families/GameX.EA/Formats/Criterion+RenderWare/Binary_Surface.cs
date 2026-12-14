using GameX;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace GameX.EA.Formats.RenderWare;

// surface.dat is a lower triangle. A line whose first non-whitespace character is ; is a comment.
// Row names are Rubber, Hard, Road, Loose, Sand, Wet. A row stores one pair for each surface so far, including itself.

#region Binary_Surface

/// <summary>
/// Binary_Surface
/// </summary>
public class Binary_Surface : IHaveMetaInfo {
    public Pair[] Pairs = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Surface: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Surface Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Surface: truncated");
        var pairs = new List<Pair>();
        var rows = new List<string>();
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            var word = line.Trim();
            if (word.Length == 0 || word[0] == ';') continue;
            var tokens = word.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            var name = Canonical(tokens[0]);
            if (name == null) throw new FormatException("Binary_Surface: line");
            var count = tokens.Length - 1;
            if (count != rows.Count + 1) throw new FormatException("Binary_Surface: line");
            for (var j = 0; j < count; j++)
                pairs.Add(new Pair { Row = name, Col = j < rows.Count ? rows[j] : name, Friction = F(tokens[j + 1]) });
            rows.Add(name);
        }
        return new Binary_Surface { Pairs = pairs.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Pairs: {Pairs.Length}") };
        if (Pairs.Length != 0) {
            items.Add(new($"Pair: {Pairs[0].Row}/{Pairs[0].Col}"));
            items.Add(new($"Friction: {Pairs[0].Friction.ToString(CultureInfo.InvariantCulture)}"));
        }
        return [new("Surface", items: items)];
    }

    public sealed class Pair {
        public string Row = "", Col = "";
        public float Friction;
    }

    static readonly string[] Names = ["Rubber", "Hard", "Road", "Loose", "Sand", "Wet"];

    static string Canonical(string s) {
        foreach (var name in Names)
            if (name.Equals(s, StringComparison.OrdinalIgnoreCase)) return name;
        return null;
    }

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Surface: line");
        return v;
    }
}

#endregion

// fistfite.dat is whitespace-separated text. A line whose first character is # is a comment. ENDWEAPONDATA stops the file.
// A move is a name, three ints, two floats, a hit level, an animation, and two ints.

#region Binary_Fist

/// <summary>
/// Binary_Fist
/// </summary>
public class Binary_Fist : IHaveMetaInfo {
    public Move[] Moves = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Fist: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Fist Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Fist: truncated");
        var moves = new List<Move>();
        var ended = false;
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            if (line.Length == 0 || line[0] == '#') continue;
            var word = line.Trim();
            if (word.Length == 0) continue;
            if (word.Equals("ENDWEAPONDATA", StringComparison.OrdinalIgnoreCase)) { ended = true; break; }
            var tokens = word.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length != 10) throw new FormatException("Binary_Fist: line");
            moves.Add(MoveOf(tokens));
        }
        if (!ended) throw new FormatException("Binary_Fist: truncated");
        return new Binary_Fist { Moves = moves.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Moves: {Moves.Length}") };
        if (Moves.Length != 0) {
            items.Add(new($"Move: {Moves[0].Name}"));
            items.Add(new($"Hit: {Moves[0].HitLevel}"));
        }
        return [new("Fist", items: items)];
    }

    public sealed class Move {
        public string Name = "", HitLevel = "", Anim = "";
        public int StartFire, EndFire, Combo, Damage, Flags;
        public float StrikeRadius, ExtendReach;
    }

    static Move MoveOf(string[] p) => new() {
        Name = p[0], StartFire = I(p[1]), EndFire = I(p[2]), Combo = I(p[3]), StrikeRadius = F(p[4]), ExtendReach = F(p[5]),
        HitLevel = p[6], Anim = p[7], Damage = I(p[8]), Flags = I(p[9]),
    };

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Fist: line");
        return v;
    }

    static int I(string s) {
        if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Fist: line");
        return v;
    }
}

#endregion
