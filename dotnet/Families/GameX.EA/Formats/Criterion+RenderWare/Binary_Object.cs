using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace GameX.EA.Formats.RenderWare;

// object.dat is text. A line whose first non-whitespace character is ; is a comment.
// The comment header names the columns. A comma is a separator, the same as whitespace.
// A line whose first non-whitespace character is * stops the file. A short data row throws.
// object.dat -> Binary_Object.Factory

#region Binary_Object

/// <summary>
/// Binary_Object
/// </summary>
public class Binary_Object : IHaveMetaInfo {
    public string[] Columns = [];
    public Object[] Objects = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Object: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Object Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Object: truncated");
        var columns = new List<string>();
        var objects = new List<Object>();
        var ended = false;
        var width = 0;
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            var word = line.TrimStart();
            if (word.Length == 0) continue;
            if (word[0] == ';') {
                if (width == 0) NoteColumn(word, columns);
                continue;
            }
            if (word[0] == '*') { ended = true; break; }
            if (width == 0) {
                if (!ColumnsReady(columns)) throw new FormatException("Binary_Object: line");
                width = columns.Count;
            }
            var tokens = line.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < width) throw new FormatException("Binary_Object: line");
            objects.Add(ObjectOf(tokens, width));
        }
        if (!ended) throw new FormatException("Binary_Object: truncated");
        return new Binary_Object { Columns = columns.ToArray(), Objects = objects.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Objects: {Objects.Length}") };
        if (Objects.Length != 0) {
            items.Add(new($"Object: {Objects[0].Name}"));
            items.Add(new($"Mass: {Objects[0].Mass.ToString(CultureInfo.InvariantCulture)}"));
        }
        items.Add(new($"Columns: {Columns.Length.ToString(CultureInfo.InvariantCulture)}"));
        return [new("Objects", items: items)];
    }

    public sealed class Object {
        public string Name = "";
        public float Mass, TurnMass, AirResistance, Elasticity, PercentSubmerged, UprootLimit, CollisionDamageMultiplier;
        public int CollisionDamageEffect, SpecialCollisionResponse, CameraAvoid;
        public float[] Further = [];
    }

    static Object ObjectOf(string[] p, int width) {
        var row = new Object { Name = p[0] };
        var further = new List<float>();
        for (var i = 1; i < p.Length; i++) {
            if (i < width && i <= 10) {
                switch (i) {
                    case 1: row.Mass = F(p[i]); break;
                    case 2: row.TurnMass = F(p[i]); break;
                    case 3: row.AirResistance = F(p[i]); break;
                    case 4: row.Elasticity = F(p[i]); break;
                    case 5: row.PercentSubmerged = F(p[i]); break;
                    case 6: row.UprootLimit = F(p[i]); break;
                    case 7: row.CollisionDamageMultiplier = F(p[i]); break;
                    case 8: row.CollisionDamageEffect = I(p[i]); break;
                    case 9: row.SpecialCollisionResponse = I(p[i]); break;
                    case 10: row.CameraAvoid = I(p[i]); break;
                }
            } else further.Add(F(p[i]));
        }
        row.Further = further.ToArray();
        return row;
    }

    static void NoteColumn(string word, List<string> columns) {
        var body = word.Length > 1 ? word[1..].TrimStart() : "";
        if (body.Length < 3 || body[0] != '(' || body[2] != ')') return;
        var letter = body[1];
        if (letter < 'A' || letter > 'Z') return;
        var index = letter - 'A';
        var rest = body.Length > 3 ? body[3..].Trim() : "";
        var cut = rest.IndexOf('[');
        if (cut >= 0) rest = rest[..cut].Trim();
        if (rest.Length == 0) throw new FormatException("Binary_Object: line");
        while (columns.Count <= index) columns.Add("");
        if (columns[index].Length == 0) columns[index] = rest;
    }

    static bool ColumnsReady(List<string> columns) {
        if (columns.Count == 0) return false;
        foreach (var column in columns)
            if (column.Length == 0) return false;
        return true;
    }

    static float F(string s) {
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Object: line");
        return v;
    }

    static int I(string s) {
        if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Binary_Object: line");
        return v;
    }
}

#endregion
