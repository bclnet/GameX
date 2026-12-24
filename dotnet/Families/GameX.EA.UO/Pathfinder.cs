// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace GameX.EA.UO;

/// <summary>ClassicUO A* from the player tile. Each step's Z is UOLoginNet.StepHeight.</summary>
public sealed class Pathfinder {
    const int MaxNodes = 10000;
    const int Body = 16;
    const int RunDistance = 14;
    static readonly int[] DX = { 0, 1, 1, 1, 0, -1, -1, -1 };
    static readonly int[] DY = { -1, -1, 0, 1, 1, 1, 0, -1 };
    static readonly FieldInfo TileField = typeof(Assets).GetField("_tile", BindingFlags.Instance | BindingFlags.NonPublic);

    readonly World _world;
    readonly List<Node> _nodes = new List<Node>();
    readonly List<int> _heap = new List<int>();
    readonly List<int> _chain = new List<int>();
    readonly Dictionary<(int x, int y, int z), int> _best = new Dictionary<(int, int, int), int>();
    readonly HashSet<(int x, int y, int z)> _closed = new HashSet<(int, int, int)>();
    readonly List<Step> _steps = new List<Step>();
    readonly List<(ushort graphic, sbyte z)> _statics = new List<(ushort, sbyte)>(8);
    readonly List<(ushort graphic, sbyte z, bool drop)> _pieces = new List<(ushort, sbyte, bool)>(8);
    readonly List<UOEquipState> _equip = new List<UOEquipState>();
    Binary_TileData.ItemData[] _items;
    Binary_TileData.LandData[] _land;
    bool _flagsMiss;
    int _fromX, _fromY, _at, _armX, _armY, _armFacing;
    bool _run, _armed;

    public Pathfinder(World world) => _world = world;

    public bool Active { get; private set; }

    /// <summary>Drops the path.</summary>
    public void Stop() {
        _steps.Clear();
        _at = 0;
        _run = false;
        _armed = false;
        Active = false;
    }

    /// <summary>
    /// Path from the player tile to x,y. A blocked goal stops on a neighbor.
    /// False when the player is already close enough, or no route exists.
    /// </summary>
    public bool Build(int x, int y, int z) => Build(x, y, z, 0);

    /// <summary>
    /// Path from the player tile to x,y, stopping within distance tiles.
    /// Distance 0 on a blocked goal becomes 1, matching ClassicUO WalkTo.
    /// False when the player is already close enough, or no route exists.
    /// </summary>
    public bool Build(int x, int y, int z, int distance) {
        Stop();
        if ((UOLoginNet.MobileFlags(UOLoginNet.PlayerSerial) & 0x01) != 0) return false;
        var px = UOLoginNet.PlayerX;
        var py = UOLoginNet.PlayerY;
        var pz = UOLoginNet.PlayerZ;
        if (distance == 0 && !CanStand(x, y, z, out _)) distance = 1;
        if (Cheb(px, py, x, y) <= distance) return false;
        _run = Cheb(px, py, x, y) > RunDistance;
        if (!Search(px, py, pz, x, y, distance)) return false;
        _fromX = px;
        _fromY = py;
        _at = 0;
        Active = _steps.Count > 0;
        return Active;
    }

    /// <summary>
    /// Next direction, with the run bit when the original goal is more than 14 tiles away.
    /// False while the last send has not turned or stepped, so the walk queue cannot pass a corner.
    /// </summary>
    public bool Issue(out byte direction) {
        direction = 0;
        if (!Active) return false;
        var px = UOLoginNet.PlayerX;
        var py = UOLoginNet.PlayerY;
        var facing = UOLoginNet.PlayerDirection & 7;
        while (_at < _steps.Count && _steps[_at].X == px && _steps[_at].Y == py) {
            _fromX = px;
            _fromY = py;
            _at++;
            _armed = false;
        }
        if (_at >= _steps.Count) {
            Stop();
            return false;
        }
        if (px != _fromX || py != _fromY) {
            Stop();
            return false;
        }
        if (_armed && _armX == px && _armY == py && _armFacing == facing) return false;
        direction = _steps[_at].Dir;
        if (_run) direction |= 0x80;
        _armed = true;
        _armX = px;
        _armY = py;
        _armFacing = facing;
        return true;
    }

    bool Search(int px, int py, int pz, int gx, int gy, int distance) {
        _nodes.Clear();
        _heap.Clear();
        _best.Clear();
        _closed.Clear();
        _steps.Clear();
        _nodes.Add(new Node { X = px, Y = py, Z = pz, F = GoalCost(px, py, gx, gy, distance), Parent = -1 });
        _best[(px, py, pz)] = 0;
        HeapPush(0);
        while (_heap.Count > 0) {
            var i = HeapPop();
            var node = _nodes[i];
            var key = (node.X, node.Y, node.Z);
            if (!_best.TryGetValue(key, out var known) || known != node.G) continue;
            if (!_closed.Add(key)) continue;
            if (i > 0 && Cheb(node.X, node.Y, gx, gy) <= distance) {
                Reconstruct(i);
                return _steps.Count > 0;
            }
            for (var dir = 0; dir < 8; dir++) {
                if (!CanStep(node.X, node.Y, node.Z, dir, out var nx, out var ny, out var nz)) continue;
                var nkey = (nx, ny, nz);
                if (_closed.Contains(nkey)) continue;
                var ng = node.G + ((dir & 1) == 0 ? 1 : 2);
                if (_best.TryGetValue(nkey, out var old) && old <= ng) continue;
                if (_nodes.Count >= MaxNodes) return false;
                _best[nkey] = ng;
                var ni = _nodes.Count;
                _nodes.Add(new Node {
                    X = nx,
                    Y = ny,
                    Z = nz,
                    G = ng,
                    F = ng + GoalCost(nx, ny, gx, gy, distance),
                    Parent = i,
                    Dir = (byte)dir,
                });
                HeapPush(ni);
            }
        }
        return false;
    }

    void Reconstruct(int goal) {
        _chain.Clear();
        for (var cursor = goal; cursor > 0 && _chain.Count < MaxNodes; cursor = _nodes[cursor].Parent)
            _chain.Add(cursor);
        _steps.Clear();
        for (var i = _chain.Count - 1; i >= 0; i--) {
            var n = _nodes[_chain[i]];
            _steps.Add(new Step { X = n.X, Y = n.Y, Dir = n.Dir });
        }
    }

    bool CanStep(int x, int y, int z, int dir, out int nx, out int ny, out int nz) {
        nx = x + DX[dir];
        ny = y + DY[dir];
        if (!CanStand(nx, ny, z, out nz)) return false;
        if ((dir & 1) == 0) return true;
        var a = (dir + 7) & 7;
        var b = (dir + 1) & 7;
        return CanStand(x + DX[a], y + DY[a], z, out _) && CanStand(x + DX[b], y + DY[b], z, out _);
    }

    bool CanStand(int x, int y, int fromZ, out int z) {
        z = fromZ;
        if (_world != null && _world.CustomHouseManager != null) {
            var house = _world.CustomHouseManager;
            if (x < house.StartPos.X || x >= house.StartPos.X + house.EndPos.X || y < house.StartPos.Y || y >= house.StartPos.Y + house.EndPos.Y) return false;
        }
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null) return false;
        if (!MapPatches.TryLand(x, y, out ushort tile, out sbyte landZ) && !assets.TryLandTile(x, y, out tile, out landZ)) return false;
        // ClassicUO Land.Graphic is the season graphic. Chunk.Load never adds static Color 0 or 0xFFFF.
        tile = SeasonManager.GetLandSeasonGraphic(SeasonManager.Season, tile);
        var step = UOLoginNet.StepHeight;
        if (step != null) z = step(x, y, fromZ);
        LoadFlags(assets);
        var body = UOLoginNet.PlayerBody;
        var isGM = body == 0x03DB;
        var deadOrGm = body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x2B6 || body == 0x02B7 || UOLoginNet.IsDead(UOLoginNet.PlayerSerial) || isGM;
        var onSeaHorse = !deadOrGm && OnSeaHorse();
        var landAdded = !(_world != null && _world.CustomHouseManager != null && landZ < UOLoginNet.PlayerZ) && (tile < 0x01AE && tile != 2 || tile > 0x01B5 && tile != 0x01DB);
        var floor = false;
        _statics.Clear();
        if (!MapPatches.CopyPathStatics(x, y, _statics)) assets.CopyStatics(x, y, _statics);
        for (var i = 0; i < _statics.Count; i++) {
            var (graphic, sz) = _statics[i];
            if (graphic == 0 || graphic == 0xFFFF) continue;
            if (_world != null && _world.CustomHouseManager != null && sz < UOLoginNet.PlayerZ) continue;
            graphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, graphic);
            if (!TryItem(graphic, out var data)) continue;
            if (onSeaHorse) {
                if (!data.IsWet) continue;
                if (sz + data.Height == z) floor = true;
                continue;
            }
            if (OnFloor(data, sz, z)) floor = true;
            var dropFlags = false;
            if (deadOrGm) {
                if (graphic <= 0x0846) {
                    if (!(graphic != 0x0846 && graphic != 0x0692 && (graphic <= 0x06F4 || graphic > 0x06F6))) dropFlags = true;
                } else if (graphic == 0x0873) dropFlags = true;
            }
            if (!dropFlags && Blocks(data, sz, z)) return false;
        }
        _pieces.Clear();
        HouseManager.CopyWalkPieces(x, y, _pieces);
        for (var i = 0; i < _pieces.Count; i++) {
            var (graphic, sz, drop) = _pieces[i];
            if (graphic == 0 || graphic == 0xFFFF) continue;
            if (_world != null && _world.CustomHouseManager != null && sz < UOLoginNet.PlayerZ) continue;
            graphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, graphic);
            if (!TryItem(graphic, out var data)) continue;
            if (onSeaHorse) {
                if (!data.IsWet) continue;
                if (sz + data.Height == z) floor = true;
                continue;
            }
            if (OnFloor(data, sz, z)) floor = true;
            var dropFlags = drop;
            if (deadOrGm) {
                if (graphic <= 0x0846) {
                    if (!(graphic != 0x0846 && graphic != 0x0692 && (graphic <= 0x06F4 || graphic > 0x06F6))) dropFlags = true;
                } else if (graphic == 0x0873) dropFlags = true;
            }
            if (!dropFlags && Blocks(data, sz, z)) return false;
        }
        if (_world != null) {
            foreach (var entry in _world.Items) {
                if (entry.Value is not Item it || !it.OnGround || it.X != x || it.Y != y) continue;
                if (_world.CustomHouseManager != null && it.Z < UOLoginNet.PlayerZ) continue;
                var graphicHelper = (ushort)(it.Graphic & 0x7FFF);
                if (!TryItem(graphicHelper, out var data)) continue;
                if (onSeaHorse) {
                    if (!data.IsWet) continue;
                    if (it.Z + data.Height == z) floor = true;
                    continue;
                }
                if (OnFloor(data, it.Z, z)) floor = true;
                var dropFlags = false;
                if (it.Graphic < 0x4000 && !UOLoginNet.IsMulti(it.Serial)) {
                    var isLocked = (UOLoginNet.ItemFlags(it.Serial) & 0x20) == 0 && data.Weight > 90;
                    if (deadOrGm && (data.IsDoor || data.Weight <= 0x5A || isGM && !isLocked)) dropFlags = true;
                    else if (UOSettings.GetBool("SmoothDoors", false) && data.IsDoor) dropFlags = true;
                    else dropFlags = graphicHelper >= 0x3946 && graphicHelper <= 0x3964 || graphicHelper == 0x0082;
                }
                if (deadOrGm) {
                    if (graphicHelper <= 0x0846) {
                        if (!(graphicHelper != 0x0846 && graphicHelper != 0x0692 && (graphicHelper <= 0x06F4 || graphicHelper > 0x06F6))) dropFlags = true;
                    } else if (graphicHelper == 0x0873) dropFlags = true;
                }
                if (!dropFlags && Blocks(data, it.Z, z)) return false;
            }
            if (!floor && !(landAdded && !LandImpassable(tile, onSeaHorse))) return false;
            var stamBelowMax = UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var stam) && stam.Stam < stam.StamMax;
            var ignoreGameCharacters = deadOrGm || (UOLoginNet.MobileFlags(UOLoginNet.PlayerSerial) & 0x10) != 0 || !(stamBelowMax && UOLoginNet.MapIndex == 0);
            if (!ignoreGameCharacters) {
                var self = UOLoginNet.PlayerSerial;
                foreach (var entry in _world.Mobiles) {
                    if (entry.Value is not Mobile m || m.Serial == self || m.X != x || m.Y != y) continue;
                    if (_world.CustomHouseManager != null && m.Z < UOLoginNet.PlayerZ) continue;
                    if (MobileDead(m) || (UOLoginNet.MobileFlags(m.Serial) & 0x10) != 0) continue;
                    if (Hits(m.Z, Body, z)) return false;
                }
            }
        }
        return true;
    }

    static bool OnFloor(Binary_TileData.ItemData data, int objZ, int feet) =>
        (data.IsSurface || data.IsBridge) && objZ + data.Height == feet;

    static bool Blocks(Binary_TileData.ItemData data, int objZ, int feet) {
        if (!data.IsImpassable && !data.IsSurface) return false;
        if (OnFloor(data, objZ, feet)) return false;
        return Hits(objZ, data.Height, feet);
    }

    static bool Hits(int objZ, int height, int feet) {
        if (height <= 0) return objZ >= feet && objZ < feet + Body;
        return objZ < feet + Body && objZ + height > feet;
    }

    // StepZ reads this private field. There is no public flag API.
    void LoadFlags(Assets assets) {
        if (_items != null || assets == null || _flagsMiss) return;
        if (TileField?.GetValue(assets) is not Binary_TileData tile || tile.ItemDatas == null) {
            _flagsMiss = true;
            return;
        }
        _items = tile.ItemDatas;
        _land = tile.LandDatas;
    }

    bool TryItem(ushort graphic, out Binary_TileData.ItemData data) {
        if (_items != null && graphic < _items.Length) {
            data = _items[graphic];
            return true;
        }
        data = default;
        return false;
    }

    bool OnSeaHorse() {
        UOLoginNet.CopyEquip(UOLoginNet.PlayerSerial, _equip);
        for (var i = 0; i < _equip.Count; i++)
            if (_equip[i].Layer == 0x19 && _equip[i].Graphic == 0x3EB3) return true;
        return false;
    }

    static bool MobileDead(Mobile m) {
        var body = m.Body;
        return body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x2B6 || body == 0x02B7 || UOLoginNet.IsDead(m.Serial);
    }

    bool LandImpassable(ushort tile, bool onSeaHorse) {
        if (_land == null || tile >= _land.Length) return false;
        if (onSeaHorse) return !_land[tile].IsWet;
        return _land[tile].IsImpassible;
    }

    void HeapPush(int index) {
        _heap.Add(index);
        var i = _heap.Count - 1;
        while (i > 0) {
            var parent = (i - 1) >> 1;
            if (_nodes[_heap[parent]].F <= _nodes[_heap[i]].F) break;
            var swap = _heap[parent];
            _heap[parent] = _heap[i];
            _heap[i] = swap;
            i = parent;
        }
    }

    int HeapPop() {
        var top = _heap[0];
        var last = _heap[_heap.Count - 1];
        _heap.RemoveAt(_heap.Count - 1);
        if (_heap.Count == 0) return top;
        _heap[0] = last;
        var i = 0;
        while (true) {
            var left = (i << 1) + 1;
            var right = left + 1;
            var small = i;
            if (left < _heap.Count && _nodes[_heap[left]].F < _nodes[_heap[small]].F) small = left;
            if (right < _heap.Count && _nodes[_heap[right]].F < _nodes[_heap[small]].F) small = right;
            if (small == i) break;
            var swap = _heap[small];
            _heap[small] = _heap[i];
            _heap[i] = swap;
            i = small;
        }
        return top;
    }

    static int Cheb(int x, int y, int gx, int gy) {
        var dx = x - gx;
        var dy = y - gy;
        if (dx < 0) dx = -dx;
        if (dy < 0) dy = -dy;
        return dx > dy ? dx : dy;
    }

    static int GoalCost(int x, int y, int gx, int gy, int distance) {
        var left = Cheb(x, y, gx, gy) - distance;
        return left > 0 ? left : 0;
    }

    struct Node {
        public int X, Y, Z, G, F, Parent;
        public byte Dir;
    }

    struct Step {
        public int X, Y;
        public byte Dir;
    }
}
