using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GameX.EA.Formats.RenderWare;

// particle.cfg is whitespace-separated text. A line whose first non-whitespace character is ; is a comment.
// The header comment names the columns. ;the end stops the file.
// The reader is selected by the file name particle.cfg, not by the .cfg extension.

#region Binary_Particle

/// <summary>
/// Binary_Particle
/// </summary>
public class Binary_Particle : IHaveMetaInfo {
    public string[] Columns = [];
    public Particle[] Systems = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Particle: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Particle Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Particle: truncated");
        string[] columns = null;
        var systems = new List<Particle>();
        var ended = false;
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            var start = 0;
            while (start < line.Length && (line[start] == ' ' || line[start] == '\t')) start++;
            if (start == line.Length) continue;
            if (line[start] == ';') {
                var body = line[(start + 1)..].Trim();
                if (body.Equals("the end", StringComparison.OrdinalIgnoreCase)) { ended = true; break; }
                if (columns == null && Header(body, out var found)) columns = found;
                continue;
            }
            if (columns == null) throw new FormatException("Binary_Particle: line");
            var tokens = Tokens(line);
            if (tokens.Length == 0) continue;
            if (tokens.Length != columns.Length) throw new FormatException("Binary_Particle: line");
            systems.Add(new Particle { Name = tokens[NameAt(columns)], Values = tokens });
        }
        if (!ended) throw new FormatException("Binary_Particle: truncated");
        return new Binary_Particle { Columns = columns ?? [], Systems = systems.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> {
            new($"Systems: {Systems.Length}"),
            new($"Columns: {Columns.Length}"),
        };
        if (Systems.Length != 0) items.Add(new($"Particle: {Systems[0].Name}"));
        return [new("Particles", items: items)];
    }

    public sealed class Particle {
        public string Name = "";
        public string[] Values = [];
    }

    static bool Header(string body, out string[] columns) {
        columns = Tokens(body);
        if (columns.Length < 9) return false;
        foreach (var column in columns) if (!Ident(column)) return false;
        return Has(columns, "A") && Has(columns, "B") && Has(columns, "C") && Has(columns, "D")
            && Has(columns, "CV") && Has(columns, "B2") && Has(columns, "C2") && Has(columns, "D2") && Has(columns, "FT");
    }

    static bool Has(string[] columns, string name) {
        foreach (var column in columns)
            if (column.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static int NameAt(string[] columns) {
        for (var i = 0; i < columns.Length; i++)
            if (columns[i].Equals("A", StringComparison.OrdinalIgnoreCase)) return i;
        return 0;
    }

    static string[] Tokens(string line) => line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);

    static bool Ident(string s) {
        if (s.Length == 0 || !Letter(s[0])) return false;
        for (var i = 1; i < s.Length; i++)
            if (!Letter(s[i]) && (s[i] < '0' || s[i] > '9')) return false;
        return true;
    }

    static bool Letter(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
}

#endregion
