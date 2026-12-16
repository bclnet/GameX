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
/// The player name uses ClassicUO Notoriety.GetHue. Another mobile uses that hue when its notoriety is 1 through 7, otherwise 0x0481.
/// An item or corpse name is 0x0481. Default overhead types are all shown. A serial that already has a label is not drawn again.
/// An ignored name still draws on the mobile and the item. That speaker's journal row and overhead line are skipped. The player label always runs. The player's own lines stay.
/// </summary>
public class WorldGump : Gump {
    const int Slots = 48;
    const int Radius = 10;
    const int Journal = 6;
    const int OverCount = 8;
    /// <summary>ClassicUO CalculateTimeToLive. SpeechDelay 100 and ScaleSpeechDelay: 4000 ms for one line.</summary>
    const int SpeechMs = 4000;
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
    readonly List<Stamp> _stamps = [];
    readonly List<(ushort graphic, sbyte z)> _statics = [];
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
    byte _wType, _wCount, _wNow, _wSeenType, _wSeenCount, _wSeenTemp, _wCur;
    sbyte _wWind;
    uint _wTimer, _wWindAt, _wLast;
    bool _wLit, _wSeen;
    static Binary_TileData.ItemData[] _tiles;
    static bool _tilesMiss;
    // ClassicUO Camera.CalculatePeek. Zoom stays 1. PeekBackwards reflects through the view center.
    const float MaxPeekDistance = 250f;
    const float MinPeekSpeed = 0.01f;
    const float PeekTimeFactor = 5f;
    static float _peekX, _peekY;
    static int _peekOx, _peekOy;
    static readonly List<Stamp> _picked = new();

    struct Stamp {
        public int Key, X, Y, W, H, Ord, Seq;
        public byte[] Px;
        public byte Kind;
        public uint Serial;
        public ushort Graphic;
        public int Wx, Wy, Wz;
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
        CanCloseWithRightClick = false;
        CanCloseWithEsc = false;
        AcceptKeyboardInput = false;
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
        Add(_say = new TextBox { X = 22, Y = 450, Width = 400, Height = 20, Hue = 0x02B2, MaxLength = 100 });
        _say.SetKeyboardFocus();
        if (UIManager.GetGump<TopBarGump>() == null) UIManager.Add(new TopBarGump(World));
    }

    public override void Update() {
        while (UOLoginNet.TakeSeason(out var season, out var music)) {
            var seasonDead = UOLoginNet.IsDead(UOLoginNet.PlayerSerial);
            SeasonManager.ApplyPacket(season, music, seasonDead);
            if (!seasonDead) PlaySeasonMusic(music);
        }
        var dead = UOLoginNet.IsDead(UOLoginNet.PlayerSerial);
        if (dead != _playerDead) {
            _playerDead = dead;
            SeasonManager.SetDead(dead);
        }
        PopupMenuGump.Show(World);
        while (UOLoginNet.TakeNewAnim(out var serial, out var body, out var type, out var action, out var mode)) {
            var assets = UltimaOnline.Current?.Assets;
            if (assets == null) continue;
            var group = assets.ObjectNewAnimation(body, type, action, mode);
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
            if (UIManager.GetGump<SpellbookGump>(book) == null) UIManager.Add(new SpellbookGump(book));
        }
        while (UOLoginNet.TakeVendor(out var vendor)) {
            if (UIManager.GetGump<VendorGump>(vendor) == null) UIManager.Add(new VendorGump(vendor));
        }
        while (UOLoginNet.TakePaperdoll(out var serial, out var title, out var flags)) {
            var open = UIManager.GetGump<PaperdollGump>(serial);
            if (open == null) UIManager.Add(new PaperdollGump(World, serial, title, flags));
            else open.Title = title;
        }
        while (UOLoginNet.TakeContainer(out var serial, out var gump)) {
            var gridType = UOSettings.GetInt("GridLootType", 0);
            var corpse = SocketCorpse(serial);
            if (corpse && (gridType == 1 || gridType == 2)) _gridLoot = serial;
            if ((gridType != 1 || !corpse) && UIManager.GetGump<ContainerGump>(serial) == null) {
                World.ContainerManager.CalculateContainerPosition(serial, gump);
                var opened = new ContainerGump(World, serial, gump) {
                    X = World.ContainerManager.X,
                    Y = World.ContainerManager.Y
                };
                var openSound = World.ContainerManager.Get(gump).OpenSound;
                if (openSound != 0) GameController.PlaySound(openSound);
                UIManager.Add(opened);
            }
        }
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
                foreach (var old in Match(ev.Gump.Sender, ev.Gump.Id, bySender: true)) old.Dispose();
                UIManager.Add(new ServerGump(World, ev.Gump));
            }
            else foreach (var old in Match(0, ev.Id, bySender: false)) old.ServerClose(ev.Button);
        }
        while (UOLoginNet.TakeMenu(out var menu))
            UIManager.Add(new MenuGump(World, menu));
        while (UOLoginNet.TakeText(out var entry))
            UIManager.Add(new TextEntryGump(World, entry));
        while (UOLoginNet.TakeShop(out var shop)) {
            foreach (var old in Shops(shop.Serial)) old.Dispose();
            if (shop.Open) UIManager.Add(new ShopGump(World, shop.Serial, shop.Buy));
        }
        while (UOLoginNet.TakeTrade(out var trade)) {
            if (trade.Kind == 0) {
                if (!trade.Open) {
                    foreach (var old in Trades(trade.Serial)) old.Dispose();
                }
                else if (World.Mobiles.ContainsKey(trade.Id1) && World.Mobiles.ContainsKey(trade.Id2)) {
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
        while (UOLoginNet.TakeDye(out var dye)) {
            var keep = false;
            foreach (var old in Dyes(dye.Serial))
                if (old.Graphic == dye.Graphic) keep = true;
                else old.Dispose();
            if (!keep) UIManager.Add(new DyeGump(World, dye.Serial, dye.Graphic));
        }
        var rev = UOLoginNet.WorldRevision;
        if (rev != _rev) {
            _rev = rev;
            Paint();
        }
        base.Update();
    }

    public override void OnKeyboardReturn(int textID, string text) {
        if (UOLoginNet.HasPrompt) {
            UOLoginNet.ReplyPrompt(text ?? "", false);
            _say.Text = "";
            return;
        }
        if (string.IsNullOrWhiteSpace(text)) return;
        UOLoginNet.Say(text.Trim());
        _say.Text = "";
    }

    public override void Dispose() {
        var extra = new List<Gump>();
        foreach (var g in UIManager.Gumps)
            if (g is PaperdollGump or ContainerGump or GridLootGump or ServerGump or MenuGump or TextEntryGump or ShopGump or TradeGump or TradingGump or DyeGump) extra.Add(g);
        foreach (var g in extra) g.Dispose();
        base.Dispose();
    }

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

    /// <summary>ClassicUO Camera.PeekingToMouse. LookAtMouse sets it. The key-up clear is GameController.</summary>
    public static bool PeekingToMouse;

    /// <summary>ClassicUO Camera.PeekBackwards. LookBackwards sets it. ClearPeek clears it with the peek.</summary>
    public static bool PeekBackwards;

    /// <summary>Kind 0 land, 1 static, 2 item, 3 mobile. Land and statics keep serial 0.</summary>
    public struct WorldPickHit {
        public byte Kind;
        public uint Serial;
        public ushort Graphic;
        public int X, Y, Z;
    }

    /// <summary>Topmost sprite from the last paint whose rectangle contains the point. Transparent pixels are skipped when the stamp has them.</summary>
    public static bool TryPick(int mouseX, int mouseY, out WorldPickHit hit) {
        for (var i = _picked.Count - 1; i >= 0; i--) {
            var s = _picked[i];
            if (mouseX < s.X || mouseY < s.Y || mouseX >= s.X + s.W || mouseY >= s.Y + s.H) continue;
            if (s.Px != null && s.W > 0 && s.H > 0 && s.Px.Length >= s.W * s.H * 2 && !Opaque(s.Px, s.W, mouseX - s.X, mouseY - s.Y)) continue;
            hit = new WorldPickHit { Kind = s.Kind, Serial = s.Serial, Graphic = s.Graphic, X = s.Wx, Y = s.Wy, Z = s.Wz };
            return true;
        }
        hit = default;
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
        UpdatePeek();
        PaintGround(x - _peekOx, y - _peekOy);
        SlideLabels();
        PlaceSpeech();
        return base.Draw(x, y);
    }

    void PaintGround(int ox, int oy) {
        _picked.Clear();
        var sink = GumpArt.Sink;
        var assets = UltimaOnline.Current?.Assets;
        if (sink == null || assets == null) {
            MovingEffect.Draw(ox, oy);
            HealthBarGump.Draw(ox, oy);
            World.HealthLines.Draw();
            return;
        }
        var px = UOLoginNet.PlayerX;
        var py = UOLoginNet.PlayerY;
        var pz = UOLoginNet.PlayerZ;
        // GameSceneDrawingSorting._noDrawRoofs is !Profile.DrawRoofs. The Z roof fade is not applied.
        var drawRoofs = UOSettings.GetBool("DrawRoofs", true);
        // AddTileToRenderList skips IsFoliage when TreeToStumps is set. StaticFilters.IsVegetation is not in the ClassicUO tree, so HideVegetation is not applied.
        var treeToStumps = UOSettings.GetBool("TreeToStumps", false);
        ViewCenter(out var cx, out var cy);
        _stamps.Clear();
        for (var dy = -Radius; dy <= Radius; dy++)
            for (var dx = -Radius; dx <= Radius; dx++) {
                var wx = px + dx;
                var wy = py + dy;
                if (!MapPatches.TryLand(wx, wy, out ushort tile, out sbyte tz) && !assets.TryLandTile(wx, wy, out tile, out tz)) continue;
                var land = SeasonManager.GetLandSeasonGraphic(SeasonManager.Season, tile);
                if (!assets.TryArtPixels(land, out var pix, out var w, out var h)) continue;
                var sx = cx + (dx - dy) * 22;
                var sy = cy + (dx + dy) * 22 - (tz - pz) * 4;
                var landKey = 0x10000 | land;
                var landPx = pix;
                // LandView sets OUT_RANGE_COLOR only. An in-range land tile stays the raw frame.
                if (OutOfRange(dx, dy)) {
                    landKey = HueKey(landKey, 0x038B, false);
                    landPx = TintOf(landKey, pix, w, h, 0x038B, false);
                }
                _stamps.Add(new Stamp { Key = landKey, X = ox + sx - 22, Y = oy + sy - 22, W = w, H = h, Px = landPx, Ord = (dx + dy + 32) * 1000 + tz, Kind = 0, Serial = 0, Graphic = tile, Wx = wx, Wy = wy, Wz = tz });
                _statics.Clear();
                if (!MapPatches.CopyStatics(wx, wy, _statics)) assets.CopyStatics(wx, wy, _statics);
                HouseManager.CopyPieces(wx, wy, _statics);
                foreach (var (graphic, z) in _statics) {
                    // IsRoof is the static id before +0x4000. A missing tiledata row still draws.
                    var tileGraphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, graphic);
                    if (!drawRoofs && TryTile(tileGraphic, out var roof) && roof.IsRoof) continue;
                    if (treeToStumps && TryTile(tileGraphic, out var leaf) && leaf.IsFoliage) continue;
                    var id = tileGraphic + 0x4000;
                    if (id > 0xFFFF || !assets.TryArtPixels(id, out var ap, out var aw, out var ah)) continue;
                    var ssy = cy + (dx + dy) * 22 - (z - pz) * 4;
                    var staticKey = 0x20000 | id;
                    var staticPx = ap;
                    if (OutOfRange(dx, dy)) {
                        staticKey = HueKey(staticKey, 0x038B, false);
                        staticPx = TintOf(staticKey, ap, aw, ah, 0x038B, false);
                    }
                    _stamps.Add(new Stamp { Key = staticKey, X = ox + sx - aw / 2, Y = oy + ssy - ah + 22, W = aw, H = ah, Px = staticPx, Ord = (dx + dy + 32) * 1000 + z + 1, Kind = 1, Serial = 0, Graphic = graphic, Wx = wx, Wy = wy, Wz = z });
                }
            }
        AddBody(assets, ox, oy, UOLoginNet.PlayerSerial, UOLoginNet.PlayerBody, UOLoginNet.PlayerDirection, 0, 0, pz, UOLoginNet.MobileHue(UOLoginNet.PlayerSerial));
        foreach (var entry in World.Mobiles) {
            if (entry.Value is not Mobile m || m.Serial == UOLoginNet.PlayerSerial) continue;
            var dx = m.X - px;
            var dy = m.Y - py;
            if (dx > Radius || dx < -Radius || dy > Radius || dy < -Radius) continue;
            AddBody(assets, ox, oy, m.Serial, m.Body, m.Direction, dx, dy, m.Z, m.Hue);
        }
        NoteHeld();
        foreach (var entry in World.Items) {
            if (entry.Value is not Item it || _held.Contains(it.Serial)) continue;
            var dx = it.X - px;
            var dy = it.Y - py;
            if (dx > Radius || dx < -Radius || dy > Radius || dy < -Radius) continue;
            if (it.IsCorpse) {
                AddCorpse(assets, ox, oy, it, dx, dy, cx, cy, pz);
                continue;
            }
            if (treeToStumps && TryTile((ushort)(it.Graphic & 0x7FFF), out var itemLeaf) && itemLeaf.IsFoliage) continue;
            var id = (it.Graphic & 0x7FFF) + 0x4000;
            if (id > 0xFFFF || !assets.TryArtPixels(id, out var ap, out var aw, out var ah)) continue;
            World.BoatMovingManager.TryOffset(it.Serial, out var box, out var boy, out var boz);
            var sx = cx + (dx - dy) * 22 + box;
            var sy = cy + (dx + dy) * 22 - (it.Z - pz) * 4 - boz + boy;
            var itemKey = 0x20000 | id;
            var itemPx = ap;
            // ItemView and MultiView. Ordinary item hues stay off this stamp.
            if (OutOfRange(dx, dy)) {
                itemKey = HueKey(itemKey, 0x038B, false);
                itemPx = TintOf(itemKey, ap, aw, ah, 0x038B, false);
            }
            _stamps.Add(new Stamp { Key = itemKey, X = ox + sx - aw / 2, Y = oy + sy - ah + 22, W = aw, H = ah, Px = itemPx, Ord = (dx + dy + 32) * 1000 + it.Z + 1, Kind = 2, Serial = it.Serial, Graphic = it.Graphic, Wx = it.X, Wy = it.Y, Wz = it.Z });
        }
        _stamps.Sort((a, b) => {
            var c = a.Ord - b.Ord;
            return c != 0 ? c : a.Seq - b.Seq;
        });
        var scale = LightScale();
        foreach (var s in _stamps) {
            var lit = Shaded(s.Key, s.Px, scale);
            sink.DrawRaw(ShadeKey(s.Key, scale), s.X, s.Y, s.W, s.H, lit, s.W, s.H);
            _picked.Add(s);
        }
        MovingEffect.Draw(ox, oy);
        HealthBarGump.Draw(ox, oy);
        World.HealthLines.Draw();
        DrawWeather(sink, ox, oy, scale);
    }

    void AddBody(Assets assets, int ox, int oy, uint serial, int body, int direction, int dx, int dy, int z, ushort storedHue) {
        if (body <= 0 || assets == null) return;
        var dir = direction & 7;
        var moving = StepSlide(serial, dir, UOLoginNet.PlayerX + dx, UOLoginNet.PlayerY + dy, out var run, out var sox, out var soy);
        var war = serial == UOLoginNet.PlayerSerial ? UOLoginNet.InWarMode : (UOLoginNet.MobileFlags(serial) & 0x40) != 0;
        var two = TwoHanded(serial);
        int action;
        byte frame;
        int count;
        if (UOLoginNet.TryDirectAnim(serial, out var directGroup, out frame) && assets.TryFrameCount(body, directGroup, dir, out count) && count > 0) {
            IdleAnimation.ServerAnim(serial);
            action = directGroup;
            frame = (byte)(frame % count);
        }
        else {
            UOLoginNet.TryServerAnim(serial, out var fromServer, out var raw, out frame);
            if (fromServer) IdleAnimation.ServerAnim(serial);
            else {
                IdleAnimation.ClearServer(serial);
                UOLoginNet.CopyEquip(serial, _worn);
                var mounted = false;
                foreach (var e in _worn)
                    if (e.Layer == 0x19) { mounted = true; break; }
                IdleAnimation.Consider(assets, serial, body, war, mounted);
            }
            action = assets.GroupFor((ushort)body, moving, run, war, two, fromServer, raw);
            var idleGroup = -1;
            if (!moving && UOLoginNet.TryIdle(serial, out var idle)) {
                action = idle;
                idleGroup = idle;
            }
            if (!assets.TryFrameCount(body, action, dir, out count)) {
                if (action == 0 || !assets.TryFrameCount(body, 0, dir, out count)) return;
                action = 0;
            }
            if (count <= 0) return;
            frame = (byte)(frame % count);
            if (idleGroup >= 0 && action == idleGroup) IdleAnimation.Saw(serial, frame, count);
        }
        if (!assets.TryBodyFrame(body, action, dir, frame, out var pix, out var w, out var h, out var cx, out var cy)) return;
        World.HealthLines.NoteBody(serial, w);
        if (UOLoginNet.StepAnim(serial, count)) World.CorpseManager.Remove(0, serial);
        ViewCenter(out var vx, out var vy);
        World.BoatMovingManager.TryOffset(serial, out var box, out var boy, out var boz);
        var sx = vx + (dx - dy) * 22 + sox + box;
        var sy = vy + (dx + dy) * 22 - (z - UOLoginNet.PlayerZ) * 4 - boz + soy + boy;
        var overrided = OverrideHue(serial, body, dx, dy);
        // Body passes a null entity, so tile partial stays false.
        MobileArt.ResolveHue(overrided, storedHue, false, out var hue, out var partial);
        var frameKey = MobileArt.FrameKey(body, action, dir, frame);
        var key = HueKey(frameKey, hue, partial);
        var shown = TintOf(key, pix, w, h, hue, partial);
        var ord = (dx + dy + 32) * 1000 + z + 2;
        var hx = UOLoginNet.PlayerX + dx;
        var hy = UOLoginNet.PlayerY + dy;
        var hg = (ushort)body;
        _stamps.Add(new Stamp { Key = key, X = ox + sx - cx, Y = oy + sy - cy - h, W = w, H = h, Px = shown, Ord = ord, Kind = 3, Serial = serial, Graphic = hg, Wx = hx, Wy = hy, Wz = z });
        UOLoginNet.CopyEquip(serial, _worn);
        _art.Clear();
        MobileArt.Draw(assets, _worn, body, action, dir, frame, moving, run, war, two, ox + sx, oy + sy, ord, _art, overrided);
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
        var action = assets.DeathGroup(body, (it.Layer & 0x80) != 0);
        if (!assets.TryFrameCount(body, action, dir, out var count) || count <= 0) return;
        var frame = count - 1;
        if (!assets.TryBodyFrame(body, action, dir, frame, out var pix, out var w, out var h, out var bx, out var by)) return;
        World.BoatMovingManager.TryOffset(it.Serial, out var box, out var boy, out var boz);
        var sx = cx + (dx - dy) * 22 + box;
        var sy = cy + (dx + dy) * 22 - (it.Z - pz) * 4 - boz + boy;
        // ItemView.Draw passes posY - 3. DrawCorpse's +22 is this tile center.
        var anchorX = ox + sx;
        var anchorY = oy + sy - 3;
        // ItemView replaces the corpse hue with OUT_RANGE_COLOR. Partial stays false, so the hue is solid.
        var overrided = OutOfRange(dx, dy) ? (ushort)0x038B : (ushort)0;
        MobileArt.ResolveHue(overrided, it.Hue, false, out var hue, out var partial);
        var key = HueKey(MobileArt.FrameKey(body, action, dir, frame), hue, partial);
        var shown = TintOf(key, pix, w, h, hue, partial);
        var ord = (dx + dy + 32) * 1000 + it.Z + 2;
        _stamps.Add(new Stamp { Key = key, X = anchorX - bx, Y = anchorY - by - h, W = w, H = h, Px = shown, Ord = ord, Kind = 2, Serial = it.Serial, Graphic = it.Graphic, Wx = it.X, Wy = it.Y, Wz = it.Z });
        UOLoginNet.CopyEquip(it.Serial, _worn);
        if (_worn.Count == 0) return;
        _art.Clear();
        MobileArt.Draw(assets, _worn, body, action, dir, frame, false, false, false, false, anchorX, anchorY, ord, _art, overrided);
        foreach (var s in _art) {
            var k = HueKey(s.Key, s.Hue, s.Partial);
            var p = TintOf(k, s.Px, s.W, s.H, s.Hue, s.Partial);
            _stamps.Add(new Stamp { Key = k, X = s.X, Y = s.Y, W = s.W, H = s.H, Px = p, Ord = s.Ord, Seq = s.Seq, Kind = 2, Serial = it.Serial, Graphic = it.Graphic, Wx = it.X, Wy = it.Y, Wz = it.Z });
        }
    }

    /// <summary>ClassicUO GameObject.Distance and Constants.OUT_RANGE_COLOR (0x038B). The player tile is distance 0.</summary>
    static bool OutOfRange(int dx, int dy) =>
        UOSettings.GetBool("NoColorObjectsOutOfRange", false) && Math.Max(Math.Abs(dx), Math.Abs(dy)) > UOLoginNet.ViewRange;

    ushort OverrideHue(uint serial, int body, int dx, int dy) {
        // MobileView checks this before the hidden hue and uses a solid hue (vector Y = 1). The player body is never out of range.
        if (serial != UOLoginNet.PlayerSerial && OutOfRange(dx, dy)) return 0x038B;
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
            if (poisoned) hue = 0x0044;
            // Mobile.IsParalyzed is Flags.Frozen 0x01, and not when notoriety is Invulnerable.
            if ((flags & 0x01) != 0 && noto != NotorietyFlag.Invulnerable) hue = 0x014C;
            // Mobile.IsYellowHits is Flags.YellowBar 0x08. 0x17 stores that bit on the health bar.
            if (noto != NotorietyFlag.Invulnerable && ((flags & 0x08) != 0 || barYellow)) hue = 0x0030;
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
        _coords.Text = $"X {px}  Y {py}  Z {pz}  body {UOLoginNet.PlayerBody}  {DirName((byte)dir)}{hp}  light {UOLoginNet.OverallLight}  season {UOLoginNet.Season}{mark}   arrows move, shift runs, enter says";
        var pack = UOLoginNet.PlayerBackpack;
        _pack.Serial = pack;
        _pack.IsVisible = pack != 0;
        var n = 0;
        var seen = new HashSet<uint>();
        var you = UOLoginNet.NameOf(UOLoginNet.PlayerSerial);
        Place(ref n, string.IsNullOrEmpty(you) ? "You" : you, NotorietyHue(UOLoginNet.Notoriety), 0, 0, 0, UOLoginNet.PlayerSerial);
        seen.Add(UOLoginNet.PlayerSerial);
        foreach (var kv in World.Mobiles) {
            if (kv.Value is not Mobile m) continue;
            if (m.Serial == UOLoginNet.PlayerSerial) continue;
            if (!seen.Add(m.Serial)) continue;
            var name = UOLoginNet.NameOf(m.Serial);
            var noto = m.Notoriety;
            var hue = noto >= 1 && noto <= 7 ? NotorietyHue(noto) : (ushort)0x0481;
            Place(ref n, string.IsNullOrEmpty(name) ? $"M {m.Body:X4}" : name, hue, m.X - px, m.Y - py, m.Z - pz, m.Serial);
        }
        foreach (var kv in World.Items) {
            if (kv.Value is not Item it || !it.OnGround) continue;
            if (!seen.Add(it.Serial) || !ShowOverhead(it.Graphic)) continue;
            var name = ItemName(it.Serial);
            if (string.IsNullOrEmpty(name)) continue;
            Place(ref n, name, 0x0481, it.X - px, it.Y - py, it.Z - pz, it.Serial);
        }
        for (; n < Slots; n++) _rows[n].IsVisible = false;
        UOLoginNet.CopySpeech(_lines);
        var start = _lines.Count > Journal ? _lines.Count - Journal : 0;
        var j = 0;
        for (var i = start; i < _lines.Count && j < Journal; i++) {
            var line = _lines[i];
            if (HideSpeech(line)) continue;
            var who = string.IsNullOrEmpty(line.Name) ? " " : line.Name;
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

    /// <summary>ClassicUO MessageManager.HandleMessage. Guild and alliance break without AddMessage. Command, encoded, system, and party stay off the overhead when OverheadPartyMessages is off.</summary>
    static bool HideOverhead(UOSpeechState line) {
        var type = (MessageType)line.Type;
        if (type == MessageType.Guild || type == MessageType.Alliance) return true;
        if (type == MessageType.Command || type == MessageType.Encoded || type == MessageType.System || type == MessageType.Party)
            return !UOSettings.GetBool("OverheadPartyMessages", false);
        return false;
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
            ShowOver(line);
        }
        _prevSpeech.Clear();
        foreach (var line in _lines) _prevSpeech.Add(line);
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
        _overUntil[slot] = unchecked(now + SpeechMs);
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
            int dx, dy, dz, dir, tileX, tileY;
            if (_overSerial[i] == you) {
                dx = dy = dz = 0;
                dir = UOLoginNet.PlayerDirection;
                tileX = px;
                tileY = py;
            }
            else if (World.Mobiles.TryGetValue(_overSerial[i], out var obj) && obj is Mobile m) {
                dx = m.X - px;
                dy = m.Y - py;
                dz = m.Z - pz;
                dir = m.Direction;
                tileX = m.X;
                tileY = m.Y;
            }
            else if (World.Items.TryGetValue(_overSerial[i], out var iobj) && iobj is Item it) {
                dx = it.X - px;
                dy = it.Y - py;
                dz = it.Z - pz;
                dir = 0;
                tileX = it.X;
                tileY = it.Y;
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
            row.X = cx + (dx - dy) * 22 - 20 + ox + box - _peekOx;
            row.Y = cy + (dx + dy) * 22 - dz * 4 - boz + oy + boy - 16 - stack * 14 - _peekOy;
            row.IsVisible = true;
        }
    }

    /// <summary>
    /// ClassicUO keeps the old tile and grows Offset toward the new one (Mobile.ProcessSteps).
    /// Predict already stored the destination, so this is the remaining fraction of one tile back.
    /// The clock starts here: MobileMoving has no step-start time. Z is the tile already stored.
    /// </summary>
    bool StepSlide(uint serial, int direction, int tileX, int tileY, out bool run, out int ox, out int oy) {
        ox = oy = 0;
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

    /// <summary>
    /// ClassicUO Notoriety.GetHue. Values are the Profile defaults.
    /// Invulnerable is 0x0034 inside GetHue, not Profile.InvulnerableHue.
    /// </summary>
    static ushort NotorietyHue(byte flag) {
        switch (flag) {
            case 1: return 0x005A;
            case 2: return 0x0044;
            case 3: return 0x03B2;
            case 4: return 0x03B2;
            case 5: return 0x0031;
            case 6: return 0x0023;
            case 7: return 0x0034;
            default: return 0;
        }
    }

    /// <summary>NameOverheadTypeAllowed.All. A corpse is 0x2006. Another item must be drawable and not internal. A graphic at or above 0x4000 is a multi.</summary>
    static bool ShowOverhead(ushort graphic) {
        if (graphic == 0x2006) return true;
        if (graphic >= 0x4000) return false;
        var tiles = Tiles();
        if (tiles != null && graphic < tiles.Length && (tiles[graphic].Flags & TileFlag.Internal) != 0) return false;
        return CanBeDrawn(graphic);
    }

    /// <summary>0xD6 name when that list is stored, otherwise NameOf. An empty result is not labeled.</summary>
    static string ItemName(uint serial) {
        if (UOLoginNet.TryProperties(serial, out var name, out _))
            return string.IsNullOrEmpty(name) ? null : name;
        name = UOLoginNet.NameOf(serial);
        return string.IsNullOrEmpty(name) ? null : name;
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
        var body = UOLoginNet.PlayerBody;
        return data.IsAnimation && (body == 0x029A || body == 0x029B);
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

    void Place(ref int n, string text, ushort hue, int dx, int dy, int dz, uint serial) {
        if (n >= Slots) return;
        if (dx > 12 || dx < -12 || dy > 12 || dy < -12) return;
        ViewCenter(out var cx, out var cy);
        var row = _rows[n++];
        row.Hue = hue;
        row.Text = text;
        row.Serial = serial;
        row.X = cx + (dx - dy) * 22 - 20;
        row.Y = cy + (dx + dy) * 22 - dz * 4;
        row.IsVisible = true;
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
        var overall = UOLoginNet.OverallLight;
        var personal = UOLoginNet.PersonalLight;
        if (personal >= overall) return 32;
        var reverted = 32 - overall;
        return personal > reverted ? personal : reverted;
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
        var type = UOLoginNet.WeatherType;
        var count = UOLoginNet.WeatherCount;
        var temp = UOLoginNet.WeatherTemp;
        if (!(_wLit && _wCur == type) && !(_wSeen && _wSeenType == type && _wSeenCount == count && _wSeenTemp == temp)) {
            _wSeen = true;
            _wSeenType = type;
            _wSeenCount = count;
            _wSeenTemp = temp;
            SpawnWeather(type, count, temp);
        }
        var tick = GlobalTime.Ticks;
        var remove = false;
        if (_wTimer < tick) {
            if (_wNow == 0) return;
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
        if (windChanged) {
            if (_wType == 2) PlayWind();
            else if (_wType == 1 || _wType == 3) PlayThunder();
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
                    break;
                case 2:
                case 1: {
                    if (_wType == 2) { e.SpeedX = _wWind; e.SpeedY = 1f; }
                    else { e.SpeedX = _wWind; e.SpeedY = 6f; }
                    if (windChanged) {
                        e.SpeedAngle = (float)(Math.Atan2(e.SpeedX, e.SpeedY) * 180.0 / Math.PI);
                        e.SpeedMagnitude = (float)Math.Sqrt(e.SpeedX * e.SpeedX + e.SpeedY * e.SpeedY);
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
    void PlayWind() => GameController.PlaySound(_rng.Next(3) switch { 0 => 0x014, 1 => 0x015, _ => 0x016 });

    /// <summary>ClassicUO Weather.PlayThunder. 0x028 or 0x206.</summary>
    void PlayThunder() => GameController.PlaySound(_rng.Next(2) == 0 ? 0x028 : 0x206);

    /// <summary>ClassicUO ChangeSeason. The packet index plays when no song is current, or the login song is.</summary>
    static void PlaySeasonMusic(byte music) {
        var audio = typeof(GameController).GetField("Audio", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as AudioManager;
        if (audio == null) return;
        var playing = audio.GetCurrentMusic();
        if (playing < 0 || playing == audio.LoginMusicIndex) audio.PlayMusic(music);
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
