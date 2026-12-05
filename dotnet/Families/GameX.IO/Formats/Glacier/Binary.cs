using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace GameX.IO.Formats.Glacier;

// Glacier 2 header library. Magic BILH. A chunk names a resource id.
// The body is runtime/{folder}/{md5}.ext and is not read while listing.

#region Binary_IO

/// <summary>
/// Binary_IO
/// </summary>
public class Binary_IO : ArcBinary<Binary_IO> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        source.Files = Load(source, r);
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        var path = file.Tag as string;
        if (string.IsNullOrEmpty(path)) throw new FileNotFoundException("Binary_IO: missing");
        Stream stream = File.Exists(path) ? File.OpenRead(path) : source.Vfx?.Open(path, null);
        if (stream == null) throw new FileNotFoundException($"Binary_IO: {path}");
        return Task.FromResult(stream);
    }

    static List<FileSource> Load(BinaryArchive source, BinaryReader r) {
        var length = r.BaseStream.Length;
        if (length < 4) throw new FormatException("Binary_IO: bad magic");
        r.BaseStream.Position = 0;
        var magic = r.ReadBytes(4);
        if (magic.Length < 4 || magic[0] != (byte)'B' || magic[1] != (byte)'I' || magic[2] != (byte)'L' || magic[3] != (byte)'H')
            throw new FormatException(magic.Length < 4 ? "Binary_IO: bad magic" : $"Binary_IO: bad magic {BitConverter.ToUInt32(magic, 0):X8}");
        if (length < 24) throw new FormatException("Binary_IO: bad magic");
        var refSize = r.ReadUInt32();
        r.ReadUInt32();
        r.ReadUInt32();
        r.ReadUInt32();
        r.ReadUInt32();
        if (refSize > length) throw new FormatException("Binary_IO: bad magic");
        var table = 24L + refSize + 0x30;
        if (table < 0 || table + 4 > length) throw new FormatException("Binary_IO: bad magic");
        r.BaseStream.Position = table;
        var count = r.ReadInt32();
        if (count < 0) throw new FormatException("Binary_IO: bad magic");
        var rows = table + 4;
        var span = (long)count * 0x50;
        if (rows + span > length) throw new FormatException("Binary_IO: bad magic");
        var root = Runtime(source.BinPath);
        var files = new List<FileSource>(count);
        for (var i = 0; i < count; i++) {
            r.BaseStream.Position = rows + (long)i * 0x50 + 4;
            var at = r.BaseStream.Position + r.ReadUInt32();
            if (at < 4 || at > length) throw new FormatException("Binary_IO: bad magic");
            r.BaseStream.Position = at - 4;
            var len = r.ReadInt32();
            if (len < 1) throw new FormatException("Binary_IO: bad magic");
            var n = (long)len - 1;
            if (n > int.MaxValue || at + n > length) throw new FormatException("Binary_IO: bad magic");
            var name = Encoding.ASCII.GetString(r.ReadBytes((int)n));
            if (name.Length != n) throw new FormatException("Binary_IO: bad magic");
            var body = Body(root, source.BinPath, name);
            long size = File.Exists(body) ? new FileInfo(body).Length : 0;
            files.Add(new FileSource { Id = i, Path = name, FileSize = size, PackedSize = size, Tag = body });
        }
        return files;
    }

    static string Runtime(string binPath) {
        var dir = Path.GetDirectoryName(binPath);
        for (var d = dir; !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d))
            if (string.Equals(Path.GetFileName(d), "runtime", StringComparison.OrdinalIgnoreCase)) return d;
        return dir ?? "";
    }

    static string Body(string runtime, string binPath, string name) {
        var id = name.ToLowerInvariant();
        var dot = id.LastIndexOf('.');
        var colon = id.IndexOf(':');
        if (dot < 0 || colon < 0) return Path.Combine(Path.GetDirectoryName(binPath) ?? "", name);
        var ext = id.Substring(dot + 1);
        var q = id.IndexOf('?');
        var bracket = id.IndexOf(']');
        var folder = q >= 0 && colon < q ? id.Substring(colon + 1, q - colon - 1)
            : bracket > colon ? id.Substring(colon + 1, bracket - colon - 1)
            : "";
        var stem = id.Substring(0, dot + 1);
        var rel = folder.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        return Path.Combine(runtime, rel, Md5Hex(stem) + "." + ext);
    }

    static string Md5Hex(string text) {
        using var md5 = MD5.Create();
        return BitConverter.ToString(md5.ComputeHash(Encoding.ASCII.GetBytes(text))).Replace("-", "");
    }
}

#endregion
