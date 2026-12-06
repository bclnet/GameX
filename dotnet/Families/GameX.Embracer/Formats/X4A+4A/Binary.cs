using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Embracer.Formats.FourA;

// Metro Exodus .vfx, version 3. Compression 1 is a run of LZ4 blocks: uint32 size (including
// this 8-byte header), uint32 raw size, then that many compressed bytes. A later block may
// match back into the bytes already written. Bit 8 marks a folder. A node nobody claims is a root.
// ReadData reads one entry from the sibling pak. It does not load the pak.

#region Binary_Vfx

/// <summary>
/// Binary_Vfx
/// </summary>
public class Binary_Vfx : ArcBinary<Binary_Vfx> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        source.Files = List(r);
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        if (file.Tag is not string pak) throw new FormatException("Binary_Vfx: truncated");
        if (file.Offset < 0 || file.FileSize < 0 || file.PackedSize < 0 || file.FileSize > int.MaxValue || file.PackedSize > int.MaxValue) throw new FormatException("Binary_Vfx: truncated");
        var fileSize = (int)file.FileSize;
        var packedSize = (int)file.PackedSize;
        using var pakStream = OpenPak(source, pak);
        if (file.Offset > pakStream.Length) throw new FormatException("Binary_Vfx: truncated");
        pakStream.Position = file.Offset;
        var packed = ReadExact(pakStream, packedSize);
        var body = fileSize == packedSize ? packed : Decode(packed, fileSize);
        return Task.FromResult<Stream>(new MemoryStream(body));
    }

    static List<FileSource> List(BinaryReader r) {
        r.BaseStream.Position = 0;
        var version = ReadU32(r);
        if (version != 3) throw new FormatException($"Binary_Vfx: unknown magic {version:X8}");
        var compression = ReadU32(r);
        if (compression != 1) throw new FormatException($"Binary_Vfx: unknown compression {compression}");
        ReadCString(r);
        ReadExact(r, 16);
        var numPaks = ReadU32(r);
        var numNodes = ReadU32(r);
        ReadU32(r);
        if (numPaks > int.MaxValue || numNodes > int.MaxValue) throw new FormatException("Binary_Vfx: truncated");
        var paks = new string[(int)numPaks];
        for (var i = 0; i < paks.Length; i++) {
            paks[i] = ReadCString(r);
            var levels = (int)Fit(ReadU32(r));
            for (var n = 0; n < levels; n++) ReadCString(r);
            ReadU32(r);
        }
        var nodes = new Node[(int)numNodes];
        for (var i = 0; i < nodes.Length; i++) {
            var flags = ReadU16(r);
            if ((flags & 8) == 0) {
                nodes[i] = new Node {
                    Pak = ReadU16(r),
                    Offset = ReadU32(r),
                    SizeU = ReadU32(r),
                    SizeC = ReadU32(r),
                    Name = ReadXor(r),
                };
            }
            else {
                nodes[i] = new Node {
                    Folder = true,
                    Count = ReadU16(r),
                    First = (int)Fit(ReadU32(r)),
                    Name = ReadXor(r),
                };
            }
        }
        var child = new bool[nodes.Length];
        for (var i = 0; i < nodes.Length; i++) {
            if (!nodes[i].Folder) continue;
            var first = nodes[i].First;
            var count = nodes[i].Count;
            if (first < 0 || (long)first + count > nodes.Length) throw new FormatException("Binary_Vfx: truncated");
            for (var n = 0; n < count; n++) child[first + n] = true;
        }
        var files = new List<FileSource>();
        var seen = new bool[nodes.Length];
        void Walk(int index, string prefix) {
            if ((uint)index >= nodes.Length) throw new FormatException("Binary_Vfx: truncated");
            if (seen[index]) return;
            seen[index] = true;
            var node = nodes[index];
            if (node.Folder) {
                var seg = node.Name.Replace('\\', '/').Trim('/');
                var next = seg.Length == 0 ? prefix : prefix.Length == 0 ? seg + "/" : prefix + seg + "/";
                for (var n = 0; n < node.Count; n++) Walk(node.First + n, next);
            }
            else {
                if (node.Pak >= paks.Length) throw new FormatException("Binary_Vfx: truncated");
                files.Add(new FileSource {
                    Id = index,
                    Path = prefix + node.Name.Replace('\\', '/'),
                    Offset = node.Offset,
                    FileSize = node.SizeU,
                    PackedSize = node.SizeC,
                    Compressed = node.SizeU == node.SizeC ? 0 : 1,
                    Tag = paks[node.Pak],
                });
            }
        }
        for (var i = 0; i < nodes.Length; i++) if (!child[i]) Walk(i, "");
        return files;
    }

    // The pak sits beside the index. An absolute path is opened as a file. The archive filesystem is the fallback.
    static Stream OpenPak(BinaryArchive source, string pak) {
        var dir = Path.GetDirectoryName(source.BinPath);
        var side = string.IsNullOrEmpty(dir) ? pak : Path.Combine(dir, pak);
        if (File.Exists(side)) return File.OpenRead(side);
        if (source.Vfx != null && source.Vfx.FileExists(side)) {
            var opened = source.Vfx.Open(side, null);
            if (opened != null) return opened;
        }
        if (source.Vfx != null && source.Vfx.FileExists(pak)) {
            var opened = source.Vfx.Open(pak, null);
            if (opened != null) return opened;
        }
        throw new FileNotFoundException(pak);
    }

    static uint Fit(uint value) {
        if (value > int.MaxValue) throw new FormatException("Binary_Vfx: truncated");
        return value;
    }

    static ushort ReadU16(BinaryReader r) {
        var buf = ReadExact(r, 2);
        return (ushort)(buf[0] | (buf[1] << 8));
    }

    static uint ReadU32(BinaryReader r) {
        var buf = ReadExact(r, 4);
        return (uint)(buf[0] | (buf[1] << 8) | (buf[2] << 16) | (buf[3] << 24));
    }

    static byte[] ReadExact(BinaryReader r, int n) => ReadExact(r.BaseStream, n);

    static byte[] ReadExact(Stream s, int n) {
        var buf = new byte[n];
        var o = 0;
        while (o < n) {
            var got = s.Read(buf, o, n - o);
            if (got == 0) throw new FormatException("Binary_Vfx: truncated");
            o += got;
        }
        return buf;
    }

    static string ReadCString(BinaryReader r) {
        var bytes = new List<byte>();
        while (true) {
            var b = ReadExact(r, 1)[0];
            if (b == 0) break;
            bytes.Add(b);
        }
        return Ascii(bytes.ToArray(), bytes.Count);
    }

    static string ReadXor(BinaryReader r) {
        var header = ReadU16(r);
        var len = header & 0xFF;
        var mask = (byte)(header >> 8);
        if (len == 0) throw new FormatException("Binary_Vfx: truncated");
        var raw = ReadExact(r, len);
        var n = len - 1;
        for (var i = 0; i < n; i++) raw[i] ^= mask;
        return Ascii(raw, n);
    }

    static string Ascii(byte[] raw, int n) {
        var chars = new char[n];
        for (var i = 0; i < n; i++) chars[i] = raw[i] < 128 ? (char)raw[i] : '?';
        return new string(chars);
    }

    static byte[] Decode(byte[] packed, int fileSize) {
        var dst = new byte[fileSize];
        var p = 0;
        var filled = 0;
        while (filled < fileSize) {
            if (p + 8 > packed.Length) throw new FormatException("Binary_Vfx: truncated");
            var blockSize = (long)packed[p] | ((long)packed[p + 1] << 8) | ((long)packed[p + 2] << 16) | ((long)packed[p + 3] << 24);
            var raw = (long)packed[p + 4] | ((long)packed[p + 5] << 8) | ((long)packed[p + 6] << 16) | ((long)packed[p + 7] << 24);
            if (blockSize < 8 || blockSize > int.MaxValue || raw > int.MaxValue || filled + raw > fileSize) throw new FormatException("Binary_Vfx: lz4");
            var size = (int)blockSize;
            var payload = size - 8;
            if ((long)p + size > packed.Length) throw new FormatException("Binary_Vfx: truncated");
            var used = Lz4(packed, p + 8, payload, dst, filled, (int)raw);
            if (used != payload) throw new FormatException("Binary_Vfx: lz4");
            filled += (int)raw;
            p += size;
        }
        if (filled != fileSize || p != packed.Length) throw new FormatException("Binary_Vfx: lz4");
        return dst;
    }

    static int Lz4(byte[] src, int srcAt, int srcLen, byte[] dst, int dstAt, int raw) {
        var i = srcAt;
        var srcEnd = srcAt + srcLen;
        var o = dstAt;
        var end = dstAt + raw;
        while (o < end) {
            if (i >= srcEnd) throw new FormatException("Binary_Vfx: lz4");
            var token = src[i++];
            var lit = token >> 4;
            if (lit == 15) {
                int s;
                do {
                    if (i >= srcEnd) throw new FormatException("Binary_Vfx: lz4");
                    s = src[i++];
                    lit += s;
                } while (s == 255);
            }
            if (lit < 0 || (long)i + lit > srcEnd || (long)o + lit > end) throw new FormatException("Binary_Vfx: lz4");
            Buffer.BlockCopy(src, i, dst, o, lit);
            i += lit;
            o += lit;
            if (o == end) break;
            if (i + 2 > srcEnd) throw new FormatException("Binary_Vfx: lz4");
            var offset = src[i] | (src[i + 1] << 8);
            i += 2;
            if (offset == 0 || offset > o) throw new FormatException("Binary_Vfx: lz4");
            var match = (token & 0x0F) + 4;
            if ((token & 0x0F) == 15) {
                int s;
                do {
                    if (i >= srcEnd) throw new FormatException("Binary_Vfx: lz4");
                    s = src[i++];
                    match += s;
                } while (s == 255);
            }
            if (match < 0 || (long)o + match > end) throw new FormatException("Binary_Vfx: lz4");
            for (var n = 0; n < match; n++) {
                dst[o] = dst[o - offset];
                o++;
            }
        }
        if (o != end) throw new FormatException("Binary_Vfx: lz4");
        return i - srcAt;
    }

    struct Node {
        public bool Folder;
        public int Pak, Count, First;
        public long Offset, SizeU, SizeC;
        public string Name;
    }
}

#endregion
