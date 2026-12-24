// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using GameX.EA.Structs.UO;
using System;
using System.IO;

namespace GameX.EA.UO;

[Flags]
public enum NameOverheadTypeAllowed {
    None = 0,
    Items = 1 << 0,
    Corpses = 1 << 1,
    Innocent = 1 << 2,
    Ally = 1 << 3,
    Gray = 1 << 4,
    Criminal = 1 << 5,
    Enemy = 1 << 6,
    Murderer = 1 << 7,
    Invulnerable = 1 << 8,
    AllMobiles = Innocent | Ally | Gray | Criminal | Enemy | Murderer | Invulnerable,
    All = Items | Corpses | AllMobiles
}

public sealed class NameOverHeadManager {
    readonly World _world;
    static Binary_TileData.ItemData[] _tiles;
    static bool _tilesMiss;

    public NameOverheadTypeAllowed TypeAllowed;
    bool _toggled = UOSettings.GetBool("NameOverheadToggled", false);

    /// <summary>ClassicUO IsToggled writes Profile.NameOverheadToggled.</summary>
    public bool IsToggled {
        get => _toggled;
        set {
            _toggled = value;
            UOSettings.Set("NameOverheadToggled", value);
        }
    }

    public bool IsEnabled;
    public bool IsVisible;

    public NameOverHeadManager(World world) { _world = world; }

    public bool IsAllowed(uint serial, NotorietyFlag notoriety) {
        if (_world == null || serial == 0) {
            return false;
        }

        if (SerialHelper.IsItem(serial)) {
            if (_world.Items.TryGetValue(serial, out var raw) && raw is Item item) {
                if (item.IsCorpse)
                    return TypeAllowed.HasFlag(NameOverheadTypeAllowed.Corpses);
                var shown = item.Graphic;
                if (shown == 0x0EEA || shown == 0x0EED || shown == 0x0EF0) {
                    if (item.Amount > 5) shown = (ushort)(shown + 2);
                    else if (item.Amount > 1) shown = (ushort)(shown + 1);
                }
                if (!CanBeDrawn((ushort)(shown & 0x7FFF)))
                    return false;
            }
            return TypeAllowed.HasFlag(NameOverheadTypeAllowed.Items);
        }

        if (SerialHelper.IsMobile(serial)) {
            return notoriety switch {
                NotorietyFlag.Innocent => TypeAllowed.HasFlag(NameOverheadTypeAllowed.Innocent),
                NotorietyFlag.Ally => TypeAllowed.HasFlag(NameOverheadTypeAllowed.Ally),
                NotorietyFlag.Gray => TypeAllowed.HasFlag(NameOverheadTypeAllowed.Gray),
                NotorietyFlag.Criminal => TypeAllowed.HasFlag(NameOverheadTypeAllowed.Criminal),
                NotorietyFlag.Enemy => TypeAllowed.HasFlag(NameOverheadTypeAllowed.Enemy),
                NotorietyFlag.Murderer => TypeAllowed.HasFlag(NameOverheadTypeAllowed.Murderer),
                NotorietyFlag.Invulnerable => TypeAllowed.HasFlag(NameOverheadTypeAllowed.Invulnerable),
                _ => true
            };
        }

        return false;
    }

    /// <summary>ClassicUO GameObject.CanBeDrawn. A missing tiledata file does not hide the hardcoded cases.</summary>
    static bool CanBeDrawn(ushort g) {
        switch (g) {
            case 0x0001:
            case 0x21BC:
            case 0xA1FE:
            case 0xA1FF:
            case 0xA200:
            case 0xA201:
                return false;
            case 0x9E4C:
            case 0x9E64:
            case 0x9E65:
            case 0x9E7D:
                if (!TryTile(g, out var special)) return Tiles() == null;
                return !special.IsBackground && !special.IsSurface;
        }
        if (g == 0x63D3) return false;
        if (g >= 0x2198 && g <= 0x21A4) return false;
        var tiles = Tiles();
        if (tiles == null) return true;
        var ver = UltimaOnline.Current?.Version ?? default;
        if (g == 0x0F65 && ver != default && ver < ClientVersion.CV_60144) return true;
        if (g >= tiles.Length) return false;
        var data = tiles[g];
        if (!string.IsNullOrEmpty(data.Name) && data.Name.StartsWith("nodraw", StringComparison.OrdinalIgnoreCase))
            return false;
        if ((data.Flags & TileFlag.NoDiagonal) == 0) return true;
        // ClassicUO RaceType.GARGOYLE is 3. Race 0 stays hidden until the race packet arrives.
        return data.IsAnimation && UOLoginNet.PlayerRace == 3;
    }

    static bool TryTile(ushort g, out Binary_TileData.ItemData data) {
        var tiles = Tiles();
        if (tiles == null || g >= tiles.Length) {
            data = default;
            return false;
        }
        data = tiles[g];
        return true;
    }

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

    public void Open() {
        var gump = UIManager.GetGump<NameOverHeadHandlerGump>();
        if (gump == null) {
            gump = new NameOverHeadHandlerGump(_world);
            UIManager.Add(gump);
        }
        IsEnabled = true;
        IsVisible = true;
        gump.IsVisible = true;
        gump.IsEnabled = true;
    }

    public void SetMenuVisible(bool visible) {
        IsVisible = visible;
        var gump = UIManager.GetGump<NameOverHeadHandlerGump>();
        if (gump != null) gump.IsVisible = visible;
    }

    public void Close() {
        IsEnabled = false;
        IsVisible = false;
        var gump = UIManager.GetGump<NameOverHeadHandlerGump>();
        if (gump == null) {
            gump = new NameOverHeadHandlerGump(_world);
            UIManager.Add(gump);
        }
        gump.IsEnabled = false;
        gump.IsVisible = false;
    }

    public void ToggleOverheads() {
        IsToggled = !IsToggled;
        // ClassicUO IsToggled writes Profile.NameOverheadToggled.
        UOSettings.Set("NameOverheadToggled", IsToggled);
    }
}
