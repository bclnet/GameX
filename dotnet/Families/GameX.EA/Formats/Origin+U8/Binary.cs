using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace GameX.EA.Formats.U8;

#region Binary_Shp

public unsafe class Binary_Shp {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Shp(r));

    #region Headers

    [StructLayout(LayoutKind.Sequential)]
    struct Header {
        public static (string, int) Struct = ("<3H", sizeof(Header));
        public ushort MaximumSizeX;     // In u8fonts.flx and u8mouse.shp, contains the maximum width of the shape's frames. In u8shapes.flx, sometimes contains the ShapeIndex.
        public ushort MaximumSizeY;     // In u8fonts.flx and u8mouse.shp, contains the maximum height of the shape's frames.
        public ushort Count;            // The number of frames in the shape.
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ShapeHeader {
        public static (string, int) Struct = ("<3x6i", sizeof(ShapeHeader));
        public uint Offset;        // Offset from the start of the shape to the beginning of the frame in bytes.
        public readonly uint FrameOffset => Offset & 0x0fff;
        public int FrameSize;      // The size in bytes of a frame.
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Shape {
        public static (string, int) Struct = ("<2HI5H", sizeof(Shape));
        public ushort ShapeIndex;       // Always either the zero-based index of the shape in its archive or zero. Seems meaningless either way.
        public ushort FrameIndex;       // Always either the zero-based index of the frame in its shape or zero. Seems meaningless either way.
        public uint Reserved;
        public ushort Compression;      // Either 0 or 1; this has relevance to the RLE data below.
        public ushort SizeX;            // Horizontal size of the frame in pixels.
        public ushort SizeY;            // Vertical size of the frame in pixels.
        public ushort OffsetX;          // Horizontal offset of the hot spot of the frame in pixels.
        public ushort OffsetY;          // Vertical offset of the hot spot of the frame in pixels.
    }

    #endregion

    public Binary_Shp(BinaryReader r) {
        var header = r.ReadS<Header>();
        var shapes = r.ReadSArray<ShapeHeader>(header.Count)
            .Select(s => r.Seek(s.FrameOffset).ReadS<Shape>())
            .ToArray();
    }
}

#endregion

#region Binary_U8

public unsafe class Binary_U8 : ArcBinary<Binary_U8> {
    public static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game)
        => source.Path.ToLowerInvariant() switch {
            _ => Path.GetExtension(source.Path).ToLowerInvariant() switch {
                _ => (0, null),
            }
        };

    #region Headers
    // https://wiki.ultimacodex.com/wiki/Ultima_VIII_internal_formats

    const uint MAGIC = 0x00001a1aU;

    //[StructLayout(LayoutKind.Sequential, Pack = 1)]
    //struct FLX_Header
    //{
    //    public static (string, int) Struct = ("<81cb5I", sizeof(FLX_Header));
    //    public fixed byte Title[81];
    //    public byte ControlZ;
    //    public uint Reserved1;
    //    public uint Count;
    //    public uint Version;
    //    public uint TotalSize;
    //    public uint Checksum;
    //    public fixed byte Reserved2[26];
    //}

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct FLX_Header {
        public static (string, int) Struct = ("<803I", sizeof(FLX_Header));
        public fixed byte Title[80];
        public uint Magic;
        public uint Count;
        public uint Version;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct FLX_Record {
        public static (string, int) Struct = ("<2I", sizeof(FLX_Record));
        public uint Offset;
        public uint Size;
    }

    #endregion

    static (string name, string ext)[] NameToExts = {
        ("damage", ".dmg"),
        ("dtable", ".dtb"),
        ("usecode", ".scr"),
        ("font", ".fnt"),
        ("glob", ".glb"),
        ("gump", ".gmp"),
        ("shape", ".shp"),
        ("sound", ".snd"),
        ("music", ".mus")
    };

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var fileName = Path.GetFileName(source.BinPath).ToLowerInvariant();
        var nameToExt = NameToExts.FirstOrDefault(x => fileName.Contains(x.name));
        var ext = nameToExt.ext ?? ".dat";

        // read header
        var header = r.ReadS<FLX_Header>();
        //var title = UnsafeX.ReadZASCII(header.Title, 80);
        r.Skip(9 * sizeof(int));
        if (header.Magic != MAGIC) throw new FormatException("BAD MAGIC");

        // read files
        var id = 0;
        source.Files = r.ReadSArray<FLX_Record>((int)header.Count)
            .Where(s => s.Offset > 0 && s.Size > 0)
            .Select(s => new FileSource {
                Path = $"file_{id++:x}{ext}",
                Id = id,
                Offset = s.Offset,
                FileSize = s.Size,
            }).ToList();
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        r.Seek(file.Offset);
        return Task.FromResult((Stream)new MemoryStream(r.ReadBytes((int)file.FileSize)));
    }
}

#endregion
