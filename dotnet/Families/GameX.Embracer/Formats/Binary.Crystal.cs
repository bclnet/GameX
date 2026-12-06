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
