using OpenX.Algorithms;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using static System.IO.Poly;

namespace GameX.Valve.Formats.Vpk;

#region Binary_Vpk
// https://developer.valvesoftware.com/wiki/VPK_File_Format

public unsafe class Binary_Vpk : ArcBinary<Binary_Vpk> {
    #region Headers

    public const int MAGIC = 0x55AA1234;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct V_HeaderV2 {
        public static (string, int) Struct = ("<4I", sizeof(V_HeaderV2));
        public uint FileDataSectionSize;
        public uint ArchiveMd5SectionSize;
        public uint OtherMd5SectionSize;
        public uint SignatureSectionSize;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct V_ArchiveMd5 {
        public static (string, int) Struct = ("<3I16s", sizeof(V_ArchiveMd5));
        public uint ArchiveIndex;       // Gets or sets the CRC32 checksum of this entry.
        public uint Offset;             // Gets or sets the offset in the package.
        public uint Length;             // Gets or sets the length in bytes.
        public fixed byte Checksum[16]; // Gets or sets the expected Checksum checksum.
    }

    /// <summary>
    /// Verification
    /// </summary>
    class Verification {
        public (long p, V_ArchiveMd5[] h) ArchiveMd5s;  // Gets the archive MD5 checksum section entries. Also known as cache line hashes.
        public byte[] TreeChecksum;                     // Gets the MD5 checksum of the file tree.
        public byte[] ArchiveMd5EntriesChecksum;        // Gets the MD5 checksum of the archive MD5 checksum section entries.
        public (long p, byte[] h) WholeFileChecksum;    // Gets the MD5 checksum of the complete package until the signature structure.
        public byte[] PublicKey;                        // Gets the public key.
        public (long p, byte[] h) Signature;            // Gets the signature.

        public Verification(BinaryReader r, ref V_HeaderV2 h) {
            // archive md5
            if (h.ArchiveMd5SectionSize != 0) {
                ArchiveMd5s = (r.Tell(), r.ReadSArray<V_ArchiveMd5>((int)h.ArchiveMd5SectionSize / sizeof(V_ArchiveMd5)));
            }
            // other md5
            if (h.OtherMd5SectionSize != 0) {
                TreeChecksum = r.ReadBytes(16);
                ArchiveMd5EntriesChecksum = r.ReadBytes(16);
                WholeFileChecksum = (r.Tell(), r.ReadBytes(16));
            }
            // signature
            if (h.SignatureSectionSize != 0) {
                var position = r.Tell();
                var publicKeySize = r.ReadInt32();
                if (h.SignatureSectionSize == 20 && publicKeySize == MAGIC) return; // CS2 has this
                PublicKey = r.ReadBytes(publicKeySize);
                Signature = (position, r.ReadBytes(r.ReadInt32()));
            }
        }

        /// <summary>
        /// Verify checksums and signatures provided in the VPK
        /// </summary>
        public void VerifyHashes(BinaryReader r, uint treeSize, ref V_HeaderV2 h, long headerPosition) {
            byte[] hash;
            using var md5 = MD5.Create();
            // treeChecksum
            r.Seek(headerPosition);
            hash = md5.ComputeHash(r.ReadBytes((int)treeSize));
            if (!hash.SequenceEqual(TreeChecksum)) throw new InvalidDataException($"File tree checksum mismatch ({hash:Center} != expected {TreeChecksum:Center})");
            // archiveMd5SectionSize
            r.Seek(ArchiveMd5s.p);
            hash = md5.ComputeHash(r.ReadBytes((int)h.ArchiveMd5SectionSize));
            if (!hash.SequenceEqual(ArchiveMd5EntriesChecksum)) throw new InvalidDataException($"Query MD5 checksum mismatch ({hash:Center} != expected {ArchiveMd5EntriesChecksum:Center})");
            // wholeFileChecksum
            r.Seek(0);
            hash = md5.ComputeHash(r.ReadBytes((int)WholeFileChecksum.p));
            if (!hash.SequenceEqual(WholeFileChecksum.h)) throw new InvalidDataException($"Package checksum mismatch ({hash:Center} != expected {WholeFileChecksum.h:Center})");
        }

        /// <summary>
        /// Verifies the RSA signature
        /// </summary>
        public void VerifySignature(BinaryReader r) {
            if (PublicKey == null || Signature.h == null) return;
            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(PublicKey, out _);
            r.Seek(0);
            var data = r.ReadBytes((int)Signature.p);
            if (!rsa.VerifyData(data, Signature.h, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) throw new InvalidDataException("VPK signature is not valid");
        }
    }

    #endregion

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        var extended = source.Game.Engine.v?.Contains('x') == true;
        var files = source.Files = [];

        // file mask
        source.FileMask = path => {
            var extension = Path.GetExtension(path);
            if (extension.EndsWith("_c", StringComparison.Ordinal)) extension = extension[..^2];
            if (extension.StartsWith(".v")) extension = extension.Remove(1, 1);
            return $"{Path.GetFileNameWithoutExtension(path)}{extension}";
        };

        // blobPath
        var blobPath = source.BinPath;
        var dirVpk = blobPath.EndsWith("_dir.vpk", StringComparison.OrdinalIgnoreCase);
        if (dirVpk) blobPath = blobPath[..^8];

        // read header
        if (r.ReadUInt32() != MAGIC) throw new FormatException("BAD MAGIC");
        var version = r.ReadUInt32();
        var treeSize = r.ReadUInt32();
        if (version == 0x00030002) throw new FormatException("Unsupported VPK: Apex Legends, Titanfall");
        else if (version > 2) throw new FormatException($"Bad VPK version. ({version})");
        var headerV2 = version == 2 ? r.ReadS<V_HeaderV2>() : default;
        var headerPosition = (uint)r.Tell();

        // read entires
        var ms = new MemoryStream();
        while (true) {
            var typeName = r.ReadVWString(ms: ms);
            if (string.IsNullOrEmpty(typeName)) break;
            while (true) {
                var directoryName = r.ReadVWString(ms: ms);
                if (string.IsNullOrEmpty(directoryName)) break;
                while (true) {
                    var fileName = r.ReadVWString(ms: ms);
                    if (string.IsNullOrEmpty(fileName)) break;
                    // get file
                    var file = new FileSource {
                        Path = $"{(directoryName[0] != ' ' ? $"{directoryName}/" : null)}{fileName}.{typeName}",
                        Hash = r.ReadUInt32(),
                        Data = new byte[r.ReadUInt16()],
                        Id = r.ReadUInt16(),
                        Offset = r.ReadUInt32(),
                        FileSize = r.ReadUInt32(),
                    };
                    var terminator = r.ReadUInt16();
                    if (terminator != 0xFFFF) throw new FormatException($"Invalid terminator, was 0x{terminator:Center} but expected 0x{0xFFFF:Center}");
                    if (file.Data.Length > 0) r.Read(file.Data, 0, file.Data.Length);
                    if (file.Id != 0x7FFF) {
                        if (!dirVpk) throw new FormatException("Given VPK is not a _dir, but entry is referencing an external archive.");
                        file.Tag = $"{blobPath}_{file.Id:D3}.vpk";
                    }
                    else file.Tag = (long)(headerPosition + treeSize);
                    // add file
                    files.Add(file);
                }
            }
        }

        // verification
        if (version == 2) {
            // skip over file data, if any
            r.Skip(headerV2.FileDataSectionSize);
            var v = new Verification(r, ref headerV2);
            if (!extended) v.VerifyHashes(r, treeSize, ref headerV2, headerPosition);
            v.VerifySignature(r);
        }

        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        var fileDataLength = file.Data.Length;
        var data = new byte[fileDataLength + file.FileSize];
        if (fileDataLength > 0) file.Data.CopyTo(data, 0);
        if (file.FileSize == 0) { }
        else if (file.Tag is long offset) { r.Seek(file.Offset + offset); r.Read(data, fileDataLength, (int)file.FileSize); }
        else if (file.Tag is string blobPath) source.Reader(r2 => { r2.Seek(file.Offset); r2.Read(data, fileDataLength, (int)file.FileSize); }, blobPath);
        var actualChecksum = Crc32Digest.Compute(data);
        if (file.Hash != actualChecksum) throw new InvalidDataException($"CRC32 mismatch for read data (expected {file.Hash:X2}, got {actualChecksum:X2})");
        return Task.FromResult((Stream)new MemoryStream(data));
    }
}

#endregion
