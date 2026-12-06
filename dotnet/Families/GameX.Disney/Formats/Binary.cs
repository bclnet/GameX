using GameX.Uncore.Formats;
using OpenX;
using OpenX.Gfx;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace GameX.Disney.Formats;

#region Binary_Abc

public class Binary_Abc : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Abc(r, (int)f.FileSize));

    public Binary_Abc(BinaryReader r, int fileSize) => Data = r.ReadBytes(fileSize);

    public byte[] Data;

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Sbi", Name = Path.GetFileName(file.Path), Value = new MemoryStream(Data), Tag = Path.GetExtension(file.Path) }),
    ];
}

#endregion

#region Binary_Nwx

public class Binary_Nwx : IHaveMetaInfo, ITextureSelect {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Nwx(r, f, s));

    #region Headers

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    unsafe struct X_Header {
        public static (string, int) Struct = ("<3I2F3I", sizeof(X_Header));
        public uint Magic; // 'WAXF'
        public uint MajorVersion;
        public uint MinorVersion;
        public float ScaleX;
        public float ScaleY;
        public uint CellTableOffset;
        public uint FrameTableOffset;
        public uint ChoreographyTableOffset;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    unsafe struct X_CellHeader {
        public static (string, int) Struct = ("<3I", sizeof(X_CellHeader));
        public uint Magic; // 'CELT'
        public uint Count;
        public uint TableSize;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    unsafe struct X_Cell {
        public static (string, int) Struct = ("<5I", sizeof(X_Cell));
        public uint Id;
        public uint Size;
        public uint Width;
        public uint Height;
        public uint Flags;
    }

    #endregion

    #region Palette

    static readonly ConcurrentDictionary<string, (byte r, byte g, byte b)[]> Palettes = new ConcurrentDictionary<string, (byte r, byte g, byte b)[]>();

    static (byte r, byte g, byte b)[] PaletteBuilder(string path, Archive arc) {
        var paths = path.Split(':');
        var pcx = arc.GetArchive(paths[0]).GetAsset<Binary_Pcx>(paths[1], throwOnError: false).Result;
        if (pcx == null) return null;
        var pal = pcx.GetPalette();
        var b = new List<(byte r, byte g, byte b)>();
        for (var i = 0; i < 256; i++)
            b.Add((pal[(i * 3) + 0], pal[(i * 3) + 1], pal[(i * 3) + 2]));
        return b.ToArray();
    }

    #endregion

    public Binary_Nwx(BinaryReader r, FileSource f, Archive s) {
        const uint WAXF_MAGIC = 0x46584157;
        const uint CELT_MAGIC = 0x544c4543;

        Palette = Palettes.GetOrAdd(s.Game.Id switch {
            "O" => "outlaws.lab:simms.pcx",
            "SW:DF" => "DARK.GOB:simms.pcx",
            _ => throw new ArgumentOutOfRangeException(),
        }, PaletteBuilder, s);

        // read header
        var header = r.ReadS<X_Header>();
        if (header.Magic != WAXF_MAGIC) throw new FormatException("BAD MAGIC");
        else if (header.MajorVersion != 2) throw new FormatException("BAD VERSION");
        else if (header.MinorVersion != 1) throw new FormatException("BAD VERSION");

        // read cell table
        r.Seek(header.CellTableOffset);
        var cellHeader = r.ReadS<X_CellHeader>();
        if (cellHeader.Magic != CELT_MAGIC) throw new FormatException("BAD MAGIC");

        // read each cell
        Cells = [];
        for (var i = 0; i < cellHeader.Count; i++) {
            var cell = r.ReadS<X_Cell>();
            if (cell.Size == 1 && cell.Width == 0) { Log.Info($"Empty Cell: {i}"); r.ReadByte(); continue; } // 0xCD Terminator

            // Bit 0 specifies what dimension to use for column table retrieval and decompression. Just swap dimensions.
            var flip = (cell.Flags & 0x00000001) == 0;
            if (flip) { var temp = cell.Width; cell.Width = cell.Height; cell.Height = temp; }

            var cellOffsetTablePosition = r.Tell();
            var cellOffsets = r.ReadPArray<uint>("I", (int)cell.Width);
            var data = new List<byte>();
            foreach (var offset in cellOffsets) {
                r.Seek(cellOffsetTablePosition + offset);
                var pixels = new List<byte>();
                var pixelCount = 0;
                while (pixelCount < cell.Height) {
                    var control = r.ReadByte();
                    if (control < 0x02) {
                        pixels.Add(r.ReadByte());
                        pixelCount += 1;
                    }
                    else {
                        var length = (control / 2) + 1;
                        pixels.AddRange(control % 2 == 0 ? r.ReadBytes(length) : Enumerable.Repeat(r.ReadByte(), length));
                        pixelCount += length;
                    }
                }
                data.AddRange(pixels);
            }
            Cells.Add(((int)cell.Width, (int)cell.Height, flip, data.ToArray()));
            r.ReadByte(); // 0xCD Terminator
        }
        Select(0);
    }

    // Cells already decoded. A null palette expands indexes as grayscale.
    public Binary_Nwx(IReadOnlyList<(int width, int height, bool flip, byte[] data)> cells, (byte r, byte g, byte b)[] palette) {
        Cells = cells.ToList();
        Palette = palette;
    }

    readonly (byte r, byte g, byte b)[] Palette;
    readonly List<(int width, int height, bool flip, byte[] data)> Cells;
    bool Flip;
    byte[] CellData;

    #region ITexture
    static readonly object Format = (TextureFormat.RGBA32, TexturePixel.Unknown);
    //(TextureGLFormat.Rgba8, TextureGLPixelFormat.Rgba, TextureGLPixelType.UnsignedByte),
    //(TextureGLFormat.Rgba8, TextureGLPixelFormat.Rgba, TextureGLPixelType.UnsignedByte),
    //TextureUnityFormat.RGBA32,
    //TextureUnrealFormat.Unknown);
    public int Width { get; set; }
    public int Height { get; set; }
    public int Depth { get; } = 0;
    public int MipMaps { get; } = 1;
    public TextureFlags TexFlags { get; } = 0;
    public T Create<T>(string platform, Func<object, T> func)
        => func(new TextureAsBytes(Rgba(Width, Height, Flip, CellData), Format, null));

    // Column-major indexes. flip writes top-down; otherwise the same walk is stored backwards. Index 0 is transparent.
    byte[] Rgba(int width, int height, bool flip, byte[] data) {
        var bytes = new byte[width * height * 4];
        var i = flip ? 0 : bytes.Length - 4;
        var step = flip ? 4 : -4;
        for (var row = 0; row < height; row++)
            for (var col = 0; col < width; col++, i += step) {
                var pixel = data[col * height + row];
                if (Palette == null) bytes[i] = bytes[i + 1] = bytes[i + 2] = pixel;
                else { bytes[i] = Palette[pixel].r; bytes[i + 1] = Palette[pixel].g; bytes[i + 2] = Palette[pixel].b; }
                bytes[i + 3] = pixel == 0 ? (byte)0 : (byte)255;
            }
        return bytes;
    }

    /// <summary>One frame per cell, duration 0.1s.</summary>
    public GfxSpriteSheet ToSheet() {
        var cells = new (byte[] rgba, int width, int height, float duration)[Cells.Count];
        for (var i = 0; i < Cells.Count; i++) {
            var c = Cells[i];
            cells[i] = (Rgba(c.width, c.height, c.flip, c.data), c.width, c.height, 0.1f);
        }
        return GfxSpriteSheet.Pack(cells, null);
    }
    public int MaxId => -1;
    public void Select(int id) => (Width, Height, Flip, CellData) = Cells[id % Cells.Count];
    #endregion

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new($"{nameof(Binary_Nwx)}", items: [
            new($"Cells: {Cells.Count}"),
            //new($"Width: {Width}"),
            //new($"Height: {Height}"),
        ])
    ];
}

public static class Binary_NwxSheetTest {
    public static void TwoCells() {
        var pal = new (byte r, byte g, byte b)[] { (0, 0, 0), (10, 20, 30), (40, 50, 60), (70, 80, 90) };
        var sheet = new Binary_Nwx(new (int width, int height, bool flip, byte[] data)[] {
            (2, 1, true, [1, 2]),
            (1, 2, false, [3, 0]),
        }, pal).ToSheet();
        if (sheet.Frames.Length != 2) throw new InvalidOperationException("frames");
        if (sheet.Frames[0].Duration != 0.1f || sheet.Frames[1].Duration != 0.1f) throw new InvalidOperationException("duration");
        if (sheet.Frames[0].Width != 2 || sheet.Frames[0].Height != 1 || sheet.Frames[0].X != 0) throw new InvalidOperationException("frame0");
        if (sheet.Frames[1].X != 2 || sheet.Frames[1].Width != 1 || sheet.Frames[1].Height != 2) throw new InvalidOperationException("frame1");
        if (sheet.Anims.Length != 1 || sheet.Anims[0].Name != "all" || sheet.Anims[0].Frames.Length != 2) throw new InvalidOperationException("anim");
        var img = (GfxSpriteImage)sheet.Texture;
        var expect = new byte[] {
            10, 20, 30, 255, 40, 50, 60, 255, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 70, 80, 90, 255,
        };
        if (img.Width != 3 || img.Height != 2 || !img.Rgba.AsSpan().SequenceEqual(expect)) throw new InvalidOperationException("rgba " + BitConverter.ToString(img.Rgba));
        var gray = (GfxSpriteImage)new Binary_Nwx([(1, 1, true, new byte[] { 7 })], null).ToSheet().Texture;
        if (gray.Width != 1 || !gray.Rgba.AsSpan().SequenceEqual(new byte[] { 7, 7, 7, 255 })) throw new InvalidOperationException("gray");
    }
}

#endregion

#region Binary_San

public class Binary_San : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_San(r, (int)f.FileSize));

    #region Headers

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    unsafe struct X_Header {
        public static (string, int) Struct = (">2I", sizeof(X_Header)); //: BE
        public uint Magic; // 'ANIM'
        public uint ChunkSize;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    unsafe struct X_AHeader {
        public static (string, int) Struct = (">2I3H", sizeof(X_AHeader));
        public uint Magic; // 'AHDR'
        public uint Size;
        public ushort Version;
        public ushort NumFrames;
        public ushort Unknown;
        public fixed byte Palette[0x300];
    }

    Range _palDirty = 0..255;
    void SetDirtyColors(int min, int max) {
        //if (_palDirty.Start.Value > min)
        //    _palDirty.Start = min;
        //if (_palDirtyMax < max)
        //    _palDirtyMax = max;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    unsafe struct X_Chunk {
        public static (string, int) Struct = (">2I", sizeof(X_Chunk));
        public uint Magic; // 'FRME'
        public uint ChunkSize;
        public readonly uint Size => ChunkSize + ((ChunkSize & 1) != 0 ? 1U : 0U);
    }

    //[StructLayout(LayoutKind.Sequential, Pack = 1)]
    //unsafe struct X_Chunk_FOBJ
    //{
    //    public static (string, int) Struct = (">2I", sizeof(X_Chunk_FOBJ));
    //    public uint Magic; // 'FOBJ'
    //    public uint ChunkSize;
    //}

    //[StructLayout(LayoutKind.Sequential, Pack = 1)]
    //unsafe struct X_Chunk_IACT
    //{
    //    public static (string, int) Struct = (">2I", sizeof(X_Chunk_IACT));
    //    public uint Magic; // 'IACT'
    //    public uint ChunkSize;
    //}

    //[StructLayout(LayoutKind.Sequential, Pack = 1)]
    //unsafe struct X_Chunk_PSAD
    //{
    //    public static (string, int) Struct = (">2I", sizeof(X_Chunk_PSAD));
    //    public uint Magic; // 'PSAD'
    //    public uint ChunkSize;
    //}

    #endregion

    public Binary_San(BinaryReader r, int fileSize) {
        const uint ANIM_MAGIC = 0x414e494d;
        const uint AHDR_MAGIC = 0x41484452;
        const uint FRME_MAGIC = 0x46524d45;

        //const uint NPAL_MAGIC = 0x4e50414c;
        //const uint ZFOB_MAGIC = 0x5a464f42;

        // read header
        var header = r.ReadS<X_Header>();
        if (header.Magic != ANIM_MAGIC) throw new FormatException("BAD MAGIC");

        // read aheader
        var aheader = r.ReadS<X_AHeader>();
        if (aheader.Magic != AHDR_MAGIC) throw new FormatException("BAD MAGIC");
        var aheaderBody = r.ReadBytes((int)aheader.Size - 6);

        // read frames
        for (var f = 0; f < aheader.NumFrames; f++) {
            var chunk = r.ReadS<X_Chunk>();
            if (chunk.Magic != FRME_MAGIC) throw new FormatException("BAD MAGIC");
            var chunkEnd = r.BaseStream.Position + chunk.ChunkSize;
            while (r.BaseStream.Position < chunkEnd) {
                chunk = r.ReadS<X_Chunk>();
                switch (chunk.Magic) {
                    //case NPAL_MAGIC:
                    //case ZFOB_MAGIC:
                    default:
                        var z = BitConverter.GetBytes(chunk.Magic); z.Reverse();
                        Log.Info($"{Encoding.ASCII.GetString(z)}");
                        r.Skip(chunk.Size);
                        break;
                }
            }
        }
    }

    void HandleFrame(BinaryReader r, int frameSize) {
    }

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Sbi", Name = Path.GetFileName(file.Path), Value = null, Tag = Path.GetExtension(file.Path) }),
    ];
}

#endregion

#region Binary_XX

public unsafe class Binary_XX : ArcBinary<Binary_XX> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var files = source.Files = [];

        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        throw new NotImplementedException();
    }
}

#endregion

#region Binary_Xga

// https://en.wikipedia.org/wiki/Color_Graphics_Adapter
// https://www.quora.com/What-is-the-difference-between-an-EGA-and-VGA-card-What-are-the-benefits-of-using-an-EGA-or-VGA-card-over-a-standard-VGA-card#:~:text=EGA%20(Enhanced%20Graphics%20Adapter)%20was,graphics%20and%20more%20detailed%20images.

public unsafe class Binary_Xga : IHaveMetaInfo, ITexture {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Xga(r, f));

    #region Headers

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct X_Header {
        public static (string, int) Struct = ("<4B6H48c2B4H54c", sizeof(X_Header));
        public byte Magic;              // Fixed header field valued at a hexadecimal
        public byte Version;            // Version number referring to the Paintbrush software release
        public byte Encoding;           // Method used for encoding the image data
        public byte Bpp;                // Number of bits constituting one plane
        public ushort XMin;             // Minimum x co-ordinate of the image position
        public ushort YMin;             // Minimum y co-ordinate of the image position
        public ushort XMax;             // Maximum x co-ordinate of the image position
        public ushort YMax;             // Maximum y co-ordinate of the image position
        public ushort HDpi;             // Horizontal image resolution in DPI
        public ushort VDpi;             // Vertical image resolution in DPI
        public fixed byte Palette[48];  // EGA palette for 16-color images
        public byte Reserved1;          // First reserved field
        public byte BitPlanes;          // Number of color planes constituting the pixel data
        public ushort Bpr;              // Number of bytes of one color plane representing a single scan line
        public ushort Mode;             // Mode in which to construe the palette
        public ushort HRes;             // horizontal resolution of the source system's screen
        public ushort VRes;             // vertical resolution of the source system's screen
        public fixed byte Reserved2[54]; // Second reserved field, intended for future extension
    }

    #endregion

    public Binary_Xga(BinaryReader r, FileSource f) {
        Header = r.ReadS<X_Header>();
        if (Header.Magic != 0x0a) throw new FormatException("BAD MAGIC");
        Body = r.ReadToEnd();
    }

    X_Header Header;
    byte[] Body;

    #region ITexture
    static readonly object Format = (TextureFormat.RGBA32, TexturePixel.Unknown);
    //(TextureGLFormat.Rgba8, TextureGLPixelFormat.Rgba, TextureGLPixelType.UnsignedByte),
    //(TextureGLFormat.Rgba8, TextureGLPixelFormat.Rgba, TextureGLPixelType.UnsignedByte),
    //TextureUnityFormat.RGBA32,
    //TextureUnrealFormat.Unknown);
    public int Width { get; } = 320;
    public int Height { get; } = 200;
    public int Depth { get; } = 0;
    public int MipMaps { get; } = 1;
    public TextureFlags TexFlags { get; } = 0;
    public T Create<T>(string platform, Func<object, T> func) {
        //var bytes = Header.Bpp switch
        //{
        //    //8 => Decode8bpp(),
        //    //1 => Decode4bpp(),
        //    _ => throw new FormatException($"Unsupported bpp: {Header.Bpp}"),
        //};
        return func(new TextureAsBytes(null, Format, null)); // bytes;
    }
    #endregion

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new($"{nameof(Binary_Xga)}", items: [
            new($"Width: {Width}"),
            new($"Height: {Height}"),
        ])
    ];
}
#endregion