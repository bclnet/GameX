using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace GameX.RenderWare.Formats.RenderWare;

// GTA III / Vice City version 1 is the directory-at-end form: the sibling .dir has no header and is read to its last byte.
// San Andreas version 2 starts with VER2, then the count, then the entries. A sector is 2048 bytes.
// Bad magic or a short directory throws. ReadData returns one entry and does not read the rest of the img.

#region Binary_RenderWare

/// <summary>
/// Binary_RenderWare
/// </summary>
public class Binary_RenderWare : ArcBinary<Binary_RenderWare> {
    const int Sector = 2048;

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        if (r.BaseStream.Length < 4) throw new FormatException("Binary_RenderWare: bad magic");
        var magic = r.ReadBytes(4);
        if (magic.Length < 4) throw new FormatException("Binary_RenderWare: bad magic");
        source.Files = magic[0] == (byte)'V' && magic[1] == (byte)'E' && magic[2] == (byte)'R' && magic[3] == (byte)'2'
            ? ReadVer2(r)
            : ReadDir(source, r.BaseStream.Length);
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        var size = file.PackedSize;
        if (file.Offset < 0 || size < 0 || size > int.MaxValue || file.Offset > r.BaseStream.Length || size > r.BaseStream.Length - file.Offset)
            throw new FormatException("Binary_RenderWare: short directory");
        r.BaseStream.Position = file.Offset;
        var buf = r.ReadBytes((int)size);
        if (buf.Length != size) throw new FormatException("Binary_RenderWare: short directory");
        return Task.FromResult<Stream>(new MemoryStream(buf));
    }

    static List<FileSource> ReadVer2(BinaryReader r) {
        var length = r.BaseStream.Length;
        if (length < 8) throw new FormatException("Binary_RenderWare: short directory");
        var count = r.ReadUInt32();
        if (count > int.MaxValue || 8L + (long)count * 32L > length) throw new FormatException("Binary_RenderWare: short directory");
        var files = new List<FileSource>((int)count);
        for (var i = 0; i < count; i++) {
            var offset = r.ReadUInt32();
            var streaming = r.ReadUInt16();
            var stored = r.ReadUInt16();
            var name = r.ReadBytes(24);
            if (name.Length != 24) throw new FormatException("Binary_RenderWare: short directory");
            var storedSectors = stored != 0 ? stored : streaming;
            var logicalSectors = streaming != 0 ? streaming : stored;
            files.Add(Entry(i, name, offset, logicalSectors, storedSectors, length));
        }
        return files;
    }

    static List<FileSource> ReadDir(BinaryArchive source, long imgLength) {
        var path = DirOf(source.BinPath);
        if (string.IsNullOrEmpty(path)) throw new FormatException("Binary_RenderWare: bad magic");
        Stream s = null;
        if (File.Exists(path)) s = File.OpenRead(path);
        else if (source.Vfx != null && source.Vfx.FileExists(path)) s = source.Vfx.Open(path);
        if (s == null) throw new FormatException("Binary_RenderWare: bad magic");
        using (s)
        using (var r = new BinaryReader(s)) {
            var length = s.Length;
            if (length == 0 || length % 32 != 0 || length / 32 > int.MaxValue) throw new FormatException("Binary_RenderWare: short directory");
            var count = (int)(length / 32);
            var files = new List<FileSource>(count);
            for (var i = 0; i < count; i++) {
                var offset = r.ReadUInt32();
                var size = r.ReadUInt32();
                var name = r.ReadBytes(24);
                if (name.Length != 24) throw new FormatException("Binary_RenderWare: short directory");
                files.Add(Entry(i, name, offset, size, size, imgLength));
            }
            return files;
        }
    }

    static FileSource Entry(int id, byte[] name, uint sector, uint logical, uint stored, long imgLength) {
        var offset = (long)sector * Sector;
        var packed = (long)stored * Sector;
        if (offset < 0 || packed < 0 || offset > imgLength || packed > imgLength - offset) throw new FormatException("Binary_RenderWare: short directory");
        return new FileSource { Id = id, Path = NameOf(name), Offset = offset, FileSize = (long)logical * Sector, PackedSize = packed };
    }

    static string NameOf(byte[] raw) {
        var n = Array.IndexOf(raw, (byte)0);
        if (n < 0) n = raw.Length;
        return Encoding.ASCII.GetString(raw, 0, n);
    }

    static string DirOf(string path) => string.IsNullOrEmpty(path) ? null : Path.ChangeExtension(path, ".dir");
}

#endregion
