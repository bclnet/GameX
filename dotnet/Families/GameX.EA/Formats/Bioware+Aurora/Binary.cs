using GameX.EA.Formats;
using GameX.EA.Formats.Infinity;
using GameX.Uncore.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace GameX.EA.Formats.Aurora;

#region Binary_Aurora

public unsafe class Binary_Aurora : ArcBinary<Binary_Aurora> {
    // https://nwn2.fandom.com/wiki/File_formats

    #region Headers : KEY/BIF

    const uint KEY_MAGIC = 0x2059454b;
    const uint KEY_VERSION = 0x20203156;

    const uint BIFF_MAGIC = 0x46464942;
    const uint BIFF_VERSION = 0x20203156;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct KEY_Header {
        public static (string, int) Struct = ("<7I32s", 60);
        public uint Version;            // Version ("V1  ")
        public uint NumFiles;           // Number of entries in FILETABLE
        public uint NumKeys;            // Number of entries in KEYTABLE.
        public uint FilesOffset;        // Offset to FILETABLE (0x440000).
        public uint KeysOffset;         // Offset to KEYTABLE.
        public uint BuildYear;          // Build year (less 1900).
        public uint BuildDay;           // Build day
        public fixed byte NotUsed02[32]; // Not used
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct KEY_HeaderFile {
        public static (string, int) Struct = ("<2I2H", 12);
        public uint FileSize;           // BIF Filesize
        public uint FileNameOffset;     // Offset To BIF name
        public ushort FileNameSize;     // Size of BIF name
        public ushort Drives;           // A number that represents which drives the BIF file is located in
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct KEY_HeaderFileName {
        public static (string, int) Struct = ("<16s", 16);
        public fixed byte Name[0x10];   // Null-padded string Resource Name (sans extension).
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct KEY_HeaderKey {
        public static (string, int) Struct = ("<16sHI", 22);
        public fixed byte Name[0x10];   // Null-padded string Resource Name (sans extension).
        public ushort ResourceType;     // Resource Type
        public uint Id;                 // Resource ID
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BIFF_Header {
        public static (string, int) Struct = ("<4I", 16);
        public uint Version;            // Version ("V1  ")
        public uint NumFiles;           // File Count
        public uint NotUsed01;          // Not used
        public uint FilesOffset;        // Offset to FILETABLE
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BIFF_HeaderFile {
        public static (string, int) Struct = ("<4I", 16);
        public uint FileId;             // File ID
        public uint Offset;             // Offset to File Data.
        public uint FileSize;           // Size of File Data.
        public uint FileType;           // File Type
        public uint Id => (FileId & 0xFFF00000) >> 20; // BIF index
    }

    static readonly Dictionary<int, string> BIFF_FileTypes = new Dictionary<int, string> {
        {0x0000, "res"}, // Misc. GFF resources
        {0x0001, "bmp"}, // Microsoft Windows Bitmap
        {0x0002, "mve"},
        {0x0003, "tga"}, // Targa Graphics Format
        {0x0004, "wav"}, // Wave

        {0x0006, "plt"}, // Bioware Packed Layer Texture
        {0x0007, "ini"}, // Windows INI
        {0x0008, "mp3"}, // MP3
        {0x0009, "mpg"}, // MPEG
        {0x000A, "txt"}, // Text file
        {0x000B, "xml"},

        {0x07D0, "plh"},
        {0x07D1, "tex"},
        {0x07D2, "mdl"}, // Model
        {0x07D3, "thg"},

        {0x07D5, "fnt"}, // Font

        {0x07D7, "lua"}, // Lua script source code
        {0x07D8, "slt"},
        {0x07D9, "nss"}, // NWScript source code
        {0x07DA, "ncs"}, // NWScript bytecode
        {0x07DB, "mod"}, // Module
        {0x07DC, "are"}, // Area (GFF)
        {0x07DD, "set"}, // Tileset (unused in KOTOR?)
        {0x07DE, "ifo"}, // Module information
        {0x07DF, "bic"}, // Character sheet (unused)
        {0x07E0, "wok"}, // Walk-mesh
        {0x07E1, "2da"}, // 2-dimensional array
        {0x07E2, "tlk"}, // conversation file

        {0x07E6, "txi"}, // Texture information
        {0x07E7, "git"}, // Dynamic area information, game instance file, all area and objects that are scriptable
        {0x07E8, "bti"},
        {0x07E9, "uti"}, // item blueprint
        {0x07EA, "btc"},
        {0x07EB, "utc"}, // Creature blueprint

        {0x07ED, "dlg"}, // Dialogue
        {0x07EE, "itp"}, // tile blueprint pallet file
        {0x07EF, "btt"},
        {0x07F0, "utt"}, // trigger blueprint
        {0x07F1, "dds"}, // compressed texture file
        {0x07F2, "bts"},
        {0x07F3, "uts"}, // sound blueprint
        {0x07F4, "ltr"}, // letter combo probability info
        {0x07F5, "gff"}, // Generic File Format
        {0x07F6, "fac"}, // faction file
        {0x07F7, "bte"},
        {0x07F8, "ute"}, // encounter blueprint
        {0x07F9, "btd"},
        {0x07FA, "utd"}, // door blueprint
        {0x07FB, "btp"},
        {0x07FC, "utp"}, // placeable object blueprint
        {0x07FD, "dft"}, // default values file (text-ini)
        {0x07FE, "gic"}, // game instance comments
        {0x07FF, "gui"}, // GUI definition (GFF)
        {0x0800, "css"},
        {0x0801, "ccs"},
        {0x0802, "btm"},
        {0x0803, "utm"}, // store merchant blueprint
        {0x0804, "dwk"}, // door walkmesh
        {0x0805, "pwk"}, // placeable object walkmesh
        {0x0806, "btg"},

        {0x0808, "jrl"}, // Journal
        {0x0809, "sav"}, // Saved game (ERF)
        {0x080A, "utw"}, // waypoint blueprint
        {0x080B, "4pc"},
        {0x080C, "ssf"}, // sound set file

        {0x080F, "bik"}, // movie file (bik format)
        {0x0810, "ndb"}, // script debugger file
        {0x0811, "ptm"}, // plot manager/plot instance
        {0x0812, "ptt"}, // plot wizard blueprint
        {0x0813, "ncm"},
        {0x0814, "mfx"},
        {0x0815, "mat"},
        {0x0816, "mdb"}, // not the standard MDB, multiple file formats present despite same type
        {0x0817, "say"},
        {0x0818, "ttf"}, // standard .ttf font files
        {0x0819, "ttc"},
        {0x081A, "cut"}, // cutscene? (GFF)
        {0x081B, "ka"},  // karma file (XML)
        {0x081C, "jpg"}, // jpg image
        {0x081D, "ico"}, // standard windows .ico files
        {0x081E, "ogg"}, // ogg vorbis sound file
        {0x081F, "spt"},
        {0x0820, "spw"},
        {0x0821, "wfx"}, // woot effect class (XML)
        {0x0822, "ugm"}, // 2082 ?? [textures00.bif]
        {0x0823, "qdb"}, // quest database (GFF v3.38)
        {0x0824, "qst"}, // quest (GFF)
        {0x0825, "npc"}, // spawn point? (GFF)
        {0x0826, "spn"},
        {0x0827, "utx"},
        {0x0828, "mmd"},
        {0x0829, "smm"},
        {0x082A, "uta"}, // uta (GFF)
        {0x082B, "mde"},
        {0x082C, "mdv"},
        {0x082D, "mda"},
        {0x082E, "mba"},
        {0x082F, "oct"},
        {0x0830, "bfx"},
        {0x0831, "pdb"},
        {0x0832, "TheWitcherSave"},
        {0x0833, "pvs"},
        {0x0834, "cfx"},
        {0x0835, "luc"}, // compiled lua script

        {0x0837, "prb"},
        {0x0838, "cam"},
        {0x0839, "vds"},
        {0x083A, "bin"},
        {0x083B, "wob"},
        {0x083C, "api"},
        {0x083D, "properties"},
        {0x083E, "png"},

        {0x270B, "big"},

        {0x270D, "erf"}, // Encapsulated Resource Format
        {0x270E, "bif"},
        {0x270F, "key"},
    };

    #endregion

    const uint BIFC_MAGIC = 0x43464942; // "BIFC"
    const uint BIFC_VERSION = 0x302E3156; // "V1.0"

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var files = new List<FileSource>();
        var magic = source.Magic = r.ReadUInt32();
        if (magic == KEY_MAGIC) ReadKey(source, r, files);
        else if (magic == BIFF_MAGIC) ReadBiff(source, r, files, null, null, null, true);
        else if (magic == BIFC_MAGIC) ReadBifc(source, r, files, null, null, null, true);
        else throw new FormatException($"Unknown File Type {magic:X8}");
        source.Files = files;
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        if (file.Tag is string path) return Task.FromResult(ReadPath(path, file.Offset, file.FileSize));
        if (source.Tag is byte[] inflated) return Task.FromResult<Stream>(new MemoryStream(Slice(inflated, file.Offset, file.FileSize)));
        if (source.Magic == BIFC_MAGIC) {
            r.Seek(0);
            var magic = r.ReadUInt32();
            if (magic != BIFC_MAGIC) throw new FormatException($"Unknown File Type {magic:X8}");
            return Task.FromResult<Stream>(new MemoryStream(Slice(InflateBifc(r), file.Offset, file.FileSize)));
        }
        r.Seek(file.Offset);
        return Task.FromResult<Stream>(new MemoryStream(r.ReadBytes((int)file.FileSize)));
    }

    // Resource index is the low 20 bits. Bif index is bits 31-20. No tileset field.
    // The BIFF fixed-resource count is not read.
    static void ReadKey(BinaryArchive source, BinaryReader r, List<FileSource> files) {
        var header = r.ReadS<KEY_Header>();
        if (header.Version != KEY_VERSION) throw new FormatException("BAD MAGIC");
        source.Version = header.Version;

        var raw = new List<(uint nameOfs, ushort nameLen)>();
        r.Seek(header.FilesOffset);
        for (var i = 0u; i < header.NumFiles; i++) {
            var row = r.ReadS<KEY_HeaderFile>();
            raw.Add((row.FileNameOffset, row.FileNameSize));
        }
        var bifs = new List<string>(raw.Count);
        foreach (var s in raw) bifs.Add(ReadName(r, s.nameOfs, s.nameLen));

        var byBif = new Dictionary<int, Dictionary<int, (string resref, ushort type)>>();
        r.Seek(header.KeysOffset);
        for (var i = 0u; i < header.NumKeys; i++) {
            var resref = ResRef(r.ReadBytes(16));
            var resType = r.ReadUInt16();
            var id = r.ReadUInt32();
            var bif = (int)((id >> 20) & 0xFFF);
            var index = (int)(id & 0xFFFFF);
            if (!byBif.TryGetValue(bif, out var map)) byBif[bif] = map = new Dictionary<int, (string, ushort)>();
            if (!map.ContainsKey(index)) map[index] = (resref, resType);
        }

        for (var i = 0; i < bifs.Count; i++) {
            var rel = bifs[i];
            var full = KeyPath.Bif(source.BinPath, rel);
            if (!File.Exists(full)) continue;
            if (!byBif.TryGetValue(i, out var map)) map = new Dictionary<int, (string, ushort)>();
            OpenBif(source, files, full, rel, map);
        }
    }

    static void OpenBif(BinaryArchive source, List<FileSource> files, string full, string rel, Dictionary<int, (string resref, ushort type)> map) {
        using var br = new BinaryReader(File.OpenRead(full));
        var magic = br.ReadUInt32();
        if (magic == BIFF_MAGIC) ReadBiff(source, br, files, rel, full, map, false);
        else if (magic == BIFC_MAGIC) ReadBifc(source, br, files, rel, full, map, false);
        else throw new FormatException($"Unknown File Type {magic:X8}");
    }

    static void ReadBifc(BinaryArchive source, BinaryReader r, List<FileSource> files, string rel, string tagPath, Dictionary<int, (string resref, ushort type)> map, bool setVersion) {
        var inflated = InflateBifc(r);
        if (setVersion && source.Tag is not System.Collections.IDictionary) source.Tag = inflated;
        using var inner = new BinaryReader(new MemoryStream(inflated));
        var magic = inner.ReadUInt32();
        if (magic != BIFF_MAGIC) throw new FormatException($"Unknown File Type {magic:X8}");
        ReadBiff(source, inner, files, rel, tagPath, map, setVersion);
    }

    static void ReadBiff(BinaryArchive source, BinaryReader r, List<FileSource> files, string rel, string tagPath, Dictionary<int, (string resref, ushort type)> map, bool setVersion) {
        var header = r.ReadS<BIFF_Header>();
        if (header.Version != BIFF_VERSION) throw new FormatException("BAD MAGIC");
        if (setVersion) source.Version = header.Version;
        r.Seek(header.FilesOffset);
        var headerFiles = r.ReadSArray<BIFF_HeaderFile>((int)header.NumFiles);
        for (var i = 0; i < headerFiles.Length; i++) {
            var headerFile = headerFiles[i];
            if (map != null) {
                var index = (int)(headerFile.FileId & 0xFFFFF);
                if (!map.TryGetValue(index, out var res)) continue;
                files.Add(new FileSource {
                    Path = $"{rel}/{res.resref}{Ext(res.type)}",
                    Offset = headerFile.Offset,
                    FileSize = headerFile.FileSize,
                    Tag = tagPath,
                });
            }
            else files.Add(new FileSource {
                Path = $"{i:D4}{Ext((int)headerFile.FileType)}",
                Offset = headerFile.Offset,
                FileSize = headerFile.FileSize,
            });
        }
    }

    // BIFC V1.0. Cap the copy at the stated uncompressed size.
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

    static Stream ReadPath(string path, long offset, long size) {
        using var br = new BinaryReader(File.OpenRead(path));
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

    static string Ext(int type) => BIFF_FileTypes.TryGetValue(type, out var z) ? "." + z : "";
}

#endregion

