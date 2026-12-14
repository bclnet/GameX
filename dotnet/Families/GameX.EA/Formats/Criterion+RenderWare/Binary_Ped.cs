using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace GameX.EA.Formats.RenderWare;

// ped.dat is a name and five floats: walk, run, sprint, flee, and heading.
// An indented line that starts with Threat or Avoid lists names. A ped with a bad number count throws.

#region Binary_Ped

/// <summary>
/// Binary_Ped
/// </summary>
public class Binary_Ped : IHaveMetaInfo {
    public Ped[] Peds = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Ped: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Ped Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Ped: truncated");
        var peds = new List<Ped>();
        Ped current = null;
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            if (line.Length == 0 || line[0] == '#') continue;
            var word = line.Trim();
            if (word.Length == 0) continue;
            var tokens = word.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (Is("Threat", tokens[0]) || Is("Avoid", tokens[0])) {
                if (current == null) throw new FormatException("Binary_Ped: line");
                if (Is("Threat", tokens[0])) current.Threat = tokens[1..];
                else current.Avoid = tokens[1..];
                continue;
            }
            if (tokens.Length != 6) throw new FormatException("Binary_Ped: line");
            current = PedOf(tokens);
            peds.Add(current);
        }
        return new Binary_Ped { Peds = peds.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Peds: {Peds.Length}") };
        if (Peds.Length != 0) {
            items.Add(new($"Ped: {Peds[0].Name}"));
            items.Add(new($"Walk: {Peds[0].Walk.ToString(CultureInfo.InvariantCulture)}"));
        }
        return [new("Peds", items: items)];
    }

    public sealed class Ped {
        public string Name = "";
        public float Walk, Run, Sprint, Flee, Heading;
        public string[] Threat = [];
        public string[] Avoid = [];
    }

    static Ped PedOf(string[] p) => new() {
        Name = p[0], Walk = F(p[1]), Run = F(p[2]), Sprint = F(p[3]), Flee = F(p[4]), Heading = F(p[5]),
    };

    static bool Is(string word, string token) => token.Equals(word, StringComparison.OrdinalIgnoreCase);

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Ped: line");
        return v;
    }
}

#endregion

// pedgrp.dat is 16 ped names separated by commas, then // and a zone name.
// A line whose first character is # is a comment. A line that is not 16 names throws.

#region Binary_PedGrp

/// <summary>
/// Binary_PedGrp
/// </summary>
public class Binary_PedGrp : IHaveMetaInfo {
    public Group[] Groups = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_PedGrp: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_PedGrp Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_PedGrp: truncated");
        var groups = new List<Group>();
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            if (line.Length == 0 || line[0] == '#') continue;
            var word = line.Trim();
            if (word.Length == 0) continue;
            var mark = word.IndexOf("//", StringComparison.Ordinal);
            if (mark < 0) throw new FormatException("Binary_PedGrp: line");
            var zone = word[(mark + 2)..].Trim();
            if (zone.Length == 0) throw new FormatException("Binary_PedGrp: line");
            var parts = word[..mark].Split(',');
            if (parts.Length != 16) throw new FormatException("Binary_PedGrp: line");
            for (var i = 0; i < parts.Length; i++) {
                parts[i] = parts[i].Trim();
                if (parts[i].Length == 0) throw new FormatException("Binary_PedGrp: line");
            }
            groups.Add(new Group { Zone = zone, Names = parts });
        }
        return new Binary_PedGrp { Groups = groups.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Groups: {Groups.Length}") };
        if (Groups.Length != 0) {
            items.Add(new($"Zone: {Groups[0].Zone}"));
            items.Add(new($"Ped: {Groups[0].Names[0]}"));
        }
        return [new("Groups", items: items)];
    }

    public sealed class Group {
        public string Zone = "";
        public string[] Names = [];
    }
}

#endregion
