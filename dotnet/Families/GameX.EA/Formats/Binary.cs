using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GameX.EA.Formats;

#region Binary_Hpl

public unsafe class Binary_Hpl : ArcBinary<Binary_Hpl> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var files = source.Files = [];

        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        throw new NotImplementedException();
    }
}

#endregion