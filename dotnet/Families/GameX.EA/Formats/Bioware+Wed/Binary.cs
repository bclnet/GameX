using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace GameX.EA.Formats.Wed;

/// <summary>
/// Bioware Infinity WED V1.3. Overlay 0 is a grid of 64px cells. An EE tileset record is page, x, y.
/// The first frame of a cell is kept. A page of -1 is empty.
/// https://gibberlings3.github.io/iesdp/file_formats/ie_formats/wed_v1.3.htm
/// </summary>
public class Binary_Wed : IHaveMetaInfo {
    public const int Tile = 64;
    public const int PageSize = 1024;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public string Tileset { get; private set; } = "";
    public int TileSize { get; private set; }
    public bool Classic { get; private set; }
    public WedTile[] Tiles { get; private set; } = [];
    public string[] Pages { get; private set; } = [];
    int[] _index = [];

    public struct WedTile {
        public int Page;
        public int X;
        public int Y;
    }

    public static async Task<object> Factory(BinaryReader r, FileSource f, Archive s) {
        _ = f;
        var n = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Wed: truncated");
        var wed = Read(data);
        if (wed.Width > 0 && wed.Height > 0) {
            if (s is not BinaryArchive arc) throw new FormatException("Binary_Wed: " + wed.Tileset + ".tis");
            await wed.LoadTiles(arc);
        }
        return wed;
    }

    public static Binary_Wed Read(byte[] data) {
        if (data == null || data.Length < 32 || Encoding.ASCII.GetString(data, 0, 8) != "WED V1.3") throw new FormatException("Binary_Wed: WED");
        if (U32(data, 8) < 1) throw new FormatException("Binary_Wed: WED");
        var ov = (int)U32(data, 16);
        Need(data, ov, 24);
        var width = U16(data, ov);
        var height = U16(data, ov + 2);
        var tileset = Encoding.ASCII.GetString(data, ov + 4, 8).TrimEnd('\0', ' ');
        var tilemap = U32(data, ov + 16);
        var lookup = U32(data, ov + 20);
        var count = (long)width * height;
        if (width < 0 || height < 0 || count > int.MaxValue || string.IsNullOrEmpty(tileset)) throw new FormatException("Binary_Wed: WED");
        var wed = new Binary_Wed { Width = width, Height = height, Tileset = tileset, Tiles = new WedTile[count], _index = new int[count] };
        if (count == 0) return wed;
        Need(data, tilemap, count * 10);
        for (var i = 0; i < count; i++) {
            var o = (int)(tilemap + i * 10);
            var frames = U16(data, o + 2);
            wed.Tiles[i].Page = -1;
            if (frames == 0) { wed._index[i] = -1; continue; }
            var at = lookup + (long)U16(data, o) * 2;
            Need(data, at, 2);
            wed._index[i] = U16(data, (int)at);
        }
        return wed;
    }

    public async Task LoadTiles(BinaryArchive arc) {
        var name = Tileset + ".tis";
        var hit = Find(arc, name);
        if (hit == null) throw new FormatException("Binary_Wed: " + name);
        using var stream = await arc.ReadData(hit);
        using var r = new BinaryReader(stream);
        var n = checked((int)r.BaseStream.Length);
        var data = r.ReadBytes(n);
        if (data.Length != n) throw new FormatException("Binary_Wed: truncated");
        var records = Records(data, out var tileSize, out var classic);
        TileSize = tileSize;
        Classic = classic;
        var max = -1;
        for (var i = 0; i < _index.Length; i++) {
            Tiles[i].Page = -1;
            if (classic || records == null || _index[i] < 0) continue;
            if (_index[i] >= records.Length) throw new FormatException("Binary_Wed: tile");
            var rec = records[_index[i]];
            Tiles[i].Page = rec.Page;
            Tiles[i].X = rec.X;
            Tiles[i].Y = rec.Y;
            if (rec.Page > max) max = rec.Page;
        }
        if (max < 0) { Pages = []; return; }
        Pages = new string[max + 1];
        for (var page = 0; page <= max; page++) {
            var used = false;
            for (var i = 0; i < Tiles.Length; i++) if (Tiles[i].Page == page) { used = true; break; }
            if (!used) continue;
            var file = PageFile(Tileset, page);
            Pages[page] = Find(arc, file)?.Path.Replace('\\', '/') ?? file;
        }
    }

    /// <summary>AR0200 page 14 is A020014.pvrz: the first character, then the resref from the third character, then the page.</summary>
    public static string PageFile(string tileset, int page) {
        var body = tileset != null && tileset.Length >= 2 ? tileset[0] + tileset.Substring(2) : tileset ?? "";
        return $"{body}{page:00}.pvrz";
    }

    static FileSource Find(BinaryArchive arc, string name) {
        if (arc?.Files == null || string.IsNullOrEmpty(name)) return null;
        var tail = "/" + name;
        foreach (var file in arc.Files) {
            var path = (file.Path ?? "").Replace('\\', '/');
            if (path.Equals(name, StringComparison.OrdinalIgnoreCase) || path.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) return file;
        }
        return null;
    }

    static (int Page, int X, int Y)[] Records(byte[] data, out int tileSize, out bool classic) {
        classic = false;
        if (data != null && data.Length >= 24 && Encoding.ASCII.GetString(data, 0, 8) == "TIS V1  ") {
            var count = U32(data, 8);
            tileSize = (int)U32(data, 12);
            var offset = U32(data, 20);
            if (tileSize != 12) { classic = true; return null; }
            if (count > int.MaxValue) throw new FormatException("Binary_Wed: tileset");
            Need(data, offset, count * 12);
            return ReadRecords(data, (int)offset, (int)count);
        }
        if (data == null || data.Length % 12 != 0) throw new FormatException("Binary_Wed: tileset");
        tileSize = 12;
        return ReadRecords(data, 0, data.Length / 12);
    }

    static (int Page, int X, int Y)[] ReadRecords(byte[] data, int offset, int count) {
        var rows = new (int Page, int X, int Y)[count];
        for (var i = 0; i < count; i++) {
            var o = offset + i * 12;
            rows[i] = (I32(data, o), I32(data, o + 4), I32(data, o + 8));
        }
        return rows;
    }

    static void Need(byte[] data, long at, long n) {
        if (n == 0) return;
        if (data == null || at < 0 || n < 0 || at + n > data.Length) throw new FormatException("Binary_Wed: truncated");
    }

    static int U16(byte[] d, int o) => d[o] | (d[o + 1] << 8);
    static long U32(byte[] d, int o) => (long)d[o] | ((long)d[o + 1] << 8) | ((long)d[o + 2] << 16) | ((long)d[o + 3] << 24);
    static int I32(byte[] d, int o) => d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24);

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Object", Name = file?.Path != null ? Path.GetFileName(file.Path) : "wed", Value = this }),
        new($"WED {Tileset} {Width}x{Height}"),
        new($"TileSize: {TileSize}"),
        new($"Classic: {Classic}"),
        new($"Pages: {Pages.Length}"),
    ];
}
