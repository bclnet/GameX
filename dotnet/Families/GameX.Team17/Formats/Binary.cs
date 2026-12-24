using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Team17.Formats;

#region Binary_Team17

public unsafe class Binary_Team17 : ArcBinary<Binary_Team17> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var files = source.Files = [];

        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        throw new NotImplementedException();
    }
}

#endregion
