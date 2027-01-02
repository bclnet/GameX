using Godot;
using OpenX;
using System;
using System.Collections.Generic;

/// <summary>
/// Captures <see cref="GD.Print"/> / PrintErr onto the headset panel. Do not print from the callbacks.
/// </summary>
public partial class AppLog : Logger {
    const int Cap = 200;
    static readonly object Gate = new();
    static readonly List<string> Lines = [];
    static AppLog _this;
    static Action _changed;
    public static bool Open = true;

    public static void Attach() {
        if (_this != null) return;
        _this = new AppLog();
        OS.AddLogger(_this);
        Log.Func = m => {
            if (string.IsNullOrEmpty(m)) return;
            GD.Print(m);
            Console.WriteLine(m);
        };
    }

    public static void Listen(Action redraw) => _changed += redraw;

    public static void Unlisten(Action redraw) => _changed -= redraw;

    public static void Toggle() {
        Open = !Open; GD.Print(Open ? "OPEN" : "CLOSE");
        Callable.From(() => _changed?.Invoke()).CallDeferred();
    }

    public static string[] Snapshot() {
        lock (Gate) return [.. Lines];
    }

    public static string[] Overlay(int max) {
        lock (Gate) {
            var n = Math.Min(max, Lines.Count);
            if (n <= 0) return [];
            var start = Lines.Count - n;
            var a = new string[n];
            Lines.CopyTo(start, a, 0, n);
            return a;
        }
    }

    public override void _LogMessage(string message, bool error) => Add(message);

    public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces) {
        if (!string.IsNullOrEmpty(rationale)) Add(rationale);
        else if (!string.IsNullOrEmpty(code)) Add(code);
    }

    static void Add(string message) {
        if (string.IsNullOrEmpty(message)) return;
        lock (Gate) {
            foreach (var line in message.Replace("\r", "").Split('\n')) {
                if (line.Length == 0) continue;
                if (line.Contains("sync_action_sets") || line.Contains("active_sets.is_empty")) continue;
                Lines.Add(line);
            }
            while (Lines.Count > Cap) Lines.RemoveAt(0);
        }
        Callable.From(() => _changed?.Invoke()).CallDeferred();
    }
}
