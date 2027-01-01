// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO TopBarGump. Page 1 is the wide bar. Page 2 keeps the expand button and adds Info Bar, Counter, and Ignore.
/// Page 1 order is Map, Paperdoll, Backpack, Journal, Chat, Help, World Map, War, Debug, NetStats, then UOStore and GlobalChat from client 7.0.64.
/// Map opens MiniMapGump, or toggles an open MiniMapGump. Journal opens JournalGump. Button has no caption, so the names are labels.
/// Captions read cliloc through Binary_StringTable.GetString and keep the English name when that string is empty. World Map capitalizes each word of a non-empty cliloc.
/// Paperdoll unminimizes an open PaperdollGump. Backpack unminimizes an open ContainerGump. War calls ToggleWar.
/// Chat calls ChatGump.Toggle. Help sends the help request. World map opens WorldMapGump when none is open.
/// Info Bar calls InfoBarGump.Toggle. Counter calls CounterBarGump.Toggle. Ignore calls IgnoreManagerGump.Toggle.
/// Debug opens DebugGump at 100, 100, and a later click toggles IsVisible.
/// NetStats is the large button. It opens one NetworkStatsGump at 100, 100, and a later click toggles IsVisible.
/// UO Store sends Send_OpenUOStore from client 7.0.64. GlobalChat prints GlobalChat not implemented yet.
/// </summary>
public sealed class TopBarGump : Gump {
    const ushort SmallButton = 0x098B;
    const ushort LargeButton = 0x098D;
    int _page = 1;

    public TopBarGump(World world) : base(world, 0, 0) {
        CanMove = true;
        AcceptMouseInput = true;
        CanCloseWithRightClick = false;
        ActivePage = UOSettings.GetBool("TopbarGumpIsMinimized", false) ? 2 : 1;
        _page = ActivePage;
        LayerOrder = UILayer.Over;
        var pos = UOSettings.Get("TopbarGumpPosition", "0,0");
        var comma = pos.IndexOf(',');
        var px = 0;
        var py = 0;
        if (comma > 0 && int.TryParse(pos.Substring(0, comma).Trim(), out var sx) && int.TryParse(pos.Substring(comma + 1).Trim(), out var sy)) {
            px = sx;
            py = sy;
        }
        if (px < 0 || py < 0) {
            px = 0;
            py = 0;
            UOSettings.Set("TopbarGumpPosition", "0,0");
        }
        X = px;
        Y = py;

        var mini = new ResizePic(0x13BE) { Width = 30, Height = 27, AcceptMouseInput = true };
        Add(mini, 2);
        Add(new Button(0, 0x15A1, 0x15A1, 0x15A1) {
            X = 5, Y = 3, ToPage = 1, IsPageButton = true,
        }, 2);

        var smallWidth = WidthOf(SmallButton, 50);
        var largeWidth = WidthOf(LargeButton, 100);
        var background = new ResizePic(0x13BE) { Height = 27, AcceptMouseInput = true };
        Add(background, 1);
        Add(new Button(0, 0x15A4, 0x15A4, 0x15A4) {
            X = 5, Y = 3, ToPage = 2, IsPageButton = true,
        }, 1);

        var worldMap = Binary_StringTable.GetString(1015233);
        var x = 30;
        x = AddButton((int)Buttons.Map, SmallButton, smallWidth, Caption(3000430, "Map"), x);
        x = AddButton((int)Buttons.Paperdoll, LargeButton, largeWidth, Caption(3000133, "Paperdoll"), x);
        x = AddButton((int)Buttons.Backpack, LargeButton, largeWidth, Caption(3000431, "Inventory"), x);
        x = AddButton((int)Buttons.Journal, LargeButton, largeWidth, Caption(3000129, "Journal"), x);
        x = AddButton((int)Buttons.Chat, SmallButton, smallWidth, Caption(3000131, "Chat"), x);
        x = AddButton((int)Buttons.Help, SmallButton, smallWidth, Caption(3000134, "Help"), x);
        x = AddButton((int)Buttons.WorldMap, LargeButton, largeWidth, string.IsNullOrEmpty(worldMap) ? "World Map" : CapitalizeAllWords(worldMap), x);
        x = AddButton((int)Buttons.War, SmallButton, smallWidth, "War", x);
        x = AddButton((int)Buttons.Debug, SmallButton, smallWidth, Caption(1042237, "Debug"), x);
        x = AddButton((int)Buttons.NetStats, LargeButton, largeWidth, Caption(3000169, "NetStats"), x);
        if ((UltimaOnline.Current?.Version ?? 0) >= ClientVersion.CV_706400) {
            x = AddButton((int)Buttons.UOStore, LargeButton, largeWidth, Caption(1158008, "UOStore"), x);
            x = AddButton((int)Buttons.GlobalChat, LargeButton, largeWidth, Caption(1158390, "Global Chat"), x);
        }
        background.Width = x + 1;

        var x2 = 30;
        x2 = AddButton((int)Buttons.InfoBar, LargeButton, largeWidth, "Info Bar", x2, 2);
        x2 = AddButton((int)Buttons.CounterBar, LargeButton, largeWidth, "Counter", x2, 2);
        x2 = AddButton((int)Buttons.Ignore, LargeButton, largeWidth, "Ignore", x2, 2);
        if (x2 > 30) mini.Width = x2 + 1;
    }

    public override void Update() {
        if (ActivePage != 0 && ActivePage != _page) {
            WantUpdateSize = true;
            if (ActivePage == 1 || ActivePage == 2) UOSettings.Set("TopbarGumpIsMinimized", ActivePage == 2);
        }
        base.Update();
        _page = ActivePage;
    }

    /// <summary>ClassicUO TopBarGump.OnMouseUp. A right-up away from 0,0 returns the bar to the corner and writes TopbarGumpPosition.</summary>
    public override void OnMouseUp(int x, int y, int button) {
        if (button == (int)MouseButtonType.Right && (X != 0 || Y != 0)) {
            X = 0;
            Y = 0;
            SavePosition();
        }
    }

    /// <summary>ClassicUO TopBarGump.OnDragEnd. Writes the current X,Y as TopbarGumpPosition.</summary>
    public void SavePosition() {
        UOSettings.Set("TopbarGumpPosition", X + "," + Y);
    }

    public override void OnButtonClick(int buttonID) {
        switch ((Buttons)buttonID) {
            case Buttons.Map:
                var map = UIManager.GetGump<MiniMapGump>();
                if (map == null) UIManager.Add(new MiniMapGump(World));
                else map.ToggleSize();
                break;
            case Buttons.Paperdoll:
                var player = UOLoginNet.PlayerSerial;
                if (player == 0) break;
                var paper = UIManager.GetGump<PaperdollGump>(player);
                if (paper == null) UOLoginNet.Send(OutgoingPackets.Send_DoubleClick(player | 0x80000000));
                else {
                    if (paper.IsMinimized) paper.IsMinimized = false;
                    paper.SetInScreen();
                }
                break;
            case Buttons.Backpack:
                var pack = UOLoginNet.PlayerBackpack;
                if (pack == 0) break;
                var bag = UIManager.GetGump<ContainerGump>(pack);
                if (bag == null) UOLoginNet.Use(pack);
                else {
                    if (bag.Minimized) bag.Minimized = false;
                    bag.SetInScreen();
                }
                break;
            case Buttons.Journal:
                if (UOSettings.GetBool("UseAlternateJournal", false)) {
                    UIManager.Add(new ResizableJournal(World));
                    break;
                }
                var journal = UIManager.GetGump<JournalGump>();
                if (journal == null) UIManager.Add(new JournalGump(World) { X = 64, Y = 64 });
                else {
                    journal.SetInScreen();
                    if (journal.Minimized) journal.Minimized = false;
                }
                break;
            case Buttons.Chat:
                ChatGump.Toggle(World);
                break;
            case Buttons.Help:
                UOLoginNet.Send(OutgoingPackets.Send_HelpRequest());
                break;
            case Buttons.WorldMap:
                WorldMapGump.Toggle(World);
                break;
            case Buttons.GlobalChat:
                World.MessageManager.HandleMessage(null, "GlobalChat not implemented yet.", "System", 0x23, MessageType.System, 3, 1, true);
                break;
            case Buttons.War:
                GameController.RequestWarMode(!UOLoginNet.InWarMode);
                UOLoginNet.ToggleWar();
                break;
            case Buttons.InfoBar:
                InfoBarGump.Toggle(World);
                break;
            case Buttons.CounterBar:
                CounterBarGump.Toggle(World);
                break;
            case Buttons.Ignore:
                IgnoreManagerGump.Toggle(World);
                break;
            case Buttons.NetStats:
                var stats = UIManager.GetGump<NetworkStatsGump>();
                if (stats == null) UIManager.Add(new NetworkStatsGump(World, 100, 100));
                else {
                    stats.IsVisible = !stats.IsVisible;
                    stats.SetInScreen();
                }
                break;
            case Buttons.Debug:
                var debug = UIManager.GetGump<DebugGump>();
                if (debug == null) UIManager.Add(new DebugGump(World, 100, 100));
                else {
                    debug.IsVisible = !debug.IsVisible;
                    debug.SetInScreen();
                }
                break;
            case Buttons.UOStore:
                if ((UltimaOnline.Current?.Version ?? 0) >= ClientVersion.CV_706400)
                    UOLoginNet.Send(OutgoingPackets.Send_OpenUOStore());
                break;
        }
    }

    int AddButton(int id, ushort graphic, int fallback, string text, int x, int page = 1) {
        var button = new Button(id, graphic, graphic, graphic) {
            X = x, Y = 1, ButtonAction = ButtonAction.Activate,
        };
        if (button.IsDisposed) return x;
        var span = button.Width > 0 ? button.Width : fallback;
        var label = new Label(text, true, 0, 1);
        label.X = (span - label.Width) >> 1;
        var h = button.Height;
        label.Y = h > label.Height ? (h - label.Height) >> 1 : 0;
        button.Add(label);
        Add(button, page);
        return x + span + 1;
    }

    static int WidthOf(ushort graphic, int fallback) {
        if (GumpMetrics.TrySize(graphic, out var w, out _) && w > 0) return w;
        return fallback;
    }

    static string Caption(int id, string fallback) {
        var text = Binary_StringTable.GetString(id);
        return string.IsNullOrEmpty(text) ? fallback : text;
    }

    // ClassicUO StringHelper.CapitalizeAllWords. The next letter rises after a space.
    static string CapitalizeAllWords(string str) {
        if (string.IsNullOrEmpty(str)) return "";
        var chars = str.ToCharArray();
        var cap = true;
        for (var i = 0; i < chars.Length; i++) {
            if (cap) chars[i] = char.ToUpper(chars[i]);
            if (!char.IsWhiteSpace(chars[i]))
                cap = i + 1 < chars.Length && char.IsWhiteSpace(chars[i + 1]);
        }
        return new string(chars);
    }

    enum Buttons {
        Map = 0,
        Paperdoll = 1,
        Backpack = 2,
        Journal = 3,
        War = 4,
        Chat = 5,
        Help = 6,
        WorldMap = 7,
        InfoBar = 8,
        CounterBar = 9,
        Ignore = 10,
        NetStats = 11,
        Debug = 12,
        UOStore = 13,
        GlobalChat = 14,
    }
}
