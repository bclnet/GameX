using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.DICE.Formats.Frostbite;

// Frostbite .toc and .sb. The smallest file opened is SWB Data/Win32/chunks0.sb (14 bytes):
// 82 0C 01 62 75 6E 64 6C 65 73 00 01 00 00. Every .sb in that install starts with 82
// and has 01 "bundles" 00 in the first 24 bytes. Every .toc starts 00 D1 CE 01 00 00 00 00.
// .cas has no shared magic and is not selected. The file list is not read.

#region Binary_DICE

/// <summary>
/// Binary_DICE
/// </summary>
public class Binary_DICE : ArcBinary<Binary_DICE> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        r.BaseStream.Position = 0;
        if (r.BaseStream.Length < 4) throw new FormatException("Binary_DICE: unknown magic");
        var head = r.ReadBytes((int)Math.Min(r.BaseStream.Length, 24));
        if (Toc(head) || Sb(head)) throw new NotSupportedException("Binary_DICE");
        throw new FormatException($"Binary_DICE: unknown magic {BitConverter.ToUInt32(head, 0):X8}");
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default)
        => throw new NotSupportedException("Binary_DICE");

    static bool Toc(byte[] h) => h.Length >= 8
        && h[0] == 0x00 && h[1] == 0xD1 && h[2] == 0xCE && h[3] == 0x01
        && h[4] == 0 && h[5] == 0 && h[6] == 0 && h[7] == 0;

    static bool Sb(byte[] h) {
        if (h.Length < 12 || h[0] != 0x82) return false;
        for (var i = 1; i <= h.Length - 9; i++)
            if (h[i] == 0x01 && h[i + 1] == (byte)'b' && h[i + 2] == (byte)'u' && h[i + 3] == (byte)'n'
                && h[i + 4] == (byte)'d' && h[i + 5] == (byte)'l' && h[i + 6] == (byte)'e' && h[i + 7] == (byte)'s' && h[i + 8] == 0)
                return true;
        return false;
    }
}

#endregion
