using GameX.Uncore.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace GameX.Frontier.Formats.Cobra;

// Cobra OVL. Magic FRES, 144-byte header, then names, mimes, file entries, and archive streams.
// user_version selects the codec. STATIC follows the tables. Any other archive is a sibling .ovs.

#region Binary_Frontier

/// <summary>
/// Binary_Frontier
/// </summary>
public class Binary_Frontier : ArcBinary<Binary_Frontier> {
    const uint SigA = 1065336831;
    const uint SigB = 16909320;

    public override Task Read(BinaryArchive source, BinaryReader r, object tag) {
        source.Files = Load(source, r, -1, out _);
        return Task.CompletedTask;
    }

    public override Task<Stream> ReadData(BinaryArchive source, BinaryReader r, FileSource file, object option = default) {
        if (file.Compressed != 0 && file.Compressed != 1)
            throw new NotSupportedException(file.Compressed == 4 ? "Binary_Frontier: Oodle" : $"Binary_Frontier: codec {file.Compressed}");
        Load(source, r, file.Id, out var bytes);
        return Task.FromResult<Stream>(new MemoryStream(bytes));
    }

    static List<FileSource> Load(BinaryArchive source, BinaryReader r, int only, out byte[] bytes) {
        r.BaseStream.Position = 0;
        if (r.BaseStream.Length < 4) throw new FormatException("Binary_Frontier: unknown magic");
        var head = r.ReadBytes(144);
        if (head.Length < 4 || head[0] != (byte)'F' || head[1] != (byte)'R' || head[2] != (byte)'E' || head[3] != (byte)'S')
            throw new FormatException(head.Length < 4 ? "Binary_Frontier: unknown magic" : $"Binary_Frontier: unknown magic {U32(head, 0):X8}");
        if (head.Length < 144) throw Bad();
        var version = head[5];
        var user = U32(head, 8);
        var codec = (int)((user >> 7) & 7);
        var djb = ((user >> 14) & 1) != 0;
        var lenNames = Fit(U32(head, 16));
        var numAux = U32(head, 24);
        var numIncluded = U16(head, 28);
        var numMimes = (int)U16(head, 30);
        var numFiles = Fit(U32(head, 32));
        var numDeps = U32(head, 40);
        var numArchives = Fit(U32(head, 44));
        var numStreams = U32(head, 64);
        var lenArchiveNames = Fit(U32(head, 80));
        var numTriplets = U32(head, 92);

        var names = Take(r, lenNames);
        var mimeBytes = version < 15 ? 16 : version < 20 ? 24 : 32;
        var exts = new string[numMimes];
        for (var i = 0; i < numMimes; i++) {
            var off = r.ReadUInt32();
            Skip(r, mimeBytes - 4);
            exts[i] = Ext(Z(names, off));
        }
        if (version >= 20) {
            var n = (long)numTriplets * 3;
            Skip(r, n + (4 - n % 4) % 4);
        }
        var files = new List<FileSource>(numFiles);
        var extHash = new uint[numFiles];
        var map = djb ? new Dictionary<ulong, int>(numFiles) : null;
        for (var i = 0; i < numFiles; i++) {
            var nameOff = r.ReadUInt32();
            var hash = r.ReadUInt32();
            r.ReadByte();
            r.ReadByte();
            var extIndex = r.ReadUInt16();
            if (extIndex >= exts.Length) throw Bad();
            var ext = exts[extIndex];
            var path = ext.Length == 0 ? Z(names, nameOff) : Z(names, nameOff) + "." + ext;
            path = path.Replace("\"", "");
            extHash[i] = Djb(ext);
            files.Add(new FileSource { Id = i, Path = path, Hash = hash, Compressed = codec });
            if (djb) {
                var key = ((ulong)hash << 32) | extHash[i];
                if (!map.ContainsKey(key)) map.Add(key, i);
            }
        }
        var archiveNames = Take(r, lenArchiveNames);
        var arcs = new Arc[numArchives];
        for (var i = 0; i < numArchives; i++) {
            var b = Take(r, 68);
            var name = Z(archiveNames, U32(b, 0));
            arcs[i] = new Arc {
                Name = name,
                Static = name == "STATIC",
                Pools = Fit(U32(b, 12)),
                Datas = U16(b, 16),
                PoolGroups = U16(b, 18),
                BufferGroups = Fit(U32(b, 20)),
                Buffers = Fit(U32(b, 24)),
                Fragments = Fit(U32(b, 28)),
                Roots = Fit(U32(b, 32)),
                ReadStart = U32(b, 36),
                Comp = Fit(U32(b, 44)),
            };
        }
        long tail = (long)numIncluded * 4 + (long)numAux * 12 + (long)numDeps * 20 + (long)numStreams * 12;
        if (version >= 15) tail += (long)numArchives * 8;
        Skip(r, tail);
        var eof = r.BaseStream.Position;
        bytes = Array.Empty<byte>();
        if (codec != 0 && codec != 1) return files;

        var claimed = new bool[numFiles];
        var bodies = new Body[numArchives];
        for (var a = 0; a < numArchives; a++) {
            var arc = arcs[a];
            if (arc.Comp == 0) continue;
            byte[] packed;
            if (arc.Static) {
                r.BaseStream.Position = eof;
                packed = Take(r, arc.Comp);
            }
            else {
                var stem = Path.ChangeExtension(source.BinPath, null);
                var side = djb ? stem + ".ovs." + arc.Name.ToLowerInvariant() : stem + ".ovs";
                var stream = source.Vfx.Open(side, null) ?? throw new FileNotFoundException(side);
                using (stream) {
                    if (arc.ReadStart > stream.Length) throw Bad();
                    stream.Position = arc.ReadStart;
                    packed = ReadAll(stream, arc.Comp);
                }
            }
            var raw = codec == 1 ? Inflate(packed) : packed;
            bodies[a] = Walk(raw, version, arc, files, djb, map, claimed);
        }
        MemoryStream ms = only >= 0 ? new MemoryStream() : null;
        for (var a = 0; a < numArchives; a++) bodies[a]?.Write(files, only, ms, true, claimed);
        for (var a = 0; a < numArchives; a++) bodies[a]?.Write(files, only, ms, false, claimed);
        bytes = ms?.ToArray() ?? Array.Empty<byte>();
        return files;

        static int Index(List<FileSource> files, bool djb, Dictionary<ulong, int> map, uint hash, uint ext) {
            if (!djb) return hash < (uint)files.Count ? (int)hash : -1;
            return map.TryGetValue(((ulong)hash << 32) | ext, out var i) ? i : -1;
        }

        static Body Walk(byte[] raw, int version, Arc arc, List<FileSource> files, bool djb, Dictionary<ulong, int> map, bool[] claimed) {
            var cur = new Cur(raw);
            cur.Skip(arc.PoolGroups * 4);
            var poolBytes = version >= 19 ? 32 : version >= 17 ? 24 : version >= 15 ? 24 : 20;
            var sizeAt = version >= 17 ? 8 : 0;
            var poolSize = new uint[arc.Pools];
            var poolOff = new uint[arc.Pools];
            uint acc = 0;
            for (var i = 0; i < arc.Pools; i++) {
                poolSize[i] = U32(raw, cur.P + sizeAt);
                poolOff[i] = acc;
                acc += poolSize[i];
                cur.Skip(poolBytes);
            }
            var dataBytes = version >= 19 ? 32 : 24;
            var bufAt = version >= 19 ? 10 : 6;
            var datas = new Data[arc.Datas];
            for (var i = 0; i < arc.Datas; i++) {
                datas[i].Hash = cur.U32();
                datas[i].Ext = version >= 19 ? cur.U32() : 0;
                cur.Skip(bufAt - (version >= 19 ? 8 : 4));
                datas[i].Count = cur.U16();
                cur.Skip(dataBytes - (bufAt + 2));
                datas[i].First = -1;
            }
            var buffers = new Buf[arc.Buffers];
            for (var i = 0; i < arc.Buffers; i++) {
                if (version >= 20) { buffers[i].Size = Fit(cur.U32()); buffers[i].Hash = cur.U32(); }
                else { cur.U32(); buffers[i].Size = Fit(cur.U32()); }
            }
            var groups = new Group[arc.BufferGroups];
            for (var i = 0; i < arc.BufferGroups; i++) {
                groups[i].BufferOffset = Fit(cur.U32());
                groups[i].BufferCount = Fit(cur.U32());
                cur.U32();
                cur.U32();
                cur.Skip(8);
                groups[i].DataOffset = Fit(cur.U32());
                groups[i].DataCount = Fit(cur.U32());
            }
            var roots = new Root[arc.Roots];
            for (var i = 0; i < arc.Roots; i++) {
                roots[i].Hash = cur.U32();
                roots[i].Ext = version >= 19 ? cur.U32() : 0;
                roots[i].Pool = cur.I32();
                roots[i].Offset = cur.U32();
                roots[i].File = Index(files, djb, map, roots[i].Hash, roots[i].Ext);
            }
            cur.Skip(arc.Fragments * 16);
            var setCount = Fit(U32(raw, cur.P));
            var assetCount = Fit(U32(raw, cur.P + 4));
            if (U32(raw, cur.P + 8) != SigA || U32(raw, cur.P + 12) != SigB) throw Bad();
            cur.Skip(16);
            cur.Skip(setCount * (version >= 19 ? 12 : 8));
            cur.Skip(assetCount * (version >= 19 ? 24 : 16));
            var poolStart = cur.P;
            long payload = (long)poolStart + acc;
            if (payload > raw.Length) throw Bad();
            var chunks = new List<(int at, int size)>[files.Count];
            if (version >= 20) {
                long cursor = payload;
                for (var i = 0; i < buffers.Length; i++) {
                    buffers[i].At = (int)cursor;
                    cursor += buffers[i].Size;
                    if (cursor > raw.Length) throw Bad();
                }
                if (groups.Length == 0) {
                    for (var i = 0; i < buffers.Length; i++) Push(chunks, claimed, IndexHash(files, djb, buffers[i].Hash), buffers[i].At, buffers[i].Size);
                }
                else {
                    foreach (var g in groups) {
                        if (g.BufferOffset + g.BufferCount > buffers.Length || g.DataOffset + g.DataCount > datas.Length) throw Bad();
                        for (var b = 0; b < g.BufferCount; b++) {
                            var buf = buffers[g.BufferOffset + b];
                            var found = false;
                            for (var d = 0; d < g.DataCount; d++) {
                                var data = datas[g.DataOffset + d];
                                if (buf.Hash != data.Hash) continue;
                                Push(chunks, claimed, Index(files, djb, map, data.Hash, data.Ext), buf.At, buf.Size);
                                found = true;
                                break;
                            }
                            if (!found) throw Bad();
                        }
                    }
                }
            }
            else {
                var attached = 0;
                var max = 0;
                for (var i = 0; i < datas.Length; i++) {
                    datas[i].First = attached;
                    attached += datas[i].Count;
                    if (datas[i].Count > max) max = datas[i].Count;
                }
                if (attached != buffers.Length) throw Bad();
                long cursor = payload;
                for (var k = 0; k < max; k++)
                    for (var d = 0; d < datas.Length; d++) {
                        if (k >= datas[d].Count) continue;
                        var b = datas[d].First + k;
                        buffers[b].At = (int)cursor;
                        cursor += buffers[b].Size;
                        if (cursor > raw.Length) throw Bad();
                    }
                for (var d = 0; d < datas.Length; d++) {
                    var index = Index(files, djb, map, datas[d].Hash, datas[d].Ext);
                    if (index < 0) continue;
                    claimed[index] = true;
                    for (var k = 0; k < datas[d].Count; k++) {
                        var b = buffers[datas[d].First + k];
                        (chunks[index] ??= new List<(int, int)>()).Add((b.At, b.Size));
                    }
                }
            }
            return new Body { Raw = raw, PoolStart = poolStart, PoolOff = poolOff, PoolSize = poolSize, Roots = roots, Chunks = chunks };
        }

        static int IndexHash(List<FileSource> files, bool djb, uint hash) {
            if (!djb) return hash < (uint)files.Count ? (int)hash : -1;
            for (var i = 0; i < files.Count; i++) if (files[i].Hash == hash) return i;
            return -1;
        }
    }

    static void Push(List<(int at, int size)>[] chunks, bool[] claimed, int index, int at, int size) {
        if ((uint)index >= (uint)claimed.Length) return;
        claimed[index] = true;
        if (size <= 0) return;
        (chunks[index] ??= new List<(int, int)>()).Add((at, size));
    }

    static byte[] Inflate(byte[] packed) {
        using var br = new BinaryReader(new MemoryStream(packed));
        return br.DecompressZlib(packed.Length, 0);
    }

    static byte[] ReadAll(Stream s, int n) {
        var b = new byte[n];
        var o = 0;
        while (o < n) {
            var k = s.Read(b, o, n - o);
            if (k == 0) throw Bad();
            o += k;
        }
        return b;
    }

    static string Z(byte[] buf, uint off) {
        if (off >= (uint)buf.Length) return "";
        var i = (int)off;
        var n = i;
        while (n < buf.Length && buf[n] != 0) n++;
        return Encoding.ASCII.GetString(buf, i, n - i);
    }

    static string Ext(string mime) {
        if (mime.Length == 0) return "";
        var i = mime.LastIndexOf(':');
        return i < 0 ? mime : mime[(i + 1)..];
    }

    static uint Djb(string s) {
        unchecked {
            uint h = 5381;
            for (var i = 0; i < s.Length; i++) h = h * 33 + s[i];
            return h;
        }
    }

    static uint U32(byte[] b, int o) {
        if (o < 0 || o > b.Length - 4) throw Bad();
        return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
    }

    static ushort U16(byte[] b, int o) => (ushort)(b[o] | (b[o + 1] << 8));

    static int Fit(uint n) {
        if (n > int.MaxValue) throw Bad();
        return (int)n;
    }

    static void Skip(BinaryReader r, long n) {
        if (n < 0 || n > r.BaseStream.Length - r.BaseStream.Position) throw Bad();
        r.BaseStream.Position += n;
    }

    static byte[] Take(BinaryReader r, int n) {
        if (n < 0) throw Bad();
        var b = r.ReadBytes(n);
        if (b.Length != n) throw Bad();
        return b;
    }

    static FormatException Bad() => new FormatException("Binary_Frontier: bad archive");

    struct Arc {
        public string Name;
        public bool Static;
        public int Pools, PoolGroups, Datas, Buffers, BufferGroups, Fragments, Roots, Comp;
        public uint ReadStart;
    }

    struct Data { public uint Hash, Ext; public int Count, First; }
    struct Buf { public int Size, At; public uint Hash; }
    struct Group { public int BufferOffset, BufferCount, DataOffset, DataCount; }
    struct Root { public uint Hash, Ext, Offset; public int Pool, File; }

    sealed class Cur {
        public readonly byte[] B;
        public int P;
        public Cur(byte[] b) => B = b;
        public uint U32() {
            var v = Binary_Frontier.U32(B, P);
            P += 4;
            return v;
        }
        public ushort U16() {
            if (P < 0 || P > B.Length - 2) throw Bad();
            var v = (ushort)(B[P] | (B[P + 1] << 8));
            P += 2;
            return v;
        }
        public int I32() => (int)U32();
        public void Skip(int n) {
            if (n < 0 || P > B.Length - n) throw Bad();
            P += n;
        }
    }

    sealed class Body {
        public byte[] Raw;
        public int PoolStart;
        public uint[] PoolOff, PoolSize;
        public Root[] Roots;
        public List<(int at, int size)>[] Chunks;

        public void Write(List<FileSource> files, int only, MemoryStream ms, bool buffers, bool[] claimed) {
            if (buffers) {
                for (var i = 0; i < Chunks.Length; i++) {
                    if (Chunks[i] == null) continue;
                    foreach (var c in Chunks[i]) Emit(files, only, ms, i, Raw, c.at, c.size);
                }
                return;
            }
            for (var i = 0; i < Roots.Length; i++) {
                var root = Roots[i];
                if (root.Pool < 0 || root.File < 0 || claimed[root.File]) continue;
                if ((uint)root.Pool >= (uint)PoolSize.Length) throw Bad();
                var end = PoolSize[root.Pool];
                for (var j = 0; j < Roots.Length; j++) {
                    var other = Roots[j];
                    if (other.Pool == root.Pool && other.Offset > root.Offset && other.Offset < end) end = other.Offset;
                }
                if (root.Offset > end) throw Bad();
                var len = (int)(end - root.Offset);
                long at = (long)PoolStart + PoolOff[root.Pool] + root.Offset;
                if (at > int.MaxValue) throw Bad();
                Emit(files, only, ms, root.File, Raw, (int)at, len);
            }
        }
    }

    static void Emit(List<FileSource> files, int only, MemoryStream ms, int index, byte[] src, int at, int len) {
        if ((uint)index >= (uint)files.Count || len <= 0) return;
        if (at < 0 || at > src.Length - len) throw Bad();
        if (only < 0) files[index].FileSize += len;
        else if (index == only) ms.Write(src, at, len);
    }
}

#endregion
