using GameX.Uncore.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace GameX.Larian.Formats;

// LSPK, Norbyte's layout. 7 and 9 are Original Sin. 10 and 13 are Original Sin 2. 15, 16, and 18 are Baldur's Gate 3.
// After version 10 the file list is one LZ4 block. A solid archive is an LZ4 frame and is not read. A part above 0 is the sibling {name}_{part}.pak.

#region Binary_Larian

public class Binary_Larian : ArcBinary<Binary_Larian> {
    const uint Signature = 0x4B50534C;

    sealed class Head {
        public uint Version;
        public long ListAt;
        public uint ListSize;
        public uint Count;
        public long DataOffset;
        public byte Flags;
    }

    sealed class Loc {
        public int Part;
        public bool Solid;
    }

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        if (r == null || r.BaseStream.Length < 4) throw new FormatException("Binary_Larian: bad magic");
        try { source.Files = List(r); }
        catch (FormatException e) when (e.Message == "Binary_Larian: bad magic") {
            if (!SkipPayload(source, r)) throw;
            source.Files = new List<FileSource>();
        }
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        var loc = file.Tag as Loc;
        if (loc != null && loc.Solid) throw new NotSupportedException("Binary_Larian: solid");
        var part = loc?.Part ?? 0;
        var packed = part == 0
            ? ReadHere(r, file.Offset, file.PackedSize)
            : ReadAt(source, PartPath(source.BinPath, part), file.Offset, file.PackedSize);
        var body = file.Compressed switch {
            0 => packed,
            1 => new BinaryReader(new MemoryStream(packed)).DecompressZlib(packed.Length, 0),
            2 => Lz4(packed, Fit(file.FileSize)),
            3 => throw new NotSupportedException("Binary_Larian: zstd"),
            _ => throw new NotSupportedException($"Binary_Larian: method {file.Compressed}"),
        };
        return Task.FromResult<Stream>(new MemoryStream(body));
    }

    static List<FileSource> List(BinaryReader r) {
        var length = r.BaseStream.Length;
        if (Try13(r, length, out var head)) return Rows(r, head);
        r.Seek(0);
        var sig = r.ReadUInt32();
        if (sig == Signature) {
            var version = r.ReadUInt32();
            r.Seek(4);
            head = version switch {
                10 => Read10(r),
                15 => Read15(r),
                16 => Read16(r),
                18 => Read16(r),
                _ => throw new FormatException($"Binary_Larian: version {version}"),
            };
            return Rows(r, head);
        }
        r.Seek(0);
        var ver = r.ReadUInt32();
        if (ver == 7 || ver == 9) {
            r.Seek(0);
            return Rows(r, Read7(r));
        }
        throw new FormatException("Binary_Larian: bad magic");
    }

    static bool Try13(BinaryReader r, long length, out Head head) {
        head = null;
        if (length < 8) return false;
        r.Seek(length - 8);
        var headerSize = r.ReadInt32();
        if (r.ReadUInt32() != Signature || headerSize < 32 || headerSize > length) return false;
        var at = length - headerSize;
        r.Seek(at);
        if (r.ReadUInt32() != 13) return false;
        r.Seek(at);
        head = Read13(r);
        return true;
    }

    static Head Read7(BinaryReader r) {
        Need(r, 21);
        var version = r.ReadUInt32();
        var data = r.ReadUInt32();
        _ = r.ReadUInt32();
        var listSize = r.ReadUInt32();
        _ = r.ReadByte();
        var count = r.ReadUInt32();
        return new Head { Version = version, ListSize = listSize, Count = count, DataOffset = data };
    }

    static Head Read10(BinaryReader r) {
        Need(r, 20);
        var version = r.ReadUInt32();
        var data = r.ReadUInt32();
        var listSize = r.ReadUInt32();
        _ = r.ReadUInt16();
        var flags = r.ReadByte();
        _ = r.ReadByte();
        var count = r.ReadUInt32();
        return new Head { Version = version, ListSize = listSize, Count = count, DataOffset = data, Flags = flags };
    }

    static Head Read13(BinaryReader r) {
        Need(r, 32);
        var version = r.ReadUInt32();
        var listAt = r.ReadUInt32();
        var listSize = r.ReadUInt32();
        _ = r.ReadUInt16();
        var flags = r.ReadByte();
        _ = r.ReadByte();
        _ = r.ReadBytes(16);
        return new Head { Version = version, ListAt = listAt, ListSize = listSize, Flags = flags };
    }

    static Head Read15(BinaryReader r) {
        Need(r, 34);
        var version = r.ReadUInt32();
        var listAt = r.ReadUInt64();
        var listSize = r.ReadUInt32();
        var flags = r.ReadByte();
        _ = r.ReadByte();
        _ = r.ReadBytes(16);
        return new Head { Version = version, ListAt = (long)listAt, ListSize = listSize, Flags = flags };
    }

    static Head Read16(BinaryReader r) {
        Need(r, 36);
        var version = r.ReadUInt32();
        var listAt = r.ReadUInt64();
        var listSize = r.ReadUInt32();
        var flags = r.ReadByte();
        _ = r.ReadByte();
        _ = r.ReadBytes(16);
        _ = r.ReadUInt16();
        return new Head { Version = version, ListAt = (long)listAt, ListSize = listSize, Flags = flags };
    }

    static List<FileSource> Rows(BinaryReader r, Head h) {
        byte[] table;
        int count;
        if (h.Version <= 10) {
            count = Fit(h.Count);
            table = ReadExact(r, Fit((long)count * EntrySize(h.Version)));
        }
        else {
            r.Seek(h.ListAt);
            Need(r, 4);
            count = r.ReadInt32();
            if (count < 0) throw new FormatException("Binary_Larian: truncated");
            int packed;
            if (h.Version > 13) {
                Need(r, 4);
                packed = r.ReadInt32();
            }
            else packed = Fit((long)h.ListSize - 4);
            if (packed < 0) throw new FormatException("Binary_Larian: truncated");
            if (count == 0) {
                if (r.BaseStream.Length - r.BaseStream.Position < packed) throw new FormatException("Binary_Larian: truncated");
                r.Seek(r.BaseStream.Position + packed);
                table = [];
            }
            else table = Lz4(ReadExact(r, packed), Fit((long)count * EntrySize(h.Version)));
        }
        var solid = (h.Flags & 4) != 0;
        var files = new List<FileSource>(count);
        using var br = new BinaryReader(new MemoryStream(table));
        for (var i = 0; i < count; i++) files.Add(Entry(br, h, i, solid));
        if (br.BaseStream.Position != table.Length) throw new FormatException("Binary_Larian: truncated");
        return files;
    }

    static FileSource Entry(BinaryReader r, Head h, int index, bool solid) {
        var name = NameOf(r);
        long offset, packed, size;
        int part, method;
        uint crc;
        if (h.Version <= 9) {
            offset = r.ReadUInt32();
            packed = r.ReadUInt32();
            size = r.ReadUInt32();
            part = Fit(r.ReadUInt32());
            method = size > 0 ? 1 : 0;
            crc = 0;
            if (method == 0) size = packed;
        }
        else if (h.Version <= 13) {
            offset = r.ReadUInt32();
            packed = r.ReadUInt32();
            size = r.ReadUInt32();
            part = Fit(r.ReadUInt32());
            var flags = r.ReadUInt32();
            crc = r.ReadUInt32();
            method = (int)(flags & 0x0F);
            if (method == 0) size = packed;
        }
        else if (h.Version <= 16) {
            offset = (long)r.ReadUInt64();
            packed = (long)r.ReadUInt64();
            size = (long)r.ReadUInt64();
            part = Fit(r.ReadUInt32());
            var flags = r.ReadUInt32();
            crc = r.ReadUInt32();
            _ = r.ReadUInt32();
            method = (int)(flags & 0x0F);
            if (method == 0) size = packed;
        }
        else {
            var low = r.ReadUInt32();
            var high = r.ReadUInt16();
            part = r.ReadByte();
            var flags = r.ReadByte();
            packed = r.ReadUInt32();
            size = r.ReadUInt32();
            offset = low | ((long)high << 32);
            method = flags & 0x0F;
            crc = 0;
            if (method == 0) size = packed;
        }
        if (h.Version <= 10 && part == 0) offset += h.DataOffset;
        return new FileSource {
            Id = index,
            Path = name,
            Offset = offset,
            PackedSize = packed,
            FileSize = size,
            Compressed = method,
            Hash = crc,
            Tag = new Loc { Part = part, Solid = solid },
        };
    }

    static int EntrySize(uint version) => version switch {
        7 or 9 or 18 => 272,
        10 or 13 => 280,
        15 or 16 => 296,
        _ => throw new FormatException($"Binary_Larian: version {version}"),
    };

    static string NameOf(BinaryReader r) {
        var raw = r.ReadBytes(256);
        if (raw.Length != 256) throw new FormatException("Binary_Larian: truncated");
        var n = Array.IndexOf(raw, (byte)0);
        if (n < 0) n = raw.Length;
        return Encoding.UTF8.GetString(raw, 0, n).Replace('\\', '/');
    }

    static byte[] Lz4(byte[] src, int size) {
        if (size < 0) throw new FormatException("Binary_Larian: truncated");
        if (size == 0) return [];
        var dst = new byte[size];
        var n = GameX.Uncore.Formats.Compression.DecompressLz4(src, dst);
        if (n != size) throw new FormatException("Binary_Larian: lz4");
        return dst;
    }

    static byte[] ReadHere(BinaryReader r, long offset, long size) {
        if (r == null) throw new FormatException("Binary_Larian: truncated");
        var n = Fit(size);
        if (offset < 0 || offset > r.BaseStream.Length || r.BaseStream.Length - offset < n) throw new FormatException("Binary_Larian: truncated");
        r.Seek(offset);
        var buf = r.ReadBytes(n);
        if (buf.Length != n) throw new FormatException("Binary_Larian: truncated");
        return buf;
    }

    static byte[] ReadAt(BinaryArchive source, string path, long offset, long size) {
        Stream stream = File.Exists(path) ? File.OpenRead(path) : source.Vfx?.Open(path, null);
        if (stream == null) throw new FileNotFoundException($"Binary_Larian: {path}");
        using (stream) {
            var n = Fit(size);
            if (offset < 0 || offset > stream.Length || stream.Length - offset < n) throw new FormatException("Binary_Larian: truncated");
            stream.Position = offset;
            var buf = new byte[n];
            var got = 0;
            while (got < n) {
                var k = stream.Read(buf, got, n - got);
                if (k <= 0) throw new FormatException("Binary_Larian: truncated");
                got += k;
            }
            return buf;
        }
    }

    static string PartPath(string path, int part) {
        var dir = Path.GetDirectoryName(path) ?? "";
        return Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(path)}_{part}{Path.GetExtension(path)}");
    }

    // A part payload is {stem}_{digits}.pak beside the LSPK {stem}.pak. Chromium launcher paks are version 4 or 5.
    static bool SkipPayload(BinaryArchive source, BinaryReader r) {
        if (NumberedSibling(source, source.BinPath)) return true;
        r.BaseStream.Position = 0;
        var ver = r.ReadUInt32();
        return ChromiumPak(source.BinPath, ver);
    }

    static bool NumberedSibling(BinaryArchive source, string path) {
        if (string.IsNullOrEmpty(path)) return false;
        var stem = Path.GetFileNameWithoutExtension(path);
        var us = stem.LastIndexOf('_');
        if (us <= 0 || us == stem.Length - 1) return false;
        for (var i = us + 1; i < stem.Length; i++) if (stem[i] < '0' || stem[i] > '9') return false;
        var parent = Path.Combine(Path.GetDirectoryName(path) ?? "", stem.Substring(0, us) + Path.GetExtension(path));
        return (source.Vfx?.FileExists(parent) ?? false) || File.Exists(parent);
    }

    static bool ChromiumPak(string path, uint ver) {
        if (ver != 4 && ver != 5) return false;
        if (string.IsNullOrEmpty(path)) return false;
        if (path.IndexOf("locales", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        var name = Path.GetFileName(path);
        if (name.IndexOf("cef", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (name.StartsWith("chrome_", StringComparison.OrdinalIgnoreCase)) return true;
        return name.Equals("resources.pak", StringComparison.OrdinalIgnoreCase)
            || name.Equals("devtools_resources.pak", StringComparison.OrdinalIgnoreCase);
    }

    static void Need(BinaryReader r, long n) {
        if (n < 0 || r.BaseStream.Length - r.BaseStream.Position < n) throw new FormatException("Binary_Larian: truncated");
    }

    static byte[] ReadExact(BinaryReader r, int n) {
        if (n < 0) throw new FormatException("Binary_Larian: truncated");
        Need(r, n);
        var buf = r.ReadBytes(n);
        if (buf.Length != n) throw new FormatException("Binary_Larian: truncated");
        return buf;
    }

    static int Fit(long n) {
        if (n < 0 || n > int.MaxValue) throw new FormatException("Binary_Larian: truncated");
        return (int)n;
    }
}

#endregion
