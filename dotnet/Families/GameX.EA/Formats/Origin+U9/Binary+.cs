using GameX.Uncore.Formats;
using GameX.EA.Games.U9;
using OpenX.Gfx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

// https://wiki.ultimacodex.com/wiki/Ultima_IX_internal_formats#FLX_Format

namespace GameX.EA.Formats.U9;

#region Binary_Music

public unsafe class Binary_Music : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Music(r));

    #region Records

    #endregion

    // file: sound/music.flx:file0000.sfm
    public Binary_Music(BinaryReader r) {
    }

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag)
        => new List<MetaInfo> {
            new MetaInfo(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = "Music File" }),
            new MetaInfo("Music", items: new List<MetaInfo> {
                //new MetaInfo($"Records: {Records.Length}"),
            })
        };
}

#endregion

#region Binary_Sfx

public unsafe class Binary_Sfx : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Sfx(r));

    #region Records

    #endregion

    // file: sound/sfx.flx:file0000.sfx
    public Binary_Sfx(BinaryReader r) {
    }

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag)
        => new List<MetaInfo> {
            new MetaInfo(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = "Sfx File" }),
            new MetaInfo("Sfx", items: new List<MetaInfo> {
                //new MetaInfo($"Records: {Records.Length}"),
            })
        };
}

#endregion

#region Binary_Speech

public unsafe class Binary_Speech : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Speech(r));

    #region Records

    #endregion

    // file: sound/Speech.flx:file0000.spk
    public Binary_Speech(BinaryReader r) {
    }

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag)
        => new List<MetaInfo> {
            new MetaInfo(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = "Speech File" }),
            new MetaInfo("Speech", items: new List<MetaInfo> {
                //new MetaInfo($"Records: {Records.Length}"),
            })
        };
}

#endregion

#region Binary_AnimU9

public unsafe class Binary_AnimU9 : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_AnimU9(r));

    #region Records

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct AnimHeader {
        public static (string, int) Struct = ("<IQIQ", sizeof(AnimHeader));
        public uint Index;              // Same as the record index.
        public ulong Unknown1;          //
        public uint FrameCount;         // The maximum number of frames.
        public ulong Unknown2;           //
    }

    public struct AnimPart {
        public uint Id;
        public string Name;
        public AnimFrame[] Frames;
        public override string ToString() => $"{Id:000}: {Name}";
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct AnimFrame {
        public static (string, int) Struct = ("<5HI", sizeof(AnimFrame));
        public uint MS;             // The number of milliseconds from the start of the animation to display this frame for this part.
        public float RotationW;     // Rotation quaternion
        public float RotationX;     // Rotation quaternion
        public float RotationY;     // Rotation quaternion
        public float RotationZ;     // Rotation quaternion
        public Vector3 Position;    // The relative transform for positioning the part.
        public Vector3 Scale;       // The scaling factor.
    }

    public string Filename;
    public uint[] Elements;
    public AnimPart[] Parts;
    public (uint, uint, uint)[] Suffixs;

    #endregion

    // file: static/anim.flx:file00ac.anim
    public Binary_AnimU9(BinaryReader r) {
        var header = r.ReadS<AnimHeader>();
        Filename = r.ReadL32AString();
        Elements = r.ReadL32PArray<uint>("I");
        Parts = r.ReadFArray(s => new AnimPart {
            Id = r.ReadUInt32(),
            Name = r.ReadL32AString(),
            Frames = r.ReadL32SArray<AnimFrame>(),
        }, r.ReadInt32());
        Suffixs = r.ReadL32PArray<(uint, uint, uint)>("3I");
    }

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag)
        => new List<MetaInfo> {
            new MetaInfo(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = $"Anim: {Filename}" }),
            new MetaInfo("Anim", items: new List<MetaInfo> {
                new MetaInfo($"Elements: {Elements.Length}"),
                new MetaInfo($"Parts: {Parts.Length}"),
                new MetaInfo($"Suffixs: {Suffixs.Length}"),
            })
        };
}

#endregion

#region Binary_Bitmap

public unsafe class Binary_Bitmap : IHaveMetaInfo, ITexture {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Bitmap(r, s));

    #region Headers

    class Record(int width, int height, byte[] pixels) {
        public int Width = width;
        public int Height = height;
        public byte[] Pixels = pixels;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BmpHeader {
        public static (string, int) Struct = ("<5HI", sizeof(BmpHeader));
        public ushort Width;        // Maximum width in pixels of all frames.
        public ushort Format;       // Possibly format-related.
        public ushort Height;       // Maximum height in pixels of all frames.
        public ushort Compression;  // 0 = uncompressed, 1 = 8-bit compression of some sort.
        public uint FrameCount;   // Number of frames.
        public uint Reserved;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BmpFrameOffset {
        public static (string, int) Struct = ("<2I", sizeof(BmpFrameOffset));
        public uint Offset;     // Offset of the frame from the beginning of the file.
        public uint Size;       // Length of the frame in bytes.
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BmpFrame {
        public static (string, int) Struct = ("<2H4I", sizeof(BmpFrame));
        public ushort Unknown1;     // Unknown
        public ushort Unknown2;     // Unknown, usually 0x6000.
        public uint Width;          // Width in pixels of the frame.
        public uint Height;         // Height in pixels of the frame.
        public uint Unknown3;       // Unknown, almost always 0.
        public uint Unknown4;       // Unknown, almost always 0.
    }

    int Index = 0;
    Record Current => Records[Index];
    Record[] Records;
    int BytesPerPixel = 1;

    #endregion

    // file: static/bitmap16.flx:file0001.bmp
    public Binary_Bitmap(BinaryReader r, Archive s) {
        switch ((char)s.Tag) {
            case '6': BytesPerPixel = 2; break;
            case 'c': BytesPerPixel = 2; break;
        }

        // get palette
        byte[][] palette = null;
        if (BytesPerPixel == 1) palette = Database.Palette?.Records ?? throw new NotImplementedException();

        // read header
        var header = r.ReadS<BmpHeader>();
        var compression = header.Compression;

        // read records
        Records = r.ReadSArray<BmpFrameOffset>((int)header.FrameCount).Select(s => {
            r.Seek(s.Offset);
            var frame = r.ReadS<BmpFrame>();
            int width = (int)frame.Width, height = (int)frame.Height;
            var offsets = r.ReadPArray<uint>("I", height); // Offset to the data for each row relative to the start of the resource.
            if (offsets[0] == 0xcdcdcdcd) // unknownFrame
                return new Record(width, height, null);
            r.Seek(s.Offset + offsets[0]);
            var length = width * height * BytesPerPixel;
            var data = compression == 1 ? r.DecompressLz4((int)s.Size, length) : r.ReadBytes(length);
            //if (length != data.Length) throw new Exception("Length");
            return new Record(width, height, BytesPerPixel == 1 ? data.SelectMany(x => palette[x]).ToArray() : data);
        }).ToArray();
    }

    #region ITexture
    static readonly object[] Format = [
        (TextureFormat.RGBA32, TexturePixel.Int | TexturePixel.Reversed),
        (TextureFormat.RGB565, TexturePixel.Unknown) ];
    //// format-0
    //((TextureGLFormat.Rgba, TextureGLPixelFormat.Rgba, TextureGLPixelType.UnsignedInt8888Reversed),
    //(TextureGLFormat.Rgba, TextureGLPixelFormat.Rgba, TextureGLPixelType.UnsignedInt8888Reversed),
    //TextureUnityFormat.Unknown,
    //TextureUnrealFormat.Unknown),
    //// format-1
    //((TextureGLFormat.Rgb, TextureGLPixelFormat.Rgb, TextureGLPixelType.UnsignedShort565),
    //(TextureGLFormat.Rgb, TextureGLPixelFormat.Rgb, TextureGLPixelType.UnsignedShort565),
    //TextureUnityFormat.Unknown,
    //TextureUnrealFormat.Unknown)};
    public int Width => Current.Width;
    public int Height => Current.Height;
    public int Depth { get; } = 0;
    public int MipMaps { get; } = 1;
    public TextureFlags TexFlags { get; } = 0;
    public T Create<T>(string platform, Func<object, T> func) => func(new TextureAsBytes(Current?.Pixels, Format[BytesPerPixel == 1 ? 0 : 1], null));

    #endregion

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("Bitmap", items: [
            new($"BytesPerPixel: {BytesPerPixel}"),
            new($"Index: {Index}"),
            new($"Width: {Current.Width}"),
            new($"Height: {Current.Height}"),
        ])
    ];
}

#endregion

#region Binary_Book

public unsafe class Binary_Book : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Book(r));

    #region Records

    public string Title;
    public string Body;

    #endregion

    // file: static/BOOKS-EN.FLX:file0000.book
    public Binary_Book(BinaryReader r) {
        Title = r.ReadL32AString();
        Body = r.ReadL32AString();
    }

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag)
        => new List<MetaInfo> {
            new MetaInfo(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = Body }),
            new MetaInfo("Book", items: new List<MetaInfo> {
                new MetaInfo($"Title: {Title}"),
            })
        };
}

#endregion

#region Binary_Text

public unsafe class Binary_Text : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Text(r, (int)f.FileSize));

    #region Records

    public string Text;

    #endregion

    // file: static/misctext.flx:file0000.str
    // file: static/text.flx:file0000.str
    public Binary_Text(BinaryReader r, int length) {
        Text = Encoding.Unicode.GetString(r.ReadBytes(length));
    }

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag)
        => new List<MetaInfo> {
            new MetaInfo(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = Text }),
            new MetaInfo("Text", items: new List<MetaInfo> {
            })
        };
}

#endregion

#region Binary_Mesh

public unsafe class Binary_Mesh : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Mesh(r));

    #region Records

    #endregion

    // file: static/sappear.flx:file0000.mesh
    public Binary_Mesh(BinaryReader r) {
    }

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag)
        => new List<MetaInfo> {
            new MetaInfo(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = "Mesh File" }),
            new MetaInfo("Mesh", items: new List<MetaInfo> {
                //new MetaInfo($"Records: {Records.Length}"),
            })
        };
}

#endregion

#region Binary_Texture

public unsafe class Binary_Texture : IHaveMetaInfo, ITexture {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Texture(r, s));

    #region Records

    int BytesPerPixel = 1;
    byte[] Pixels;


    #endregion

    // file: static/Texture8.9:file043f.tex
    // file: static/texture16.9:file043f.tex
    public Binary_Texture(BinaryReader r, Archive s) {
        switch ((char)s.Tag) {
            case '6': BytesPerPixel = 2; break;
        }

        // get palette
        byte[][] palette = null;
        if (BytesPerPixel == 1) palette = Database.Palette?.Records ?? throw new NotImplementedException();

        // read header
        var width = Width = r.ReadInt32();
        var height = Height = r.ReadInt32();
        r.Skip(8);

        // read record
        var length = width * height * BytesPerPixel;
        var data = r.ReadBytes(width * height * BytesPerPixel);
        Pixels = BytesPerPixel == 1 ? data.SelectMany(x => palette[x]).ToArray() : data;
    }

    #region ITexture
    static object[] Formats = [
        (TextureFormat.RGBA32, TexturePixel.Int | TexturePixel.Reversed),
        (TextureFormat.RGB565, TexturePixel.Unknown) ];
    //// format-0
    //((TextureGLFormat.Rgba, TextureGLPixelFormat.Rgba, TextureGLPixelType.UnsignedInt8888Reversed),
    //(TextureGLFormat.Rgba, TextureGLPixelFormat.Rgba, TextureGLPixelType.UnsignedInt8888Reversed),
    //TextureUnityFormat.Unknown,
    //TextureUnrealFormat.Unknown),
    //// format-1
    //((TextureGLFormat.Rgb, TextureGLPixelFormat.Rgb, TextureGLPixelType.UnsignedShort565),
    //(TextureGLFormat.Rgb, TextureGLPixelFormat.Rgb, TextureGLPixelType.UnsignedShort565),
    //TextureUnityFormat.Unknown,
    //TextureUnrealFormat.Unknown)};
    public int Width { get; }
    public int Height { get; }
    public int Depth { get; } = 0;
    public int MipMaps { get; } = 1;
    public TextureFlags TexFlags { get; } = 0;
    public T Create<T>(string platform, Func<object, T> func) => func(new TextureAsBytes(Pixels, Formats[BytesPerPixel == 1 ? 0 : 1], null));
    #endregion

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("Texture", items: [
            new($"BytesPerPixel: {BytesPerPixel}"),
            new($"Width: {Width}"),
            new($"Height: {Height}"),
        ])
    ];
}

#endregion

#region Binary_Typename

public unsafe class Binary_Typename : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Typename(r));

    #region Records

    public uint ScriptId;       // Either 0, -1, or rarely a value above 255. Possibly script-related.
    public ushort IconId;         // Inventory Icon ID for an image in "static/bitmaps16.flx" or "static/bitmaps8.flx".
    public string ToolTip;      // Tooltip for the type. Null-terminated text.

    #endregion

    // file: static/TYPENAME.FLX:file0001.type
    public Binary_Typename(BinaryReader r) {
        ScriptId = r.ReadUInt32();
        IconId = r.ReadUInt16();
        ToolTip = r.ReadVWString();
    }

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag)
        => new List<MetaInfo> {
            new MetaInfo(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = ToolTip }),
            new MetaInfo("Typename", items: new List<MetaInfo> {
                new MetaInfo($"ScriptId: {ScriptId}"),
                new MetaInfo($"IconId: {IconId}"),
            })
        };
}

#endregion

#region Binary_U9

public unsafe class Binary_U9 : ArcBinary<Binary_U9> {
    #region Factories

    public static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game)
        => source.Path.ToLowerInvariant() switch {
            //"abc" => (0, Binary_Palette.Factory),
            _ => Path.GetExtension(source.Path).ToLowerInvariant() switch {
                ".pal" => (0, Binary_Pal.Factory_4),
                ".sfm" => (0, Binary_Music.Factory),
                ".sfx" => (0, Binary_Sfx.Factory),
                ".spk" => (0, Binary_Speech.Factory),
                ".anim" => (0, Binary_AnimU9.Factory),
                ".bmp" => (0, Binary_Bitmap.Factory),
                ".book" => (0, Binary_Book.Factory),
                ".str" => (0, Binary_Text.Factory),
                ".mesh" => (0, Binary_Mesh.Factory),
                ".tex" => (0, Binary_Texture.Factory),
                ".type" => (0, Binary_Typename.Factory),
                _ => (0, null),
            }
        };

    #endregion

    #region Headers
    // https://wiki.ultimacodex.com/wiki/Ultima_IX_Internal_Formats#FLX_Format

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct FlxRecord {
        public static (string, int) Struct = ("<2I", sizeof(FlxRecord));
        public uint Offset;     // Offset of the record from the start of the file, or 0 if there is no record in this entry.
        public uint FileSize;   // Length of the record in bytes.
    }

    #endregion

    static (string name, string ext)[] NameToExts = {
        ("music", ".sfm"),
        ("sfx", ".sfx"),
        ("speech", ".spk"),
        ("anim", ".anim"),
        ("bitmap", ".bmp"),
        ("book", ".book"),
        ("texture", ".tex"),
        ("text", ".str"),
        ("sappear", ".mesh"),
        ("typename", ".type"),
    };

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var fileName = Path.GetFileName(source.BinPath).ToLowerInvariant();
        var nameToExt = NameToExts.FirstOrDefault(x => fileName.Contains(x.name));
        var ext = nameToExt.ext ?? ".dat";

        source.Tag = Path.GetFileNameWithoutExtension(fileName)[^1];

        // read header
        r.Seek(0x50);
        var numFiles = r.ReadInt32();
        r.Seek(0x80);

        // read files
        var i = 0;
        source.Files = r.ReadSArray<FlxRecord>(numFiles).Select(s => new FileSource {
            Path = $"file{i++:x4}{ext}",
            FileSize = s.FileSize,
            Offset = s.Offset,
        }).Where(x => x.Offset != 0).ToList();
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        r.Seek(file.Offset);
        return Task.FromResult((Stream)new MemoryStream(r.ReadBytes((int)file.FileSize)));
    }
}

#endregion
