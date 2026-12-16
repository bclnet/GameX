using GameX.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GameX.TakeTwo.Formats.Rage;

// RPF7. The table of contents starts at byte 16 and is entries * 16 plus the name bytes.
// encryption 0x4E45504F is OPEN, 0x0FFFFFF9 is AES, and 0x0FEFFFFF is NG.
// The retail archives are NG. The table is not read.

#region Binary_Rpf

/// <summary>
/// Binary_Rpf
/// </summary>
public class Binary_Rpf : ArcBinary<Binary_Rpf> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        if (r.BaseStream.Length < 16) throw new FormatException("Binary_Rpf: bad magic");
        var magic = r.ReadUInt32();
        if (magic != 0x52504637) throw new FormatException("Binary_Rpf: bad magic");
        var entries = r.ReadUInt32();
        var names = r.ReadUInt32();
        var encryption = r.ReadUInt32();
        var toc = 16L + (long)entries * 16L + names;
        if (entries > int.MaxValue || toc > r.BaseStream.Length) throw new FormatException("Binary_Rpf: short");
        source.Magic = magic;
        source.Version = encryption;
        source.Params["entries"] = entries.ToString(System.Globalization.CultureInfo.InvariantCulture);
        source.Params["names"] = names.ToString(System.Globalization.CultureInfo.InvariantCulture);
        source.Files = new List<FileSource>();
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default)
        => throw new NotImplementedException();
}

#endregion
