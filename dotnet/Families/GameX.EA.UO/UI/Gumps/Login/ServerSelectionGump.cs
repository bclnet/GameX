// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System.Net;
using System.Net.NetworkInformation;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO ServerSelectionGump. Rows come from LoginScene.Servers.
/// Next and Earth select a server when the login socket has a list; otherwise they jump to character selection.
/// Prev goes to Main. Each row pings the 0xA8 address every 2000 ms, matching ClassicUO ServerListEntry.DoPing.
/// </summary>
public class ServerSelectionGump : Gump {
    readonly LoginScene _scene;
    readonly string[] _servers;

    public ServerSelectionGump(World world, LoginScene scene) : base(world, 0, 0) {
        _scene = scene;
        _servers = scene.Servers ?? [];
        CanCloseWithRightClick = false;
        AcceptKeyboardInput = true;

        Add(new Button((int)Buttons.Prev, 0x15A1, 0x15A3, 0x15A2) {
            X = 586, Y = 445, ButtonAction = ButtonAction.Activate,
        });
        Add(new Button((int)Buttons.Next, 0x15A4, 0x15A6, 0x15A5) {
            X = 610, Y = 445, ButtonAction = ButtonAction.Activate,
        });

        bool unicode;
        byte font;
        ushort hue;
        var version = UltimaOnline.Current?.Version ?? 0;
        if (version >= ClientVersion.CV_500A) {
            unicode = true;
            font = 1;
            hue = 0xFFFF;
        }
        else {
            unicode = false;
            font = 9;
            hue = 0x0481;
        }

        Add(new Label(version >= ClientVersion.CV_500A ? UOGamePackets.ClilocText(1044579) : "Select which shard to play on:", unicode, hue, font) { X = 155, Y = 70 });
        Add(new Label(version >= ClientVersion.CV_500A ? UOGamePackets.ClilocText(1044577) : "Latency:", unicode, hue, font) { X = 400, Y = 70 });
        Add(new Label(version >= ClientVersion.CV_500A ? UOGamePackets.ClilocText(1044578) : "Packet Loss:", unicode, hue, font) { X = 470, Y = 70 });
        Add(new Label(version >= ClientVersion.CV_500A ? UOGamePackets.ClilocText(1044580) : "Sort by:", unicode, hue, font) { X = 153, Y = 368 });
        Add(new Button((int)Buttons.SortTimeZone, 0x093B, 0x093C, 0x093D) { X = 230, Y = 366 });
        Add(new Button((int)Buttons.SortFull, 0x093E, 0x093F, 0x0940) { X = 338, Y = 366 });
        Add(new Button((int)Buttons.SortConnection, 0x0941, 0x0942, 0x0943) { X = 446, Y = 366 });
        Add(new GumpPic(150, 390, 0x0589, 0));
        Add(new Button((int)Buttons.Earth, 0x15E8, 0x15EA, 0x15E9) {
            X = 160, Y = 400, ButtonAction = ButtonAction.Activate,
        });
        Add(new ResizePic(0x0DAC) { X = 150, Y = 90, Width = 393 - 14, Height = 271 });

        // ClassicUO ServerSelectionGump puts every row in a ScrollArea at 150, 90, 393 by 271.
        var scroll = new ScrollArea(150, 90, 393, 271, true);
        scroll.ScissorRectangle.Y = 16;
        scroll.ScissorRectangle.Height = -32;
        var box = new DataBox(0, 0, 1, 1) { WantUpdateSize = true };
        for (var i = 0; i < _servers.Length; i++) {
            var name = _servers[i];
            if (string.IsNullOrEmpty(name)) continue;
            box.Add(new ServerHit(this, i, name));
        }
        box.ReArrangeChildren();
        Add(scroll);
        scroll.Add(box);
        if (_servers.Length != 0) {
            var index = UOLoginSettings.ServerIndex(_servers);
            Add(new Label(_servers[index], false, 0x0481, 9) { X = 243, Y = 420 });
        }
    }

    public override void OnButtonClick(int buttonID) {
        switch ((Buttons)buttonID) {
            case Buttons.Prev:
                _scene.StepBack();
                break;
            case Buttons.Next:
            case Buttons.Earth:
                // ClassicUO Next and Earth select only when the server list is not empty.
                if (_servers.Length != 0 && UOLoginNet.Started) {
                    var index = UOLoginSettings.ServerIndex(_servers);
                    SelectServer(index);
                }
                break;
        }
    }

    void SelectServer(int index) {
        var name = _servers[index];
        _scene.ServerName = name;
        UOLoginSettings.NoteServer(name, index);
        UOLoginNet.SelectServer(index);
        _scene.CurrentLoginStep = LoginSteps.LoginInToServer;
    }

    sealed class ServerHit : Control {
        readonly ServerSelectionGump _gump;
        readonly int _index;
        readonly HoveredLabel _name;
        readonly HoveredLabel _ping;
        readonly HoveredLabel _loss;
        uint _address;
        readonly Ping _pinger = new Ping();
        readonly bool[] _last10 = new bool[10];
        readonly byte[] _buff = new byte[32];
        readonly PingOptions _options = new PingOptions(64, true);
        int _resultIndex;
        bool _sending;
        uint _pingCheckTime;
        int _pingMs = -1;
        int _packetLoss;
        IPStatus _pingStatus;

        public ServerHit(ServerSelectionGump gump, int index, string name) {
            _gump = gump;
            _index = index;
            _address = UOLoginNet.ServerAddress(index);
            Width = 370;
            Height = 25;
            AcceptMouseInput = true;
            // ClassicUO ServerEntryGump name is HoveredLabel at X 74, normal 0x034F, selected 0x0021, font 5.
            _name = new HoveredLabel(name, false, 0x034F, 0x0021, 0x0021, font: 5) { X = 74, AcceptMouseInput = false };
            Add(_name);
            // ClassicUO ServerEntryGump ping at X 250 and packet loss at X 320.
            _ping = new HoveredLabel("-", false, 0x034F, 0x0021, 0x0021, font: 5) { X = 250, AcceptMouseInput = false };
            Add(_ping);
            _loss = new HoveredLabel("-", false, 0x034F, 0x0021, 0x0021, font: 5) { X = 320, AcceptMouseInput = false };
            Add(_loss);
            _pinger.PingCompleted += OnPingCompleted;
        }

        public override void OnMouseEnter(int x, int y) {
            _name.IsSelected = true;
            _ping.IsSelected = true;
            _loss.IsSelected = true;
        }

        public override void OnMouseExit(int x, int y) {
            _name.IsSelected = false;
            _ping.IsSelected = false;
            _loss.IsSelected = false;
        }

        public override void OnMouseClick(int x, int y) => _gump.SelectServer(_index);

        public override void Update() {
            base.Update();
            if (_pingCheckTime < Time.Ticks) {
                _pingCheckTime = Time.Ticks + 2000;
                DoPing();
                switch (_pingStatus) {
                    case IPStatus.Success:
                        _ping.Text = _pingMs == -1 ? "-" : _pingMs.ToString();
                        break;
                    case IPStatus.DestinationNetworkUnreachable:
                    case IPStatus.DestinationHostUnreachable:
                    case IPStatus.DestinationProtocolUnreachable:
                    case IPStatus.DestinationPortUnreachable:
                    case IPStatus.DestinationUnreachable:
                        _ping.Text = "unreach.";
                        break;
                    case IPStatus.TimedOut:
                        _ping.Text = "time out";
                        break;
                    default:
                        _ping.Text = $"unk. [{(int)_pingStatus}]";
                        break;
                }
                _loss.Text = $"{_packetLoss}%";
            }
        }

        public override void Dispose() {
            _pinger.PingCompleted -= OnPingCompleted;
            if (_sending) {
                try { _pinger.SendAsyncCancel(); } catch { }
            }
            _pinger.Dispose();
            base.Dispose();
        }

        void DoPing() {
            if (_address == 0 || _sending) return;
            if (_resultIndex >= _last10.Length) _resultIndex = 0;
            try {
                // ClassicUO pings the little-endian address.
                var ip = new IPAddress(new byte[] {
                    (byte)(_address & 0xFF),
                    (byte)((_address >> 8) & 0xFF),
                    (byte)((_address >> 16) & 0xFF),
                    (byte)((_address >> 24) & 0xFF)
                });
                _pinger.SendAsync(ip, 1000, _buff, _options, _resultIndex++);
                _sending = true;
            }
            catch {
                // ClassicUO DoPing clears the address when SendAsync throws.
                _address = 0;
            }
        }

        void OnPingCompleted(object sender, PingCompletedEventArgs e) {
            var index = e.UserState is int i ? i : 0;
            if (e.Reply != null) {
                _pingMs = (int)e.Reply.RoundtripTime;
                _pingStatus = e.Reply.Status;
                if ((uint)index < (uint)_last10.Length) _last10[index] = e.Reply.Status == IPStatus.Success;
            }
            var loss = 0;
            for (var n = 0; n < _resultIndex; n++)
                if (!_last10[n]) loss++;
            // ClassicUO ServerListEntry.PingerOnPingCompleted integer divide.
            _packetLoss = (loss < 1 ? 1 : loss) / (_resultIndex < 1 ? 1 : _resultIndex) * 100;
            _sending = false;
        }
    }

    enum Buttons { Prev, Next, SortTimeZone, SortFull, SortConnection, Earth }
}
