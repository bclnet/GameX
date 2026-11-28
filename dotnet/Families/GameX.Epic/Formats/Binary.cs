using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Epic.Formats;

#region Binary_Pck

/// <summary>
/// PakBinaryPck
/// </summary>
/// <seealso cref="GameX.Formats.PakBinary" />
public unsafe class Binary_Pck : ArcBinary<Binary_Pck> {
    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        List<FileSource> files;
        source.Files = files = new List<FileSource>();
        var header = new Core.UPackage(r, source.BinPath, source.Game);
        if (header.Exports == null) return Task.CompletedTask;
        var R = header.R;
        foreach (var item in header.Exports)
            files.Add(new FileSource {
                Path = R != null ? $"{header.GetClassNameFor(item)}/{item.ObjectName}" : item.ObjectName.ToString(),
                Offset = item.SerialOffset,
                FileSize = item.SerialSize,
                PackedSize = item.PackedSize,
                Compressed = item.Compressed,
                Flags = item.Flags,
                Tag = R ?? (object)item.Method,
            });
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        if (file.Tag is BinaryReader R) {
            R.Seek(file.Offset);
            return Task.FromResult((Stream)new MemoryStream(R.ReadBytes((int)file.FileSize)));
        }
        r.Seek(file.Offset);
        var data = r.ReadBytes((int)file.PackedSize);
        if ((file.Flags & 1) != 0) data = Core.UPackage.Decrypt(source.Game, data);
        var method = file.Tag as string;
        if (string.IsNullOrEmpty(method)) {
            if (file.Compressed != 0) throw new NotImplementedException();
            return Task.FromResult((Stream)new MemoryStream(data));
        }
        var output = new byte[(int)file.FileSize];
        if (method == "Zlib") GameX.Uncore.Formats.Compression.DecompressZlib(data, output);
        else if (method == "Oodle") GameX.Uncore.Formats.Compression.DecompressOodle(data, output);
        else throw new NotImplementedException(method);
        return Task.FromResult((Stream)new MemoryStream(output));
    }

    public override Task WriteData(BinaryArchive source, BinaryWriter w, FileSource file, Stream data, object option = default)
        => throw new NotImplementedException();
}

#endregion