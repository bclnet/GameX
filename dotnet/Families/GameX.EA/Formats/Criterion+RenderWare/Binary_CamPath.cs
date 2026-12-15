using GameX;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace GameX.EA.Formats.RenderWare;

// A cuts.img .dat is the camera path CCamera::LoadPathSplines reads. The text ends at the first 0 byte.
// The file is four semicolon-terminated splines and a closing semicolon: field of view, up angle, camera source, and camera front.
// A spline is an integer frame count, then key lines, then a semicolon.
// A key is a time with an f suffix, then three comma-separated values on the first two splines or nine on the last two, and a trailing comma.
// The number of key lines is the frame count, or one more.

#region Binary_CamPath

/// <summary>
/// Binary_CamPath
/// </summary>
public class Binary_CamPath : IHaveMetaInfo {
    public CamSpline Fov = new(), Up = new(), Source = new(), Front = new();

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_CamPath: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_CamPath Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_CamPath: truncated");
        var rows = Rows(data);
        var i = 0;
        var path = new Binary_CamPath {
            Fov = Take(rows, ref i, 3), Up = Take(rows, ref i, 3), Source = Take(rows, ref i, 9), Front = Take(rows, ref i, 9),
        };
        var close = At(rows, ref i);
        if (close == null) throw new FormatException("Binary_CamPath: truncated");
        if (close != ";") throw new FormatException("Binary_CamPath: line");
        if (At(rows, ref i) != null) throw new FormatException("Binary_CamPath: line");
        return path;
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> {
            new($"Fov: {Fov.Frames}"), new($"Up: {Up.Frames}"), new($"Source: {Source.Frames}"), new($"Front: {Front.Frames}"),
        };
        if (Fov.Keys.Length != 0) {
            items.Add(new($"Time: {Fov.Keys[0].Time.ToString(CultureInfo.InvariantCulture)}"));
            items.Add(new($"Lane: {Fov.Keys[0].Values[0].ToString(CultureInfo.InvariantCulture)}"));
        }
        return [new("CamPath", items: items)];
    }

    public sealed class CamSpline {
        public int Frames;
        public CamKey[] Keys = [];
    }

    public sealed class CamKey {
        public float Time;
        public float[] Values = [];
    }

    static CamSpline Take(List<string> rows, ref int i, int width) {
        var head = At(rows, ref i);
        if (head == null) throw new FormatException("Binary_CamPath: truncated");
        if (!Count(head, out var frames)) throw new FormatException("Binary_CamPath: line");
        var keys = new List<CamKey>();
        while (true) {
            var line = At(rows, ref i);
            if (line == null) throw new FormatException("Binary_CamPath: truncated");
            if (line == ";") break;
            keys.Add(Key(line, width));
        }
        if (keys.Count != frames && keys.Count != frames + 1) throw new FormatException("Binary_CamPath: line");
        return new CamSpline { Frames = frames, Keys = keys.ToArray() };
    }

    static string At(List<string> rows, ref int i) {
        if (i >= rows.Count) return null;
        return rows[i++];
    }

    static List<string> Rows(byte[] data) {
        var n = data.Length;
        for (var i = 0; i < data.Length; i++) if (data[i] == 0) { n = i; break; }
        var chars = new char[n];
        for (var i = 0; i < n; i++) chars[i] = (char)data[i];
        var rows = new List<string>();
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            var word = line.Trim();
            if (word.Length != 0) rows.Add(word);
        }
        return rows;
    }

    static CamKey Key(string line, int width) {
        if (line.Length < 2 || line[^1] != ',') throw new FormatException("Binary_CamPath: line");
        var parts = line[..^1].Split(',');
        if (parts.Length != width + 1) throw new FormatException("Binary_CamPath: line");
        var token = parts[0];
        if (token.Length < 2 || token[^1] != 'f') throw new FormatException("Binary_CamPath: line");
        var values = new float[width];
        for (var j = 0; j < width; j++) values[j] = F(parts[j + 1]);
        return new CamKey { Time = F(token[..^1]), Values = values };
    }

    static bool Count(string line, out int frames) {
        frames = 0;
        if (line.Length < 2 || line[^1] != ',') return false;
        var body = line[..^1];
        for (var i = 0; i < body.Length; i++) if (body[i] < '0' || body[i] > '9') return false;
        return int.TryParse(body, NumberStyles.None, CultureInfo.InvariantCulture, out frames);
    }

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_CamPath: line");
        return v;
    }
}

#endregion
