// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;
using System.IO;

namespace GameX.EA.UO;

/// <summary>0x24 vendor, 0x74, or 0x9E. ClassicUO ShopGump. Buy and sell use graphics 0x0870/0x0871 and 0x0872/0x0873. Accept sends Send_BuyRequest or Send_SellRequest. A right-click close disposes and does not send, because ServerSerial is 0. An incoming 0x3B disposes this gump and does not send a buy.</summary>
public sealed class ShopGump : Gump {
    enum ButtonScroll {
        None = -1,
        LeftScrollUp,
        LeftScrollDown,
        RightScrollUp,
        RightScrollDown
    }

    const int SCROLL_DELAY = 60;
    const int LEFT_TOP_HEIGHT = 64;
    const int LEFT_BOTTOM_HEIGHT = 116;
    const int RIGHT_OFFSET = 32;
    const int RIGHT_BOTTOM_HEIGHT = 93;
    // ClassicUO Profile.VendorGumpHeight default 60. Stored as UOSettings key VendorGumpHeight.

    uint _lastMouseEventTime = Time.Ticks;
    ButtonScroll _buttonScroll = ButtonScroll.None;
    readonly Dictionary<uint, ShopItem> _shopItems;
    readonly ScrollArea _shopScrollArea, _transactionScrollArea;
    readonly Label _totalLabel, _playerGoldLabel;
    readonly DataBox _transactionDataBox;
    readonly Dictionary<uint, TransactionItem> _transactionItems;
    bool _updateTotal;
    bool _isPressing;
    readonly GumpPicTexture _leftMiddle;
    int _initialHeight;
    int _initialHeightRight;
    readonly int _minHeight;
    readonly int _minHeightRight;
    readonly GumpPicTexture _rightMiddle;
    readonly GumpPicTexture _leftBottom;
    readonly Button _expander;
    readonly GumpPicTexture _rightBottom;
    readonly HitBox _accept, _clear, _leftUp, _leftDown, _rightUp, _rightDown;
    readonly List<UOContainedState> _rows = [];
    readonly List<UOEquipState> _equip = [];
    readonly List<UOSellItem> _sell = [];
    bool _filled;

    public ShopGump(World world, uint serial, bool buy) : base(world, serial, 0) {
        var height = UOSettings.GetInt("VendorGumpHeight", 60);
        // ClassicUO BuyList opens at 150,5. SellList opens at 100,0.
        X = buy ? 150 : 100;
        Y = buy ? 5 : 0;
        AcceptMouseInput = false;
        AcceptKeyboardInput = true;
        CanMove = true;
        CanCloseWithRightClick = true;
        IsBuyGump = buy;

        _transactionItems = new Dictionary<uint, TransactionItem>();
        _shopItems = new Dictionary<uint, ShopItem>();
        _updateTotal = false;
        WantUpdateSize = true;

        const ushort BUY_GRAPHIC_LEFT = 0x0870;
        const ushort BUY_GRAPHIC_RIGHT = 0x0871;
        const ushort SELL_GRAPHIC_LEFT = 0x0872;
        const ushort SELL_GRAPHIC_RIGHT = 0x0873;

        var graphicLeft = buy ? BUY_GRAPHIC_LEFT : SELL_GRAPHIC_LEFT;
        var graphicRight = buy ? BUY_GRAPHIC_RIGHT : SELL_GRAPHIC_RIGHT;
        GumpSize(graphicLeft, out var leftW, out var leftH);
        GumpSize(graphicRight, out var rightW, out var rightH);

        var leftTop = new GumpPicTexture(graphicLeft, 0, 0, 0, 0, leftW, LEFT_TOP_HEIGHT, false);
        Add(leftTop);

        var middleH = leftH - (LEFT_BOTTOM_HEIGHT + LEFT_TOP_HEIGHT);
        _leftMiddle = new GumpPicTexture(graphicLeft, 0, LEFT_TOP_HEIGHT, 0, LEFT_TOP_HEIGHT, leftW, middleH, true);
        var diff = height - _leftMiddle.Height;
        _leftMiddle.Height = height;
        Add(_leftMiddle);

        _leftBottom = new GumpPicTexture(graphicLeft, 0, _leftMiddle.Y + _leftMiddle.Height, 0, LEFT_TOP_HEIGHT + middleH, leftW, LEFT_BOTTOM_HEIGHT, false);
        Add(_leftBottom);

        var rightX = leftW - RIGHT_OFFSET;
        var rightY = leftH / 2 - RIGHT_OFFSET;
        var rightTop = new GumpPicTexture(graphicRight, rightX, rightY, 0, 0, rightW, LEFT_TOP_HEIGHT, false);
        Add(rightTop);

        var rightMiddleH = rightH - (RIGHT_BOTTOM_HEIGHT + LEFT_TOP_HEIGHT);
        _rightMiddle = new GumpPicTexture(graphicRight, rightX, rightY + LEFT_TOP_HEIGHT, 0, LEFT_TOP_HEIGHT, rightW, rightMiddleH, true);
        _rightMiddle.Height += diff;
        Add(_rightMiddle);

        _rightBottom = new GumpPicTexture(graphicRight, rightX, _rightMiddle.Y + _rightMiddle.Height, 0, LEFT_TOP_HEIGHT + rightMiddleH, rightW, RIGHT_BOTTOM_HEIGHT, false);
        Add(_rightBottom);

        _shopScrollArea = new ScrollArea(RIGHT_OFFSET, _leftMiddle.Y, leftW - RIGHT_OFFSET * 2 + 5, _leftMiddle.Height + 50, false, _leftMiddle.Height);
        Add(_shopScrollArea);

        _transactionScrollArea = new ScrollArea(RIGHT_OFFSET / 2 + rightTop.X, LEFT_TOP_HEIGHT + rightTop.Y, rightW - RIGHT_OFFSET * 2 + RIGHT_OFFSET / 2 + 5, _rightMiddle.Height, false);
        Add(_transactionScrollArea);

        _transactionDataBox = new DataBox(0, 0, 1, 1);
        _transactionDataBox.WantUpdateSize = true;
        _transactionScrollArea.Add(_transactionDataBox);

        _totalLabel = new Label("0", true, 0x0386, 1) {
            X = RIGHT_OFFSET + rightTop.X + 32 + 4,
            Y = _rightBottom.Y + _rightBottom.Height - 32 * 3 + 15,
        };
        Add(_totalLabel);

        if (buy) {
            _playerGoldLabel = new Label(PlayerGold(), true, 0x0386, 1) {
                X = _totalLabel.X + 120,
                Y = _totalLabel.Y
            };
            Add(_playerGoldLabel);
        }
        else _totalLabel.X = (rightTop.X + rightTop.Width) - RIGHT_OFFSET * 3;

        var expander = new Button(2, 0x082E, 0x082F) {
            ButtonAction = ButtonAction.Activate,
            X = leftW / 2 - 10,
            Y = _leftBottom.Y + _leftBottom.Height - 5
        };
        _expander = expander.IsDisposed ? null : expander;
        if (_expander != null) Add(_expander);

        const float ALPHA_HIT_BUTTON = 0f;
        _accept = new ShopHit(this, RIGHT_OFFSET + rightTop.X, (_rightBottom.Y + _rightBottom.Height) - 50, 34, 30, "Accept", ALPHA_HIT_BUTTON, (int)Buttons.Accept);
        _clear = new ShopHit(this, _accept.X + 175, _accept.Y, 20, 20, "Clear", ALPHA_HIT_BUTTON, (int)Buttons.Clear);
        Add(_accept);
        Add(_clear);

        _leftUp = new ScrollHit(this, (leftTop.X + leftTop.Width) - 50, (leftTop.Y + leftTop.Height) - 18, 18, 16, "Scroll Up", ALPHA_HIT_BUTTON, ButtonScroll.LeftScrollUp);
        _leftDown = new ScrollHit(this, _leftUp.X, _leftBottom.Y, 18, 16, "Scroll Down", ALPHA_HIT_BUTTON, ButtonScroll.LeftScrollDown);
        _rightUp = new ScrollHit(this, (rightTop.X + rightTop.Width - 50), (rightTop.Y + rightTop.Height) - 18, 18, 16, "Scroll Up", ALPHA_HIT_BUTTON, ButtonScroll.RightScrollUp);
        _rightDown = new ScrollHit(this, _rightUp.X, _rightBottom.Y, 18, 16, "Scroll Down", ALPHA_HIT_BUTTON, ButtonScroll.RightScrollDown);
        Add(_leftUp);
        Add(_leftDown);
        Add(_rightUp);
        Add(_rightDown);

        _minHeight = leftH - (LEFT_BOTTOM_HEIGHT + LEFT_TOP_HEIGHT);
        _minHeightRight = rightH - (RIGHT_BOTTOM_HEIGHT + LEFT_TOP_HEIGHT);

        Fill();
    }

    public bool IsBuyGump { get; }

    public override void CloseWithRightClick() {
        // ClassicUO ShopGump ServerSerial is 0, so Gump.CloseWithRightClick disposes and does not send.
        if (!CanCloseWithRightClick || IsDisposed) return;
        Dispose();
    }

    void Fill() {
        if (_filled) return;
        if (IsBuyGump) FillBuy();
        else {
            if (!UOGamePackets.CopySell(LocalSerial, _sell)) return;
            for (var i = 0; i < _sell.Count; i++) {
                var row = _sell[i];
                var fromcliloc = int.TryParse(row.Name, out _);
                AddItem(row.Serial, row.Graphic, row.Hue, row.Amount, row.Price, SellName(row), fromcliloc);
            }
        }
        _filled = _shopItems.Count != 0;
    }

    void FillBuy() {
        // ClassicUO OpenContainer 0x0030 walks ShopBuyRestock through ShopBuy and AddItem. A bag whose graphic is not 0x2AF8 is walked last to first.
        UOLoginNet.CopyEquip(LocalSerial, _equip);
        var priced = UOLoginNet.CopyLastBuy(LocalSerial, _rows);
        var pricedBag = priced && _rows.Count != 0 ? _rows[0].Container : 0u;
        var names = UOGamePackets.BuyNames;
        for (byte layer = 0x1A; layer <= 0x1B; layer++) {
            uint box = 0;
            ushort graphic = 0;
            for (var i = 0; i < _equip.Count; i++)
                if (_equip[i].Layer == layer) { box = _equip[i].Serial; graphic = _equip[i].Graphic; break; }
            if (box == 0) continue;
            if (priced && box == pricedBag) {
                UOLoginNet.CopyLastBuy(LocalSerial, _rows);
                for (var i = 0; i < _rows.Count; i++) {
                    var packet = i < names.Count ? names[i] : "";
                    var row = _rows[i];
                    AddItem(row.Serial, row.Graphic, row.Hue, row.Amount, row.Price, BuyName(row, packet), false);
                }
                continue;
            }
            UOLoginNet.CopyContents(box, _rows);
            if (graphic != 0x2AF8) _rows.Reverse();
            for (var i = 0; i < _rows.Count; i++) {
                var row = _rows[i];
                AddItem(row.Serial, row.Graphic, row.Hue, row.Amount, row.Price, BuyName(row, row.Name), false);
            }
        }
        // 0x74 can open the buy window before 0x24. CopyLastBuy is that priced bag when the layer walk found nothing.
        if (_shopItems.Count == 0 && UOLoginNet.CopyLastBuy(LocalSerial, _rows)) {
            for (var i = 0; i < _rows.Count; i++) {
                var packet = i < names.Count ? names[i] : "";
                var row = _rows[i];
                AddItem(row.Serial, row.Graphic, row.Hue, row.Amount, row.Price, BuyName(row, packet), false);
            }
        }
    }

    void RefreshBuy() {
        // ClassicUO BuyList writes Price onto the item. The shop row copied Price at AddItem, so a price that arrives after the open is copied here while the cart is empty.
        if (!IsBuyGump || _transactionItems.Count != 0) return;
        if (!UOLoginNet.CopyLastBuy(LocalSerial, _rows)) return;
        var names = UOGamePackets.BuyNames;
        for (var i = 0; i < _rows.Count; i++) {
            var row = _rows[i];
            if (!_shopItems.TryGetValue(row.Serial, out var shopItem)) continue;
            if (shopItem.Price != row.Price) shopItem.SetPrice(row.Price);
            var packet = i < names.Count ? names[i] : "";
            var name = BuyName(row, packet);
            if (!string.IsNullOrEmpty(name)) shopItem.SetName(name, false);
        }
    }

    void RefreshNames() {
        // ClassicUO MegaCliloc calls ShopGump.SetNameTo when the item is in a buy list.
        if (!IsBuyGump) return;
        foreach (var shopItem in _shopItems.Values) {
            if (!UOLoginNet.TryProperties(shopItem.LocalSerial, out var name, out _) || string.IsNullOrEmpty(name)) continue;
            shopItem.SetName(name, false);
        }
    }

    public void AddItem(uint serial, ushort graphic, ushort hue, ushort amount, uint price, string name, bool fromcliloc) {
        var count = _shopScrollArea.Children.Count - 1;
        var y = count > 0 ? _shopScrollArea.Children[count].Y + _shopScrollArea.Children[count].Height : 0;
        var shopItem = new ShopItem(this, serial, graphic, hue, amount, price, name) {
            X = 5,
            Y = y + 2,
            NameFromCliloc = fromcliloc,
            InBuyGump = IsBuyGump
        };
        _shopScrollArea.Add(shopItem);
        _shopItems.Add(serial, shopItem);
    }

    public void SetNameTo(uint serial, string name) {
        if (!string.IsNullOrEmpty(name) && _shopItems.TryGetValue(serial, out var shopItem))
            shopItem.SetName(name, false);
    }

    public override void Update() {
        if (IsDisposed) return;
        if (!_filled) Fill();
        else {
            RefreshBuy();
            RefreshNames();
        }

        var steps = Mouse.LDragOffset.Y;
        var held = _expander != null && !_expander.IsDisposed && Mouse.LButtonPressed && UIManager.LastControlMouseDown(1) == _expander;
        if (held && !_isPressing) {
            _isPressing = true;
            _initialHeight = _leftMiddle.Height;
            _initialHeightRight = _rightMiddle.Height;
        }
        if (!held) _isPressing = false;

        if (_isPressing && steps != 0) {
            _leftMiddle.Height = _initialHeight + steps;
            if (_leftMiddle.Height < _minHeight) _leftMiddle.Height = _minHeight;
            else if (_leftMiddle.Height > 640) _leftMiddle.Height = 640;

            _rightMiddle.Height = _initialHeightRight + steps;
            if (_rightMiddle.Height < _minHeightRight) _rightMiddle.Height = _minHeightRight;
            else if (_rightMiddle.Height > 640 - LEFT_TOP_HEIGHT) _rightMiddle.Height = 640 - LEFT_TOP_HEIGHT;

            UOSettings.Set("VendorGumpHeight", _leftMiddle.Height);

            _leftBottom.Y = _leftMiddle.Y + _leftMiddle.Height;
            if (_expander != null) _expander.Y = _leftBottom.Y + _leftBottom.Height - 5;
            _rightBottom.Y = _rightMiddle.Y + _rightMiddle.Height;

            _shopScrollArea.Height = _leftMiddle.Height + 50;
            _shopScrollArea.ScrollMaxHeight = _leftMiddle.Height;

            _transactionDataBox.Height = _transactionScrollArea.Height = _rightMiddle.Height;
            _totalLabel.Y = _rightBottom.Y + _rightBottom.Height - RIGHT_OFFSET * 3 + 15;
            _accept.Y = _clear.Y = (_rightBottom.Y + _rightBottom.Height) - 50;
            _leftDown.Y = _leftBottom.Y;
            _rightDown.Y = _rightBottom.Y;

            if (_playerGoldLabel != null) _playerGoldLabel.Y = _totalLabel.Y;

            _transactionDataBox.ReArrangeChildren();
            WantUpdateSize = true;
        }

        if (_shopItems.Count == 0) {
            Dispose();
            return;
        }

        if (_buttonScroll != ButtonScroll.None) ProcessListScroll();

        if (_updateTotal) {
            long sum = 0;
            foreach (var t in _transactionItems.Values) sum += t.Amount * t.Price;
            _totalLabel.Text = sum.ToString();
            _updateTotal = false;
        }

        if (_playerGoldLabel != null) _playerGoldLabel.Text = PlayerGold();

        base.Update();
    }

    void ButtonMouseUp() => _buttonScroll = ButtonScroll.None;

    void ProcessListScroll() {
        if (Time.Ticks - _lastMouseEventTime >= SCROLL_DELAY) {
            switch (_buttonScroll) {
                case ButtonScroll.LeftScrollUp: _shopScrollArea.Scroll(true); break;
                case ButtonScroll.LeftScrollDown: _shopScrollArea.Scroll(false); break;
                case ButtonScroll.RightScrollUp: _transactionScrollArea.Scroll(true); break;
                case ButtonScroll.RightScrollDown: _transactionScrollArea.Scroll(false); break;
            }
            _lastMouseEventTime = Time.Ticks;
        }
    }

    void ShopItemDoubleClick(ShopItem shopItem) {
        if (shopItem.Amount <= 0) return;
        var total = GameController.Shift ? shopItem.Amount : 1;
        if (_transactionItems.TryGetValue(shopItem.LocalSerial, out var transactionItem)) transactionItem.Amount += total;
        else {
            transactionItem = new TransactionItem(shopItem.LocalSerial, shopItem.Graphic, shopItem.Hue, total, shopItem.Price, shopItem.ShopItemName);
            _transactionDataBox.Add(transactionItem);
            _transactionItems.Add(shopItem.LocalSerial, transactionItem);
            _transactionDataBox.WantUpdateSize = true;
            _transactionDataBox.ReArrangeChildren();
        }
        shopItem.Amount -= total;
        _updateTotal = true;
    }

    void TransactionDecrease(TransactionItem transactionItem) {
        var total = GameController.Shift ? transactionItem.Amount : 1;
        if (transactionItem.Amount > 0) {
            _shopItems[transactionItem.LocalSerial].Amount += total;
            transactionItem.Amount -= total;
        }
        if (transactionItem.Amount <= 0) RemoveTransactionItem(transactionItem);
        _updateTotal = true;
    }

    void RemoveTransactionItem(TransactionItem transactionItem) {
        _shopItems[transactionItem.LocalSerial].Amount += transactionItem.Amount;
        _transactionItems.Remove(transactionItem.LocalSerial);
        transactionItem.Dispose();
        _transactionDataBox.WantUpdateSize = true;
        _transactionDataBox.ReArrangeChildren();
        _updateTotal = true;
    }

    void TransactionIncrease(TransactionItem transactionItem) {
        if (_shopItems[transactionItem.LocalSerial].Amount > 0) {
            _shopItems[transactionItem.LocalSerial].Amount--;
            transactionItem.Amount++;
        }
        _updateTotal = true;
    }

    void Select(ShopItem sender) {
        // ClassicUO walks scroll-area grandchildren. Shop rows are direct children here, so the row itself is the hit.
        for (var i = 1; i < _shopScrollArea.Children.Count; i++)
            if (_shopScrollArea.Children[i] is ShopItem shopItem)
                shopItem.IsSelected = shopItem == sender;
    }

    public override void OnButtonClick(int buttonID) {
        switch ((Buttons)buttonID) {
            case Buttons.Accept:
                var items = new (uint serial, ushort amount)[_transactionItems.Count];
                var n = 0;
                foreach (var t in _transactionItems)
                    items[n++] = (t.Key, (ushort)t.Value.Amount);
                if (IsBuyGump) UOLoginNet.Send(OutgoingPackets.Send_BuyRequest(LocalSerial, items));
                else UOLoginNet.Send(OutgoingPackets.Send_SellRequest(LocalSerial, items));
                Dispose();
                break;
            case Buttons.Clear:
                var pending = new List<TransactionItem>(_transactionItems.Values);
                for (var i = 0; i < pending.Count; i++) RemoveTransactionItem(pending[i]);
                break;
        }
    }

    enum Buttons { Accept, Clear }

    static string PlayerGold() => UOLoginNet.TryPlayerStats(out var stats) ? stats.Gold.ToString() : "0";

    static void GumpSize(ushort graphic, out int w, out int h) {
        w = h = 0;
        var assets = UltimaOnline.Current?.Assets;
        if (assets != null && assets.TryGumpPixels(graphic, out _, out w, out h) && w > 0 && h > 0) return;
        GumpMetrics.TrySize(graphic, out w, out h);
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

    static bool PartialHue(ushort graphic) {
        var items = Tiles();
        return items != null && graphic < items.Length && items[graphic].IsPartialHue;
    }

    static int TileHeight(ushort graphic) {
        var items = Tiles();
        return items != null && graphic < items.Length ? items[graphic].Height : 0;
    }

    sealed class ShopHit : HitBox {
        readonly ShopGump _owner;
        readonly int _button;

        public ShopHit(ShopGump owner, int x, int y, int w, int h, string tooltip, float alpha, int button) : base(x, y, w, h, tooltip, alpha) {
            _owner = owner;
            _button = button;
        }

        public override void OnMouseUp(int x, int y, int button) {
            if (button == 1) _owner.OnButtonClick(_button);
        }
    }

    sealed class ScrollHit : HitBox {
        readonly ShopGump _owner;
        readonly ButtonScroll _scroll;

        public ScrollHit(ShopGump owner, int x, int y, int w, int h, string tooltip, float alpha, ButtonScroll scroll) : base(x, y, w, h, tooltip, alpha) {
            _owner = owner;
            _scroll = scroll;
        }

        public override void OnMouseDown(int x, int y, int button) {
            if (button == 1) _owner._buttonScroll = _scroll;
        }

        public override void OnMouseUp(int x, int y, int button) => _owner.ButtonMouseUp();
    }

    sealed class ShopItem : Control {
        readonly ShopGump _gump;
        readonly Label _amountLabel, _name;

        public ShopItem(ShopGump gump, uint serial, ushort graphic, ushort hue, int count, uint price, string name) {
            _gump = gump;
            LocalSerial = serial;
            Graphic = graphic;
            Hue = hue;
            Price = price;
            Name = name;
            AcceptMouseInput = true;
            CanMove = false;

            var line = new ResizePicLine(0x39) { X = 10, Width = 190 };
            Add(line);

            const int offY = 15;
            var itemName = CapWords(Name);
            if (!SerialHelper.IsValid(serial)) return;

            var subname = $"{itemName} at {Price}gp";
            Add(_name = new Label(subname, true, 0x219, 1) { X = 55, Y = offY });

            var height = Math.Max(_name.Height, 35) + 10;
            if (SerialHelper.IsItem(serial)) height = Math.Max(TileHeight(graphic), height);

            Add(_amountLabel = new Label(count.ToString(), true, 0x0219, 1) {
                X = 168,
                Y = offY + (height >> 2)
            });

            Width = 220;
            Height = Math.Max(50, height) + line.Height;
            WantUpdateSize = false;

            if (UOLoginNet.TooltipsEnabled) SetTooltip(LocalSerial);
            Amount = count;
        }

        internal string ShopItemName => _name?.Text ?? "";

        public int Amount {
            get => _amountLabel == null ? 0 : int.Parse(_amountLabel.Text);
            set { if (_amountLabel != null) _amountLabel.Text = value.ToString(); }
        }

        public bool IsSelected {
            set {
                for (var i = 0; i < Children.Count; i++)
                    if (Children[i] is Label label) label.Hue = (ushort)(value ? 0x0021 : 0x0219);
            }
        }

        public uint Price { get; private set; }
        public ushort Hue { get; }
        public ushort Graphic { get; }
        public string Name { get; }
        public bool NameFromCliloc { get; set; }
        public bool InBuyGump { get; set; }
        string _shown;

        public void SetPrice(uint price) {
            Price = price;
            if (_name == null || _shown == null) return;
            _name.Text = $"{_shown} at {Price}gp";
        }

        public void SetName(string s, bool new_name) {
            if (_name == null) return;
            _shown = s;
            _name.Text = new_name ? $"{s}: {Price}" : $"{s} at {Price}gp";
            WantUpdateSize = false;
        }

        public override void OnMouseUp(int x, int y, int button) {
            if (button == 1) _gump.Select(this);
        }

        public override bool OnMouseDoubleClick(int x, int y, int button) {
            _gump.ShopItemDoubleClick(this);
            return true;
        }

        public override bool Draw(int x, int y) {
            if (IsDisposed || !IsVisible) return false;
            var assets = UltimaOnline.Current?.Assets;
            var sink = GumpArt.Sink;
            if (assets != null && sink != null) {
                if (InBuyGump && SerialHelper.IsMobile(LocalSerial)) DrawBody(assets, sink, x, y);
                else DrawArt(assets, sink, x, y);
            }
            return base.Draw(x, y);
        }

        void DrawBody(Assets assets, IGumpArt sink, int x, int y) {
            var graphic = Graphic;
            var group = assets.GroupFor(graphic, false, false, false, false, false, 0);
            if (!assets.TryBodyFrame(graphic, group, 1, 0, out var px, out var w, out var h, out _, out _) || px == null) {
                if (!assets.TryBodyFrame(0, 4, 1, 0, out px, out w, out h, out _, out _) || px == null) return;
                graphic = 0;
            }
            var dw = Math.Min(w, 45);
            var dh = Math.Min(h, 45);
            var shown = Tint(px, w, h, Hue, PartialHue(Graphic));
            var key = unchecked((int)(0x58100000u | graphic | ((uint)(Hue & 0x3FFF) << 16)));
            sink.DrawRaw(key, x - 3, y + 5 + 15, dw, dh, shown, w, h);
        }

        void DrawArt(Assets assets, IGumpArt sink, int x, int y) {
            var id = (Graphic & 0x7FFF) + 0x4000;
            if (id > 0xFFFF || !assets.TryArtPixels(id, out var px, out var w, out var h) || px == null) return;
            RealArtBounds(px, w, h, out var rx, out var ry, out var rw, out var rh);
            if (rw <= 0 || rh <= 0) { rx = 0; ry = 0; rw = w; rh = h; }
            const int RECT_SIZE = 50;
            var originalW = RECT_SIZE;
            var originalH = Height;
            var pointX = 0;
            var pointY = 0;
            if (rw < RECT_SIZE) {
                originalW = rw;
                pointX = (RECT_SIZE >> 1) - (originalW >> 1);
            }
            if (rh < Height) {
                originalH = rh;
                pointY = (Height >> 1) - (originalH >> 1);
            }
            var crop = Crop(px, w, h, rx, ry, rw, rh);
            var shown = Tint(crop, rw, rh, Hue, PartialHue(Graphic));
            var key = unchecked((int)(0x58200000u | Graphic | ((uint)(Hue & 0x3FFF) << 16)));
            sink.DrawRaw(key, x + pointX - 5, y + pointY + 10, originalW, originalH, shown, rw, rh);
        }
    }

    sealed class TransactionItem : Control {
        readonly Label _amountLabel;
        readonly Button _buttonAdd, _buttonRemove;
        int _status;
        uint _t0;
        bool _pressedAdd, _pressedRemove;
        int _stepsDone = 1, _stepChanger = 1;

        public TransactionItem(uint serial, ushort graphic, ushort hue, int amount, uint price, string realname) {
            LocalSerial = serial;
            Graphic = graphic;
            Hue = hue;
            Price = price;
            AcceptMouseInput = true;
            CanMove = false;

            var l = new Label(realname, true, 0x021F, 1) { X = 50, Y = 0 };
            Add(l);
            Add(_amountLabel = new Label(amount.ToString(), true, 0x021F, 1) { X = 10, Y = 0 });

            var add = new Button(0, 0x37, 0x37) { X = 190, Y = 5, ButtonAction = ButtonAction.Activate, ContainsByBounds = true };
            _buttonAdd = add.IsDisposed ? null : add;
            if (_buttonAdd != null) Add(_buttonAdd);
            var remove = new Button(1, 0x38, 0x38) { X = 210, Y = 5, ButtonAction = ButtonAction.Activate, ContainsByBounds = true };
            _buttonRemove = remove.IsDisposed ? null : remove;
            if (_buttonRemove != null) Add(_buttonRemove);

            Width = 245;
            Height = l.Height;
            WantUpdateSize = false;
            Amount = amount;
        }

        public ushort Graphic { get; }
        public ushort Hue { get; }
        public uint Price { get; }

        public int Amount {
            get => int.Parse(_amountLabel.Text);
            set => _amountLabel.Text = value.ToString();
        }

        public override void OnMouseDown(int x, int y, int button) {
            if (button != 1) return;
            var hit = UIManager.LastControlMouseDown(1);
            if (hit == _buttonAdd) {
                _pressedAdd = true;
                _stepChanger = 0;
                _status = 2;
                _t0 = Time.Ticks + 500;
            }
            else if (hit == _buttonRemove) {
                _pressedRemove = true;
                _stepChanger = 0;
                _status = 2;
                _t0 = Time.Ticks + 500;
            }
        }

        public override void OnMouseUp(int x, int y, int button) {
            _pressedAdd = false;
            _pressedRemove = false;
            _status = 0;
            _stepsDone = _stepChanger = 1;
        }

        public override void Update() {
            // ClassicUO repeats while the pointer stays on the held plus or minus. GameX delivers the press to the Button, so Update reads LastControlMouseDown. OnMouseOver is not added.
            const int increm = 45;
            var down = UIManager.LastControlMouseDown(1);
            var held = Mouse.LButtonPressed && (down == _buttonAdd || down == _buttonRemove);
            if (held && _status != 2) {
                _pressedAdd = down == _buttonAdd;
                _pressedRemove = down == _buttonRemove;
                _stepChanger = 0;
                _status = 2;
                _t0 = Time.Ticks + 500;
            }
            else if (!held && _status != 0) {
                _pressedAdd = false;
                _pressedRemove = false;
                _status = 0;
                _stepsDone = _stepChanger = 1;
            }
            if (_status == 2 && Time.Ticks > _t0) {
                if (_pressedAdd && UIManager.MouseOverControl == _buttonAdd) {
                    _t0 = Time.Ticks + (uint)(increm - _stepChanger);
                    OnButtonClick(0);
                    _stepsDone++;
                    if (_stepChanger < increm && _stepsDone % 3 == 0) _stepChanger += 2;
                }
                else if (_pressedRemove && UIManager.MouseOverControl == _buttonRemove) {
                    _t0 = Time.Ticks + (uint)(increm - _stepChanger);
                    OnButtonClick(1);
                    _stepsDone++;
                    if (_stepChanger < increm && _stepsDone % 3 == 0) _stepChanger += 2;
                }
            }
            base.Update();
        }

        public override void OnButtonClick(int buttonID) {
            ShopGump gump = null;
            for (var p = Parent; p != null; p = p.Parent)
                if (p is ShopGump found) { gump = found; break; }
            if (gump == null) return;
            if (buttonID == 0) gump.TransactionIncrease(this);
            else if (buttonID == 1) gump.TransactionDecrease(this);
        }
    }

    sealed class ResizePicLine : Control {
        readonly ushort _graphic;

        public ResizePicLine(ushort graphic) {
            _graphic = graphic;
            CanMove = true;
            CanCloseWithRightClick = true;
            AcceptMouseInput = false;
            GumpSize(graphic, out _, out var h0);
            GumpSize((ushort)(graphic + 1), out _, out var h1);
            GumpSize((ushort)(graphic + 2), out _, out var h2);
            Height = Math.Max(h0, Math.Max(h1, h2));
        }

        public override bool Draw(int x, int y) {
            if (IsDisposed || !IsVisible) return false;
            GumpSize(_graphic, out var w0, out _);
            GumpSize((ushort)(_graphic + 2), out var w2, out _);
            GumpSize((ushort)(_graphic + 1), out _, out var h1);
            GumpArtDraw.Pic(_graphic, x, y, w0, Height, false);
            var middleWidth = Width - w0 - w2;
            if (middleWidth > 0) GumpArtDraw.Pic((ushort)(_graphic + 1), x + w0, y, middleWidth, h1, true);
            GumpArtDraw.Pic((ushort)(_graphic + 2), x + Width - w2, y, w2, Height, false);
            return base.Draw(x, y);
        }
    }

    sealed class GumpPicTexture : Control {
        readonly bool _tiled;
        readonly ushort _graphic;
        readonly int _rx, _ry, _rw, _rh;
        byte[] _slice;
        int _sliceKey;

        public GumpPicTexture(ushort graphic, int x, int y, int rx, int ry, int rw, int rh, bool tiled) {
            CanMove = true;
            AcceptMouseInput = true;
            _graphic = graphic;
            _rx = rx;
            _ry = ry;
            _rw = rw;
            _rh = rh;
            X = x;
            Y = y;
            Width = rw;
            Height = rh;
            WantUpdateSize = false;
            _tiled = tiled;
        }

        public override bool Draw(int x, int y) {
            if (IsDisposed || !IsVisible) return false;
            var sink = GumpArt.Sink;
            var assets = UltimaOnline.Current?.Assets;
            if (sink != null && assets != null && assets.TryGumpPixels(_graphic, out var px, out var gw, out var gh) && px != null) {
                if (_slice == null) {
                    _slice = Crop(px, gw, gh, _rx, _ry, _rw, _rh);
                    _sliceKey = unchecked((int)(0x58000000u | ((uint)_graphic << 12) | (uint)(_ry & 0x0FFF)));
                }
                if (!_tiled) sink.DrawRaw(_sliceKey, x, y, Width, Height, _slice, _rw, _rh);
                else Tile(sink, x, y);
            }
            return base.Draw(x, y);
        }

        void Tile(IGumpArt sink, int x, int y) {
            if (_rw <= 0 || _rh <= 0 || _slice == null) return;
            for (var dy = 0; dy < Height; dy += _rh) {
                var dh = Math.Min(_rh, Height - dy);
                for (var dx = 0; dx < Width; dx += _rw) {
                    var dw = Math.Min(_rw, Width - dx);
                    if (dw == _rw && dh == _rh) sink.DrawRaw(_sliceKey, x + dx, y + dy, dw, dh, _slice, _rw, _rh);
                    else {
                        var part = Crop(_slice, _rw, _rh, 0, 0, dw, dh);
                        var key = unchecked(_sliceKey + ((dh & 0xFF) << 4) + (dw & 0x0F) + 1);
                        sink.DrawRaw(key, x + dx, y + dy, dw, dh, part, dw, dh);
                    }
                }
            }
        }
    }

    static byte[] Crop(byte[] src, int sw, int sh, int x, int y, int w, int h) {
        if (src == null || w <= 0 || h <= 0) return [];
        if (x < 0) { w += x; x = 0; }
        if (y < 0) { h += y; y = 0; }
        if (x + w > sw) w = sw - x;
        if (y + h > sh) h = sh - y;
        if (w <= 0 || h <= 0) return [];
        var dest = new byte[w * h * 2];
        for (var row = 0; row < h; row++)
            Buffer.BlockCopy(src, ((y + row) * sw + x) * 2, dest, row * w * 2, w * 2);
        return dest;
    }

    static void RealArtBounds(byte[] px, int w, int h, out int x, out int y, out int rw, out int rh) {
        var minX = w;
        var minY = h;
        var maxX = 0;
        var maxY = 0;
        for (var py = 0; py < h; py++) {
            for (var px0 = 0; px0 < w; px0++) {
                var i = (py * w + px0) * 2;
                if (i + 1 >= px.Length) continue;
                if ((px[i + 1] & 0x80) == 0) continue;
                if (px0 < minX) minX = px0;
                if (px0 > maxX) maxX = px0;
                if (py < minY) minY = py;
                if (py > maxY) maxY = py;
            }
        }
        x = minX;
        y = minY;
        rw = maxX - minX;
        rh = maxY - minY;
    }

    static byte[] Tint(byte[] src, int w, int h, ushort hue, bool partial) {
        if (hue == 0 || src == null) return src;
        var count = w * h;
        if (w <= 0 || h <= 0 || src.Length < count * 2) return src;
        var assets = UltimaOnline.Current?.Assets;
        var index = hue & 0x3FFF;
        if (index != 0) index--;
        ushort[] ramp = null;
        var useRamp = index != 0 && assets != null && assets.TryHueRamp(index, out ramp) && ramp != null && ramp.Length >= 32;
        var scale = hue & 31;
        var dest = new byte[count * 2];
        for (var i = 0; i < count; i++) {
            var c = (ushort)(src[i * 2] | (src[i * 2 + 1] << 8));
            if (c != 0) {
                var r = (c >> 10) & 31;
                var g = (c >> 5) & 31;
                var b = c & 31;
                if (useRamp) {
                    if (!partial || (r == g && g == b)) {
                        var idx = r > g ? r : g;
                        if (b > idx) idx = b;
                        c = ramp[idx];
                        if (c != 0) c |= 0x8000;
                    }
                }
                else if (scale != 0 && (!partial || (r == g && g == b))) {
                    r = r * scale / 31;
                    g = g * scale / 31;
                    b = b * scale / 31;
                    c = (ushort)(((c & 0x8000) != 0 ? 0x8000 : 0) | (r << 10) | (g << 5) | b);
                }
            }
            dest[i * 2] = (byte)c;
            dest[i * 2 + 1] = (byte)(c >> 8);
        }
        return dest;
    }
}
