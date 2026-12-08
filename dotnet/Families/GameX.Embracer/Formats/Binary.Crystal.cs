using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace GameX.Embracer.Formats;

// Raw Mode 2/2352. The 2048 user bytes start at offset 24. ISO9660 names are stored without the ;version.
// FileSource.Offset is the logical block, and ReadData copies each sector's user bytes.

#region Binary_Car

/// <summary>
/// Binary_Car
/// </summary>
public class Binary_Car : ArcBinary<Binary_Car> {
    const int Sector = 2352;
    const int User = 2048;
    const int UserAt = 24;

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var length = r.BaseStream.Length;
        if (length < 16L * Sector + UserAt + User) throw new FormatException("Binary_Car: no sample");
        r.BaseStream.Position = 0;
        var head = r.ReadBytes(16);
        if (head.Length != 16 || head[0] != 0 || head[1] != 0xFF || head[15] != 2) throw new FormatException($"Binary_Car: unknown magic {BitConverter.ToUInt32(head, 0):X8}");
        var pvd = UserOf(r, length, 16);
        if (pvd[1] != (byte)'C' || pvd[2] != (byte)'D' || pvd[3] != (byte)'0' || pvd[4] != (byte)'0' || pvd[5] != (byte)'1') throw new FormatException($"Binary_Car: unknown magic {BitConverter.ToUInt32(pvd, 1):X8}");
        if (BitConverter.ToUInt16(pvd, 128) != User) throw new FormatException($"Binary_Car: unknown magic {BitConverter.ToUInt32(pvd, 128):X8}");
        var files = new List<FileSource>();
        Walk(r, length, BitConverter.ToUInt32(pvd, 158), BitConverter.ToUInt32(pvd, 166), "", files);
        source.Files = files;
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        var length = r.BaseStream.Length;
        var lba = file.Offset;
        var left = file.FileSize;
        var s = new MemoryStream();
        while (left > 0) {
            var user = UserOf(r, length, lba);
            var n = (int)Math.Min((long)User, left);
            s.Write(user, 0, n);
            left -= n;
            lba++;
        }
        s.Position = 0;
        return Task.FromResult<Stream>(s);
    }

    static void Walk(BinaryReader r, long length, uint lba, uint size, string prefix, List<FileSource> files) {
        if (size == 0) return;
        if (size > int.MaxValue) throw new FormatException("Binary_Car: no sample");
        var data = Extent(r, length, lba, (int)size);
        var i = 0;
        while (i < data.Length) {
            var len = data[i];
            if (len == 0) {
                var aligned = (i + 2047) & ~2047;
                i = aligned == i ? i + 2048 : aligned;
                continue;
            }
            if (i + len > data.Length || len < 33) break;
            var nameLen = data[i + 32];
            if (i + 33 + nameLen > data.Length) break;
            var flags = data[i + 25];
            var extent = BitConverter.ToUInt32(data, i + 2);
            var child = BitConverter.ToUInt32(data, i + 10);
            if (nameLen == 1 && (data[i + 33] == 0 || data[i + 33] == 1)) { i += len; continue; }
            var name = NameOf(data, i + 33, nameLen);
            if (name.Length != 0) {
                var path = prefix + name;
                if ((flags & 2) != 0) Walk(r, length, extent, child, path + "/", files);
                else files.Add(new FileSource { Path = path, Offset = extent, FileSize = child });
            }
            i += len;
        }
    }

    static byte[] Extent(BinaryReader r, long length, uint lba, int size) {
        var data = new byte[size];
        var filled = 0;
        var at = (long)lba;
        while (filled < size) {
            var user = UserOf(r, length, at);
            var n = Math.Min(User, size - filled);
            Buffer.BlockCopy(user, 0, data, filled, n);
            filled += n;
            at++;
        }
        return data;
    }

    static byte[] UserOf(BinaryReader r, long length, long lba) {
        var pos = lba * Sector + UserAt;
        if (lba < 0 || pos + User > length) throw new FormatException("Binary_Car: no sample");
        r.BaseStream.Position = pos;
        var buf = r.ReadBytes(User);
        if (buf.Length != User) throw new FormatException("Binary_Car: no sample");
        return buf;
    }

    static string NameOf(byte[] rec, int at, int nameLen) {
        var n = 0;
        while (n < nameLen && rec[at + n] != (byte)';') n++;
        while (n > 0 && rec[at + n - 1] == (byte)' ') n--;
        return Encoding.ASCII.GetString(rec, at, n);
    }
}

#endregion

// Pandemonium PKG. Pairs are little-endian (offset, size). 0xFFFFFFFF is unused.
// A root entry is a folder when the next offset is 0, and those child offsets are relative to the folder.
// The first root offset is 0x800-aligned and ends the directory. The ASCII tail is not a name table.

#region Binary_Pkg

/// <summary>
/// Binary_Pkg
/// </summary>
public class Binary_Pkg : ArcBinary<Binary_Pkg> {
    const uint Unused = 0xFFFFFFFF;

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var length = r.BaseStream.Length;
        if (length < 16) throw new FormatException("Binary_Pkg: unknown magic");
        var first = r.ReadUInt32();
        if (first < 8 || first > length || (first & 0x7FF) != 0) throw new FormatException($"Binary_Pkg: unknown magic {first:X8}");
        r.BaseStream.Position = 0;
        var dir = r.ReadBytes((int)first);
        var pairs = Pairs(dir, length);
        var files = new List<FileSource>();
        var index = 0;
        var k = 0;
        while (k < pairs.Count) {
            var off = pairs[k].Off;
            var size = pairs[k].Size;
            if (off == Unused) { k++; continue; }
            if (k + 1 < pairs.Count && pairs[k + 1].Off == 0) {
                var folder = index++;
                var folderOff = off;
                k++;
                while (k < pairs.Count) {
                    var co = pairs[k].Off;
                    var cs = pairs[k].Size;
                    if (co == Unused) { k++; continue; }
                    if (co > size) break;
                    var child = index++;
                    Add(r, length, files, $"{folder:0000}/{child:0000}", (long)folderOff + co, cs);
                    k++;
                    if ((long)co + cs == size || Align((long)co + cs, 4) == size) break;
                }
                continue;
            }
            var file = index++;
            Add(r, length, files, $"{file:0000}", off, size);
            k++;
        }
        source.Files = files;
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        var size = file.FileSize;
        if (size < 0 || size > int.MaxValue || file.Offset < 0 || file.Offset + size > r.BaseStream.Length) throw new FormatException("Binary_Pkg: no sample");
        r.BaseStream.Position = file.Offset;
        var buf = r.ReadBytes((int)size);
        if (buf.Length != size) throw new FormatException("Binary_Pkg: no sample");
        return Task.FromResult<Stream>(new MemoryStream(buf));
    }

    readonly struct Pair {
        public Pair(uint off, uint size) { Off = off; Size = size; }
        public readonly uint Off;
        public readonly uint Size;
    }

    static List<Pair> Pairs(byte[] dir, long length) {
        var pairs = new List<Pair>();
        uint parentSize = 0;
        var parent = false;
        var i = 0;
        var first = dir.Length;
        while (i + 8 <= first) {
            var off = BitConverter.ToUInt32(dir, i);
            var size = BitConverter.ToUInt32(dir, i + 4);
            if (parent) {
                if ((off == Unused && size == Unused) || ((long)off <= parentSize && (long)off + size <= parentSize)) {
                    pairs.Add(new Pair(off, size));
                    i += 8;
                    if (off != Unused && ((long)off + size == parentSize || Align((long)off + size, 4) == parentSize)) parent = false;
                    continue;
                }
                parent = false;
            }
            if (off == Unused && size == Unused) {
                pairs.Add(new Pair(off, size));
                i += 8;
                continue;
            }
            if ((off & 0x7FF) != 0 || off > length || size > length || (long)off + size > length) break;
            if (pairs.Count > 0) {
                long prev = -1;
                for (var p = pairs.Count - 1; p >= 0; p--) {
                    var o = pairs[p].Off;
                    if (o != 0 && o != Unused) { prev = o; break; }
                }
                if (prev >= 0 && off < prev) break;
            }
            pairs.Add(new Pair(off, size));
            i += 8;
            if (i + 8 <= first) {
                var noff = BitConverter.ToUInt32(dir, i);
                var nsz = BitConverter.ToUInt32(dir, i + 4);
                if (noff == 0 && (nsz != 0 || (i + 16 <= first && BitConverter.ToUInt32(dir, i + 8) != 0))) {
                    parent = true;
                    parentSize = size;
                }
            }
        }
        return pairs;
    }

    static void Add(BinaryReader r, long length, List<FileSource> files, string path, long offset, uint size) {
        files.Add(new FileSource { Path = path + ExtOf(r, length, offset, size), Offset = offset, FileSize = size });
    }

    static string ExtOf(BinaryReader r, long length, long offset, uint size) {
        if (size < 2 || offset < 0 || offset + 2 > length) return "";
        var n = (int)Math.Min(12, size);
        r.BaseStream.Position = offset;
        var b = r.ReadBytes(n);
        if (b.Length >= 12 && b[0] == (byte)'R' && b[1] == (byte)'I' && b[2] == (byte)'F' && b[3] == (byte)'F') {
            if (b[8] == (byte)'W' && b[9] == (byte)'A' && b[10] == (byte)'V' && b[11] == (byte)'E') return ".wav";
            if (b[8] == (byte)'A' && b[9] == (byte)'V' && b[10] == (byte)'I' && b[11] == (byte)' ') return ".avi";
        }
        if (b.Length >= 2 && b[0] == (byte)'B' && b[1] == (byte)'M') return ".bmp";
        if (b.Length >= 4 && b[0] == (byte)'O' && b[1] == (byte)'g' && b[2] == (byte)'g' && b[3] == (byte)'S') return ".ogg";
        if (b.Length >= 4 && b[0] == (byte)'J' && b[1] == (byte)'A' && b[2] == (byte)'M' && b[3] == 0) return ".jam";
        if (b.Length >= 4 && b[0] == (byte)'S' && b[1] == (byte)'L' && b[2] == (byte)'A' && b[3] == (byte)'G') return ".sag";
        return "";
    }

    static long Align(long n, long a) => (n + a - 1) & ~(a - 1);
}

#endregion

// Pandemonium 2 SLAG. The fmt chunk says PCM. The payload is IMA ADPCM, low nibble first.
// Stereo is one byte per frame: low nibble left, high nibble right. Mono is two samples per byte.

#region Binary_Sag

/// <summary>
/// Binary_Sag
/// </summary>
public class Binary_Sag : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Sag(r, f.FileSize));

    static readonly int[] Index = [-1, -1, -1, -1, 2, 4, 6, 8, -1, -1, -1, -1, 2, 4, 6, 8];
    static readonly int[] Steps = [
        7, 8, 9, 10, 11, 12, 13, 14, 16, 17,
        19, 21, 23, 25, 28, 31, 34, 37, 41, 45,
        50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
        130, 143, 157, 173, 190, 209, 230, 253, 279, 307,
        337, 371, 408, 449, 494, 544, 598, 658, 724, 796,
        876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066,
        2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358,
        5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899,
        15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767,
    ];

    public readonly byte[] Data;

    public Binary_Sag(BinaryReader r, long fileSize) {
        if (fileSize < 44 || fileSize > int.MaxValue) throw new FormatException("Binary_Sag: unknown magic");
        var raw = r.ReadBytes((int)fileSize);
        if (raw.Length < 44) throw new FormatException("Binary_Sag: unknown magic");
        var magic = BitConverter.ToUInt32(raw, 0);
        if (magic != 0x47414C53) throw new FormatException($"Binary_Sag: unknown magic {magic:X8}");
        if (raw[8] != (byte)'W' || raw[9] != (byte)'A' || raw[10] != (byte)'V' || raw[11] != (byte)'E'
            || raw[12] != (byte)'f' || raw[13] != (byte)'m' || raw[14] != (byte)'t' || raw[15] != (byte)' '
            || raw[36] != (byte)'d' || raw[37] != (byte)'a' || raw[38] != (byte)'t' || raw[39] != (byte)'a')
            throw new FormatException("Binary_Sag: unknown magic");
        var channels = BitConverter.ToUInt16(raw, 22);
        var rate = BitConverter.ToUInt32(raw, 24);
        if (channels != 1 && channels != 2) throw new FormatException("Binary_Sag: unknown magic");
        Data = Wav(Decode(raw, 44, raw.Length - 44, channels), channels, rate);
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "AudioPlayer", Name = Path.GetFileName(file.Path), Value = new MemoryStream(Data), Tag = ".wav" }),
    ];

    static byte[] Decode(byte[] raw, int at, int count, int channels) {
        var pcm = new byte[count * 4];
        var o = 0;
        if (channels == 2) {
            var predL = 0; var idxL = 0; var predR = 0; var idxR = 0;
            for (var i = 0; i < count; i++) {
                var b = raw[at + i];
                predL = Step(predL, ref idxL, b & 0xF);
                predR = Step(predR, ref idxR, b >> 4);
                Put(pcm, ref o, predL);
                Put(pcm, ref o, predR);
            }
        }
        else {
            var pred = 0; var idx = 0;
            for (var i = 0; i < count; i++) {
                var b = raw[at + i];
                pred = Step(pred, ref idx, b & 0xF);
                Put(pcm, ref o, pred);
                pred = Step(pred, ref idx, b >> 4);
                Put(pcm, ref o, pred);
            }
        }
        return pcm;
    }

    static int Step(int pred, ref int index, int nibble) {
        var step = Steps[index];
        var diff = step >> 3;
        if ((nibble & 1) != 0) diff += step >> 2;
        if ((nibble & 2) != 0) diff += step >> 1;
        if ((nibble & 4) != 0) diff += step;
        pred = (nibble & 8) != 0 ? pred - diff : pred + diff;
        if (pred > 32767) pred = 32767;
        else if (pred < -32768) pred = -32768;
        index += Index[nibble];
        if (index < 0) index = 0;
        else if (index > 88) index = 88;
        return pred;
    }

    static void Put(byte[] pcm, ref int o, int pred) {
        pcm[o++] = (byte)pred;
        pcm[o++] = (byte)(pred >> 8);
    }

    static byte[] Wav(byte[] pcm, int channels, uint rate) {
        var wav = new byte[44 + pcm.Length];
        wav[0] = (byte)'R'; wav[1] = (byte)'I'; wav[2] = (byte)'F'; wav[3] = (byte)'F';
        PutU32(wav, 4, (uint)(36 + pcm.Length));
        wav[8] = (byte)'W'; wav[9] = (byte)'A'; wav[10] = (byte)'V'; wav[11] = (byte)'E';
        wav[12] = (byte)'f'; wav[13] = (byte)'m'; wav[14] = (byte)'t'; wav[15] = (byte)' ';
        PutU32(wav, 16, 16);
        PutU16(wav, 20, 1);
        PutU16(wav, 22, (ushort)channels);
        PutU32(wav, 24, rate);
        PutU32(wav, 28, rate * (uint)channels * 2);
        PutU16(wav, 32, (ushort)(channels * 2));
        PutU16(wav, 34, 16);
        wav[36] = (byte)'d'; wav[37] = (byte)'a'; wav[38] = (byte)'t'; wav[39] = (byte)'a';
        PutU32(wav, 40, (uint)pcm.Length);
        Buffer.BlockCopy(pcm, 0, wav, 44, pcm.Length);
        return wav;
    }

    static void PutU16(byte[] b, int at, ushort v) { b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); }
    static void PutU32(byte[] b, int at, uint v) { b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); b[at + 2] = (byte)(v >> 16); b[at + 3] = (byte)(v >> 24); }
}

#endregion

// Pandemonium 2 JAM. The body is not decoded.

#region Binary_Jam

/// <summary>
/// Binary_Jam
/// </summary>
public class Binary_Jam : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Jam(r, f.FileSize));

    public readonly uint Width;
    public readonly uint Height;
    public readonly uint A;
    public readonly uint B;
    public readonly uint C;

    public Binary_Jam(BinaryReader r, long fileSize) {
        if (fileSize < 24) throw new FormatException("Binary_Jam: unknown magic");
        var magic = r.ReadUInt32();
        if (magic != 0x004D414A) throw new FormatException($"Binary_Jam: unknown magic {magic:X8}");
        Width = r.ReadUInt32();
        Height = r.ReadUInt32();
        A = r.ReadUInt32();
        B = r.ReadUInt32();
        C = r.ReadUInt32();
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new("Binary_Jam", items: [
            new($"Width: {Width}"),
            new($"Height: {Height}"),
            new($"A: {A}"),
            new($"B: {B}"),
            new($"C: {C}"),
        ]),
    ];
}

#endregion
