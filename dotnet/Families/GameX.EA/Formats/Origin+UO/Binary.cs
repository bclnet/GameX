using GameX.EA.Structs.UO;
using OpenX.Gfx;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using GameX.Uncore.Formats;
using GameX.Microsoft.Formats;
using static GameX.EA.Formats.UO.Binary_UO;
using OpenX;

namespace GameX.EA.Formats.UO;

#region Binary_Anim - TODO

public unsafe class Binary_Anim : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Anim(r));

    // file: xxx
    public Binary_Anim(BinaryReader r) {
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("Anim", items: [
            //new ($"Default: {Default.GumpID}"),
        ])
    ];
}

#endregion

#region Binary_AnimDef

public class Binary_Animdef : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Animdef(r.ToStream()));

    #region Headers

    public enum MobType {
        Null = -1,
        Monster = 0,
        Animal = 1,
        Humanoid = 2
    }

    struct Record(string type, string flags) {
        public string Flags = flags;
        public MobType AnimationType = type switch {
            "MONSTER" => MobType.Monster,
            "ANIMAL" => MobType.Animal,
            "SEA_MONSTER" => MobType.Monster,
            "HUMAN" => MobType.Humanoid,
            "EQUIPMENT" => MobType.Humanoid,
            _ => MobType.Null,
        };
    }

    #endregion

    readonly Dictionary<int, Record> Records = [];

    // file: Anim1.def, Anim2.def
    public Binary_Animdef(StreamReader r) {
        string line;
        while ((line = r.ReadLine()) != null) {
            line = line.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            var data = line.Replace("   ", "\t").Split('\t');
            var bodyID = int.Parse(data[0]);
            Records[bodyID] = new Record(data[1].Trim(), data[2].Trim());
        }
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("MobType", items: [
            new($"Count: {Records.Count}"),
        ])
    ];
}

#endregion

#region Binary_Animdata

public unsafe class Binary_Animdata : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Animdata(r));

    #region Headers

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct AnimRecord {
        public static (string, int) Struct = ("<64b4B", 68);
        public fixed sbyte Frames[64];
        public byte Unknown;
        public byte FrameCount;
        public byte FrameInterval;
        public byte StartInterval;
    }

    public class Record {
        [JsonIgnore] public sbyte[] Frames = new sbyte[64];
        public byte FrameCount;
        public byte FrameInterval;
        public byte StartInterval;

        internal Record(ref AnimRecord record) {
            fixed (sbyte* frames_ = record.Frames) Frames = UnsafeX.FixedTArray(frames_, 64);
            FrameCount = record.FrameCount;
            FrameInterval = record.FrameInterval;
            StartInterval = record.StartInterval;
        }
    }

    public readonly Dictionary<int, Record> Records = [];

    #endregion

    // file: animdata.mul
    public Binary_Animdata(BinaryReader r) {
        var id = 0;
        var length = r.BaseStream.Length / (4 + (8 * (64 + 4)));
        for (var i = 0; i < length; i++) {
            r.Skip(4);
            var records = r.ReadSArray<AnimRecord>(8);
            for (var j = 0; j < 8; j++, id++) {
                ref AnimRecord record = ref records[j];
                if (record.FrameCount > 0) Records[id] = new Record(ref record);
            }
        }
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("Animdata", items: [
            new($"Records: {Records.Count}"),
        ])
    ];
}

#endregion

#region Binary_AsciiFont

public unsafe class Binary_AsciiFont : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_AsciiFont(r));

    #region Headers

    public class AsciiFont {
        public byte[][] Characters = new byte[224][];
        public int Height;
        public byte[] Widths = new byte[224];
        public byte[] Heights = new byte[224];

        public AsciiFont(BinaryReader r) {
            r.ReadByte();
            for (var i = 0; i < 224; ++i) {
                byte width = r.ReadByte(), height = r.ReadByte();
                r.ReadByte();
                Widths[i] = width; Heights[i] = height;
                if (width <= 0 || height <= 0) continue;
                if (height > Height && i < 96) Height = height;

                //var bd = MemoryMarshal.Cast<byte, ushort>(data.AsSpan(0, length << 1));
                //for (var i = 0; i < length; i++) if (bd[i] != 0) bd[i] ^= 0x8000;
                //Pixels = MemoryMarshal.Cast<ushort, byte>(bd.ToArray()).ToArray();

                var bd = new byte[width * height << 1];
                fixed (byte* bd_ = bd) {
                    var line = (ushort*)bd_;
                    for (var y = 0; y < height; ++y, line += width) {
                        ushort* cur = line;
                        for (var x = 0; x < width; ++x) {
                            var pixel = (ushort)(r.ReadByte() | (r.ReadByte() << 8));
                            cur[x] = pixel == 0 ? pixel : (ushort)(pixel ^ 0x8000);
                        }
                    }
                }
                Characters[i] = bd;
            }
        }
    }

    readonly AsciiFont[] Fonts = new AsciiFont[10];

    #endregion

    // file: fonts.mul
    public Binary_AsciiFont(BinaryReader r) {
        for (var i = 0; i < Fonts.Length; i++) Fonts[i] = new AsciiFont(r);
    }

    /// <summary>
    /// fontIndex is 0..9. The glyph index is ch - 32 (0..223).
    /// pixels1555 is little-endian BGRA1555, bit 15 opaque, or null when the glyph has no pixels.
    /// Returns false when fontIndex or ch is out of range.
    /// Returns true for an in-range slot, including an empty glyph whose width may be 0.
    /// </summary>
    public bool TryGlyph(int fontIndex, int ch, out int width, out int height, out byte[] pixels1555) {
        var g = ch - 32;
        if (fontIndex < 0 || fontIndex >= Fonts.Length || g < 0 || g >= 224) { width = 0; height = 0; pixels1555 = null; return false; }
        var font = Fonts[fontIndex];
        width = font.Widths[g]; height = font.Heights[g]; pixels1555 = font.Characters[g];
        return true;
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("AsciiFont", items: [
            new($"Fonts: {Fonts.Length}"),
        ])
    ];
}

#endregion

#region Binary_BodyConverter

public class Binary_BodyConverter : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_BodyConverter(r.ToStream()));

    #region Headers

    readonly int[] Table1;
    readonly int[] Table2;
    readonly int[] Table3;
    readonly int[] Table4;

    public bool Contains(int body)
        => Table1 != null && body >= 0 && body < Table1.Length && Table1[body] != -1
        || Table2 != null && body >= 0 && body < Table2.Length && Table2[body] != -1
        || Table3 != null && body >= 0 && body < Table3.Length && Table3[body] != -1
        || Table4 != null && body >= 0 && body < Table4.Length && Table4[body] != -1;

    public int Convert(ref int body) {
        // Converts MountItemID to BodyID
        //if (body > 0x3E93)
        //    for (var i = 0; i < MountIDConv.Length; ++i)
        //    {
        //        var conv = MountIDConv[i];
        //        if (conv[0] == body) { body = conv[1]; break; }
        //    }
        if (Table1 != null && body >= 0 && body < Table1.Length) {
            var val = Table1[body];
            if (val != -1) { body = val; return 2; }
        }
        if (Table2 != null && body >= 0 && body < Table2.Length) {
            var val = Table2[body];
            if (val != -1) { body = val; return 3; }
        }
        if (Table3 != null && body >= 0 && body < Table3.Length) {
            var val = Table3[body];
            if (val != -1) { body = val; return 4; }
        }
        if (Table4 != null && body >= 0 && body < Table4.Length) {
            var val = Table4[body];
            if (val != -1) { body = val; return 5; }
        }
        return 1;
    }

    public int GetTrueBody(int fileType, int index) {
        switch (fileType) {
            case 1:
            default: { return index; }
            case 2: {
                    if (Table1 != null && index >= 0)
                        for (var i = 0; i < Table1.Length; ++i) if (Table1[i] == index) return i;
                    break;
                }
            case 3: {
                    if (Table2 != null && index >= 0)
                        for (var i = 0; i < Table2.Length; ++i) if (Table2[i] == index) return i;
                    break;
                }
            case 4: {
                    if (Table3 != null && index >= 0)
                        for (var i = 0; i < Table3.Length; ++i) if (Table3[i] == index) return i;
                    break;
                }
            case 5: {
                    if (Table4 != null && index >= 0)
                        for (var i = 0; i < Table4.Length; ++i) if (Table4[i] == index) return i;
                    break;
                }
        }
        return -1;
    }

    #endregion

    #region Records2

    // Mounts: ItemID, BodyID
    //static readonly int[][] MountIDConv = {
    //    new [] { 0x3E94, 0xF3 }, // Hiryu
    //    new [] { 0x3E97, 0xC3 }, // Beetle
    //    new [] { 0x3E98, 0xC2 }, // Swamp Dragon
    //    new [] { 0x3E9A, 0xC1 }, // Ridgeback
    //    new [] { 0x3E9B, 0xC0 }, // Unicorn
    //    new [] { 0x3E9C, 0xBF }, // Ki-Rin
    //    new [] { 0x3E9E, 0xBE }, // Fire Steed
    //    new [] { 0x3E9F, 0xC8 }, // Horse
    //    new [] { 0x3EA0, 0xE2 }, // Grey Horse
    //    new [] { 0x3EA1, 0xE4 }, // Horse
    //    new [] { 0x3EA2, 0xCC }, // Brown Horse
    //    new [] { 0x3EA3, 0xD2 }, // Zostrich
    //    new [] { 0x3EA4, 0xDA }, // Zostrich
    //    new [] { 0x3EA5, 0xDB }, // Zostrich
    //    new [] { 0x3EA6, 0xDC }, // Llama
    //    new [] { 0x3EA7, 0x74 }, // Nightmare
    //    new [] { 0x3EA8, 0x75 }, // Silver Steed
    //    new [] { 0x3EA9, 0x72 }, // Nightmare
    //    new [] { 0x3EAA, 0x73 }, // Ethereal Horse
    //    new [] { 0x3EAB, 0xAA }, // Ethereal Llama
    //    new [] { 0x3EAC, 0xAB }, // Ethereal Zostrich
    //    new [] { 0x3EAD, 0x84 }, // Ki-Rin
    //    new [] { 0x3EAF, 0x78 }, // Minax Warhorse
    //    new [] { 0x3EB0, 0x79 }, // ShadowLords Warhorse
    //    new [] { 0x3EB1, 0x77 }, // COM Warhorse
    //    new [] { 0x3EB2, 0x76 }, // TrueBritannian Warhorse
    //    new [] { 0x3EB3, 0x90 }, // Seahorse
    //    new [] { 0x3EB4, 0x7A }, // Unicorn
    //    new [] { 0x3EB5, 0xB1 }, // Nightmare
    //    new [] { 0x3EB6, 0xB2 }, // Nightmare
    //    new [] { 0x3EB7, 0xB3 }, // Dark Nightmare
    //    new [] { 0x3EB8, 0xBC }, // Ridgeback
    //    new [] { 0x3EBA, 0xBB }, // Ridgeback
    //    new [] { 0x3EBB, 0x319 }, // Undead Horse
    //    new [] { 0x3EBC, 0x317 }, // Beetle
    //    new [] { 0x3EBD, 0x31A }, // Swamp Dragon
    //    new [] { 0x3EBE, 0x31F }, // Armored Swamp Dragon
    //    new [] { 0x3F6F, 0x9 }    // Daemon
    //};

    //public static int DeathAnimationIndex(Body body)
    //    => (object)body.Type switch
    //    {
    //        BodyType.Human => 21,
    //        BodyType.Monster => 2,
    //        BodyType.Animal => 8,
    //        _ => 2,
    //    };

    //public static int DeathAnimationFrameCount(Body body)
    //    => (object)body.Type switch
    //    {
    //        BodyType.Human => 6,
    //        BodyType.Monster => 4,
    //        BodyType.Animal => 4,
    //        _ => 4,
    //    };

    //public static bool CheckIfItemIsMount(ref int itemID)
    //{
    //    if (itemID > 0x3E93)
    //        for (var i = 0; i < MountIDConv.Length; ++i)
    //        {
    //            var conv = MountIDConv[i];
    //            if (conv[0] == itemID) { itemID = conv[1]; return true; }
    //        }
    //    return false;
    //}

    #endregion

    // file: Bodyconv.def
    public Binary_BodyConverter(StreamReader r) {
        List<int> list1 = [], list2 = [], list3 = [], list4 = [];
        int max1 = 0, max2 = 0, max3 = 0, max4 = 0;
        while (r.ReadLine() is { } line) {
            line = line.Trim();
            if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("\"#")) continue;
            try {
                var split = line.Split(['\t', ' '], StringSplitOptions.RemoveEmptyEntries);
                var hasOriginalBodyId = int.TryParse(split[0], out var original);
                if (!hasOriginalBodyId) continue;

                if (!int.TryParse(split[1], out var anim2)) anim2 = -1;
                if (!int.TryParse(split[2], out var anim3)) anim3 = -1;
                if (!int.TryParse(split[3], out var anim4)) anim4 = -1;
                if (!int.TryParse(split[4], out var anim5)) anim5 = -1;

                if (anim2 != -1) {
                    if (anim2 == 68) anim2 = 122;
                    if (original > max1) max1 = original;
                    list1.Add(original);
                    list1.Add(anim2);
                }
                if (anim3 != -1) {
                    if (original > max2) max2 = original;
                    list2.Add(original);
                    list2.Add(anim3);
                }
                if (anim4 != -1) {
                    if (original > max3) max3 = original;
                    list3.Add(original);
                    list3.Add(anim4);
                }
                if (anim5 != -1) {
                    if (original > max4) max4 = original;
                    list4.Add(original);
                    list4.Add(anim5);
                }
            }
            catch { }
            Table1 = new int[max1 + 1];
            for (var i = 0; i < Table1.Length; ++i) Table1[i] = -1;
            for (var i = 0; i < list1.Count; i += 2) Table1[list1[i]] = list1[i + 1];
            Table2 = new int[max2 + 1];
            for (var i = 0; i < Table2.Length; ++i) Table2[i] = -1;
            for (var i = 0; i < list2.Count; i += 2) Table2[list2[i]] = list2[i + 1];
            Table3 = new int[max3 + 1];
            for (var i = 0; i < Table3.Length; ++i) Table3[i] = -1;
            for (var i = 0; i < list3.Count; i += 2) Table3[list3[i]] = list3[i + 1];
            Table4 = new int[max4 + 1];
            for (var i = 0; i < Table4.Length; ++i) Table4[i] = -1;
            for (var i = 0; i < list4.Count; i += 2) Table4[list4[i]] = list4[i + 1];
        }
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("BodyConverter", items: [
            new($"Table1: {Table1.Length}"),
            new($"Table2: {Table2.Length}"),
            new($"Table3: {Table3.Length}"),
            new($"Table4: {Table4.Length}"),
        ])
    ];
}

#endregion

#region Binary_BodyTable

public class Binary_BodyTable : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_BodyTable(r.ToStream()));

    #region Headers

    public class Record(int oldId, int newId, int newHue) {
        public readonly int OldId = oldId;
        public readonly int NewId = newId;
        public readonly int NewHue = newHue;
    }

    //public static void TranslateBodyAndHue(ref int id, ref int hue)
    //{
    //    if (Records.TryGetValue(id, out var bte))
    //    {
    //        id = bte.NewId;
    //        if (hue == 0) hue = bte.NewHue;
    //    }
    //}

    #endregion

    readonly Dictionary<int, Record> Records = [];

    // file: Body.def
    public Binary_BodyTable(StreamReader r) {
        while (r.ReadLine() is { } line) {
            line = line.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            try {
                var index1 = line.IndexOf("{", StringComparison.Ordinal);
                var index2 = line.IndexOf("}", StringComparison.Ordinal);

                var param1 = line[..index1];
                var param2 = line[(index1 + 1)..index2];
                var param3 = line[(index2 + 1)..];

                var indexOf = param2.IndexOf(',');
                if (indexOf > -1) param2 = param2[..indexOf].Trim();

                var oldId = Convert.ToInt32(param1);
                var newId = Convert.ToInt32(param2);
                var newHue = Convert.ToInt32(param3);
                Records[oldId] = new Record(oldId, newId, newHue);
            }
            catch { }
        }
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("BodyTable", items: [
            new($"Records: {Records.Count}"),
        ])
    ];
}

#endregion

#region Binary_CalibrationInfo

public class Binary_CalibrationInfo : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_CalibrationInfo(r.ToStream()));

    #region Headers

    public class Record(byte[] mask, byte[] vals, byte[] detx, byte[] dety, byte[] detz, byte[] detf) {
        public readonly byte[] Mask = mask;
        public readonly byte[] Vals = vals;
        public readonly byte[] DetX = detx;
        public readonly byte[] DetY = dety;
        public readonly byte[] DetZ = detz;
        public readonly byte[] DetF = detf;
    }

    static readonly Record[] DefaultRecords = [
        new Record(
            // Post 7.0.4.0 (Andreew)
            [
                0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF,
                0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF
            ],
            [
                0xFF, 0xD0, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x11, 0x8B,
                0x82, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xD0, 0x5B, 0x83, 0x00, 0x00, 0x00, 0x00, 0x00, 0xEC
            ],
            [0x22, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x0C], // x
            [0x22, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x08], // y
            [0x22, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x04], // z
            [0x22, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x10]),// f
        new Record(
            // (arul) 6.0.9.x+ : Calibrates both 
            [
                0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF,
                0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF
            ],
            [
                0xFF, 0xD0, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x11, 0x8B,
                0x82, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xD0, 0x5E, 0xE9, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x0D
            ],
            [0x1F, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x0C],
            [0x1F, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x08],
            [0x1F, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x04],
            [0x1F, 0x04, 0xFF, 0xFF, 0xFF, 0x04, 0x10]),
        new Record(
            // Facet
            [
                0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF
            ],
            [
                0xA0, 0x00, 0x00, 0x00, 0x00, 0x84, 0xC0, 0x0F, 0x85, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x0D
            ],
            [],
            [],
            [],
            [0x01, 0x04, 0xFF, 0xFF, 0xFF, 0x01]),
        new Record(
            // Location
            [
                0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0x00, 0x00,
                0x00, 0x00, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0x00
            ],
            [
                0x8B, 0x15, 0x00, 0x00, 0x00, 0x00, 0x83, 0xC4, 0x10, 0x66, 0x89, 0x5A, 0x00, 0xA1, 0x00, 0x00,
                0x00, 0x00, 0x66, 0x89, 0x78, 0x00, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x66, 0x89, 0x71, 0x00
            ],
            [0x02, 0x04, 0x04, 0x0C, 0x01, 0x02],
            [0x0E, 0x04, 0x04, 0x15, 0x01, 0x02],
            [0x18, 0x04, 0x04, 0x1F, 0x01, 0x02],
            []),
        new Record(
            // UO3D Only, calibrates both
            [
                0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0xFF,
                0xFF, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
                0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00
            ],
            [
                0xA1, 0x00, 0x00, 0x00, 0x00, 0x68, 0x40, 0x2E, 0x04, 0x01, 0x0F, 0xBF, 0x50, 0x00, 0x0F, 0xBF,
                0x48, 0x00, 0x52, 0x51, 0x0F, 0xBF, 0x50, 0x00, 0x52, 0x8D, 0x85, 0xE4, 0xFD, 0xFF, 0xFF, 0x68,
                0x00, 0x00, 0x00, 0x00, 0x50, 0xE8, 0x07, 0x44, 0x10, 0x00, 0x8A, 0x0D, 0x00, 0x00, 0x00, 0x00
            ],
            [0x01, 0x04, 0x04, 0x17, 0x01, 0x02],
            [0x01, 0x04, 0x04, 0x11, 0x01, 0x02],
            [0x01, 0x04, 0x04, 0x0D, 0x01, 0x02],
            [0x2C, 0x04, 0xFF, 0xFF, 0xFF, 0x01])
    ];

    #endregion

    readonly List<Record> Records = [];

    // file: calibration.cfg
    public Binary_CalibrationInfo(StreamReader r) {
        while (r.ReadLine() is { } line) {
            line = line.Trim();
            if (!line.Equals("Begin", StringComparison.OrdinalIgnoreCase)) continue;
            byte[] mask, vals, detx, dety, detz, detf;
            if ((mask = ReadBytes(r)) == null) continue;
            if ((vals = ReadBytes(r)) == null) continue;
            if ((detx = ReadBytes(r)) == null) continue;
            if ((dety = ReadBytes(r)) == null) continue;
            if ((detz = ReadBytes(r)) == null) continue;
            if ((detf = ReadBytes(r)) == null) continue;
            Records.Add(new Record(mask, vals, detx, dety, detz, detf));
        }
        Records.AddRange(DefaultRecords);
    }

    static byte[] ReadBytes(TextReader r) {
        var line = r.ReadLine();
        if (line == null) return null;
        var b = new byte[(line.Length + 2) / 3];
        var index = 0;
        for (var i = 0; (i + 1) < line.Length; i += 3) {
            char ch = line[i + 0], cl = line[i + 1];
            // parse ch
            if (ch >= '0' && ch <= '9') ch -= '0';
            else if (ch >= 'a' && ch <= 'f') ch -= (char)('a' - 10);
            else if (ch >= 'A' && ch <= 'F') ch -= (char)('A' - 10);
            else return null;
            // parse cl
            if (cl >= '0' && cl <= '9') cl -= '0';
            else if (cl >= 'a' && cl <= 'f') cl -= (char)('a' - 10);
            else if (cl >= 'A' && cl <= 'F') cl -= (char)('A' - 10);
            else return null;
            // add
            b[index++] = (byte)((ch << 4) | cl);
        }
        return b;
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("CalibrationInfo", items: [
            new($"Records: {Records.Count}"),
        ])
    ];
}

#endregion

#region Binary_Gump

public unsafe class Binary_Gump : IHaveMetaInfo, ITexture {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Gump(r, (int)f.FileSize, f.Compressed));

    #region Headers

    static byte[] _pixels;
    static byte[] _colors;

    byte[] Pixels;

    #endregion

    // file: gumpartLegacyMUL.uop:file00000.tex
    public Binary_Gump(BinaryReader r, int length, int extra) {
        int width = Width = (extra >> 16) & 0xFFFF;
        int height = Height = extra & 0xFFFF;
        if (width <= 0 || height <= 0) return;
        Load(r.ReadBytes(length), width, height);
    }

    void Load(byte[] data, int width, int height) {
        fixed (byte* _ = data) {
            var lookup = (int*)_; var dat = (ushort*)_;
            var bd = Pixels = new byte[width * height << 1];
            fixed (byte* bd_ = bd) {
                var line = (ushort*)bd_;
                for (var y = 0; y < height; ++y, line += width) {
                    var count = *lookup++ << 1;
                    ushort* cur = line, end = line + width;
                    while (cur < end) {
                        var color = dat[count + 0]; var next = cur + dat[count + 1]; count += 2;
                        if (color == 0) cur = next;
                        else {
                            color ^= 0x8000;
                            while (cur < next) *cur++ = color;
                        }
                    }
                }
            }
        }
    }

    void LoadWithHue(byte[] data, Binary_Hues.Record hue, bool onlyHueGrayPixels) {
        int width = Width, height = Height;
        fixed (byte* _ = data) {
            if (width <= 0 || height <= 0) return;

            int bytesPerLine = width << 1, bytesPerStride = (bytesPerLine + 3) & ~3, bytesForImage = height * bytesPerStride;
            int pixelsPerStride = (width + 1) & ~1, pixelsPerStrideDelta = pixelsPerStride - width;

            if (_pixels == null || _pixels.Length < bytesForImage) _pixels = new byte[(bytesForImage + 2047) & ~2047];
            _colors ??= new byte[128];

            fixed (ushort* hueColors_ = hue.Colors)
            fixed (byte* pixels_ = _pixels)
            fixed (byte* colors_ = _colors) {
                var hueColors = hueColors_;
                var hueColorsEnd = hueColors + 32;
                var colors = (ushort*)colors_;
                var colorsOpaque = colors;

                while (hueColors < hueColorsEnd) *colorsOpaque++ = *hueColors++;

                var pixelsStart = (ushort*)pixels_;

                var lookup = (int*)_;
                int* lookupEnd = lookup + height, pixelRleStart = lookup, pixelRle;
                ushort* pixel = pixelsStart, rleEnd, pixelEnd = pixel + width;

                ushort color, count;
                if (onlyHueGrayPixels)
                    while (lookup < lookupEnd) {
                        pixelRle = pixelRleStart + *lookup++;
                        rleEnd = pixel;

                        while (pixel < pixelEnd) {
                            color = *(ushort*)pixelRle;
                            count = *(1 + (ushort*)pixelRle);
                            ++pixelRle;

                            rleEnd += count;

                            if (color != 0 && (color & 0x1F) == ((color >> 5) & 0x1F) && (color & 0x1F) == ((color >> 10) & 0x1F)) color = colors[color >> 10];
                            else if (color != 0) color ^= 0x8000;

                            while (pixel < rleEnd) *pixel++ = color;
                        }

                        pixel += pixelsPerStrideDelta;
                        pixelEnd += pixelsPerStride;
                    }
                else
                    while (lookup < lookupEnd) {
                        pixelRle = pixelRleStart + *lookup++;
                        rleEnd = pixel;

                        while (pixel < pixelEnd) {
                            color = *(ushort*)pixelRle;
                            count = *(1 + (ushort*)pixelRle);
                            ++pixelRle;

                            rleEnd += count;

                            if (color != 0) color = colors[color >> 10];

                            while (pixel < rleEnd) *pixel++ = color;
                        }

                        pixel += pixelsPerStrideDelta;
                        pixelEnd += pixelsPerStride;
                    }
                //Image = new Bitmap(width, height, bytesPerStride, PixelFormat.Format16bppArgb1555, (IntPtr)pixelsStart);
            }
        }
    }

    #region ITexture
    static readonly object Format = (TextureFormat.BGRA1555, TexturePixel.Unknown);
    public int Width { get; private set; }
    public int Height { get; private set; }
    public int Depth { get; } = 0;
    public int MipMaps { get; } = 1;
    public TextureFlags TexFlags { get; } = 0;
    public T Create<T>(string platform, Func<object, T> func) => func(new TextureAsBytes(Pixels, Format, null));
    #endregion

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("Gump", items: [
            new($"Width: {Width}"),
            new($"Height: {Height}"),
        ])
    ];
}

#endregion

#region Binary_GumpDef

public class Binary_GumpDef : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_GumpDef(r.ToStream()));

    // file: gump.def
    public Binary_GumpDef(StreamReader r) {
        string line;
        while ((line = r.ReadLine()) != null) {
            line = line.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            var defs = line.Replace('\t', ' ').Split(' ');
            if (defs.Length != 3) continue;
            var inGump = int.Parse(defs[0]);
            var outGump = int.Parse(defs[1].Replace("{", string.Empty).Replace("}", string.Empty));
            var outHue = int.Parse(defs[2]);
            Records[inGump] = (outGump, outHue);
        }
    }

    readonly Dictionary<int, (int, int)> Records = [];

    public bool ItemHasGumpTranslation(int gumpIndex, out int gumpIndexTranslated, out int defaultHue) {
        if (Records.TryGetValue(gumpIndex, out var z)) { gumpIndexTranslated = z.Item1; defaultHue = z.Item2; return true; }
        gumpIndexTranslated = 0; defaultHue = 0; return false;
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("GumpDef", items: [
            new($"Count: {Records.Count}"),
        ])
    ];
}

#endregion

#region Binary_Hues

public unsafe class Binary_Hues : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Hues(r));

    #region Headers

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct HueRecord {
        public static (string, int) Struct = ("<32h2h20s", 88);
        public fixed ushort Colors[32];
        public ushort TableStart;
        public ushort TableEnd;
        public fixed byte Name[20];
    }

    public class Record {
        public int Id;
        public ushort[] Colors = new ushort[32];
        public ushort TableStart;
        public ushort TableEnd;
        public string Name;

        public Record(int id) { Id = id; Colors = new ushort[32]; Name = "Null"; }
        public Record(int id, ref HueRecord s) {
            Id = id;
            fixed (ushort* colors_ = s.Colors) Colors = UnsafeX.FixedTArray(colors_, 32);
            TableStart = s.TableStart;
            TableEnd = s.TableEnd;
            fixed (byte* name_ = s.Name) Name = UnsafeX.FixedAString(name_, 20);
        }
    }

    #endregion

    readonly Record[] Records = new Record[3000];

    // file: hues.mul
    public Binary_Hues(BinaryReader r) {
        var blockCount = (int)r.BaseStream.Length / 708;
        if (blockCount > 375) blockCount = 375;
        var id = 0;
        for (var i = 0; i < blockCount; ++i) {
            r.Skip(4);
            var records = r.ReadSArray<HueRecord>(8);
            for (var j = 0; j < 8; j++, id++) Records[id] = new Record(id, ref records[j]);
        }
        for (; id < Records.Length; id++) Records[id] = new Record(id);
    }

    /// <summary>32 file colors for hueIndex 0..2999. False when the index is outside that array.</summary>
    public bool TryRamp(int hueIndex, out ushort[] colors) {
        if (hueIndex < 0 || hueIndex >= Records.Length) { colors = null; return false; }
        colors = Records[hueIndex].Colors; return true;
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("Hues", items: [
            new($"Records: {Records.Length}"),
        ])
    ];
}

#endregion

#region Binary_Land

public unsafe class Binary_Land : IHaveMetaInfo, ITexture {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Land(r, (int)f.FileSize));

    byte[] Pixels;

    // file: artLegacyMUL.uop:land/file00000.land
    public Binary_Land(BinaryReader r, int length) {
        fixed (byte* _ = r.ReadBytes(length)) {
            var bdata = (ushort*)_;
            var bd = Pixels = new byte[44 * 44 << 1];
            var width = 44;
            fixed (byte* bd_ = bd) {
                var line = (ushort*)bd_;
                // run
                int xOffset = 21, xRun = 2;
                for (var y = 0; y < 22; ++y, --xOffset, xRun += 2, line += width) {
                    ushort* cur = line + xOffset, end = cur + xRun;
                    while (cur < end) *cur++ = (ushort)(*bdata++ | 0x8000);
                }
                // run
                xOffset = 0; xRun = 44;
                for (var y = 0; y < 22; ++y, ++xOffset, xRun -= 2, line += width) {
                    ushort* cur = line + xOffset, end = cur + xRun;
                    while (cur < end) *cur++ = (ushort)(*bdata++ | 0x8000);
                }
            }
        }
    }

    #region ITexture
    static readonly object Format = (TextureFormat.BGRA1555, TexturePixel.Unknown);
    public int Width { get; } = 44;
    public int Height { get; } = 44;
    public int Depth { get; } = 0;
    public int MipMaps { get; } = 1;
    public TextureFlags TexFlags { get; } = 0;
    public T Create<T>(string platform, Func<object, T> func) => func(new TextureAsBytes(Pixels, Format, null));
    #endregion

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("Land", items: [
            new($"Width: {Width}"),
            new($"Height: {Height}"),
        ])
    ];
}

#endregion

#region Binary_Light

public unsafe class Binary_Light : IHaveMetaInfo, ITexture {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Light(r, (int)f.FileSize, f.Compressed));

    byte[] Pixels;

    // file: lightidx.mul:file00000.light
    public Binary_Light(BinaryReader r, int length, int extra) {
        fixed (byte* _ = r.ReadBytes(length)) {
            var bdata = (sbyte*)_;
            var width = Width = extra & 0xFFFF;
            var height = Height = (extra >> 16) & 0xFFFF;
            if (width <= 0 || height <= 0) return;
            var bd = Pixels = new byte[width * height << 1];
            fixed (byte* bd_ = bd) {
                var line = (ushort*)bd_;
                for (var y = 0; y < height; ++y, line += width) {
                    ushort* cur = line, end = cur + width;
                    while (cur < end) { var v = *bdata++; *cur++ = (ushort)(((0x1f + v) << 10) + ((0x1F + v) << 5) + (0x1F + v)); }
                }
            }
        }
    }

    #region ITexture
    static readonly object Format = (TextureFormat.BGRA1555, TexturePixel.Unknown);
    public int Width { get; }
    public int Height { get; }
    public int Depth { get; } = 0;
    public int MipMaps { get; } = 1;
    public TextureFlags TexFlags { get; } = 0;
    public T Create<T>(string platform, Func<object, T> func) => func(new TextureAsBytes(Pixels, Format, null));
    #endregion

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("Light", items: [
            new($"Width: {Width}"),
            new($"Height: {Height}"),
        ])
    ];
}

#endregion

#region Binary_MobType

public class Binary_MobType : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_MobType(r.ToStream()));

    #region Headers

    public enum MobType {
        Null = -1,
        Monster = 0,
        Animal = 1,
        Humanoid = 2
    }

    struct Record(string type, string flags) {
        public string Flags = flags;
        public MobType AnimationType = type switch {
            "MONSTER" => MobType.Monster,
            "ANIMAL" => MobType.Animal,
            "SEA_MONSTER" => MobType.Monster,
            "HUMAN" => MobType.Humanoid,
            "EQUIPMENT" => MobType.Humanoid,
            _ => MobType.Null,
        };
    }

    #endregion

    readonly Dictionary<int, Record> Records = [];

    public MobType AnimationTypeXXX(int bodyID) => Records[bodyID].AnimationType;

    // file: mobtypes.txt
    public Binary_MobType(StreamReader r) {
        string line;
        while ((line = r.ReadLine()) != null) {
            line = line.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            var data = line.Replace("   ", "\t").Split('\t');
            var bodyID = int.Parse(data[0]);
            Records[bodyID] = new Record(data[1].Trim(), data[2].Trim());
        }
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("MobType", items: [
            new($"Count: {Records.Count}"),
        ])
    ];
}

#endregion

#region Binary_MultiMap

public unsafe class Binary_MultiMap : IHaveMetaInfo, ITexture {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_MultiMap(r, f));

    byte[] Pixels;

    // file: Multimap.rle
    public Binary_MultiMap(BinaryReader r, FileSource f) {
        if (f.Path.StartsWith("facet")) {
            var width = Width = r.ReadInt16();
            var height = Height = r.ReadInt16();
            var bd = Pixels = new byte[width * height << 1];
            fixed (byte* bd_ = bd) {
                var line = (ushort*)bd_;
                for (var y = 0; y < height; y++, line += width) {
                    var colorsCount = r.ReadInt32() / 3;
                    ushort* cur = line, endline = line + width;
                    for (var c = 0; c < colorsCount; c++) {
                        var count = r.ReadByte();
                        var color = r.ReadInt16();
                        var end = cur + count;
                        while (cur < end) {
                            if (cur > endline) break;
                            *cur++ = (ushort)(color ^ 0x8000);
                        }
                    }
                }
            }
        }
        else {
            var width = Width = r.ReadInt32();
            var height = Height = r.ReadInt32();
            var bd = Pixels = new byte[width * height << 1];
            fixed (byte* bd_ = bd) {
                var line = (ushort*)bd_;
                var cur = line;
                var len = (int)(r.BaseStream.Length - r.BaseStream.Position);
                var b = new byte[len];
                r.Read(b, 0, len);
                int j = 0, x = 0;
                while (j != len) {
                    var pixel = b[j++];
                    var count = pixel & 0x7f;
                    // black or white color
                    var color = (pixel & 0x80) != 0 ? (ushort)0x8000 : (ushort)0xffff;
                    for (var i = 0; i < count; ++i) {
                        cur[x++] = color;
                        if (x < width) continue;
                        cur += width;
                        x = 0;
                    }
                }
            }
        }
    }

    #region ITexture
    static readonly object Format = (TextureFormat.BGRA1555, TexturePixel.Unknown);
    public int Width { get; }
    public int Height { get; }
    public int Depth { get; } = 0;
    public int MipMaps { get; } = 1;
    public TextureFlags TexFlags { get; } = 0;
    public T Create<T>(string platform, Func<object, T> func) => func(new TextureAsBytes(Pixels, Format, null));
    #endregion

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("MultiMap", items: [
            new($"Width: {Width}"),
            new($"Height: {Height}"),
        ])
    ];
}

#endregion

#region Binary_MusicDef

public class Binary_MusicDef : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_MusicDef(r.ToStream()));

    static readonly Dictionary<int, (string, bool)> Records = [];

    public static bool TryGetMusicData(int index, out string name, out bool doesLoop) {
        if (Records.ContainsKey(index)) { name = Records[index].Item1; doesLoop = Records[index].Item2; return true; }
        name = null;
        doesLoop = false;
        return false;
    }

    // file: Music/Digital/Config.txt
    public Binary_MusicDef(StreamReader r) {
        string line;
        while ((line = r.ReadLine()) != null) {
            var splits = line.Split([' ', ',', '\t']);
            if (splits.Length < 2 || splits.Length > 3) continue;
            var index = int.Parse(splits[0]);
            var name = splits[1].Trim();
            var doesLoop = splits.Length == 3 && splits[2] == "loop";
            Records.Add(index, (name, doesLoop));
        }
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("MusicDef", items: [
            new($"Count: {Records.Count}"),
        ])
    ];
}

#endregion

#region Binary_Multi

public unsafe class Binary_Multi : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Multi(r, (int)f.FileSize, Art_IsUOAHS));

    #region Headers

    public class Record {
        public ushort ItemId;
        public short OffsetX;
        public short OffsetY;
        public short OffsetZ;
        public int Flags;
        public int Unknown;

        public Record(ref MultiRecordV1 record) {
            ItemId = Art_ClampItemId(record.ItemId);
            OffsetX = record.OffsetX;
            OffsetY = record.OffsetY;
            OffsetZ = record.OffsetZ;
            Flags = record.Flags;
        }
        public Record(ref MultiRecordV2 record) {
            ItemId = Art_ClampItemId(record.ItemId);
            OffsetX = record.OffsetX;
            OffsetY = record.OffsetY;
            OffsetZ = record.OffsetZ;
            Flags = record.Flags;
            Unknown = record.Unknown;
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct MultiRecordV1 {
        public static (string, int) Struct = ("<?", sizeof(MultiRecordV1));
        public ushort ItemId;
        public short OffsetX;
        public short OffsetY;
        public short OffsetZ;
        public int Flags;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct MultiRecordV2 {
        public static (string, int) Struct = ("<?", sizeof(MultiRecordV2));
        public ushort ItemId;
        public short OffsetX;
        public short OffsetY;
        public short OffsetZ;
        public int Flags;
        public int Unknown;
    }

    public Point Min;
    public Point Max;
    public Point Center;
    public int Width;
    public int Height;
    public int MaxHeight;
    public Record[] SortedTiles;
    public MTile[][][] Tiles;
    public int Surfaces;

    #endregion

    public class MTileList : List<MTile> {
    }

    public class MTile {
        public int Solver { get; internal set; }
    }

    // file: multi.idx:file00000.multi
    public Binary_Multi(BinaryReader r, int length, bool newFormat) {
        length &= 0x7FFFFFFF;
        SortedTiles = [.. newFormat
            ? r.ReadSArray<MultiRecordV1>(length / 16).Select(x => new Record(ref x))
            : r.ReadSArray<MultiRecordV2>(length / 12).Select(x => new Record(ref x))];
        foreach (var e in SortedTiles) {
            if (e.OffsetX < Min.X) Min.X = e.OffsetX;
            if (e.OffsetY < Min.Y) Min.Y = e.OffsetY;
            if (e.OffsetX > Max.X) Max.X = e.OffsetX;
            if (e.OffsetY > Max.Y) Max.Y = e.OffsetY;
            if (e.OffsetZ > MaxHeight) MaxHeight = e.OffsetZ;
        }
        ConvertList();
    }

    void ConvertList() {
        Center = new Point(-Min.X, -Min.Y);
        Width = (Max.X - Min.X) + 1;
        Height = (Max.Y - Min.Y) + 1;

        // build tiles
        var tiles = new MTileList[Width][];
        Tiles = new MTile[Width][][];
        for (var x = 0; x < Width; ++x) {
            tiles[x] = new MTileList[Height];
            Tiles[x] = new MTile[Height][];
            for (var y = 0; y < Height; ++y) tiles[x][y] = [];
        }
        for (var i = 0; i < SortedTiles.Length; ++i) {
            var xOffset = SortedTiles[i].OffsetX + Center.X;
            var yOffset = SortedTiles[i].OffsetY + Center.Y;
            //tiles[xOffset][yOffset].Add(SortedTiles[i].ItemId, (sbyte)SortedTiles[i].OffsetZ,
            //    (sbyte)SortedTiles[i].Flags, SortedTiles[i].Unknown);
        }

        // count surfaces
        Surfaces = 0;
        for (var x = 0; x < Width; ++x)
            for (var y = 0; y < Height; ++y) {
                Tiles[x][y] = tiles[x][y].ToArray();
                for (var i = 0; i < Tiles[x][y].Length; ++i) Tiles[x][y][i].Solver = i;
                if (Tiles[x][y].Length > 1) Array.Sort(Tiles[x][y]);
                if (Tiles[x][y].Length > 0) Surfaces++;
            }
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("Multi", items: [
            new($"Min: {Min}"),
            new($"Max: {Max}"),
            new($"Center: {Center}"),
            new($"Width: {Width}"),
            new($"Height: {Height}"),
            new($"MaxHeight: {MaxHeight}"),
            new($"SortedTiles: {SortedTiles.Length}"),
        ])
    ];
}

#endregion

#region Binary_RadarColor

public class Binary_RadarColor : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_RadarColor(r));

    public uint[] Colors = new uint[0x20000];

    // file: radarcol.mul
    public Binary_RadarColor(BinaryReader r) {
        const int multiplier = 0xFF / 0x1F;
        // Prior to 7.0.7.1, all clients have 0x10000 colors. Newer clients have fewer colors.
        var colorCount = (int)r.BaseStream.Length >> 1;
        for (var i = 0; i < colorCount; i++) {
            var c = (uint)r.ReadUInt16();
            Colors[i] = 0xFF000000 |
                    ((((c >> 10) & 0x1F) * multiplier)) |
                    ((((c >> 5) & 0x1F) * multiplier) << 8) |
                    (((c & 0x1F) * multiplier) << 16);
        }
        // fill the remainder of the color table with non-transparent magenta.
        for (var i = colorCount; i < Colors.Length; i++) Colors[i] = 0xFFFF00FF;
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("RadarColor", items: [
            new($"Colors: {Colors.Length}"),
        ])
    ];
}

#endregion

#region Binary_SkillGroups

public class Binary_SkillGroups : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_SkillGroups(r));

    #region Headers


    #endregion

    // file: skillgrp.mul
    public Binary_SkillGroups(BinaryReader r) {
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = "SkillGroups File" }),
        new("SkillGroups", items: [
            //new($"Colors: {Colors.Length}"),
        ])
    ];
}

#endregion

#region Binary_Skills

#endregion

#region Binary_Sound

#endregion

#region Binary_SpeechList

public class Binary_SpeechList : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_SpeechList(r));

    #region Headers

    public class Record {
        public int Index;
        public List<string> Strings = new List<string>();
        //public List<Regex> Regex = new List<Regex>();
        public Record(int index) => Index = index;
    }

    //public void GetSpeechTriggers(string text, string lang, out int count, out int[] triggers)
    //{
    //    var t = new List<int>();
    //    var speechTable = 0;
    //    foreach (var e in Records[speechTable])
    //        for (var i = 0; i < e.Value.Regex.Count; i++)
    //            if (e.Value.Regex[i].IsMatch(text) && !t.Contains(e.Key))
    //                t.Add(e.Key);
    //    count = t.Count;
    //    triggers = t.ToArray();
    //}

    readonly List<Dictionary<int, Record>> Records = new List<Dictionary<int, Record>>();

    #endregion

    // file: speech.mul
    public Binary_SpeechList(BinaryReader r) {
        var lastId = -1;
        Dictionary<int, Record> records = null;
        //while (r.PeekChar() >= 0)
        while (r.BaseStream.Length != r.BaseStream.Position) {
            var id = r.ReadInt16E(); // (r.ReadByte() << 8) | r.ReadByte();
            var length = r.ReadInt16E(); //(r.ReadByte() << 8) | r.ReadByte();
            if (length > 128) length = 128;

            var text = Encoding.UTF8.GetString(r.ReadBytes(length)).Trim();
            if (text.Length == 0) continue;

            if (records == null || lastId > id) {
                if (id == 0 && text == "*withdraw*") Records.Insert(0, records = new Dictionary<int, Record>());
                else Records.Add(records = new Dictionary<int, Record>());
            }
            lastId = id;
            records.TryGetValue(id, out var record);
            if (record == null) records[id] = record = new Record(id);
            record.Strings.Add(text);
            //record.Regex.Add(new Regex(text.Replace("*", @".*"), RegexOptions.IgnoreCase));
        }
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = "SpeechList File" }),
        new("SpeechList", items: [
            new($"Count: {Records.Count}"),
        ])
    ];
}

#endregion

#region Binary_Art

public unsafe class Binary_Art : IHaveMetaInfo, ITexture {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Art(r, (int)f.FileSize));

    byte[] Pixels;

    // file: artLegacyMUL.mul:static/file04000.art
    public Binary_Art(BinaryReader r, int length) {
        fixed (byte* _ = r.ReadBytes(length)) {
            var bdata = (ushort*)_;
            var count = 2;
            var width = Width = bdata[count++];
            var height = Height = bdata[count++];
            if (width <= 0 || height <= 0) return;
            var start = height + 4;
            var lookups = new int[height]; for (var i = 0; i < height; ++i) lookups[i] = start + bdata[count++];
            var bd = Pixels = new byte[width * height << 1];
            fixed (byte* bd_ = bd) {
                var line = (ushort*)bd_;
                for (var y = 0; y < height; ++y, line += width) {
                    count = lookups[y];
                    var cur = line;
                    int xOffset, xRun;
                    while ((xOffset = bdata[count++]) + (xRun = bdata[count++]) != 0) {
                        if (xOffset > width) break;
                        cur += xOffset;
                        if (xOffset + xRun > width) break;
                        // run
                        var end = cur + xRun;
                        while (cur < end) *cur++ = (ushort)(bdata[count++] ^ 0x8000);
                    }
                }
            }
        }
    }

    #region ITexture
    static readonly object Format = (TextureFormat.BGRA1555, TexturePixel.Unknown);
    public int Width { get; }
    public int Height { get; }
    public int Depth { get; } = 0;
    public int MipMaps { get; } = 1;
    public TextureFlags TexFlags { get; } = 0;
    public T Create<T>(string platform, Func<object, T> func) => func(new TextureAsBytes(Pixels, Format, null));
    #endregion

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Texture", Name = Path.GetFileName(file.Path), Value = this }),
        new("Art", items: [
            new($"Width: {Width}"),
            new($"Height: {Height}"),
        ])
    ];
}

#endregion

#region Binary_StringTable

public class Binary_StringTable : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_StringTable(r, f));
    public static Dictionary<string, Binary_StringTable> Current = [];

    #region Headers

    [Flags]
    public enum RecordFlag : byte {
        Original = 0x0,
        Custom = 0x1,
        Modified = 0x2
    }

    public class Record(string text, RecordFlag flag) {
        public string Text = text;
        public RecordFlag Flag = flag;
    }

    #endregion

    public Dictionary<int, string> Strings = [];
    public Dictionary<int, Record> Records = [];

    // file: Cliloc.enu. Client 7+ is BWT (byte 3 is 0x8E), then int32 + int16 and UTF-8 records. ClassicUO ClilocLoader.ReadCliloc.
    public Binary_StringTable(BinaryReader r, FileSource f) {
        var left = (int)(r.BaseStream.Length - r.BaseStream.Position);
        var raw = left > 0 ? r.ReadBytes(left) : [];
        if (raw.Length >= 4 && raw[3] == 0x8E) {
            raw = ZlibBwtDecode(raw);
            if (raw == null) raw = [];
        }
        using var ms = new MemoryStream(raw);
        using var br = new BinaryReader(ms);
        if (ms.Length >= 6) { br.ReadInt32(); br.ReadInt16(); }
        while (ms.Position + 7 <= ms.Length) {
            var id = br.ReadInt32();
            var flag = (RecordFlag)br.ReadByte();
            var length = br.ReadUInt16();
            if (ms.Position + length > ms.Length) break;
            var text = length > 0 ? Encoding.UTF8.GetString(br.ReadBytes(length)).TrimEnd('\0') : "";
            Records[id] = new Record(text, flag);
            Strings[id] = text;
        }
        Current[Path.GetExtension(f.Path[1..])] = this;
    }

    public static string GetString(int id) => Current.TryGetValue("enu", out var y) && y.Strings.TryGetValue(id, out var z) ? z : string.Empty;

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("StringTable", items: [
            new($"Count: {Records.Count}"),
        ])
    ];
}

#endregion

#region Binary_TileData - VERIFY

public unsafe class Binary_TileData : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_TileData(r));

    #region Headers

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public unsafe struct LandV1 {
        public readonly uint flags;
        public readonly ushort texID;
        public fixed byte name[20];
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public unsafe struct LandV2 {
        public readonly ulong flags;
        public readonly ushort texID;
        public fixed byte name[20];
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public unsafe struct ItemV1 {
        public readonly uint flags;
        public readonly byte weight;
        public readonly byte quality;
        public readonly short miscData;
        public readonly byte unk2;
        public readonly byte quantity;
        public readonly short anim;
        public readonly byte unk3;
        public readonly byte hue;
        public readonly byte stackingOffset;
        public readonly byte value;
        public readonly byte height;
        public fixed byte name[20];
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public unsafe struct ItemV2 {
        public readonly ulong flags;
        public readonly byte weight;
        public readonly byte quality;
        public readonly short miscData;
        public readonly byte unk2;
        public readonly byte quantity;
        public readonly short anim;
        public readonly byte unk3;
        public readonly byte hue;
        public readonly byte stackingOffset;
        public readonly byte value;
        public readonly byte height;
        public fixed byte name[20];
    }

    public struct ItemData {
        public int ItemId;
        public int Weight;
        public TileFlag Flags;
        public int Height;
        public int Quality;
        public int Quantity;
        public int AnimID;
        public int Value;
        public string Name;
        public bool IsStairs;
        public byte Unknown1, Unknown2, Unknown3, Unknown4;
        public readonly bool Ignored => ItemId >= 0x0C45 && ItemId <= 0x0DAF;
        public readonly bool IsBackground => (Flags & TileFlag.Background) != 0;
        public readonly bool IsBridge => (Flags & TileFlag.Bridge) != 0;
        public readonly int CalcHeight => Height;
        //public readonly int CalcHeight => ((Flags & TileFlag.Bridge) != 0 ? Height / 2 : Height;
        public readonly bool IsAnimation => (Flags & TileFlag.Animation) != 0;
        public readonly bool IsContainer => (Flags & TileFlag.Container) != 0;
        public readonly bool IsFoliage => (Flags & TileFlag.Foliage) != 0;
        public readonly bool IsGeneric => (Flags & TileFlag.Generic) != 0;
        public readonly bool IsImpassable => (Flags & TileFlag.Impassable) != 0;
        public readonly bool IsLightSource => (Flags & TileFlag.LightSource) != 0;
        public readonly bool IsPartialHue => (Flags & TileFlag.PartialHue) != 0;
        public readonly bool IsRoof => (Flags & TileFlag.Roof) != 0;
        public readonly bool IsDoor => (Flags & TileFlag.Door) != 0;
        public readonly bool IsSurface => (Flags & TileFlag.Surface) != 0;
        public readonly bool IsWall => (Flags & TileFlag.Wall) != 0;
        public readonly bool IsWearable => (Flags & TileFlag.Wearable) != 0;
        public readonly bool IsWet => (Flags & TileFlag.Wet) != 0;
    }

    public struct LandData {
        public TileFlag Flags;
        public short TextureID;
        public string Name;
        public readonly bool IsWet => (Flags & TileFlag.Wet) != 0;
        public readonly bool IsImpassible => (Flags & TileFlag.Impassable) != 0;
    }

    // Stairs IDs, taken from RunUO Data folder (stairs.txt)
    static readonly int[] StairsID = {
        1006, 1007, 1008, 1009, 1010, 1012, 1014, 1016, 1017,
        1801, 1802, 1803, 1804, 1805, 1807, 1809, 1811, 1812,
        1822, 1823, 1825, 1826, 1827, 1828, 1829, 1831, 1833,
        1835, 1836, 1846, 1847, 1848, 1849, 1850, 1851, 1852,
        1854, 1856, 1861, 1862, 1865, 1867, 1869, 1872, 1873,
        1874, 1875, 1876, 1878, 1880, 1882, 1883, 1900, 1901,
        1902, 1903, 1904, 1906, 1908, 1910, 1911, 1928, 1929,
        1930, 1931, 1932, 1934, 1936, 1938, 1939, 1955, 1956,
        1957, 1958, 1959, 1961, 1963, 1978, 1979, 1980, 1991,
        7600, 7601, 7602, 7603, 7604, 7605, 7606, 7607, 7608,
        7609, 7610, 7611, 7612, 7613, 7614, 7615, 7616, 7617,
        7618, 7619, 7620, 7621, 7622, 7623, 7624, 7625, 7626,
        7627, 7628, 7629, 7630, 7631, 7632, 7633, 7634, 7635,
        7636, 7639
    };

    public ItemData ItemDataByAnimID(int animID) {
        for (var i = 0; i < ItemDatas.Length; i++)
            if (ItemDatas[i].AnimID == animID)
                return ItemDatas[i];
        return new ItemData();
    }

    public LandData[] LandDatas;
    public ItemData[] ItemDatas;

    #endregion

    // file: tiledata.mul
    public Binary_TileData(BinaryReader r) {
        //var useNeW = r.BaseStream.Length == 0x30A800;
        LandData landData;
        ItemData itemData;
        var length = r.BaseStream.Length;
        if (length == 0x30A800) // 7.0.9.0
        {
            LandDatas = new LandData[0x4000];
            for (var i = 0; i < 0x4000; ++i) {
                landData = new LandData();
                if (i == 1 || (i > 0 && (i & 0x1F) == 0)) r.ReadInt32();
                var flags = (TileFlag)r.ReadInt64();
                var textureID = r.ReadInt16();
                landData.Name = Encoding.ASCII.GetString(r.ReadBytes(20)).Trim('\0');
                landData.Flags = flags;
                landData.TextureID = textureID;
                LandDatas[i] = landData;
            }
            ItemDatas = new ItemData[0x10000];
            for (var i = 0; i < 0x10000; ++i) {
                itemData = new ItemData();
                itemData.ItemId = i;
                if ((i & 0x1F) == 0) r.ReadInt32();
                itemData.Flags = (TileFlag)r.ReadInt64();
                itemData.Weight = r.ReadByte();
                itemData.Quality = r.ReadByte();
                itemData.Unknown1 = r.ReadByte();
                itemData.Unknown2 = r.ReadByte();
                itemData.Unknown3 = r.ReadByte();
                itemData.Quantity = r.ReadByte();
                itemData.AnimID = r.ReadInt16();
                r.Skip(2); // hue?
                itemData.Unknown4 = r.ReadByte();
                itemData.Value = r.ReadByte();
                itemData.Height = r.ReadByte();
                itemData.Name = Encoding.ASCII.GetString(r.ReadBytes(20));
                itemData.Name = itemData.Name.Trim('\0');
                if (i > 1005 && i < 7640) itemData.IsStairs = !(Array.BinarySearch(StairsID, i) < 0);
                ItemDatas[i] = itemData;
            }
        }
        else {
            LandDatas = new LandData[0x4000];
            for (var i = 0; i < 0x4000; ++i) {
                landData = new LandData();
                if ((i & 0x1F) == 0) r.ReadInt32();
                var flags = (TileFlag)r.ReadInt32();
                var textureID = r.ReadInt16();
                landData.Name = Encoding.ASCII.GetString(r.ReadBytes(20)).Trim('\0');
                //r.BaseStream.Seek(20, SeekOrigin.Current);
                landData.Flags = flags;
                landData.TextureID = textureID;
                LandDatas[i] = landData;
            }
            if (length == 0x191800) // 7.0.0.0
            {
                ItemDatas = new ItemData[0x8000];
                for (var i = 0; i < 0x8000; ++i) {
                    itemData = new ItemData();
                    itemData.ItemId = i;
                    if ((i & 0x1F) == 0) r.ReadInt32();
                    itemData.Flags = (TileFlag)r.ReadInt32();
                    itemData.Weight = r.ReadByte();
                    itemData.Quality = r.ReadByte();
                    itemData.Unknown1 = r.ReadByte();
                    itemData.Unknown2 = r.ReadByte();
                    itemData.Unknown3 = r.ReadByte();
                    itemData.Quantity = r.ReadByte();
                    itemData.AnimID = r.ReadInt16();
                    r.Skip(2); // hue?
                    itemData.Unknown4 = r.ReadByte();
                    itemData.Value = r.ReadByte();
                    itemData.Height = r.ReadByte();
                    itemData.Name = Encoding.ASCII.GetString(r.ReadBytes(20)).Trim('\0');
                    if (i > 1005 && i < 7640) itemData.IsStairs = !(Array.BinarySearch(StairsID, i) < 0);
                    ItemDatas[i] = itemData;
                }
            }
            else {
                ItemDatas = new ItemData[0x4000];
                for (var i = 0; i < 0x4000; ++i) {
                    itemData = new ItemData();
                    itemData.ItemId = i;
                    if ((i & 0x1F) == 0)
                        r.ReadInt32();
                    itemData.Flags = (TileFlag)r.ReadInt32();
                    itemData.Weight = r.ReadByte();
                    itemData.Quality = r.ReadByte();
                    itemData.Unknown1 = r.ReadByte();
                    itemData.Unknown2 = r.ReadByte();
                    itemData.Unknown3 = r.ReadByte();
                    itemData.Quantity = r.ReadByte();
                    itemData.AnimID = r.ReadInt16();
                    r.Skip(2); // hue?
                    itemData.Unknown4 = r.ReadByte();
                    itemData.Value = r.ReadByte();
                    itemData.Height = r.ReadByte();
                    itemData.Name = Encoding.ASCII.GetString(r.ReadBytes(20)).Trim('\0');
                    if (i > 1005 && i < 7640) itemData.IsStairs = !(Array.BinarySearch(StairsID, i) < 0);
                    ItemDatas[i] = itemData;
                }
            }
        }
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("TileData", items: [
            new($"LandDatas: {LandDatas.Length}"),
            new($"ItemDatas: {ItemDatas.Length}"),
        ])
    ];
}

#endregion

#region Binary_UnicodeFont - TODO

public unsafe class Binary_UnicodeFont : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_UnicodeFont(r));

    #region Headers

    public class UnicodeFont {
        public byte[][] Characters = new byte[224][];
        public int Height;

        public UnicodeFont(BinaryReader r) {
            r.ReadByte();
            for (var i = 0; i < 224; ++i) {
                var width = r.ReadByte();
                var height = r.ReadByte();
                r.ReadByte();
                if (width <= 0 || height <= 0) continue;

                if (height > Height && i < 96) Height = height;

                var bd = new byte[width * height << 1];
                var bd_Stride = width << 1;
                fixed (byte* bd_ = bd) {
                    var line = (ushort*)bd_;
                    var delta = bd_Stride >> 1;

                    for (var y = 0; y < height; ++y, line += delta) {
                        ushort* cur = line;
                        for (var x = 0; x < width; ++x) {
                            var pixel = (ushort)(r.ReadByte() | (r.ReadByte() << 8));
                            cur[x] = pixel == 0 ? pixel : (ushort)(pixel ^ 0x8000);
                        }
                    }
                }
                Characters[i] = bd;
            }
        }
    }

    readonly UnicodeFont Font;

    #endregion

    // file: unifont.mul - unifont12.mul
    public Binary_UnicodeFont(BinaryReader r) {
        Font = new UnicodeFont(r);
    }

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("UnicodeFont", items: [
            //new($"Fonts: {Fonts.Length}"),
        ])
    ];
}

#endregion

#region Binary_Verdata

public class Binary_Verdata : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s) => Task.FromResult((object)new Binary_Verdata(r, (BinaryArchive)s));
    public static Binary_Verdata Current;

    #region Headers

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Patch {
        public static (string, int) Struct = ("<5i", 20);
        public int File; //FileID
        public int Index; //BlockID
        public int Offset; //Position
        public int Length; //Length
        public int Extra; //GumpData
    }

    #endregion

    public BinaryArchive Archive;
    public IDictionary<int, Patch[]> Patches = new Dictionary<int, Patch[]>();

    // file: verdata.mul
    public Binary_Verdata(BinaryReader r, BinaryArchive s) {
        Archive = s;
        Patches = r.ReadL32SArray<Patch>().GroupBy(x => x.File).ToDictionary(x => x.Key, x => x.ToArray());
        Current = this;
    }

    public Stream ReadData(long offset, int fileSize) => Archive.ReaderT(r => new MemoryStream(r.Seek(offset).ReadBytes(fileSize)));

    public override string ToString() => this.Serialize();

    // IHaveMetaInfo
    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = this }),
        new("Verdata", items: [
            new($"Patches: {Patches.Count}"),
        ])
    ];
}

#endregion

#region Binary_UO

public unsafe class Binary_UO : ArcBinary<Binary_UO> {
    public static Archive Art_Instance = Clients.UO.Database.Archive?.GetSource("artLegacyMUL.uop").Item2.Arc;

    #region Factories

    public static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game)
        => source.Path.ToLowerInvariant() switch {
            "animdata.mul" => (0, Binary_Animdata.Factory),
            "fonts.mul" => (0, Binary_AsciiFont.Factory),
            "anim1.def" => (0, Binary_Animdef.Factory),
            "anim2.def" => (0, Binary_Animdef.Factory),
            "bodyconv.def" => (0, Binary_BodyConverter.Factory),
            "body.def" => (0, Binary_BodyTable.Factory),
            "calibration.cfg" => (0, Binary_CalibrationInfo.Factory),
            "gump.def" => (0, Binary_GumpDef.Factory),
            "hues.mul" => (0, Binary_Hues.Factory),
            "mobtypes.txt" => (0, Binary_MobType.Factory),
            var x when x == "multimap.rle" || x.StartsWith("facet") => (0, Binary_MultiMap.Factory),
            "music/digital/config.txt" => (0, Binary_MusicDef.Factory),
            "radarcol.mul" => (0, Binary_RadarColor.Factory),
            "skillgrp.mul" => (0, Binary_SkillGroups.Factory),
            "speech.mul" => (0, Binary_SpeechList.Factory),
            "tiledata.mul" => (0, Binary_TileData.Factory),
            var x when x.StartsWith("cliloc") => (0, Binary_StringTable.Factory),
            "verdata.mul" => (0, Binary_Verdata.Factory),
            // server
            "data/containers.cfg" => (0, ServerBinary_Container.Factory),
            "data/bodytable.cfg" => (0, ServerBinary_BodyTable.Factory),
            _ => Path.GetExtension(source.Path).ToLowerInvariant() switch {
                ".xnb" => (0, Binary_Xnb.Factory),
                ".anim" => (0, Binary_Anim.Factory),
                ".tex" => (0, Binary_Gump.Factory),
                ".land" => (0, Binary_Land.Factory),
                ".light" => (0, Binary_Light.Factory),
                ".art" => (0, Binary_Art.Factory),
                ".multi" => (0, Binary_Multi.Factory),
                //".mul" => (0, Binary_Ignore.Factory($"refer to {source.Path[..^4]}.idx")),
                _ => (0, null),
            }
        };

    #endregion

    #region Headers

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct IdxFile {
        public static (string, int) Struct = ("<3i", 12);
        public int Offset;
        public int FileSize;
        public int Extra;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct UopHeader {
        public static (string, int) Struct = ("<3IqIi", 28);
        public uint Magic;
        public uint Version;
        public uint Timestamp;
        public long NextBlock;
        public uint BlockSize;
        public int Count;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct UopRecord {
        public static (string, int) Struct = ("<q3iQIh", sizeof(UopRecord));
        public long Offset;
        public int HeaderLength;
        public int CompressedLength;
        public int DecompressedLength;
        public ulong Hash;
        public uint Adler32;
        public short Flag;
        public readonly int FileSize => Flag == 1 ? CompressedLength : DecompressedLength;
    }

    #endregion

    int Count;

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        if (source.BinPath.EndsWith(".uop")) ReadUop(source, r);
        else ReadIdx(source, r);
        return Task.CompletedTask;
    }

    #region UOP

    const int UOP_MAGIC = 0x50594D;

    Task ReadUop(BinaryArchive source, BinaryReader r) {
        (Func<string, int, string> uopFunc, int length, int idxLength, bool extra, Func<int, string> pathFunc) parse = Path.GetFileName(source.BinPath) switch {
            "artLegacyMUL.uop" => ((s, i) => $"build/artlegacymul/{i:D8}.tga", 0x14000, 0x13FDC, false, i => i < 0x4000 ? $"land/file{i:x5}.land" : $"art/file{i:x5}.art"),
            "gumpartLegacyMUL.uop" => ((s, i) => $"build/gumpartlegacymul/{i:D8}.tga", 0xFFFF, 0, true, i => $"file{i:x5}.tex"),
            "soundLegacyMUL.uop" => ((s, i) => $"build/soundlegacymul/{i:D8}.dat", 0xFFF, 0, false, i => $"file{i:x5}.wav"),
            // new
            "AnimationSequence.uop" => ((s, i) => $"build/animationsequence/{i:D8}.bin", 0, 0, false, i => $"file{i:x5}.seq"),
            "MultiCollection.uop" => ((s, i) => $"build/multicollection/{i:D8}.bin", 0, 0, false, i => $"file{i:x5}.mcol"),
            "string_dictionary.uop" => ((s, i) => $"build/stringdictionary/string_dictionary.bin", 0, 0, false, i => $"file{i:x5}.sdict"),
            "tileart.uop" => ((s, i) => $"build/tileart/{i:D8}.bin", 0, 0, false, i => $"file{i:x5}.tart"),
            // length < 0: count comes from the header. Hash is build/{stem}/{index:D8}.dat.
            var x when x.StartsWith("map") => ((s, i) => $"build/{s}/{i:D8}.dat", -1, 0, false, i => $"file{i:x5}.dat"),
            var x when x.StartsWith("AnimationFrame") => ((s, i) => $"build/animationlegacyframe/{i:D6}/{i:D2}.bin", 0x0, 0, false, i => $"file{i:x5}.anim"),
            _ => ((s, i) => "", 0, 0, false, i => $"file{i:x5}.dat"),
        };
        var (uopFunc, length, idxLength, extra, pathFunc) = parse;
        var uopFile = Path.GetFileNameWithoutExtension(source.BinPath).ToLowerInvariant();

        // read header
        var header = r.ReadS<UopHeader>();
        if (header.Magic != UOP_MAGIC) throw new FormatException("BAD MAGIC");
        var map = length < 0;
        if (map) length = header.Count < 0 ? 0 : header.Count;

        // record count
        Count = idxLength > 0 ? idxLength : 0;

        // find hashes
        var hashes = new Dictionary<ulong, int>();
        for (var i = 0; i < length; i++) hashes.TryAdd(CreateUopHash(uopFunc(uopFile, i)), i);

        // load files
        var files = new FileSource[length];
        var nextBlock = header.NextBlock;
        r.Seek(nextBlock);
        do {
            var filesCount = r.ReadInt32();
            nextBlock = r.ReadInt64();
            for (var i = 0; i < filesCount; i++) {
                var record = r.ReadS<UopRecord>();
                if (record.Offset == 0 || !hashes.TryGetValue(record.Hash, out var idx)) continue;
                if (idx < 0 || idx > files.Length) throw new IndexOutOfRangeException("hashes dictionary and files collection have different count of entries!");
                var file = files[idx] = new FileSource {
                    Id = idx,
                    Path = pathFunc(idx),
                    Offset = (int)(record.Offset + record.HeaderLength),
                    FileSize = record.Flag == 3 ? record.CompressedLength : record.FileSize
                };
                // Flag 3 is zlib then BWT (client 7.0.104+). Width and height sit in that payload, not in front of it.
                if (record.Flag == 3) {
                    file.Flags = 3;
                    file.PackedSize = record.CompressedLength;
                    file.Tag = record.DecompressedLength;
                }
                if (map) { file.Flags = record.Flag; file.Tag = record.DecompressedLength; }
                // load extra
                if (!extra || record.Flag == 3) continue;
                r.Peek(z => {
                    r.Seek(file.Offset);
                    var extra = r.ReadBytes(8);
                    var extra1 = (ushort)((extra[3] << 24) | (extra[2] << 16) | (extra[1] << 8) | extra[0]);
                    var extra2 = (ushort)((extra[7] << 24) | (extra[6] << 16) | (extra[5] << 8) | extra[4]);
                    file.Offset += 8;
                    file.Compressed = extra1 << 16 | extra2;
                });
            }
        } while (r.BaseStream.Seek(nextBlock, SeekOrigin.Begin) != 0);
        source.Files = [.. files.Where(x => x != null)];
        return Task.CompletedTask;
    }

    static ulong CreateUopHash(string s) {
        uint eax, ebx, ecx, edx, esi, edi;
        //eax = ebx = ecx = edx = esi = edi = 0;
        eax = 0; ebx = edi = esi = (uint)s.Length + 0xDEADBEEF;
        int i;
        for (i = 0; i + 12 < s.Length; i += 12) {
            edi = (uint)((s[i + 7] << 24) | (s[i + 6] << 16) | (s[i + 5] << 8) | s[i + 4]) + edi;
            esi = (uint)((s[i + 11] << 24) | (s[i + 10] << 16) | (s[i + 9] << 8) | s[i + 8]) + esi;
            edx = (uint)((s[i + 3] << 24) | (s[i + 2] << 16) | (s[i + 1] << 8) | s[i]) - esi;
            edx = (edx + ebx) ^ (esi >> 28) ^ (esi << 4); esi += edi;
            edi = (edi - edx) ^ (edx >> 26) ^ (edx << 6); edx += esi;
            esi = (esi - edi) ^ (edi >> 24) ^ (edi << 8); edi += edx;
            ebx = (edx - esi) ^ (esi >> 16) ^ (esi << 16); esi += edi;
            edi = (edi - ebx) ^ (ebx >> 13) ^ (ebx << 19); ebx += esi;
            esi = (esi - edi) ^ (edi >> 28) ^ (edi << 4); edi += ebx;
        }
        var length2 = s.Length - i;
        if (length2 > 0) {
            switch (length2) {
                case 12: esi += (uint)s[i + 11] << 24; goto case 11;
                case 11: esi += (uint)s[i + 10] << 16; goto case 10;
                case 10: esi += (uint)s[i + 9] << 8; goto case 9;
                case 9: esi += s[i + 8]; goto case 8;
                case 8: edi += (uint)s[i + 7] << 24; goto case 7;
                case 7: edi += (uint)s[i + 6] << 16; goto case 6;
                case 6: edi += (uint)s[i + 5] << 8; goto case 5;
                case 5: edi += s[i + 4]; goto case 4;
                case 4: ebx += (uint)s[i + 3] << 24; goto case 3;
                case 3: ebx += (uint)s[i + 2] << 16; goto case 2;
                case 2: ebx += (uint)s[i + 1] << 8; goto case 1;
                case 1: ebx += s[i]; break;
            }
            esi = (esi ^ edi) - ((edi >> 18) ^ (edi << 14));
            ecx = (esi ^ ebx) - ((esi >> 21) ^ (esi << 11));
            edi = (edi ^ ecx) - ((ecx >> 7) ^ (ecx << 25));
            esi = (esi ^ edi) - ((edi >> 16) ^ (edi << 16));
            edx = (esi ^ ecx) - ((esi >> 28) ^ (esi << 4));
            edi = (edi ^ edx) - ((edx >> 18) ^ (edx << 14));
            eax = (esi ^ edi) - ((edi >> 8) ^ (edi << 24));
            return ((ulong)edi << 32) | eax;
        }
        return ((ulong)esi << 32) | eax;
    }

    /// <summary>Map UOP slices as one flat mul. <see cref="FileSource.Tag"/> (int) is the logical span; <see cref="FileSource.Flags"/> == 1 is zlib.</summary>
    public static Stream OpenMap(BinaryArchive source) {
        var parts = source.Files.OrderBy(x => x.Id).ToArray();
        return new MapMulStream(source, parts);
    }

    sealed class MapMulStream : Stream {
        readonly BinaryArchive source;
        readonly FileSource[] parts;
        readonly int[] spans;
        readonly long[] starts;
        readonly byte[][] cache;
        readonly long length;
        long position;

        public MapMulStream(BinaryArchive source, FileSource[] parts) {
            this.source = source;
            this.parts = parts;
            spans = new int[parts.Length];
            starts = new long[parts.Length];
            cache = new byte[parts.Length][];
            long sum = 0;
            for (var i = 0; i < parts.Length; i++) {
                var file = parts[i];
                var span = file.Tag is int n ? n : (int)file.FileSize;
                spans[i] = span;
                starts[i] = sum;
                sum += span;
            }
            length = sum;
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => position; set => position = value; }
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) {
            position = origin switch {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => position + offset,
                SeekOrigin.End => length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin)),
            };
            return position;
        }

        public override int Read(byte[] buffer, int offset, int count) {
            if (count <= 0 || position >= length) return 0;
            var want = (int)Math.Min(count, length - position);
            var got = 0;
            while (got < want) {
                var index = PartAt(position);
                if (index < 0) break;
                var data = Part(index);
                var local = (int)(position - starts[index]);
                var n = want - got;
                var room = spans[index] - local;
                if (n > room) n = room;
                var have = data.Length - local;
                if (n > have) n = have;
                if (n <= 0) break;
                Buffer.BlockCopy(data, local, buffer, offset + got, n);
                position += n;
                got += n;
            }
            return got;
        }

        int PartAt(long pos) {
            var lo = 0;
            var hi = parts.Length - 1;
            while (lo <= hi) {
                var mid = lo + ((hi - lo) >> 1);
                var start = starts[mid];
                if (pos < start) hi = mid - 1;
                else if (pos >= start + spans[mid]) lo = mid + 1;
                else return mid;
            }
            return -1;
        }

        byte[] Part(int index) {
            var got = cache[index];
            if (got != null) return got;
            var file = parts[index];
            var span = spans[index];
            got = source.ReaderT(r => {
                r.Seek(file.Offset);
                return file.Flags == 1 ? r.DecompressZlib((int)file.FileSize, span) : r.ReadBytes(span);
            });
            return cache[index] = got;
        }
    }

    #endregion

    #region IDX

    Task ReadIdx(BinaryArchive source, BinaryReader r) {
        /*
        FileIDs
        --------------
        0 - map0.mul
        1 - staidx0.mul
        2 - statics0.mul
        3 - artidx.mul
        4 - art.mul
        5 - anim.idx
        6 - anim.mul
        7 - soundidx.mul
        8 - sound.mul
        9 - texidx.mul
        10 - texmaps.mul
        11 - gumpidx.mul
        12 - gumpart.mul
        13 - multi.idx
        14 - multi.mul
        15 - skills.idx
        16 - skills.mul
        30 - tiledata.mul
        31 - animdata.mul
        */
        (string mulPath, int length, int fileId, Func<int, string> pathFunc) pair = Path.GetFileName(source.BinPath) switch {
            "anim.idx" => ("anim.mul", 0x40000, 6, i => $"file{i:x5}.anim"),
            "anim2.idx" => ("anim2.mul", 0x10000, -1, i => $"file{i:x5}.anim"),
            "anim3.idx" => ("anim3.mul", 0x20000, -1, i => $"file{i:x5}.anim"),
            "anim4.idx" => ("anim4.mul", 0x20000, -1, i => $"file{i:x5}.anim"),
            "anim5.idx" => ("anim5.mul", 0x20000, -1, i => $"file{i:x5}.anim"),
            var x when x.StartsWith("anim", StringComparison.OrdinalIgnoreCase) && x.EndsWith(".idx", StringComparison.OrdinalIgnoreCase) => (Path.ChangeExtension(x, ".mul"), 0x20000, -1, i => $"file{i:x5}.anim"),
            "artidx.mul" => ("art.mul", 0x14000, 4, i => i < 0x4000 ? $"land/file{i:x5}.land" : $"static/file{i:x5}.art"),
            "gumpidx.mul" => ("Gumpart.mul", 0xFFFF, 12, i => $"file{i:x5}.tex"),
            "multi.idx" => ("multi.mul", 0x2200, 14, i => $"file{i:x5}.multi"),
            "lightidx.mul" => ("light.mul", 0x4000, -1, i => $"file{i:x5}.light"),
            "skills.idx" => ("Skills.mul", 55, 16, i => $"file{i:x5}.skill"),
            "soundidx.mul" => ("sound.mul", 0x1000, 8, i => $"file{i:x5}.wav"),
            "texidx.mul" => ("texmaps.mul", 0x4000, 10, i => $"file{i:x5}.dat"),
            _ => throw new ArgumentOutOfRangeException(nameof(source.BinPath), source.BinPath), // (null, 0, -1, i => $"file{i:x5}.dat"),
        };
        var mulPath = source.BinPath = pair.mulPath;
        var length = pair.length;
        var fileId = pair.fileId;
        var pathFunc = pair.pathFunc;

        // record count
        Count = (int)(r.BaseStream.Length / 12);
        Log.Trace($"Count: {Count}");

        // load files
        var id = 0;
        List<FileSource> files = [.. r.ReadSArray<IdxFile>(Count).Select(s => new FileSource {
            Id = id,
            Path = pathFunc(id++),
            Offset = s.Offset,
            FileSize = s.FileSize,
            Compressed = s.Extra
        })];
        Log.Trace($"files[0]: {files[0].Id}, {files[0].Path}, {files[0].Offset}, {files[0].FileSize}, {files[0].Compressed}");
        source.Files = files;

        // fill with empty
        //for (var i = Count; i < length; ++i)
        //    files.Add(new FileSource {
        //        Id = i,
        //        Path = pathFunc(i) });

        // apply patch
        var verdata = Binary_Verdata.Current;
        if (verdata != null && verdata.Patches.TryGetValue(fileId, out var patches))
            foreach (var patch in patches.Where(patch => patch.Index > 0 && patch.Index < files.Count)) {
                var file = files[patch.Index];
                file.Offset = patch.Offset;
                file.FileSize = patch.Length | (1 << 31);
                file.Compressed = patch.Extra;
            }
        return Task.CompletedTask;
    }

    #endregion

    public static int Art_MaxItemId
        => Art_Instance.Count >= 0x13FDC ? 0xFFDC // High Seas
        : Art_Instance.Count == 0xC000 ? 0x7FFF // Stygian Abyss
        : 0x3FFF; // ML and older

    public static bool Art_IsUOAHS
        => Art_MaxItemId >= 0x13FDC;

    public static ushort Art_ClampItemId(int itemId, bool checkMaxId = true)
        => itemId < 0 || (checkMaxId && itemId > Art_MaxItemId) ? (ushort)0U : (ushort)itemId;

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        if (file.Offset < 0) return Task.FromResult<Stream>(null);
        var fileSize = (int)(file.FileSize & 0x7FFFFFFF);
        if ((file.FileSize & (1 << 31)) != 0) return Task.FromResult<Stream>(Binary_Verdata.Current.ReadData(file.Offset, fileSize));
        if (file.Flags == 3) return Task.FromResult(ReadZlibBwt(r, file));
        r.Seek(file.Offset);
        return Task.FromResult<Stream>(new MemoryStream(r.ReadBytes(fileSize)));
    }

    /// <summary>
    /// UOP flag 3. Inflate, then the BWT. The first eight bytes are width and height.
    /// Map slices use flag 1 and do not come through here.
    /// </summary>
    static Stream ReadZlibBwt(BinaryReader r, FileSource file) {
        var compLen = (int)file.PackedSize;
        if (compLen <= 0) return null;
        r.Seek(file.Offset);
        var inflated = r.DecompressZlib(compLen, file.Tag is int n ? n : 0);
        var raw = ZlibBwtDecode(inflated);
        if (raw == null || raw.Length < 8) return null;
        var w = BitConverter.ToInt32(raw, 0);
        var h = BitConverter.ToInt32(raw, 4);
        if (w <= 0 || h <= 0 || w > 4096 || h > 4096) return null;
        var pixels = new byte[raw.Length - 8];
        Buffer.BlockCopy(raw, 8, pixels, 0, pixels.Length);
        file.Compressed = (w << 16) | (h & 0xFFFF);
        file.FileSize = pixels.Length;
        return new MemoryStream(pixels);
    }

    internal static byte[] ZlibBwtDecode(byte[] buffer) {
        if (buffer == null || buffer.Length < 6) return null;
        var table = new ushort[256 * 256];
        var first = buffer[4];
        var lo = first;
        byte hi = 0;
        for (var i = 0; i < table.Length; i++) {
            table[i] = (ushort)(lo | (hi << 8));
            lo++;
            if (lo == 0) hi++;
        }
        Array.Sort(table);
        var list = new byte[buffer.Length - 4];
        var pos = 5;
        var n = 0;
        while (pos < buffer.Length) {
            var current = first;
            var value = table[current];
            if (current > 0)
                do { table[current] = table[current - 1]; }
                while (--current > 0);
            table[0] = value;
            list[n++] = (byte)value;
            first = buffer[pos++];
        }
        return BwtExpand(list);
    }

    static byte[] BwtExpand(byte[] input) {
        if (input == null || input.Length < 1024) return null;
        var partial = new int[256 * 3];
        for (var i = 0; i < 256; i++) partial[i] = BitConverter.ToInt32(input, i * 4);
        var sum = 0;
        for (var i = 0; i < 256; i++) sum += partial[i];
        if (sum <= 0) return null;
        var frequency = new byte[256];
        var tmp = new int[256];
        Array.Copy(partial, tmp, 256);
        var nonZero = 0;
        for (var i = 0; i < 256; i++)
            if (partial[i] != 0) nonZero++;
        for (var i = 0; i < 256; i++) {
            var value = 0;
            var index = 0;
            for (var j = 0; j < 256; j++)
                if (tmp[j] > value) { index = j; value = tmp[j]; }
            if (value == 0) break;
            frequency[i] = (byte)index;
            tmp[index] = 0;
        }
        var symbol = new byte[256];
        for (var i = 0; i < 256; i++) symbol[i] = (byte)i;
        for (int i = 0, m = 0; i < nonZero; i++) {
            var freq = frequency[i];
            var at = m + 1024;
            if ((uint)at >= (uint)input.Length) return null;
            symbol[input[at]] = freq;
            partial[freq + 256] = m + 1;
            m += partial[freq];
            partial[freq + 512] = m;
        }
        var val = symbol[0];
        var output = new byte[sum];
        for (var count = 0; count < sum; count++) {
            var firstVal = partial[val + 256];
            output[count] = val;
            if (firstVal >= partial[val + 512]) {
                if (nonZero-- > 0) {
                    for (var i = 0; i < nonZero; i++) symbol[i] = symbol[i + 1];
                    val = symbol[0];
                }
            }
            else {
                var at = firstVal + 1024;
                if ((uint)at >= (uint)input.Length) return null;
                var idx = input[at];
                partial[val + 256] = firstVal + 1;
                if (idx != 0) {
                    for (var i = 0; i < idx; i++) symbol[i] = symbol[i + 1];
                    symbol[idx] = val;
                    val = symbol[0];
                }
            }
        }
        return output;
    }
}

#endregion
