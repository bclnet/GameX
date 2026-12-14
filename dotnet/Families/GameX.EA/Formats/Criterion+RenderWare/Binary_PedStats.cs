using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace GameX.EA.Formats.RenderWare;

// pedstats.dat is whitespace-separated text. A line whose first character is # is a comment.
// A row is a name, flee distance, heading-change rate, fear, temper, lawfulness, sexiness, attack strength, defend weakness, and flags.

#region Binary_PedStats

/// <summary>
/// Binary_PedStats
/// </summary>
public class Binary_PedStats : IHaveMetaInfo {
    public PedStat[] PedStats = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_PedStats: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_PedStats Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_PedStats: truncated");
        var stats = new List<PedStat>();
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            if (line.Length == 0 || line[0] == '#') continue;
            var word = line.Trim();
            if (word.Length == 0) continue;
            var tokens = word.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length != 10) throw new FormatException("Binary_PedStats: line");
            stats.Add(PedStatOf(tokens));
        }
        return new Binary_PedStats { PedStats = stats.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"PedStats: {PedStats.Length}") };
        if (PedStats.Length != 0) {
            items.Add(new($"Stat: {PedStats[0].Name}"));
            items.Add(new($"Flee: {PedStats[0].FleeDistance.ToString(CultureInfo.InvariantCulture)}"));
            items.Add(new($"Flags: {PedStats[0].Flags.ToString(CultureInfo.InvariantCulture)}"));
        }
        return [new("PedStats", items: items)];
    }

    public sealed class PedStat {
        public string Name = "";
        public float FleeDistance, HeadingChangeRate;
        public int Fear, Temper, Lawfulness, Sexiness;
        public float AttackStrength, DefendWeakness;
        public int Flags;
    }

    static PedStat PedStatOf(string[] p) => new() {
        Name = p[0], FleeDistance = F(p[1]), HeadingChangeRate = F(p[2]), Fear = I(p[3]), Temper = I(p[4]),
        Lawfulness = I(p[5]), Sexiness = I(p[6]), AttackStrength = F(p[7]), DefendWeakness = F(p[8]), Flags = I(p[9]),
    };

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_PedStats: line");
        return v;
    }

    static int I(string s) {
        if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_PedStats: line");
        return v;
    }
}

#endregion
