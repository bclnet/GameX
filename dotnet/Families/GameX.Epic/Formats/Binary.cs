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
        var blocks = method == "Zlib" || method == "Oodle" ? PakBlocks(r, file) : null;
        if (blocks != null) {
            var pos = 0;
            foreach (var (start, len, chunk) in blocks) {
                var slice = new byte[len];
                Buffer.BlockCopy(data, start, slice, 0, len);
                var part = new byte[chunk];
                var got = method == "Zlib"
                    ? GameX.Uncore.Formats.Compression.DecompressZlib(slice, part)
                    : GameX.Uncore.Formats.Compression.DecompressOodle(slice, part);
                if (got != chunk) throw new InvalidDataException("pak block");
                Buffer.BlockCopy(part, 0, output, pos, chunk);
                pos += chunk;
            }
            return Task.FromResult((Stream)new MemoryStream(output));
        }
        if (method == "Zlib") GameX.Uncore.Formats.Compression.DecompressZlib(data, output);
        else if (method == "Oodle") GameX.Uncore.Formats.Compression.DecompressOodle(data, output);
        else throw new NotImplementedException(method);
        return Task.FromResult((Stream)new MemoryStream(output));
    }

    // On-disk FPakCompressedBlock: int64 start, int64 end, both relative to the entry.
    // The uint32 before the payload is the uncompressed chunk size. One block stays on the single-buffer path.
    static List<(int Start, int Len, int Chunk)> PakBlocks(BinaryReader r, FileSource file) {
        if (file.Offset < 4 || file.FileSize <= 0 || file.PackedSize <= 0) return null;
        r.Seek(file.Offset - 4);
        var cbs = (long)r.ReadUInt32();
        if (cbs <= 0) return null;
        var n = file.FileSize <= cbs ? 1 : (int)((file.FileSize + cbs - 1) / cbs);
        if (n <= 1 || n > 0xFFFF) return null;
        var headerSize = 53L + 4 + 16L * n;
        if (file.Offset < headerSize) return null;
        r.Seek(file.Offset - headerSize);
        r.ReadInt64();
        var hSize = r.ReadInt64();
        var hUSize = r.ReadInt64();
        var hCmi = r.ReadUInt32();
        r.ReadBytes(20);
        var count = r.ReadInt32();
        if (hSize != file.PackedSize || hUSize != file.FileSize || hCmi != (uint)file.Compressed || count != n) return null;
        var blocks = new List<(int Start, int Len, int Chunk)>(n);
        var prev = headerSize;
        var remain = file.FileSize;
        for (var i = 0; i < n; i++) {
            var a = r.ReadInt64();
            var b = r.ReadInt64();
            if (a != prev || b <= a) return null;
            var start = a - headerSize;
            var end = b - headerSize;
            if (start < 0 || end > file.PackedSize || start > int.MaxValue || end - start > int.MaxValue) return null;
            var chunk = remain > cbs ? cbs : remain;
            if (chunk > int.MaxValue) return null;
            blocks.Add(((int)start, (int)(end - start), (int)chunk));
            prev = b;
            remain -= chunk;
        }
        if (prev != headerSize + file.PackedSize || remain != 0) return null;
        return blocks;
    }

    public override Task WriteData(BinaryArchive source, BinaryWriter w, FileSource file, Stream data, object option = default)
        => throw new NotImplementedException();
}

#endregion