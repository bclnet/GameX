using GameX.Uncore.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace GameX.Embracer.Formats;

// A PK local header (0x04034B50) rewinds into Binary_Zip. Any other magic throws. MDK2 HD is ustar (Binary_Tar).

#region Binary_Dat

/// <summary>
/// Binary_Dat
/// </summary>
public class Binary_Dat : ArcBinary<Binary_Dat> {
    const uint ZipMagic = 0x04034B50;

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        if (r.BaseStream.Length < 4) throw new FormatException("Binary_Dat: no sample");
        var magic = r.ReadUInt32();
        if (magic == ZipMagic) {
            r.BaseStream.Position = 0;
            return Binary_Zip.GetArcBinary(source.Game).Read(source, r, tag);
        }
        throw new FormatException($"Binary_Dat: unknown magic {magic:X8}");
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        return Binary_Zip.GetArcBinary(source.Game).ReadData(source, r, file, option);
    }
}

#endregion

// POSIX ustar. MDK2 HD ships mdk2.tar. Each record is a 512-byte header.
// The name is ASCII at 0. A prefix at 345 is joined with a slash. The size is ASCII octal at 124.
// The payload follows, padded to 512. Type '0' is a file. A zero block ends the archive.

#region Binary_Tar

/// <summary>
/// Binary_Tar
/// </summary>
public class Binary_Tar : ArcBinary<Binary_Tar> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var length = r.BaseStream.Length;
        if (length < 512) throw new FormatException("Binary_Tar: no sample");
        var files = new List<FileSource>();
        var pos = 0L;
        while (pos + 512 <= length) {
            r.BaseStream.Position = pos;
            var header = r.ReadBytes(512);
            if (IsZero(header)) break;
            if (Encoding.ASCII.GetString(header, 257, 5) != "ustar") throw new FormatException($"Binary_Tar: unknown magic {BitConverter.ToUInt32(header, 257):X8}");
            var size = Octal(header);
            var data = pos + 512;
            var type = header[156];
            if (type == (byte)'0' || type == 0) {
                var name = NameOf(header);
                if (name.Length != 0) files.Add(new FileSource { Path = name, Offset = data, FileSize = size });
            }
            pos = data + ((size + 511) & ~511);
        }
        source.Files = files;
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        r.BaseStream.Position = file.Offset;
        return Task.FromResult<Stream>(new MemoryStream(r.ReadBytes((int)file.FileSize)));
    }

    static bool IsZero(byte[] header) {
        for (var i = 0; i < header.Length; i++) if (header[i] != 0) return false;
        return true;
    }

    static long Octal(byte[] header) {
        var s = Encoding.ASCII.GetString(header, 124, 12).Trim('\0', ' ');
        if (s.Length == 0) return 0;
        try { return Convert.ToInt64(s, 8); }
        catch (FormatException) { throw new FormatException($"Binary_Tar: unknown magic {BitConverter.ToUInt32(header, 124):X8}"); }
    }

    static string NameOf(byte[] header) {
        var prefix = CString(header, 345, 155);
        var name = CString(header, 0, 100);
        return prefix.Length == 0 ? name : prefix + "/" + name;
    }

    static string CString(byte[] rec, int start, int max) {
        var n = 0;
        while (n < max && rec[start + n] != 0) n++;
        return Encoding.ASCII.GetString(rec, start, n);
    }
}

#endregion

// GOB and LMP from jbgda GobExtractor / Lmp. Dark Alliance stores the name in the 0x40 LMP row.
// Snowblind is not a Beamdog engine, so GetArcBinary does not select this reader.
// The other Snowblind games store a name offset in a 0x0C row. DA2 is not its own jbgda game, so the inline row is tried first. No 2022 PC sample was on disk.

#region Binary_Da2

/// <summary>
/// Binary_Da2
/// </summary>
public class Binary_Da2 : ArcBinary<Binary_Da2> {
    const int GobStride = 0x28;
    const int LmpDaStride = 0x40;
    const int LmpRefStride = 0x0C;
    const int MaxFiles = 100000;

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        if (r.BaseStream.Length < 4) throw new FormatException("Binary_Da2: no sample");
        var ext = Path.GetExtension(source.BinPath).ToLowerInvariant();
        var files = new List<FileSource>();
        if (ext == ".gob") ReadGob(r, files);
        else if (ext == ".lmp") ReadLmp(r, files);
        else throw new FormatException($"Binary_Da2: unknown magic {r.ReadUInt32():X8}");
        source.Files = files;
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        r.BaseStream.Position = file.Offset;
        return Task.FromResult<Stream>(new MemoryStream(r.ReadBytes((int)file.FileSize)));
    }

    static void ReadGob(BinaryReader r, List<FileSource> files) {
        var length = r.BaseStream.Length;
        var pos = 0L;
        var rows = new List<(string name, long offset, long size)>();
        while (pos + GobStride <= length) {
            r.BaseStream.Position = pos;
            var rec = r.ReadBytes(GobStride);
            var name = CString(rec, 0, 0x20);
            if (name.Length == 0) break;
            if (rec[0] < 0x20 || rec[0] > 0x7E) throw new FormatException($"Binary_Da2: unknown magic {BitConverter.ToUInt32(rec, 0):X8}");
            var offset = BitConverter.ToUInt32(rec, 0x20);
            var sizeField = BitConverter.ToUInt32(rec, 0x24);
            rows.Add((name.Replace('\\', '/'), offset, sizeField));
            pos += GobStride;
        }
        for (var i = 0; i < rows.Count; i++) {
            var (name, offset, sizeField) = rows[i];
            long size = sizeField > 0 && offset + sizeField <= length ? sizeField : (i + 1 < rows.Count ? rows[i + 1].offset : length) - offset;
            if (size < 0 || offset + size > length) throw new FormatException("Binary_Da2: bad gob entry");
            files.Add(new FileSource { Path = name, Offset = offset, FileSize = size });
        }
    }

    static void ReadLmp(BinaryReader r, List<FileSource> files) {
        var length = r.BaseStream.Length;
        r.BaseStream.Position = 0;
        var count = r.ReadUInt32();
        if (count == 0) return;
        if (count > MaxFiles) throw new FormatException($"Binary_Da2: unknown magic {count:X8}");
        if (TryDa(r, length, count, files)) return;
        files.Clear();
        if (TryRef(r, length, count, files)) return;
        throw new FormatException($"Binary_Da2: unknown magic {count:X8}");
    }

    static bool TryDa(BinaryReader r, long length, uint count, List<FileSource> files) {
        var header = 4L;
        if (header + count * LmpDaStride > length) return false;
        for (var i = 0; i < count; i++) {
            r.BaseStream.Position = header;
            var rec = r.ReadBytes(LmpDaStride);
            if (!HasCString(rec, 0, 0x38)) return false;
            var name = CString(rec, 0, 0x38).Replace('\\', '/');
            var offset = BitConverter.ToUInt32(rec, 0x38);
            var size = BitConverter.ToUInt32(rec, 0x3C);
            if (name.Length == 0 || offset + (long)size > length) return false;
            files.Add(new FileSource { Path = name, Offset = offset, FileSize = size });
            header += LmpDaStride;
        }
        return true;
    }

    static bool TryRef(BinaryReader r, long length, uint count, List<FileSource> files) {
        var header = 4L;
        if (header + count * LmpRefStride > length) return false;
        var rows = new List<(uint str, uint offset, uint size)>();
        for (var i = 0; i < count; i++) {
            r.BaseStream.Position = header;
            var str = r.ReadUInt32();
            var offset = r.ReadUInt32();
            var size = r.ReadUInt32();
            if (str >= length || offset + (long)size > length) return false;
            rows.Add((str, offset, size));
            header += LmpRefStride;
        }
        foreach (var (str, offset, size) in rows) {
            r.BaseStream.Position = str;
            var name = ReadCString(r, (int)(length - str)).Replace('\\', '/');
            if (name.Length == 0) return false;
            files.Add(new FileSource { Path = name, Offset = offset, FileSize = size });
        }
        return true;
    }

    static bool HasCString(byte[] rec, int start, int max) {
        for (var i = 0; i < max; i++) {
            var b = rec[start + i];
            if (b == 0) return true;
            if (b < 0x20 || b > 0x7E) return false;
        }
        return false;
    }

    static string CString(byte[] rec, int start, int max) {
        var n = 0;
        while (n < max && rec[start + n] != 0) n++;
        return Encoding.ASCII.GetString(rec, start, n);
    }

    static string ReadCString(BinaryReader r, int max) {
        var bytes = new List<byte>();
        for (var i = 0; i < max; i++) {
            var b = r.ReadByte();
            if (b == 0) break;
            bytes.Add(b);
        }
        return Encoding.ASCII.GetString(bytes.ToArray());
    }
}

#endregion

// Electron asar. A size pickle stores 4, then the header pickle size. That pickle is a string of header JSON.
// File bytes start at 8 + that size. A file's offset is inside the payload. Directories nest under "files".
// Unpacked entries and links are not in the archive.

#region Binary_Asar

/// <summary>
/// Binary_Asar
/// </summary>
public class Binary_Asar : ArcBinary<Binary_Asar> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        if (r.BaseStream.Length < 8) throw new FormatException("Binary_Asar: no sample");
        var pickle = r.ReadUInt32();
        if (pickle != 4) throw new FormatException($"Binary_Asar: unknown magic {pickle:X8}");
        var headerSize = r.ReadUInt32();
        var payload = r.ReadUInt32();
        var jsonLen = r.ReadUInt32();
        if (payload < 4 || 8L + jsonLen > headerSize) throw new FormatException($"Binary_Asar: unknown magic {headerSize:X8}");
        var json = Encoding.UTF8.GetString(r.ReadBytes((int)jsonLen));
        var files = new List<FileSource>();
        using (var doc = JsonDocument.Parse(json)) {
            if (!doc.RootElement.TryGetProperty("files", out var root) || root.ValueKind != JsonValueKind.Object) throw new FormatException("Binary_Asar: unknown magic");
            Walk(root, "", 8L + headerSize, files);
        }
        source.Files = files;
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        r.BaseStream.Position = file.Offset;
        return Task.FromResult<Stream>(new MemoryStream(r.ReadBytes((int)file.FileSize)));
    }

    static void Walk(JsonElement dir, string prefix, long data, List<FileSource> files) {
        foreach (var prop in dir.EnumerateObject()) {
            var path = prefix.Length == 0 ? prop.Name : prefix + "/" + prop.Name;
            var node = prop.Value;
            if (node.TryGetProperty("files", out var nested) && nested.ValueKind == JsonValueKind.Object) {
                Walk(nested, path, data, files);
                continue;
            }
            if (node.TryGetProperty("unpacked", out var unpacked) && unpacked.ValueKind == JsonValueKind.True) continue;
            if (node.TryGetProperty("link", out _)) continue;
            if (!node.TryGetProperty("size", out var sizeEl) || !node.TryGetProperty("offset", out var offEl)) continue;
            var size = sizeEl.GetInt64();
            var offset = offEl.ValueKind == JsonValueKind.String ? long.Parse(offEl.GetString()) : offEl.GetInt64();
            files.Add(new FileSource { Path = path, Offset = data + offset, FileSize = size });
        }
    }
}

#endregion

#region Binary_Mod

/// <summary>
/// MDK2 model. Version 2002 or 2102, kind 82. A material is 140 bytes.
/// A vertex is 40 bytes, position at 0 and uv at 28. Indices are uint16.
/// </summary>
public class Binary_Mod : IHaveMetaInfo {
    public const int Kind = 82;
    public readonly int Version;
    public readonly string[] Materials;
    public readonly string[] Textures;
    public readonly Vector3[] Positions;
    public readonly Vector2[] UVs;
    public readonly int[] Indices;
    public readonly (int Start, int Count)[] Ranges;

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var mod = new Binary_Mod(r);
        mod.FixTexturePaths(s);
        return Task.FromResult<object>(mod);
    }

    public Binary_Mod(BinaryReader r) {
        var len = r.BaseStream.Length;
        Version = r.ReadInt32();
        var kind = r.ReadInt32();
        if ((Version != 2002 && Version != 2102) || kind != Kind) throw new FormatException($"Binary_Mod: version {Version} kind {kind}");
        for (var i = 0; i < 5; i++) _ = r.ReadInt32();
        var nMat = r.ReadInt32();
        var nVert = r.ReadInt32();
        var nIdx = r.ReadInt32();
        for (var i = 0; i < 4; i++) _ = r.ReadInt32();
        var offs = new int[12];
        for (var i = 0; i < 12; i++) offs[i] = r.ReadInt32();
        if (nMat < 0 || nVert < 0 || nIdx < 0) throw new FormatException("Binary_Mod: truncated");
        void Need(long at, long n) { if (n == 0) return; if (at < 0 || at + n > len) throw new FormatException("Binary_Mod: truncated"); }
        Need(offs[0], 140L * nMat);
        Need(offs[6], 40L * nVert);
        Need(offs[7], 2L * nIdx);

        Materials = new string[nMat];
        Textures = new string[nMat];
        var counts = new int[nMat];
        if (nMat > 0) {
            r.Seek(offs[0]);
            for (var i = 0; i < nMat; i++) {
                var rec = r.ReadBytes(140);
                if (rec.Length != 140) throw new FormatException("Binary_Mod: truncated");
                Materials[i] = CString(rec);
                Textures[i] = Materials[i].Length > 0 ? Materials[i] + ".dds" : "";
                counts[i] = BitConverter.ToUInt16(rec, 120);
            }
        }
        Positions = new Vector3[nVert];
        UVs = new Vector2[nVert];
        if (nVert > 0) {
            r.Seek(offs[6]);
            for (var i = 0; i < nVert; i++) {
                var x = r.ReadSingle();
                var y = r.ReadSingle();
                var z = r.ReadSingle();
                _ = r.ReadBytes(16);
                var u = r.ReadSingle();
                var v = r.ReadSingle();
                _ = r.ReadBytes(4);
                Positions[i] = new Vector3(x, y, z);
                UVs[i] = new Vector2(u, v);
            }
        }
        Indices = new int[nIdx];
        if (nIdx > 0) {
            r.Seek(offs[7]);
            for (var i = 0; i < nIdx; i++) {
                var ix = r.ReadUInt16();
                if (ix >= nVert) throw new FormatException("Binary_Mod: index");
                Indices[i] = ix;
            }
        }
        var sum = 0;
        foreach (var c in counts) sum += c;
        if (nMat > 0 && sum == nIdx) {
            Ranges = new (int Start, int Count)[nMat];
            var cursor = 0;
            for (var i = 0; i < nMat; i++) { Ranges[i] = (cursor, counts[i]); cursor += counts[i]; }
        }
        else Ranges = nIdx > 0 ? [(0, nIdx)] : [];
    }

    public void FixTexturePaths(Archive source) {
        if (source == null || Materials == null) return;
        var arcName = source.Name;
        for (var i = 0; i < Materials.Length; i++) {
            var stem = Materials[i] ?? "";
            string hit = null;
            if (stem.Length > 0)
                foreach (var candidate in Candidates(stem))
                    if (source.Contains(candidate)) { hit = candidate; break; }
            Textures[i] = hit != null && !string.IsNullOrEmpty(arcName) ? arcName + ":" + hit : hit ?? (stem.Length > 0 ? stem + ".dds" : "");
        }
    }

    static IEnumerable<string> Candidates(string stem) {
        yield return stem + ".dds";
        var lower = stem.ToLowerInvariant();
        if (!string.Equals(stem, lower, StringComparison.Ordinal)) yield return lower + ".dds";
        yield return lower + "_d.dds";
        yield return lower + ".png";
    }

    static string CString(byte[] rec) {
        var n = 0;
        while (n < rec.Length && n < 40 && rec[n] != 0) n++;
        return Encoding.ASCII.GetString(rec, 0, n);
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Object", Name = file != null ? Path.GetFileNameWithoutExtension(file.Path) : "mod", Value = this }),
        new("Binary_Mod", items: [
            new($"Version: {Version}"),
            new($"Vertices: {Positions.Length}"),
            new($"Triangles: {Indices.Length / 3}"),
            new($"Materials: {Materials.Length}"),
        ]),
    ];
}

#endregion
