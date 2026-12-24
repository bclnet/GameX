// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System.IO;

namespace GameX.EA.UO;

public sealed class DelayedObjectClickManager {
    readonly World _world;

    public DelayedObjectClickManager(World world) { _world = world; }

    public uint Serial { get; private set; }
    public bool IsEnabled { get; private set; }
    public uint Timer { get; private set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int LastMouseX { get; set; }
    public int LastMouseY { get; set; }

    public void Update() {
        if (!IsEnabled || Timer > Time.Ticks) {
            return;
        }

        object entity = null;
        if (_world.Items.TryGetValue(Serial, out object item)) {
            entity = item;
        }
        else if (_world.Mobiles.TryGetValue(Serial, out object mobile)) {
            entity = mobile;
        }
        // ClassicUO World.Get finds a contained item. World.Items is ground, worn, and one backpack level.
        else if (UOLoginNet.HasItem(Serial)) {
            entity = Serial;
        }

        if (entity != null) {
            var tooltips = UOLoginNet.TooltipsEnabled;
            var locked = false;
            if (SerialHelper.IsItem(Serial) && UOLoginNet.TryGroundItem(Serial, out var ground)) {
                var graphic = (ushort)(ground.Graphic & 0x7FFF);
                var tiles = Tiles();
                if (tiles != null && graphic < tiles.Length) {
                    var data = tiles[graphic];
                    locked = (ground.Flags & 0x20) == 0 && data.Weight > 90 && data.Weight == 255 && !data.IsContainer;
                }
            }
            if (!tooltips || locked) {
                UOLoginNet.Send(OutgoingPackets.Send_ClickRequest(Serial));
            }

            if (UOLoginNet.PopupEnabled
                && (!UOSettings.GetBool("HoldShiftForContext", false) || GameController.Shift)) {
                UOLoginNet.RequestPopup(Serial);
            }
        }

        Clear();
    }

    public void Set(uint serial, int x, int y, uint timer) {
        Serial = serial;
        LastMouseX = Mouse.Position.X;
        LastMouseY = Mouse.Position.Y;
        X = x;
        Y = y;
        Timer = timer;
        IsEnabled = true;
    }

    public void Clear() {
        IsEnabled = false;
        Serial = 0xFFFF_FFFF;
        Timer = 0;
    }

    public void Clear(uint serial) {
        if (Serial == serial) {
            Timer = 0;
            Serial = 0;
            IsEnabled = false;
            X = 0;
            Y = 0;
            LastMouseX = 0;
            LastMouseY = 0;
        }
    }

    static Binary_TileData.ItemData[] _tiles;
    static bool _tilesMiss;

    static Binary_TileData.ItemData[] Tiles() {
        if (_tiles != null || _tilesMiss) return _tiles;
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return null;
        _tilesMiss = true;
        try {
            var path = Path.Combine(root, "tiledata.mul");
            if (!File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var r = new BinaryReader(fs);
            _tiles = new Binary_TileData(r).ItemDatas;
        }
        catch { _tiles = null; }
        return _tiles;
    }
}
