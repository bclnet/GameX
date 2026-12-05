using GameX.Uncore.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace GameX.Bioware.Formats;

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

#region Binary_Myp

public class Binary_Myp : ArcBinary<Binary_Myp> {
    #region Headers

    const uint MYP_MAGIC = 0x0050594d;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct MYP_Header {
        public static (string, int) Struct = ("<3IQ4I", 36);
        public uint Magic;              // "MYP\0"
        public uint Version;            // Version
        public uint Bom;                // Byte order marker
        public ulong TableOffset;       // Number of entries in FILETABLE
        public uint TableCapacity;      // Number of files
        public uint TotalFiles;         // Number of entries in FILETABLE
        public uint Unk1;               //
        public uint Unk2;               //

        public void Verify() {
            if (Magic != MYP_MAGIC) throw new FormatException("Not a .tor file (Wrong file header)");
            if (Version != 5 && Version != 6) throw new FormatException($"Only versions 5 and 6 are supported, file has {Version}");
            if (Bom != 0xfd23ec43) throw new FormatException("Unexpected byte order");
            if (TableOffset == 0) throw new FormatException("File is empty");
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct MYP_HeaderFile {
        public static (string, int) Struct = ("<Q3IQIH", 34);
        public ulong Offset;            //
        public uint HeaderSize;         //
        public uint PackedSize;         //
        public uint FileSize;           //
        public ulong Digest;            //
        public uint Crc;                //
        public ushort Compressed;       //
    }

    #endregion

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var files = source.Files = [];
        var hashLookup = source.Game.Id switch {
            "SWTOR" => TOR.HashLookup,
            "WAR" => WAR.HashLookup,
            _ => []
        };

        var header = r.ReadS<MYP_Header>();
        header.Verify();
        source.Version = header.Version;

        var tableOffset = (long)header.TableOffset;
        while (tableOffset != 0) {
            r.Seek(tableOffset);

            var numFiles = r.ReadInt32();
            if (numFiles == 0) break;
            tableOffset = r.ReadInt64();

            var headerFiles = r.ReadSArray<MYP_HeaderFile>(numFiles);
            for (var i = 0; i < headerFiles.Length; i++) {
                var headerFile = headerFiles[i];
                if (headerFile.Offset == 0) continue;
                var hash = headerFile.Digest;
                var path = hashLookup.TryGetValue(hash, out var z) ? z.Replace('\\', '/') : $"{hash:X2}.bin";
                files.Add(new FileSource {
                    Id = i,
                    Path = path.StartsWith('/') ? path[1..] : path,
                    FileSize = headerFile.FileSize,
                    PackedSize = headerFile.PackedSize,
                    Offset = (long)(headerFile.Offset + headerFile.HeaderSize),
                    Hash = hash,
                    Compressed = headerFile.Compressed
                });
            }
        }
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        if (file.FileSize == 0) return Task.FromResult(System.IO.Stream.Null);
        r.Seek(file.Offset);
        return Task.FromResult((Stream)new MemoryStream(file.Compressed == 0
            ? r.ReadBytes((int)file.PackedSize)
            : source.Version switch {
                6 => r.DecompressZstd((int)file.PackedSize, (int)file.FileSize),
                _ => r.DecompressZlib((int)file.PackedSize, (int)file.FileSize),
            }));
    }
}

#endregion

#region Binary_Gff

public unsafe class Binary_Gff : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Gff(r));

    #region Headers

    const uint GFF_VERSION3_2 = 0x322e3356; // literal string "V3.2".
    const uint GFF_VERSION3_3 = 0x332e3356; // literal string "V3.3".

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    unsafe struct GFF_Header {
        public static (string, int) Struct = ("<13I", 52);
        public uint Version;            // Version ("V3.3")
        public uint StructOffset;       // Offset of Struct array as bytes from the beginning of the file
        public uint StructCount;        // Number of elements in Struct array
        public uint FieldOffset;        // Offset of Field array as bytes from the beginning of the file
        public uint FieldCount;         // Number of elements in Field array
        public uint LabelOffset;        // Offset of Label array as bytes from the beginning of the file
        public uint LabelCount;         // Number of elements in Label array
        public uint FieldDataOffset;    // Offset of Field Data as bytes from the beginning of the file
        public uint FieldDataSize;      // Number of bytes in Field Data block
        public uint FieldIndicesOffset; // Offset of Field Indices array as bytes from the beginning of the file
        public uint FieldIndicesSize;   // Number of bytes in Field Indices array
        public uint ListIndicesOffset;  // Offset of List Indices array as bytes from the beginning of the file
        public uint ListIndicesSize;    // Number of bytes in List Indices array
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    unsafe struct GFF_Struct {
        public static (string, int) Struct = ("<3I", 12);
        public uint Id;                 // Programmer-defined integer ID.
        public uint DataOrDataOffset;   // If FieldCount = 1, this is an index into the Field Array.
                                        // If FieldCount > 1, this is a byte offset into the Field Indices array.
        public uint FieldCount;         // Number of fields in this Struct.
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    unsafe struct GFF_Field {
        public static (string, int) Struct = ("<3I", 12);
        public uint Type;               // Data type
        public uint LabelIndex;         // Index into the Label Array
        public uint DataOrDataOffset;   // If Type is a simple data type, then this is the value actual of the field.
                                        // If Type is a complex data type, then this is a byte offset into the Field Data block.
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    unsafe struct GFF_Label {
        public static (string, int) Struct = ("<16s", 16);
        public fixed byte Name[0x10];     // Label
    }

    #endregion

    public enum DataType : uint {
        DLG = 0x20474c44,
        QDB = 0x20424451,
        QST = 0x20545351,
    }

    public DataType Type { get; private set; }
    public IDictionary<string, object> Root { get; private set; }
    public IDictionary<uint, object> Index { get; private set; }

    public class ResourceRef {
        public string Name;
    }

    public class LocalizedRef {
        public uint DialogID;
        public (uint id, string value)[] Values;
    }

    public Binary_Gff(BinaryReader r) {
        Type = (DataType)r.ReadUInt32();
        var header = r.ReadS<GFF_Header>();
        if (header.Version != GFF_VERSION3_2 && header.Version != GFF_VERSION3_3) throw new FormatException("BAD MAGIC");
        r.Seek(header.StructOffset);
        var headerStructs = r.ReadSArray<GFF_Struct>((int)header.StructCount);
        var index = new Dictionary<uint, object>();
        var structs = new IDictionary<string, object>[header.StructCount];
        for (var i = 0; i < structs.Length; i++) {
            var id = headerStructs[i].Id;
            var s = structs[i] = new Dictionary<string, object>();
            if (id == 0) continue;
            s.Add("_", id);
            index.Add(id, s);
        }
        r.Seek(header.FieldOffset);
        var headerFields = r.ReadSArray<GFF_Field>((int)header.FieldCount).Select<GFF_Field, (uint label, object value)>(x => {
            switch (x.Type) {
                case 0: return (x.LabelIndex, (byte)x.DataOrDataOffset);    //: Byte
                case 1: return (x.LabelIndex, (char)x.DataOrDataOffset);    //: Char
                case 2: return (x.LabelIndex, (ushort)x.DataOrDataOffset);  //: Word
                case 3: return (x.LabelIndex, (short)x.DataOrDataOffset);   //: Short
                case 4: return (x.LabelIndex, x.DataOrDataOffset);          //: DWord
                case 5: return (x.LabelIndex, (int)x.DataOrDataOffset);     //: Int
                case 8: return (x.LabelIndex, BitConverter.ToSingle(BitConverter.GetBytes(x.DataOrDataOffset), 0)); //: Float
                case 14: return (x.LabelIndex, structs[x.DataOrDataOffset]); //: Struct
                case 15: //: List
                    r.Seek(header.ListIndicesOffset + x.DataOrDataOffset);
                    var list = new IDictionary<string, object>[(int)r.ReadUInt32()];
                    for (var i = 0; i < list.Length; i++) {
                        var idx = r.ReadUInt32();
                        if (idx >= structs.Length) throw new Exception();
                        list[i] = structs[idx];
                    }
                    return (x.LabelIndex, list);
            }
            r.Seek(header.FieldDataOffset + x.DataOrDataOffset);
            switch (x.Type) {
                case 6: return (x.LabelIndex, r.ReadUInt64());              //: DWord64
                case 7: return (x.LabelIndex, r.ReadInt64());               //: Int64
                case 9: return (x.LabelIndex, r.ReadDouble());              //: Double
                case 10: return (x.LabelIndex, r.ReadL32UString());           //: CExoString
                case 11: return (x.LabelIndex, new ResourceRef { Name = r.ReadL8UString() }); //: ResRef
                case 12: //: CExoLocString
                    r.Skip(4);
                    var dialogID = r.ReadUInt32();
                    var values = new (uint id, string value)[r.ReadUInt32()];
                    for (var i = 0; i < values.Length; i++) values[i] = (r.ReadUInt32(), r.ReadL32UString());
                    return (x.LabelIndex, new LocalizedRef { DialogID = dialogID, Values = values });
                case 13: return (x.LabelIndex, r.ReadBytes((int)r.ReadUInt32()));
            }
            throw new ArgumentOutOfRangeException(nameof(x.Type), x.Type.ToString());
        }).ToArray();
        r.Seek(header.LabelOffset);
        var headerLabels = r.ReadSArray<GFF_Label>((int)header.LabelCount).Select(x => UnsafeX.FixedAString(x.Name, 0x10)).ToArray();
        // combine
        for (var i = 0; i < structs.Length; i++) {
            var fieldCount = headerStructs[i].FieldCount;
            var dataOrDataOffset = headerStructs[i].DataOrDataOffset;
            if (fieldCount == 1) {
                var (label, value) = headerFields[dataOrDataOffset];
                structs[i].Add(headerLabels[label], value);
                continue;
            }
            var fields = structs[i];
            r.Seek(header.FieldIndicesOffset + dataOrDataOffset);
            foreach (var idx in r.ReadPArray<uint>("I", (int)fieldCount)) {
                var (label, value) = headerFields[idx];
                fields.Add(headerLabels[label], value);
            }
        }
        Root = structs[0];
        Index = index;
    }

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new("BinaryGFF", items: [
            new($"Type: {Type}"),
        ])
    ];
}

#endregion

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