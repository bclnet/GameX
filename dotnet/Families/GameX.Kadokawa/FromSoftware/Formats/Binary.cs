using GameX.Uncore.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace GameX.FromSoftware.Formats;

// BND4 lists name, offset, and size. DCX is big-endian: DFLT is zlib, KRAK is Oodle, ZSTD is zstd, EDGE is chunked deflate.
// BHF4 and plaintext BHD5 name a sibling .bdt. ReadData seeks that file. An encrypted dvdbnd header is not BHD5 and throws.

#region Binary_FromSoftware

public class Binary_FromSoftware : ArcBinary<Binary_FromSoftware> {
    [Flags]
    enum Format : byte {
        None = 0,
        BigEndian = 0x01,
        IDs = 0x02,
        Names1 = 0x04,
        Names2 = 0x08,
        LongOffsets = 0x10,
        Compression = 0x20,
    }

    enum BhdGame { None, Ds1, Ds2, Ds3, Er }

    sealed class Loc {
        public string Path;
        public byte[] Key;
        public long[] Ranges;
    }

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        if (r == null || r.BaseStream.Length < 4) throw new FormatException("Binary_FromSoftware: bad magic");
        r.Seek(0);
        var magic = Ascii(r, 4);
        if (magic == "DCX\0" || magic == "DCP\0") {
            var image = Unwrap(r);
            source.Tag = image;
            using var inner = new BinaryReader(new MemoryStream(image));
            ReadContainer(source, inner);
        }
        else {
            r.Seek(0);
            ReadContainer(source, r);
        }
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        var loc = file.Tag as Loc;
        byte[] packed;
        if (loc?.Path != null) packed = ReadAt(source, loc.Path, file.Offset, file.PackedSize);
        else if (source.Tag is byte[] image) packed = Slice(image, file.Offset, file.PackedSize);
        else {
            if (file.Offset < 0 || file.PackedSize < 0 || file.Offset + file.PackedSize > r.BaseStream.Length) throw new FormatException("Binary_FromSoftware: truncated");
            r.Seek(file.Offset);
            packed = r.ReadBytes(checked((int)file.PackedSize));
            if (packed.Length != file.PackedSize) throw new FormatException("Binary_FromSoftware: truncated");
        }
        if (loc?.Key != null) Decrypt(packed, loc);
        if (file.Compressed != 0) packed = Unwrap(new BinaryReader(new MemoryStream(packed)));
        else if (file.FileSize >= 0 && file.FileSize < packed.Length) packed = Slice(packed, 0, file.FileSize);
        return Task.FromResult<Stream>(new MemoryStream(packed));
    }

    static void ReadContainer(BinaryArchive source, BinaryReader r) {
        r.Seek(0);
        var magic = Ascii(r, 4);
        if (magic == "BND4") ReadBnd4(source, r, false);
        else if (magic == "BHF4") ReadBnd4(source, r, true);
        else if (magic == "BHD5") ReadBhd5(source, r);
        else throw new FormatException($"Binary_FromSoftware: bad magic {magic.TrimEnd('\0')}");
    }

    static void ReadBnd4(BinaryArchive source, BinaryReader r, bool bhf) {
        r.Seek(4);
        _ = r.ReadByte();
        _ = r.ReadByte();
        if (r.ReadByte() != 0 || r.ReadByte() != 0 || r.ReadByte() != 0) throw new FormatException("Binary_FromSoftware: bad magic");
        var big = r.ReadByte() != 0;
        var bitBig = r.ReadByte() == 0;
        if (r.ReadByte() != 0) throw new FormatException("Binary_FromSoftware: bad magic");
        var count = r.ReadInt32X(big);
        if (r.ReadInt64X(big) != 0x40) throw new FormatException("Binary_FromSoftware: bad magic");
        _ = r.ReadBytes(8);
        var headerSize = r.ReadInt64X(big);
        var headersEnd = r.ReadInt64X(big);
        if (bhf && headersEnd != 0) throw new FormatException("Binary_FromSoftware: bad magic");
        var unicode = r.ReadByte() != 0;
        var format = ReadFormat(r.ReadByte(), bitBig);
        var extended = r.ReadByte();
        if (r.ReadByte() != 0) throw new FormatException("Binary_FromSoftware: bad magic");
        if (bhf) { if (extended != 0 && extended != 4) throw new FormatException("Binary_FromSoftware: bad magic"); }
        else if (extended != 0 && extended != 1 && extended != 4 && extended != 0x80) throw new FormatException("Binary_FromSoftware: bad magic");
        if (r.ReadInt32X(big) != 0) throw new FormatException("Binary_FromSoftware: bad magic");
        var hash = r.ReadInt64X(big);
        if (extended != 4 && hash != 0) throw new FormatException("Binary_FromSoftware: bad magic");
        var expect = HeaderSize(format);
        if (headerSize != expect) throw new FormatException($"Binary_FromSoftware: header 0x{headerSize:X} expected 0x{expect:X}");
        if (r.BaseStream.Position != 0x40) throw new FormatException("Binary_FromSoftware: bad magic");
        string bdt = null;
        if (bhf) bdt = RequireBdt(source);
        if (count < 0) throw new FormatException("Binary_FromSoftware: bad magic");
        var files = new List<FileSource>(count);
        for (var i = 0; i < count; i++) files.Add(ReadBnd4File(r, big, bitBig, unicode, format, i, bdt));
        source.Files = files;
    }

    static FileSource ReadBnd4File(BinaryReader r, bool big, bool bitBig, bool unicode, Format format, int index, string bdt) {
        var flags = ReadFlags(r.ReadByte(), bitBig);
        if (r.ReadByte() != 0 || r.ReadByte() != 0 || r.ReadByte() != 0) throw new FormatException("Binary_FromSoftware: bad magic");
        if (r.ReadInt32X(big) != -1) throw new FormatException("Binary_FromSoftware: bad magic");
        var packed = r.ReadInt64X(big);
        long size = packed;
        if ((format & Format.Compression) != 0) size = r.ReadInt64X(big);
        var offset = (format & Format.LongOffsets) != 0 ? r.ReadInt64X(big) : r.ReadUInt32X(big);
        var id = -1;
        if ((format & Format.IDs) != 0) id = r.ReadInt32X(big);
        string name = null;
        if ((format & (Format.Names1 | Format.Names2)) != 0) {
            var nameAt = r.ReadUInt32X(big);
            var save = r.BaseStream.Position;
            r.Seek(nameAt);
            name = unicode ? ReadUtf16(r, big) : ReadJis(r);
            r.Seek(save);
        }
        if (format == Format.Names1) {
            id = r.ReadInt32X(big);
            if (r.ReadInt32X(big) != 0) throw new FormatException("Binary_FromSoftware: bad magic");
        }
        var compressed = (flags & 1) != 0;
        if (string.IsNullOrEmpty(name)) name = $"{index:D4}";
        return new FileSource {
            Id = id,
            Path = name.Replace('\\', '/'),
            Offset = offset,
            PackedSize = packed,
            FileSize = size < 0 ? packed : size,
            Compressed = compressed ? 1 : 0,
            Flags = flags,
            Tag = bdt == null ? null : new Loc { Path = bdt },
        };
    }

    static void ReadBhd5(BinaryArchive source, BinaryReader r) {
        r.Seek(4);
        var endian = r.ReadSByte();
        if (endian != 0 && endian != -1) throw new FormatException("Binary_FromSoftware: bad magic");
        var big = endian == 0;
        _ = r.ReadByte();
        if (r.ReadByte() != 0 || r.ReadByte() != 0) throw new FormatException("Binary_FromSoftware: bad magic");
        if (r.ReadInt32X(big) != 1) throw new FormatException("Binary_FromSoftware: bad magic");
        _ = r.ReadInt32X(big);
        var bucketCount = r.ReadInt32X(big);
        var bucketsAt = r.ReadInt32X(big);
        if (bucketCount < 0 || bucketsAt < 0) throw new FormatException("Binary_FromSoftware: bad magic");
        var game = GameOf(source.Game?.Id);
        if (bucketsAt == 0x18) game = BhdGame.Ds1;
        else if (game != BhdGame.Ds2 && game != BhdGame.Ds3 && game != BhdGame.Er) throw new FormatException("Binary_FromSoftware: BHD5");
        var bdt = RequireBdt(source);
        r.Seek(bucketsAt);
        var buckets = new (int count, int at)[bucketCount];
        for (var i = 0; i < bucketCount; i++) {
            var n = r.ReadInt32X(big);
            var at = r.ReadInt32X(big);
            if (n < 0 || at < 0) throw new FormatException("Binary_FromSoftware: bad magic");
            buckets[i] = (n, at);
        }
        var files = new List<FileSource>();
        foreach (var bucket in buckets) {
            r.Seek(bucket.at);
            for (var i = 0; i < bucket.count; i++) files.Add(ReadBhd5File(r, big, game, bdt));
        }
        source.Files = files;
    }

    static FileSource ReadBhd5File(BinaryReader r, bool big, BhdGame game, string bdt) {
        ulong hash;
        int padded;
        long size;
        long offset;
        long shaAt = 0;
        long aesAt = 0;
        if (game == BhdGame.Er) {
            hash = r.ReadUInt64X(big);
            padded = r.ReadInt32X(big);
            size = r.ReadInt32X(big);
            offset = r.ReadInt64X(big);
            shaAt = r.ReadInt64X(big);
            aesAt = r.ReadInt64X(big);
        }
        else {
            hash = r.ReadUInt32X(big);
            padded = r.ReadInt32X(big);
            offset = r.ReadInt64X(big);
            if (game != BhdGame.Ds1) {
                shaAt = r.ReadInt64X(big);
                aesAt = r.ReadInt64X(big);
            }
            size = padded;
            if (game == BhdGame.Ds3) size = r.ReadInt64X(big);
        }
        _ = shaAt;
        var loc = new Loc { Path = bdt };
        if (aesAt != 0) {
            var save = r.BaseStream.Position;
            r.Seek(aesAt);
            loc.Key = r.ReadBytes(16);
            var n = r.ReadInt32X(big);
            if (loc.Key.Length != 16 || n < 0) throw new FormatException("Binary_FromSoftware: aes");
            loc.Ranges = new long[n * 2];
            for (var i = 0; i < n; i++) {
                loc.Ranges[i * 2] = r.ReadInt64X(big);
                loc.Ranges[i * 2 + 1] = r.ReadInt64X(big);
            }
            r.Seek(save);
        }
        var wide = game == BhdGame.Er;
        return new FileSource {
            Path = wide ? hash.ToString("x16") : hash.ToString("x8"),
            Offset = offset,
            PackedSize = padded,
            FileSize = size < 0 ? padded : size,
            Hash = hash,
            Tag = loc,
        };
    }

    static BhdGame GameOf(string id) => id switch {
        "DS" => BhdGame.Ds1,
        "DS2" or "DS2:S" => BhdGame.Ds2,
        "DS3" or "BB" or "Sekiro" => BhdGame.Ds3,
        "ER" or "ER:NR" or "AC6" => BhdGame.Er,
        _ => BhdGame.None,
    };

    static string RequireBdt(BinaryArchive source) {
        var path = BdtOf(source.BinPath);
        if (path != null && File.Exists(path)) return path;
        if (path != null && source.Vfx != null && source.Vfx.FileExists(path)) return path;
        throw new FileNotFoundException($"Binary_FromSoftware: {path ?? "bdt"}");
    }

    static string BdtOf(string path) {
        if (string.IsNullOrEmpty(path)) return null;
        var p = path;
        if (p.EndsWith(".dcx", StringComparison.OrdinalIgnoreCase)) p = p.Substring(0, p.Length - 4);
        return Path.ChangeExtension(p, ".bdt");
    }

    static byte[] Unwrap(BinaryReader r) {
        r.Seek(0);
        var magic = Ascii(r, 4);
        if (magic == "DCP\0") {
            var format = Ascii(r, 4);
            if (format == "DFLT") return DfltDcp(r);
            if (format == "EDGE") return EdgeDcp(r);
            throw new NotSupportedException(format);
        }
        if (magic != "DCX\0") throw new FormatException("Binary_FromSoftware: bad magic");
        r.Seek(0x28);
        var method = Ascii(r, 4);
        if (method == "DFLT") return DfltDcx(r);
        if (method == "KRAK") return Krak(r);
        if (method == "ZSTD") return Zstd(r);
        if (method == "EDGE") return EdgeDcx(r);
        throw new NotSupportedException(method);
    }

    static byte[] DfltDcx(BinaryReader r) {
        Need(r, 0, "DCX\0");
        Need(r, 0x18, "DCS\0");
        var size = Be(r, 0x1C);
        var raw = Be(r, 0x20);
        Need(r, 0x24, "DCP\0");
        Need(r, 0x28, "DFLT");
        Need(r, 0x44, "DCA\0");
        if (size < 0 || raw < 0) throw new FormatException("Binary_FromSoftware: DCX");
        r.Seek(0x4C);
        var got = r.DecompressZlib(raw, size);
        if (got.Length != size) throw new FormatException($"Binary_FromSoftware: zlib {got.Length}");
        return got;
    }

    static byte[] Krak(BinaryReader r) {
        var (size, data) = DcxCompressed(r, "KRAK");
        var dst = new byte[size];
        int n;
        try { n = GameX.Uncore.Formats.Compression.DecompressOodle(data, dst); }
        catch (DllNotFoundException) { throw new NotSupportedException("Oodle"); }
        catch (EntryPointNotFoundException) { throw new NotSupportedException("Oodle"); }
        catch (TypeInitializationException e) when (e.InnerException is DllNotFoundException) { throw new NotSupportedException("Oodle"); }
        if (n != size) throw new FormatException($"Binary_FromSoftware: Oodle {n}");
        return dst;
    }

    static byte[] Zstd(BinaryReader r) {
        var (size, data) = DcxCompressed(r, "ZSTD");
        var dst = new byte[size];
        int n;
        try { n = GameX.Uncore.Formats.Compression.DecompressZstd(data, dst); }
        catch (DllNotFoundException) { throw new NotSupportedException("ZSTD"); }
        if (n != size) throw new FormatException($"Binary_FromSoftware: ZSTD {n}");
        return dst;
    }

    static (int size, byte[] data) DcxCompressed(BinaryReader r, string method) {
        Need(r, 0, "DCX\0");
        Need(r, 0x18, "DCS\0");
        var size = Be(r, 0x1C);
        var raw = Be(r, 0x20);
        Need(r, 0x24, "DCP\0");
        Need(r, 0x28, method);
        Need(r, 0x44, "DCA\0");
        if (size < 0 || raw < 0) throw new FormatException("Binary_FromSoftware: DCX");
        r.Seek(0x4C);
        var data = r.ReadBytes(raw);
        if (data.Length != raw) throw new FormatException("Binary_FromSoftware: truncated");
        return (size, data);
    }

    static byte[] DfltDcp(BinaryReader r) {
        Need(r, 0, "DCP\0");
        Need(r, 4, "DFLT");
        Need(r, 32, "DCS\0");
        var size = Be(r, 36);
        var raw = Be(r, 40);
        if (size < 0 || raw < 0) throw new FormatException("Binary_FromSoftware: DCX");
        r.Seek(44);
        var got = r.DecompressZlib(raw, size);
        if (got.Length != size) throw new FormatException($"Binary_FromSoftware: zlib {got.Length}");
        return got;
    }

    static byte[] EdgeDcx(BinaryReader r) {
        r.Seek(0);
        NeedHere(r, "DCX\0");
        if (r.ReadInt32E() != 0x10000 || r.ReadInt32E() != 0x18 || r.ReadInt32E() != 0x24 || r.ReadInt32E() != 0x24) throw new FormatException("Binary_FromSoftware: EDGE");
        var unk14 = r.ReadInt32E();
        NeedHere(r, "DCS\0");
        var size = r.ReadInt32E();
        _ = r.ReadInt32E();
        NeedHere(r, "DCP\0");
        NeedHere(r, "EDGE");
        if (r.ReadInt32E() != 0x20 || r.ReadByte() != 9 || r.ReadByte() != 0 || r.ReadByte() != 0 || r.ReadByte() != 0) throw new FormatException("Binary_FromSoftware: EDGE");
        if (r.ReadInt32E() != 0x10000 || r.ReadInt32E() != 0 || r.ReadInt32E() != 0 || r.ReadInt32E() != 0x00100100) throw new FormatException("Binary_FromSoftware: EDGE");
        var dcaStart = r.BaseStream.Position;
        NeedHere(r, "DCA\0");
        var dcaSize = r.ReadInt32E();
        NeedHere(r, "EgdT");
        if (r.ReadInt32E() != 0x00010100 || r.ReadInt32E() != 0x24 || r.ReadInt32E() != 0x10 || r.ReadInt32E() != 0x10000) throw new FormatException("Binary_FromSoftware: EDGE");
        var trailing = r.ReadInt32E();
        var expect = size % 0x10000;
        if (size < 0 || (trailing != expect && trailing != 0x10000)) throw new FormatException("Binary_FromSoftware: EDGE");
        var egdtSize = r.ReadInt32E();
        var chunkCount = r.ReadInt32E();
        if (r.ReadInt32E() != 0x100000 || chunkCount < 0) throw new FormatException("Binary_FromSoftware: EDGE");
        if (unk14 != 0x50 + chunkCount * 0x10 || egdtSize != 0x24 + chunkCount * 0x10) throw new FormatException("Binary_FromSoftware: EDGE");
        var chunks = ReadChunks(r, chunkCount);
        return InflateChunks(r, chunks, dcaStart + dcaSize, size);
    }

    static byte[] EdgeDcp(BinaryReader r) {
        r.Seek(0);
        NeedHere(r, "DCP\0");
        NeedHere(r, "EDGE");
        if (r.ReadInt32E() != 0x20 || r.ReadByte() != 9 || r.ReadByte() != 0 || r.ReadByte() != 0 || r.ReadByte() != 0) throw new FormatException("Binary_FromSoftware: EDGE");
        if (r.ReadInt32E() != 0x10000 || r.ReadInt32E() != 0 || r.ReadInt32E() != 0 || r.ReadInt32E() != 0x00100100) throw new FormatException("Binary_FromSoftware: EDGE");
        NeedHere(r, "DCS\0");
        var size = r.ReadInt32E();
        var raw = r.ReadInt32E();
        if (r.ReadInt32E() != 0 || size < 0 || raw < 0) throw new FormatException("Binary_FromSoftware: EDGE");
        var dataStart = r.BaseStream.Position;
        r.Seek(dataStart + raw);
        NeedHere(r, "DCA\0");
        _ = r.ReadInt32E();
        NeedHere(r, "EgdT");
        if (r.ReadInt32E() != 0x00010000 || r.ReadInt32E() != 0x20 || r.ReadInt32E() != 0x10 || r.ReadInt32E() != 0x10000) throw new FormatException("Binary_FromSoftware: EDGE");
        var egdtSize = r.ReadInt32E();
        var chunkCount = r.ReadInt32E();
        if (r.ReadInt32E() != 0x100000 || chunkCount < 0) throw new FormatException("Binary_FromSoftware: EDGE");
        if (egdtSize != 0x20 + chunkCount * 0x10) throw new FormatException("Binary_FromSoftware: EDGE");
        var chunks = ReadChunks(r, chunkCount);
        return InflateChunks(r, chunks, dataStart, size);
    }

    static (int offset, int size, bool comp)[] ReadChunks(BinaryReader r, int count) {
        var chunks = new (int offset, int size, bool comp)[count];
        for (var i = 0; i < count; i++) {
            if (r.ReadInt32E() != 0) throw new FormatException("Binary_FromSoftware: EDGE");
            var offset = r.ReadInt32E();
            var size = r.ReadInt32E();
            var flag = r.ReadInt32E();
            if (flag != 0 && flag != 1) throw new FormatException("Binary_FromSoftware: EDGE");
            chunks[i] = (offset, size, flag == 1);
        }
        return chunks;
    }

    static byte[] InflateChunks(BinaryReader r, (int offset, int size, bool comp)[] chunks, long dataAt, int size) {
        var output = new byte[size];
        using var dst = new MemoryStream(output);
        foreach (var c in chunks) {
            r.Seek(dataAt + c.offset);
            var chunk = r.ReadBytes(c.size);
            if (chunk.Length != c.size) throw new FormatException("Binary_FromSoftware: truncated");
            if (c.comp) {
                using var src = new MemoryStream(chunk);
                using var d = new DeflateStream(src, CompressionMode.Decompress);
                d.CopyTo(dst);
            }
            else dst.Write(chunk, 0, chunk.Length);
        }
        return output;
    }

    static void Decrypt(byte[] bytes, Loc loc) {
        using var aes = Aes.Create();
        aes.Mode = CipherMode.ECB;
        aes.Padding = PaddingMode.None;
        using var decryptor = aes.CreateDecryptor(loc.Key, new byte[16]);
        var ranges = loc.Ranges ?? [];
        for (var i = 0; i < ranges.Length; i += 2) {
            var start = ranges[i];
            var end = ranges[i + 1];
            if (start < 0 || end < 0 || start == end) continue;
            var count = checked((int)(end - start));
            if (start > bytes.Length - count || (count & 15) != 0) throw new FormatException("Binary_FromSoftware: aes");
            decryptor.TransformBlock(bytes, (int)start, count, bytes, (int)start);
        }
    }

    static byte[] ReadAt(BinaryArchive source, string path, long offset, long size) {
        Stream stream = File.Exists(path) ? File.OpenRead(path) : source.Vfx?.Open(path, null);
        if (stream == null) throw new FileNotFoundException($"Binary_FromSoftware: {path}");
        using (stream) {
            if (offset < 0 || size < 0 || offset + size > stream.Length) throw new FormatException("Binary_FromSoftware: truncated");
            stream.Position = offset;
            var n = checked((int)size);
            var buf = new byte[n];
            var got = 0;
            while (got < n) {
                var k = stream.Read(buf, got, n - got);
                if (k <= 0) throw new EndOfStreamException("Binary_FromSoftware: truncated");
                got += k;
            }
            return buf;
        }
    }

    static byte[] Slice(byte[] image, long offset, long size) {
        var o = checked((int)offset);
        var n = checked((int)size);
        if (o < 0 || n < 0 || (ulong)o + (ulong)n > (ulong)image.Length) throw new FormatException("Binary_FromSoftware: truncated");
        if (n == 0) return [];
        var s = new byte[n];
        Buffer.BlockCopy(image, o, s, 0, n);
        return s;
    }

    static long HeaderSize(Format format) => 0x10
        + ((format & Format.LongOffsets) != 0 ? 8 : 4)
        + ((format & Format.Compression) != 0 ? 8 : 0)
        + ((format & Format.IDs) != 0 ? 4 : 0)
        + ((format & (Format.Names1 | Format.Names2)) != 0 ? 4 : 0)
        + (format == Format.Names1 ? 8 : 0);

    static Format ReadFormat(byte raw, bool bitBig) {
        var reverse = bitBig || (raw & 1) != 0 && (raw & 0x80) == 0;
        return (Format)(reverse ? raw : Reverse(raw));
    }

    static int ReadFlags(byte raw, bool bitBig) => bitBig ? raw : Reverse(raw);

    static byte Reverse(byte b) {
        byte r = 0;
        for (var i = 0; i < 8; i++) r = (byte)((r << 1) | ((b >> i) & 1));
        return r;
    }

    static string ReadUtf16(BinaryReader r, bool big) {
        var bytes = new List<byte>();
        while (true) {
            var a = r.ReadByte();
            var b = r.ReadByte();
            if (a == 0 && b == 0) break;
            if (big) { bytes.Add(b); bytes.Add(a); }
            else { bytes.Add(a); bytes.Add(b); }
        }
        return Encoding.Unicode.GetString(bytes.ToArray());
    }

    static string ReadJis(BinaryReader r) {
        using var s = new MemoryStream();
        byte b;
        while ((b = r.ReadByte()) != 0) s.WriteByte(b);
        var bytes = s.ToArray();
        foreach (var c in bytes) if (c >= 0x80) {
            try { return Encoding.GetEncoding(932).GetString(bytes); }
            catch (ArgumentException) { break; }
        }
        return Encoding.ASCII.GetString(bytes);
    }

    static string Ascii(BinaryReader r, int n) => Encoding.ASCII.GetString(r.ReadBytes(n));

    static void Need(BinaryReader r, long at, string magic) {
        r.Seek(at);
        NeedHere(r, magic);
    }

    static void NeedHere(BinaryReader r, string magic) {
        var s = Ascii(r, magic.Length);
        if (s != magic) throw new FormatException($"Binary_FromSoftware: {magic.TrimEnd('\0')}");
    }

    static int Be(BinaryReader r, long at) {
        r.Seek(at);
        return r.ReadInt32E();
    }
}

#endregion
