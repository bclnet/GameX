using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GameX.EA.Formats.RenderWare;

// main.sc and debug.sc are Vice City mission script source, not compiled scm.
// A line whose first non-whitespace characters are // is a comment. Blank lines are skipped.
// Every other line is one statement: the first whitespace-separated token is the command,
// and the remainder of the line is the text. Unknown commands are kept. There is no end marker.

#region Binary_Sc

/// <summary>
/// Binary_Sc
/// </summary>
public class Binary_Sc : IHaveMetaInfo {
    public Statement[] Statements = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Sc: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_Sc Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_Sc: truncated");
        var statements = new List<Statement>();
        var chars = new char[data.Length];
        for (var i = 0; i < data.Length; i++) chars[i] = (char)data[i];
        foreach (var raw in new string(chars).Split('\n')) {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            var start = 0;
            while (start < line.Length && (line[start] == ' ' || line[start] == '\t')) start++;
            if (start == line.Length) continue;
            if (start + 1 < line.Length && line[start] == '/' && line[start + 1] == '/') continue;
            var end = start;
            while (end < line.Length && line[end] != ' ' && line[end] != '\t') end++;
            statements.Add(new Statement { Command = line[start..end], Text = line[end..].Trim() });
        }
        return new Binary_Sc { Statements = statements.ToArray() };
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Statements: {Statements.Length}") };
        if (Statements.Length != 0) {
            items.Add(new($"Command: {Statements[0].Command}"));
            items.Add(new($"Text: {Statements[0].Text}"));
        }
        return [new("Script", items: items)];
    }

    public sealed class Statement {
        public string Command = "";
        public string Text = "";
    }
}

#endregion
