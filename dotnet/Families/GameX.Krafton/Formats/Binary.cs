using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Krafton.Formats;

#region Binary_Krafton

public unsafe class Binary_Krafton : ArcBinary<Binary_Krafton> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var files = source.Files = [];

        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        throw new NotImplementedException();
    }
}

#endregion
