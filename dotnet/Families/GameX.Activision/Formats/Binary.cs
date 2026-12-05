using GameX.Activision.Formats.Casc;
using ICSharpCode.SharpZipLib.Zip;
using OpenX.Gfx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Compression;
using static GameX.Activision.Formats.Binary_Iwi.FORMAT;
using ZipFile = ICSharpCode.SharpZipLib.Zip.ZipFile;

namespace GameX.Activision.Formats;

#region Binary_Abc

public class Binary_Abc : IHaveMetaInfo {
    public Binary_Abc() { }
    public Binary_Abc(BinaryReader r) => Read(r);

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new("BinaryPak", items: [
            //new($"Type: {Type}"),
        ])
    ];

    public unsafe void Read(BinaryReader r)
        => throw new NotImplementedException();
}

#endregion

#region Binary_D3dBsp
// https://github.com/SE2Dev/D3DBSP_Converter

public class Binary_D3dBsp : IHaveMetaInfo {
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "UnknownFileModel", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Gsc
// https://github.com/SE2Dev/gsc_parser

public class Binary_Gsc : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Gsc());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "GSC", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Iwi
// https://github.com/XLabsProject/img-format-helper - IWI
// https://github.com/DentonW/DevIL/blob/master/DevIL/src-IL/src/il_iwi.cpp - IWI
// https://github.com/XLabsProject/img-format-helper - IWI

public class Binary_Iwi : ITexture, IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Iwi(r));

    #region Headers

    public enum VERSION : byte {
        /// <summary>
        /// COD2
        /// </summary>
        COD2 = 0x05,
        /// <summary>
        /// COD4
        /// </summary>
        COD4 = 0x06,
        /// <summary>
        /// COD5
        /// </summary>
        COD5 = 0x06,
        /// <summary>
        /// CODMW2
        /// </summary>
        CODMW2 = 0x08,
        /// <summary>
        /// CODMW3
        /// </summary>
        CODMW3 = 0x08,
        /// <summary>
        /// CODBO1
        /// </summary>
        CODBO1 = 0x0D,
        /// <summary>
        /// CODBO2
        /// </summary>
        CODBO2 = 0x1B,
    }

    public enum FORMAT : byte {
        /// <summary>
        /// ARGB32 - DDS_Standard_A8R8G8B8
        /// </summary>
        ARGB32 = 0x01,
        /// <summary>
        /// RGB24 - DDS_Standard_R8G8B8
        /// </summary>
        RGB24 = 0x02,
        /// <summary>
        /// GA16 - DDS_Standard_D16_UNORM
        /// </summary>
        GA16 = 0x03,
        /// <summary>
        /// A8 - DDS_Standard_A8_UNORM
        /// </summary>
        A8 = 0x04,
        /// <summary>
        /// A8b - DDS_Standard_A8_UNORM
        /// </summary>
        A8b = 0x05,
        /// <summary>
        /// JPG
        /// </summary>
        JPG = 0x07,
        /// <summary>
        /// DXT1 - DDS_BC1_UNORM;
        /// </summary>
        DXT1 = 0x0B,
        /// <summary>
        /// DXT3 - DDS_BC2_UNORM
        /// </summary>
        DXT2 = 0x0C,
        /// <summary>
        /// DXT5 - DDS_BC3_UNORM
        /// </summary>
        DXT3 = 0x0D,
        /// <summary>
        /// DXT5 - DDS_BC5_UNORM
        /// </summary>
        DXT5 = 0x0E,
    }

    [Flags]
    public enum FLAGS : byte {
        NOPICMIP = 1 << 0,
        /// <summary>
        /// NOMIPMAPS
        /// </summary>
        NOMIPMAPS = 1 << 1,
        /// <summary>
        /// CUBEMAP
        /// </summary>
        CUBEMAP = 1 << 2,
        /// <summary>
        /// VOLMAP
        /// </summary>
        VOLMAP = 1 << 3,
        /// <summary>
        /// STREAMING
        /// </summary>
        STREAMING = 1 << 4,
        /// <summary>
        /// LEGACY_NORMALS
        /// </summary>
        LEGACY_NORMALS = 1 << 5,
        /// <summary>
        /// CLAMP_U
        /// </summary>
        CLAMP_U = 1 << 6,
        /// <summary>
        /// CLAMP_V
        /// </summary>
        CLAMP_V = 1 << 7,
    }

    [Flags]
    public enum FLAGS_EXT : int {
        /// <summary>
        /// DYNAMIC
        /// </summary>
        DYNAMIC = 1 << 16,
        /// <summary>
        /// RENDER_TARGET
        /// </summary>
        RENDER_TARGET = 1 << 17,
        /// <summary>
        /// SYSTEMMEM
        /// </summary>
        SYSTEMMEM = 1 << 18
    }

    /// <summary>
    /// Describes a IWI file header.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public unsafe struct HEADER {
        /// <summary>
        /// MAGIC (IWi)
        /// </summary>
        public const uint MAGIC = 0x69574900;
        /// <summary>
        /// Struct
        /// </summary>
        public static (string, int) Struct = ("<2c3H", sizeof(HEADER));
        /// <summary>
        /// Format
        /// </summary>
        [MarshalAs(UnmanagedType.U1)] public FORMAT Format;
        /// <summary>
        /// Usage
        /// </summary>
        [MarshalAs(UnmanagedType.U1)] public FLAGS Flags;
        /// <summary>
        /// Width
        /// </summary>
        public ushort Width;
        /// <summary>
        /// Height
        /// </summary>
        public ushort Height;
        /// <summary>
        /// Depth
        /// </summary>
        public ushort Depth;

        /// <summary>
        /// Verifies this instance.
        /// </summary>
        public void Verify() {
            if (Width == 0 || Height == 0) throw new FormatException($"Invalid DDS file header");
            if (Format >= DXT1 && Format <= DXT5 && Width != MathX.NextPower(Width) && Height != MathX.NextPower(Height)) throw new FormatException($"DXT images must have power-of-2 dimensions..");
            if (Format > DXT5) throw new FormatException($"Unknown Format: {Format}");
        }

        public static byte[] Read(BinaryReader r, out HEADER header, out Range[] ranges, out (FORMAT type, object value) format) {
            var magic = r.ReadUInt32();
            var version = (VERSION)(magic >> 24);
            magic <<= 8;
            if (magic != MAGIC) throw new FormatException($"Invalid IWI file magic: {magic}.");
            if (version == VERSION.CODMW2) r.Seek(8);
            header = r.ReadS<HEADER>();
            header.Verify();

            // read mips offsets
            r.Seek(version switch {
                VERSION.COD2 => 0xC,
                VERSION.COD4 => 0xC,
                VERSION.CODMW2 => 0x10,
                VERSION.CODBO1 => 0x10,
                VERSION.CODBO2 => 0x20,
                _ => throw new FormatException($"Invalid IWI Version: {version}."),
            });

            var mips = r.ReadPArray<int>("i", version < VERSION.CODBO1 ? 4 : 8);
            var mipsLength = mips[0] == mips[1] || mips[0] == mips[^1] ? 1 : mips.Length - 1;
            var mipsBase = mipsLength == 1 ? (int)r.Tell() : mips[^1];
            var size = (int)(r.BaseStream.Length - mipsBase);
            ranges = mipsLength > 1
                ? Enumerable.Range(0, mipsLength).Select(i => new Range(mips[i + 1] - mipsBase, mips[i] - mipsBase)).ToArray()
                : [new Range(0, size)];
            r.Seek(mipsBase);
            format = header.Format switch {
                ARGB32 => (ARGB32, (TextureFormat.ARGB32, TexturePixel.Unknown)),
                RGB24 => (RGB24, (TextureFormat.RGB24, TexturePixel.Unknown)),
                DXT1 => (DXT1, (TextureFormat.DXT1, TexturePixel.Unknown)),
                DXT2 => (DXT2, (TextureFormat.DXT3, TexturePixel.Unknown)),
                DXT3 => (DXT3, (TextureFormat.DXT3, TexturePixel.Unknown)),
                DXT5 => (DXT5, (TextureFormat.DXT5, TexturePixel.Unknown)),
                _ => throw new ArgumentOutOfRangeException(nameof(Header.Format), $"{header.Format}"),
            };
            return r.ReadBytes(size);
        }
    }

    #endregion

    public Binary_Iwi(BinaryReader r) {
        Bytes = HEADER.Read(r, out Header, out Mips, out Format);
    }

    HEADER Header;
    Range[] Mips;
    byte[] Bytes;

    #region ITexture
    readonly (FORMAT type, object value) Format;
    public int Width => Header.Width;
    public int Height => Header.Height;
    public int Depth => 0;
    public int MipMaps => Mips.Length;
    public TextureFlags TexFlags => (Header.Flags & FLAGS.CUBEMAP) != 0 ? TextureFlags.CUBE_TEXTURE : 0;
    public T Create<T>(string platform, Func<object, T> func) => func(new TextureAsBytes(Bytes, Format.value, Mips));
    #endregion

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
            new("Texture", items: [
                new($"Format: {Format.type}"),
                new($"Width: {Header.Width}"),
                new($"Height: {Header.Height}"),
                new($"Mipmaps: {Mips.Length}"),
            ]),
        ];
}

#endregion

// Nameless fastfile rows are the index record. These factories do not read it.

#region Binary_Xmp

public class Binary_Xmp : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Xmp());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "XMP", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Phy

public class Binary_Phy : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Phy());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "PHY", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Xan

public class Binary_Xan : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Xan());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "XAN", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Xmd

public class Binary_Xmd : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Xmd());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "XMD", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Mat

public class Binary_Mat : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Mat());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "MAT", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Tec

public class Binary_Tec : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Tec());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "TEC", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Snd

public class Binary_Snd : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Snd());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "SND", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Crv

public class Binary_Crv : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Crv());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "CRV", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Lds

public class Binary_Lds : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Lds());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "LDS", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Csp

public class Binary_Csp : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Csp());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "CSP", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Cmp

public class Binary_Cmp : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Cmp());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "CMP", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Cmm

public class Binary_Cmm : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Cmm());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "CMM", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Gsp

public class Binary_Gsp : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Gsp());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "GSP", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Gmp

public class Binary_Gmp : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Gmp());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "GMP", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Ent

public class Binary_Ent : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Ent());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "ENT", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Gfx

public class Binary_Gfx : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Gfx());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "GFX", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Lgt

public class Binary_Lgt : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Lgt());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "LGT", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Uim

public class Binary_Uim : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Uim());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "UIM", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Fnt

public class Binary_Fnt : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Fnt());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "FNT", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Mnf

public class Binary_Mnf : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Mnf());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "MNF", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Mnu

public class Binary_Mnu : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Mnu());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "MNU", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Loc

public class Binary_Loc : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Loc());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "LOC", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Wep

public class Binary_Wep : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Wep());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "WEP", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Sdg

public class Binary_Sdg : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Sdg());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "SDG", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Fx

public class Binary_Fx : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Fx());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "FX", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Ifx

public class Binary_Ifx : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Ifx());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "IFX", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Ait

public class Binary_Ait : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Ait());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "AIT", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Mpt

public class Binary_Mpt : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Mpt());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "MPT", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Chr

public class Binary_Chr : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Chr());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "CHR", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Xma

public class Binary_Xma : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Xma());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "XMA", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Raw

public class Binary_Raw : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Raw());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "RAW", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Tbl

public class Binary_Tbl : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Tbl());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "TBL", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Pcm

public class Binary_Pcm : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Pcm());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "PCM", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Xms

public class Binary_Xms : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Xms());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "XMS", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Psh

public class Binary_Psh : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Psh());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "PSH", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Vsh

public class Binary_Vsh : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Vsh());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "VSH", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Vdl

public class Binary_Vdl : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Vdl());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "VDL", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Fxm

public class Binary_Fxm : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Fxm());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "FXM", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Lbd

public class Binary_Lbd : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Lbd());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "LBD", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Sdd

public class Binary_Sdd : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Sdd());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "SDD", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Trc

public class Binary_Trc : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Trc());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "TRC", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Veh

public class Binary_Veh : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Veh());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "VEH", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Ame

public class Binary_Ame : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Ame());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "AME", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Gls

public class Binary_Gls : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Gls());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "GLS", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Aip

public class Binary_Aip : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Aip());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "AIP", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Vtr

public class Binary_Vtr : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Vtr());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "VTR", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Att

public class Binary_Att : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Att());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "ATT", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Sfx

public class Binary_Sfx : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Sfx());

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "SFX", Name = Path.GetFileName(file.Path), Value = this })
    ];
}

#endregion

#region Binary_Blizzard

public unsafe class Binary_Blizzard : ArcBinary<Binary_Blizzard> {
    CascContext casc;

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var files = source.Files = [];

        // load casc
        var editions = source.Game.Editions;
        var product = editions.First().Key;
        casc = new CascContext();
        casc.Read(source.BinPath, product, files);
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default)
        => Task.FromResult(casc.ReadData(file));
}

#endregion

#region Binary_Pak

public class Binary_Pak : IHaveMetaInfo {
    public Binary_Pak() { }
    public Binary_Pak(BinaryReader r) => Read(r);

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new("Binary_Pak", items: [
            //new($"Type: {Type}"),
        ])
    ];

    public unsafe void Read(BinaryReader r)
        => throw new NotImplementedException();
}

#endregion
