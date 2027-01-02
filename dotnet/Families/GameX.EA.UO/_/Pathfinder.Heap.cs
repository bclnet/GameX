// SPDX-License-Identifier: BSD-2-Clause
// Parked GameX heap A*. Live UO pathfinding is ClassicUO WalkTo/ProcessAutoWalk in Pathfinder.cs.
// Keep this for a later generic finder plus a UO adapter. This folder is Compile Remove.

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using GameX.EA.Structs.UO;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace GameX.EA.UO;

/// <summary>Parked heap A*. Not compiled. Generic pathfinding can lift this.</summary>
public sealed class HeapPathfinder {
    const int MaxNodes = 10000;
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
    readonly List<FlyObj> _flyList = new List<FlyObj>();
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
        if (!CanStand(nx, ny, z, out nz, dir)) return false;
        if ((dir & 1) == 0) return true;
        var a = (dir + 7) & 7;
        var b = (dir + 1) & 7;
        return CanStand(x + DX[a], y + DY[a], z, out _, a) && CanStand(x + DX[b], y + DY[b], z, out _, b);
    }

    bool CanStand(int x, int y, int fromZ, out int z, int direction = 0) {
        z = fromZ;
        if (_world != null && _world.CustomHouseManager != null) {
            var house = _world.CustomHouseManager;
            if (x < house.StartPos.X || x >= house.StartPos.X + house.EndPos.X || y < house.StartPos.Y || y >= house.StartPos.Y + house.EndPos.Y) return false;
        }
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null) return false;
        if (!MapPatches.TryLand(x, y, out _, out _) && !assets.TryLandTile(x, y, out _, out _)) return false;
        LoadFlags(assets);
        var body = UOLoginNet.PlayerBody;
        var deadOrGm = body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x2B6 || body == 0x02B7 || UOLoginNet.IsDead(UOLoginNet.PlayerSerial) || body == 0x03DB;
        var ver = UltimaOnline.Current?.Version ?? default;
        var gargoyle = (ver >= ClientVersion.CV_7000 && body == 0x029A) || body == 0x029B;
        var flying = !deadOrGm && gargoyle && ver >= ClientVersion.CV_7000 && (UOLoginNet.MobileFlags(UOLoginNet.PlayerSerial) & 0x04) != 0;
        if (flying) {
            var fz = (sbyte)fromZ;
            if (!FlyingNewZ(assets, x, y, ref fz, direction)) return false;
            z = fz;
            return true;
        }
        var standZ = (sbyte)fromZ;
        if (!WalkerManager.Live.CalculateNewZ(x, y, ref standZ, direction)) return false;
        z = standZ;
        return true;
    }

    const uint PofImpassable = 0x00000001;
    const uint PofSurface = 0x00000002;
    const uint PofBridge = 0x00000004;
    const uint PofNoDiagonal = 0x00000008;

    /// <summary>ClassicUO CalculateNewZ flying arm. Dead/GM already returned to WalkerManager.CalculateNewZ.</summary>
    bool FlyingNewZ(Assets assets, int x, int y, ref sbyte z, int direction) {
        int minZ = -128;
        int maxZ = z;
        FlyingMinMaxZ(assets, ref minZ, ref maxZ, x, y, z, direction);
        if (_world != null && _world.CustomHouseManager != null) {
            var house = _world.CustomHouseManager;
            if (x < house.StartPos.X || x >= house.StartPos.X + house.EndPos.X || y < house.StartPos.Y || y >= house.StartPos.Y + house.EndPos.Y)
                return false;
        }
        if (!FlyingItemList(assets, x, y) || _flyList.Count == 0)
            return false;
        _flyList.Sort();
        _flyList.Add(new FlyObj(PofImpassable, 128, 128, 128));
        int resultZ = -128;
        if (z < minZ)
            z = (sbyte)minZ;
        int currentTempObjZ = 1000000;
        int currentZ = -128;
        for (int i = 0; i < _flyList.Count; i++) {
            var obj = _flyList[i];
            if ((obj.Flags & PofNoDiagonal) != 0) {
                int objAverageZ = obj.AverageZ;
                int delta = Math.Abs(objAverageZ - z);
                if (delta <= 25) {
                    resultZ = objAverageZ != -128 ? objAverageZ : currentZ;
                    break;
                }
            }
            if ((obj.Flags & PofImpassable) != 0) {
                int objZ = obj.Z;
                if (objZ - minZ >= 16) {
                    for (int j = i - 1; j >= 0; j--) {
                        var tempObj = _flyList[j];
                        if ((tempObj.Flags & (PofSurface | PofBridge)) != 0) {
                            int tempAverageZ = tempObj.AverageZ;
                            if (tempAverageZ >= currentZ && objZ - tempAverageZ >= 16 && (tempAverageZ <= maxZ && (tempObj.Flags & PofSurface) != 0 || (tempObj.Flags & PofBridge) != 0 && tempObj.Z <= maxZ)) {
                                int delta = Math.Abs(z - tempAverageZ);
                                if (delta < currentTempObjZ) {
                                    currentTempObjZ = delta;
                                    resultZ = tempAverageZ;
                                }
                            }
                        }
                    }
                }
                int averageZ = obj.AverageZ;
                if (minZ < averageZ)
                    minZ = averageZ;
                if (currentZ < averageZ)
                    currentZ = averageZ;
            }
        }
        if (resultZ == -128)
            return false;
        z = (sbyte)resultZ;
        return true;
    }

    void FlyingMinMaxZ(Assets assets, ref int minZ, ref int maxZ, int newX, int newY, int currentZ, int newDirection) {
        minZ = -128;
        maxZ = currentZ;
        newDirection &= 7;
        int direction = newDirection ^ 4;
        newX += DX[direction];
        newY += DY[direction];
        if (!FlyingItemList(assets, newX, newY) || _flyList.Count == 0)
            return;
        for (var i = 0; i < _flyList.Count; i++) {
            var obj = _flyList[i];
            int averageZ = obj.AverageZ;
            if (obj.Land && averageZ <= currentZ && obj.Stretched) {
                int avgZ = LandWalkZ(assets, obj.TileX, obj.TileY, newDirection);
                if (minZ < avgZ)
                    minZ = avgZ;
                if (maxZ < avgZ)
                    maxZ = avgZ;
            }
            else {
                if ((obj.Flags & PofImpassable) != 0 && averageZ <= currentZ && minZ < averageZ)
                    minZ = averageZ;
                if ((obj.Flags & PofBridge) != 0 && currentZ == averageZ) {
                    int z = obj.Z;
                    int height = z + obj.Height;
                    if (maxZ < height)
                        maxZ = height;
                    if (minZ > z)
                        minZ = z;
                }
            }
        }
        maxZ += 2;
    }

    bool FlyingItemList(Assets assets, int x, int y) {
        _flyList.Clear();
        if (!TryLandCell(assets, x, y, out ushort tile, out sbyte landZ))
            return false;
        var original = tile;
        tile = SeasonManager.GetLandSeasonGraphic(SeasonManager.Season, tile);
        var land = LandRow(tile);
        if (!(_world != null && _world.CustomHouseManager != null && landZ < UOLoginNet.PlayerZ) && (tile < 0x01AE && tile != 2 || tile > 0x01B5 && tile != 0x01DB)) {
            uint flags = PofImpassable;
            if (!land.IsImpassible)
                flags = PofImpassable | PofSurface | PofBridge;
            if ((land.Flags & TileFlag.NoDiagonal) != 0)
                flags |= PofNoDiagonal;
            LandMinAvg(assets, x, y, landZ, original, land, out int landMinZ, out int landAverageZ, out bool stretched);
            _flyList.Add(new FlyObj(flags, landMinZ, landAverageZ, landAverageZ - landMinZ, true, stretched, x, y));
        }
        var stamBelowMax = UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var stam) && stam.Stam < stam.StamMax;
        var body = UOLoginNet.PlayerBody;
        var deadOrGm = body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x2B6 || body == 0x02B7 || UOLoginNet.IsDead(UOLoginNet.PlayerSerial) || body == 0x03DB;
        var ignoreGameCharacters = UOSettings.GetBool("IgnoreStaminaCheck", false) || deadOrGm || (UOLoginNet.MobileFlags(UOLoginNet.PlayerSerial) & 0x10) != 0 || !(stamBelowMax && UOLoginNet.MapIndex == 0);
        _statics.Clear();
        if (!MapPatches.CopyPathStatics(x, y, _statics)) assets.CopyStatics(x, y, _statics);
        for (var i = 0; i < _statics.Count; i++) {
            var (graphic, sz) = _statics[i];
            if (graphic == 0 || graphic == 0xFFFF) continue;
            if (_world != null && _world.CustomHouseManager != null && sz < UOLoginNet.PlayerZ) continue;
            graphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, graphic);
            AddFlyStatic(graphic, graphic, sz, false);
        }
        _pieces.Clear();
        HouseManager.CopyWalkPieces(x, y, _pieces);
        for (var i = 0; i < _pieces.Count; i++) {
            var (graphic, sz, drop) = _pieces[i];
            if (graphic == 0 || graphic == 0xFFFF) continue;
            if (_world != null && _world.CustomHouseManager != null && sz < UOLoginNet.PlayerZ) continue;
            graphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, graphic);
            AddFlyStatic(graphic, graphic, sz, drop);
        }
        if (_world != null) {
            foreach (var entry in _world.Items) {
                if (entry.Value is not Item it || !it.OnGround || it.X != x || it.Y != y) continue;
                if (_world.CustomHouseManager != null && it.Z < UOLoginNet.PlayerZ) continue;
                var graphicHelper = (ushort)(it.Graphic & 0x7FFF);
                if (!TryItem(graphicHelper, out var data)) continue;
                if (UOLoginNet.IsMulti(it.Serial)) continue;
                var dropFlags = false;
                if (UOSettings.GetBool("SmoothDoors", false) && data.IsDoor)
                    dropFlags = true;
                else
                    dropFlags = graphicHelper >= 0x3946 && graphicHelper <= 0x3964 || graphicHelper == 0x0082;
                AddFlyStatic(graphicHelper, graphicHelper, (sbyte)it.Z, dropFlags);
            }
            if (!ignoreGameCharacters) {
                var self = UOLoginNet.PlayerSerial;
                foreach (var entry in _world.Mobiles) {
                    if (entry.Value is not Mobile m || m.Serial == self || m.X != x || m.Y != y) continue;
                    if (_world.CustomHouseManager != null && m.Z < UOLoginNet.PlayerZ) continue;
                    if (MobileDead(m) || (UOLoginNet.MobileFlags(m.Serial) & 0x10) != 0) continue;
                    _flyList.Add(new FlyObj(PofImpassable, m.Z, m.Z + 16, 16));
                }
            }
        }
        return _flyList.Count != 0;
    }

    void AddFlyStatic(ushort graphic, ushort graphicHelper, sbyte objZ, bool dropFlags) {
        if (!TryItem(graphic, out var itemdata)) return;
        uint flags = 0;
        if (itemdata.IsImpassable || itemdata.IsSurface)
            flags = PofImpassable;
        if (!itemdata.IsImpassable) {
            if (itemdata.IsSurface)
                flags |= PofSurface;
            if (itemdata.IsBridge)
                flags |= PofBridge;
        }
        if (dropFlags)
            flags &= 0xFFFFFFFE;
        if ((itemdata.Flags & TileFlag.NoDiagonal) != 0)
            flags |= PofNoDiagonal;
        if (flags == 0) return;
        int staticHeight = itemdata.Height;
        int staticAverageZ = staticHeight;
        if (itemdata.IsBridge)
            staticAverageZ /= 2;
        _flyList.Add(new FlyObj(flags, objZ, staticAverageZ + objZ, staticHeight));
    }

    static bool TryLandCell(Assets assets, int x, int y, out ushort tile, out sbyte z) {
        if (MapPatches.TryLand(x, y, out tile, out z)) return true;
        return assets.TryLandTile(x, y, out tile, out z);
    }

    static sbyte LandZAt(Assets assets, int x, int y) =>
        TryLandCell(assets, x, y, out _, out var z) ? z : (sbyte)-125;

    static bool LandUneven(sbyte tile, sbyte top, sbyte right, sbyte bottom, sbyte left) =>
        !(tile == top && tile == right && tile == bottom && tile == left);

    static bool LandStretched(Assets assets, int x, int y, sbyte z) {
        sbyte zRight = LandZAt(assets, x + 1, y);
        sbyte zLeft = LandZAt(assets, x, y + 1);
        sbyte zBottom = LandZAt(assets, x + 1, y + 1);
        sbyte t10 = LandZAt(assets, x, y - 1);
        sbyte t20 = LandZAt(assets, x + 1, y - 1);
        sbyte t01 = LandZAt(assets, x - 1, y);
        sbyte t31 = LandZAt(assets, x + 2, y);
        sbyte t02 = LandZAt(assets, x - 1, y + 1);
        sbyte t32 = LandZAt(assets, x + 2, y + 1);
        sbyte t13 = LandZAt(assets, x, y + 2);
        sbyte t23 = LandZAt(assets, x + 1, y + 2);
        return LandUneven(z, t10, zRight, zLeft, t01)
            || LandUneven(zRight, t20, t31, zBottom, z)
            || LandUneven(zBottom, zRight, t32, t23, zLeft)
            || LandUneven(zLeft, z, zBottom, t13, t02);
    }

    void LandMinAvg(Assets assets, int x, int y, sbyte z, ushort original, Binary_TileData.LandData land, out int minZ, out int averageZ, out bool stretched) {
        // ClassicUO Land.Create wet flag is the original graphic. ApplyStretch then reads the season TexID.
        if (WorldGump.LandCreatedWet(original) || !WorldGump.LandTexmapValid(land.TextureID)) {
            stretched = false;
            minZ = z;
            averageZ = z;
            return;
        }
        sbyte zTop = z;
        sbyte zRight = LandZAt(assets, x + 1, y);
        sbyte zLeft = LandZAt(assets, x, y + 1);
        sbyte zBottom = LandZAt(assets, x + 1, y + 1);
        averageZ = Math.Abs(zTop - zBottom) <= Math.Abs(zLeft - zRight) ? (zTop + zBottom) >> 1 : (zLeft + zRight) >> 1;
        minZ = Math.Min(zTop, Math.Min(zRight, Math.Min(zLeft, zBottom)));
        stretched = LandStretched(assets, x, y, z);
    }

    int LandWalkZ(Assets assets, int x, int y, int direction) {
        if (!TryLandCell(assets, x, y, out ushort tile, out sbyte z)) return 0;
        var original = tile;
        tile = SeasonManager.GetLandSeasonGraphic(SeasonManager.Season, tile);
        var land = LandRow(tile);
        LandMinAvg(assets, x, y, z, original, land, out _, out _, out bool stretched);
        if (!stretched) return z;
        int DirZ(int d) => d switch {
            1 => LandZAt(assets, x + 1, y),
            2 => LandZAt(assets, x + 1, y + 1),
            3 => LandZAt(assets, x, y + 1),
            _ => z
        };
        int result = DirZ(((direction >> 1) + 1) & 3);
        if ((direction & 1) != 0) return result;
        return (result + DirZ(direction >> 1)) >> 1;
    }

    Binary_TileData.LandData LandRow(ushort tile) {
        if (_land != null && tile < _land.Length) return _land[tile];
        return default;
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

    static bool MobileDead(Mobile m) {
        var body = m.Body;
        return body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x2B6 || body == 0x02B7 || UOLoginNet.IsDead(m.Serial);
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

    struct FlyObj : IComparable<FlyObj> {
        public FlyObj(uint flags, int z, int avgZ, int h, bool land = false, bool stretched = false, int tileX = 0, int tileY = 0) {
            Flags = flags;
            Z = z;
            AverageZ = avgZ;
            Height = h;
            Land = land;
            Stretched = stretched;
            TileX = tileX;
            TileY = tileY;
        }

        public uint Flags { get; }
        public int Z { get; }
        public int AverageZ { get; }
        public int Height { get; }
        public bool Land { get; }
        public bool Stretched { get; }
        public int TileX { get; }
        public int TileY { get; }

        public int CompareTo(FlyObj other) {
            int comparision = Z - other.Z;
            if (comparision == 0)
                comparision = Height - other.Height;
            return comparision;
        }
    }
}
