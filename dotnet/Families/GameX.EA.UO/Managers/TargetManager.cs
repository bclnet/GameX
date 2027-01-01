// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System;
using System.IO;

namespace GameX.EA.UO;

public enum CursorTarget {
    Invalid = -1,
    Object = 0,
    Position = 1,
    MultiPlacement = 2,
    SetTargetClientSide = 3,
    Grab,
    SetGrabBag,
    HueCommandTarget,
    IgnorePlayerTarget,
    CallbackTarget
}

public class CursorType {
    public static readonly uint Target = 6983686;
}

public enum TargetType {
    Neutral,
    Harmful,
    Beneficial,
    Cancel
}

public class MultiTargetInfo {
    public MultiTargetInfo(ushort model, ushort x, ushort y, ushort z, ushort hue) {
        Model = model;
        XOff = x;
        YOff = y;
        ZOff = z;
        Hue = hue;
    }

    public readonly ushort XOff, YOff, ZOff, Model, Hue;
}

public class LastTargetInfo {
    public bool IsEntity => SerialHelper.IsValid(Serial);
    public bool IsStatic => !IsEntity && Graphic != 0 && Graphic != 0xFFFF;
    public bool IsLand => !IsStatic;
    public ushort Graphic;
    public uint Serial;
    public ushort X, Y;
    public sbyte Z;

    public void SetEntity(uint serial) {
        Serial = serial;
        Graphic = 0xFFFF;
        X = Y = 0xFFFF;
        Z = sbyte.MinValue;
    }

    public void SetStatic(ushort graphic, ushort x, ushort y, sbyte z) {
        Serial = 0;
        Graphic = graphic;
        X = x;
        Y = y;
        Z = z;
    }

    public void SetLand(ushort x, ushort y, sbyte z) {
        Serial = 0;
        Graphic = 0xFFFF;
        X = x;
        Y = y;
        Z = z;
    }

    public void Clear() {
        Serial = 0;
        Graphic = 0xFFFF;
        X = Y = 0xFFFF;
        Z = sbyte.MinValue;
    }
}

/// <summary>
/// ClassicUO TargetManager. Cursor flags, the last target serial, and SetTargeting, CancelTarget, and Target.
/// A callback takes serial, graphic, x, y, and z. Serial 0 is no object.
/// </summary>
public sealed class TargetManager {
    uint _targetCursorId;
    readonly World _world;
    readonly byte[] _lastDataBuffer = new byte[19];
    Action<uint, ushort, int, int, sbyte> _targetCallback;
    Binary_TileData.ItemData[] _targetTiles;
    bool _targetTilesMiss;

    public TargetManager(World world) { _world = world; }

    public uint LastAttack, SelectedTarget, NewTargetSystemSerial;

    public readonly LastTargetInfo LastTargetInfo = new LastTargetInfo();

    public MultiTargetInfo MultiTargetInfo { get; private set; }

    public CursorTarget TargetingState { get; private set; } = CursorTarget.Invalid;

    public bool IsTargeting { get; private set; }

    public TargetType TargetingType { get; private set; }

    void ClearTargetingWithoutTargetCancelPacket() {
        if (TargetingState == CursorTarget.MultiPlacement) {
            MultiTargetInfo = null;
            TargetingState = 0;
            _world.HouseManager.Remove(0);
        }
        IsTargeting = false;
    }

    public void Reset() {
        ClearTargetingWithoutTargetCancelPacket();
        _targetCallback = null;
        TargetingState = 0;
        _targetCursorId = 0;
        MultiTargetInfo = null;
        TargetingType = 0;
        // ClassicUO World.Clear sets TargetManager.LastAttack = 0.
        LastAttack = 0;
    }

    public void SetTargeting(Action<uint, ushort, int, int, sbyte> callback, uint cursorID, TargetType cursorType) {
        SetTargeting(CursorTarget.CallbackTarget, cursorID, cursorType);
        _targetCallback = callback;
    }

    public void SetTargeting(CursorTarget targeting, uint cursorID, TargetType cursorType) {
        if (targeting == CursorTarget.Invalid) return;

        var lastTargetting = IsTargeting;
        IsTargeting = cursorType < TargetType.Cancel;
        TargetingState = targeting;
        TargetingType = cursorType;

        if (IsTargeting) {
            //UIManager.RemoveTargetLineGump(LastTarget);
        }
        else if (lastTargetting) CancelTarget();

        // A server cancel still has to answer with the cursor that was active, so the id is stored after that.
        _targetCursorId = cursorID;
    }

    public void CancelTarget() {
        if (TargetingState == CursorTarget.MultiPlacement) {
            _world.HouseManager.Remove(0);
            if (_world.CustomHouseManager != null) {
                _world.CustomHouseManager.Erasing = false;
                _world.CustomHouseManager.SeekTile = false;
                _world.CustomHouseManager.SelectedGraphic = 0;
                _world.CustomHouseManager.CombinedStair = false;
                UIManager.GetGump<HouseCustomizationGump>()?.Update();
            }
        }

        if (TargetingState == CursorTarget.CallbackTarget)
            _targetCallback?.Invoke(0, 0, 0, 0, 0);

        if (IsTargeting || TargetingType == TargetType.Cancel) {
            UOLoginNet.Send(OutgoingPackets.Send_TargetCancel((byte)TargetingState, _targetCursorId, (byte)TargetingType));
            IsTargeting = false;
        }

        Reset();
    }

    public void SetTargetingMulti(uint deedSerial, ushort model, ushort x, ushort y, ushort z, ushort hue) {
        SetTargeting(CursorTarget.MultiPlacement, deedSerial, TargetType.Neutral);
        MultiTargetInfo = new MultiTargetInfo(model, x, y, z, hue);
    }

    public void Target(uint serial, ushort graphic, int x, int y, sbyte z) {
        if (!IsTargeting) return;
        if (serial == 0) return;
        if (!UOLoginNet.HasMobile(serial) && !UOLoginNet.HasItem(serial)) return;

        switch (TargetingState) {
            case CursorTarget.Invalid: return;

            case CursorTarget.MultiPlacement:
            case CursorTarget.Position:
            case CursorTarget.Object:
            case CursorTarget.HueCommandTarget:
            case CursorTarget.SetTargetClientSide:
                if (serial != UOLoginNet.PlayerSerial)
                    LastTargetInfo.SetEntity(serial);

                if (SerialHelper.IsMobile(serial) && serial != UOLoginNet.PlayerSerial) {
                    var playerNoto = (NotorietyFlag)UOLoginNet.Notoriety;
                    if (playerNoto == NotorietyFlag.Innocent || playerNoto == NotorietyFlag.Ally) {
                        var mobileNoto = (NotorietyFlag)UOLoginNet.MobileNotoriety(serial);
                        var showCriminalQuery = TargetingType == TargetType.Harmful && UOSettings.GetBool("EnabledCriminalActionQuery", true) && mobileNoto == NotorietyFlag.Innocent
                            || TargetingType == TargetType.Beneficial && UOSettings.GetBool("EnabledBeneficialCriminalActionQuery", false) && (mobileNoto == NotorietyFlag.Criminal || mobileNoto == NotorietyFlag.Murderer || mobileNoto == NotorietyFlag.Gray);

                        if (showCriminalQuery && UIManager.GetGump<QuestionGump>() == null) {
                            var messageBox = new QuestionGump(_world, "This may flag\nyou criminal!", s => {
                                if (!s) return;
                                UOLoginNet.Send(OutgoingPackets.Send_TargetObject(serial, graphic, (ushort)x, (ushort)y, z, _targetCursorId, (byte)TargetingType));
                                ClearTargetingWithoutTargetCancelPacket();
                                if (LastTargetInfo.Serial != serial && SerialHelper.IsValid(serial))
                                    UOLoginNet.RequestMobileStatus(serial);
                            });
                            UIManager.Add(messageBox);
                            return;
                        }
                    }
                }

                if (TargetingState != CursorTarget.SetTargetClientSide) {
                    _lastDataBuffer[0] = 0x6C;
                    _lastDataBuffer[1] = 0x00;
                    _lastDataBuffer[2] = (byte)(_targetCursorId >> 24);
                    _lastDataBuffer[3] = (byte)(_targetCursorId >> 16);
                    _lastDataBuffer[4] = (byte)(_targetCursorId >> 8);
                    _lastDataBuffer[5] = (byte)_targetCursorId;
                    _lastDataBuffer[6] = (byte)TargetingType;
                    _lastDataBuffer[7] = (byte)(serial >> 24);
                    _lastDataBuffer[8] = (byte)(serial >> 16);
                    _lastDataBuffer[9] = (byte)(serial >> 8);
                    _lastDataBuffer[10] = (byte)serial;
                    _lastDataBuffer[11] = (byte)(x >> 8);
                    _lastDataBuffer[12] = (byte)x;
                    _lastDataBuffer[13] = (byte)(y >> 8);
                    _lastDataBuffer[14] = (byte)y;
                    _lastDataBuffer[15] = (byte)(z >> 8);
                    _lastDataBuffer[16] = (byte)z;
                    _lastDataBuffer[17] = (byte)(graphic >> 8);
                    _lastDataBuffer[18] = (byte)graphic;

                    UOLoginNet.Send(OutgoingPackets.Send_TargetObject(serial, graphic, (ushort)x, (ushort)y, z, _targetCursorId, (byte)TargetingType));

                    if (SerialHelper.IsMobile(serial) && LastTargetInfo.Serial != serial && SerialHelper.IsValid(serial))
                        UOLoginNet.RequestMobileStatus(serial);
                }

                ClearTargetingWithoutTargetCancelPacket();
                Mouse.CancelDoubleClick = true;
                break;

            case CursorTarget.Grab:
                if (SerialHelper.IsItem(serial)) {
                    var backpack = UOLoginNet.PlayerBackpack;
                    if (backpack != 0) {
                        // ClassicUO GrabItem calls PickUp, which returns false when the player is dead.
                        uint.TryParse(UOSettings.Get("GrabBagSerial", "0"), out var stored);
                        var bag = stored != 0 ? stored : backpack;
                        if (!UOLoginNet.HasItem(bag)) {
                            _world.MessageManager.HandleMessage(null, "Grab Bag not found, setting to Backpack.", "System", 946, MessageType.Regular, 3, 1, true);
                            UOSettings.Set("GrabBagSerial", 0u);
                            bag = backpack;
                        }
                        var amount = UOLoginNet.AmountOf(serial);
                        if (amount == 0 && _world.Items.TryGetValue(serial, out var raw) && raw is Item ground && ground.OnGround && ground.Amount > 0)
                            amount = ground.Amount;
                        // ClassicUO PickUp. IsDestroyed is not stored. GrabItem passes an explicit amount, so the split gump stays closed.
                        if (!PlayerDead() && !UOLoginNet.Holding && UOLoginNet.HasItem(serial) && !UOLoginNet.IsMulti(serial)) {
                            var blocked = false;
                            if (UOLoginNet.TryGroundItem(serial, out var groundItem)) {
                                var tiles = TargetTiles();
                                var tileGraphic = (ushort)(groundItem.Graphic & 0x7FFF);
                                var weight = tiles != null && tileGraphic < tiles.Length ? tiles[tileGraphic].Weight : 0;
                                if ((groundItem.Flags & 0x20) == 0 && weight > 90) blocked = true;
                                else if (Math.Max(Math.Abs(groundItem.X - UOLoginNet.RangeX), Math.Abs(groundItem.Y - UOLoginNet.RangeY)) > 3) blocked = true;
                            }
                            if (!blocked) UOLoginNet.Lift(serial, amount);
                        }
                        // ClassicUO DropItem sends the serial argument. DropHeld drops HeldSerial, so drop only that hold.
                        if (UOLoginNet.HeldSerial == serial) UOLoginNet.DropHeld(0xFFFF, 0xFFFF, 0, bag);
                    }
                }
                ClearTargetingWithoutTargetCancelPacket();
                return;

            case CursorTarget.SetGrabBag:
                if (SerialHelper.IsItem(serial)) {
                    UOSettings.Set("GrabBagSerial", serial);
                    _world.MessageManager.HandleMessage(null, string.Format("Grab Bag set: {0}", serial), "System", 946, MessageType.Regular, 3, 1, true);
                }
                ClearTargetingWithoutTargetCancelPacket();
                return;

            case CursorTarget.IgnorePlayerTarget:
                if (serial != 0)
                    IgnoreManager.Instance.AddIgnoredTarget(serial);
                CancelTarget();
                return;

            case CursorTarget.CallbackTarget:
                _targetCallback?.Invoke(serial, graphic, x, y, z);
                ClearTargetingWithoutTargetCancelPacket();
                return;
        }
    }

    public void Target(ushort graphic, ushort x, ushort y, short z, bool wet = false) {
        if (!IsTargeting) return;

        switch (TargetingState) {
            case CursorTarget.CallbackTarget:
                // no Map tiles in this tree
                _targetCallback?.Invoke(0, graphic, x, y, (sbyte)z);
                ClearTargetingWithoutTargetCancelPacket();
                return;
        }

        if (graphic == 0) {
            if (TargetingState == CursorTarget.Object) return;
        }
        else {
            var tiles = TargetTiles();
            if (tiles != null) {
                if (graphic >= tiles.Length) return;
                var data = tiles[graphic];
                var ver = UltimaOnline.Current?.Version ?? default;
                if (ver >= ClientVersion.CV_7090 && data.IsSurface) z += (short)data.Height;
            }
        }

        LastTargetInfo.SetStatic(graphic, x, y, (sbyte)z);
        TargetPacket(graphic, x, y, (sbyte)z);
    }

    Binary_TileData.ItemData[] TargetTiles() {
        if (_targetTiles != null || _targetTilesMiss) return _targetTiles;
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return null;
        _targetTilesMiss = true;
        try {
            var path = Path.Combine(root, "tiledata.mul");
            if (!File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var r = new BinaryReader(fs);
            _targetTiles = new Binary_TileData(r).ItemDatas;
        }
        catch { _targetTiles = null; }
        return _targetTiles;
    }

    public void SendMultiTarget(ushort x, ushort y, sbyte z) {
        TargetPacket(0, x, y, z);
        MultiTargetInfo = null;
    }

    public void TargetLast() {
        if (!IsTargeting) return;

        _lastDataBuffer[0] = 0x6C;
        _lastDataBuffer[1] = (byte)TargetingState;
        _lastDataBuffer[2] = (byte)(_targetCursorId >> 24);
        _lastDataBuffer[3] = (byte)(_targetCursorId >> 16);
        _lastDataBuffer[4] = (byte)(_targetCursorId >> 8);
        _lastDataBuffer[5] = (byte)_targetCursorId;
        _lastDataBuffer[6] = (byte)TargetingType;

        // ClassicUO TargetLast writes TargetingState into the kind byte and sends that 19-byte buffer.
        var packet = new byte[19];
        Buffer.BlockCopy(_lastDataBuffer, 0, packet, 0, 19);
        UOLoginNet.Send(packet);

        Mouse.CancelDoubleClick = true;
        ClearTargetingWithoutTargetCancelPacket();
    }

    void TargetPacket(ushort graphic, ushort x, ushort y, sbyte z) {
        if (!IsTargeting) return;

        _lastDataBuffer[0] = 0x6C;
        _lastDataBuffer[1] = 0x01;
        _lastDataBuffer[2] = (byte)(_targetCursorId >> 24);
        _lastDataBuffer[3] = (byte)(_targetCursorId >> 16);
        _lastDataBuffer[4] = (byte)(_targetCursorId >> 8);
        _lastDataBuffer[5] = (byte)_targetCursorId;
        _lastDataBuffer[6] = (byte)TargetingType;
        _lastDataBuffer[7] = 0;
        _lastDataBuffer[8] = 0;
        _lastDataBuffer[9] = 0;
        _lastDataBuffer[10] = 0;
        _lastDataBuffer[11] = (byte)(x >> 8);
        _lastDataBuffer[12] = (byte)x;
        _lastDataBuffer[13] = (byte)(y >> 8);
        _lastDataBuffer[14] = (byte)y;
        _lastDataBuffer[15] = (byte)(z >> 8);
        _lastDataBuffer[16] = (byte)z;
        _lastDataBuffer[17] = (byte)(graphic >> 8);
        _lastDataBuffer[18] = (byte)graphic;

        UOLoginNet.Send(OutgoingPackets.Send_TargetXYZ(graphic, x, y, z, _targetCursorId, (byte)TargetingType));
        Mouse.CancelDoubleClick = true;
        ClearTargetingWithoutTargetCancelPacket();
    }

    /// <summary>ClassicUO Mobile.IsDead. Ghost graphics, or the 0xBF dead flag.</summary>
    static bool PlayerDead() {
        var body = UOLoginNet.PlayerBody;
        if (body == 0x0192 || body == 0x0193 || body == 0x025F || body == 0x0260 || body == 0x02B6 || body == 0x02B7) return true;
        return UOLoginNet.IsDead(UOLoginNet.PlayerSerial);
    }

    /// <summary>ClassicUO GameCursor ShowTargetRangeIndicator. Chebyshev GameObject.Distance from RangeX/RangeY. TryPick stands in for SelectedObject.Object. Returns false unless targeting, the option is on, the mouse is over the world, and a pick exists.</summary>
    public bool TryRange(out int range) {
        range = 0;
        if (!IsTargeting) return false;
        if (!UOSettings.GetBool("ShowTargetRangeIndicator", false)) return false;
        if (UIManager.DraggingControl != null || UIManager.IsModalOpen) return false;
        var over = UIManager.MouseOverControl;
        if (over != null && over is not WorldGump) return false;
        if (!WorldGump.TryPick(UIManager.MouseX, UIManager.MouseY, out var hit)) return false;
        if (UOLoginNet.PlayerSerial == 0) {
            range = ushort.MaxValue;
            return true;
        }
        if (hit.Serial == UOLoginNet.PlayerSerial) {
            range = 0;
            return true;
        }
        var dx = hit.X - UOLoginNet.RangeX;
        var dy = hit.Y - UOLoginNet.RangeY;
        if (dx < 0) dx = -dx;
        if (dy < 0) dy = -dy;
        range = dx > dy ? dx : dy;
        return true;
    }
}
