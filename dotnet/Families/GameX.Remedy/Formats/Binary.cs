using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Remedy.Formats;

#region Binary_Remedy

public unsafe class Binary_Remedy : ArcBinary<Binary_Remedy> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var files = source.Files = [];

        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        throw new NotImplementedException();
    }
}

#endregion
