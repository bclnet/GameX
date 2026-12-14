using GameX;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;

namespace GameX.EA.Formats.RenderWare;

// train.dat and train2.dat are comma-separated numbers. The first data line sets how many numbers a line has.
// An empty line is skipped. A line whose first non-whitespace character is ; is a comment.
// A line with a different count throws.

#region Binary_Train

/// <summary>
/// Binary_Train
/// </summary>
public class Binary_Train : IHaveMetaInfo {
    public int Numbers;
    public float[][] Lines = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Train: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Train Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Train: truncated");
        var lines = new List<float[]>();
        var numbers = 0;
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            var word = line.Trim();
            if (word.Length == 0 || word[0] == ';') continue;
            var tokens = new List<string>();
            foreach (var part in word.Split(',')) {
                var token = part.Trim();
                if (token.Length != 0) tokens.Add(token);
            }
            if (tokens.Count == 0) continue;
            if (numbers == 0) numbers = tokens.Count;
            else if (tokens.Count != numbers) throw new FormatException("Binary_Train: line");
            var values = new float[tokens.Count];
            for (var j = 0; j < tokens.Count; j++) values[j] = F(tokens[j]);
            lines.Add(values);
        }
        return new Binary_Train { Numbers = numbers, Lines = lines.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Lines: {Lines.Length}"), new($"Numbers: {Numbers}") };
        if (Lines.Length != 0 && Numbers != 0) items.Add(new($"X: {Lines[0][0].ToString(CultureInfo.InvariantCulture)}"));
        return [new("Train", items: items)];
    }

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Train: line");
        return v;
    }
}

#endregion

// flight.dat, flight2.dat, flight3.dat, and spath0.dat start with an integer count.
// Each following line is three floats, x y z. The stored points must match that count.

#region Binary_Path

/// <summary>
/// Binary_Path
/// </summary>
public class Binary_Path : IHaveMetaInfo {
    public Vector3[] Points = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Path: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Path Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Path: truncated");
        var points = new List<Vector3>();
        var count = -1;
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            var word = line.Trim();
            if (word.Length == 0) continue;
            if (count < 0) {
                var header = word.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                if (header.Length != 1) throw new FormatException("Binary_Path: line");
                count = I(header[0]);
                continue;
            }
            var tokens = word.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length != 3) throw new FormatException("Binary_Path: line");
            points.Add(new Vector3(F(tokens[0]), F(tokens[1]), F(tokens[2])));
        }
        if (count < 0 || points.Count != count) throw new FormatException("Binary_Path: truncated");
        return new Binary_Path { Points = points.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Points: {Points.Length}") };
        if (Points.Length != 0) items.Add(new($"Point: {Points[0].X.ToString(CultureInfo.InvariantCulture)} {Points[0].Y.ToString(CultureInfo.InvariantCulture)} {Points[0].Z.ToString(CultureInfo.InvariantCulture)}"));
        return [new("Path", items: items)];
    }

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Path: line");
        return v;
    }

    static int I(string s) {
        if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Path: line");
        return v;
    }
}

#endregion
