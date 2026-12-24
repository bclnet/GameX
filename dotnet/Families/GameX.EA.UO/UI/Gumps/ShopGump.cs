// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System.Collections.Generic;
using System.IO;

namespace GameX.EA.UO;

/// <summary>0x74 or 0x9E. Buy lists each priced row. Close sends an empty 0x3B or 0x9F. An incoming 0x3B disposes this gump and does not send a buy.</summary>
public sealed class ShopGump : Gump {
    readonly bool _buy;
    public bool IsBuyGump => _buy;
    readonly ResizePic _frame;
    readonly List<UOContainedState> _rows = [];
    readonly List<UOSellItem> _sell = [];
    readonly List<PriceRow> _lines = [];
    bool _sent;

    public ShopGump(World world, uint serial, bool buy) : base(world, serial, 0) {
        _buy = buy;
        // ClassicUO BuyList opens at 150,5. SellList opens at 100,0.
        X = buy ? 150 : 100;
        Y = buy ? 5 : 0;
        CanMove = true;
        CanCloseWithRightClick = true;
        AcceptMouseInput = false;
        AcceptKeyboardInput = true;
        _frame = new ResizePic(0x0BB8) { X = 0, Y = 0, Width = 200, Height = 64 };
        Add(_frame);
        Add(new Label(buy ? "buy" : "sell", false, 0x0386) { X = 12, Y = 10 });
        Add(new CloseRow(this) { X = 12, Y = 32 });
    }

    public override void Update() {
        if (_buy) ShowBuy();
        else ShowSell();
        // ClassicUO ShopGump.Update disposes when the list is empty.
        if ((_buy && _rows.Count == 0) || (!_buy && _sell.Count == 0)) {
            Dispose();
            return;
        }
        base.Update();
    }

    public override void CloseWithRightClick() {
        // ClassicUO ShopGump ServerSerial is 0, so Gump.CloseWithRightClick disposes and does not send.
        if (!CanCloseWithRightClick || IsDisposed) return;
        Dispose();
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
            var packet = i < names.Count ? names[i] : "";
            var name = BuyName(_rows[i], packet);
            line.Text = $"{name} at {_rows[i].Price}gp";
            line.X = 12;
            line.Y = 48 + i * 16;
            line.IsVisible = true;
            line.Serial = _rows[i].Serial;
            if (UOLoginNet.TooltipsEnabled) line.SetTooltip(line.Serial);
            else line.ClearTooltip();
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
            line.Serial = _sell[i].Serial;
            if (UOLoginNet.TooltipsEnabled) line.SetTooltip(line.Serial);
            else line.ClearTooltip();
            var right = line.X + line.Width + 12;
            if (right > width) width = right;
        }
        for (var i = _sell.Count; i < _lines.Count; i++) _lines[i].IsVisible = false;
        _frame.Width = width;
        _frame.Height = 64 + _sell.Count * 16;
        WantUpdateSize = true;
    }

    static string BuyName(UOContainedState row, string packet) {
        // ClassicUO BuyList: OPL, else cliloc Translate with tile name and amount, else tiledata, else packet name.
        if (UOLoginNet.TryProperties(row.Serial, out var opl, out _) && !string.IsNullOrEmpty(opl)) return opl;
        if (int.TryParse(packet, out var cliloc)) {
            var tile = TileName(row.Graphic);
            var text = UOGamePackets.ClilocText(cliloc, $"\t{tile}: \t{row.Amount}");
            if (!string.IsNullOrEmpty(text)) return CapWords(text);
        }
        if (string.IsNullOrEmpty(packet)) {
            var tile = TileName(row.Graphic);
            if (!string.IsNullOrEmpty(tile)) return tile;
            return row.Graphic.ToString("X4");
        }
        return packet;
    }

    static string SellName(UOSellItem row) {
        var stored = row.Name;
        if (int.TryParse(stored, out var cliloc)) {
            var text = Binary_StringTable.GetString(cliloc);
            if (!string.IsNullOrEmpty(text)) return text;
        }
        if (!string.IsNullOrEmpty(stored)) return stored;
        // ClassicUO SellList empty name: OPL, else tiledata.
        if (UOLoginNet.TryProperties(row.Serial, out var opl, out _) && !string.IsNullOrEmpty(opl)) return opl;
        var tile = TileName(row.Graphic);
        if (!string.IsNullOrEmpty(tile)) return tile;
        return row.Graphic.ToString("X4");
    }

    static string TileName(ushort graphic) {
        var items = Tiles();
        if (items != null && graphic < items.Length) {
            var tile = items[graphic].Name;
            if (!string.IsNullOrWhiteSpace(tile)) return tile.Trim();
        }
        return "";
    }

    static string CapWords(string str) {
        if (string.IsNullOrEmpty(str)) return "";
        var chars = str.ToCharArray();
        var next = true;
        for (var i = 0; i < chars.Length; i++) {
            if (next) chars[i] = char.ToUpper(chars[i]);
            if (!char.IsWhiteSpace(chars[i]))
                next = i + 1 < chars.Length && char.IsWhiteSpace(chars[i + 1]);
        }
        return new string(chars);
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
        public uint Serial;

        public PriceRow(ShopGump owner) : base("", false, 0x0481) {
            _owner = owner;
            AcceptMouseInput = true;
        }

        public override void OnMouseClick(int x, int y) => _owner.Reply();
    }
}
