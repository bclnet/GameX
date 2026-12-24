// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System.IO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO graphic MenuGump. A double-click on the art sends 0x7D. Right-click sends code 0.
/// A graphic whose art width or height is 0 is skipped. The reply index stays the packet index.
/// </summary>
public sealed class MenuGump : Gump {
    readonly ContainerHorizontal _container;
    readonly HSliderBar _slider;
    bool _isDown, _isLeft, _sent;

    public MenuGump(World world, UOMenu menu) : base(world, menu.Serial, menu.Id) {
        X = 100;
        Y = 100;
        CanMove = true;
        AcceptMouseInput = true;
        CanCloseWithRightClick = true;
        IsFromServer = true;
        Add(new GumpPic(0, 0, 0x0910, 0));
        Add(new ColorBox(217, 49, 1) { X = 40, Y = 42 });
        Add(new Label(string.IsNullOrEmpty(menu.Name) ? "" : menu.Name, false, 0x0386, 1) { X = 39, Y = 18 });
        _container = new ContainerHorizontal {
            X = 40,
            Y = 42,
            Width = 217,
            Height = 49,
            WantUpdateSize = false,
        };
        Add(_container);
        Add(_slider = new HSliderBar(40, _container.Y + _container.Height + 12, 217, 0, 1, 0, HSliderBarStyle.MetalWidgetRecessedBar));
        _slider.ValueChanged += (_, _) => _container.Value = _slider.Value;
        var left = new MenuArrow(25, 60, 10, 15);
        left.Held += () => { _isDown = true; _isLeft = true; };
        left.Released += () => _isDown = false;
        Add(left);
        var right = new MenuArrow(260, 60, 10, 15);
        right.Held += () => { _isDown = true; _isLeft = false; };
        right.Released += () => _isDown = false;
        Add(right);
        var posX = 0;
        var assets = UltimaOnline.Current?.Assets;
        for (var i = 0; i < menu.Entries.Length; i++) {
            var e = menu.Entries[i];
            var file = (e.Graphic & 0x7FFF) + 0x4000;
            if (assets == null || file > 0xFFFF || !assets.TryArtPixels(file, out _, out var w, out var h) || w == 0 || h == 0) continue;
            var posY = h >= 47 ? 0 : (47 - h) >> 1;
            _container.Add(new ItemView(this, e.Graphic, e.Hue, e.Name, (ushort)(i + 1)) { X = posX, Y = posY });
            posX += w;
        }
        _container.CalculateWidth();
        _slider.MaxValue = _container.MaxValue;
    }

    public override void Update() {
        base.Update();
        if (_isDown) _container.Value += _isLeft ? -1 : 1;
    }

    public override void CloseWithRightClick() {
        if (!CanCloseWithRightClick || IsDisposed) return;
        // ClassicUO sends the cancel after the gump closes. Reply sends, then disposes.
        Reply(0, 0, 0);
    }

    internal void Reply(ushort code, ushort graphic, ushort hue) {
        if (_sent || IsDisposed) return;
        _sent = true;
        UOLoginNet.ReplyMenu(LocalSerial, (ushort)ServerSerial, code, graphic, hue);
        Dispose();
    }

    sealed class MenuArrow : HitBox {
        public MenuArrow(int x, int y, int w, int h) : base(x, y, w, h, null, 0f) { }
        public System.Action Held;
        public System.Action Released;
        public override void OnMouseDown(int x, int y, int button) => Held?.Invoke();
        public override void OnMouseUp(int x, int y, int button) => Released?.Invoke();
    }

    sealed class ItemView : Control {
        readonly MenuGump _owner;
        readonly ushort _graphic, _hue, _index;
        readonly bool _partial;

        public ItemView(MenuGump owner, ushort graphic, ushort hue, string name, ushort index) {
            _owner = owner;
            _graphic = graphic;
            _hue = hue;
            _index = index;
            AcceptMouseInput = true;
            WantUpdateSize = true;
            var assets = UltimaOnline.Current?.Assets;
            var file = (graphic & 0x7FFF) + 0x4000;
            if (assets != null && file <= 0xFFFF && assets.TryArtPixels(file, out _, out var w, out var h)) {
                Width = w;
                Height = h;
            }
            _partial = Partial(graphic);
            SetTooltip(name);
        }

        public override bool Draw(int x, int y) {
            if (IsDisposed || !IsVisible) return false;
            if (_graphic != 0) {
                var assets = UltimaOnline.Current?.Assets;
                var file = (_graphic & 0x7FFF) + 0x4000;
                if (assets != null && file <= 0xFFFF && assets.TryArtPixels(file, out var src, out var w, out var h) && src != null && w > 0 && h > 0)
                    GumpArt.Sink?.DrawRaw(file | (_hue << 16), x, y, w, h, Tint(src, w, h, _hue, _partial), w, h);
            }
            return base.Draw(x, y);
        }

        public override bool OnMouseDoubleClick(int x, int y, int button) {
            _owner.Reply(_index, _graphic, _hue);
            return true;
        }

        static bool Partial(ushort graphic) {
            var items = Items();
            graphic = (ushort)(graphic & 0x7FFF);
            return items != null && graphic < items.Length && items[graphic].IsPartialHue;
        }

        static Binary_TileData.ItemData[] _items;
        static bool _itemsMiss;

        static Binary_TileData.ItemData[] Items() {
            if (_items != null || _itemsMiss) return _items;
            var root = UltimaOnline.Current?.ClientPath;
            if (string.IsNullOrEmpty(root)) return null;
            _itemsMiss = true;
            try {
                var path = Path.Combine(root, "tiledata.mul");
                if (!File.Exists(path)) return null;
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var r = new BinaryReader(fs);
                _items = new Binary_TileData(r).ItemDatas;
            }
            catch { _items = null; }
            return _items;
        }

        static byte[] Tint(byte[] src, int width, int height, ushort hue, bool partial) {
            var index = (ushort)(hue & 0x3FFF);
            var onlyGray = partial || (hue & 0x8000) != 0;
            var assets = UltimaOnline.Current?.Assets;
            if (index != 0) index--;
            if (index == 0 || assets == null || !assets.TryHueRamp(index, out var ramp) || ramp == null) return src;
            var count = width * height;
            var dest = new byte[count * 2];
            for (var i = 0; i < count; i++) {
                var c = (ushort)(src[i * 2] | (src[i * 2 + 1] << 8));
                if (c != 0) {
                    var r = (c >> 10) & 31;
                    var g = (c >> 5) & 31;
                    var b = c & 31;
                    if (!onlyGray || (r == g && g == b)) {
                        c = ramp[System.Math.Max(r, System.Math.Max(g, b))];
                        if (c != 0) c |= 0x8000;
                    }
                }
                dest[i * 2] = (byte)c;
                dest[i * 2 + 1] = (byte)(c >> 8);
            }
            return dest;
        }
    }

    sealed class ContainerHorizontal : Control {
        int _value;

        public int Value {
            get => _value;
            set {
                if (value < 0) value = 0;
                else if (value > MaxValue) value = MaxValue;
                _value = value;
            }
        }

        public int MaxValue { get; private set; }

        public override void Update() {
            Place();
            base.Update();
        }

        public override bool Draw(int x, int y) {
            if (IsDisposed || !IsVisible) return false;
            var width = 0;
            var maxWidth = Value + Width;
            var drawOnly1 = true;
            foreach (var child in Children) {
                if (!child.IsVisible) continue;
                child.X = width - Value;
                // ClassicUO draws the art at the container y. ItemView ignores its own Y.
                if (width + child.Width <= Value) { }
                else if (width + child.Width <= maxWidth) child.Draw(child.X + x, y);
                else if (drawOnly1) {
                    child.Draw(child.X + x, y);
                    drawOnly1 = false;
                }
                width += child.Width;
            }
            return true;
        }

        void Place() {
            var width = 0;
            foreach (var child in Children) {
                if (!child.IsVisible) continue;
                child.X = width - Value;
                width += child.Width;
            }
        }

        public void CalculateWidth() {
            var sum = 0;
            foreach (var child in Children) sum += child.Width;
            MaxValue = sum - Width;
            if (MaxValue < 0) MaxValue = 0;
        }
    }
}

/// <summary>
/// ClassicUO GrayMenuGump. Cancel sends 0. Continue sends the checked radio, 1-based.
/// Right-click does not close. A missing radio sends nothing.
/// </summary>
public sealed class GrayMenuGump : Gump {
    readonly ResizePic _resizePic;
    bool _sent;

    public GrayMenuGump(World world, UOMenu menu) : base(world, menu.Serial, menu.Id) {
        CanMove = true;
        AcceptMouseInput = true;
        CanCloseWithRightClick = false;
        IsFromServer = true;
        Add(_resizePic = new ResizePic(0x13EC) { Width = 400, Height = 111111 });
        var label = new Label(string.IsNullOrEmpty(menu.Name) ? "" : menu.Name, false, 0x0386, 1) { X = 20, Y = 16 };
        Add(label);
        Width = _resizePic.Width;
        Height = label.Height;
        var s = Mouse.Current;
        var bw = s.BufW > 0 ? s.BufW : 640;
        var bh = s.BufH > 0 ? s.BufH : 480;
        X = (bw >> 1) - 200;
        Y = (bh >> 1) - ((121 + menu.Entries.Length * 21) >> 1);
        var offsetY = 35 + Height;
        var gumpHeight = 70 + offsetY;
        for (var i = 0; i < menu.Entries.Length; i++) {
            var radio = new RadioButton(0, 0x138A, 0x138B, menu.Entries[i].Name, 1, 0x0386, false, 330) {
                X = 50,
                Y = offsetY,
            };
            Add(radio);
            var addHeight = radio.Height;
            if (addHeight < 21) addHeight = 21;
            offsetY += addHeight - 1;
            gumpHeight += addHeight;
        }
        offsetY += 5;
        Add(new Button(0, 0x1450, 0x1451, 0x1450) { ButtonAction = ButtonAction.Activate, X = 70, Y = offsetY });
        Add(new Button(1, 0x13B2, 0x13B3, 0x13B2) { ButtonAction = ButtonAction.Activate, X = 200, Y = offsetY });
        _resizePic.Height = gumpHeight;
        Width = _resizePic.Width;
        Height = _resizePic.Height;
        WantUpdateSize = false;
    }

    public override void OnButtonClick(int buttonID) {
        if (_sent || IsDisposed) return;
        if (buttonID == 0) {
            Reply(0);
            return;
        }
        if (buttonID != 1) return;
        ushort index = 1;
        foreach (var child in Children) {
            if (child is not RadioButton radio || radio.IsDisposed) continue;
            if (radio.IsChecked) {
                Reply(index);
                return;
            }
            index++;
        }
    }

    void Reply(ushort code) {
        if (_sent || IsDisposed) return;
        _sent = true;
        UOLoginNet.Send(OutgoingPackets.Send_GrayMenuResponse(LocalSerial, (ushort)ServerSerial, code));
        Dispose();
    }
}
