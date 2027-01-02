// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using GameX.EA.Structs.UO;
using System;

namespace GameX.EA.UO;

/// <summary>ClassicUO Pathfinder. Stand checks are WalkerManager.CalculateNewZ / CanWalk.</summary>
public sealed class Pathfinder {
    const int MaxNodes = 10000;
    static readonly sbyte[] DirOffset = { 1, -1 };

    readonly World _world;
    readonly PathNode[] _openList = new PathNode[MaxNodes];
    readonly PathNode[] _closedList = new PathNode[MaxNodes];
    readonly PathNode[] _path = new PathNode[MaxNodes];
    int _goalNode;
    bool _goalFound;
    int _activeOpenNodes, _activeCloseNodes, _pathfindDistance;
    int _pointIndex, _pathSize;
    bool _run;
    int _startX, _startY, _endX, _endY;

    public Pathfinder(World world) => _world = world;

    public bool AutoWalking { get; private set; }

    public bool Active => AutoWalking;

    public bool Build(int x, int y, int z) => WalkTo(x, y, z, 0);

    public bool Build(int x, int y, int z, int distance) => WalkTo(x, y, z, distance);

    public static void GetNewXY(byte direction, ref int x, ref int y) {
        switch (direction & 7) {
            case 0:
                y--;
                break;
            case 1:
                x++;
                y--;
                break;
            case 2:
                x++;
                break;
            case 3:
                x++;
                y++;
                break;
            case 4:
                y++;
                break;
            case 5:
                x--;
                y++;
                break;
            case 6:
                x--;
                break;
            case 7:
                x--;
                y--;
                break;
        }
    }

    public bool CanWalk(ref Direction direction, ref int x, ref int y, ref sbyte z) {
        var live = WalkerManager.Live;
        if (live == null) return false;
        int newX = x;
        int newY = y;
        sbyte newZ = z;
        byte newDirection = (byte)direction;
        GetNewXY((byte)direction, ref newX, ref newY);
        bool passed = live.CalculateNewZ(newX, newY, ref newZ, (byte)direction);
        if ((sbyte)direction % 2 != 0) {
            if (passed) {
                for (int i = 0; i < 2 && passed; i++) {
                    int testX = x;
                    int testY = y;
                    sbyte testZ = z;
                    byte testDir = (byte)(((byte)direction + DirOffset[i]) % 8);
                    GetNewXY(testDir, ref testX, ref testY);
                    passed = live.CalculateNewZ(testX, testY, ref testZ, testDir);
                }
            }
            if (!passed) {
                for (int i = 0; i < 2 && !passed; i++) {
                    newX = x;
                    newY = y;
                    newZ = z;
                    newDirection = (byte)(((byte)direction + DirOffset[i]) % 8);
                    GetNewXY(newDirection, ref newX, ref newY);
                    passed = live.CalculateNewZ(newX, newY, ref newZ, newDirection);
                }
            }
        }
        if (passed) {
            x = newX;
            y = newY;
            z = newZ;
            direction = (Direction)newDirection;
        }
        return passed;
    }

    public bool WalkTo(int x, int y, int z, int distance) {
        if (_world == null || (UOLoginNet.MobileFlags(UOLoginNet.PlayerSerial) & 0x01) != 0) return false;
        if (WalkerManager.Live == null) return false;
        if (distance == 0 && IsBlocked(x, y, z)) distance = 1;
        for (int i = 0; i < MaxNodes; i++) {
            if (_openList[i] == null) _openList[i] = new PathNode();
            _openList[i].Reset();
            if (_closedList[i] == null) _closedList[i] = new PathNode();
            _closedList[i].Reset();
        }
        _startX = UOLoginNet.PlayerX;
        _startY = UOLoginNet.PlayerY;
        _endX = x;
        _endY = y;
        _goalNode = 0;
        _goalFound = false;
        _activeOpenNodes = 0;
        _activeCloseNodes = 0;
        _pathfindDistance = distance;
        _pathSize = 0;
        StopAutoWalk();
        AutoWalking = true;
        if (FindPath(MaxNodes)) {
            _pointIndex = 1;
            ProcessAutoWalk();
        }
        else AutoWalking = false;
        return _pathSize != 0;
    }

    public void ProcessAutoWalk() {
        var live = WalkerManager.Live;
        if (live == null) return;
        if (AutoWalking && live.StepsCount < 5 && live.LastStepRequestTime <= Time.Ticks) {
            if (_pointIndex >= 0 && _pointIndex < _pathSize) {
                PathNode p = _path[_pointIndex];
                GetEndPosition(live, out _, out _, out _, out Direction dir);
                if (dir == (Direction)p.Direction) _pointIndex++;
                if (!live.Walk((Direction)p.Direction, _run)) StopAutoWalk();
            }
            else StopAutoWalk();
        }
    }

    public void Stop() => StopAutoWalk();

    public void StopAutoWalk() {
        AutoWalking = false;
        _run = false;
        _pathSize = 0;
    }

    bool IsBlocked(int x, int y, int z) {
        sbyte tempZ = (sbyte)z;
        return !WalkerManager.Live.CalculateNewZ(x, y, ref tempZ, (byte)Direction.North);
    }

    static void GetEndPosition(WalkerManager live, out int x, out int y, out sbyte z, out Direction dir) {
        if (live.Steps.Count == 0) {
            x = live.X;
            y = live.Y;
            z = live.Z;
            dir = live.Direction;
        }
        else {
            ref Step step = ref live.Steps.Back();
            x = step.X;
            y = step.Y;
            z = step.Z;
            dir = (Direction)step.Direction;
        }
    }

    int GetGoalDistCost(int x, int y) => Math.Max(Math.Abs(_endX - x), Math.Abs(_endY - y));

    bool DoesNotExistOnOpenList(int x, int y, int z) {
        for (int i = 0; i < MaxNodes; i++) {
            PathNode node = _openList[i];
            if (node.Used && node.X == x && node.Y == y && node.Z == z) return true;
        }
        return false;
    }

    bool DoesNotExistOnClosedList(int x, int y, int z) {
        for (int i = 0; i < MaxNodes; i++) {
            PathNode node = _closedList[i];
            if (node.Used && node.X == x && node.Y == y && node.Z == z) return true;
        }
        return false;
    }

    int AddNodeToList(int list, int direction, int x, int y, int z, PathNode parent, int cost) {
        if (list == 0) {
            if (!DoesNotExistOnClosedList(x, y, z)) {
                if (!DoesNotExistOnOpenList(x, y, z)) {
                    for (int i = 0; i < MaxNodes; i++) {
                        PathNode node = _openList[i];
                        if (!node.Used) {
                            node.Used = true;
                            node.Direction = direction;
                            node.X = x;
                            node.Y = y;
                            node.Z = z;
                            node.DistFromGoalCost = GetGoalDistCost(x, y);
                            node.DistFromStartCost = parent.DistFromStartCost + cost;
                            node.Cost = node.DistFromGoalCost + node.DistFromStartCost;
                            node.Parent = parent;
                            if (GetGoalDistCost(x, y) <= _pathfindDistance) {
                                _goalFound = true;
                                _goalNode = i;
                            }
                            _activeOpenNodes++;
                            return i;
                        }
                    }
                }
                else {
                    for (int i = 0; i < MaxNodes; i++) {
                        PathNode node = _openList[i];
                        if (node.Used && node.X == x && node.Y == y && node.Z == z) {
                            int startCost = parent.DistFromStartCost + cost;
                            if (node.DistFromStartCost > startCost) {
                                node.Parent = parent;
                                node.DistFromStartCost = startCost + cost;
                                node.Cost = node.DistFromGoalCost + node.DistFromStartCost;
                            }
                            return i;
                        }
                    }
                }
            }
            else return 0;
        }
        else {
            parent.Used = false;
            for (int i = 0; i < MaxNodes; i++) {
                PathNode node = _closedList[i];
                if (!node.Used) {
                    node.Used = true;
                    node.DistFromGoalCost = parent.DistFromGoalCost;
                    node.DistFromStartCost = parent.DistFromStartCost;
                    node.Cost = node.DistFromGoalCost + node.DistFromStartCost;
                    node.Direction = parent.Direction;
                    node.X = parent.X;
                    node.Y = parent.Y;
                    node.Z = parent.Z;
                    node.Parent = parent.Parent;
                    _activeOpenNodes--;
                    _activeCloseNodes++;
                    return i;
                }
            }
        }
        return -1;
    }

    bool OpenNodes(PathNode node) {
        bool found = false;
        for (int i = 0; i < 8; i++) {
            Direction direction = (Direction)i;
            int x = node.X;
            int y = node.Y;
            sbyte z = (sbyte)node.Z;
            Direction oldDirection = direction;
            if (CanWalk(ref direction, ref x, ref y, ref z)) {
                if (direction != oldDirection) continue;
                int diagonal = i % 2;
                if (diagonal != 0) {
                    Direction wantDirection = (Direction)i;
                    int wantX = node.X;
                    int wantY = node.Y;
                    GetNewXY((byte)wantDirection, ref wantX, ref wantY);
                    if (x != wantX || y != wantY) diagonal = -1;
                }
                if (diagonal >= 0 && AddNodeToList(0, (int)direction, x, y, z, node, diagonal == 0 ? 1 : 2) != -1)
                    found = true;
            }
        }
        return found;
    }

    int FindCheapestNode() {
        int cheapestCost = 9999999;
        int cheapestNode = -1;
        for (int i = 0; i < MaxNodes; i++) {
            if (_openList[i].Used && _openList[i].Cost < cheapestCost) {
                cheapestNode = i;
                cheapestCost = _openList[i].Cost;
            }
        }
        int result = -1;
        if (cheapestNode != -1)
            result = AddNodeToList(1, 0, 0, 0, 0, _openList[cheapestNode], 2);
        return result;
    }

    bool FindPath(int maxNodes) {
        int curNode = 0;
        _closedList[0].Used = true;
        _closedList[0].X = _startX;
        _closedList[0].Y = _startY;
        _closedList[0].Z = UOLoginNet.PlayerZ;
        _closedList[0].Parent = null;
        _closedList[0].DistFromGoalCost = GetGoalDistCost(_startX, _startY);
        _closedList[0].Cost = _closedList[0].DistFromGoalCost;
        if (GetGoalDistCost(_startX, _startY) > 14) _run = true;
        while (AutoWalking) {
            OpenNodes(_closedList[curNode]);
            if (_goalFound) {
                int totalNodes = 0;
                PathNode goalNode = _openList[_goalNode];
                while (goalNode.Parent != null && goalNode != goalNode.Parent) {
                    goalNode = goalNode.Parent;
                    totalNodes++;
                }
                totalNodes++;
                _pathSize = totalNodes;
                goalNode = _openList[_goalNode];
                while (totalNodes != 0) {
                    totalNodes--;
                    _path[totalNodes] = goalNode;
                    goalNode = goalNode.Parent;
                }
                break;
            }
            curNode = FindCheapestNode();
            if (curNode == -1) return false;
            if (_activeCloseNodes >= maxNodes) return false;
        }
        return true;
    }

    class PathNode {
        public int X, Y, Z, Direction, Cost, DistFromStartCost, DistFromGoalCost;
        public bool Used;
        public PathNode Parent;

        public void Reset() {
            Parent = null;
            Used = false;
            X = Y = Z = Direction = Cost = DistFromGoalCost = DistFromStartCost = 0;
        }
    }
}
