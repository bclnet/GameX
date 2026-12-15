using GameX;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GameX.TakeTwo.Formats.Rage;

// metadata.dat stores a PNG directory in front of the packed images. The pairs after the META timestamp are not this directory.
// Five big-endian uint32s: the image count, that count again, zero, the offset-table size, and the packed size.
// The table is that many big-endian cumulative ends, relative to the first PNG.
// Image i starts at the previous end, or at the first PNG for i = 0. Those starts are the file offsets. Pixels are not decoded.

#region Binary_MetaPng

/// <summary>
/// Binary_MetaPng
/// </summary>
public class Binary_MetaPng : IHaveMetaInfo {
    public static readonly byte[] Sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    public PngRange[] Ranges = [];

    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_MetaPng: truncated");
        return Task.FromResult<object>(Read(data));
    }

    public static Binary_MetaPng Read(byte[] data) {
        if (data == null) throw new FormatException("Binary_MetaPng: truncated");
        if (data.Length < 8 || !TryU32(data, 0, out var version) || version != 2 || data[4] != (byte)'M' || data[5] != (byte)'E' || data[6] != (byte)'T' || data[7] != (byte)'A')
            throw new FormatException("Binary_MetaPng: meta");
        for (var at = 0; (at = IndexOf(data, at)) >= 0; at++) {
            if (TryDirectory(data, at, out var ranges)) return new Binary_MetaPng { Ranges = ranges };
        }
        throw new FormatException("Binary_MetaPng: png");
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) {
        var items = new List<MetaInfo> { new($"Count: {Ranges.Length}") };
        foreach (var range in Ranges) items.Add(new($"Offset: {range.Offset} Size: {range.Size}"));
        return [new("MetaPng", items: items)];
    }

    public sealed class PngRange {
        public int Offset;
        public int Size;
    }

    static bool TryDirectory(byte[] data, int baseAt, out PngRange[] ranges) {
        ranges = null;
        var ends = new List<int>();
        var prev = int.MaxValue;
        for (var pos = baseAt - 4; pos >= 0; pos -= 4) {
            if (!TryU32(data, pos, out var v) || v <= 0 || v >= prev) break;
            ends.Add(v);
            prev = v;
        }
        ends.Reverse();
        var n = ends.Count;
        if (n == 0 || n > baseAt / 4) return false;
        var header = baseAt - n * 4 - 20;
        if (header < 0) return false;
        if (!TryU32(data, header, out var count) || count != n) return false;
        if (!TryU32(data, header + 4, out var repeat) || repeat != n) return false;
        if (!TryU32(data, header + 8, out var zero) || zero != 0) return false;
        if (!TryU32(data, header + 12, out var tableBytes) || tableBytes != n * 4) return false;
        if (!TryU32(data, header + 16, out var payload) || payload != ends[n - 1]) return false;
        if (payload > data.Length - baseAt) return false;
        var list = new PngRange[n];
        var rel = 0;
        for (var i = 0; i < n; i++) {
            var end = ends[i];
            var absS = baseAt + rel;
            var absE = baseAt + end;
            if (!PngEnds(data, absS, absE)) return false;
            list[i] = new PngRange { Offset = absS, Size = end - rel };
            rel = end;
        }
        ranges = list;
        return true;
    }

    static bool PngEnds(byte[] data, int start, int end) {
        if (start < 0 || end < start + 20 || end > data.Length) return false;
        for (var i = 0; i < Sig.Length; i++) if (data[start + i] != Sig[i]) return false;
        var pos = start + 8;
        var seen = false;
        var ln = -1;
        while (pos + 8 <= end) {
            if (!TryU32(data, pos, out ln)) return false;
            var iend = data[pos + 4] == (byte)'I' && data[pos + 5] == (byte)'E' && data[pos + 6] == (byte)'N' && data[pos + 7] == (byte)'D';
            if (ln > end - pos - 12) return false;
            pos += 12 + ln;
            if (iend) { seen = true; break; }
        }
        return seen && pos == end && ln == 0;
    }

    static int IndexOf(byte[] data, int start) {
        var last = data.Length - Sig.Length;
        for (var i = start; i <= last; i++) {
            var ok = true;
            for (var j = 0; j < Sig.Length; j++) if (data[i + j] != Sig[j]) { ok = false; break; }
            if (ok) return i;
        }
        return -1;
    }

    static bool TryU32(byte[] data, int o, out int v) {
        v = 0;
        if ((uint)o > (uint)(data.Length - 4)) return false;
        v = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(o, 4));
        return v >= 0;
    }
}

#endregion
