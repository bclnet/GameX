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

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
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
    public CharacterSpeedType SpeedMode;
    public ushort Stamina;
    bool _serverDirectionInitialized;
    readonly List<UOMobileState> _doorMobs = new();
    readonly List<UOItemState> _doorItems = new();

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
        GameController.PlaySound(sound);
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
        || body == 0x02E8;

    public void DenyWalk(byte sequence, int x, int y, sbyte z) {
        Steps.Clear();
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
                RangeSizeX = StepInfos[0].X;
                RangeSizeY = StepInfos[0].Y;
                for (int i = 1; i < StepsCount; i++)
                    StepInfos[i - 1] = StepInfos[i];
                StepsCount--;
                CurrentWalkSequence--;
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

    bool CanWalk(ref Direction direction, ref int x, ref int y, ref sbyte z) {
        int newX = x;
        int newY = y;
        sbyte newZ = z;
        byte newDirection = (byte)direction;
        GetNewXY((byte)direction, ref newX, ref newY);
        bool passed = CalculateNewZ(newX, newY, ref newZ);
        if ((sbyte)direction % 2 != 0) {
            if (passed) {
                for (int i = 0; i < 2 && passed; i++) {
                    int testX = x;
                    int testY = y;
                    sbyte testZ = z;
                    byte testDir = (byte)(((byte)direction + DirOffset[i]) % 8);
                    GetNewXY(testDir, ref testX, ref testY);
                    passed = CalculateNewZ(testX, testY, ref testZ);
                }
            }
            if (!passed) {
                for (int i = 0; i < 2 && !passed; i++) {
                    newX = x;
                    newY = y;
                    newZ = z;
                    newDirection = (byte)(((byte)direction + DirOffset[i]) % 8);
                    GetNewXY(newDirection, ref newX, ref newY);
                    passed = CalculateNewZ(newX, newY, ref newZ);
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

    static bool CalculateNewZ(int x, int y, ref sbyte z) {
        var assets = UltimaOnline.Current?.Assets;
        if (assets != null)
            z = (sbyte)assets.StepZ(x, y, z);
        return true;
    }

    /// <summary>ClassicUO TryOpenDoors. One 0x12/0x58 when a door is on the tile in front. AutoOpenDoors defaults to false. Tiledata is read here because Assets.IsDoor is not in the built EA assembly.</summary>
    void TryOpenDoors(int x, int y, int z, byte direction) {
        if (UOLoginNet.IsDead(UOLoginNet.PlayerSerial)) return;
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
            _doorTiles = new Binary_TileData(r).ItemDatas;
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
}
