// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System.Collections.Generic;
using System.IO;

namespace GameX.EA.UO;

/// <summary>0x74 or 0x9E. Buy lists each priced row. Close sends an empty 0x3B or 0x9F. An incoming 0x3B disposes this gump and does not send a buy.</summary>
public sealed class ShopGump : Gump {
    readonly bool _buy;
    readonly ResizePic _frame;
    readonly List<UOContainedState> _rows = [];
    readonly List<UOSellItem> _sell = [];
    readonly List<PriceRow> _lines = [];
    bool _sent;

    public ShopGump(World world, uint serial, bool buy) : base(world, serial, 0) {
        _buy = buy;
        X = 200;
        Y = 80;
        CanMove = true;
        CanCloseWithRightClick = true;
        AcceptMouseInput = true;
        _frame = new ResizePic(0x0BB8) { X = 0, Y = 0, Width = 200, Height = 64 };
        Add(_frame);
        Add(new Label(buy ? "buy" : "sell", false, 0x0386) { X = 12, Y = 10 });
        Add(new CloseRow(this) { X = 12, Y = 32 });
    }

    public override void Update() {
        if (_buy) ShowBuy();
        else ShowSell();
        base.Update();
    }

    public override void CloseWithRightClick() {
        if (!CanCloseWithRightClick || IsDisposed) return;
        Reply();
    }

    void Reply() {
        if (_sent || IsDisposed) return;
        _sent = true;
        UOLoginNet.ReplyShop(LocalSerial, _buy);
        Dispose();
    }

    void ShowBuy() {
        UOLoginNet.CopyLastBuy(LocalSerial, _rows);
        var names = UOGamePackets.BuyNames;
        var width = 200;
        for (var i = 0; i < _rows.Count; i++) {
            var line = Line(i);
            var name = i < names.Count && !string.IsNullOrEmpty(names[i]) ? names[i] : _rows[i].Graphic.ToString("X4");
            line.Text = $"{name} at {_rows[i].Price}gp";
            line.X = 12;
            line.Y = 48 + i * 16;
            line.IsVisible = true;
            var right = line.X + line.Width + 12;
            if (right > width) width = right;
        }
        for (var i = _rows.Count; i < _lines.Count; i++) _lines[i].IsVisible = false;
        _frame.Width = width;
        _frame.Height = 64 + _rows.Count * 16;
        WantUpdateSize = true;
    }

    void ShowSell() {
        UOGamePackets.CopySell(LocalSerial, _sell);
        var width = 200;
        for (var i = 0; i < _sell.Count; i++) {
            var line = Line(i);
            var name = SellName(_sell[i]);
            line.Text = $"{name} at {_sell[i].Price}gp";
            line.X = 12;
            line.Y = 48 + i * 16;
            line.IsVisible = true;
            var right = line.X + line.Width + 12;
            if (right > width) width = right;
        }
        for (var i = _sell.Count; i < _lines.Count; i++) _lines[i].IsVisible = false;
        _frame.Width = width;
        _frame.Height = 64 + _sell.Count * 16;
        WantUpdateSize = true;
    }

    static string SellName(UOSellItem row) {
        var stored = row.Name;
        if (int.TryParse(stored, out var cliloc)) {
            var text = Binary_StringTable.GetString(cliloc);
            if (!string.IsNullOrEmpty(text)) return text;
        }
        if (!string.IsNullOrEmpty(stored)) return stored;
        var items = Tiles();
        if (items != null && row.Graphic < items.Length) {
            var tile = items[row.Graphic].Name;
            if (!string.IsNullOrWhiteSpace(tile)) return tile.Trim();
        }
        return row.Graphic.ToString("X4");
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

    PriceRow Line(int i) {
        while (_lines.Count <= i) {
            var line = new PriceRow(this);
            _lines.Add(line);
            Add(line);
        }
        return _lines[i];
    }

    sealed class CloseRow : Label {
        readonly ShopGump _owner;

        public CloseRow(ShopGump owner) : base("close", false, 0x034F) {
            _owner = owner;
            AcceptMouseInput = true;
        }

        public override void OnMouseClick(int x, int y) => _owner.Reply();
    }

    sealed class PriceRow : Label {
        readonly ShopGump _owner;

        public PriceRow(ShopGump owner) : base("", false, 0x0481) {
            _owner = owner;
            AcceptMouseInput = true;
        }

        public override void OnMouseClick(int x, int y) => _owner.Reply();
    }
}
