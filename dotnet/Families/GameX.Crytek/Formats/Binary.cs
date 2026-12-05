using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace GameX.Crytek.Formats;

#region Binary_ArcheAge

public class Binary_ArcheAge(byte[] key) : ArcBinary {
    readonly byte[] Key = key;

    #region Headers

    const uint MAGIC = 0x4f424957; // Magic for Archeage, the literal string "WIBO".

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct HDR {
        public static (string, int) Struct = ("<8I", 32);
        public uint Magic, Dummy1;
        public uint FileCount;
        public uint ExtraFiles, Dummy2, Dummy3, Dummy4, Dummy5;
    }

    #endregion

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var fs = r.BaseStream; var fsLength = fs.Length;
        using var aes = new AesManaged { Key = Key, IV = new byte[16], Mode = CipherMode.CBC };
        r = new BinaryReader(new CryptoStream(fs, aes.CreateDecryptor(), CryptoStreamMode.Read));

        // read hdr & skip
        fs.Seek(fsLength - 0x200, SeekOrigin.Begin);
        var hdr = r.ReadS<HDR>();
        if (hdr.Magic != MAGIC) throw new FormatException("BAD MAGIC");
        var totalSize = (hdr.FileCount + hdr.ExtraFiles) * 0x150;
        var infoOffset = fsLength - 0x200 - totalSize;
        while (infoOffset >= 0)
            if ((infoOffset % 0x200) != 0) infoOffset -= 0x10;
            else break;

        // read-all files
        FileSource[] files;
        source.Files = files = new FileSource[hdr.FileCount];
        for (var i = 0; i < hdr.FileCount; i++) {
            r = new BinaryReader(new CryptoStream(fs, aes.CreateDecryptor(), CryptoStreamMode.Read));
            fs.Seek(infoOffset, SeekOrigin.Begin);
            files[i] = new FileSource {
                Path = r.ReadFAString(0x108), //: name //.Replace('\\', '/')
                Offset = r.ReadInt64(),       //: offset
                FileSize = r.ReadInt64(),     //: size
                PackedSize = r.ReadInt64(),   //: xsize
                Compressed = r.ReadInt32(),   //: ysize
            };
            infoOffset += 0x150;
        }
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        r.Seek(file.Offset);
        return Task.FromResult((Stream)new MemoryStream(r.ReadBytes((int)file.FileSize)));
    }
}

#endregion
