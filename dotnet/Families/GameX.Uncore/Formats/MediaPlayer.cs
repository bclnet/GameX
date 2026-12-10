using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace GameX.Uncore.Formats;

/// <summary>
/// Windows Media Player. The COM object is <c>WMPlayer.OCX</c>.
/// A renderer passes the control it hosts. With no control, this creates one.
/// Open writes the bytes to a temp file and sets <c>URL</c>.
/// </summary>
public sealed class MediaPlayer : IDisposable {
    public const string ProgId = "WMPlayer.OCX";
    public object Com { get; private set; }
    public string FilePath { get; private set; }
    readonly bool Own;

    public MediaPlayer(object com = null) {
        if (com != null) { Com = com; return; }
        var t = Type.GetTypeFromProgID(ProgId) ?? Type.GetTypeFromProgID(ProgId + ".7");
        if (t == null) throw new InvalidOperationException(ProgId);
        Com = Activator.CreateInstance(t) ?? throw new InvalidOperationException(ProgId);
        Own = true;
    }

    public void Open(Stream data, string extension) {
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (Com == null) throw new InvalidOperationException(ProgId);
        if (data.CanSeek) data.Position = 0;
        if (FilePath != null) try { File.Delete(FilePath); } catch { }
        var ext = Clean(extension);
        FilePath = Path.Combine(Path.GetTempPath(), "gamex-" + Guid.NewGuid().ToString("N") + ext);
        using (var w = File.Create(FilePath)) data.CopyTo(w);
        TrySet(Com, "uiMode", "full");
        TrySet(Com, "stretchToFit", true);
        try { TrySet(Get(Com, "settings"), "autoStart", false); } catch { }
        Set(Com, "URL", FilePath);
    }

    public void Play() => Call(Get(Com, "controls"), "play");
    public void Pause() => Call(Get(Com, "controls"), "pause");
    public void Stop() { try { Call(Get(Com, "controls"), "stop"); } catch { } }

    public void Dispose() {
        try { Stop(); } catch { }
        try { if (Com != null) Set(Com, "URL", ""); } catch { }
        if (Own && Com != null && Marshal.IsComObject(Com)) try { Marshal.FinalReleaseComObject(Com); } catch { }
        Com = null;
        if (FilePath != null) { try { File.Delete(FilePath); } catch { } FilePath = null; }
    }

    static string Clean(string extension) {
        if (string.IsNullOrEmpty(extension)) return ".bik";
        var e = extension[0] == '.' ? extension : "." + extension;
        for (var i = 1; i < e.Length; i++) if (!char.IsLetterOrDigit(e[i])) return ".bik";
        return e.ToLowerInvariant();
    }

    static object Get(object o, string name) => o.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, null);
    static void Set(object o, string name, object value) => o.GetType().InvokeMember(name, BindingFlags.SetProperty, null, o, new[] { value });
    static void TrySet(object o, string name, object value) { try { Set(o, name, value); } catch { } }
    static void Call(object o, string name) => o.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, o, null);
}
