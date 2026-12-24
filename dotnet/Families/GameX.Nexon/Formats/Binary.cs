using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Nexon.Formats;

#region Binary_Nexon

public unsafe class Binary_Nexon : ArcBinary<Binary_Nexon> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var files = source.Files = [];

        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        throw new NotImplementedException();
    }
}

#endregion
