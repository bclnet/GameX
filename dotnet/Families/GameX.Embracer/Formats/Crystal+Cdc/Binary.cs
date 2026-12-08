using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Embracer.Formats.Cdc;

// https://cdcengine.re/docs/files/bigfile and https://cdcengine.re/docs/files/tiger
// Legend and later store a sector, position = offset << 11. Legend and Anniversary split on 0x9600000.
// Underworld and later split on 0x7FF00000. A 0 alignment in the Deus Ex header uses that later value.
// Soul Reaver 2 and Defiance store a byte position in the one file. The uint16 pad may be nonzero.
// Tiger magic is TAFS. This Temple of Osiris install is version 4, so the version field picks the entry.
// Names are hashes. A repeated hash is another specialisation. compressedLength > 0 is zlib and is not decoded.

#region Binary_Bigfile

/// <summary>
/// Binary_Bigfile
/// </summary>
public class Binary_Bigfile : ArcBinary<Binary_Bigfile> {
    const long LegendAlign = 0x9600000;
    const long LaterAlign = 0x7FF00000;

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var length = r.BaseStream.Length;
        if (length < 4) throw new FormatException("Binary_Bigfile: unknown magic");
        var ext = Path.GetExtension(source.BinPath).ToLowerInvariant();
        if (length >= 68) {
            var head = r.ReadBytes(68);
            if (head.Length != 68) throw new FormatException("Binary_Bigfile: truncated");
            if (Deus(head)) {
                ReadDeus(source, r, length, BinaryPrimitives.ReadUInt32LittleEndian(head));
                return Task.CompletedTask;
            }
            r.BaseStream.Position = 0;
        }
        if (ext == ".dat") ReadSr2(source, r, length);
        else ReadLegend(source, r, length);
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default)
        => CdcParts.ReadData(source, file, "Binary_Bigfile");

    static void ReadLegend(BinaryArchive source, BinaryReader r, long length) {
        var count = r.ReadUInt32();
        if (count == 0 || count > 5_000_000) throw new FormatException($"Binary_Bigfile: unknown magic {count:X8}");
        var index = 4L + count * 20L;
        if (index > length || count * 16L > int.MaxValue) throw new FormatException($"Binary_Bigfile: unknown magic {count:X8}");
        var hashes = ReadU32(r, (int)count);
        var raw = ReadExact(r, (int)count * 16);
        var align = source.Game.Id is "TR:L" or "TR:A" ? LegendAlign : LaterAlign;
        var files = new List<FileSource>((int)count);
        var seen = new HashSet<string>();
        for (var i = 0; i < count; i++) {
            var o = i * 16;
            var size = U32(raw, o);
            var offset = U32(raw, o + 4);
            var spec = U32(raw, o + 8);
            var compressed = I32(raw, o + 12);
            Add(source, files, seen, i, $"{hashes[i]:X8}.{spec:X8}", hashes[i], size, (long)offset << 11, align, compressed > 0 ? compressed : 0);
        }
        source.Files = files;
    }

    static void ReadDeus(BinaryArchive source, BinaryReader r, long length, uint headerAlign) {
        var count = r.ReadUInt32();
        if (count == 0 || count > 5_000_000) throw new FormatException($"Binary_Bigfile: unknown magic {count:X8}");
        var index = 72L + count * 20L;
        if (index > length || count * 16L > int.MaxValue) throw new FormatException($"Binary_Bigfile: unknown magic {count:X8}");
        var hashes = ReadU32(r, (int)count);
        var raw = ReadExact(r, (int)count * 16);
        var align = headerAlign == 0 ? LaterAlign : headerAlign;
        var files = new List<FileSource>((int)count);
        var seen = new HashSet<string>();
        for (var i = 0; i < count; i++) {
            var o = i * 16;
            Add(source, files, seen, i, $"{hashes[i]:X8}.{U32(raw, o + 8):X8}", hashes[i], U32(raw, o), (long)U32(raw, o + 4) << 11, align, I32(raw, o + 12) > 0 ? I32(raw, o + 12) : 0);
        }
        source.Files = files;
    }

    static void ReadSr2(BinaryArchive source, BinaryReader r, long length) {
        var num = (int)r.ReadUInt16();
        r.ReadUInt16();
        if (num == 0 || num > 500_000) throw new FormatException($"Binary_Bigfile: unknown magic {num:X4}");
        var index = 4L + num * 16L;
        if (index > length) throw new FormatException($"Binary_Bigfile: unknown magic {num:X4}");
        var hashes = ReadU32(r, num);
        var raw = ReadExact(r, num * 12);
        uint pos0 = 0, span0 = 0;
        var seenBody = false;
        for (var i = 0; i < num && !seenBody; i++) {
            var size = U32(raw, i * 12);
            var compressed = U32(raw, i * 12 + 8);
            if (size == 0 && compressed == 0) continue;
            pos0 = U32(raw, i * 12 + 4);
            span0 = compressed > 0 ? compressed : size;
            seenBody = true;
        }
        if (seenBody && (pos0 < index || pos0 > length || span0 > length)) throw new FormatException($"Binary_Bigfile: unknown magic {num:X4}");
        var part = Path.GetFileName(source.BinPath);
        var files = new List<FileSource>(num);
        var seen = new HashSet<string>();
        for (var i = 0; i < num; i++) {
            var size = U32(raw, i * 12);
            var pos = U32(raw, i * 12 + 4);
            var compressed = U32(raw, i * 12 + 8);
            var name = $"{hashes[i]:X8}";
            if (!seen.Add(name)) name = $"{name}~{i}";
            var packed = compressed > 0 ? compressed : size;
            files.Add(new FileSource {
                Id = i,
                Path = name,
                Offset = pos,
                FileSize = size,
                PackedSize = packed,
                Compressed = compressed > 0 ? 1 : 0,
                Hash = hashes[i],
                Tag = part,
            });
        }
        source.Files = files;
    }

    static bool Deus(byte[] head) {
        var n = 0;
        while (n < 64 && head[4 + n] != 0) n++;
        if (n < 4) return false;
        for (var i = 0; i < n; i++) if (head[4 + i] < 0x20 || head[4 + i] > 0x7E) return false;
        for (var i = n; i < 64; i++) if (head[4 + i] != 0) return false;
        return true;
    }

    static void Add(BinaryArchive source, List<FileSource> files, HashSet<string> seen, int i, string name, uint hash, uint size, long pos, long align, int compressed) {
        if (!seen.Add(name)) name = $"{name}~{i}";
        var part = pos / align;
        if (part < 0 || part > 9999) throw new FormatException("Binary_Bigfile: truncated");
        var packed = compressed > 0 ? (long)compressed : size;
        files.Add(new FileSource {
            Id = i,
            Path = name,
            Offset = pos % align,
            FileSize = size,
            PackedSize = packed,
            Compressed = compressed > 0 ? 1 : 0,
            Hash = hash,
            Tag = CdcParts.PartFile(source.BinPath, (int)part),
        });
    }

    static uint[] ReadU32(BinaryReader r, int count) {
        var raw = ReadExact(r, count * 4);
        var values = new uint[count];
        for (var i = 0; i < count; i++) values[i] = U32(raw, i * 4);
        return values;
    }

    static byte[] ReadExact(BinaryReader r, int n) {
        var buf = r.ReadBytes(n);
        if (buf.Length != n) throw new FormatException("Binary_Bigfile: truncated");
        return buf;
    }

    static uint U32(byte[] b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o));
    static int I32(byte[] b, int o) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o));
}

#endregion

#region Binary_Tiger

/// <summary>
/// Binary_Tiger
/// </summary>
public class Binary_Tiger : ArcBinary<Binary_Tiger> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var length = r.BaseStream.Length;
        if (length < 20) throw new FormatException("Binary_Tiger: unknown magic");
        var magic = r.ReadUInt32();
        if (magic != 0x53464154) throw new FormatException($"Binary_Tiger: unknown magic {magic:X8}");
        var ver = r.ReadUInt32();
        r.ReadUInt32();
        var count = r.ReadUInt32();
        r.ReadUInt32();
        if (ver == 5) r.ReadUInt32();
        else if (ver != 3 && ver != 4) throw new FormatException($"Binary_Tiger: unknown magic {ver:X8}");
        if (r.ReadBytes(32).Length != 32) throw new FormatException("Binary_Tiger: truncated");
        var esize = ver == 3 ? 16 : ver == 4 ? 24 : 32;
        if (count == 0 || count > 5_000_000) throw new FormatException($"Binary_Tiger: unknown magic {count:X8}");
        if (r.BaseStream.Position + (long)count * esize > length || (long)count * esize > int.MaxValue) throw new FormatException($"Binary_Tiger: unknown magic {count:X8}");
        var raw = r.ReadBytes((int)count * esize);
        if (raw.Length != (int)count * esize) throw new FormatException("Binary_Tiger: truncated");
        var files = new List<FileSource>((int)count);
        var seen = new HashSet<string>();
        for (var i = 0; i < count; i++) {
            var o = i * esize;
            ulong hash, spec, packed;
            uint size;
            if (ver == 3) {
                hash = U32(raw, o);
                spec = U32(raw, o + 4);
                size = U32(raw, o + 8);
                packed = U32(raw, o + 12);
            }
            else if (ver == 4) {
                hash = U32(raw, o);
                spec = U32(raw, o + 4);
                size = U32(raw, o + 8);
                packed = U64(raw, o + 16);
            }
            else {
                hash = U64(raw, o);
                spec = U64(raw, o + 8);
                size = U32(raw, o + 16);
                packed = U64(raw, o + 24);
            }
            var big = ver == 3 ? (int)(packed & 0xF) : (int)(packed & 0xFFFF);
            var off = ver == 3 ? (long)(packed & 0xFFFFF800) : (long)((packed >> 32) & 0xFFFFFFFF);
            var name = ver == 5 ? $"{hash:X16}.{spec:X16}" : $"{hash:X8}.{spec:X8}";
            if (!seen.Add(name)) name = $"{name}~{i}";
            files.Add(new FileSource {
                Id = i,
                Path = name,
                Offset = off,
                FileSize = size,
                PackedSize = size,
                Hash = hash,
                Tag = CdcParts.PartFile(source.BinPath, big),
            });
        }
        source.Files = files;
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default)
        => CdcParts.ReadData(source, file, "Binary_Tiger");

    static uint U32(byte[] b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o));
    static ulong U64(byte[] b, int o) => BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan(o));
}

#endregion

static class CdcParts {
    public static string PartFile(string indexPath, int part) {
        var file = Path.GetFileName(indexPath);
        var tiger = file.EndsWith(".tiger", StringComparison.OrdinalIgnoreCase);
        var body = tiger ? file[..^6] : file;
        var dot = body.LastIndexOf('.');
        var prefix = dot < 0 ? body : body[..dot];
        return prefix + "." + part.ToString("000") + (tiger ? ".tiger" : "");
    }

    public static Task<Stream> ReadData(BinaryArchive source, FileSource file, string name) {
        var part = file.Tag as string;
        if (part == null) throw new FormatException($"{name}: truncated");
        if (file.Compressed != 0) throw new NotSupportedException($"{name}: zlib");
        if (file.FileSize < 0 || file.FileSize > int.MaxValue || file.Offset < 0) throw new FormatException($"{name}: truncated");
        using var s = Open(source, part);
        if ((ulong)file.Offset + (ulong)file.FileSize > (ulong)s.Length) throw new FormatException($"{name}: truncated");
        s.Position = file.Offset;
        var buf = new byte[file.FileSize];
        if (s.Read(buf, 0, buf.Length) != buf.Length) throw new FormatException($"{name}: truncated");
        return Task.FromResult<Stream>(new MemoryStream(buf));
    }

    // The part sits beside the index. An absolute path is opened as a file. The archive filesystem is the fallback.
    static Stream Open(BinaryArchive source, string part) {
        var dir = Path.GetDirectoryName(source.BinPath);
        var side = string.IsNullOrEmpty(dir) ? part : Path.Combine(dir, part);
        if (File.Exists(side)) return File.OpenRead(side);
        if (source.Vfx != null && source.Vfx.FileExists(side)) {
            var opened = source.Vfx.Open(side, null);
            if (opened != null) return opened;
        }
        if (source.Vfx != null && source.Vfx.FileExists(part)) {
            var opened = source.Vfx.Open(part, null);
            if (opened != null) return opened;
        }
        throw new FileNotFoundException(part);
    }
}
