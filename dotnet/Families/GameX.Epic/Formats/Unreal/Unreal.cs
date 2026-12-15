using GameX.Epic.Formats.Core;
using GameX;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GameX.Epic.Formats.Unreal;

/// <summary>
/// A .uasset or .umap. Name and export tables are read. A tagged property header is read when the span is inside the reader, including a sibling .uexp appended when the header size equals the .uasset length. Payloads are not decoded.
/// </summary>
public class Binary_UAsset(string message) : IHaveMetaInfo {
    public static async Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        r = await JoinUexp(r, f, s);
        return new Binary_UAsset(new UPackage(r, f.Path, s.Game).Describe());
    }

    // UE4 legacy summary, from the start of the file: tag, version, then the same fields Serialize4 reads up through the header size.
    static bool HeaderSizeEqualsLength(BinaryReader r) {
        var length = r.BaseStream.Length;
        try {
            if (length < 24 || length >= 1L << 31) return false;
            r.Seek(0);
            r.ReadUInt32();
            var version = r.ReadUInt32();
            if ((version & 0xFFFFF000) != 0xFFFFF000) return false;
            r.ReadInt32();
            r.ReadInt32();
            r.ReadInt32();
            var custom = r.ReadInt32();
            if (custom < 0 || custom > 4096) return false;
            if (r.Tell() + custom * 20L + 4 > length) return false;
            r.Skip(custom * 20L);
            return r.ReadInt32() == length;
        }
        finally { r.Seek(0); }
    }

    static async Task<byte[]> ReadUexp(Archive s, FileSource f) {
        if (s is not BinaryArchive arc || arc.FilesByPath == null || string.IsNullOrEmpty(f?.Path)) return null;
        var path = f.Path.Replace('\\', '/');
        var dot = path.LastIndexOf('.');
        if (dot <= 0) return null;
        var ext = path[dot..];
        if (!ext.Equals(".uasset", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".umap", StringComparison.OrdinalIgnoreCase)) return null;
        var sib = arc.FilesByPath[path[..dot] + ".uexp"].FirstOrDefault();
        if (sib == null) return null;
        var stream = await arc.ReadData(sib);
        if (stream == null) return null;
        using (stream) {
            stream.Position = 0;
            var extra = new byte[stream.Length];
            stream.Read(extra, 0, extra.Length);
            return extra;
        }
    }

    static async Task<BinaryReader> JoinUexp(BinaryReader r, FileSource f, Archive s) {
        if (!HeaderSizeEqualsLength(r)) return r;
        var length = r.BaseStream.Length;
        var extra = await ReadUexp(s, f);
        if (extra == null) return r;
        r.Seek(0);
        var head = r.ReadBytes((int)length);
        var joined = new byte[head.Length + extra.Length];
        Buffer.BlockCopy(head, 0, joined, 0, head.Length);
        Buffer.BlockCopy(extra, 0, joined, head.Length, extra.Length);
        return new BinaryReader(new MemoryStream(joined));
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = message }),
    ];
}

/// <summary>
/// A .uexp, .ubulk, .uptnl, or .ufont companion. The bytes are not a package.
/// </summary>
public class Binary_UBulk(long size) : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s)
        => Task.FromResult<object>(new Binary_UBulk(f.FileSize));

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = $"Unreal bulk\nbytes: {size}" }),
    ];
}
