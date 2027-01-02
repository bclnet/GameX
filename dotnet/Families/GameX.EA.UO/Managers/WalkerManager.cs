// SPDX-License-Identifier: BSD-2-Clause

// UO Movement System
//
// Turns (direction changes) have no delay. The client sends a 0x02 walk request
// with the new direction and the server confirms it immediately. Both turns and
// tile movements use the same packet (0x02) and confirmation (0x22).
//
// Movement speeds (retail):
//   Walking:       400ms per tile  (2.5 tiles/sec)
//   Running:       200ms per tile  (5.0 tiles/sec)
//   Mounted walk:  200ms per tile  (5.0 tiles/sec)
//   Mounted run:   100ms per tile  (10.0 tiles/sec)
//
// The client may queue up to 5 unconfirmed walk packets (MaxStepCount).
// The Enhanced Client (EC) allows 4 queued moves including the initial turn.
// If the server falls behind on confirmations and the queue fills, the client
// must wait before sending more movement packets.
//
// Each walk request carries a sequence byte (0-255, wrapping). The server echoes
// the sequence in its 0x22 confirmation. If a confirmation arrives for an unknown
// sequence, the client triggers a resync (0x22 "bad step" path).

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using GameX.EA.Structs.UO;
using System;
using System.Collections.Generic;
using System.IO;

namespace GameX.EA.UO;

public struct StepInfo {
    public byte Direction;
    public byte OldDirection;
    public byte Sequence;
    public bool Accepted;
    public bool Running;
    public bool NoRotation;
    public long Timer;
    public ushort X, Y;
    public sbyte Z;
}

/// <summary>ClassicUO Mobile.Step. The queued tile, not the confirmed StepInfo.</summary>
public struct Step {
    public int X, Y;
    public sbyte Z;
    public byte Direction;
    public bool Run;
}

/// <summary>ClassicUO PathObject. Land stretch is stored because this walker has no Land object.</summary>
struct WalkObj : IComparable<WalkObj> {
    public WalkObj(uint flags, int z, int avgZ, int h, bool land = false, bool stretched = false, int tileX = 0, int tileY = 0) {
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

    public int CompareTo(WalkObj other) {
        int comparision = Z - other.Z;
        if (comparision == 0)
            comparision = Height - other.Height;
        return comparision;
    }
}

public enum CharacterSpeedType {
    Normal,
    FastUnmount,
    CantRun,
    FastUnmountAndCantRun
}

public sealed class FastWalkStack {
    const int MaxFastWalkStackSize = 5;
    readonly uint[] _keys = new uint[MaxFastWalkStackSize];

    public void SetValue(int index, uint value) {
        if (index >= 0 && index < MaxFastWalkStackSize)
            _keys[index] = value;
    }

    public void AddValue(uint value) {
        for (int i = 0; i < MaxFastWalkStackSize; i++) {
            if (_keys[i] == 0) {
                _keys[i] = value;
                break;
            }
        }
    }

    public uint GetValue() {
        for (int i = 0; i < MaxFastWalkStackSize; i++) {
            uint key = _keys[i];
            if (key != 0) {
                _keys[i] = 0;
                return key;
            }
        }
        return 0;
    }
}

public sealed class WalkerManager {
    /// <summary>The walker LoginScene constructs. Pathfinder reads this because World does not hold one.</summary>
    public static WalkerManager Live { get; private set; }

    public WalkerManager() => Live = this;

    const int MaxStepCount = 5;
    const int TurnDelayNormal = 80;
    const int TurnDelayFast = 45;
    const int StepDelayWalk = 400;
    const int StepDelayRun = 200;
    const int StepDelayMountWalk = 200;
    const int StepDelayMountRun = 100;
    static readonly sbyte[] DirOffset = { 1, -1 };

    public ushort X, Y;
    public sbyte Z;
    public Direction Direction;
    public Direction ServerDirection;
    public int RangeSizeX, RangeSizeY;
    public readonly Deque<Step> Steps = new Deque<Step>(MaxStepCount);
    public uint LastStepTime;
    public int OffsetX, OffsetY;
    public bool IsParalyzed;
    public bool AlwaysRun;
    public bool AlwaysRunUnlessHidden;
    public bool IsDead;
    public bool IsHidden;
    public bool IsMounted;
    public bool IsFlying;
    public bool FastRotation;
    uint _lastStepSound;
    int _stepSoundOffset;
    readonly Dictionary<uint, uint> _otherStepSound = new();
    readonly Dictionary<uint, int> _otherStepOffset = new();
    readonly List<uint> _otherGone = new();
    public CharacterSpeedType SpeedMode;
    public ushort Stamina;
    bool _serverDirectionInitialized;
    readonly List<UOMobileState> _doorMobs = new();
    readonly List<UOItemState> _doorItems = new();
    readonly List<(ushort graphic, sbyte z)> _standStatics = new();
    readonly List<(ushort graphic, sbyte z, bool drop)> _standPieces = new();
    readonly List<WalkObj> _standList = new();
    readonly List<UOEquipState> _standEquip = new();

    public FastWalkStack FastWalkStack { get; } = new FastWalkStack();
    public ushort CurrentPlayerZ;
    public byte CurrentWalkSequence;
    public long LastStepRequestTime;
    public ushort NewPlayerZ;
    public bool ResendPacketResync;
    public readonly StepInfo[] StepInfos = new StepInfo[MaxStepCount];
    public int StepsCount;
    public int UnacceptedPacketsCount;
    public bool WalkingFailed;
    public byte WalkSequence;
    public bool WantChangeCoordinates;
    public World World;

    int TurnDelay => FastRotation ? TurnDelayFast : TurnDelayNormal;

    /// <summary>ClassicUO ProcessFootstepsSound. The step just queued is this tile. Idle animation stays on the frame clock.</summary>
    void Footstep(bool run) {
        if (!UOSettings.GetBool("EnableFootstepsSound", true)) return;
        if (!IsHuman(UOLoginNet.PlayerBody) || IsHidden || IsDead || IsFlying) return;
        if (_lastStepSound >= Time.Ticks) return;
        var inc = _stepSoundOffset;
        var sound = 0x012B;
        var delay = 400;
        if (IsMounted) {
            if (run) {
                sound = 0x0129;
                delay = 150;
            }
            else {
                inc = 0;
                delay = 350;
            }
        }
        delay = delay * 13 / 10;
        sound += inc;
        _stepSoundOffset = (inc + 1) % 2;
        ref Step step = ref Steps.Back();
        GameController.PlaySoundWithDistance(World, sound, step.X, step.Y);
        _lastStepSound = Time.Ticks + (uint)delay;
    }

    static bool IsHuman(ushort body) =>
        body >= 0x0190 && body <= 0x0193
        || body >= 0x00B7 && body <= 0x00BA
        || body >= 0x025D && body <= 0x0260
        || body == 0x029A
        || body == 0x029B
        || body == 0x02B6
        || body == 0x02B7
        || body == 0x03DB
        || body == 0x03DF
        || body == 0x03E2
        || body == 0x02E8
        || body == 0x02E9
        || body == 0x04E5;

    /// <summary>
    /// ClassicUO Mobile.ProcessFootstepsSound for every mobile but the player. The player stays on Footstep.
    /// RefreshActors replaces Mobile, so the clocks are keyed by serial. MobileMoving is the step in flight, and the tile is the one SetMobile already stored.
    /// </summary>
    public void StepSounds() {
        if (World == null || !UOSettings.GetBool("EnableFootstepsSound", true)) return;
        var ver = UltimaOnline.Current?.Version ?? default;
        var player = UOLoginNet.PlayerSerial;
        foreach (var kv in World.Mobiles) {
            if (kv.Value is not Mobile m || m.Serial == player) continue;
            if (!IsHuman(m.Body) || (m.Flags & 0x80) != 0) continue;
            if (m.Body == 0x0192 || m.Body == 0x0193 || (m.Body >= 0x025F && m.Body <= 0x0260) || m.Body == 0x02B6 || m.Body == 0x02B7 || UOLoginNet.IsDead(m.Serial)) continue;
            if (ver >= ClientVersion.CV_7000 && (m.Flags & 0x04) != 0) continue;
            if (!UOLoginNet.MobileMoving(m.Serial, out var run)) continue;
            _otherStepSound.TryGetValue(m.Serial, out var last);
            if (last >= Time.Ticks) continue;
            _otherStepOffset.TryGetValue(m.Serial, out var inc);
            var sound = 0x012B;
            var delay = 400;
            if (WorldGump.Mounted(m.Serial)) {
                if (run) {
                    sound = 0x0129;
                    delay = 150;
                }
                else {
                    inc = 0;
                    delay = 350;
                }
            }
            delay = delay * 13 / 10;
            sound += inc;
            _otherStepOffset[m.Serial] = (inc + 1) % 2;
            GameController.PlaySoundWithDistance(World, sound, m.X, m.Y);
            _otherStepSound[m.Serial] = Time.Ticks + (uint)delay;
        }
        _otherGone.Clear();
        foreach (var serial in _otherStepSound.Keys)
            if (!World.Mobiles.ContainsKey(serial)) _otherGone.Add(serial);
        for (var i = 0; i < _otherGone.Count; i++) {
            _otherStepSound.Remove(_otherGone[i]);
            _otherStepOffset.Remove(_otherGone[i]);
        }
    }

    public void DenyWalk(byte sequence, int x, int y, sbyte z) {
        Steps.Clear();
        OffsetX = OffsetY = 0;
        Reset();
        if (x != -1) {
            RangeSizeX = x;
            RangeSizeY = y;
            X = (ushort)x;
            Y = (ushort)y;
            Z = z;
        }
        ServerDirection = Direction;
    }

    public void ConfirmWalk(byte sequence) {
        if (UnacceptedPacketsCount != 0)
            UnacceptedPacketsCount--;

        int stepIndex = 0;
        for (int i = 0; i < StepsCount; i++) {
            if (StepInfos[i].Sequence == sequence)
                break;
            stepIndex++;
        }

        bool isBadStep = stepIndex == StepsCount;
        if (!isBadStep) {
            if (stepIndex >= CurrentWalkSequence) {
                StepInfos[stepIndex].Accepted = true;
                RangeSizeX = StepInfos[stepIndex].X;
                RangeSizeY = StepInfos[stepIndex].Y;
            }
            else if (stepIndex == 0) {
                StepInfos[0].Accepted = true;
                RangeSizeX = StepInfos[0].X;
                RangeSizeY = StepInfos[0].Y;
                for (int i = 1; i < StepsCount; i++)
                    StepInfos[i - 1] = StepInfos[i];
                StepsCount--;
                if (CurrentWalkSequence > 0) CurrentWalkSequence--;
            }
            else
                isBadStep = true;
        }

        if (isBadStep) {
            if (!ResendPacketResync) {
                UOLoginNet.Send(OutgoingPackets.Send_Resync());
                ResendPacketResync = true;
            }
            WalkingFailed = true;
            StepsCount = 0;
            CurrentWalkSequence = 0;
        }
    }

    /// <summary>ClassicUO Mobile.ProcessSteps. Player.X stays on the old tile; Offset grows toward the queued step, then the step is copied in.</summary>
    public void ProcessSteps() {
        if (Steps.Count == 0) {
            OffsetX = OffsetY = 0;
            return;
        }
        ref Step step = ref Steps.Front();
        var delay = (int)Time.Ticks - (int)LastStepTime;
        if (delay < 0) delay = 0;
        var mounted = IsMounted || SpeedMode == CharacterSpeedType.FastUnmount || SpeedMode == CharacterSpeedType.FastUnmountAndCantRun || IsFlying;
        var maxDelay = TimeToCompleteMovement(step.Run, mounted);
        var removeStep = delay >= maxDelay;
        var directionChange = false;
        if (X != step.X || Y != step.Y) {
            float frames = maxDelay / 80f;
            if (frames < 1f) frames = 1f;
            float px = delay / 80f;
            float py = px;
            GetPixelOffset((byte)(step.Direction & 7), ref px, ref py, frames);
            OffsetX = (int)px;
            OffsetY = (int)py;
        }
        else {
            directionChange = true;
            removeStep = true;
        }
        if (!removeStep) return;
        if (CurrentWalkSequence < StepsCount && StepInfos[CurrentWalkSequence].Accepted) {
            var sequence = CurrentWalkSequence + 1;
            if (sequence < StepsCount) {
                var count = StepsCount - sequence;
                for (var i = 0; i < count; i++) {
                    StepInfos[sequence - 1] = StepInfos[sequence];
                    sequence++;
                }
            }
            StepsCount--;
        }
        else
            CurrentWalkSequence++;
        X = (ushort)step.X;
        Y = (ushort)step.Y;
        Z = step.Z;
        Direction = (Direction)(step.Direction & 7);
        OffsetX = OffsetY = 0;
        Steps.RemoveFromFront();
        LastStepTime = Time.Ticks;
        UOLoginNet.ApplyWalkPosition(X, Y, Z, (byte)Direction);
        if (directionChange && Steps.Count > 0)
            ProcessSteps();
    }

    /// <summary>Bad step from the netcode hook. The resync is already queued there.</summary>
    public void NoteFailed() {
        WalkingFailed = true;
        StepsCount = 0;
        CurrentWalkSequence = 0;
        ResendPacketResync = true;
    }

    public void Reset() {
        UnacceptedPacketsCount = 0;
        StepsCount = 0;
        WalkSequence = 0;
        CurrentWalkSequence = 0;
        WalkingFailed = false;
        ResendPacketResync = false;
        LastStepRequestTime = 0;
        OffsetX = OffsetY = 0;
    }

    public bool Walk(Direction direction, bool run) {
        ClientVersion version = UltimaOnline.Current != null ? UltimaOnline.Current.Version : default(ClientVersion);
        if (WalkingFailed || LastStepRequestTime > Time.Ticks || StepsCount >= MaxStepCount || version >= ClientVersion.CV_60142 && IsParalyzed)
            return false;

        run |= AlwaysRun;
        if (SpeedMode >= CharacterSpeedType.CantRun || Stamina <= 1 && !IsDead || IsHidden && AlwaysRunUnlessHidden)
            run = false;

        int x = X;
        int y = Y;
        sbyte z = Z;
        if (!_serverDirectionInitialized) {
            ServerDirection = Direction;
            _serverDirectionInitialized = true;
        }

        Direction oldDirection = ServerDirection;
        bool emptyStack = Steps.Count == 0;
        if (!emptyStack) {
            ref Step walkStep = ref Steps.Back();
            x = walkStep.X;
            y = walkStep.Y;
            z = walkStep.Z;
            oldDirection = (Direction)walkStep.Direction;
        }

        int faceX = x, faceY = y, faceZ = z;

        sbyte oldZ = z;
        ushort walkTime = (ushort)TurnDelay;
        if ((oldDirection & Direction.Mask) == (direction & Direction.Mask)) {
            Direction newDir = direction;
            int newX = x;
            int newY = y;
            sbyte newZ = z;
            if (!CanWalk(ref newDir, ref newX, ref newY, ref newZ))
                return false;
            if ((direction & Direction.Mask) != newDir) {
                direction = newDir;
            }
            else {
                direction = newDir;
                x = newX;
                y = newY;
                z = newZ;
                walkTime = (ushort)TimeToCompleteMovement(run, IsMounted || SpeedMode == CharacterSpeedType.FastUnmount || SpeedMode == CharacterSpeedType.FastUnmountAndCantRun || IsFlying);
            }
        }
        else {
            Direction newDir = direction;
            int newX = x;
            int newY = y;
            sbyte newZ = z;
            if (!CanWalk(ref newDir, ref newX, ref newY, ref newZ)) {
                if ((oldDirection & Direction.Mask) == newDir)
                    return false;
            }
            if ((oldDirection & Direction.Mask) == newDir) {
                x = newX;
                y = newY;
                z = newZ;
                walkTime = (ushort)TimeToCompleteMovement(run, IsMounted || SpeedMode == CharacterSpeedType.FastUnmount || SpeedMode == CharacterSpeedType.FastUnmountAndCantRun || IsFlying);
            }
            direction = newDir;
        }

        if (walkTime == (ushort)TurnDelay && UnacceptedPacketsCount >= 3) {
            Direction = direction;
            LastStepRequestTime = Time.Ticks + walkTime;
            if ((oldDirection & Direction.Mask) != (direction & Direction.Mask))
                TryOpenDoors(faceX, faceY, faceZ, (byte)(direction & Direction.Mask));
            return true;
        }

        UOLoginNet.RequestCloseBank();

        if (emptyStack)
            LastStepTime = Time.Ticks;

        ref StepInfo step = ref StepInfos[StepsCount];
        step.Sequence = WalkSequence;
        step.Accepted = false;
        step.Running = run;
        step.OldDirection = (byte)(oldDirection & Direction.Mask);
        step.Direction = (byte)direction;
        step.Timer = Time.Ticks;
        step.X = (ushort)x;
        step.Y = (ushort)y;
        step.Z = z;
        step.NoRotation = step.OldDirection == (byte)direction && oldZ - z >= 11;
        StepsCount++;

        Steps.AddToBack(new Step {
            X = x,
            Y = y,
            Z = z,
            Direction = (byte)direction,
            Run = run
        });
        Footstep(run);

        var packetDir = (byte)direction;
        if (run) packetDir |= 0x80;
        if (!UOLoginNet.CommitWalk(packetDir, x, y, z)) {
            StepsCount--;
            Steps.RemoveFromBack();
            return false;
        }
        ServerDirection = direction;
        if ((oldDirection & Direction.Mask) != (direction & Direction.Mask))
            TryOpenDoors(faceX, faceY, faceZ, (byte)(direction & Direction.Mask));
        if (x != faceX || y != faceY || z != faceZ)
            TryOpenDoors(x, y, z, (byte)(direction & Direction.Mask));
        if (WalkSequence == 0xFF)
            WalkSequence = 1;
        else
            WalkSequence++;
        UnacceptedPacketsCount++;
        LastStepRequestTime = Time.Ticks + walkTime;
        return true;
    }

    /// <summary>ClassicUO Swing. Turn toward the enemy when the step deque is empty and the last step request is at least 2000 ms old.</summary>
    public void TurnToEnemy(int enemyX, int enemyY) {
        if (LastStepRequestTime + 2000 >= Time.Ticks || Steps.Count != 0) return;
        var pdir = DirectionHelper.GetDirectionAB(X, Y, enemyX, enemyY);
        int x = X, y = Y;
        sbyte z = Z;
        if (CanWalk(ref pdir, ref x, ref y, ref z) && Direction != pdir)
            Walk(pdir, false);
    }

    public bool CanWalk(ref Direction direction, ref int x, ref int y, ref sbyte z) {
        int newX = x;
        int newY = y;
        sbyte newZ = z;
        byte newDirection = (byte)direction;
        GetNewXY((byte)direction, ref newX, ref newY);
        bool passed = CalculateNewZ(newX, newY, ref newZ, (byte)direction);
        if ((sbyte)direction % 2 != 0) {
            if (passed) {
                for (int i = 0; i < 2 && passed; i++) {
                    int testX = x;
                    int testY = y;
                    sbyte testZ = z;
                    byte testDir = (byte)(((byte)direction + DirOffset[i]) % 8);
                    GetNewXY(testDir, ref testX, ref testY);
                    passed = CalculateNewZ(testX, testY, ref testZ, testDir);
                }
            }
            if (!passed) {
                for (int i = 0; i < 2 && !passed; i++) {
                    newX = x;
                    newY = y;
                    newZ = z;
                    newDirection = (byte)(((byte)direction + DirOffset[i]) % 8);
                    GetNewXY(newDirection, ref newX, ref newY);
                    passed = CalculateNewZ(newX, newY, ref newZ, newDirection);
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

    /// <summary>ClassicUO CalculateNewZ. The stand check. A pass writes resultZ.</summary>
    public bool CalculateNewZ(int x, int y, ref sbyte z, int direction) {
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null) return false;
        var stepState = StepState();
        int minZ = -128;
        int maxZ = z;
        CalculateMinMaxZ(assets, ref minZ, ref maxZ, x, y, z, direction, stepState);
        if (World != null && World.CustomHouseManager != null) {
            var house = World.CustomHouseManager;
            if (x < house.StartPos.X || x >= house.StartPos.X + house.EndPos.X || y < house.StartPos.Y || y >= house.StartPos.Y + house.EndPos.Y)
                return false;
        }
        if (!CreateItemList(assets, x, y, stepState) || _standList.Count == 0)
            return false;
        _standList.Sort();
        _standList.Add(new WalkObj(PofImpassable, 128, 128, 128));
        int resultZ = -128;
        if (z < minZ)
            z = (sbyte)minZ;
        int currentTempObjZ = 1000000;
        int currentZ = -128;
        for (int i = 0; i < _standList.Count; i++) {
            var obj = _standList[i];
            if ((obj.Flags & PofNoDiagonal) != 0 && stepState == PssFlying) {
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
                        var tempObj = _standList[j];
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

    const uint PofImpassable = 0x00000001;
    const uint PofSurface = 0x00000002;
    const uint PofBridge = 0x00000004;
    const uint PofNoDiagonal = 0x00000008;
    const int PssNormal = 0;
    const int PssDeadOrGm = 1;
    const int PssSeaHorse = 2;
    const int PssFlying = 3;

    int StepState() {
        var body = UOLoginNet.PlayerBody;
        if (IsDead || body == 0x03DB)
            return PssDeadOrGm;
        if ((body == 0x029A || body == 0x029B) && IsFlying)
            return PssFlying;
        UOLoginNet.CopyEquip(UOLoginNet.PlayerSerial, _standEquip);
        for (var i = 0; i < _standEquip.Count; i++) {
            if (_standEquip[i].Layer == 0x19 && _standEquip[i].Graphic == 0x3EB3)
                return PssSeaHorse;
        }
        return PssNormal;
    }

    void CalculateMinMaxZ(Assets assets, ref int minZ, ref int maxZ, int newX, int newY, int currentZ, int newDirection, int stepState) {
        minZ = -128;
        maxZ = currentZ;
        newDirection &= 7;
        int direction = newDirection ^ 4;
        GetNewXY((byte)direction, ref newX, ref newY);
        if (!CreateItemList(assets, newX, newY, stepState) || _standList.Count == 0)
            return;
        for (var i = 0; i < _standList.Count; i++) {
            var obj = _standList[i];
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

    bool CreateItemList(Assets assets, int x, int y, int stepState) {
        _standList.Clear();
        if (!TryLandCell(assets, x, y, out ushort tile, out sbyte landZ))
            return false;
        DoorTiles();
        var original = tile;
        tile = SeasonManager.GetLandSeasonGraphic(SeasonManager.Season, tile);
        var land = LandRow(tile);
        if (!(World != null && World.CustomHouseManager != null && landZ < UOLoginNet.PlayerZ) && (tile < 0x01AE && tile != 2 || tile > 0x01B5 && tile != 0x01DB)) {
            uint flags = PofImpassable;
            if (stepState == PssSeaHorse) {
                if (land.IsWet)
                    flags = PofImpassable | PofSurface | PofBridge;
            }
            else {
                if (!land.IsImpassible)
                    flags = PofImpassable | PofSurface | PofBridge;
                if (stepState == PssFlying && (land.Flags & TileFlag.NoDiagonal) != 0)
                    flags |= PofNoDiagonal;
            }
            LandMinAvg(assets, x, y, landZ, original, land, out int landMinZ, out int landAverageZ, out bool stretched);
            _standList.Add(new WalkObj(flags, landMinZ, landAverageZ, landAverageZ - landMinZ, true, stretched, x, y));
        }
        var body = UOLoginNet.PlayerBody;
        var isGM = body == 0x03DB;
        var stamMax = UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var status) ? status.StamMax : Stamina;
        var ignoreGameCharacters = stepState == PssDeadOrGm || (UOLoginNet.MobileFlags(UOLoginNet.PlayerSerial) & 0x10) != 0 || !(Stamina < stamMax && UOLoginNet.MapIndex == 0);
        _standStatics.Clear();
        if (!MapPatches.CopyPathStatics(x, y, _standStatics)) assets.CopyStatics(x, y, _standStatics);
        for (var i = 0; i < _standStatics.Count; i++) {
            var (graphic, sz) = _standStatics[i];
            if (graphic == 0 || graphic == 0xFFFF) continue;
            if (World != null && World.CustomHouseManager != null && sz < UOLoginNet.PlayerZ) continue;
            graphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, graphic);
            AddStatic(graphic, graphic, sz, stepState, false);
        }
        _standPieces.Clear();
        HouseManager.CopyWalkPieces(x, y, _standPieces);
        for (var i = 0; i < _standPieces.Count; i++) {
            var (graphic, sz, drop) = _standPieces[i];
            if (graphic == 0 || graphic == 0xFFFF) continue;
            if (World != null && World.CustomHouseManager != null && sz < UOLoginNet.PlayerZ) continue;
            graphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, graphic);
            AddStatic(graphic, graphic, sz, stepState, drop);
        }
        UOLoginNet.CopyActors(_doorMobs, _doorItems);
        for (var i = 0; i < _doorItems.Count; i++) {
            var it = _doorItems[i];
            if (it.X != x || it.Y != y) continue;
            if (World != null && World.CustomHouseManager != null && it.Z < UOLoginNet.PlayerZ) continue;
            var graphicHelper = (ushort)(it.Graphic & 0x7FFF);
            if (!TryItem(graphicHelper, out var data)) continue;
            if (UOLoginNet.IsMulti(it.Serial))
                continue;
            var dropFlags = false;
            var isLocked = (UOLoginNet.ItemFlags(it.Serial) & 0x20) == 0 && data.Weight > 90;
            if (stepState == PssDeadOrGm && (data.IsDoor || data.Weight <= 0x5A || isGM && !isLocked))
                dropFlags = true;
            else if (UOSettings.GetBool("SmoothDoors", false) && data.IsDoor)
                dropFlags = true;
            else
                dropFlags = graphicHelper >= 0x3946 && graphicHelper <= 0x3964 || graphicHelper == 0x0082;
            AddStatic(graphicHelper, graphicHelper, (sbyte)it.Z, stepState, dropFlags);
        }
        if (!ignoreGameCharacters) {
            var self = UOLoginNet.PlayerSerial;
            for (var i = 0; i < _doorMobs.Count; i++) {
                var m = _doorMobs[i];
                if (m.Serial == self || m.X != x || m.Y != y) continue;
                if (World != null && World.CustomHouseManager != null && m.Z < UOLoginNet.PlayerZ) continue;
                if (MobileDead(m) || (m.Flags & 0x10) != 0) continue;
                _standList.Add(new WalkObj(PofImpassable, m.Z, m.Z + 16, 16));
            }
        }
        return _standList.Count != 0;
    }

    void AddStatic(ushort graphic, ushort graphicHelper, sbyte objZ, int stepState, bool dropFlags) {
        if (!TryItem(graphic, out var itemdata)) return;
        uint flags = 0;
        if (stepState == PssSeaHorse) {
            if (itemdata.IsWet)
                flags = PofSurface | PofBridge;
        }
        else {
            if (itemdata.IsImpassable || itemdata.IsSurface)
                flags = PofImpassable;
            if (!itemdata.IsImpassable) {
                if (itemdata.IsSurface)
                    flags |= PofSurface;
                if (itemdata.IsBridge)
                    flags |= PofBridge;
            }
            if (stepState == PssDeadOrGm) {
                if (graphicHelper <= 0x0846) {
                    if (!(graphicHelper != 0x0846 && graphicHelper != 0x0692 && (graphicHelper <= 0x06F4 || graphicHelper > 0x06F6)))
                        dropFlags = true;
                }
                else if (graphicHelper == 0x0873)
                    dropFlags = true;
            }
            if (dropFlags)
                flags &= 0xFFFFFFFE;
            if (stepState == PssFlying && (itemdata.Flags & TileFlag.NoDiagonal) != 0)
                flags |= PofNoDiagonal;
        }
        if (flags == 0) return;
        int staticHeight = itemdata.Height;
        int staticAverageZ = staticHeight;
        if (itemdata.IsBridge)
            staticAverageZ /= 2;
        _standList.Add(new WalkObj(flags, objZ, staticAverageZ + objZ, staticHeight));
    }

    static bool MobileDead(UOMobileState m) {
        var body = m.Body;
        if (body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x2B6 || body == 0x02B7)
            return true;
        return UOLoginNet.IsDead(m.Serial);
    }

    static bool TryLandCell(Assets assets, int x, int y, out ushort tile, out sbyte z) {
        if (MapPatches.TryLand(x, y, out tile, out z)) return true;
        return assets.TryLandTile(x, y, out tile, out z);
    }

    static sbyte LandZAt(Assets assets, int x, int y) =>
        TryLandCell(assets, x, y, out _, out var z) ? z : (sbyte)-125;

    static bool LandUneven(sbyte tile, sbyte top, sbyte right, sbyte bottom, sbyte left) =>
        !(tile == top && tile == right && tile == bottom && tile == left);

    /// <summary>ClassicUO Land.ApplyStretch. IsStretched is true when any of the four neighbor quads is uneven.</summary>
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

    static void LandMinAvg(Assets assets, int x, int y, sbyte z, ushort original, Binary_TileData.LandData land, out int minZ, out int averageZ, out bool stretched) {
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

    static int LandWalkZ(Assets assets, int x, int y, int direction) {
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

    static Binary_TileData.LandData LandRow(ushort tile) {
        if (_landTiles != null && tile < _landTiles.Length) return _landTiles[tile];
        return default;
    }

    static bool TryItem(ushort graphic, out Binary_TileData.ItemData data) {
        var tiles = DoorTiles();
        if (tiles != null && graphic < tiles.Length) {
            data = tiles[graphic];
            return true;
        }
        data = default;
        return false;
    }

    /// <summary>ClassicUO TryOpenDoors. One 0x12/0x58 when a door is on the tile in front. AutoOpenDoors defaults to false. Tiledata is read here because Assets.IsDoor is not in the built EA assembly.</summary>
    void TryOpenDoors(int x, int y, int z, byte direction) {
        var body = UOLoginNet.PlayerBody;
        if (body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x2B6 || body == 0x02B7 || UOLoginNet.IsDead(UOLoginNet.PlayerSerial)) return;
        if (!UOSettings.GetBool("AutoOpenDoors", false)) return;
        GetNewXY(direction, ref x, ref y);
        UOLoginNet.CopyActors(_doorMobs, _doorItems);
        for (var i = 0; i < _doorItems.Count; i++) {
            var it = _doorItems[i];
            var id = (ushort)(it.Graphic & 0x3FFF);
            if (!ItemIsDoor(id) || it.X != x || it.Y != y) continue;
            if (it.Z - 15 <= z && it.Z + 15 >= z) {
                UOLoginNet.Send(OutgoingPackets.Send_OpenDoor());
                return;
            }
        }
    }

    static Binary_TileData.ItemData[] _doorTiles;
    static Binary_TileData.LandData[] _landTiles;
    static bool _doorTilesMiss;

    static bool ItemIsDoor(ushort graphic) {
        var tiles = DoorTiles();
        if (tiles == null || graphic >= tiles.Length) return false;
        return tiles[graphic].IsDoor;
    }

    static Binary_TileData.ItemData[] DoorTiles() {
        if (_doorTiles != null || _doorTilesMiss) return _doorTiles;
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return null;
        _doorTilesMiss = true;
        try {
            var path = Path.Combine(root, "tiledata.mul");
            if (!File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var r = new BinaryReader(fs);
            var data = new Binary_TileData(r);
            _doorTiles = data.ItemDatas;
            _landTiles = data.LandDatas;
        }
        catch { _doorTiles = null; }
        return _doorTiles;
    }

    static void GetNewXY(byte direction, ref int x, ref int y) {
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

    static int TimeToCompleteMovement(bool run, bool mounted) {
        if (mounted)
            return run ? StepDelayMountRun : StepDelayMountWalk;
        return run ? StepDelayRun : StepDelayWalk;
    }

    /// <summary>ClassicUO MovementSpeed.GetPixelOffset.</summary>
    static void GetPixelOffset(byte dir, ref float x, ref float y, float framesPerTile) {
        var stepNeswD = 44.0f / framesPerTile;
        var stepNesw = 22.0f / framesPerTile;
        var checkX = 22;
        var checkY = 22;
        switch (dir & 7) {
            case 0:
                x *= stepNesw;
                y *= -stepNesw;
                break;
            case 1:
                x *= stepNeswD;
                checkX = 44;
                y = 0.0f;
                break;
            case 2:
                x *= stepNesw;
                y *= stepNesw;
                break;
            case 3:
                x = 0.0f;
                y *= stepNeswD;
                checkY = 44;
                break;
            case 4:
                x *= -stepNesw;
                y *= stepNesw;
                break;
            case 5:
                x *= -stepNeswD;
                checkX = 44;
                y = 0.0f;
                break;
            case 6:
                x *= -stepNesw;
                y *= -stepNesw;
                break;
            default:
                x = 0.0f;
                y *= -stepNeswD;
                checkY = 44;
                break;
        }
        var valueX = (int)x;
        if (Math.Abs(valueX) > checkX) x = valueX < 0 ? -checkX : checkX;
        var valueY = (int)y;
        if (Math.Abs(valueY) > checkY) y = valueY < 0 ? -checkY : checkY;
    }
}
