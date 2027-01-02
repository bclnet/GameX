// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using GameX.EA.Structs.UO;
using OpenX.Client;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace GameX.EA.UO;

/// <summary>
/// Overhead view after 0x1B. The player is a body frame plus the center label. Arrows are handled by LoginScene.
/// Felucca land and static art are drawn through GumpArt.Sink when the map is open.
/// A body uses ClassicUO's group: people stand on 4, walk on 0 or 1, run on 2 or 3. 0x6E replaces that group.
/// A corpse is graphic 0x2006 and is not a static stamp. Amount is the body. Layer is the direction.
/// Worn art is MobileArt. The mount paints under that frame. The other layers use it.
/// While a step is in flight the body and its name sit back on the previous tile. Run is 200 ms, walk is 400.
/// Enter sends 0xAD, or answers a prompt. Double-click sends 0x06, or 0x05 on another mobile while at war.
/// A drag lifts with 0x07. Tab sends 0x72. Hits sit on the coordinate line.
/// Stamps are multiplied by IsometricLight when personal is below overall. Weather.Draw paints the stored packet.
/// The player name and another mobile use ClassicUO Notoriety.GetHue, which reads the saved InnocentHue through InvulnerableHue keys.
/// An item or corpse name is 0x0481. Default overhead types are all shown. A serial that already has a label is not drawn again.
/// An ignored name still draws on the mobile and the item. That speaker's journal row and overhead line are skipped. The player label always runs. The player's own lines stay.
/// </summary>
public class WorldGump : Gump {
    const int Slots = 48;
    const int Journal = 6;
    const int OverCount = 8;
    const int ViewW = 640;
    const int ViewH = 480;
    const int MaxWeather = 70;
    const float WeatherSim = 37f;
    const uint WeatherMs = 6 * 60 * 1000;
    readonly Label _coords;
    readonly UseLabel _pack;
    readonly UseLabel[] _rows;
    readonly Label[] _journal;
    readonly Label[] _over;
    readonly uint[] _overSerial;
    readonly int[] _overUntil;
    readonly List<UOSpeechState> _prevSpeech = [];
    readonly TextBox _say;
    readonly List<string> _sayHistory = [];
    int _sayHistoryIndex = -1;
    readonly List<Stamp> _stamps = [];
    readonly List<(ushort graphic, sbyte z)> _statics = [];
    readonly List<ushort> _staticHues = [];
    readonly List<ushort> _pieceHues = [];
    readonly List<uint> _pieceSerials = [];
    bool _playerDead;
    readonly List<UOEquipState> _worn = [];
    readonly List<MobileArt.Sprite> _art = [];
    readonly HashSet<uint> _held = [];
    readonly List<UOSpeechState> _lines = [];
    readonly List<UOMobileState> _gridMobs = [];
    readonly List<UOItemState> _gridItems = [];
    readonly List<UOContainedState> _gridRows = [];
    uint _gridLoot;
    readonly Dictionary<long, byte[]> _shadePx = [];
    readonly Dictionary<long, int> _shadeId = [];
    readonly Dictionary<int, byte[]> _dots = [];
    readonly Dictionary<uint, Slide> _slide = [];
    readonly Drop[] _drops = new Drop[MaxWeather];
    readonly Random _rng = new();
    int _rev = -1;
    int _shadeSeq;
    byte _wType, _wCount, _wNow, _wCur;
    sbyte _wWind;
    uint _wTimer, _wWindAt, _wLast;
    bool _wLit;
    static Binary_TileData.ItemData[] _tiles;
    static Binary_TileData.LandData[] _lands;
    static bool _tilesMiss;
    static byte[] _texidx;
    static int[] _texTerr;
    static bool _texMiss;
    static int _maxZ = 127;
    static readonly bool[] _nearAccess = new bool[64 * 64];
    static readonly List<(ushort graphic, sbyte z)> _nearStatics = [];
    static readonly List<NearObj> _nearObjs = [];

    // ClassicUO tile list. Kind 0 land, 1 static, 2 multi, 3 item, 4 mobile. Graphic is the season graphic for land, static, and multi.
    struct NearObj {
        public byte Kind;
        public ushort Graphic;
        public sbyte Z;
        public sbyte AverageZ;
        public short PriorityZ;
        public bool Stretched;
        public bool Corpse;
    }
    // ClassicUO Camera.CalculatePeek. Zoom stays 1. PeekBackwards reflects through the view center.
    const float MaxPeekDistance = 250f;
    const float MinPeekSpeed = 0.01f;
    const float PeekTimeFactor = 5f;
    static float _peekX, _peekY;
    static int _peekOx, _peekOy;
    static readonly List<Stamp> _picked = new();

    struct Stamp {
        public int Key, X, Y, W, H, DestW, DestH, Ord, Seq;
        public byte[] Px;
        public byte Kind;
        public uint Serial;
        public ushort Graphic;
        public int Wx, Wy, Wz;
        public bool IsPiece;
    }

    struct Drop {
        public float SpeedX, SpeedY, X, Y, ScaleRatio, SpeedAngle, SpeedMagnitude;
        public uint ID;
    }

    struct Slide {
        public int Start, X, Y;
        public byte Dir;
        public bool Run;
    }

    public WorldGump(World world, LoginScene scene) : base(world, 0, 0) {
        // ClassicUO WorldViewportGump is the world frame and stays on UILayer.Under.
        LayerOrder = UILayer.Under;
        CanMove = !UOSettings.GetBool("GameWindowLock", false);
        CanCloseWithRightClick = false;
        CanCloseWithEsc = false;
        AcceptKeyboardInput = false;
        AcceptMouseInput = true;
        WantUpdateSize = false;
        _coords = new Label("", false, 0x0386, 2) { X = 16, Y = 16 };
        Add(_coords);
        _pack = new UseLabel("backpack", 0x034F) { X = 16, Y = 36, IsVisible = false };
        Add(_pack);
        _rows = new UseLabel[Slots];
        for (var i = 0; i < Slots; i++) {
            _rows[i] = new UseLabel("", 0x0481) { X = 0, Y = 0, IsVisible = false };
            Add(_rows[i]);
        }
        _journal = new Label[Journal];
        for (var i = 0; i < Journal; i++) {
            _journal[i] = new Label("", false, 0x03B2, 3) { X = 16, Y = 360 + i * 14, IsVisible = false };
            Add(_journal[i]);
        }
        _over = new Label[OverCount];
        _overSerial = new uint[OverCount];
        _overUntil = new int[OverCount];
        for (var i = 0; i < OverCount; i++) {
            _over[i] = new Label("", false, 0x03B2, 3) { X = 0, Y = 0, IsVisible = false };
            Add(_over[i]);
        }
        Add(new ResizePic(0x0BB8) { X = 16, Y = 448, Width = 420, Height = 24 });
        Add(_say = new TextBox { X = 22, Y = 450, Width = 400, Height = 20, Hue = (ushort)UOSettings.GetInt("SpeechHue", 0x02B2), Font = (byte)UOSettings.GetInt("ChatFont", 1), MaxLength = 100 });
        _say.SetKeyboardFocus();
        if (!UOSettings.GetBool("TopbarGumpIsDisabled", false) && UIManager.GetGump<TopBarGump>() == null) UIManager.Add(new TopBarGump(World));
    }

    public override void Update() {
        var bounds = Mouse.Current;
        Width = bounds.BufW > 0 ? bounds.BufW : 640;
        Height = bounds.BufH > 0 ? bounds.BufH : 480;
        CanMove = !UOSettings.GetBool("GameWindowLock", false);
        while (UOLoginNet.TakeSeason(out var season, out var music)) {
            var seasonDead = PlayerDead();
            SeasonManager.ApplyPacket(season, music, seasonDead);
            // ClassicUO Season returns only when the player is dead and the season is desolation. Otherwise ChangeSeason plays the packet index.
            var applied = season > 4 ? (byte)0 : season;
            if (!(seasonDead && applied == 4)) PlaySeasonMusic(music);
        }
        var dead = PlayerDead();
        if (dead != _playerDead) {
            _playerDead = dead;
            SeasonManager.SetDead(dead);
            // ClassicUO EnterWorld, UpdateCharacter, and UpdatePlayer call ChangeSeason on a dead-state change. ChangeSeason plays 42 or OldMusicIndex when no song is current or the login song is.
            PlaySeasonMusic(dead ? 42 : SeasonManager.OldMusicIndex);
        }
        PopupMenuGump.Show(World);
        while (UOLoginNet.TakeNewAnim(out var serial, out var body, out var type, out var action, out var mode)) {
            var assets = UltimaOnline.Current?.Assets;
            if (assets == null) continue;
            var group = assets.ObjectNewAnimation(body, type, action, mode);
            // Bound ObjectNewAnimation keeps Flying() false. ClassicUO flying returns: type 0 is 71, or 72 when action is 7, and type 4 is 77, each only when the group has frames; type 11 is 76 when action is 1 or 2, otherwise 75, with no AnimationExists check. Type 0 and type 11 check mount first. Type 4 returns 77 before the mount test. Mount stays the grounded group that method returned.
            var verAnim = UltimaOnline.Current?.Version ?? default;
            var gargoyleAnim = (verAnim >= ClientVersion.CV_7000 && body == 0x029A) || body == 0x029B;
            var flyingAnim = verAnim >= ClientVersion.CV_7000 && (UOLoginNet.MobileFlags(serial) & 0x04) != 0;
            if (gargoyleAnim && flyingAnim) {
                var flyGroup = -1;
                if (type == 0 && action <= 10 && !Mounted(serial)) {
                    if (action == 7) flyGroup = 72;
                    else if (action != 1 && action != 2 && action != 3 && action != 4 && action != 5 && action != 6 && action != 8) flyGroup = 71;
                }
                else if (type == 4) flyGroup = 77;
                else if (type == 11 && !Mounted(serial)) flyGroup = action == 1 || action == 2 ? 76 : 75;
                if (type == 11 && flyGroup >= 0) group = (byte)flyGroup;
                else if (flyGroup >= 0 && assets.TryFrameCount(body, flyGroup, 0, out _)) group = (byte)flyGroup;
            }
            // Bound ObjectNewAnimation keeps Mounted() false. After the flying override, a mounted mobile takes ClassicUO's mounted returns. Type 4 flying 77 already won.
            // 0xFF is stored. LiveGroup treats a server 0xFF as ClassicUO's no-animation and uses the walk group, because GroupFor would ReplacedAction 0xFF into a bad group.
            if (Mounted(serial)) {
                var mountFlags = IdleAnimation.FlagsOf(body);
                byte mountType = 0;
                if ((mountFlags & 0x80000000) != 0) mountType = IdleAnimation.TypeOf(body);
                if (type == 0 && action <= 10 && mountType != 0 && mountType != 1 && mountType != 2) {
                    if (action > 0) {
                        if (action == 1) group = 27;
                        else if (action == 2) group = 28;
                        else group = 26;
                    }
                    else group = 29;
                }
                else if (type == 4 && mountType != 0 && mountType > 2 && group != 77) group = 0xFF;
                else if (type == 5 && mountType > 1 && mountType != 2) group = 0xFF;
                else if ((type == 6 || type == 14) && mountType != 0 && mountType != 1 && mountType != 2) group = 0xFF;
                else if (type == 7) group = 0xFF;
                else if (type == 8 && mountType != 0 && mountType != 1 && mountType != 2) group = 0xFF;
                else if (type == 11 && mountType != 0 && mountType >= 2) group = 0xFF;
            }
            // Bound ObjectNewAnimationType1_2 returns 30 for people because Mounted() is false. ClassicUO returns 0xFF when the mobile is mounted and the anim type is not Monster.
            if ((type == 1 || type == 2) && Mounted(serial)) {
                var hitFlags = IdleAnimation.FlagsOf(body);
                byte hitType = 0;
                if ((hitFlags & 0x80000000) != 0) hitType = IdleAnimation.TypeOf(body);
                if (hitType != 0) group = 0xFF;
            }
            UOLoginNet.SetServerAnim(serial, group, (type == 1 || type == 2) && body == 0x0015);
        }
        while (UOLoginNet.TakeDeathAnim(out var dserial, out var dbody, out var drunning)) {
            var assets = UltimaOnline.Current?.Assets;
            if (assets == null) continue;
            UOLoginNet.SetDirectAnim(dserial, assets.DeathGroup(dbody, drunning));
        }
        while (UOLoginNet.TakeCorpse(out var corpse, out var mobile, out var direction, out var running))
            World.CorpseManager.Add(corpse, mobile, (Direction)direction, running);
        while (UOLoginNet.TakeSpellbook(out var book)) {
            // ClassicUO OpenContainer returns when world.Items.Get is null, then disposes an open SpellbookGump and adds a new one. Position comes from the open gump, else the constructor's 64,64. The constructor plays 0x0055, and OpenContainer plays 0x0055 again after the add.
            if (!UOLoginNet.HasItem(book)) continue;
            var open = UIManager.GetGump<SpellbookGump>(book);
            if (open != null) {
                var x = open.X;
                var y = open.Y;
                open.Dispose();
                UIManager.Add(new SpellbookGump(book) { X = x, Y = y });
            }
            else {
                // ClassicUO OpenContainer restores the cached spellbook point, else 64,64.
                var opened = new SpellbookGump(book);
                if (UIManager.GetGumpCachePosition(book, out var bx, out var by)) {
                    opened.X = bx;
                    opened.Y = by;
                }
                UIManager.Add(opened);
            }
            GameController.PlaySound(0x0055);
        }
        while (UOLoginNet.TakeVendor(out var vendor)) {
            // ClassicUO OpenContainer returns when world.Mobiles.Get is null. World.Mobiles can lag one frame because LoginScene calls UIManager.Update before World.Update, so the socket map is the presence test.
            UOLoginNet.CopyActors(_gridMobs, _gridItems);
            var present = false;
            for (var i = 0; i < _gridMobs.Count; i++)
                if (_gridMobs[i].Serial == vendor) { present = true; break; }
            if (!present) continue;
            // ClassicUO OpenContainer disposes this vendor's ShopGump, then adds a new buy window at 150,5. ShopGump fills from the vendor layers.
            foreach (var oldShop in Shops(vendor)) oldShop.Dispose();
            UIManager.GetGump<VendorGump>(vendor)?.Dispose();
            UIManager.Add(new ShopGump(World, vendor, true));
        }
        while (UOLoginNet.TakePaperdoll(out var serial, out var title, out var flags)) {
            // ClassicUO OpenPaperdoll returns when World.Mobiles.Get is null. World.Mobiles can lag one frame because LoginScene calls UIManager.Update before World.Update, so the socket map is the presence test. The player serial counts when CopyActors includes it.
            UOLoginNet.CopyActors(_gridMobs, _gridItems);
            var present = false;
            for (var i = 0; i < _gridMobs.Count; i++)
                if (_gridMobs[i].Serial == serial) { present = true; break; }
            if (!present) continue;
            var open = UIManager.GetGump<PaperdollGump>(serial);
            if (open == null) {
                // ClassicUO OpenPaperdoll restores the cached point, else 100,100.
                var doll = new PaperdollGump(World, serial, title, flags);
                if (UIManager.GetGumpCachePosition(serial, out var px, out var py)) {
                    doll.X = px;
                    doll.Y = py;
                }
                UIManager.Add(doll);
            }
            else {
                // ClassicUO OpenPaperdoll: CanLift from flag 0x02, then UpdateTitle. Flags setter stores the bit and refreshes the title line.
                open.Flags = flags;
                open.Title = title;
            }
        }
        while (UOLoginNet.TakeContainer(out var serial, out var gump)) {
            // ClassicUO OpenContainer returns when world.Items.Get(serial) is null. Equipped bags and nested bags stay in that map, so they still open.
            if (!UOLoginNet.HasItem(serial)) continue;
            var gridType = UOSettings.GetInt("GridLootType", 0);
            var corpse = SocketCorpse(serial);
            if (corpse && (gridType == 1 || gridType == 2)) _gridLoot = serial;
            if (gridType != 1 || !corpse) {
                // ClassicUO OpenContainer from CV_706000 remaps the gump id only when UseLargeContainerGumps is on and the replacement texture exists.
                if ((UltimaOnline.Current?.Version ?? default) >= ClientVersion.CV_706000 && UOSettings.GetBool("UseLargeContainerGumps", false)) {
                    ushort large = gump switch {
                        0x0048 => 0x06E8,
                        0x0049 => 0x9CDF,
                        0x0051 => 0x06E7,
                        0x003E => 0x06E9,
                        0x004D => 0x06EA,
                        0x004E => 0x06E6,
                        0x004F => 0x06E5,
                        0x004A => 0x9CDD,
                        0x0044 => 0x9CE3,
                        _ => (ushort)0
                    };
                    if (large != 0 && UltimaOnline.Current?.Assets.TryGumpPixels(large, out _, out var lw, out var lh) == true && lw > 0 && lh > 0)
                        gump = large;
                }
                // ClassicUO OpenContainer keeps ScreenCoordinateX/Y when a ContainerGump is already open, disposes it, and adds a new one with playsound false. A first open uses CalculateContainerPosition and OpenSound.
                var open = UIManager.GetGump<ContainerGump>(serial);
                int x, y;
                var playOpen = open == null;
                if (open != null) {
                    x = open.X;
                    y = open.Y;
                    open.Dispose();
                }
                else {
                    World.ContainerManager.CalculateContainerPosition(serial, gump);
                    x = World.ContainerManager.X;
                    y = World.ContainerManager.Y;
                }
                var opened = new ContainerGump(World, serial, gump) {
                    X = x,
                    Y = y
                };
                if (playOpen) {
                    var openSound = World.ContainerManager.Get(gump).OpenSound;
                    if (openSound != 0) GameController.PlaySound(openSound);
                }
                UIManager.Add(opened);
                // ClassicUO OpenContainer drops the cached point after the gump is added.
                UIManager.RemovePosition(serial);
            }
        }
        // ClassicUO opens GridLootGump from AddItemToContainer, which an empty 0x3C never calls. Keep the request until that corpse has a row.
        if (_gridLoot != 0 && UOSettings.GetInt("GridLootType", 0) > 0 && GridHasRows(_gridLoot)) {
            var loot = _gridLoot;
            _gridLoot = 0;
            if (UIManager.GetGump<GridLootGump>(loot) == null) {
                var gridGump = new GridLootGump(World, loot);
                if (!gridGump.IsDisposed) UIManager.Add(gridGump);
            }
        }
        while (UOLoginNet.TakeGump(out var ev)) {
            if (ev.Open) {
                if (ev.Gump == null) continue;
                // ClassicUO CreateGump uses the cached gump id, else stores the packet point. A cache hit clears a live gump with the same LocalSerial and ServerSerial and does not add it again.
                var gx = ev.Gump.X;
                var gy = ev.Gump.Y;
                ServerGump kept = null;
                if (UIManager.GetGumpCachePosition(ev.Gump.Id, out var cx, out var cy)) {
                    gx = cx;
                    gy = cy;
                    // ClassicUO walks Gumps from Last to First and keeps the last live match.
                    var hits = Match(ev.Gump.Sender, ev.Gump.Id, bySender: true);
                    if (hits.Count > 0) kept = hits[hits.Count - 1];
                }
                else UIManager.SavePosition(ev.Gump.Id, gx, gy);
                if (kept != null) {
                    kept.X = gx;
                    kept.Y = gy;
                    kept.Rebuild(ev.Gump);
                }
                else UIManager.Add(new ServerGump(World, ev.Gump) { X = gx, Y = gy });
            }
            else foreach (var old in Match(0, ev.Id, bySender: false)) old.ServerClose(ev.Button);
        }
        while (UOLoginNet.TakeMenu(out var menu))
            UIManager.Add(menu.Gray ? new GrayMenuGump(World, menu) : new MenuGump(World, menu));
        while (UOLoginNet.TakeText(out var entry)) {
            var dialog = new TextEntryDialogGump(World, entry.Serial, 143, 172, entry.Variant, entry.MaxLength, entry.Text, entry.Description, entry.Button, entry.Parent) {
                CanCloseWithRightClick = entry.Cancel,
            };
            UIManager.Add(dialog);
        }
        while (UOLoginNet.TakeShop(out var shop)) {
            // ClassicUO CloseVendorInterface, BuyList, and SellList dispose this vendor's ShopGump. 0x24 opens the same buy window.
            UIManager.GetGump<VendorGump>(shop.Serial)?.Dispose();
            if (!shop.Open) {
                // ClassicUO CloseVendorInterface disposes this vendor's ShopGump.
                foreach (var old in Shops(shop.Serial)) old.Dispose();
            }
            else if (shop.Buy) {
                // ClassicUO BuyList reuses the open buy ShopGump when it is this vendor. Any other ShopGump is disposed first.
                var open = UIManager.GetGump<ShopGump>();
                if (open != null && (open.LocalSerial != shop.Serial || !open.IsBuyGump)) {
                    open.Dispose();
                    open = null;
                }
                if (open == null) UIManager.Add(new ShopGump(World, shop.Serial, true));
            }
            else {
                // ClassicUO SellList disposes this vendor's ShopGump and adds a new sell window.
                foreach (var old in Shops(shop.Serial)) old.Dispose();
                UIManager.Add(new ShopGump(World, shop.Serial, false));
            }
        }
        while (UOLoginNet.TakeTrade(out var trade)) {
            if (trade.Kind == 0) {
                if (!trade.Open) {
                    foreach (var old in Trades(trade.Serial)) old.Dispose();
                }
                else if (UOLoginNet.HasMobile(trade.Id1) && UOLoginNet.HasMobile(trade.Id2)) {
                    foreach (var old in Trades(trade.Serial)) old.Dispose();
                    UIManager.Add(new TradingGump(World, trade.Serial, trade.Name, trade.Id1, trade.Id2));
                }
            }
            else {
                foreach (var g in Trades(trade.Serial))
                    if (g is TradingGump trading) {
                        if (trade.Kind == 2) {
                            trading.ImAccepting = trade.Id1 != 0;
                            trading.HeIsAccepting = trade.Id2 != 0;
                            trading.RequestUpdateContents();
                        }
                        else if (trade.Kind == 3) {
                            trading.HisGold = trade.Gold;
                            trading.HisPlatinum = trade.Platinum;
                        }
                        else if (trade.Kind == 4) {
                            trading.Gold = trade.Gold;
                            trading.Platinum = trade.Platinum;
                        }
                    }
            }
        }
        if (UOLoginNet.TakeSkillsWindow()) {
            if (UOSettings.GetBool("StandardSkillsGump", true)) {
                if (UIManager.GetGump<StandardSkillsGump>() == null)
                    UIManager.Add(new StandardSkillsGump(World) { X = 100, Y = 100 });
            }
            else if (UIManager.GetGump<SkillGumpAdvanced>() == null)
                UIManager.Add(new SkillGumpAdvanced(World) { X = 100, Y = 100 });
        }
        while (UOLoginNet.TakeDye(out var dye)) {
            var keep = false;
            foreach (var old in Dyes(dye.Serial))
                if (old.Graphic == dye.Graphic) keep = true;
                else old.Dispose();
            if (!keep) {
                // ClassicUO DyeData centers from ClientBounds and gump 0x0906. This client has no Camera, so the backbuffer is that size.
                var dyeGump = new DyeGump(World, dye.Serial, dye.Graphic);
                var s = Mouse.Current;
                var bw = s.BufW > 0 ? s.BufW : 640;
                var bh = s.BufH > 0 ? s.BufH : 480;
                if (GumpMetrics.TrySize(0x0906, out var gw, out var gh) && gw > 0 && gh > 0) {
                    dyeGump.X = (bw >> 1) - (gw >> 1);
                    dyeGump.Y = (bh >> 1) - (gh >> 1);
                }
                UIManager.Add(dyeGump);
            }
        }
        var rev = UOLoginNet.WorldRevision;
        if (rev != _rev) {
            _rev = rev;
            Paint();
        }
        _say.Hue = (ushort)UOSettings.GetInt("SpeechHue", 0x02B2);
        _say.Font = (byte)UOSettings.GetInt("ChatFont", 1);
        base.Update();
    }

    public override void OnKeyboardReturn(int textID, string text) {
        if (UOLoginNet.HasPrompt) {
            UOLoginNet.ReplyPrompt(text ?? "", false);
            NoteSay(text ?? "");
            _say.Text = "";
            return;
        }
        if (string.IsNullOrWhiteSpace(text)) return;
        var said = text.Trim();
        // ClassicUO SystemChatControl: a leading '-' is ClientCommand. '--' stays UOAM and is not added here.
        if (said.StartsWith("-") && !said.StartsWith("--")) {
            var tokens = said.Substring(1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length != 0) World.CommandManager.Execute(tokens[0], tokens);
            NoteSay(text ?? "");
            _say.Text = "";
            return;
        }
        // ClassicUO WatchPrefix reads the raw box. Mode then consumes the prefix, so this box strips it before send.
        var raw = text ?? "";
        if (raw.Length > 0) {
            switch (raw[0]) {
                case ';':
                    if (raw.Length > 1 && raw[1] == ' ') {
                        Speech(raw.Substring(2), MessageType.Whisper, (ushort)UOSettings.GetInt("WhisperHue", 0x0033));
                        NoteSay(raw);
                        _say.Text = "";
                        return;
                    }
                    break;
                case '!':
                    if (raw.Length > 1 && raw[1] == ' ') {
                        Speech(raw.Substring(2), MessageType.Yell, (ushort)UOSettings.GetInt("YellHue", 0x0021));
                        NoteSay(raw);
                        _say.Text = "";
                        return;
                    }
                    break;
                case ':':
                    if (raw.Length > 1 && raw[1] == ' ') {
                        Speech("*" + raw.Substring(2) + "*", MessageType.Emote, (ushort)UOSettings.GetInt("EmoteHue", 0x0021));
                        NoteSay(raw);
                        _say.Text = "";
                        return;
                    }
                    break;
                case '/':
                    Party(raw.Substring(1));
                    NoteSay(raw);
                    _say.Text = "";
                    return;
                case '\\':
                    Speech(raw.Substring(1), MessageType.Guild, (ushort)UOSettings.GetInt("GuildMessageHue", 0x0044));
                    NoteSay(raw);
                    _say.Text = "";
                    return;
                case '|':
                    Speech(raw.Substring(1), MessageType.Alliance, (ushort)UOSettings.GetInt("AllyMessageHue", 0x0057));
                    NoteSay(raw);
                    _say.Text = "";
                    return;
                case ',':
                    if (World.ChatManager.ChatIsEnabled == ChatStatus.Enabled) {
                        UOLoginNet.Send(OutgoingPackets.Send_ChatMessageCommand("ENU", raw.Substring(1)));
                        NoteSay(raw);
                        _say.Text = "";
                        return;
                    }
                    break;
            }
        }
        UOLoginNet.Say(said, (ushort)UOSettings.GetInt("SpeechHue", 0x02B2));
        NoteSay(text ?? "");
        _say.Text = "";
    }

    /// <summary>ClassicUO SystemChatControl.HandleMessageSend stores the box text and sets the index to Count.</summary>
    public void NoteSay(string raw) {
        _sayHistory.Add(raw ?? "");
        _sayHistoryIndex = _sayHistory.Count;
    }

    /// <summary>ClassicUO SystemChatControl Ctrl+Q. Index and SetText only. LoginScene owns the key guards.</summary>
    public bool HistoryBack() {
        if (_sayHistoryIndex < 0 || _sayHistory.Count == 0) return false;
        if (_sayHistoryIndex > 0) _sayHistoryIndex--;
        if (_sayHistoryIndex >= _sayHistory.Count) return false;
        _say.Text = _sayHistory[_sayHistoryIndex];
        return true;
    }

    /// <summary>ClassicUO SystemChatControl Ctrl+W. Past the last row, ClearText.</summary>
    public bool HistoryForward() {
        if (_sayHistoryIndex < _sayHistory.Count - 1) {
            _sayHistoryIndex++;
            _say.Text = _sayHistory[_sayHistoryIndex];
        }
        else _say.Text = "";
        return true;
    }

    /// <summary>GameX SystemChatControl.Speech. Font 3, language ENU, matching MacroManager.Say unicode.</summary>
    static void Speech(string text, MessageType type, ushort hue) =>
        UOLoginNet.Send(OutgoingPackets.Send_UnicodeSpeechRequest(text, (byte)type, 3, hue, "ENU"));

    /// <summary>ClassicUO SystemChatControl.HandleMessageSend ChatMode.Party. Loot only toggles CanLoot. Rem sends Send_PartyRemoveRequest(0).</summary>
    void Party(string text) {
        switch ((text ?? "").ToLower()) {
            case "add":
                if (UOParty.Leader == 0 || UOParty.Leader == UOLoginNet.PlayerSerial)
                    UOLoginNet.Send(OutgoingPackets.Send_PartyInviteRequest());
                else World.MessageManager.HandleMessage(null, "You are not party leader.", "System", 0xFFFF, MessageType.Regular, 3, 1, true);
                break;
            case "loot":
                if (UOParty.Leader != 0) UOParty.CanLoot = !UOParty.CanLoot;
                else World.MessageManager.HandleMessage(null, "You are not in a party.", "System", 0xFFFF, MessageType.Regular, 3, 1, true);
                break;
            case "quit":
                if (UOParty.Leader == 0) World.MessageManager.HandleMessage(null, "You are not in a party.", "System", 0xFFFF, MessageType.Regular, 3, 1, true);
                else UOLoginNet.Send(OutgoingPackets.Send_PartyRemoveRequest(UOLoginNet.PlayerSerial));
                break;
            case "accept":
                ReplyInvite(true);
                break;
            case "decline":
                ReplyInvite(false);
                break;
            case "rem":
                if (UOParty.Leader != 0 && UOParty.Leader == UOLoginNet.PlayerSerial)
                    UOLoginNet.Send(OutgoingPackets.Send_PartyRemoveRequest(0));
                else World.MessageManager.HandleMessage(null, "You are not party leader.", "System", 0xFFFF, MessageType.Regular, 3, 1, true);
                break;
            default:
                if (UOParty.Leader != 0)
                    UOLoginNet.Send(OutgoingPackets.Send_PartyMessage(text, PartyTarget(text)));
                else World.MessageManager.HandleMessage(null, "Note to self: " + text, "System", 0, MessageType.System, 3, 1, false);
                break;
        }
    }

    void ReplyInvite(bool accept) {
        if (UOParty.Leader == 0 && UOParty.Inviter != 0) {
            if (accept) {
                UOLoginNet.Send(OutgoingPackets.Send_PartyAccept(UOParty.Inviter));
                UIManager.GetGump<PartyInviteGump>()?.Dispose();
                UOParty.Leader = UOParty.Inviter;
                UOParty.Inviter = 0;
            }
            else {
                UOLoginNet.Send(OutgoingPackets.Send_PartyDecline(UOParty.Inviter));
                UOParty.Inviter = 0;
            }
        }
        else World.MessageManager.HandleMessage(null, "No one has invited you to be in a party.", "System", 0xFFFF, MessageType.Regular, 3, 1, true);
    }

    static uint PartyTarget(string text) {
        if (string.IsNullOrEmpty(text)) return 0;
        var pos = 0;
        while (pos < text.Length && text[pos] != ' ') pos++;
        if (pos >= text.Length || pos == 0) return 0;
        if (!int.TryParse(text.Substring(0, pos), out var index) || index < 1 || index > 10) return 0;
        var members = new List<(uint serial, string name)>();
        UOParty.CopyMembers(members);
        var slot = index - 1;
        return slot < members.Count ? members[slot].serial : 0;
    }

    public override void Dispose() {
        var extra = new List<Gump>();
        foreach (var g in UIManager.Gumps)
            if (g is PaperdollGump or ContainerGump or GridLootGump or ServerGump or MenuGump or TextEntryGump or TextEntryDialogGump or ShopGump or TradeGump or TradingGump or DyeGump) extra.Add(g);
        foreach (var g in extra) g.Dispose();
        base.Dispose();
    }

    /// <summary>ClassicUO system chat box. GameController.CanExecuteMacro reads this while WorldViewportGump is unconstructed.</summary>
    public TextBox Say => _say;

    /// <summary>Graphic 0x2006 on the socket item. World.Items is the previous refresh.</summary>
    bool SocketCorpse(uint serial) {
        UOLoginNet.CopyActors(_gridMobs, _gridItems);
        for (var i = 0; i < _gridItems.Count; i++)
            if (_gridItems[i].Serial == serial && _gridItems[i].Graphic == 0x2006) return true;
        return false;
    }

    /// <summary>GridLootGump.Rebuild disposes when the container has no rows, so the window waits for 0x3C.</summary>
    bool GridHasRows(uint serial) {
        UOLoginNet.CopyContents(serial, _gridRows);
        return _gridRows.Count > 0;
    }

    /// <summary>ClassicUO Camera.Bounds center. The player tile is this point.</summary>
    public static void ViewCenter(out int x, out int y) {
        var s = Mouse.Current;
        var w = s.BufW > 0 ? s.BufW : 640;
        var h = s.BufH > 0 ? s.BufH : 480;
        x = w >> 1;
        y = h >> 1;
    }

    /// <summary>ClassicUO GameSceneDrawingSorting size. winGameWidth is the backbuffer. Zoom stays 1.</summary>
    static int DrawRadius() {
        var s = Mouse.Current;
        var winGameWidth = s.BufW > 0 ? s.BufW : 640;
        var winGameHeight = s.BufH > 0 ? s.BufH : 480;
        const float zoom = 1f;
        return (int)(Math.Max(winGameWidth / 44f + 1, winGameHeight / 44f + 1) * zoom);
    }

    /// <summary>Inverse of the diamond used to place labels. Z comes from StepHeight when the asset slot set it.</summary>
    public static void GroundTile(int sx, int sy, out int x, out int y, out int z) {
        ViewCenter(out var cx, out var cy);
        var u = RoundDiv(sx - cx, 22);
        var v = RoundDiv(sy - cy, 22);
        var dx = RoundDiv(u + v, 2);
        var dy = RoundDiv(v - u, 2);
        x = UOLoginNet.PlayerX + dx;
        y = UOLoginNet.PlayerY + dy;
        var step = UOLoginNet.StepHeight;
        z = step != null ? step(x, y, UOLoginNet.PlayerZ) : UOLoginNet.PlayerZ;
    }

    /// <summary>The smoothed peek PaintGround already subtracts. Name plates sit outside that paint and subtract the same pixels.</summary>
    internal static void PeekOffset(out int ox, out int oy) {
        ox = _peekOx;
        oy = _peekOy;
    }

    /// <summary>ClassicUO Camera.PeekingToMouse. LookAtMouse sets it. The key-up clear is GameController.</summary>
    public static bool PeekingToMouse;

    /// <summary>ClassicUO Camera.PeekBackwards. LookBackwards sets it. ClearPeek clears it with the peek.</summary>
    public static bool PeekBackwards;

    /// <summary>Kind 0 land, 1 static, 2 item, 3 mobile. Land and statics keep serial 0. IsPiece is a house or multi piece, ClassicUO's place is Multi.</summary>
    public struct WorldPickHit {
        public byte Kind;
        public uint Serial;
        public ushort Graphic;
        public int X, Y, Z;
        public bool IsPiece;
    }

    /// <summary>Topmost sprite from the last paint whose rectangle contains the point. Transparent pixels are skipped when the stamp has them.</summary>
    public static bool TryPick(int mouseX, int mouseY, out WorldPickHit hit) {
        for (var i = _picked.Count - 1; i >= 0; i--) {
            var s = _picked[i];
            if (mouseX < s.X || mouseY < s.Y || mouseX >= s.X + s.W || mouseY >= s.Y + s.H) continue;
            if (s.Px != null && s.W > 0 && s.H > 0 && s.Px.Length >= s.W * s.H * 2 && !Opaque(s.Px, s.W, mouseX - s.X, mouseY - s.Y)) continue;
            hit = new WorldPickHit { Kind = s.Kind, Serial = s.Serial, Graphic = s.Graphic, X = s.Wx, Y = s.Wy, Z = s.Wz, IsPiece = s.IsPiece };
            return true;
        }
        hit = default;
        return false;
    }

    /// <summary>Last-paint screen rect of a mobile stamp. Drag-select uses this in place of ClassicUO FrameInfo plus Camera.WorldToScreen.</summary>
    public static bool TryMobileStamp(uint serial, out int x, out int y, out int w, out int h) {
        x = y = w = h = 0;
        if (serial == 0) return false;
        for (var i = 0; i < _picked.Count; i++) {
            var s = _picked[i];
            if (s.Kind != 3 || s.Serial != serial) continue;
            x = s.X;
            y = s.Y;
            w = s.DestW > 0 ? s.DestW : s.W;
            h = s.DestH > 0 ? s.DestH : s.H;
            return w > 0 && h > 0;
        }
        return false;
    }

    static bool Opaque(byte[] px, int w, int x, int y) {
        var i = (y * w + x) * 2;
        var c = (ushort)(px[i] | (px[i + 1] << 8));
        return (c & 0x8000) != 0;
    }

    /// <summary>ClassicUO Camera.CalculatePeek. The world shifts by the smoothed offset. Zoom stays 1. PeekBackwards reflects the mouse through the view center before the offset.</summary>
    static void UpdatePeek() {
        var s = Mouse.Current;
        var bw = s.BufW > 0 ? s.BufW : 640;
        var bh = s.BufH > 0 ? s.BufH : 480;
        float tx = 0, ty = 0;
        if (PeekingToMouse) {
            var originX = bw * 0.5f;
            var originY = bh * 0.5f;
            var targetX = (float)Mouse.Position.X;
            var targetY = (float)Mouse.Position.Y;
            if (PeekBackwards) {
                targetX = 2 * originX - targetX;
                targetY = 2 * originY - targetY;
            }
            var dx = targetX - originX;
            var dy = targetY - originY;
            var length = (float)Math.Sqrt(dx * dx + dy * dy);
            if (length > 0f) {
                var factor = Math.Min(length / (bh >> 1), 1f);
                var reach = OutQuad(factor) * MaxPeekDistance;
                tx = dx / length * reach;
                ty = dy / length * reach;
            }
        }
        var ddx = tx - _peekX;
        var ddy = ty - _peekY;
        var dist = (float)Math.Sqrt(ddx * ddx + ddy * ddy);
        if (dist > 1f) {
            var time = Math.Max(OutQuart(dist / MaxPeekDistance) * Time.Delta * PeekTimeFactor, MinPeekSpeed);
            _peekX += ddx * time;
            _peekY += ddy * time;
        }
        else {
            _peekX = tx;
            _peekY = ty;
        }
        _peekOx = (int)_peekX;
        _peekOy = (int)_peekY;
    }

    static float OutQuad(float t) {
        var u = 1f - t;
        return 1f - u * u;
    }

    static float OutQuart(float t) {
        var u = 1f - t;
        return 1f - u * u * u * u;
    }

    static int RoundDiv(int n, int d) {
        if (n < 0) return -(((-n) + d / 2) / d);
        return (n + d / 2) / d;
    }

    public override bool Draw(int x, int y) {
        if (CheckDeathScreen()) return base.Draw(x, y);
        UpdatePeek();
        // ClassicUO Camera includes Mobile.Offset, so the player stays at ViewCenter and the world slides.
        var camX = 0;
        var camY = 0;
        var you = UOLoginNet.PlayerSerial;
        if (you != 0)
            StepSlide(you, UOLoginNet.PlayerDirection, UOLoginNet.PlayerX, UOLoginNet.PlayerY, out _, out camX, out camY);
        PaintGround(x - _peekOx - camX, y - _peekOy - camY);
        SlideLabels();
        PlaceSpeech();
        return base.Draw(x, y);
    }

    /// <summary>ClassicUO GameScene.CheckDeathScreen. True skips the world paint while the 1500 ms timer is ahead.</summary>
    bool CheckDeathScreen() {
        if (!UOSettings.GetBool("EnableDeathScreen", true)) return false;
        // ClassicUO CheckDeathScreen draws only while Player.IsDead: ghost graphics, or the dead flag.
        if (!PlayerDead()) return false;
        var until = GameController.DeathScreenTimer;
        if (until == 0 || until <= GlobalTime.Ticks) return false;
        var sink = GumpArt.Sink;
        if (sink != null) {
            var s = Mouse.Current;
            var w = s.BufW > 0 ? s.BufW : 640;
            var h = s.BufH > 0 ? s.BufH : 480;
            const string text = "You are dead.";
            var tw = sink.MeasureText(text, 3);
            sink.DrawText(w / 2 - tw / 2, h / 2, text, 0xFFFF, 3);
        }
        return true;
    }

    void PaintGround(int ox, int oy) {
        _picked.Clear();
        var sink = GumpArt.Sink;
        var assets = UltimaOnline.Current?.Assets;
        if (sink == null || assets == null) {
            MovingEffect.Draw(ox, oy, this);
            World.HealthLines.Draw(ox, oy);
            World.WorldTextManager.ProcessWorldText(true);
            World.WorldTextManager.Draw(ox, oy, 0);
            return;
        }
        var px = UOLoginNet.PlayerX;
        var py = UOLoginNet.PlayerY;
        var pz = UOLoginNet.PlayerZ;
        // GameSceneDrawingSorting._noDrawRoofs is !Profile.DrawRoofs. The Z roof fade is not applied.
        var drawRoofs = UOSettings.GetBool("DrawRoofs", true);
        // GameSceneDrawingSorting: statics skip IsFoliage when TreeToStumps; multis and items skip foliage only when !IsMultiMovable. HideVegetation skips a non-MultiMovable vegetation graphic. IsFoliageVisibleAtSeason hides foliage that is not MultiMovable from Winter.
        var treeToStumps = UOSettings.GetBool("TreeToStumps", false);
        var hideVegetation = UOSettings.GetBool("HideVegetation", false);
        // LandView and View.DrawStaticAnimated. Default is off.
        var animatedWater = UOSettings.GetBool("AnimatedWaterEffect", false);
        var radius = DrawRadius();
        ViewCenter(out var cx, out var cy);
        // ClassicUO computes maxDrawZ before the object walk and skips Z at or above it. The player is never skipped.
        UpdateMaxDrawZ(assets, px, py, pz);
        _stamps.Clear();
        for (var dy = -radius; dy <= radius; dy++)
            for (var dx = -radius; dx <= radius; dx++) {
                var wx = px + dx;
                var wy = py + dy;
                var hasLand = TryLandRoof(assets, wx, wy, out var land, out var tz, out var averageZ, out var stretched);
                var sx = cx + (dx - dy) * 22;
                // ClassicUO RealScreenPosition uses Land.Z, not AverageZ. Stretched LandView then adds Z<<2 for the mesh.
                var sy = cy + (dx + dy) * 22 - ((hasLand ? tz : pz) - pz) * 4;
                var iso = (dx + dy + 32) * 1000;
                if (!hasLand) tz = (sbyte)pz;
                // ClassicUO Chunk.AddGameObject: land PriorityZ is Z-2, or AverageZ-2 when stretched. That keeps land under floors and the body.
                var landPrio = LandPriorityZ(tz, averageZ, stretched);
                // ClassicUO Land.AllowedToDraw is Graphic > 2 after the season graphic. Statics on that tile still draw.
                // AddTileToRenderList skips when PriorityZ > maxZ.
                if (land > 2 && landPrio <= _maxZ && assets.TryArtPixels(land, out var pix, out var w, out var h)) {
                    var landKey = 0x10000 | land;
                    var landPx = pix;
                    // LandView: out of range, then dead player EnableBlackWhiteEffect.
                    if (OutOfRange(wx, wy)) {
                        landKey = HueKey(landKey, 0x038B, false);
                        landPx = TintOf(landKey, pix, w, h, 0x038B, false);
                    }
                    else if (PlayerDead() && UOSettings.GetBool("EnableBlackWhiteEffect", true)) {
                        landKey = HueKey(landKey, 0x038E, false);
                        landPx = TintOf(landKey, pix, w, h, 0x038E, false);
                    }
                    _stamps.Add(new Stamp { Key = landKey, X = ox + sx - 22, Y = oy + sy - 22, W = w, H = h, Px = landPx, Ord = iso + landPrio, Kind = 0, Serial = 0, Graphic = land, Wx = wx, Wy = wy, Wz = tz });
                    // LandView draws the wet tile again at the water scale. The pick stamp stays the unscaled art.
                    if (animatedWater && LandWet(land)) {
                        WaterDest(w, h, out var dw, out var dh);
                        _stamps.Add(new Stamp { Key = landKey, X = ox + sx - 22, Y = oy + sy - 22, W = w, H = h, DestW = dw, DestH = dh, Px = landPx, Ord = iso + landPrio, Seq = 1, Kind = 0, Serial = 0, Graphic = land, Wx = wx, Wy = wy, Wz = tz });
                    }
                }
                _statics.Clear();
                _staticHues.Clear();
                // CopyStatics skips foliage 0x0C45..0x0DAF (pathfinding). Chunk.Load keeps those for draw.
                if (!MapPatches.CopyStatics(wx, wy, _statics) || _statics.Count == 0) {
                    _statics.Clear();
                    _staticHues.Clear();
                    if (!MapPatches.CopyPathStatics(wx, wy, _statics))
                        assets.CopyStatics(wx, wy, _statics);
                    if (!MapPatches.CopyPathStaticHues(wx, wy, _staticHues))
                        MapPatches.CopyStaticHues(wx, wy, _staticHues);
                }
                else MapPatches.CopyStaticHues(wx, wy, _staticHues);
                var mapStatics = _statics.Count;
                HouseManager.CopyDrawnPieces(wx, wy, _statics);
                _pieceHues.Clear();
                HouseManager.CopyPieceHues(wx, wy, _pieceHues);
                _pieceSerials.Clear();
                HouseManager.CopyDrawnPieceSerials(wx, wy, _pieceSerials);
                for (var si = 0; si < _statics.Count; si++) {
                    var (graphic, z) = _statics[si];
                    // ClassicUO Chunk.Load skips a static whose Color is 0 or 0xFFFF.
                    if (graphic == 0 || graphic == 0xFFFF) continue;
                    // IsRoof is the static id before +0x4000. A missing tiledata row still draws.
                    var tileGraphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, graphic);
                    // ClassicUO Static.UpdateGraphicBySeason and Multi.Create: AllowedToDraw = CanBeDrawn(World, Graphic) on the season graphic. House pieces share this list.
                    if (!CanBeDrawn(tileGraphic)) continue;
                    // GameSceneDrawingSorting skips a static whose ItemData.IsInternal. A missing tiledata row still draws.
                    if (TryTile(tileGraphic, out var internalStatic) && (internalStatic.Flags & TileFlag.Internal) != 0) continue;
                    if (!drawRoofs && TryTile(tileGraphic, out var roof) && roof.IsRoof) continue;
                    // ClassicUO GameSceneDrawingSorting.IsFoliageVisibleAtSeason. Statics call it. Multis do not. Season graphic is Static.Graphic.
                    if (si < mapStatics && TryTile(tileGraphic, out var seasonLeaf) && seasonLeaf.IsFoliage && !StaticFilters.IsMultiMovable(tileGraphic) && SeasonManager.Season >= Season.Winter) continue;
                    // Static case skips IsFoliage && TreeToStumps. Multi case skips foliage only when !IsMultiMovable.
                    if (treeToStumps && TryTile(tileGraphic, out var leaf) && leaf.IsFoliage && (si < mapStatics || !StaticFilters.IsMultiMovable(tileGraphic))) continue;
                    // ClassicUO GameSceneDrawingSorting static 969-975 and Multi 1004-1014. Season graphic is the vegetation id.
                    if (hideVegetation && !StaticFilters.IsMultiMovable(tileGraphic) && StaticFilters.IsVegetation(tileGraphic)) continue;
                    var staticShown = tileGraphic;
                    var stampGraphic = tileGraphic;
                    // ClassicUO Static.Graphic and Multi.Graphic are the season graphic. StaticView.Draw tests IsTree on Graphic, then draws TREE_REPLACE_GRAPHIC 0x0E59. The stamp keeps the season graphic, and CheckMouseSelection only swaps the art it tests. MultiView does not replace trees.
                    if (si < mapStatics && treeToStumps && StaticFilters.IsTree(tileGraphic, out _))
                        staticShown = 0x0E59;
                    if (TryTile(staticShown, out var staticTile) && staticTile.IsAnimation)
                        staticShown = (ushort)(staticShown + World.AnimatedStatics.AnimOffset(staticShown));
                    var id = staticShown + 0x4000;
                    if (id > 0xFFFF || !assets.TryArtPixels(id, out var ap, out var aw, out var ah) || ap == null || aw <= 0 || ah <= 0) {
                        if (staticShown == stampGraphic || stampGraphic + 0x4000 > 0xFFFF || !assets.TryArtPixels(stampGraphic + 0x4000, out ap, out aw, out ah) || ap == null || aw <= 0 || ah <= 0) continue;
                        id = stampGraphic + 0x4000;
                    }
                    // ClassicUO AddTileToRenderList uses PriorityZ, then CalculateObjectHeight, then skips when that is above maxZ.
                    var staticPrio = StaticPriorityZ(stampGraphic, z);
                    if (staticPrio > _maxZ) continue;
                    var ssx = sx;
                    var ssy = cy + (dx + dy) * 22 - (z - pz) * 4;
                    // ClassicUO MultiView adds Offset.Y + Offset.Z. BoatMovingManager copies the foundation Offset onto house.Components. Map statics stay unoffset.
                    if (si >= mapStatics) {
                        var pi = si - mapStatics;
                        if (pi < _pieceSerials.Count) {
                            World.BoatMovingManager.TryOffset(_pieceSerials[pi], out var pbox, out var pboy, out var pboz);
                            ssx += pbox;
                            ssy += pboy + pboz;
                        }
                    }
                    var staticKey = 0x20000 | id;
                    var staticPx = ap;
                    // ClassicUO Chunk.Load stores sb.Hue on the static. StaticView.Draw uses that Hue and ItemData.IsPartialHue. MultiView starts from the stored piece hue. Incorrect place and SelectedObject stay out.
                    ushort staticHue = 0;
                    var staticPartial = false;
                    if (si < mapStatics) {
                        if (si < _staticHues.Count) staticHue = _staticHues[si];
                        staticPartial = TryTile(tileGraphic, out var mapTile) && mapTile.IsPartialHue;
                    }
                    else {
                        var hi = si - mapStatics;
                        if (hi < _pieceHues.Count) staticHue = _pieceHues[hi];
                        staticPartial = TryTile(tileGraphic, out var houseTile) && houseTile.IsPartialHue;
                    }
                    if (OutOfRange(wx, wy)) {
                        staticHue = 0x038B;
                        staticPartial = false;
                    }
                    else if (PlayerDead() && UOSettings.GetBool("EnableBlackWhiteEffect", true)) {
                        staticHue = 0x038E;
                        staticPartial = false;
                    }
                    if ((staticHue & 0x8000) != 0) {
                        staticPartial = true;
                        staticHue = (ushort)(staticHue & 0x7FFF);
                    }
                    if ((staticHue & 0x3FFF) != 0) {
                        staticKey = HueKey(staticKey, staticHue, staticPartial);
                        staticPx = TintOf(staticKey, ap, aw, ah, staticHue, staticPartial);
                    }
                    _stamps.Add(new Stamp { Key = staticKey, X = ox + ssx - aw / 2, Y = oy + ssy - ah + 22, W = aw, H = ah, Px = staticPx, Ord = iso + staticPrio, Kind = 1, Serial = 0, Graphic = stampGraphic, Wx = wx, Wy = wy, Wz = z, IsPiece = si >= mapStatics });
                    // View.DrawStaticAnimated. House pieces stay on MultiView, which leaves isWet false.
                    if (si < mapStatics && animatedWater && TryTile(tileGraphic, out var wetStatic) && wetStatic.IsWet) {
                        WaterDest(aw, ah, out var dw, out var dh);
                        _stamps.Add(new Stamp { Key = staticKey, X = ox + ssx - aw / 2, Y = oy + ssy - ah + 22, W = aw, H = ah, DestW = dw, DestH = dh, Px = staticPx, Ord = iso + staticPrio, Seq = 1, Kind = 1, Serial = 0, Graphic = stampGraphic, Wx = wx, Wy = wy, Wz = z });
                    }
                }
            }
        AddBody(assets, ox, oy, UOLoginNet.PlayerSerial, UOLoginNet.PlayerBody, UOLoginNet.PlayerDirection, 0, 0, pz, UOLoginNet.MobileHue(UOLoginNet.PlayerSerial));
        foreach (var entry in World.Mobiles) {
            if (entry.Value is not Mobile m || m.Serial == UOLoginNet.PlayerSerial) continue;
            var dx = m.X - px;
            var dy = m.Y - py;
            if (dx > radius || dx < -radius || dy > radius || dy < -radius) continue;
            if (LiftPriorityZ((sbyte)m.Z) > _maxZ) continue;
            // ClassicUO GameSceneDrawingSorting.HasSurfaceOverhead. The player is never hidden.
            if (HasSurfaceOverhead(assets, m)) continue;
            AddBody(assets, ox, oy, m.Serial, m.Body, m.Direction, dx, dy, m.Z, m.Hue);
        }
        NoteHeld();
        foreach (var entry in World.Items) {
            if (entry.Value is not Item it || _held.Contains(it.Serial) || it.Serial == UOLoginNet.HeldSerial) continue;
            // ClassicUO draws ground items only. Item.OnGround is Container == 0.
            if (!it.OnGround) continue;
            var dx = it.X - px;
            var dy = it.Y - py;
            if (dx > radius || dx < -radius || dy > radius || dy < -radius) continue;
            // GameSceneDrawingSorting ProcessAlpha skips IsRoof when DrawRoofs is false.
            if (!drawRoofs && TryTile((ushort)(it.Graphic & 0x7FFF), out var itemRoof) && itemRoof.IsRoof) continue;
            if (it.IsCorpse) {
                AddCorpse(assets, ox, oy, it, dx, dy, cx, cy, pz);
                continue;
            }
            // ClassicUO Item.CheckGraphicChange: a non-corpse, non-multi item sets AllowedToDraw = CanBeDrawn(World, Graphic). DisplayedGraphic is the coin or multi art, not this test. A graphic at or above 0x4000, or UOLoginNet.IsMulti, skips CanBeDrawn.
            if (it.Graphic < 0x4000 && !UOLoginNet.IsMulti(it.Serial) && !CanBeDrawn(it.Graphic)) continue;
            // GameSceneDrawingSorting skips a non-corpse item whose tiledata IsInternal. Corpses already returned.
            if (TryTile((ushort)(it.Graphic & 0x7FFF), out var itemInternal) && (itemInternal.Flags & TileFlag.Internal) != 0) continue;
            // ClassicUO item case: IsFoliageVisibleAtSeason only when !item.IsMulti. MultiMovable is the raw 64-bit tiledata bit.
            if (!UOLoginNet.IsMulti(it.Serial) && TryTile((ushort)(it.Graphic & 0x7FFF), out var seasonItem) && seasonItem.IsFoliage && !StaticFilters.IsMultiMovable((ushort)(it.Graphic & 0x7FFF)) && SeasonManager.Season >= Season.Winter) continue;
            // GameSceneDrawingSorting item case: skip foliage only when !IsMultiMovable && IsFoliage && TreeToStumps.
            if (treeToStumps && TryTile((ushort)(it.Graphic & 0x7FFF), out var itemLeaf) && itemLeaf.IsFoliage && !StaticFilters.IsMultiMovable((ushort)(it.Graphic & 0x7FFF))) continue;
            var shown = (ushort)(it.Graphic & 0x7FFF);
            var coin = shown == 0x0EEA || shown == 0x0EED || shown == 0x0EF0;
            if (coin) {
                if (it.Amount > 5) shown = (ushort)(shown + 2);
                else if (it.Amount > 1) shown = (ushort)(shown + 1);
            }
            var hasTile = TryTile((ushort)(it.Graphic & 0x7FFF), out var itemTile);
            // ClassicUO ItemView.Draw: FieldsType 2 replaces an animated field graphic. AnimOffset stays on the else branch.
            ushort fieldHue = 0;
            var fieldReplaced = false;
            if (hasTile && itemTile.IsAnimation && UOSettings.GetInt("FieldsType", 0) == 2) {
                var fieldGraphic = (ushort)(it.Graphic & 0x7FFF);
                if (StaticFilters.IsFireField(fieldGraphic)) {
                    shown = 0x1826;
                    fieldHue = 0x0020;
                    fieldReplaced = true;
                }
                else if (StaticFilters.IsParalyzeField(fieldGraphic)) {
                    shown = 0x1826;
                    fieldHue = 0x0058;
                    fieldReplaced = true;
                }
                else if (StaticFilters.IsEnergyField(fieldGraphic)) {
                    shown = 0x1826;
                    fieldHue = 0x0070;
                    fieldReplaced = true;
                }
                else if (StaticFilters.IsPoisonField(fieldGraphic)) {
                    shown = 0x1826;
                    fieldHue = 0x0044;
                    fieldReplaced = true;
                }
                else if (StaticFilters.IsWallOfStone(fieldGraphic)) {
                    shown = 0x1826;
                    fieldHue = 0x038A;
                    fieldReplaced = true;
                }
            }
            if (!fieldReplaced && hasTile && itemTile.IsAnimation)
                shown = (ushort)(shown + World.AnimatedStatics.AnimOffset(shown));
            var id = shown + 0x4000;
            if (id > 0xFFFF || !assets.TryArtPixels(id, out var ap, out var aw, out var ah)) continue;
            World.BoatMovingManager.TryOffset(it.Serial, out var box, out var boy, out var boz);
            var sx = cx + (dx - dy) * 22 + box;
            // ClassicUO ItemView.Draw adds Offset.Y + Offset.Z. MobileView subtracts Offset.Z.
            var sy = cy + (dx + dy) * 22 - (it.Z - pz) * 4 + boz + boy;
            var itemKey = 0x20000 | id;
            var itemPx = ap;
            // ItemView. Hue starts at Item.Hue. Out of range is 0x038B. A dead player with EnableBlackWhiteEffect is 0x038E.
            ushort itemHue = fieldReplaced ? fieldHue : it.Hue;
            var itemPartial = hasTile && itemTile.IsPartialHue;
            // ItemView: SelectedContainer paints the ground bag 0x0035 with partial off.
            // ContainerGump sets that only while the pointer is over the gump and HighlightContainerWhenSelected is on.
            if (hasTile && itemTile.IsContainer && SelectedContainer(it.Serial)) {
                itemHue = 0x0035;
                itemPartial = false;
            }
            if (OutOfRange(it.X, it.Y)) {
                itemHue = 0x038B;
            }
            else if (PlayerDead() && UOSettings.GetBool("EnableBlackWhiteEffect", true)) {
                itemHue = 0x038E;
            }
            // ItemView else: Hidden is flags bit 0x80. Out of range and death already replaced the hue.
            else if ((UOLoginNet.ItemFlags(it.Serial) & 0x80) != 0) {
                itemHue = 0x038E;
            }
            // ClassicUO ShaderHueTranslator.GetHueVector runs after the hue replacements. Bit 0x8000 is partial hue.
            if ((itemHue & 0x8000) != 0) {
                itemPartial = true;
                itemHue = (ushort)(itemHue & 0x7FFF);
            }
            if ((itemHue & 0x3FFF) != 0) {
                itemKey = HueKey(itemKey, itemHue, itemPartial);
                itemPx = TintOf(itemKey, ap, aw, ah, itemHue, itemPartial);
            }
            var itemX = ox + sx - aw / 2;
            var itemY = oy + sy - ah + 22;
            var itemPrio = StaticPriorityZ((ushort)(it.Graphic & 0x7FFF), (sbyte)it.Z);
            if (itemPrio > _maxZ) continue;
            var itemOrd = (dx + dy + 32) * 1000 + itemPrio;
            // ItemView.CheckMouseSelection uses the FieldsType 2 replacement graphic for the pixel test.
            var itemStampGraphic = fieldReplaced ? shown : it.Graphic;
            if (!coin && it.Amount > 1 && hasTile && itemTile.IsGeneric)
                _stamps.Add(new Stamp { Key = itemKey, X = itemX - 5, Y = itemY - 5, W = aw, H = ah, Px = itemPx, Ord = itemOrd, Seq = 0, Kind = 2, Serial = it.Serial, Graphic = itemStampGraphic, Wx = it.X, Wy = it.Y, Wz = it.Z });
            _stamps.Add(new Stamp { Key = itemKey, X = itemX, Y = itemY, W = aw, H = ah, Px = itemPx, Ord = itemOrd, Seq = 1, Kind = 2, Serial = it.Serial, Graphic = itemStampGraphic, Wx = it.X, Wy = it.Y, Wz = it.Z });
        }
        _stamps.Sort((a, b) => {
            var c = (a.Wx + a.Wy) - (b.Wx + b.Wy);
            if (c != 0) return c;
            c = a.Ord - b.Ord;
            if (c != 0) return c;
            c = a.Kind - b.Kind;
            return c != 0 ? c : a.Seq - b.Seq;
        });
        var scale = LightScale();
        // Land diamonds of nearer tiles would cover the body. Mobiles blit after land and statics.
        foreach (var s in _stamps) {
            if (s.Kind >= 3) continue;
            PaintStamp(sink, s, scale);
        }
        foreach (var s in _stamps) {
            if (s.Kind < 3) continue;
            PaintStamp(sink, s, scale);
        }
        MovingEffect.Draw(ox, oy, this);
        // ClassicUO GameScene draws weather in the world pass, before DrawUI health lines and world text.
        DrawWeather(sink, ox, oy, scale);
        World.HealthLines.Draw(ox, oy);
        // ClassicUO GameCursor.Draw ShowTargetRangeIndicator after AuraOnMouse. TryRange is Chebyshev on the last pick.
        if (World.TargetManager.TryRange(out var range)) {
            var dist = range.ToString();
            sink.DrawText(UIManager.MouseX - 26, UIManager.MouseY - 21, dist, 1, 3);
            sink.DrawText(UIManager.MouseX - 25, UIManager.MouseY - 20, dist, 0, 3);
        }
        DrawPreview(sink, ox, oy, assets, px, py, pz);
        // ClassicUO GameScene.DrawUI draws health lines, then WorldTextManager.ProcessWorldText(true) and Draw.
        World.WorldTextManager.ProcessWorldText(true);
        World.WorldTextManager.Draw(ox, oy, 0);
    }

    /// <summary>ClassicUO GameScene.AddMultiTargetLiteView without a GameObject. Stamps MultiTargetInfo.Model at the TryPick tile minus the packet offsets.</summary>
    void DrawPreview(IGumpArt sink, int ox, int oy, Assets assets, int px, int py, int pz) {
        var info = World.TargetManager.MultiTargetInfo;
        if (info == null || assets == null) return;
        if (!TryPick(UIManager.MouseX, UIManager.MouseY, out var hit)) return;
        var gx = hit.X - info.XOff;
        var gy = hit.Y - info.YOff;
        var gz = hit.Z - info.ZOff;
        ViewCenter(out var cx, out var cy);
        var dx = gx - px;
        var dy = gy - py;
        var sx = cx + (dx - dy) * 22;
        var sy = cy + (dx + dy) * 22 - (gz - pz) * 4;
        var id = info.Model + 0x4000;
        if (id > 0xFFFF || !assets.TryArtPixels(id, out var ap, out var aw, out var ah) || ap == null || aw <= 0 || ah <= 0) return;
        var key = 0x560000 | id;
        var shown = ap;
        var hue = info.Hue;
        if ((hue & 0x8000) != 0) hue = (ushort)(hue & 0x7FFF);
        if ((hue & 0x3FFF) != 0) {
            key = HueKey(key, hue, false);
            shown = TintOf(key, ap, aw, ah, hue, false);
        }
        sink.DrawRaw(key, ox + sx - aw / 2, oy + sy - ah + 22, aw, ah, shown, aw, ah);
    }

    void AddBody(Assets assets, int ox, int oy, uint serial, int body, int direction, int dx, int dy, int z, ushort storedHue) {
        if (body <= 0 || assets == null) return;
        var animBody = body;
        // ClassicUO Mobile.GetGraphicForAnimation remaps ghosts before the anim lookup.
        if (animBody == 0x0192 || animBody == 0x0193) animBody -= 2;
        else if (animBody == 0x02B6) animBody = 667;
        else if (animBody == 0x02B7) animBody = 666;
        var dir = direction & 7;
        var moving = StepSlide(serial, dir, UOLoginNet.PlayerX + dx, UOLoginNet.PlayerY + dy, out var run, out var sox, out var soy);
        var war = serial == UOLoginNet.PlayerSerial ? UOLoginNet.InWarMode : (UOLoginNet.MobileFlags(serial) & 0x40) != 0;
        var two = TwoHanded(serial);
        int action;
        byte frame;
        int count;
        var sitGroup = 0;
        if (UOLoginNet.TryDirectAnim(serial, out var directGroup, out frame) && assets.TryFrameCount(animBody, directGroup, dir, out count) && count > 0) {
            IdleAnimation.ServerAnim(serial);
            action = directGroup;
            sitGroup = action;
            frame = (byte)(frame % count);
        }
        else {
            UOLoginNet.TryServerAnim(serial, out var fromServer, out var raw, out frame);
            // ClassicUO GetGroupForAnimation treats AnimationFromServer && group != 0xFF. A stored 0xFF is no animation.
            if (fromServer && raw == 0xFF) fromServer = false;
            if (fromServer) IdleAnimation.ServerAnim(serial);
            else {
                IdleAnimation.ClearServer(serial);
                UOLoginNet.CopyEquip(serial, _worn);
                var mounted = Mounted(_worn);
                IdleAnimation.Consider(assets, serial, animBody, war, mounted);
            }
            action = LiveGroup(assets, serial, body, animBody, moving, run, war, two, fromServer, raw);
            // ClassicUO TryGetSittingInfo reads GetGroupForAnimation, before the idle group replaces it.
            sitGroup = action;
            var idleGroup = -1;
            if (!moving && UOLoginNet.TryIdle(serial, out var idle)) {
                action = idle;
                idleGroup = idle;
            }
            if (!assets.TryFrameCount(animBody, action, dir, out count)) {
                if (action == 0 || !assets.TryFrameCount(animBody, 0, dir, out count)) {
                    if (!TryGetSittingInfo(assets, serial, body, UOLoginNet.PlayerX + dx, UOLoginNet.PlayerY + dy, z, sitGroup, out _)) return;
                }
                else action = 0;
            }
            if (count <= 0 && !TryGetSittingInfo(assets, serial, body, UOLoginNet.PlayerX + dx, UOLoginNet.PlayerY + dy, z, sitGroup, out _)) return;
            if (count > 0) frame = (byte)(frame % count);
            if (idleGroup >= 0 && action == idleGroup) IdleAnimation.Saw(serial, frame, count);
        }
        var hx = UOLoginNet.PlayerX + dx;
        var hy = UOLoginNet.PlayerY + dy;
        var sitting = false;
        var charSitting = false;
        var sitMirror = false;
        var sitFileDir = dir;
        var sitOffX = 0;
        var sitOffY = 0;
        // ClassicUO MobileView sitting replaces the group after TryGetSittingInfo.
        if (TryGetSittingInfo(assets, serial, body, hx, hy, z, sitGroup, out var seat)) {
            sitting = true;
            action = 4;
            frame = 0;
            var sitDir = (byte)(direction & 7);
            sitMirror = false;
            ChairTable.FixSittingDirection(ref sitDir, ref sitMirror, ref sitOffX, ref sitOffY, ref seat);
            sitOffY += 4;
            var verSit = UltimaOnline.Current?.Version ?? default;
            // ClassicUO MobileView sitting reads Mobile.IsGargoyle. The || binds after &&, so 0x029B matches on any client.
            var sitGargoyle = (verSit >= ClientVersion.CV_7000 && body == 0x029A) || body == 0x029B;
            if (sitDir == 3) {
                if (sitGargoyle) {
                    sitOffY -= 30 - 4;
                    action = 42;
                }
                else action = 25;
            }
            else if (sitGargoyle) action = 42;
            else charSitting = true;
            // FixSittingDirection leaves ClassicUO's file direction. GameX TryBodyFrame takes that same 0-4 index and does not flip it.
            sitFileDir = sitDir;
            dir = sitDir;
            if (!assets.TryFrameCount(animBody, action, dir, out count) || count <= 0) return;
        }
        if (!assets.TryBodyFrame(animBody, action, dir, frame, out var pix, out var w, out var h, out var cx, out var cy)) return;
        World.HealthLines.NoteBody(serial, w);
        if (UOLoginNet.StepAnim(serial, count)) World.CorpseManager.Remove(0, serial);
        ViewCenter(out var vx, out var vy);
        World.BoatMovingManager.TryOffset(serial, out var box, out var boy, out var boz);
        var sx = vx + (dx - dy) * 22 + sox + box + sitOffX;
        var sy = vy + (dx + dy) * 22 - (z - UOLoginNet.PlayerZ) * 4 - boz + soy + boy - 3 + sitOffY;
        var overrided = OverrideHue(serial, body, UOLoginNet.PlayerX + dx, UOLoginNet.PlayerY + dy);
        // Body passes a null entity, so tile partial stays false.
        MobileArt.ResolveHue(overrided, storedHue, false, out var hue, out var partial);
        var frameKey = MobileArt.FrameKey(animBody, action, dir, frame);
        var key = HueKey(frameKey, hue, partial);
        var shown = TintOf(key, pix, w, h, hue, partial);
        var ord = (dx + dy + 32) * 1000 + LiftPriorityZ((sbyte)z);
        var hg = (ushort)body;
        var stampX = ox + sx - (sitting && sitMirror ? w - cx : cx);
        var stampY = oy + sy - cy - h;
        var stampW = w;
        var stampH = h;
        var stampPx = shown;
        var stampKey = key;
        // ClassicUO DrawInternal mirrors file directions 1 and 3 when FixSittingDirection set IsFlipped. TryBodyFrame does not flip those directions.
        if (sitting && sitMirror && !charSitting) {
            stampPx = MobileArt.Flip(shown, w, h);
            stampKey = key ^ 0x20000000;
        }
        if (charSitting) {
            // DrawInternal y is the unsheared sprite top. CalculateSitAnimation records the body waist from that y.
            MobileArt.BeginSit(stampY, h);
            if (MobileArt.SitRaster(pix, w, h, sitMirror, true, out var sitPx, out stampW, out stampH, out var sitDx, out var sitDy)) {
                stampX = ox + sx - (sitMirror ? w - cx : cx) + sitDx;
                stampY = oy + sy - cy - h + sitDy;
                stampKey = key ^ 0x40000000 ^ (sitMirror ? 0x20000000 : 0);
                stampPx = TintOf(stampKey, sitPx, stampW, stampH, hue, partial);
            }
        }
        _stamps.Add(new Stamp { Key = stampKey, X = stampX, Y = stampY, W = stampW, H = stampH, Px = stampPx, Ord = ord, Kind = 3, Serial = serial, Graphic = hg, Wx = hx, Wy = hy, Wz = z });
        UOLoginNet.CopyEquip(serial, _worn);
        _art.Clear();
        MobileArt.Draw(assets, _worn, animBody, action, direction & 7, frame, moving, run, war, two, ox + sx, oy + sy, ord, _art, overrided, serial, false, charSitting, sitting ? sitFileDir : -1, sitMirror);
        foreach (var s in _art) {
            var k = HueKey(s.Key, s.Hue, s.Partial);
            var p = TintOf(k, s.Px, s.W, s.H, s.Hue, s.Partial);
            _stamps.Add(new Stamp { Key = k, X = s.X, Y = s.Y, W = s.W, H = s.H, Px = p, Ord = s.Ord, Seq = s.Seq, Kind = 3, Serial = serial, Graphic = hg, Wx = hx, Wy = hy, Wz = z });
        }
    }

    /// <summary>
    /// ClassicUO ItemView.DrawCorpse. Amount is the body. Direction is the low three bits of Layer after the 0x7F mask.
    /// CheckGraphicChange sets UsedLayer from Direction.Running (0x80) and AnimIndex to 99, so the draw stays on the last frame.
    /// Hue is the item hue. The body has no tiledata partial. Equipment is MobileArt.Draw when CopyEquip returns rows for this serial.
    /// </summary>
    void AddCorpse(Assets assets, int ox, int oy, Item it, int dx, int dy, int cx, int cy, int pz) {
        if (World.CorpseManager.Exists(it.Serial, 0)) return;
        var body = it.Amount;
        if (body == 0) return;
        var dir = (it.Layer & 0x7F) & 7;
        // ClassicUO DrawCorpse leaves GetDeathAction isRunning false. A sea monster is group 8.
        var action = IdleAnimation.CorpseDeathGroup(body, (it.Layer & 0x80) != 0);
        if (!assets.TryFrameCount(body, action, dir, out var count) || count <= 0) return;
        var frame = count - 1;
        if (!assets.TryBodyFrame(body, action, dir, frame, out var pix, out var w, out var h, out var bx, out var by)) return;
        World.BoatMovingManager.TryOffset(it.Serial, out var box, out var boy, out var boz);
        var sx = cx + (dx - dy) * 22 + box;
        // ClassicUO ItemView.Draw adds Offset.Y + Offset.Z. DrawCorpse uses that same item offset.
        var sy = cy + (dx + dy) * 22 - (it.Z - pz) * 4 + boz + boy;
        // ItemView.Draw passes posY - 3. DrawCorpse's +22 is this tile center.
        var anchorX = ox + sx;
        var anchorY = oy + sy - 3;
        // ItemView replaces the corpse hue with OUT_RANGE_COLOR. Partial stays false, so the hue is solid.
        var overrided = OutOfRange(it.X, it.Y) ? (ushort)0x038B
            : PlayerDead() && UOSettings.GetBool("EnableBlackWhiteEffect", true) ? (ushort)0x038E
            : (ushort)0;
        MobileArt.ResolveHue(overrided, it.Hue, false, out var hue, out var partial);
        var key = HueKey(MobileArt.FrameKey(body, action, dir, frame), hue, partial);
        var shown = TintOf(key, pix, w, h, hue, partial);
        var corpsePrio = LiftPriorityZ((sbyte)it.Z);
        if (corpsePrio > _maxZ) return;
        var ord = (dx + dy + 32) * 1000 + corpsePrio;
        _stamps.Add(new Stamp { Key = key, X = anchorX - bx, Y = anchorY - by - h, W = w, H = h, Px = shown, Ord = ord, Kind = 2, Serial = it.Serial, Graphic = it.Graphic, Wx = it.X, Wy = it.Y, Wz = it.Z });
        UOLoginNet.CopyEquip(it.Serial, _worn);
        if (_worn.Count == 0) return;
        _art.Clear();
        MobileArt.Draw(assets, _worn, body, action, dir, frame, false, false, false, false, anchorX, anchorY, ord, _art, overrided, 0, true);
        foreach (var s in _art) {
            var k = HueKey(s.Key, s.Hue, s.Partial);
            var p = TintOf(k, s.Px, s.W, s.H, s.Hue, s.Partial);
            _stamps.Add(new Stamp { Key = k, X = s.X, Y = s.Y, W = s.W, H = s.H, Px = p, Ord = s.Ord, Seq = s.Seq, Kind = 2, Serial = it.Serial, Graphic = it.Graphic, Wx = it.X, Wy = it.Y, Wz = it.Z });
        }
    }

    /// <summary>ClassicUO GameObject.Distance and Constants.OUT_RANGE_COLOR (0x038B). Distance is from World.RangeSize. The player Distance is 0.</summary>
    static bool OutOfRange(int x, int y) =>
        UOSettings.GetBool("NoColorObjectsOutOfRange", false) && Math.Max(Math.Abs(x - UOLoginNet.RangeX), Math.Abs(y - UOLoginNet.RangeY)) > UOLoginNet.ViewRange;

    /// <summary>ClassicUO Mobile.IsDead. Ghost graphics, or the 0xBF dead flag.</summary>
    static bool PlayerDead() {
        var body = UOLoginNet.PlayerBody;
        if (body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x2B6 || body == 0x02B7) return true;
        return UOLoginNet.IsDead(UOLoginNet.PlayerSerial);
    }

    /// <summary>ClassicUO ContainerGump.Update sets SelectedContainer while the pointer is over that gump.</summary>
    static bool SelectedContainer(uint serial) {
        if (!UOSettings.GetBool("HighlightContainerWhenSelected", false)) return false;
        var over = UIManager.MouseOverControl;
        if (over == null) return false;
        while (over.Parent != null) over = over.Parent;
        return over is ContainerGump bag && bag.LocalSerial == serial;
    }

    ushort OverrideHue(uint serial, int body, int x, int y) {
        // MobileView checks this before the hidden hue and uses a solid hue (vector Y = 1). The player body is never out of range.
        if (serial != UOLoginNet.PlayerSerial && OutOfRange(x, y)) return 0x038B;
        // MobileView tints every body 0x038E while the player is dead and EnableBlackWhiteEffect is on.
        if (PlayerDead() && UOSettings.GetBool("EnableBlackWhiteEffect", true)) return 0x038E;
        ushort hue = 0;
        if ((UOLoginNet.MobileFlags(serial) & 0x80) != 0) hue = 0x038E;
        else if ((serial & 0x80000000) != 0) {
            if (!MobileArt.IsHuman(body)) hue = 0x0386;
        }
        else {
            // MobileView. Highlight toggles default on. PoisonHue 0x0044, ParalyzedHue 0x014C, InvulnerableHue 0x0030.
            var flags = UOLoginNet.MobileFlags(serial);
            var noto = (NotorietyFlag)UOLoginNet.MobileNotoriety(serial);
            var ver = UltimaOnline.Current?.Version ?? default;
            // Mobile.IsPoisoned: 7.0+ is the SA health-bar bool. Older clients use Flags.Poisoned 0x04, including the 0x17 copy.
            UOLoginNet.TryHealthBar(serial, out var barPoison, out var barYellow);
            var poisoned = ver >= ClientVersion.CV_7000 ? barPoison : (flags & 0x04) != 0 || barPoison;
            // MobileView: poison only when HighlightMobilesByPoisoned, using PoisonHue.
            if (UOSettings.GetBool("HighlightMobilesByPoisoned", true) && poisoned)
                hue = (ushort)UOSettings.GetInt("PoisonHue", 0x0044);
            // Mobile.IsParalyzed is Flags.Frozen 0x01. MobileView applies ParalyzedHue only when HighlightMobilesByParalize and notoriety is not Invulnerable.
            if (UOSettings.GetBool("HighlightMobilesByParalize", true) && (flags & 0x01) != 0 && noto != NotorietyFlag.Invulnerable)
                hue = (ushort)UOSettings.GetInt("ParalyzedHue", 0x014C);
            // Mobile.IsYellowHits is Flags.YellowBar 0x08. 0x17 stores that bit on the health bar. MobileView applies InvulnerableHue only when HighlightMobilesByInvul and notoriety is not Invulnerable.
            if (UOSettings.GetBool("HighlightMobilesByInvul", true) && noto != NotorietyFlag.Invulnerable && ((flags & 0x08) != 0 || barYellow))
                hue = (ushort)UOSettings.GetInt("InvulnerableHue", 0x0030);
        }
        // MobileView also tints SelectedObject while targeting. SelectedObject is absent.
        if (serial != UOLoginNet.PlayerSerial && UOLoginNet.LastAttack == serial)
            hue = Notoriety.GetHue((NotorietyFlag)UOLoginNet.MobileNotoriety(serial));
        return hue;
    }

    // Hue 0 returns the frame key. The index and partial share the shade-key cache.
    int HueKey(int frameKey, ushort hue, bool partial) {
        var index = hue & 0x3FFF;
        if (index == 0) return frameKey;
        long id = (1L << 48) | ((long)(uint)frameKey << 16) | (uint)index;
        if (partial) id |= 0x8000;
        if (_shadeId.TryGetValue(id, out var k)) return k;
        k = 0x68000000 + _shadeSeq++;
        _shadeId[id] = k;
        return k;
    }

    byte[] TintOf(int key, byte[] src, int w, int h, ushort hue, bool partial) {
        if ((hue & 0x3FFF) == 0 || src == null) return src;
        var id = (1L << 49) | (uint)key;
        if (_shadePx.TryGetValue(id, out var buf)) return buf;
        buf = MobileArt.Tint(src, w, h, hue, partial);
        _shadePx[id] = buf;
        return buf;
    }

    bool TwoHanded(uint serial) {
        UOLoginNet.CopyEquip(serial, _worn);
        foreach (var e in _worn)
            if (e.Layer == 0x02) return true;
        return false;
    }

    /// <summary>ClassicUO Mobile.IsMounted. The boat graphic 0x3E96 is not a mount, and a mount anim graphic of 0xFFFF is not mounted.</summary>
    internal static bool Mounted(uint serial) {
        UOLoginNet.CopyEquip(serial, MountWorn);
        return Mounted(MountWorn);
    }

    static readonly List<UOEquipState> MountWorn = [];

    static bool Mounted(List<UOEquipState> worn) {
        for (var i = 0; i < worn.Count; i++) {
            var e = worn[i];
            if (e.Layer != 0x19 || e.Graphic == 0xFFFF || e.Graphic == 0x3E96) continue;
            return MountAnim(e.Graphic) != 0xFFFF;
        }
        return false;
    }

    // ClassicUO Item.GetGraphicForAnimation for layer Mount. Ethereal ids return before the table. AnimID wins after it.
    static ushort MountAnim(ushort graphic) {
        if (graphic == 0x3E9B || graphic == 0x3E9D) return 0x00C0;
        if (graphic == 0x3E9C) return 0x00BF;
        var body = graphic;
        if (TryMount(graphic, out var anim)) body = anim;
        if (TryTile(graphic, out var tile) && tile.AnimID != 0) body = (ushort)tile.AnimID;
        return body;
    }

    static bool TryMount(ushort graphic, out ushort anim) {
        anim = 0;
        switch (graphic) {
            case 0x3E90: anim = 0x0114; return true;
            case 0x3E91: anim = 0x0115; return true;
            case 0x3E92: anim = 0x011C; return true;
            case 0x3E94: anim = 0x00F3; return true;
            case 0x3E95: anim = 0x00A9; return true;
            case 0x3E97: anim = 0x00C3; return true;
            case 0x3E98: anim = 0x00C2; return true;
            case 0x3E9A: anim = 0x00C1; return true;
            case 0x3E9B: anim = 0x00C0; return true;
            case 0x3E9C: anim = 0x00BF; return true;
            case 0x3E9D: anim = 0x00C0; return true;
            case 0x3E9E: anim = 0x00BE; return true;
            case 0x3EA0: anim = 0x00E2; return true;
            case 0x3EA1: anim = 0x00E4; return true;
            case 0x3EA2: anim = 0x00CC; return true;
            case 0x3EA3: anim = 0x00D2; return true;
            case 0x3EA4: anim = 0x00DA; return true;
            case 0x3EA5: anim = 0x00DB; return true;
            case 0x3EA6: anim = 0x00DC; return true;
            case 0x3EA7: anim = 0x0074; return true;
            case 0x3EA8: anim = 0x0075; return true;
            case 0x3EA9: anim = 0x0072; return true;
            case 0x3EAA: anim = 0x0073; return true;
            case 0x3EAB: anim = 0x00AA; return true;
            case 0x3EAC: anim = 0x00AB; return true;
            case 0x3EAD: anim = 0x0084; return true;
            case 0x3EAF: anim = 0x0078; return true;
            case 0x3EB0: anim = 0x0079; return true;
            case 0x3EB1: anim = 0x0077; return true;
            case 0x3EB2: anim = 0x0076; return true;
            case 0x3EB3: anim = 0x0090; return true;
            case 0x3EB4: anim = 0x007A; return true;
            case 0x3EB5: anim = 0x00B1; return true;
            case 0x3EB6: anim = 0x00B2; return true;
            case 0x3EB7: anim = 0x00B3; return true;
            case 0x3EB8: anim = 0x00BC; return true;
            case 0x3EBA: anim = 0x00BB; return true;
            case 0x3EBB: anim = 0x0319; return true;
            case 0x3EBC: anim = 0x0317; return true;
            case 0x3EBD: anim = 0x031A; return true;
            case 0x3EBE: anim = 0x031F; return true;
            case 0x3EC3: anim = 0x02D4; return true;
            case 0x3EC5: anim = 0x00D5; return true;
            case 0x3EC6: anim = 0x01B0; return true;
            case 0x3EC7: anim = 0x04E6; return true;
            case 0x3EC8: anim = 0x04E7; return true;
            case 0x3EC9: anim = 0x042D; return true;
            case 0x3ECA: anim = 0x0579; return true;
            case 0x3ECB: anim = 0x057F; return true;
            case 0x3ECC: anim = 0x0582; return true;
            case 0x3ECD: anim = 0x0580; return true;
            case 0x3ECE: anim = 0x059A; return true;
            case 0x3ECF: anim = 0x05A0; return true;
            case 0x3ED0: anim = 0x05A1; return true;
            case 0x3ED1: anim = 0x05E6; return true;
            case 0x3ED2: anim = 0x05F6; return true;
            case 0x3ED3: anim = 0x05F7; return true;
            case 0x3ED4: anim = 0x060A; return true;
            case 0x3ED5: anim = 0x060B; return true;
            case 0x3ED6: anim = 0x060C; return true;
            case 0x3ED7: anim = 0x060D; return true;
            case 0x3ED8: anim = 0x060F; return true;
            case 0x3ED9: anim = 0x0610; return true;
            case 0x3EDA: anim = 0x0590; return true;
            case 0x3EDB: anim = 0x0611; return true;
            case 0x3EDC: anim = 0x0666; return true;
            case 0x3EDD: anim = 0x0581; return true;
            case 0x3EDE: anim = 0x0673; return true;
            case 0x3EDF: anim = 0x0674; return true;
            case 0x3EE0: anim = 0x0675; return true;
            case 0x3EE1: anim = 0x0678; return true;
            case 0x3EE2: anim = 0x0679; return true;
            case 0x3EE4: anim = 0x06C1; return true;
            case 0x3F3A: anim = 0x00D5; return true;
            default: return false;
        }
    }

    /// <summary>
    /// ClassicUO GetGroupForAnimation. GroupFor is the play-path group. People, UOP animal, mount, and flying gargoyle follow.
    /// ConvertBodyIfNeeded stays out. A stored server group skips those overrides.
    /// </summary>
    internal int LiveGroup(Assets assets, uint serial, int body, int animBody, bool moving, bool run, bool war, bool two, bool fromServer, ushort raw) {
        var group = assets.GroupFor((ushort)animBody, moving, run, war, two, fromServer, raw);
        // ClassicUO GetGroupForAnimation people and UOP animal. ConvertBodyIfNeeded stays out.
        if (!fromServer) group = (byte)PeopleOrAnimalGroup(assets, serial, animBody, body, moving, run, war, group);
        // ClassicUO GetGroupForAnimation: a mounted person stands on 25, or 28 when the two-hand light AnimID is the body, walks on 23, and runs on 24.
        if (!fromServer && IdleAnimation.People(animBody) && Mounted(serial)) {
            if (!moving) return LightHand(serial, animBody) ? 28 : 25;
            return run ? 24 : 23;
        }
        // ClassicUO GetGroupForAnimation: a flying gargoyle person stands on 65 in war and 64 in peace, walks on 62, and runs on 63. CalculateHight sets 19 while flying for a monster, and for an animal only with CalculateOffsetLowGroupExtended, when neither CalculateOffsetByPeopleGroup nor CalculateOffsetByLowGroup is set. Gargoyle uses the mobile body, not the ghost remap.
        if (!fromServer) {
            var ver = UltimaOnline.Current?.Version ?? default;
            var flying = ver >= ClientVersion.CV_7000 && (UOLoginNet.MobileFlags(serial) & 0x04) != 0;
            if (flying) {
                var type = IdleAnimation.TypeOf(animBody);
                var animFlags = IdleAnimation.FlagsOf(animBody);
                if ((animFlags & 0x20) != 0) type = 0;
                else if ((animFlags & 0x40) != 0) type = 2;
                if ((type == 0 || (type == 2 && (animFlags & 0x20) != 0)) && (animFlags & 0x400) == 0 && (animFlags & 0x40) == 0) return 19;
                var gargoyle = (ver >= ClientVersion.CV_7000 && body == 0x029A) || body == 0x029B;
                if (gargoyle && !Mounted(serial)) {
                    if (!moving) return war ? 65 : 64;
                    // ClassicUO GetGroupForAnimation: peace walk and run return 62/63 only inside UseUopAnimation. War walk that is not a run returns 62 outside that test. A dead mobile stays on the walk arm.
                    var dead = body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x02B6 || body == 0x02B7 || UOLoginNet.IsDead(serial);
                    if (run || !war || dead) {
                        // ClassicUO GetGroupForAnimation: a two-hand AnimID outside 0x0240..0x03E1, or one in HAND2_BASE_ANIMID, returns 62/63 for a flying gargoyle even outside UseUopAnimation.
                        var hand2 = false;
                        ushort hand2Anim = 0;
                        UOLoginNet.CopyEquip(serial, _worn);
                        for (var i = 0; i < _worn.Count; i++) {
                            if (_worn[i].Layer != 0x02) continue;
                            hand2 = true;
                            if (TryTile(_worn[i].Graphic, out var t2)) hand2Anim = (ushort)t2.AnimID;
                            break;
                        }
                        if (hand2) {
                            if (hand2Anim < 0x0240 || hand2Anim > 0x03E1) return run ? 63 : 62;
                            for (var i = 0; i < Hand2BaseAnimId.Length; i++) {
                                if (Hand2BaseAnimId[i] == hand2Anim) return run ? 63 : 62;
                            }
                        }
                        if ((animFlags & 0x10000) != 0) return run ? 63 : 62;
                    }
                    else return 62;
                }
            }
        }
        return group;
    }

    /// <summary>ClassicUO GetGroupForAnimation mounted stand: two-hand light whose AnimID is the body is 28, otherwise 25.</summary>
    bool LightHand(uint serial, int body) {
        UOLoginNet.CopyEquip(serial, _worn);
        foreach (var e in _worn) {
            if (e.Layer != 0x02) continue;
            return TryTile(e.Graphic, out var tile) && tile.IsLightSource && tile.AnimID == body;
        }
        return false;
    }

    // ClassicUO MobileAnimation HANDS_BASE_ANIMID and HAND2_BASE_ANIMID. The trailing 0 is the table end.
    static readonly ushort[] HandsBaseAnimId = [
        0x0263, 0x0264, 0x0265, 0x0266, 0x0267, 0x0268, 0x0269, 0x026D, 0x0270, 0x0272,
        0x0274, 0x027A, 0x027C, 0x027F, 0x0281, 0x0286, 0x0288, 0x0289, 0x028B, 0,
    ];
    static readonly ushort[] Hand2BaseAnimId = [
        0x0240, 0x0241, 0x0242, 0x0243, 0x0244, 0x0245, 0x0246, 0x03E0, 0x03E1, 0,
    ];

    /// <summary>
    /// ClassicUO GetGroupForAnimation people stand, war walk, bow tables, and UOP fallbacks, plus the animal UOP path that is not CalculateOffsetLowGroupExtended.
    /// Mount and flying gargoyle stay on the callers. ConvertBodyIfNeeded stays out. TryFrameCount is AnimationExists.
    /// </summary>
    int PeopleOrAnimalGroup(Assets assets, uint serial, int animBody, int body, bool moving, bool run, bool war, int group) {
        var flags = IdleAnimation.FlagsOf(animBody);
        var type = IdleAnimation.TypeOf(animBody);
        var uop = (flags & 0x10000) != 0;
        bool Exists(int g) => assets != null && assets.TryFrameCount(animBody, g, 0, out _);
        var dead = body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x02B6 || body == 0x02B7 || UOLoginNet.IsDead(serial);
        if (type == 2 && (flags & 0x20) == 0 && uop) {
            if (!moving) {
                if (war && Exists(1)) return 1;
                return 25;
            }
            if (run) return 24;
            if (!war || !Exists(0)) return 22;
            return 0;
        }
        if (!IdleAnimation.People(animBody) || Mounted(serial)) return group;
        ushort hand1Anim = 0, hand2Anim = 0;
        var hand1 = false;
        var hand2 = false;
        var light = false;
        UOLoginNet.CopyEquip(serial, _worn);
        for (var i = 0; i < _worn.Count; i++) {
            var e = _worn[i];
            if (e.Layer == 0x01) {
                hand1 = true;
                if (TryTile(e.Graphic, out var t1)) hand1Anim = (ushort)t1.AnimID;
            }
            else if (e.Layer == 0x02) {
                hand2 = true;
                if (TryTile(e.Graphic, out var t2)) {
                    hand2Anim = (ushort)t2.AnimID;
                    light = t2.IsLightSource && t2.AnimID == animBody;
                }
            }
        }
        if (!moving) {
            if (!war || dead) {
                if (light) return 0;
                if (uop && type == 4 && Exists(37)) return 37;
                return 4;
            }
            if (light) return 2;
            if (!hand1) {
                if (hand2) {
                    var stand = uop && type == 4 && !Exists(7) ? 8 : 7;
                    for (var i = 0; i < 2; i++) {
                        var id = i == 0 ? hand1Anim : hand2Anim;
                        if (id < 0x0263 || id > 0x028B) continue;
                        for (var k = 0; k < HandsBaseAnimId.Length; k++) {
                            if (id == HandsBaseAnimId[k]) { stand = 8; i = 2; break; }
                        }
                    }
                    return stand;
                }
                return 7;
            }
            return 7;
        }
        if (run || !war || dead) {
            int walk;
            if (uop) {
                if (run && Exists(24)) walk = 24;
                else if (run) {
                    walk = uop && type == 4 && !Exists(2) ? 3 : 2;
                    // ClassicUO MobileAnimation UOP run: after group 24 is missing and the missing-group-2 test fails, result is 2 and a living gargoyle assigns hand2 from Layer.OneHanded. A missing one-hand item clears hand2.
                    if (walk == 2) {
                        var verGarg = UltimaOnline.Current?.Version ?? default;
                        if ((verGarg >= ClientVersion.CV_7000 && body == 0x029A) || body == 0x029B) {
                            hand2 = hand1;
                            hand2Anim = hand1 ? hand1Anim : (ushort)0;
                        }
                    }
                }
                else walk = uop && type == 4 && !Exists(0) ? 1 : 0;
            }
            else walk = run ? (hand2 ? 3 : 2) : (hand2 ? 1 : 0);
            if (hand2) {
                if (hand2Anim < 0x0240 || hand2Anim > 0x03E1) walk = run ? 3 : 1;
                else {
                    for (var i = 0; i < Hand2BaseAnimId.Length; i++) {
                        if (Hand2BaseAnimId[i] == hand2Anim) { walk = run ? 3 : 1; break; }
                    }
                }
            }
            return walk;
        }
        return 15;
    }

    /// <summary>
    /// ClassicUO GameSceneDrawingSorting.UpdateMaxDrawZ. The tile walk is GetHeadObject order.
    /// Each next-tile roof that lowers _maxZ clears block access and calls CalculateNearZ. The last of those results is _maxGroundZ.
    /// Land AverageZ uses the same corner average as Pathfinder. Stretch needs texidx.mul entry length and TexTerr.def, not texmap pixels.
    /// </summary>
    void UpdateMaxDrawZ(Assets assets, int playerX, int playerY, int playerZ) {
        _maxZ = 127;
        var pz14 = playerZ + 14;
        var pz16 = playerZ + 16;
        FillNear(assets, playerX, playerY);
        for (var i = 0; i < _nearObjs.Count; i++) {
            var obj = _nearObjs[i];
            if (obj.Kind == 0) {
                var tileZ = obj.Stretched ? obj.AverageZ : obj.Z;
                if (pz16 <= tileZ) {
                    _maxZ = pz16;
                    break;
                }
                continue;
            }
            if (obj.Kind == 4) continue;
            if (obj.Z <= pz14 || _maxZ <= obj.Z) continue;
            if (!TryTile(obj.Graphic, out var data)) continue;
            var flags = (ulong)data.Flags;
            if ((flags & 0x20004) == 0 && (!data.IsRoof || data.IsSurface)) _maxZ = obj.Z;
        }
        var maxGroundZ = _maxZ;
        // ClassicUO breaks only the player-tile loop when land is at or above playerZ+16. The next tile still runs.
        var nextX = playerX + 1;
        var nextY = playerY + 1;
        FillNear(assets, nextX, nextY);
        for (var i = 0; i < _nearObjs.Count; i++) {
            var obj = _nearObjs[i];
            if (obj.Kind == 0 || obj.Kind == 4) continue;
            if (obj.Z <= pz14 || _maxZ <= obj.Z) continue;
            if (!TryTile(obj.Graphic, out var data)) continue;
            var flags = (ulong)data.Flags;
            if ((flags & 0x204) == 0 && data.IsRoof) {
                _maxZ = obj.Z;
                for (var a = 0; a < _nearAccess.Length; a++) _nearAccess[a] = false;
                maxGroundZ = CalculateNearZ(obj.Z, nextX, nextY, obj.Z);
            }
        }
        _maxZ = maxGroundZ;
        if (maxGroundZ < pz16) _maxZ = pz16;
    }

    /// <summary>
    /// ClassicUO Chunk.AddGameObject order. Land is added first, so chunk.Tiles stays that land.
    /// Statics follow in file order, then house pieces, ground items, and mobiles.
    /// Multi.State stays out: HouseManager.Piece does not store CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.
    /// Item.MultiGraphic stays out. GameEffect stays out.
    /// </summary>
    void FillNear(Assets assets, int wx, int wy) {
        _nearObjs.Clear();
        if (TryLandRoof(assets, wx, wy, out var landGraphic, out var landZ, out var averageZ, out var stretched))
            InsertNear(new NearObj { Kind = 0, Graphic = landGraphic, Z = landZ, AverageZ = averageZ, Stretched = stretched });
        _nearStatics.Clear();
        if (!MapPatches.CopyPathStatics(wx, wy, _nearStatics) && assets != null) assets.CopyStatics(wx, wy, _nearStatics);
        for (var i = 0; i < _nearStatics.Count; i++) {
            var graphic = _nearStatics[i].graphic;
            if (graphic == 0 || graphic == 0xFFFF) continue;
            InsertNear(new NearObj { Kind = 1, Graphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, graphic), Z = _nearStatics[i].z });
        }
        var houseFrom = _nearStatics.Count;
        HouseManager.CopyDrawnPieces(wx, wy, _nearStatics);
        for (var i = houseFrom; i < _nearStatics.Count; i++) {
            var graphic = _nearStatics[i].graphic;
            if (graphic == 0 || graphic == 0xFFFF) continue;
            InsertNear(new NearObj { Kind = 2, Graphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, graphic), Z = _nearStatics[i].z });
        }
        foreach (var entry in World.Items) {
            if (entry.Value is not Item it || !it.OnGround || it.X != wx || it.Y != wy) continue;
            InsertNear(new NearObj { Kind = 3, Graphic = (ushort)(it.Graphic & 0x7FFF), Z = (sbyte)it.Z, Corpse = it.IsCorpse });
        }
        foreach (var entry in World.Mobiles) {
            if (entry.Value is not Mobile m || m.X != wx || m.Y != wy) continue;
            InsertNear(new NearObj { Kind = 4, Z = (sbyte)m.Z });
        }
        var you = UOLoginNet.PlayerSerial;
        if (you != 0 && !World.Mobiles.ContainsKey(you) && UOLoginNet.PlayerX == wx && UOLoginNet.PlayerY == wy)
            InsertNear(new NearObj { Kind = 4, Z = (sbyte)UOLoginNet.PlayerZ });
    }

    static void InsertNear(NearObj obj) {
        short priorityZ = obj.Z;
        sbyte state = -1;
        switch (obj.Kind) {
            case 0:
                if (obj.Stretched) priorityZ = (short)(obj.AverageZ - 1);
                else priorityZ--;
                priorityZ -= 1;
                state = 0;
                break;
            case 4:
                priorityZ++;
                break;
            case 3:
                if (obj.Corpse) {
                    priorityZ++;
                    break;
                }
                goto default;
            case 2:
                state = 1;
                goto default;
            default:
                if (TryTile(obj.Graphic, out var data)) {
                    if (data.IsBackground) priorityZ--;
                    if (data.Height != 0) priorityZ++;
                }
                if (StaticFilters.IsMultiMovable(obj.Graphic)) priorityZ++;
                break;
        }
        obj.PriorityZ = priorityZ;
        if (_nearObjs.Count == 0) {
            _nearObjs.Add(obj);
            return;
        }
        var found = -1;
        for (var i = 0; i < _nearObjs.Count; i++) {
            var test = _nearObjs[i].PriorityZ;
            if (test > priorityZ || test == priorityZ && (state == 0 || state == 1 && _nearObjs[i].Kind != 0)) break;
            found = i;
        }
        if (found >= 0) _nearObjs.Insert(found + 1, obj);
        else _nearObjs.Insert(0, obj);
    }

    /// <summary>ClassicUO Map.CalculateNearZ. The walk starts at chunk.Tiles, the first object added, and follows TNext. Objects linked before that node are skipped. Only Static and Multi are tested.</summary>
    sbyte CalculateNearZ(sbyte defaultZ, int x, int y, int z) {
        ref var access = ref _nearAccess[(x & 0x3F) + ((y & 0x3F) << 6)];
        if (access) return defaultZ;
        access = true;
        FillNear(UltimaOnline.Current?.Assets, x, y);
        var start = 0;
        for (var i = 0; i < _nearObjs.Count; i++) {
            if (_nearObjs[i].Kind != 0) continue;
            start = i;
            break;
        }
        var found = false;
        sbyte tileZ = 0;
        for (var i = start; i < _nearObjs.Count; i++) {
            var obj = _nearObjs[i];
            if (obj.Kind != 1 && obj.Kind != 2) continue;
            if (!TryTile(obj.Graphic, out var data) || !data.IsRoof || Math.Abs(z - obj.Z) > 6) continue;
            found = true;
            tileZ = obj.Z;
            break;
        }
        if (!found) return defaultZ;
        if (tileZ < defaultZ) defaultZ = tileZ;
        defaultZ = CalculateNearZ(defaultZ, x - 1, y, tileZ);
        defaultZ = CalculateNearZ(defaultZ, x + 1, y, tileZ);
        defaultZ = CalculateNearZ(defaultZ, x, y - 1, tileZ);
        defaultZ = CalculateNearZ(defaultZ, x, y + 1, tileZ);
        return defaultZ;
    }

    bool TryLandRoof(Assets assets, int x, int y, out ushort graphic, out sbyte z, out sbyte averageZ, out bool stretched) {
        graphic = 0;
        z = 0;
        averageZ = 0;
        stretched = false;
        ushort tile;
        if (!MapPatches.TryLand(x, y, out tile, out z) && (assets == null || !assets.TryLandTile(x, y, out tile, out z))) return false;
        graphic = SeasonManager.GetLandSeasonGraphic(SeasonManager.Season, tile);
        averageZ = z;
        Tiles();
        if (_lands == null || graphic >= _lands.Length) return true;
        var row = _lands[graphic];
        // ClassicUO Land.Create marks wet tex0 on the original graphic. ApplyStretch then reads the season graphic's TexID and keeps AverageZ at z when the texmap length is 0.
        if (LandCreatedWet(tile) || !TexmapValid(row.TextureID)) return true;
        var zTop = z;
        var zRight = LandZAt(assets, x + 1, y);
        var zLeft = LandZAt(assets, x, y + 1);
        var zBottom = LandZAt(assets, x + 1, y + 1);
        averageZ = (sbyte)(Math.Abs(zTop - zBottom) <= Math.Abs(zLeft - zRight) ? (zTop + zBottom) >> 1 : (zLeft + zRight) >> 1);
        stretched = LandStretched(assets, x, y, z);
        return true;
    }

    /// <summary>ClassicUO GameSceneDrawingSorting.HasSurfaceOverhead. The player is never hidden.</summary>
    bool HasSurfaceOverhead(Assets assets, Mobile mob) {
        if (mob.Serial == UOLoginNet.PlayerSerial) return false;
        var found = false;
        for (var y = -1; y <= 2; y++) {
            for (var x = -1; x <= 2; x++) {
                found = false;
                _nearStatics.Clear();
                var wx = mob.X + x;
                var wy = mob.Y + y;
                if (!MapPatches.CopyPathStatics(wx, wy, _nearStatics) && assets != null) assets.CopyStatics(wx, wy, _nearStatics);
                HouseManager.CopyDrawnPieces(wx, wy, _nearStatics);
                for (var i = 0; i < _nearStatics.Count; i++) {
                    var graphic = _nearStatics[i].graphic;
                    if (graphic == 0 || graphic == 0xFFFF) continue;
                    var tileZ = _nearStatics[i].z;
                    if (tileZ <= mob.Z) continue;
                    var shown = SeasonManager.GetSeasonGraphic(SeasonManager.Season, graphic);
                    if (!TryTile(shown, out var data)) continue;
                    if ((data.Flags & TileFlag.NoShoot) == 0 && (data.Flags & TileFlag.Window) == 0) continue;
                    if (_maxZ - tileZ + 5 >= tileZ - mob.Z) {
                        found = true;
                        break;
                    }
                }
                if (!found) return false;
            }
        }
        return found;
    }

    bool TryLandDrawZ(Assets assets, int x, int y, out int tileZ) {
        tileZ = 0;
        ushort tile;
        sbyte z;
        if (!MapPatches.TryLand(x, y, out tile, out z) && (assets == null || !assets.TryLandTile(x, y, out tile, out z))) return false;
        tileZ = z;
        var land = SeasonManager.GetLandSeasonGraphic(SeasonManager.Season, tile);
        Tiles();
        if (_lands == null || land >= _lands.Length) return true;
        var row = _lands[land];
        // ClassicUO Land.Create wet flag is the original graphic. TexID is the season graphic.
        if (LandCreatedWet(tile) || !TexmapValid(row.TextureID)) return true;
        var zTop = z;
        var zRight = LandZAt(assets, x + 1, y);
        var zLeft = LandZAt(assets, x, y + 1);
        var zBottom = LandZAt(assets, x + 1, y + 1);
        var averageZ = Math.Abs(zTop - zBottom) <= Math.Abs(zLeft - zRight) ? (zTop + zBottom) >> 1 : (zLeft + zRight) >> 1;
        if (LandStretched(assets, x, y, z)) tileZ = averageZ;
        return true;
    }

    static sbyte LandZAt(Assets assets, int x, int y) {
        if (x < 0 || y < 0) return -125;
        if (MapPatches.TryLand(x, y, out _, out var z)) return z;
        if (assets != null && assets.TryLandTile(x, y, out _, out z)) return z;
        return -125;
    }

    static bool LandUneven(sbyte tile, sbyte top, sbyte right, sbyte bottom, sbyte left) =>
        !(tile == top && tile == right && tile == bottom && tile == left);

    static bool LandStretched(Assets assets, int x, int y, sbyte z) {
        sbyte zRight = LandZAt(assets, x + 1, y);
        sbyte zLeft = LandZAt(assets, x, y + 1);
        sbyte zBottom = LandZAt(assets, x + 1, y + 1);
        sbyte t10 = LandZAt(assets, x, y - 1);
        sbyte t20 = LandZAt(assets, x + 1, y - 1);
        sbyte t01 = LandZAt(assets, x - 1, y);
        sbyte t31 = LandZAt(assets, x + 2, y);
        sbyte t02 = LandZAt(assets, x - 1, y + 1);
        sbyte t32 = LandZAt(assets, x + 2, y + 1);
        sbyte t13 = LandZAt(assets, x, y + 2);
        sbyte t23 = LandZAt(assets, x + 1, y + 2);
        return LandUneven(z, t10, zRight, zLeft, t01)
            || LandUneven(zRight, t20, t31, zBottom, z)
            || LandUneven(zBottom, zRight, t32, t23, zLeft)
            || LandUneven(zLeft, z, zBottom, t13, t02);
    }

    /// <summary>ClassicUO Land.Create: IsStretched starts true only when the original land is wet and TexID is 0.</summary>
    internal static bool LandCreatedWet(ushort original) {
        Tiles();
        return _lands != null && original < _lands.Length && _lands[original].TextureID == 0 && _lands[original].IsWet;
    }

    /// <summary>ClassicUO ApplyStretch keeps the tile flat when the season texmap entry length is 0.</summary>
    internal static bool LandTexmapValid(int texId) => TexmapValid(texId);

    static bool TexmapValid(int texId) {
        EnsureTex();
        if (_texidx == null || texId < 0) return false;
        if (_texTerr != null && texId < _texTerr.Length && _texTerr[texId] >= 0) texId = _texTerr[texId];
        var at = texId * 12;
        if (at < 0 || at + 8 > _texidx.Length) return false;
        var offset = (uint)(_texidx[at] | (_texidx[at + 1] << 8) | (_texidx[at + 2] << 16) | (_texidx[at + 3] << 24));
        var length = _texidx[at + 4] | (_texidx[at + 5] << 8) | (_texidx[at + 6] << 16) | (_texidx[at + 7] << 24);
        return length > 0 && offset != 0xFFFFFFFF;
    }

    static void EnsureTex() {
        if (_texidx != null || _texMiss) return;
        _texMiss = true;
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return;
        try {
            var path = Path.Combine(root, "texidx.mul");
            if (!File.Exists(path)) return;
            _texidx = File.ReadAllBytes(path);
            _texTerr = new int[0x4000];
            for (var i = 0; i < _texTerr.Length; i++) _texTerr[i] = -1;
            var def = Path.Combine(root, "TexTerr.def");
            if (!File.Exists(def)) return;
            foreach (var raw in File.ReadAllLines(def)) {
                var line = raw.Trim();
                if (line.Length <= 0 || line[0] == '#' || !char.IsNumber(line[0])) continue;
                var comment = line.IndexOf('#');
                if (comment >= 0) line = line.Substring(0, comment);
                var brace = line.IndexOf('{');
                var end = line.IndexOf('}');
                if (brace < 0 || end <= brace) continue;
                var head = line.Substring(0, brace).Trim();
                if (!int.TryParse(head, out var index) || index < 0 || index >= _texTerr.Length) continue;
                var group = line.Substring(brace + 1, end - brace - 1).Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                for (var g = 0; g < group.Length; g++) {
                    if (!int.TryParse(group[g], out var check) || check < 0 || check >= _texTerr.Length) continue;
                    _texTerr[index] = check;
                }
            }
        }
        catch { _texidx = null; _texTerr = null; }
    }

    /// <summary>The walk slide AddBody already applies. Health bars, name plates, and damage text use the same offset.</summary>
    internal void WalkSlide(uint serial, int direction, int tileX, int tileY, out int ox, out int oy) =>
        StepSlide(serial, direction, tileX, tileY, out _, out ox, out oy);

    /// <summary>A serial in CopyEquip is worn, so the ground-item loop must not stamp it again. Corpse rows are included.</summary>
    void NoteHeld() {
        _held.Clear();
        foreach (var entry in World.Mobiles) Hold(entry.Key);
        var you = UOLoginNet.PlayerSerial;
        if (you != 0 && !World.Mobiles.ContainsKey(you)) Hold(you);
        foreach (var entry in World.Items)
            if (entry.Value is Item it && it.IsCorpse) Hold(it.Serial);
    }

    void Hold(uint serial) {
        UOLoginNet.CopyEquip(serial, _worn);
        for (var i = 0; i < _worn.Count; i++)
            if (_worn[i].Serial != 0) _held.Add(_worn[i].Serial);
    }

    void Paint() {
        var px = UOLoginNet.PlayerX;
        var py = UOLoginNet.PlayerY;
        var pz = UOLoginNet.PlayerZ;
        var dir = UOLoginNet.PlayerDirection & 7;
        var hp = "";
        if (UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var st))
            hp = st.HasStats
                ? $"   HP {st.Hits}/{st.HitsMax}  Stam {st.Stam}/{st.StamMax}  Mana {st.Mana}/{st.ManaMax}"
                : $"   HP {st.Hits}/{st.HitsMax}";
        var mark = "";
        if (UOLoginNet.InWarMode) mark += "  war";
        if (UOLoginNet.HasTarget) mark += "  target";
        if (UOLoginNet.Holding) mark += "  hold";
        if (UOLoginNet.HasPrompt) mark += "  prompt";
        // ClassicUO EnterWorld: UseCustomLightLevel replaces Overall with LightLevel, or Math.Min(packet overall, LightLevel) when LightLevelType is 1.
        // ClassicUO Light.Overall is an int. The packet byte widens before the custom level replaces it.
        int overall = UOLoginNet.OverallLight;
        if (UOSettings.GetBool("UseCustomLightLevel", false))
            overall = UOSettings.GetInt("LightLevelType", 0) == 1
                ? Math.Min(overall, UOSettings.GetInt("LightLevel", 0))
                : UOSettings.GetInt("LightLevel", 0);
        _coords.Text = $"X {px}  Y {py}  Z {pz}  body {UOLoginNet.PlayerBody}  {DirName((byte)dir)}{hp}  light {overall}  season {UOLoginNet.Season}{mark}   arrows move, shift runs, enter says";
        var pack = UOLoginNet.PlayerBackpack;
        _pack.Serial = pack;
        _pack.IsVisible = pack != 0;
        // ClassicUO UpdateObjectHandles opens name plates only while NameOverHeadManager is toggled or Ctrl+Shift is held. NameOverheadGump.Sync draws those plates. These UseLabels stay hidden so they do not take the world click.
        for (var n = 0; n < Slots; n++) _rows[n].IsVisible = false;
        UOLoginNet.CopySpeech(_lines);
        var start = _lines.Count > Journal ? _lines.Count - Journal : 0;
        var j = 0;
        for (var i = start; i < _lines.Count && j < Journal; i++) {
            var line = _lines[i];
            if (HideSpeech(line)) continue;
            var who = string.IsNullOrEmpty(line.Name) ? " " : line.Name;
            _journal[j].Font = SpeechFont(line);
            _journal[j].IsUnicode = SpeechUnicode(line);
            _journal[j].Text = $"{who}: {line.Text}";
            _journal[j].Hue = line.Hue == 0 ? (ushort)0x03B2 : line.Hue;
            _journal[j].IsVisible = true;
            j++;
        }
        for (; j < Journal; j++) _journal[j].IsVisible = false;
        NoteSpeech();
    }

    /// <summary>Player lines stay. Any other line is hidden when its name, or NameOf when that name is empty, is ignored.</summary>
    static bool HideSpeech(UOSpeechState line) {
        // Spell is not separated because the speech struct has no type.
        if (line.Serial == UOLoginNet.PlayerSerial) return false;
        var name = !string.IsNullOrEmpty(line.Name) ? line.Name : UOLoginNet.NameOf(line.Serial);
        return IgnoreManagerGump.Ignored(name);
    }

    /// <summary>ChatFont when OverrideAllFonts is on or the line is unicode talk. Otherwise the packet font. Matches World.DrainSpeech plus MessageManager.</summary>
    static byte SpeechFont(UOSpeechState line) {
        if (UOSettings.GetBool("OverrideAllFonts", false) || line.Kind == 1)
            return (byte)UOSettings.GetInt("ChatFont", 1);
        return (byte)line.Font;
    }

    /// <summary>Unicode talk and cliloc are unicode. Otherwise the packet flag. OverrideAllFonts replaces that with OverrideAllFontsIsUnicode. Matches World.DrainSpeech plus MessageManager.</summary>
    static bool SpeechUnicode(UOSpeechState line) {
        if (UOSettings.GetBool("OverrideAllFonts", false))
            return UOSettings.GetBool("OverrideAllFontsIsUnicode", true);
        if (line.Kind == 1 || line.Kind == 2) return true;
        return line.Unicode;
    }

    /// <summary>ClassicUO MessageManager.HandleMessage. Guild and alliance break without AddMessage. Command, encoded, system, and party stay off the overhead when OverheadPartyMessages is off.</summary>
    static bool HideOverhead(UOSpeechState line) {
        var type = (MessageType)line.Type;
        if (type == MessageType.Guild || type == MessageType.Alliance) return true;
        if (type == MessageType.Command || type == MessageType.Encoded || type == MessageType.System || type == MessageType.Party)
            return !UOSettings.GetBool("OverheadPartyMessages", false);
        return false;
    }

    /// <summary>ClassicUO AddMessage keeps a contained item on its TextContainer and does not call WorldTextManager.AddMessage.</summary>
    bool ContainedSpeech(uint serial) {
        if (serial == 0) return false;
        if (World.Items.TryGetValue(serial, out var obj) && obj is Item it && !it.OnGround) return true;
        return UOLoginNet.TryContained(serial, out _);
    }

    /// <summary>New 0x1C and 0xAE lines. The list drops from the front once it holds 12.</summary>
    void NoteSpeech() {
        var overlap = 0;
        for (var shift = 0; shift <= _prevSpeech.Count; shift++) {
            var n = _prevSpeech.Count - shift;
            if (n > _lines.Count) n = _lines.Count;
            var ok = true;
            for (var i = 0; i < n; i++) {
                var a = _prevSpeech[shift + i];
                var b = _lines[i];
                if (a.Serial != b.Serial || a.Text != b.Text || a.Hue != b.Hue) { ok = false; break; }
            }
            if (!ok) continue;
            overlap = n;
            break;
        }
        for (var i = overlap; i < _lines.Count; i++) {
            var line = _lines[i];
            if (line.Serial == 0 || string.IsNullOrEmpty(line.Text)) continue;
            if (HideSpeech(line)) continue;
            if (HideOverhead(line)) continue;
            // ClassicUO GameObject.AddMessage leaves a contained item off WorldTextManager.
            if (ContainedSpeech(line.Serial)) continue;
            ShowOver(line);
        }
        _prevSpeech.Clear();
        foreach (var line in _lines) _prevSpeech.Add(line);
    }

    /// <summary>ClassicUO party overhead. The speech queue does not carry party lines, so the party journal calls this when the option is on.</summary>
    public void ShowPartyOver(uint serial, string text, ushort hue) {
        if (serial == 0 || string.IsNullOrEmpty(text)) return;
        if (!UOSettings.GetBool("OverheadPartyMessages", false)) return;
        ShowOver(new UOSpeechState(serial, "", text, hue, (byte)MessageType.Party, 3));
    }

    void ShowOver(UOSpeechState line) {
        var slot = -1;
        var oldest = 0;
        var oldestAt = int.MaxValue;
        var now = Environment.TickCount;
        for (var i = 0; i < OverCount; i++) {
            if (_overSerial[i] == 0 || unchecked(now - _overUntil[i]) >= 0) { slot = i; break; }
            if (_overUntil[i] < oldestAt) { oldestAt = _overUntil[i]; oldest = i; }
        }
        if (slot < 0) slot = oldest;
        _overSerial[slot] = line.Serial;
        _overUntil[slot] = unchecked(now + SpeechLifetime());
        _over[slot].Font = SpeechFont(line);
        _over[slot].IsUnicode = SpeechUnicode(line);
        _over[slot].Text = line.Text;
        _over[slot].Hue = line.Hue == 0 ? (ushort)0x03B2 : line.Hue;
        _over[slot].IsVisible = true;
    }

    void PlaceSpeech() {
        var now = Environment.TickCount;
        var px = UOLoginNet.PlayerX;
        var py = UOLoginNet.PlayerY;
        var pz = UOLoginNet.PlayerZ;
        var you = UOLoginNet.PlayerSerial;
        for (var i = 0; i < OverCount; i++) {
            var row = _over[i];
            if (_overSerial[i] == 0 || unchecked(now - _overUntil[i]) >= 0) {
                _overSerial[i] = 0;
                row.IsVisible = false;
                continue;
            }
            int dx, dy, dz, dir, tileX, tileY, body;
            var itemSpeech = false;
            ushort itemGraphic = 0;
            if (_overSerial[i] == you) {
                dx = dy = dz = 0;
                dir = UOLoginNet.PlayerDirection;
                tileX = px;
                tileY = py;
                body = UOLoginNet.PlayerBody;
            }
            else if (World.Mobiles.TryGetValue(_overSerial[i], out var obj) && obj is Mobile m) {
                dx = m.X - px;
                dy = m.Y - py;
                dz = m.Z - pz;
                dir = m.Direction;
                tileX = m.X;
                tileY = m.Y;
                body = m.Body;
            }
            else if (World.Items.TryGetValue(_overSerial[i], out var iobj) && iobj is Item it) {
                dx = it.X - px;
                dy = it.Y - py;
                dz = it.Z - pz;
                dir = 0;
                tileX = it.X;
                tileY = it.Y;
                body = 0;
                itemSpeech = true;
                itemGraphic = it.Graphic;
            }
            else {
                row.IsVisible = false;
                continue;
            }
            StepSlide(_overSerial[i], dir, tileX, tileY, out _, out var ox, out var oy);
            World.BoatMovingManager.TryOffset(_overSerial[i], out var box, out var boy, out var boz);
            var stack = 0;
            for (var k = 0; k < i; k++)
                if (_overSerial[k] == _overSerial[i] && _over[k].IsVisible) stack++;
            ViewCenter(out var cx, out var cy);
            // GameX sx/sy are RealScreen + 22. ClassicUO speech then adds Offset and the text height.
            var sx = cx + (dx - dy) * 22;
            var sy = cy + (dx + dy) * 22 - dz * 4;
            row.X = sx - 20 + ox + box - _peekOx;
            if (itemSpeech) {
                // ClassicUO Item.UpdateTextCoordsV: RealScreen.Y -= bounds.Height >> 1, then Offset.Y - Offset.Z + 22.
                var artH = 0;
                TryRealArtHeight((ushort)(itemGraphic & 0x7FFF), out artH);
                row.Y = sy - (artH >> 1) + oy + boy - boz - row.Height - stack * 14 - _peekOy;
            }
            else {
                // ClassicUO Mobile.UpdateTextCoordsV. GetAnimationDimensions dir 0 remaps to anim slot 3.
                var mounted = Mounted(_overSerial[i]);
                var height = mounted ? 100 : 60;
                var centerY = 0;
                var assets = UltimaOnline.Current?.Assets;
                var animBody = body;
                if (animBody == 0x0192 || animBody == 0x0193) animBody -= 2;
                else if (animBody == 0x02B6) animBody = 667;
                else if (animBody == 0x02B7) animBody = 666;
                if (assets != null && assets.TryBodyFrame(animBody, 0, 3, 0, out _, out _, out var frameH, out _, out var frameCy) && frameH > 0) {
                    height = frameH;
                    centerY = frameCy;
                }
                var ver = UltimaOnline.Current?.Version ?? default;
                var gargoyle = (ver >= ClientVersion.CV_7000 && body == 0x029A) || body == 0x029B;
                var flying = ver >= ClientVersion.CV_7000 && (UOLoginNet.MobileFlags(_overSerial[i]) & 0x04) != 0;
                var lift = gargoyle && flying ? -22 : !mounted ? 22 : 0;
                row.Y = sy - 22 + lift + oy + boy - boz - (height + centerY + 8) - row.Height - stack * 14 - _peekOy;
                // ClassicUO Mobile.UpdateTextCoordsV after the flying or mount lift. The handle shift runs only while ObjectHandlesStatus is DISPLAYING, which is a plate for that serial. Item speech stays on Item.UpdateTextCoordsV.
                if (NameOverheadGump.ShowingPlate(_overSerial[i]))
                    row.Y -= 18 + (UOSettings.GetBool("NameOverheadShowHpBar", true) ? 3 + 1 : 0);
                if (UOSettings.GetBool("ShowMobilesHP", false) && UOLoginNet.TryStatus(_overSerial[i], out var speechHits) && UOSettings.GetInt("MobileHPType", 0) != 1 && ((UOSettings.GetInt("MobileHPShowWhen", 0) >= 1 && speechHits.Hits != speechHits.HitsMax) || UOSettings.GetInt("MobileHPShowWhen", 0) == 0))
                    row.Y -= 16;
            }
            row.IsVisible = true;
        }
    }

    /// <summary>
    /// ClassicUO keeps the old tile and grows Offset toward the new one (Mobile.ProcessSteps).
    /// The player uses WalkerManager.Offset. Other mobiles still store the destination and interpolate back.
    /// </summary>
    bool StepSlide(uint serial, int direction, int tileX, int tileY, out bool run, out int ox, out int oy) {
        ox = oy = 0;
        if (serial == UOLoginNet.PlayerSerial && WalkerManager.Live is { } walk) {
            run = walk.Steps.Count > 0 && walk.Steps.Front().Run;
            ox = walk.OffsetX;
            oy = walk.OffsetY;
            return walk.Steps.Count > 0 || ox != 0 || oy != 0;
        }
        if (!UOLoginNet.MobileMoving(serial, out run)) {
            _slide.Remove(serial);
            return false;
        }
        if (!_slide.TryGetValue(serial, out var step) || step.X != tileX || step.Y != tileY) {
            step.Start = Environment.TickCount;
            step.Dir = (byte)(direction & 7);
            step.Run = run;
            step.X = tileX;
            step.Y = tileY;
            _slide[serial] = step;
        }
        var duration = step.Run ? 200 : 400;
        var elapsed = unchecked(Environment.TickCount - step.Start);
        if (elapsed < 0) elapsed = 0;
        if (elapsed >= duration) return true;
        BackStep(step.Dir, out var sx, out var sy);
        var left = duration - elapsed;
        ox = sx * left / duration;
        oy = sy * left / duration;
        return true;
    }

    /// <summary>Screen delta of the tile opposite dir. Same 22-pixel axes as the land stamps.</summary>
    static void BackStep(int dir, out int sx, out int sy) {
        int fx = 0, fy = 0;
        switch (dir & 7) {
            case 0: fy = -1; break;
            case 1: fx = 1; fy = -1; break;
            case 2: fx = 1; break;
            case 3: fx = 1; fy = 1; break;
            case 4: fy = 1; break;
            case 5: fx = -1; fy = 1; break;
            case 6: fx = -1; break;
            default: fx = -1; fy = -1; break;
        }
        var dx = -fx;
        var dy = -fy;
        sx = (dx - dy) * 22;
        sy = (dx + dy) * 22;
    }

    void SlideLabels() {
        var px = UOLoginNet.PlayerX;
        var py = UOLoginNet.PlayerY;
        var pz = UOLoginNet.PlayerZ;
        var you = UOLoginNet.PlayerSerial;
        for (var i = 0; i < Slots; i++) {
            var row = _rows[i];
            if (!row.IsVisible || row.Serial == 0) continue;
            int dx, dy, dz, dir;
            int tileX, tileY;
            if (row.Serial == you) {
                dx = dy = dz = 0;
                dir = UOLoginNet.PlayerDirection;
                tileX = px;
                tileY = py;
            }
            else if (World.Mobiles.TryGetValue(row.Serial, out var obj) && obj is Mobile m) {
                dx = m.X - px;
                dy = m.Y - py;
                dz = m.Z - pz;
                dir = m.Direction;
                tileX = m.X;
                tileY = m.Y;
            }
            else if (World.Items.TryGetValue(row.Serial, out var iobj) && iobj is Item it) {
                var idx = it.X - px;
                var idy = it.Y - py;
                var idz = it.Z - pz;
                ViewCenter(out var icx, out var icy);
                row.X = icx + (idx - idy) * 22 - 20 - _peekOx;
                row.Y = icy + (idx + idy) * 22 - idz * 4 - _peekOy;
                continue;
            }
            else continue;
            StepSlide(row.Serial, dir, tileX, tileY, out _, out var ox, out var oy);
            World.BoatMovingManager.TryOffset(row.Serial, out var box, out var boy, out var boz);
            ViewCenter(out var cx, out var cy);
            row.X = cx + (dx - dy) * 22 - 20 + ox + box - _peekOx;
            row.Y = cy + (dx + dy) * 22 - dz * 4 - boz + oy + boy - _peekOy;
        }
    }

    /// <summary>ClassicUO MessageManager.CalculateTimeToLive. linesCount is 1. The caller adds Environment.TickCount.</summary>
    static int SpeechLifetime() {
        if (UOSettings.GetBool("ScaleSpeechDelay", true)) {
            var delay = UOSettings.GetInt("SpeechDelay", 100);
            if (delay < 10) delay = 10;
            return (int)(4000 * 1 * delay / 100.0f);
        }
        long delayUnscaled = (5497558140000 * UOSettings.GetInt("SpeechDelay", 100)) >> 32 >> 5;
        return (int)((delayUnscaled >> 31) + delayUnscaled);
    }

    // ClassicUO Arts.GetRealArtBounds: opaque min/max, Height is maxY - minY. BGRA1555 is opaque when (c & 0x8000) != 0.
    static bool TryRealArtHeight(ushort graphic, out int height) {
        height = 0;
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null || !assets.TryArtPixels(graphic + 0x4000, out var px, out var w, out var h) || px == null || w <= 0 || h <= 0 || px.Length < w * h * 2) return false;
        var minY = h;
        var maxY = 0;
        var found = false;
        for (var y = 0; y < h; y++) {
            for (var x = 0; x < w; x++) {
                var i = (y * w + x) * 2;
                var c = (ushort)(px[i] | (px[i + 1] << 8));
                if ((c & 0x8000) == 0) continue;
                found = true;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (!found) return false;
        height = maxY - minY;
        return true;
    }

    /// <summary>ClassicUO Chunk.AddGameObject land PriorityZ. Stretched land uses AverageZ minus 1, otherwise Z minus 1, then minus 1 again.</summary>
    internal static short LandPriorityZ(sbyte z, sbyte averageZ, bool stretched) {
        short priorityZ = stretched ? (short)(averageZ - 1) : (short)(z - 1);
        return (short)(priorityZ - 1);
    }

    /// <summary>ClassicUO Chunk.AddGameObject mobile and corpse PriorityZ is Z plus 1.</summary>
    internal static short LiftPriorityZ(sbyte z) => (short)(z + 1);

    /// <summary>ClassicUO Chunk.AddGameObject default static PriorityZ. Background lowers it, a nonzero Height raises it, and MultiMovable raises it. Multi.State stays out.</summary>
    internal static short StaticPriorityZ(ushort graphic, sbyte z) {
        short priorityZ = z;
        if (TryTile(graphic, out var data)) {
            if (data.IsBackground) priorityZ--;
            if (data.Height != 0) priorityZ++;
        }
        if (StaticFilters.IsMultiMovable(graphic)) priorityZ++;
        return priorityZ;
    }

    /// <summary>ClassicUO GameObject.CanBeDrawn. A missing tiledata file does not hide the hardcoded cases.</summary>
    internal static bool CanBeDrawn(ushort g) {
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

    /// <summary>ClassicUO Land.TileData.IsWet. Graphic is the season land id.</summary>
    static bool LandWet(ushort graphic) {
        Tiles();
        return _lands != null && graphic < _lands.Length && _lands[graphic].IsWet;
    }

    /// <summary>ClassicUO water scale. t is Time.Ticks/1000. Dest grows from the unscaled stamp origin.</summary>
    static void WaterDest(int w, int h, out int dw, out int dh) {
        var t = Time.Ticks / 1000f;
        var sin = (float)Math.Sin(t);
        var cos = (float)Math.Cos(t);
        dw = (int)(w * (1.1f + sin * 0.1f));
        dh = (int)(h * (1.1f + cos * 0.5f * 0.1f));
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
            var data = new Binary_TileData(r);
            _tiles = data.ItemDatas;
            _lands = data.LandDatas;
        }
        catch { _tiles = null; _lands = null; }
        return _tiles;
    }

    static List<ShopGump> Shops(uint serial) {
        var hit = new List<ShopGump>();
        for (var n = UIManager.Gumps.First; n != null; n = n.Next)
            if (n.Value is ShopGump g && !g.IsDisposed && g.LocalSerial == serial) hit.Add(g);
        return hit;
    }

    static List<Gump> Trades(uint serial) {
        var hit = new List<Gump>();
        for (var n = UIManager.Gumps.First; n != null; n = n.Next)
            if (n.Value is TradeGump or TradingGump && !n.Value.IsDisposed && n.Value.LocalSerial == serial) hit.Add(n.Value);
        return hit;
    }

    static List<DyeGump> Dyes(uint serial) {
        var hit = new List<DyeGump>();
        for (var n = UIManager.Gumps.First; n != null; n = n.Next)
            if (n.Value is DyeGump g && !g.IsDisposed && g.LocalSerial == serial) hit.Add(g);
        return hit;
    }

    static List<ServerGump> Match(uint sender, uint id, bool bySender) {
        var hit = new List<ServerGump>();
        for (var n = UIManager.Gumps.First; n != null; n = n.Next)
            if (n.Value is ServerGump g && !g.IsDisposed && g.IsFromServer && g.ServerSerial == id && (!bySender || g.LocalSerial == sender))
                hit.Add(g);
        return hit;
    }

    /// <summary>
    /// ClassicUO GameScene.UseLights, then IsometricLight.Recalculate.
    /// Personal at or above overall skips the darkness pass. Otherwise the multiply is max(personal, 32 - overall) / 32.
    /// </summary>
    static int LightScale() {
        // ClassicUO UseLights is the profile flag and locked AOS (0xB9 bit 0x10).
        if (!UOSettings.GetBool("UseLights", true) || (UOLoginNet.Features & CharCreationGump.LockedAOS) == 0) return 32;
        // ClassicUO Light.Overall is an int. The packet byte widens before the custom level replaces it.
        int overall = UOLoginNet.OverallLight;
        // ClassicUO EnterWorld: UseCustomLightLevel replaces Overall with LightLevel, or Math.Min(packet overall, LightLevel) when LightLevelType is 1.
        if (UOSettings.GetBool("UseCustomLightLevel", false))
            overall = UOSettings.GetInt("LightLevelType", 0) == 1
                ? Math.Min(overall, UOSettings.GetInt("LightLevel", 0))
                : UOSettings.GetInt("LightLevel", 0);
        // ClassicUO UseDarkNights caps overall at 0x13.
        if (UOSettings.GetBool("UseDarkNights", false) && overall > 0x13) overall = 0x13;
        // ClassicUO Apply: UseCustomLightLevel sets Light.Personal to 0; otherwise Personal is RealPersonal.
        // GameX has no RealPersonal. UOLoginNet.PersonalLight always stores the packet byte.
        var personal = UOSettings.GetBool("UseCustomLightLevel", false) ? 0 : UOLoginNet.PersonalLight;
        if (personal >= overall) return 32;
        var reverted = 32 - overall;
        var scale = personal > reverted ? personal : reverted;
        // ClassicUO LightRenderer adds a light at the player. GameX only has this global multiply, so night (overall 30, personal 0) would be scale 2.
        if (scale < 12) scale = 12;
        return scale;
    }

    void PaintStamp(IGumpArt sink, Stamp s, int scale) {
        var lit = Shaded(s.Key, s.Px, scale);
        // DrawRaw dest can differ from the source. A water overlay keeps the source size for the pick rectangle.
        var destW = s.DestW > 0 ? s.DestW : s.W;
        var destH = s.DestH > 0 ? s.DestH : s.H;
        sink.DrawRaw(ShadeKey(s.Key, scale), s.X, s.Y, destW, destH, lit, s.W, s.H);
        if (s.DestW <= 0) _picked.Add(s);
    }

    static long ShadeId(int key, int scale) => ((long)(uint)key << 6) | (uint)scale;

    byte[] Shaded(int key, byte[] src, int scale) {
        if (src == null || scale >= 32) return src;
        var id = ShadeId(key, scale);
        if (_shadePx.TryGetValue(id, out var buf)) return buf;
        buf = new byte[src.Length];
        for (var i = 0; i + 1 < src.Length; i += 2) {
            var c = src[i] | (src[i + 1] << 8);
            if ((c & 0x8000) != 0) {
                var r = ((c >> 10) & 31) * scale / 32;
                var g = ((c >> 5) & 31) * scale / 32;
                var b = (c & 31) * scale / 32;
                c = 0x8000 | (r << 10) | (g << 5) | b;
            }
            buf[i] = (byte)c;
            buf[i + 1] = (byte)(c >> 8);
        }
        _shadePx[id] = buf;
        return buf;
    }

    /// <summary>ClassicUO GameScene light scale. MovingEffect uses the same multiply as the stamps.</summary>
    internal static int EffectLight() => LightScale();

    internal byte[] EffectShade(int key, byte[] src, int scale) => Shaded(key, src, scale);

    internal int EffectShadeKey(int key, int scale) => ShadeKey(key, scale);

    /// <summary>ClassicUO FixedEffect copies Source.Offset. The walk slide is the same StepSlide the body uses.</summary>
    internal void EffectSlide(uint serial, int direction, int tileX, int tileY, out int ox, out int oy) {
        StepSlide(serial, direction, tileX, tileY, out _, out ox, out oy);
    }

    internal static bool EffectTile(ushort g, out Binary_TileData.ItemData data) => TryTile(g, out data);

    int ShadeKey(int key, int scale) {
        if (scale >= 32) return key;
        var id = ShadeId(key, scale);
        if (_shadeId.TryGetValue(id, out var k)) return k;
        k = 0x68000000 + _shadeSeq++;
        _shadeId[id] = k;
        return k;
    }

    byte[] Dot(int r, int g, int b, int scale) {
        if (scale < 32) {
            r = r * scale / 32;
            g = g * scale / 32;
            b = b * scale / 32;
        }
        var k = (r << 10) | (g << 5) | b;
        if (_dots.TryGetValue(k, out var buf)) return buf;
        var c = (ushort)(0x8000 | k);
        var lo = (byte)c;
        var hi = (byte)(c >> 8);
        buf = [lo, hi, lo, hi, lo, hi, lo, hi];
        _dots[k] = buf;
        return buf;
    }

    void PlotLine(IGumpArt sink, float x1, float y1, float x2, float y2, int scale) {
        var dx = x2 - x1;
        var dy = y2 - y1;
        var steps = (int)Math.Sqrt(dx * dx + dy * dy);
        if (steps < 1) return;
        var px = Dot(0, 0, 31, scale);
        var key = 0x67000000 | (scale << 16) | 31;
        for (var i = 0; i <= steps; i++) {
            var t = i / (float)steps;
            sink.DrawRaw(key, (int)(x1 + dx * t), (int)(y1 + dy * t), 2, 2, px, 2, 2);
        }
    }

    /// <summary>ClassicUO Weather.SinOscillate. Sign of the radian, not sine.</summary>
    static float SinOscillate(float freq, int range, uint tick) {
        var anglef = (int)(tick / 2.7777f * freq) % 360;
        return Math.Sign(anglef * (Math.PI / 180.0)) * range;
    }

    void DrawWeather(IGumpArt sink, int ox, int oy, int scale) {
        // ClassicUO runs Generate and Reset in packet order. A same-frame 0x65 then 0x20 must Generate, then Reset.
        while (UOLoginNet.TakeWeather(out var reset, out var type, out var count, out var temp)) {
            if (reset) ResetWeather();
            else if (!(_wLit && _wCur == type)) SpawnWeather(type, count, temp);
        }
        var tick = GlobalTime.Ticks;
        var remove = false;
        if (_wTimer < tick) {
            if (_wNow == 0) {
                // ClassicUO Weather.Draw Reset when the timer has passed and every drop is gone.
                ResetWeather();
                return;
            }
            remove = true;
        }
        else if (_wType == 0xFE || _wType == 0xFF) return;
        var passed = tick - _wLast;
        if (passed > 7000) {
            _wLast = tick;
            passed = 25;
        }
        var windChanged = false;
        if (_wWindAt < tick) {
            if (_wWindAt == 0) windChanged = true;
            _wWindAt = tick + (uint)(_rng.Next(13, 20) * 1000);
            var last = _wWind;
            _wWind = (sbyte)_rng.Next(0, 5);
            if (_rng.Next(0, 3) != 0) _wWind *= -1;
            if (_wWind < 0 && last > 0) _wWind = 0;
            else if (_wWind > 0 && last < 0) _wWind = 0;
            if (last != _wWind) windChanged = true;
        }
        var speedOffset = passed / WeatherSim;
        for (var i = 0; i < _wNow; i++) {
            ref var e = ref _drops[i];
            if (e.X < 0 || e.X > ViewW || e.Y < 0 || e.Y > ViewH) {
                if (remove) {
                    if (_wNow > 0) _wNow--;
                    else _wNow = 0;
                    continue;
                }
                e.X = _rng.Next(0, ViewW + 1);
                e.Y = _rng.Next(0, ViewH + 1);
            }
            switch (_wType) {
                case 0:
                    e.SpeedX = -4.5f - e.ScaleRatio;
                    e.SpeedY = 5f + e.ScaleRatio;
                    break;
                case 3:
                    e.SpeedX = _wWind * 1.5f;
                    e.SpeedY = 1.5f;
                    // ClassicUO Weather.Draw plays thunder once per drop when the wind changes.
                    if (windChanged) PlayThunder();
                    break;
                case 2:
                case 1: {
                    if (_wType == 2) { e.SpeedX = _wWind; e.SpeedY = 1f; }
                    else { e.SpeedX = _wWind; e.SpeedY = 6f; }
                    if (windChanged) {
                        e.SpeedAngle = (float)(Math.Atan2(e.SpeedX, e.SpeedY) * 180.0 / Math.PI);
                        e.SpeedMagnitude = (float)Math.Sqrt(e.SpeedX * e.SpeedX + e.SpeedY * e.SpeedY);
                        // ClassicUO Weather.Draw plays wind for snow and thunder for a storm approach, once per drop.
                        if (_wType == 2) PlayWind();
                        else PlayThunder();
                    }
                    var speedAngle = e.SpeedAngle;
                    var speedMagnitude = e.SpeedMagnitude + e.ScaleRatio;
                    speedAngle += SinOscillate(0.4f, 20, tick + e.ID);
                    var rad = speedAngle * ((float)Math.PI / 180f);
                    e.SpeedX = speedMagnitude * (float)Math.Sin(rad);
                    e.SpeedY = speedMagnitude * (float)Math.Cos(rad);
                    break;
                }
            }
            switch (_wType) {
                case 0:
                case 1: {
                    var oldX = (int)e.X;
                    var oldY = (int)e.Y;
                    var ofsx = e.SpeedX * speedOffset;
                    var ofsy = e.SpeedY * speedOffset;
                    e.X += ofsx;
                    e.Y += ofsy;
                    const float maxOff = 5f;
                    if (ofsx >= maxOff) oldX = (int)(e.X - maxOff);
                    else if (ofsx <= -maxOff) oldX = (int)(e.X + maxOff);
                    if (ofsy >= maxOff) oldY = (int)(e.Y - maxOff);
                    else if (oldY <= -maxOff) oldY = (int)(e.Y + maxOff);
                    PlotLine(sink, ox + oldX, oy + oldY, ox + e.X, oy + e.Y, scale);
                    break;
                }
                case 2:
                    e.X += e.SpeedX * speedOffset;
                    e.Y += e.SpeedY * speedOffset;
                    sink.DrawRaw(0x67000000 | (scale << 16) | 0x7FFF, ox + (int)e.X, oy + (int)e.Y, 2, 2, Dot(31, 31, 31, scale), 2, 2);
                    break;
            }
        }
        _wLast = tick;
    }

    /// <summary>ClassicUO Weather.Reset. CurrentWeather becomes unset, so the next 0x65 can Generate the same type.</summary>
    void ResetWeather() {
        _wType = 0;
        _wCount = _wNow = 0;
        _wWind = 0;
        _wWindAt = _wTimer = 0;
        _wLit = false;
        _wCur = 0;
    }

    /// <summary>ClassicUO Weather.Generate. Temperature is stored there; the draw color switch is commented out.</summary>
    void SpawnWeather(byte type, byte count, byte temp) {
        _ = temp;
        if (_wLit && _wCur == type) return;
        _wType = 0;
        _wCount = _wNow = 0;
        _wWind = 0;
        _wWindAt = _wTimer = 0;
        _wLit = false;
        _wType = type;
        _wCount = (byte)Math.Min(MaxWeather, (int)count);
        _wTimer = GlobalTime.Ticks + WeatherMs;
        _wLast = GlobalTime.Ticks;
        if (type == 0xFE || type == 0xFF) {
            _wTimer = 0;
            _wLit = false;
            return;
        }
        var show = _wCount > 0;
        if (show) {
            if (type == 0) World.MessageManager.HandleMessage(null, "It begins to rain.", "System", 1154, MessageType.System, 3, 1, false);
            else if (type == 1) World.MessageManager.HandleMessage(null, "A fierce storm approaches.", "System", 1154, MessageType.System, 3, 1, false);
            else if (type == 2) World.MessageManager.HandleMessage(null, "It begins to snow.", "System", 1154, MessageType.System, 3, 1, false);
            else if (type == 3) World.MessageManager.HandleMessage(null, "A storm is brewing.", "System", 1154, MessageType.System, 3, 1, false);
        }
        switch (type) {
            case 0:
            case 1:
            case 2:
            case 3:
                if (show) { _wLit = true; _wCur = type; }
                break;
        }
        if (show) {
            if (type == 2) PlayWind();
            else if (type == 1 || type == 3) PlayThunder();
        }
        _wWindAt = 0;
        while (_wNow < _wCount) {
            ref var e = ref _drops[_wNow++];
            e = default;
            e.X = _rng.Next(0, ViewW + 1);
            e.Y = _rng.Next(0, ViewH + 1);
        }
    }

    /// <summary>ClassicUO Weather.PlayWind. 0x014, 0x015, or 0x016.</summary>
    void PlayWind() => PlayWeatherSound(_rng.Next(3) switch { 0 => 0x014, 1 => 0x015, _ => 0x016 });

    /// <summary>ClassicUO Weather.PlayThunder. 0x028 or 0x206.</summary>
    void PlayThunder() => PlayWeatherSound(_rng.Next(2) == 0 ? 0x028 : 0x206);

    /// <summary>ClassicUO Weather.PlaySound. Each axis is 10 through 18 tiles from the player, then RandomBool may negate it.</summary>
    void PlayWeatherSound(int sound) {
        var randX = _rng.Next(10, 19);
        if (_rng.NextDouble() >= 0.5) randX *= -1;
        var randY = _rng.Next(10, 19);
        if (_rng.NextDouble() >= 0.5) randY *= -1;
        GameController.PlaySoundWithDistance(World, sound, UOLoginNet.PlayerX + randX, UOLoginNet.PlayerY + randY);
    }

    /// <summary>ClassicUO ChangeSeason. The packet index plays when no song is current, or the login song is.</summary>
    static void PlaySeasonMusic(int music) {
        var audio = typeof(GameController).GetField("Audio", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as AudioManager;
        if (audio == null) return;
        var playing = audio.GetCurrentMusic();
        if (playing < 0 || playing == audio.LoginMusicIndex) audio.PlayMusic(music);
    }


    /// <summary>
    /// ClassicUO Mobile.TryGetSittingInfo. Human, not mounted, not flying, and not mid-step on a walk or run group.
    /// The tile list is rebuilt with Chunk.AddToTile PriorityZ. Land is not a chair.
    /// </summary>
    bool TryGetSittingInfo(Assets assets, uint serial, int body, int wx, int wy, int z, int group, out SittingInfoData data) {
        data = SittingInfoData.Empty;
        var ver = UltimaOnline.Current?.Version ?? default;
        var flying = ver >= ClientVersion.CV_7000 && (UOLoginNet.MobileFlags(serial) & 0x04) != 0;
        if (!MobileArt.IsHuman(body) || Mounted(serial) || flying || TestStepNoChangeDirection(serial, group)) return false;
        var tiles = new List<SitTile>();
        if (MapPatches.TryLand(wx, wy, out _, out var landZ) || assets != null && assets.TryLandTile(wx, wy, out _, out landZ))
            InsertSit(tiles, new SitTile { Kind = 0, Graphic = 0, Z = landZ });
        _statics.Clear();
        if (!MapPatches.CopyPathStatics(wx, wy, _statics) && assets != null) assets.CopyStatics(wx, wy, _statics);
        for (var i = 0; i < _statics.Count; i++) {
            var graphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, _statics[i].graphic);
            InsertSit(tiles, new SitTile { Kind = 1, Graphic = graphic, Z = _statics[i].z });
        }
        var house = new List<(ushort graphic, sbyte z)>();
        HouseManager.CopyDrawnPieces(wx, wy, house);
        for (var i = 0; i < house.Count; i++)
            InsertSit(tiles, new SitTile { Kind = 2, Graphic = house[i].graphic, Z = house[i].z });
        foreach (var entry in World.Items) {
            if (entry.Value is not Item it || !it.OnGround || it.X != wx || it.Y != wy) continue;
            InsertSit(tiles, new SitTile { Kind = 3, Graphic = it.Graphic, Z = it.Z, Corpse = it.IsCorpse, Multi = it.Graphic >= 0x4000 || UOLoginNet.IsMulti(it.Serial) });
        }
        InsertSit(tiles, new SitTile { Kind = 4, Graphic = (ushort)body, Z = z });
        foreach (var entry in World.Mobiles) {
            if (entry.Value is not Mobile mob || mob.Serial == serial || mob.X != wx || mob.Y != wy) continue;
            InsertSit(tiles, new SitTile { Kind = 4, Graphic = mob.Body, Z = mob.Z });
        }
        for (var i = 0; i < tiles.Count; i++) {
            var tile = tiles[i];
            if (tile.Kind != 1 && tile.Kind != 2 && tile.Kind != 3) continue;
            if (Math.Abs(z - tile.Z) > 1) continue;
            if (ChairTable.Table.TryGetValue(tile.Graphic, out data)) return true;
        }
        data = SittingInfoData.Empty;
        return false;
    }

    /// <summary>
    /// ClassicUO MobileAnimation.TestStepNoChangeDirection. Those people groups sit only when the front step is not a different tile.
    /// GameX Predict stores the destination when the step starts, and MobileMoving stays true until that step ends. A turn does not set MobileMoving.
    /// </summary>
    static bool TestStepNoChangeDirection(uint serial, int group) {
        switch (group) {
            case 0: // WalkUnarmed
            case 1: // WalkArmed
            case 2: // RunUnarmed
            case 3: // RunArmed
            case 17: // WalkWarmode
            case 25: // OnmountRideSlow
            case 26: // OnmountRideFast
                return UOLoginNet.MobileMoving(serial, out _);
            default:
                return false;
        }
    }

    struct SitTile {
        public byte Kind;
        public ushort Graphic;
        public int Z;
        public short PriorityZ;
        public sbyte State;
        public bool Corpse, Multi;
    }

    // ClassicUO Chunk.AddToTile. Sitting chair pick skips land, so land AverageZ does not change which chair is found. Land PriorityZ here uses raw Z.
    // Multi.State stays out: HouseManager.Piece does not store CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.
    // Item.MultiGraphic stays out: the item row does not store it, so a multi item uses Graphic for tiledata.
    static void InsertSit(List<SitTile> tiles, SitTile obj) {
        short priorityZ = (short)obj.Z;
        sbyte state = -1;
        var graphic = obj.Graphic;
        switch (obj.Kind) {
            case 0:
                priorityZ--;
                priorityZ -= 1;
                state = 0;
                break;
            case 4:
                priorityZ++;
                break;
            case 3:
                if (obj.Corpse) {
                    priorityZ++;
                    break;
                }
                goto default;
            case 2:
                state = 1;
                goto default;
            default:
                if (TryTile(graphic, out var data)) {
                    if (data.IsBackground) priorityZ--;
                    if (data.Height != 0) priorityZ++;
                }
                if (StaticFilters.IsMultiMovable(graphic)) priorityZ++;
                break;
        }
        obj.PriorityZ = priorityZ;
        obj.State = state;
        if (tiles.Count == 0) {
            tiles.Add(obj);
            return;
        }
        var found = -1;
        for (var i = 0; i < tiles.Count; i++) {
            var test = tiles[i].PriorityZ;
            if (test > priorityZ || test == priorityZ && (state == 0 || state == 1 && tiles[i].Kind != 0)) break;
            found = i;
        }
        if (found >= 0) tiles.Insert(found + 1, obj);
        else tiles.Insert(0, obj);
    }

    static string DirName(byte d) => d switch {
        0 => "N",
        1 => "NE",
        2 => "E",
        3 => "SE",
        4 => "S",
        5 => "SW",
        6 => "W",
        _ => "NW",
    };
}
