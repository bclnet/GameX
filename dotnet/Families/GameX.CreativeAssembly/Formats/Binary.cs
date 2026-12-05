using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace GameX.CreativeAssembly.Formats;

// PFH pack. List reads the index, not the body. Version-byte 0x40 is a PFH3 absolute offset.
// Flag 0x40 is a per-file timestamp. PFH5 does not skip the 20-byte extended header.
// An encrypted index and a compressed payload are not decoded.

#region Binary_CreativeAssembly

/// <summary>
/// Binary_CreativeAssembly
/// </summary>
public class Binary_CreativeAssembly : ArcBinary<Binary_CreativeAssembly> {
    const uint Extended = 0x100;
    const uint EncryptedIndex = 0x80;
    const uint Timestamps = 0x40;
    const uint CompressedData = 0x20;
    const uint EncryptedData = 0x10;
    const long IndexMax = 256L * 1024 * 1024;

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        source.Files = Load(r);
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        if (file.Flags != 0) throw new NotSupportedException("Binary_CreativeAssembly: encrypted");
        if (file.Compressed != 0) throw new NotSupportedException("Binary_CreativeAssembly: compressed");
        if (file.Offset < 0 || file.FileSize < 0 || file.FileSize > int.MaxValue) throw Trunc();
        var n = (int)file.FileSize;
        if (r.BaseStream.Length - file.Offset < n) throw Trunc();
        r.BaseStream.Position = file.Offset;
        var bytes = r.ReadBytes(n);
        if (bytes.Length != n) throw Trunc();
        return Task.FromResult<Stream>(new MemoryStream(bytes));
    }

    static List<FileSource> Load(BinaryReader r) {
        var s = r.BaseStream;
        s.Position = 0;
        var length = s.Length;
        if (length < 4) throw Magic(null);
        var pre = r.ReadBytes(3);
        if (pre.Length == 3 && pre[0] == (byte)'M' && pre[1] == (byte)'F' && pre[2] == (byte)'H') {
            if (length < 12) throw Trunc();
            s.Position = 8;
        }
        else s.Position = 0;
        if (length - s.Position < 8) throw Magic(null);
        var raw = r.ReadBytes(4);
        if (raw[0] != (byte)'P' || raw[1] != (byte)'F' || raw[2] != (byte)'H') throw Magic(raw);
        var version = (char)(raw[3] & 0x3F);
        var aligned = (raw[3] & 0x40) != 0 && version == '3';
        if (version != '0' && version != '2' && version != '3' && version != '4' && version != '5' && version != '6') throw Magic(raw);
        var bits = r.ReadUInt32() & ~15u;
        if (length - s.Position < 16) throw Trunc();
        var packCount = r.ReadUInt32();
        var packSize = r.ReadUInt32();
        var fileCount = r.ReadUInt32();
        var fileIndexSize = r.ReadUInt32();
        if (version == '2' || version == '3') {
            if (length - s.Position < 8) throw Trunc();
            r.ReadUInt64();
        }
        else if (version != '0') {
            if (length - s.Position < 4) throw Trunc();
            r.ReadUInt32();
            var extra = version == '6' ? 280 : version == '4' && (bits & Extended) != 0 ? 20 : 0;
            if (extra != 0) {
                if (length - s.Position < extra) throw Trunc();
                s.Position += extra;
            }
        }
        if ((bits & EncryptedIndex) != 0) throw new NotSupportedException("Binary_CreativeAssembly: encrypted");
        if (fileCount > int.MaxValue) throw Trunc();
        if ((packCount != 0 && packCount > packSize) || (fileCount != 0 && fileCount > fileIndexSize)) throw Trunc();
        var indexLen = (long)packSize + fileIndexSize;
        if (indexLen > IndexMax || s.Position > length || indexLen > length - s.Position) throw Trunc();
        var index = r.ReadBytes((int)indexLen);
        var dataStart = s.Position;
        var p = 0;
        var files = new List<FileSource>();
        long cursor = dataStart;
        var timestamps = (bits & Timestamps) != 0;
        var compData = (bits & CompressedData) != 0 && version == '3';
        var encrypted = (bits & EncryptedData) != 0 ? 1 : 0;

        uint U32() {
            if (p + 4 > index.Length) throw Trunc();
            var v = BitConverter.ToUInt32(index, p);
            p += 4;
            return v;
        }
        ulong U64() {
            if (p + 8 > index.Length) throw Trunc();
            var v = BitConverter.ToUInt64(index, p);
            p += 8;
            return v;
        }
        string Z() {
            var start = p;
            while (p < index.Length && index[p] != 0) p++;
            if (p >= index.Length) throw Trunc();
            var text = Encoding.UTF8.GetString(index, start, p - start).Replace('\\', '/');
            p++;
            return text;
        }

        for (var i = 0u; i < packCount; i++) Z();
        if ((long)p != packSize) throw Trunc();
        for (var i = 0u; i < fileCount; i++) {
            long offset;
            var compressed = 0;
            if (aligned) offset = (long)U64();
            else offset = cursor;
            uint full = 0;
            if (compData) full = U32();
            var size = U32();
            if (timestamps && version != '0') {
                if (version == '2' || version == '3') U64();
                else U32();
            }
            if (version == '5' || version == '6') {
                if (p >= index.Length) throw Trunc();
                compressed = index[p++] != 0 ? 1 : 0;
            }
            if (compData && full != size) compressed = 1;
            var path = Z();
            if (!aligned) cursor += size;
            var end = offset + (long)size;
            if (offset < 0 || end < offset || end > length) throw Trunc();
            files.Add(new FileSource {
                Id = (int)i,
                Path = path,
                Offset = offset,
                FileSize = size,
                PackedSize = size,
                Compressed = compressed,
                Flags = encrypted,
            });
        }
        if ((long)p != index.Length) throw Trunc();
        return files;
    }

    static FormatException Magic(byte[] raw) => new(raw == null || raw.Length < 4
        ? "Binary_CreativeAssembly: unknown magic"
        : $"Binary_CreativeAssembly: unknown magic {BitConverter.ToUInt32(raw, 0):X8}");
    static FormatException Trunc() => new("Binary_CreativeAssembly: truncated");
}

#endregion
