using OpenX.Gfx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;

namespace GameX.Embracer.Formats;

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
        if (b.Length >= 3 && b[0] == (byte)'T' && b[1] == (byte)'F' && b[2] == (byte)'B') return ".tfb";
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

// Pandemonium TFB TILER 1.01. The index chunk is skipped. The picture is 256-wide RGB after the 10 00 marker.

#region Binary_Tfb

/// <summary>
/// Binary_Tfb
/// </summary>
public class Binary_Tfb : IHaveMetaInfo, ITexture {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Tfb(r, f.FileSize));

    static readonly object Format = (TextureFormat.RGBA32, TexturePixel.Unknown);
    const int PictureWidth = 256;

    public readonly byte[] Pixels;
    public int Width { get; } = PictureWidth;
    public int Height { get; }
    public int Depth { get; } = 0;
    public int MipMaps { get; } = 1;
    public TextureFlags TexFlags { get; } = 0;

    public Binary_Tfb(BinaryReader r, long fileSize) {
        if (fileSize < 31 || fileSize > int.MaxValue) throw new FormatException("Binary_Tfb: unknown magic");
        var raw = r.ReadBytes((int)fileSize);
        if (raw.Length != fileSize) throw new FormatException("Binary_Tfb: unknown magic");
        var image = ImageAt(raw);
        Height = image.Height;
        Pixels = image.Pixels;
    }

    public T Create<T>(string platform, Func<object, T> func) => func(new TextureAsBytes(Pixels, Format, null));

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("Binary_Tfb", items: [
            new($"Width: {Width}"),
            new($"Height: {Height}"),
        ]),
    ];

    static (int Height, byte[] Pixels) ImageAt(byte[] raw) {
        if (raw.Length < 23 || Encoding.ASCII.GetString(raw, 0, 14) != "TFB TILER 1.01") throw new FormatException("Binary_Tfb: unknown magic");
        var chunk = BitConverter.ToUInt32(raw, 19);
        if (chunk < 4 || chunk > raw.Length) throw new FormatException("Binary_Tfb: unknown magic");
        var found = -1;
        var limit = raw.Length - (int)chunk - 4;
        if (limit > 23 + 4096) limit = 23 + 4096;
        for (var p = 23; p <= limit; p++) {
            var mark = p + (int)chunk;
            if (raw[mark] != 0x10 || raw[mark + 1] != 0x00) continue;
            var h = raw[mark + 2] | (raw[mark + 3] << 8);
            if (h == 0) continue;
            var pix = (long)h * PictureWidth * 3;
            if (mark + 4L + pix != raw.Length) continue;
            if (found >= 0) throw new FormatException("Binary_Tfb: unknown magic");
            found = mark;
        }
        if (found < 0) throw new FormatException("Binary_Tfb: unknown magic");
        var height = raw[found + 2] | (raw[found + 3] << 8);
        var n = height * PictureWidth * 3;
        var pixels = new byte[height * PictureWidth * 4];
        var s = found + 4;
        var d = 0;
        for (var i = 0; i < n; i += 3) {
            pixels[d++] = raw[s + i];
            pixels[d++] = raw[s + i + 1];
            pixels[d++] = raw[s + i + 2];
            pixels[d++] = 255;
        }
        return (height, pixels);
    }
}

#endregion

// Soul Reaver BIGFILE.DAT. A count, then 16-byte records (hash, size, offset, name[4]).
// An offset inside the directory is not this table.

#region Binary_SrDat

/// <summary>
/// Binary_SrDat
/// </summary>
public class Binary_SrDat : ArcBinary<Binary_SrDat> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var length = r.BaseStream.Length;
        if (length < 20) throw new FormatException("Binary_SrDat: unknown magic");
        var count = r.ReadUInt32();
        if (count < 1 || count > 100000) throw new FormatException($"Binary_SrDat: unknown magic {count:X8}");
        var dir = 4L + (long)count * 16;
        if (dir > length) throw new FormatException("Binary_SrDat: unknown magic");
        var files = new List<FileSource>((int)count);
        for (var i = 0; i < count; i++) {
            var hash = r.ReadUInt32();
            var size = r.ReadUInt32();
            var offset = r.ReadUInt32();
            var name = RecordName(r.ReadBytes(4));
            if ((long)offset < dir || (long)offset + size > length) throw new FormatException("Binary_SrDat: unknown magic");
            var label = name.Length > 0 ? name : $"{hash:X8}";
            files.Add(new FileSource { Path = $"{i:D4}.{label}", Offset = offset, FileSize = size });
        }
        source.Files = files;
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        var size = file.FileSize;
        if (size < 0 || size > int.MaxValue || file.Offset < 0 || file.Offset + size > r.BaseStream.Length) throw new FormatException("Binary_SrDat: truncated");
        r.BaseStream.Position = file.Offset;
        var buf = r.ReadBytes((int)size);
        if (buf.Length != size) throw new FormatException("Binary_SrDat: truncated");
        return Task.FromResult<Stream>(new MemoryStream(buf));
    }

    static string RecordName(byte[] b) {
        var n = 0;
        while (n < b.Length && b[n] != 0) {
            if (b[n] < 32 || b[n] > 126) return "";
            n++;
        }
        return Encoding.ASCII.GetString(b, 0, n);
    }
}

#endregion

// Blood Omen 2 goefile. Magic goefile and version 1. A block size includes its 12-byte header.
// The name is 8 bytes, stopped at the first 0. Blocks tile the file from offset 16.

#region Binary_Goe

/// <summary>
/// Binary_Goe
/// </summary>
public class Binary_Goe : ArcBinary<Binary_Goe> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var length = r.BaseStream.Length;
        if (length < 16 || length > uint.MaxValue) throw new FormatException("Binary_Goe: unknown magic");
        var magic = r.ReadBytes(8);
        if (magic.Length != 8 || !magic.AsSpan().SequenceEqual("goefile\0"u8)) throw new FormatException("Binary_Goe: unknown magic");
        var declared = r.ReadUInt32();
        var version = r.ReadUInt32();
        if (declared != length || version != 1) throw new FormatException("Binary_Goe: unknown magic");
        var files = new List<FileSource>();
        var pos = 16L;
        while (pos < length) {
            if (files.Count >= 1000000) throw new FormatException("Binary_Goe: unknown magic");
            if (pos + 12 > length) throw new FormatException("Binary_Goe: unknown magic");
            r.BaseStream.Position = pos;
            var nameBytes = r.ReadBytes(8);
            if (nameBytes.Length != 8) throw new FormatException("Binary_Goe: unknown magic");
            var block = r.ReadUInt32();
            if (block < 12 || pos + block > length) throw new FormatException("Binary_Goe: unknown magic");
            var name = GoeName(nameBytes);
            var path = name.Length > 0 ? $"{files.Count:D4}.{name}" : $"{files.Count:D4}";
            files.Add(new FileSource { Path = path, Offset = pos, FileSize = block });
            pos += block;
        }
        if (pos != length) throw new FormatException("Binary_Goe: unknown magic");
        source.Files = files;
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        var size = file.FileSize;
        if (size < 0 || size > int.MaxValue || file.Offset < 0 || file.Offset + size > r.BaseStream.Length) throw new FormatException("Binary_Goe: truncated");
        r.BaseStream.Position = file.Offset;
        var buf = r.ReadBytes((int)size);
        if (buf.Length != size) throw new FormatException("Binary_Goe: truncated");
        return Task.FromResult<Stream>(new MemoryStream(buf));
    }

    static string GoeName(byte[] b) {
        var n = 0;
        while (n < b.Length && b[n] != 0) {
            if (b[n] < 32 || b[n] > 126) throw new FormatException("Binary_Goe: unknown magic");
            n++;
        }
        return Encoding.ASCII.GetString(b, 0, n);
    }
}

#endregion

// Blood Omen 2 rkv. Version 1. A language name, then group names, then the file table.
// A payload starts at dataOffset plus sector*2048.
// The next sector is the previous sector plus the 2048-byte span of the previous size.

#region Binary_Rkv

/// <summary>
/// Binary_Rkv
/// </summary>
public class Binary_Rkv : ArcBinary<Binary_Rkv> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var length = r.BaseStream.Length;
        if (length < 12) throw new FormatException("Binary_Rkv: unknown magic");
        var version = r.ReadUInt32();
        var dataOffset = r.ReadUInt32();
        var langCount = r.ReadUInt32();
        if (version != 1 || dataOffset > length || dataOffset < r.BaseStream.Position || langCount < 1 || langCount > 32) throw new FormatException("Binary_Rkv: unknown magic");
        for (var lang = 0; lang < langCount; lang++) {
            var nlen = NeedU32(r, dataOffset);
            if (nlen < 1 || nlen > 64) throw new FormatException("Binary_Rkv: unknown magic");
            RkvName(NeedBytes(r, dataOffset, (int)nlen));
            var groupCount = NeedU32(r, dataOffset);
            if (groupCount < 1 || groupCount > 32) throw new FormatException("Binary_Rkv: unknown magic");
            for (var g = 0; g < groupCount; g++) {
                nlen = NeedU32(r, dataOffset);
                if (nlen < 1 || nlen > 64) throw new FormatException("Binary_Rkv: unknown magic");
                RkvName(NeedBytes(r, dataOffset, (int)nlen));
            }
        }
        var fileCount = NeedU32(r, dataOffset);
        NeedU32(r, dataOffset);
        if (fileCount < 1 || fileCount > 1000000) throw new FormatException("Binary_Rkv: unknown magic");
        var files = new List<FileSource>((int)fileCount);
        var seen = new HashSet<string>();
        uint prevSector = 0, prevSize = 0;
        var havePrev = false;
        for (var i = 0; i < fileCount; i++) {
            var nlen = NeedU32(r, dataOffset);
            if (nlen < 1 || nlen > 1024) throw new FormatException("Binary_Rkv: unknown magic");
            var name = RkvName(NeedBytes(r, dataOffset, (int)nlen));
            var flags = NeedU32(r, dataOffset);
            var sector = NeedU32(r, dataOffset);
            var size = NeedU32(r, dataOffset);
            var tail = NeedU32(r, dataOffset);
            if (flags != 1 || size < 1 || tail != 0) throw new FormatException("Binary_Rkv: unknown magic");
            if (havePrev) {
                var expect = (ulong)prevSector + ((ulong)prevSize + 2047) / 2048;
                if (sector != expect) throw new FormatException("Binary_Rkv: unknown magic");
            }
            var span = (ulong)sector * 2048;
            var offset = (ulong)dataOffset + span;
            if (offset > (ulong)long.MaxValue || offset > (ulong)length || (ulong)size > (ulong)length - offset) throw new FormatException("Binary_Rkv: unknown magic");
            var path = name.Length > 0 ? name : sector.ToString();
            if (!seen.Add(path)) {
                path = $"{path}~{sector}";
                if (!seen.Add(path)) throw new FormatException("Binary_Rkv: unknown magic");
            }
            files.Add(new FileSource { Path = path, Offset = (long)offset, FileSize = size });
            prevSector = sector;
            prevSize = size;
            havePrev = true;
        }
        if (r.BaseStream.Position > dataOffset) throw new FormatException("Binary_Rkv: unknown magic");
        source.Files = files;
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        var size = file.FileSize;
        if (size < 0 || size > int.MaxValue || file.Offset < 0 || file.Offset + size > r.BaseStream.Length) throw new FormatException("Binary_Rkv: truncated");
        r.BaseStream.Position = file.Offset;
        var buf = r.ReadBytes((int)size);
        if (buf.Length != size) throw new FormatException("Binary_Rkv: truncated");
        return Task.FromResult<Stream>(new MemoryStream(buf));
    }

    static uint NeedU32(BinaryReader r, uint dataOffset) {
        if (r.BaseStream.Position + 4 > dataOffset) throw new FormatException("Binary_Rkv: unknown magic");
        return r.ReadUInt32();
    }

    static byte[] NeedBytes(BinaryReader r, uint dataOffset, int n) {
        if (n < 0 || r.BaseStream.Position + n > dataOffset) throw new FormatException("Binary_Rkv: unknown magic");
        var b = r.ReadBytes(n);
        if (b.Length != n) throw new FormatException("Binary_Rkv: unknown magic");
        return b;
    }

    static string RkvName(byte[] b) {
        for (var i = 0; i < b.Length; i++)
            if (b[i] < 32 || b[i] > 126) throw new FormatException("Binary_Rkv: unknown magic");
        return Encoding.ASCII.GetString(b);
    }
}

#endregion

// Blood Omen 2 !WAR. A 128-byte header, version 3, then width*height tightly packed
// 32-bit pixels. The masks are R, G, B, A. LoK:BO2 .raw only.

#region Binary_War

/// <summary>
/// Binary_War
/// </summary>
public class Binary_War : IHaveMetaInfo, ITexture {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_War(r, f.FileSize));

    static readonly object Format = (TextureFormat.RGBA32, TexturePixel.Unknown);
    static readonly int[] ZeroAt = [68, 72, 84, 88, 92, 96, 100, 104, 108, 120, 124];

    public readonly byte[] Pixels;
    public int Width { get; }
    public int Height { get; }
    public int Depth { get; } = 0;
    public int MipMaps { get; } = 1;
    public TextureFlags TexFlags { get; } = 0;

    public Binary_War(BinaryReader r, long fileSize) {
        if (fileSize < 128 || fileSize > int.MaxValue) throw new FormatException("Binary_War: unknown magic");
        var raw = r.ReadBytes((int)fileSize);
        if (raw.Length != fileSize || raw[0] != (byte)'!' || raw[1] != (byte)'W' || raw[2] != (byte)'A' || raw[3] != (byte)'R') throw new FormatException("Binary_War: unknown magic");
        var header = U(raw, 4);
        var pixels = U(raw, 8);
        var version = U(raw, 12);
        var flags = U(raw, 16);
        var width = U(raw, 20);
        var height = U(raw, 24);
        var stride = U(raw, 28);
        var bpp = U(raw, 32);
        var count = (long)width * height * 4;
        if (header != 128 || version != 3 || flags != 0x20000 || bpp != 32
            || U(raw, 36) != 8 || U(raw, 40) != 8 || U(raw, 44) != 8 || U(raw, 48) != 8
            || U(raw, 52) != 0xFF000000 || U(raw, 56) != 0xFF || U(raw, 60) != 0xFF00 || U(raw, 64) != 0xFF0000
            || U(raw, 112) != 1 || U(raw, 116) != 1
            || width < 1 || height < 1 || stride != (long)width * 4
            || pixels != count || fileSize != 128 + count) throw new FormatException("Binary_War: unknown magic");
        foreach (var at in ZeroAt)
            if (U(raw, at) != 0) throw new FormatException("Binary_War: unknown magic");
        Width = (int)width;
        Height = (int)height;
        Pixels = new byte[count];
        Buffer.BlockCopy(raw, 128, Pixels, 0, (int)count);
    }

    public T Create<T>(string platform, Func<object, T> func) => func(new TextureAsBytes(Pixels, Format, null));

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("Binary_War", items: [
            new($"Width: {Width}"),
            new($"Height: {Height}"),
        ]),
    ];

    static uint U(byte[] raw, int at) => BitConverter.ToUInt32(raw, at);
}

#endregion

// Blood Omen 2 san. Version 1. A slice count, a track count, and a stride.
// (tracks - 1) 16-byte records follow the 32-byte header. Each record offset
// is inside that stride. The rest of the file is slices of the stride, and those bytes are not decoded.

#region Binary_San

/// <summary>
/// Binary_San
/// </summary>
public class Binary_San : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_San(r, f.FileSize));

    public readonly uint Frames;
    public readonly uint Tracks;
    public readonly uint Stride;

    public Binary_San(BinaryReader r, long fileSize) {
        if (fileSize < 32) throw new FormatException("Binary_San: unknown magic");
        var version = r.ReadUInt32();
        var frames = r.ReadUInt32();
        var tracks = r.ReadUInt32();
        var stride = r.ReadUInt32();
        if (version != 1 || frames < 1 || frames > 1000000 || tracks < 1 || tracks > 1000000 || stride < 1 || stride > 1000000
            || r.ReadUInt32() != 0 || r.ReadUInt32() != 0 || r.ReadUInt32() != 0) throw new FormatException("Binary_San: unknown magic");
        r.ReadUInt32();
        var recs = tracks - 1;
        var body = 32L + (long)recs * 16 + (long)frames * stride;
        if (body != fileSize) throw new FormatException("Binary_San: unknown magic");
        var raw = r.ReadBytes((int)(recs * 16));
        if (raw.Length != recs * 16) throw new FormatException("Binary_San: unknown magic");
        var prev = -1L;
        for (var i = 0; i < recs; i++) {
            var at = i * 16;
            var offset = BitConverter.ToUInt32(raw, at);
            var flag = BitConverter.ToUInt32(raw, at + 4);
            var zero = BitConverter.ToUInt32(raw, at + 8);
            if (offset >= stride || offset <= prev || (flag != 0 && flag != 0x800000) || zero != 0) throw new FormatException("Binary_San: unknown magic");
            prev = offset;
        }
        Frames = frames;
        Tracks = tracks;
        Stride = stride;
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new("Binary_San", items: [
            new($"Frames: {Frames}"),
            new($"Tracks: {Tracks}"),
            new($"Stride: {Stride}"),
        ]),
    ];
}

#endregion

// Soul Reaver remaster SRM. Magic SRM and version 1. A material byte is 1-based.
// UV is u/255 and 1-(v/255). Faces are stored reversed. Positions stay as stored.

#region Binary_Srm

/// <summary>
/// Binary_Srm
/// </summary>
public class Binary_Srm : IHaveMetaInfo {
    public readonly string[] Materials;
    public readonly string[] Textures;
    public readonly Vector3[] Positions;
    public readonly Vector2[] UVs;
    public readonly int[] Indices;
    public readonly (int Start, int Count)[] Ranges;

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var srm = new Binary_Srm(r, f.FileSize);
        srm.FixTexturePaths(s, f?.Path);
        return Task.FromResult<object>(srm);
    }

    public Binary_Srm(BinaryReader r, long fileSize) {
        if (fileSize < 8 || fileSize > int.MaxValue) throw new FormatException("Binary_Srm: unknown magic");
        var raw = r.ReadBytes((int)fileSize);
        if (raw.Length != fileSize) throw new FormatException("Binary_Srm: unknown magic");
        if (raw[0] != (byte)'S' || raw[1] != (byte)'R' || raw[2] != (byte)'M') throw new FormatException("Binary_Srm: unknown magic");
        if (raw[3] != 1) throw new FormatException($"Binary_Srm: version {raw[3]}");
        var p = 4;
        void Need(long n) { if (n < 0 || p + n > raw.Length) throw new FormatException("Binary_Srm: truncated"); }
        uint TakeU32() { Need(4); var v = BitConverter.ToUInt32(raw, p); p += 4; return v; }
        var shaders = TakeU32();
        Need((long)shaders * 44);
        p += (int)((long)shaders * 44);
        var nTex = TakeU32();
        if (nTex > 100000) throw new FormatException("Binary_Srm: truncated");
        Materials = new string[nTex];
        Textures = new string[nTex];
        for (var i = 0; i < nTex; i++) {
            Need(32);
            Materials[i] = TexName(raw, p);
            Textures[i] = "";
            p += 32;
        }
        var extra = TakeU32();
        var bones = 32L + extra;
        Need(bones * 48);
        p += (int)(bones * 48);
        Need(4);
        if (BitConverter.ToUInt32(raw, p) == 0x80000000) p += 4;
        Need(128);
        p += 128;
        var nVert = TakeU32();
        var faceCount = TakeU32();
        if ((faceCount % 3) != 0) throw new FormatException("Binary_Srm: truncated");
        var body = (long)nVert * 32 + (long)faceCount * 2;
        if (p + body != raw.Length) throw new FormatException("Binary_Srm: truncated");
        Positions = new Vector3[nVert];
        UVs = new Vector2[nVert];
        var mats = new byte[nVert];
        for (var i = 0; i < nVert; i++) {
            Positions[i] = new Vector3(BitConverter.ToSingle(raw, p), BitConverter.ToSingle(raw, p + 4), BitConverter.ToSingle(raw, p + 8));
            mats[i] = raw[p + 19];
            UVs[i] = new Vector2(raw[p + 23] / 255f, 1f - raw[p + 27] / 255f);
            p += 32;
        }
        var groups = new List<int>[nTex];
        for (var i = 0; i < nTex; i++) groups[i] = new List<int>();
        var faces = faceCount / 3;
        for (var i = 0; i < faces; i++) {
            var a = BitConverter.ToUInt16(raw, p);
            var b = BitConverter.ToUInt16(raw, p + 2);
            var c = BitConverter.ToUInt16(raw, p + 4);
            p += 6;
            if (a >= nVert || b >= nVert || c >= nVert) throw new FormatException("Binary_Srm: index");
            var mat = mats[a];
            if (mat < 1 || mat > nTex) throw new FormatException("Binary_Srm: material");
            var g = groups[mat - 1];
            g.Add(c);
            g.Add(b);
            g.Add(a);
        }
        var indices = new List<int>();
        Ranges = new (int Start, int Count)[nTex];
        for (var i = 0; i < nTex; i++) {
            Ranges[i] = (indices.Count, groups[i].Count);
            indices.AddRange(groups[i]);
        }
        Indices = [.. indices];
    }

    public void FixTexturePaths(Archive source, string modelPath) {
        if (Materials == null) return;
        var disc = Disc(modelPath);
        var arcName = source?.Name;
        for (var i = 0; i < Materials.Length; i++) {
            var stem = Materials[i] ?? "";
            string hit = null;
            if (stem.Length > 0 && !Digits(stem) && source != null)
                foreach (var candidate in Candidates(disc, stem))
                    if (source.Contains(candidate)) { hit = candidate; break; }
            var fallback = stem.Length > 0 && !Digits(stem) ? Tex(disc, stem, "_D.DDS") : "";
            Textures[i] = hit != null && !string.IsNullOrEmpty(arcName) ? arcName + ":" + hit : hit ?? fallback;
        }
    }

    static string Disc(string path) {
        if (string.IsNullOrEmpty(path)) return "";
        var norm = path.Replace('\\', '/');
        var slash = norm.LastIndexOf('/');
        var dir = slash >= 0 ? norm.Substring(0, slash) : "";
        var up = dir.LastIndexOf('/');
        return up >= 0 ? dir.Substring(0, up) : "";
    }

    static string Tex(string disc, string stem, string suffix) {
        var name = "TEX/" + stem + suffix;
        return disc.Length > 0 ? disc + "/" + name : name;
    }

    static IEnumerable<string> Candidates(string disc, string stem) {
        yield return Tex(disc, stem, "_D.DDS");
        yield return Tex(disc, stem, "_D.dds");
        yield return Tex(disc, stem, ".DDS");
        yield return Tex(disc, stem, ".dds");
    }

    static bool Digits(string s) {
        foreach (var c in s) if (c < '0' || c > '9') return false;
        return true;
    }

    static string TexName(byte[] raw, int p) {
        var n = 0;
        while (n < 31 && raw[p + n] != 0 && raw[p + n] < 128) n++;
        return Encoding.ASCII.GetString(raw, p, n);
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Object", Name = file != null ? Path.GetFileNameWithoutExtension(file.Path) : "srm", Value = this }),
        new("Binary_Srm", items: [
            new($"Vertices: {Positions.Length}"),
            new($"Triangles: {Indices.Length / 3}"),
            new($"Textures: {Materials.Length}"),
        ]),
    ];
}

#endregion
