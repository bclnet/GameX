using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Bloober.Formats;

#region Binary_Bloober

public unsafe class Binary_Bloober : ArcBinary<Binary_Bloober> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var files = source.Files = [];

        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        throw new NotImplementedException();
    }
}

#endregion
