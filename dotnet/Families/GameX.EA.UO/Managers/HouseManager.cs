// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;
using System.IO;

namespace GameX.EA.UO;

public sealed class HouseManager {
    readonly struct Piece {
        public Piece(ushort graphic, int x, int y, sbyte z, ushort hue) {
            Graphic = graphic;
            X = x;
            Y = y;
            Z = z;
            Hue = hue;
        }

        public ushort Graphic { get; }
        public int X { get; }
        public int Y { get; }
        public sbyte Z { get; }
        public ushort Hue { get; }
    }

    private sealed class House {
        public House(uint serial) { Serial = serial; }

        public uint Serial { get; }

        public void ClearComponents() {
            _pieces.Remove(Serial);
            _loaded.Remove(Serial);
            _placedAt.Remove(Serial);
            _placedGraphic.Remove(Serial);
        }
    }

    static readonly Dictionary<uint, List<Piece>> _pieces = new Dictionary<uint, List<Piece>>();
    static readonly Dictionary<uint, UOCustomHouse> _loaded = new Dictionary<uint, UOCustomHouse>();
    static readonly Dictionary<uint, (int X, int Y, int Z)> _placedAt = new Dictionary<uint, (int X, int Y, int Z)>();
    static readonly Dictionary<uint, ushort> _placedGraphic = new Dictionary<uint, ushort>();
    readonly Dictionary<uint, House> _houses = new Dictionary<uint, House>();
    readonly World _world;

    public HouseManager(World world) {
        _world = world;
    }

    public IReadOnlyCollection<uint> Houses => _houses.Keys;

    public void Add(uint serial) {
        _houses[serial] = new House(serial);
        // ClassicUO Item.CheckGraphicChange calls LoadMulti when WantUpdateMulti is set.
        LoadMulti(serial);
    }

    public bool TryGetHouse(uint serial, out uint house) {
        if (_houses.TryGetValue(serial, out House found)) {
            house = found.Serial;
            return true;
        }

        house = 0;
        return false;
    }

    public bool TryToRemove(uint serial, int distance) {
        if (!IsHouseInRange(serial, distance)) {
            if (_houses.TryGetValue(serial, out House house)) {
                house.ClearComponents();
                _houses.Remove(serial);
            }

            return true;
        }

        return false;
    }

    public bool IsHouseInRange(uint serial, int distance) {
        if (TryGetHouse(serial, out _)) {
            int currX = UOLoginNet.RangeX;
            int currY = UOLoginNet.RangeY;

            //if (World.Player.IsMoving)
            //{
            //    Mobile.Step step = World.Player.Steps.Back();
            //
            //    currX = step.X;
            //    currY = step.Y;
            //}
            //else
            //{
            //    currX = World.Player.X;
            //    currY = World.Player.Y;
            //}

            if (!_world.Items.TryGetValue(serial, out object raw) || raw is not Item found) {
                return true;
            }

            // ClassicUO LoadMulti: MultiDistanceBonus is the farthest multi extent.
            if (TryMultiRect(found.Graphic, out short minX, out short minY, out short maxX, out short maxY))
                distance += Math.Max(Math.Max(Math.Abs(minX), maxX), Math.Max(Math.Abs(minY), maxY));
            return Math.Abs(found.X - currX) <= distance && Math.Abs(found.Y - currY) <= distance;
        }

        return false;
    }

    public bool EntityIntoHouse(uint house, object obj) {
        if (obj != null && TryGetHouse(house, out _)) {
            if (!_world.Items.TryGetValue(house, out object raw) || raw is not Item foundation) {
                return true;
            }

            if (obj is not Item item) return true;
            if (!TryMultiRect(foundation.Graphic, out short minX, out short minY, out short maxX, out short maxY))
                return true;
            return item.X >= foundation.X + minX && item.X <= foundation.X + maxX
                && item.Y >= foundation.Y + minY && item.Y <= foundation.Y + maxY;
        }

        return false;
    }

    public void Remove(uint serial) {
        if (TryGetHouse(serial, out _)) {
            if (_houses.TryGetValue(serial, out House house)) {
                house.ClearComponents();
                _houses.Remove(serial);
            }
        }
    }

    public void RemoveMultiTargetHouse() {
        if (_houses.TryGetValue(0, out House house)) {
            house.ClearComponents();
            _houses.Remove(0);
        }
    }

    public bool Exists(uint serial) {
        return _houses.ContainsKey(serial);
    }

    public void Clear() {
        foreach (KeyValuePair<uint, House> house in _houses) {
            house.Value.ClearComponents();
        }

        _houses.Clear();
        _loaded.Clear();
        _placedAt.Clear();
        _placedGraphic.Clear();
    }

    /// <summary>ClassicUO Item.LoadMulti. Visible multi.mul blocks become pieces. A loaded 0xD8 house keeps its custom pieces.</summary>
    public static void LoadMulti(uint serial) {
        if (_loaded.ContainsKey(serial)) return;
        if (!UOLoginNet.TryGroundItem(serial, out var foundation)) return;
        var fx = foundation.X;
        var fy = foundation.Y;
        var fz = foundation.Z;
        var graphic = foundation.Graphic;
        if (_placedAt.TryGetValue(serial, out var at) && at.X == fx && at.Y == fy && at.Z == fz
            && _placedGraphic.TryGetValue(serial, out var placedGraphic) && placedGraphic == graphic
            && _pieces.TryGetValue(serial, out var kept)) {
            if (kept.Count > 0 && kept[0].Hue != foundation.Hue) RecopyHue(serial);
            return;
        }
        var blocks = new List<(ushort id, short x, short y, short z, bool visible)>();
        if (!ReadMultiBlocks(graphic, blocks)) return;
        var placed = new List<Piece>();
        var hue = foundation.Hue;
        for (var i = 0; i < blocks.Count; i++) {
            var block = blocks[i];
            if (!block.visible) continue;
            placed.Add(new Piece(block.id, fx + block.x, fy + block.y, (sbyte)(fz + block.z), hue));
        }
        _pieces[serial] = placed;
        _placedAt[serial] = (fx, fy, fz);
        _placedGraphic[serial] = graphic;
        // ClassicUO Item.LoadMulti refreshes the open minimap and clears this multi's boat steps. UpdateMaxDrawZ stays out while this client has no Camera.
        UIManager.GetGump<MiniMapGump>()?.RequestUpdateContents();
        UIManager.GetGump<WorldGump>()?.World.BoatMovingManager.ClearSteps(serial);
    }

    /// <summary>Places one 0xD8 house. False when the foundation is missing or MultiInfo is the zero rectangle. Mode 2 waits on the multi rectangle.</summary>
    public static bool Load(UOCustomHouse house) {
        var mobiles = new List<UOMobileState>();
        var items = new List<UOItemState>();
        UOLoginNet.CopyActors(mobiles, items);
        UOItemState? foundation = null;
        for (var i = 0; i < items.Count; i++) {
            if (items[i].Serial != house.Serial) continue;
            foundation = items[i];
            break;
        }
        if (foundation == null) return false;
        var fx = foundation.Value.X;
        var fy = foundation.Value.Y;
        var fz = foundation.Value.Z;
        var fh = foundation.Value.Hue;
        var placed = new List<Piece>();
        var planes = house.Planes ?? Array.Empty<UOHousePlane>();
        var sawRect = false;
        var haveRect = false;
        short minX = 0, minY = 0, maxX = 0, maxY = 0;
        // ClassicUO CustomHouse returns when MultiInfo is the zero rectangle. A missing multi.mul is not that rectangle.
        if (TryMultiRect(foundation.Value.Graphic, out minX, out minY, out maxX, out maxY) && minX == 0 && minY == 0 && maxX == 0 && maxY == 0) {
            _pieces[house.Serial] = placed;
            _loaded[house.Serial] = house;
            _placedAt[house.Serial] = (fx, fy, fz);
            _placedGraphic[house.Serial] = foundation.Value.Graphic;
            return false;
        }
        for (var p = 0; p < planes.Length; p++) {
            var plane = planes[p];
            var rows = plane.Components;
            if (rows == null) continue;
            for (var c = 0; c < rows.Length; c++) {
                var tile = rows[c];
                if (tile.Id == 0) continue;
                int ox = tile.X;
                int oy = tile.Y;
                if (plane.Mode == 2) {
                    if (!sawRect) {
                        sawRect = true;
                        haveRect = TryMultiRect(foundation.Value.Graphic, out minX, out minY, out maxY);
                    }
                    if (!haveRect || !TryMode2(plane.PlaneZ, tile.Index, minX, minY, maxY, out ox, out oy)) continue;
                }
                placed.Add(new Piece(tile.Id, fx + ox, fy + oy, (sbyte)(fz + tile.Z), fh));
            }
        }
        _pieces[house.Serial] = placed;
        _loaded[house.Serial] = house;
        _placedAt[house.Serial] = (fx, fy, fz);
        _placedGraphic[house.Serial] = foundation.Value.Graphic;
        return true;
    }

    /// <summary>ClassicUO House.Generate after a boat tile move. Reloads stored 0xD8 pieces, and regular multi.mul pieces, at the foundation's current tile.</summary>
    public static void ReloadMoved() {
        var mobiles = new List<UOMobileState>();
        var items = new List<UOItemState>();
        UOLoginNet.CopyActors(mobiles, items);
        if (_loaded.Count > 0) {
            var moved = new List<UOCustomHouse>();
            foreach (var kv in _loaded) {
                UOItemState? foundation = null;
                for (var i = 0; i < items.Count; i++) {
                    if (items[i].Serial != kv.Key) continue;
                    foundation = items[i];
                    break;
                }
                if (foundation == null) continue;
                if (_placedAt.TryGetValue(kv.Key, out var at) && at.X == foundation.Value.X && at.Y == foundation.Value.Y && at.Z == foundation.Value.Z) continue;
                moved.Add(kv.Value);
            }
            for (var i = 0; i < moved.Count; i++) Load(moved[i]);
        }
        if (_placedAt.Count == 0) return;
        var serials = new List<uint>(_placedAt.Keys);
        for (var s = 0; s < serials.Count; s++) {
            var serial = serials[s];
            if (_loaded.ContainsKey(serial)) continue;
            LoadMulti(serial);
        }
    }

    /// <summary>Appends tiles on this cell. Graphic is the multi id. Does not clear dest.</summary>
    public static void CopyPieces(int wx, int wy, List<(ushort graphic, sbyte z)> dest) => CopyPieces(wx, wy, dest, false);

    /// <summary>ClassicUO SetOtherHousesState. A draw skips every house except the open editor.</summary>
    public static void CopyDrawnPieces(int wx, int wy, List<(ushort graphic, sbyte z)> dest) => CopyPieces(wx, wy, dest, true);

    /// <summary>ClassicUO Pathfinder CreateItemList. While the editor is open, another house keeps its piece and drops the impassable bit.</summary>
    public static void CopyWalkPieces(int wx, int wy, List<(ushort graphic, sbyte z, bool drop)> dest) {
        var hide = UIManager.GetGump<HouseCustomizationGump>();
        foreach (var kv in _pieces) {
            var drop = hide != null && kv.Key != hide.LocalSerial;
            var list = kv.Value;
            for (var i = 0; i < list.Count; i++) {
                var piece = list[i];
                if (piece.X != wx || piece.Y != wy) continue;
                dest.Add((piece.Graphic, piece.Z, drop));
            }
        }
    }

    static void CopyPieces(int wx, int wy, List<(ushort graphic, sbyte z)> dest, bool drawn) {
        var hide = drawn ? UIManager.GetGump<HouseCustomizationGump>() : null;
        foreach (var kv in _pieces) {
            if (hide != null && kv.Key != hide.LocalSerial) continue;
            var list = kv.Value;
            for (var i = 0; i < list.Count; i++) {
                var piece = list[i];
                if (piece.X != wx || piece.Y != wy) continue;
                dest.Add((piece.Graphic, piece.Z));
            }
        }
    }

    /// <summary>ClassicUO House.Generate sets each custom piece hue from the foundation item.</summary>
    public static void RecopyHue(uint serial) {
        if (!_pieces.TryGetValue(serial, out var list)) return;
        var mobiles = new List<UOMobileState>();
        var items = new List<UOItemState>();
        UOLoginNet.CopyActors(mobiles, items);
        ushort hue = 0;
        var found = false;
        for (var i = 0; i < items.Count; i++) {
            if (items[i].Serial != serial) continue;
            hue = items[i].Hue;
            found = true;
            break;
        }
        if (!found) return;
        for (var i = 0; i < list.Count; i++) {
            var piece = list[i];
            list[i] = new Piece(piece.Graphic, piece.X, piece.Y, piece.Z, hue);
        }
    }

    /// <summary>Appends piece hues on this cell in the same order CopyDrawnPieces appends graphics. Does not clear dest.</summary>
    public static void CopyPieceHues(int wx, int wy, List<ushort> dest) {
        var hide = UIManager.GetGump<HouseCustomizationGump>();
        foreach (var kv in _pieces) {
            if (hide != null && kv.Key != hide.LocalSerial) continue;
            var list = kv.Value;
            for (var i = 0; i < list.Count; i++) {
                var piece = list[i];
                if (piece.X != wx || piece.Y != wy) continue;
                dest.Add(piece.Hue);
            }
        }
    }

    /// <summary>Appends the foundation serial on this cell in the same order CopyDrawnPieces appends graphics. Does not clear dest.</summary>
    public static void CopyDrawnPieceSerials(int wx, int wy, List<uint> dest) {
        var hide = UIManager.GetGump<HouseCustomizationGump>();
        foreach (var kv in _pieces) {
            if (hide != null && kv.Key != hide.LocalSerial) continue;
            var list = kv.Value;
            for (var i = 0; i < list.Count; i++) {
                var piece = list[i];
                if (piece.X != wx || piece.Y != wy) continue;
                dest.Add(kv.Key);
            }
        }
    }

    /// <summary>Foundation graphic stored when the multi was placed. ClassicUO Multi.IsMovable comes from that tiledata IsMultiMovable.</summary>
    public static bool TryPlacedGraphic(uint serial, out ushort graphic) => _placedGraphic.TryGetValue(serial, out graphic);

    static bool TryMode2(int planeZ, int index, int minX, int minY, int maxY, out int x, out int y) {
        int offX, offY, multiHeight;
        if (planeZ <= 0) {
            offX = minX;
            offY = minY;
            multiHeight = maxY - minY + 2;
        }
        else if (planeZ <= 4) {
            offX = minX + 1;
            offY = minY + 1;
            multiHeight = maxY - minY;
        }
        else {
            offX = minX;
            offY = minY;
            multiHeight = maxY - minY + 1;
        }
        if (multiHeight == 0) {
            x = 0;
            y = 0;
            return false;
        }
        x = (sbyte)(index / multiHeight + offX);
        y = (sbyte)(index % multiHeight + offY);
        return true;
    }

    static bool TryMultiRect(ushort graphic, out short minX, out short minY, out short maxY)
        => TryMultiRect(graphic, out minX, out minY, out _, out maxY);

    // ClassicUO MultiInfo starts at 0. Width and Height are the max tile, not a size. A positive-only multi therefore keeps minX and minY at 0.
    static bool TryMultiRect(ushort graphic, out short minX, out short minY, out short maxX, out short maxY) {
        minX = 0;
        minY = 0;
        maxX = 0;
        maxY = 0;
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return false;
        var idxPath = Path.Combine(root, "multi.idx");
        var mulPath = Path.Combine(root, "multi.mul");
        if (!File.Exists(idxPath) || !File.Exists(mulPath)) return false;
        var index = graphic >= 0x4000 ? graphic & 0x3FFF : graphic;
        try {
            using var idx = new FileStream(idxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var at = (long)index * 12;
            if (at < 0 || at + 12 > idx.Length) return false;
            var hdr = new byte[12];
            idx.Position = at;
            if (idx.Read(hdr, 0, 12) < 12) return false;
            var offset = BitConverter.ToInt32(hdr, 0);
            var length = BitConverter.ToInt32(hdr, 4);
            if (offset < 0 || length <= 0) return false;
            using var mul = new FileStream(mulPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if ((long)offset + length > mul.Length) return false;
            var buf = new byte[length];
            mul.Position = offset;
            if (mul.Read(buf, 0, length) < length) return false;
            var ver = UltimaOnline.Current?.Version ?? default;
            var size = ver >= ClientVersion.CV_7090 ? 16 : 12;
            if (length < size) return false;
            var count = length / size;
            for (var i = 0; i < count; i++) {
                var o = i * size;
                var x = BitConverter.ToInt16(buf, o + 2);
                var y = BitConverter.ToInt16(buf, o + 4);
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            return count > 0;
        }
        catch { return false; }
    }

    // ClassicUO MultiLoader mul path: IsVisible = Flags != 0. The 7.0.9 tail is skipped. MultiCollection.uop stays out.
    static bool ReadMultiBlocks(ushort graphic, List<(ushort id, short x, short y, short z, bool visible)> blocks) {
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return false;
        var idxPath = Path.Combine(root, "multi.idx");
        var mulPath = Path.Combine(root, "multi.mul");
        if (!File.Exists(idxPath) || !File.Exists(mulPath)) return false;
        var index = graphic >= 0x4000 ? graphic & 0x3FFF : graphic;
        try {
            using var idx = new FileStream(idxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var at = (long)index * 12;
            if (at < 0 || at + 12 > idx.Length) return false;
            var hdr = new byte[12];
            idx.Position = at;
            if (idx.Read(hdr, 0, 12) < 12) return false;
            var offset = BitConverter.ToInt32(hdr, 0);
            var length = BitConverter.ToInt32(hdr, 4);
            if (offset < 0 || length <= 0) return false;
            using var mul = new FileStream(mulPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if ((long)offset + length > mul.Length) return false;
            var buf = new byte[length];
            mul.Position = offset;
            if (mul.Read(buf, 0, length) < length) return false;
            var ver = UltimaOnline.Current?.Version ?? default;
            var size = ver >= ClientVersion.CV_7090 ? 16 : 12;
            if (length < size) return false;
            var count = length / size;
            for (var i = 0; i < count; i++) {
                var o = i * size;
                var id = BitConverter.ToUInt16(buf, o);
                var x = BitConverter.ToInt16(buf, o + 2);
                var y = BitConverter.ToInt16(buf, o + 4);
                var z = BitConverter.ToInt16(buf, o + 6);
                var visible = BitConverter.ToUInt32(buf, o + 8) != 0;
                blocks.Add((id, x, y, z, visible));
            }
            return blocks.Count > 0;
        }
        catch { return false; }
    }
}
