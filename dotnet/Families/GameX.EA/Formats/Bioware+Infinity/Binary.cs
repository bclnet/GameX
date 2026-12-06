using GameX.Uncore.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace GameX.EA.Formats.Infinity;

static class KeyPath {
    internal static string Bif(string binPath, string rel) {
        var dir = Path.GetDirectoryName(binPath) ?? "";
        var full = Path.GetFullPath(Path.Combine(dir, rel));
        if (File.Exists(full)) return full;
        var parent = Path.GetDirectoryName(dir);
        var folder = Path.GetFileName(dir);
        var slash = rel.Replace('\\', '/');
        if (!string.IsNullOrEmpty(parent) && slash.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase))
            return Path.GetFullPath(Path.Combine(parent, rel));
        return full;
    }
}


#region Binary_Key

/// <summary>
/// Infinity Engine chitin.key, BIFF V1, and block-compressed BIFC V1.0.
/// 8-byte resref. Locator low 14 bits are the file index. Bits 31-20 are the bif index.
/// Bits 19-14 name a tileset row in the bif table.
/// </summary>
public class Binary_Key : ArcBinary<Binary_Key> {
    const uint KEY_MAGIC = 0x2059454B; // "KEY "
    const uint KEY_VERSION = 0x20203156; // "V1  "
    const uint BIFF_MAGIC = 0x46464942; // "BIFF"
    const uint BIFF_VERSION = 0x20203156; // "V1  "
    const uint BIFC_MAGIC = 0x43464942; // "BIFC"
    const uint BIFC_VERSION = 0x302E3156; // "V1.0"

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var files = new List<FileSource>();
        var magic = source.Magic = r.ReadUInt32();
        if (magic == KEY_MAGIC) ReadKey(source, r, files);
        else if (magic == BIFF_MAGIC) ReadBiff(source, r, files, null, null, null, null, true);
        else if (magic == BIFC_MAGIC) ReadBifc(source, r, files, null, null, null, null, true);
        else throw new FormatException($"Unknown File Type {magic}");
        source.Files = files;
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        if (file.Tag is string path) return Task.FromResult(ReadPath(source, path, file.Offset, file.FileSize));
        if (source.Tag is byte[] inflated) return Task.FromResult<Stream>(new MemoryStream(Slice(inflated, file.Offset, file.FileSize)));
        if (source.Magic == BIFC_MAGIC) {
            r.Seek(0);
            var magic = r.ReadUInt32();
            if (magic != BIFC_MAGIC) throw new FormatException($"Unknown File Type {magic}");
            return Task.FromResult<Stream>(new MemoryStream(Slice(InflateBifc(r), file.Offset, file.FileSize)));
        }
        r.Seek(file.Offset);
        return Task.FromResult<Stream>(new MemoryStream(r.ReadBytes((int)file.FileSize)));
    }

    static void ReadKey(BinaryArchive source, BinaryReader r, List<FileSource> files) {
        var version = r.ReadUInt32();
        if (version != KEY_VERSION) throw new FormatException("BAD MAGIC");
        source.Version = version;
        var bifCount = r.ReadUInt32();
        var resourceCount = r.ReadUInt32();
        var bifOffset = r.ReadUInt32();
        var resourceOffset = r.ReadUInt32();

        var raw = new List<(uint nameOfs, ushort nameLen)>();
        r.Seek(bifOffset);
        for (var i = 0u; i < bifCount; i++) {
            _ = r.ReadUInt32();
            var nameOfs = r.ReadUInt32();
            var nameLen = r.ReadUInt16();
            _ = r.ReadUInt16();
            raw.Add((nameOfs, nameLen));
        }
        var bifs = new List<string>(raw.Count);
        foreach (var s in raw) bifs.Add(ReadName(r, s.nameOfs, s.nameLen));

        var byBif = new Dictionary<int, Dictionary<int, (string resref, ushort type)>>();
        var byTile = new Dictionary<int, Dictionary<int, (string resref, ushort type)>>();
        r.Seek(resourceOffset);
        for (var i = 0u; i < resourceCount; i++) {
            var resref = ResRef(r.ReadBytes(8));
            var resType = r.ReadUInt16();
            var locator = r.ReadUInt32();
            var tile = (int)((locator >> 14) & 0x3F);
            var bif = (int)((locator >> 20) & 0xFFF);
            var table = tile != 0 ? byTile : byBif;
            var index = tile != 0 ? tile : (int)(locator & 0x3FFF);
            if (!table.TryGetValue(bif, out var map)) table[bif] = map = new Dictionary<int, (string, ushort)>();
            if (!map.ContainsKey(index)) map[index] = (resref, resType);
        }

        for (var i = 0; i < bifs.Count; i++) {
            var rel = bifs[i];
            if (!TryLocateBif(source, rel, out var stream, out var tag)) continue;
            if (!byBif.TryGetValue(i, out var map)) map = new Dictionary<int, (string, ushort)>();
            if (!byTile.TryGetValue(i, out var tiles)) tiles = new Dictionary<int, (string, ushort)>();
            using (stream) OpenBif(source, files, stream, tag, rel, map, tiles);
        }
    }

    // KeyPath keeps the NWN parent-folder bif. A relative BinPath then opens through the archive VFS.
    static bool TryLocateBif(BinaryArchive source, string rel, out Stream stream, out string tag) {
        var full = KeyPath.Bif(source.BinPath, rel);
        if (File.Exists(full)) { stream = File.OpenRead(full); tag = full; return true; }
        var dir = Path.GetDirectoryName(source.BinPath) ?? "";
        var joined = Path.Combine(dir, rel).Replace('\\', '/');
        stream = source.Vfx?.Open(joined, null);
        tag = joined;
        return stream != null;
    }

    static void OpenBif(BinaryArchive source, List<FileSource> files, Stream stream, string tag, string rel, Dictionary<int, (string resref, ushort type)> map, Dictionary<int, (string resref, ushort type)> tiles) {
        using var br = new BinaryReader(stream);
        var magic = br.ReadUInt32();
        if (magic == BIFF_MAGIC) ReadBiff(source, br, files, rel, tag, map, tiles, false);
        else if (magic == BIFC_MAGIC) ReadBifc(source, br, files, rel, tag, map, tiles, false);
        else throw new FormatException($"Unknown File Type {magic}");
    }

    static void ReadBifc(BinaryArchive source, BinaryReader r, List<FileSource> files, string rel, string tagPath, Dictionary<int, (string resref, ushort type)> map, Dictionary<int, (string resref, ushort type)> tiles, bool setVersion) {
        var inflated = InflateBifc(r);
        if (setVersion && source.Tag is not System.Collections.IDictionary) source.Tag = inflated;
        using var inner = new BinaryReader(new MemoryStream(inflated));
        var magic = inner.ReadUInt32();
        if (magic != BIFF_MAGIC) throw new FormatException($"Unknown File Type {magic}");
        ReadBiff(source, inner, files, rel, tagPath, map, tiles, setVersion);
    }

    static void ReadBiff(BinaryArchive source, BinaryReader r, List<FileSource> files, string rel, string tagPath, Dictionary<int, (string resref, ushort type)> map, Dictionary<int, (string resref, ushort type)> tiles, bool setVersion) {
        var version = r.ReadUInt32();
        if (version != BIFF_VERSION) throw new FormatException("BAD MAGIC");
        if (setVersion) source.Version = version;
        var fileCount = r.ReadUInt32();
        var tilesetCount = r.ReadUInt32();
        var fileTableOffset = r.ReadUInt32();
        r.Seek(fileTableOffset);
        for (var i = 0u; i < fileCount; i++) {
            var locator = r.ReadUInt32();
            var offset = r.ReadUInt32();
            var size = r.ReadUInt32();
            var resType = r.ReadUInt16();
            _ = r.ReadUInt16();
            if (map != null) {
                var index = (int)(locator & 0x3FFF);
                if (!map.TryGetValue(index, out var res)) continue;
                files.Add(new FileSource {
                    Path = $"{rel}/{res.resref}{Ext(res.type)}",
                    Offset = offset,
                    FileSize = size,
                    Tag = tagPath,
                });
            }
            else files.Add(new FileSource {
                Path = $"{i:D4}{Ext(resType)}",
                Offset = offset,
                FileSize = size,
            });
        }
        // IESDP tileset rows sit after the file table. Bits 14-19 name the row. The payload is tileCount records of tileSize bytes.
        for (var i = 0u; i < tilesetCount; i++) {
            var locator = r.ReadUInt32();
            var offset = r.ReadUInt32();
            var tileCount = r.ReadUInt32();
            var tileSize = r.ReadUInt32();
            var resType = r.ReadUInt16();
            _ = r.ReadUInt16();
            var size = (long)tileCount * tileSize;
            if (tiles != null) {
                var index = (int)((locator >> 14) & 0x3F);
                if (!tiles.TryGetValue(index, out var res)) continue;
                files.Add(new FileSource {
                    Path = $"{rel}/{res.resref}{Ext(res.type)}",
                    Offset = offset,
                    FileSize = size,
                    Tag = tagPath,
                });
            }
            else files.Add(new FileSource {
                Path = $"{i:D4}{Ext(resType)}",
                Offset = offset,
                FileSize = size,
            });
        }
    }

    static byte[] InflateBifc(BinaryReader r) {
        var version = r.ReadUInt32();
        if (version != BIFC_VERSION) throw new FormatException("BAD MAGIC");
        var uncompressed = r.ReadUInt32();
        if (uncompressed > int.MaxValue) throw new FormatException("zlib");
        var output = new byte[uncompressed];
        var filled = 0;
        while (filled < uncompressed) {
            var declen = r.ReadUInt32();
            var complen = r.ReadUInt32();
            if (declen == 0 || complen == 0 || declen > int.MaxValue || complen > int.MaxValue) throw new FormatException("zlib");
            var chunk = r.DecompressZlib((int)complen, (int)declen);
            if (chunk.Length < declen) throw new FormatException("zlib");
            var take = (int)declen;
            if (filled + take > uncompressed) take = (int)uncompressed - filled;
            Buffer.BlockCopy(chunk, 0, output, filled, take);
            filled += take;
        }
        return output;
    }

    static Stream ReadPath(BinaryArchive source, string path, long offset, long size) {
        var stream = File.Exists(path) ? File.OpenRead(path) : source.Vfx?.Open(path, null) ?? throw new FileNotFoundException(path);
        using var br = new BinaryReader(stream);
        var magic = br.ReadUInt32();
        if (magic == BIFC_MAGIC) return new MemoryStream(Slice(InflateBifc(br), offset, size));
        br.Seek(offset);
        return new MemoryStream(br.ReadBytes((int)size));
    }

    static byte[] Slice(byte[] data, long offset, long size) {
        var o = checked((int)offset);
        var n = checked((int)size);
        var s = new byte[n];
        Buffer.BlockCopy(data, o, s, 0, n);
        return s;
    }

    static string ReadName(BinaryReader r, uint offset, ushort length) {
        if (length == 0) return "";
        r.Seek(offset);
        return BifName(r.ReadBytes(length));
    }

    static string BifName(byte[] b) {
        var n = 0;
        while (n < b.Length && b[n] != 0) n++;
        return System.Text.Encoding.ASCII.GetString(b, 0, n).Replace('\\', '/');
    }

    static string ResRef(byte[] b) {
        var n = 0;
        while (n < b.Length && b[n] != 0) n++;
        return System.Text.Encoding.ASCII.GetString(b, 0, n).Trim();
    }

    static string Ext(int type) => type switch {
        0x0001 => ".bmp",
        0x0002 => ".mve",
        0x0004 => ".wav",
        0x0005 => ".wfx",
        0x0006 => ".plt",
        0x03e8 => ".bam",
        0x03e9 => ".wed",
        0x03ea => ".chu",
        0x03eb => ".tis",
        0x03ec => ".mos",
        0x03ed => ".itm",
        0x03ee => ".spl",
        0x03ef => ".bcs",
        0x03f0 => ".ids",
        0x03f1 => ".cre",
        0x03f2 => ".are",
        0x03f3 => ".dlg",
        0x03f4 => ".2da",
        0x03f5 => ".gam",
        0x03f6 => ".sto",
        0x03f7 => ".wmp",
        0x03f8 => ".eff",
        0x03f9 => ".bs",
        0x03fa => ".chr",
        0x03fb => ".vvc",
        0x03fc => ".vef",
        0x03fd => ".pro",
        0x03fe => ".bio",
        0x03ff => ".wbm",
        0x0400 => ".fnt",
        0x0402 => ".gui",
        0x0403 => ".sql",
        0x0404 => ".pvrz",
        0x0405 => ".glsl",
        0x0406 => ".tot",
        0x0407 => ".toh",
        0x0408 => ".menu",
        0x0409 => ".lua",
        0x040a => ".ttf",
        0x040b => ".png",
        0x044c => ".bah",
        0x0802 => ".ini",
        0x0803 => ".src",
        0x0804 => ".maze",
        _ => "",
    };
}

#endregion
