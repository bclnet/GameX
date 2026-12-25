// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System.Collections.Generic;
using System.IO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO HealthLinesManager. The bars are GumpArtDraw.Pic of 0x1068 and 0x1069.
/// The last bar is BarX, BarY, BarWidth, BarHeight, BarHue, and BarAlpha.
/// </summary>
public sealed class HealthLinesManager {
    const int BAR_WIDTH = 34;
    const int BAR_HEIGHT = 8;
    const int BAR_WIDTH_HALF = BAR_WIDTH >> 1;
    const int BAR_HEIGHT_HALF = BAR_HEIGHT >> 1;
    const ushort BACKGROUND_GRAPHIC = 0x1068;
    const ushort HP_GRAPHIC = 0x1069;
    const int OBJECT_HANDLES_GUMP_HEIGHT = 18;
    const int OBJECT_HANDLES_HP_BAR_HEIGHT = 3;

    // Object handles are not a profile flag. The HP keys below keep the Profile.cs defaults.
    readonly List<UOMobileState> _mobiles = [];
    readonly List<UOItemState> _items = [];
    readonly List<UOEquipState> _equip = [];
    readonly Dictionary<uint, int> _bodyWidth = [];
    readonly World _world;
    static Binary_TileData.ItemData[] _tiles;
    static bool _tilesMiss;

    public int BarX, BarY, BarWidth, BarHeight;
    public ushort BarHue;
    public float BarAlpha = 1f;
    int _originX, _originY;

    public HealthLinesManager(World world) { _world = world; }

    public void NoteBody(uint serial, int width) {
        if (serial == 0 || width <= 0) return;
        _bodyWidth[serial] = width;
    }

    public bool IsEnabled => UOSettings.GetBool("ShowMobilesHP", false);

    public void Draw(int originX, int originY) {
        if (GumpArt.Sink == null) return;
        _originX = originX;
        _originY = originY;
        // ClassicUO ObjectHandlesStatus.DISPLAYING shifts the percent text.
        UOLoginNet.CopyActors(_mobiles, _items);
        for (var i = 0; i < _mobiles.Count; i++) {
            var m = _mobiles[i];
            var hits = 0;
            var max = 0;
            if (UOLoginNet.TryStatus(m.Serial, out var st)) {
                hits = st.Hits;
                max = st.HitsMax;
            }
            Draw(m.Serial, hits, max, m.Flags, (NotorietyFlag)m.Notoriety);
        }
    }

    public void Draw(uint serial, int hits, int maxHits, byte flags, NotorietyFlag notoriety) {
        var mode = UOSettings.GetInt("MobileHPType", 0);
        if (mode < 0) return;
        var showWhen = UOSettings.GetInt("MobileHPShowWhen", 0);
        var useNewTargetSystem = UOSettings.GetBool("UseNewTargetSystem", true);
        var isEnabled = IsEnabled;
        var version = UltimaOnline.Current?.Version ?? default;
        var sa = version >= ClientVersion.CV_7000;
        var newTargSystem = false;
        var forceDraw = false;
        var passive = serial != UOLoginNet.PlayerSerial;
        if (_world.TargetManager.LastTargetInfo.Serial == serial ||
            _world.TargetManager.LastAttack == serial ||
            UOLoginNet.LastAttack == serial ||
            _world.TargetManager.SelectedTarget == serial ||
            _world.TargetManager.NewTargetSystemSerial == serial) {
            newTargSystem = useNewTargetSystem && _world.TargetManager.NewTargetSystemSerial == serial;
            passive = false;
            forceDraw = true;
        }
        if (!newTargSystem) {
            if (maxHits == 0) return;
            if (showWhen == 1 && hits == maxHits) return;
        }
        Place(serial, out var sx, out var sy, out var body, out var mounted);
        var dead = body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x02B6 || body == 0x02B7 || UOLoginNet.IsDead(serial);
        var gargoyle = (sa && body == 0x029A) || body == 0x029B;
        var flying = sa && (flags & 0x04) != 0;
        var pX = sx;
        var pY = sy;
        var offsetY = 0;
        var cam = Mouse.Current;
        var camW = cam.BufW > 0 ? cam.BufW : 640;
        var camH = cam.BufH > 0 ? cam.BufH : 480;
        if (isEnabled && mode != 1 && !dead && ((showWhen == 2 && hits != maxHits) || showWhen <= 1) && HitsPercentage(hits, maxHits) != 0) {
            var centerY = 0;
            // ClassicUO GetAnimationDimensions falls back to height 60 and centerY 0 when the frame is missing and the mobile is not mounted.
            var height = mounted ? 100 : 60;
            var assets = UltimaOnline.Current?.Assets;
            // ClassicUO percent text uses GetGraphicForAnimation, direction 0, group 0. GetAnimDirection maps direction 0 to slot 3.
            if (assets != null && assets.TryBodyFrame(AnimGraphic(body), 0, 3, 0, out _, out _, out var frameH, out _, out var frameCy) && frameH > 0) {
                height = frameH;
                centerY = frameCy;
            }
            var p1X = pX;
            var p1Y = pY - (height + centerY + 8 + 22);
            if (gargoyle && flying) p1Y -= 22;
            else if (!mounted) p1Y += 22;
            var perc = HitsPercentage(hits, maxHits);
            var hitsText = $"[{perc}%]";
            ushort hitsHue = 0x0044;
            if (perc < 30) hitsHue = 0x0021;
            else if (perc < 50) hitsHue = 0x0030;
            else if (perc < 80) hitsHue = 0x0058;
            var sink = GumpArt.Sink;
            var hitsTextW = sink?.MeasureText(hitsText, 3) ?? 0;
            // Label and TextRenderer lay out DrawText on a 16px line. No separate percent renderer.
            var hitsTextH = sink == null ? 0 : 16;
            p1X -= (hitsTextW >> 1) + 5;
            p1Y -= hitsTextH;
            if (NameOverheadGump.ShowingPlate(serial)) {
                var ohHeight = OBJECT_HANDLES_GUMP_HEIGHT + (UOSettings.GetBool("NameOverheadShowHpBar", true) ? OBJECT_HANDLES_HP_BAR_HEIGHT + 1 : 0);
                p1Y -= ohHeight + 5;
                offsetY += ohHeight + 5;
            }
            if (sink != null && !(p1X < 0 || p1X > camW - hitsTextW || p1Y < 0 || p1Y > camH))
                sink.DrawText(p1X, p1Y, hitsText, hitsHue, 3);
            if (newTargSystem) offsetY += hitsTextH;
        }
        pX -= 5;
        pX -= BAR_WIDTH_HALF;
        pY -= BAR_HEIGHT_HALF;
        if (pX < 0 || pX > camW - BAR_WIDTH) return;
        if (pY < 0 || pY > camH - BAR_HEIGHT) return;
        if ((isEnabled && mode >= 1) || newTargSystem || forceDraw)
            DrawHealthLine(serial, hits, maxHits, flags, notoriety, pX, pY, offsetY, passive, newTargSystem, version);
    }

    void DrawHealthLine(uint serial, int hits, int maxHits, byte flags, NotorietyFlag notoriety, int x, int y, int offsetY, bool passive, bool newTargetSystem, ClientVersion version) {
        if (serial == 0) return;
        var per = BAR_WIDTH * HitsPercentage(hits, maxHits) / 100;
        var alpha = passive && !newTargetSystem ? 0.5f : 1f;
        var hue = Notoriety.GetHue(notoriety);
        const int MULTIPLER = 1;
        if (newTargetSystem && serial != UOLoginNet.PlayerSerial) {
            var centerY = 0;
            _bodyWidth.TryGetValue(serial, out var width);
            Place(serial, out _, out _, out var body, out var lineMounted, out var direction);
            // ClassicUO GetAnimationDimensions falls back to height 60, or 100 when mounted, when the frame is missing.
            var height = lineMounted ? 100 : 60;
            var assets = UltimaOnline.Current?.Assets;
            // ClassicUO DrawHealthLine uses GetGraphicForAnimation, GetDirectionForAnimation, and GetGroupForAnimation.
            if (assets != null && assets.TryBodyFrame(AnimGraphic(body), AnimGroup(assets, serial, body), direction & 7, 0, out _, out _, out var frameH, out _, out var frameCy) && frameH > 0) {
                height = frameH;
                centerY = frameCy;
            }
            uint gumpHue = 0x7572;
            if (notoriety == NotorietyFlag.Innocent) gumpHue = 0x7570;
            else if (notoriety == NotorietyFlag.Ally) gumpHue = 0x7571;
            else if (notoriety == NotorietyFlag.Criminal || notoriety == NotorietyFlag.Gray) gumpHue = 0x7572;
            else if (notoriety == NotorietyFlag.Enemy) gumpHue = 0x7573;
            if (notoriety == NotorietyFlag.Invulnerable) gumpHue = 0x7575;
            else if (notoriety == NotorietyFlag.Murderer) gumpHue = 0x7577;
            uint topGump, bottomGump;
            if (width >= 80) {
                topGump = 0x756D;
                bottomGump = 0x756A;
            }
            else if (width >= 40) {
                topGump = 0x756E;
                bottomGump = 0x756B;
            }
            else {
                topGump = 0x756F;
                bottomGump = 0x756C;
            }
            GumpSize(gumpHue, out var hueW, out var hueH);
            var targetX = x + BAR_WIDTH_HALF - hueW / 2f;
            var topTargetY = height + centerY + 8 + 22 + offsetY;
            GumpSize(topGump, out var topW, out var topH);
            Drawn((ushort)topGump, targetX, y - topTargetY, topW, topH);
            Drawn((ushort)gumpHue, targetX, y - topTargetY, hueW, hueH);
            y += 7 + topH / 2 - centerY;
            GumpSize(bottomGump, out var botW, out var botH);
            Drawn((ushort)bottomGump, targetX, y - 1 - botH / 2f, botW, botH);
        }
        GumpSize(BACKGROUND_GRAPHIC, out var bgW, out var bgH);
        Paint(BACKGROUND_GRAPHIC, x, y, bgW * MULTIPLER, bgH * MULTIPLER, hue, alpha, false);
        if (hits != maxHits || maxHits == 0) {
            var offset = 2;
            if ((per >> 2) == 0) offset = per;
            GumpSize(HP_GRAPHIC, out _, out var hpH);
            Paint(HP_GRAPHIC, x + per * MULTIPLER - offset, y, (BAR_WIDTH - per) * MULTIPLER - offset / 2, hpH * MULTIPLER, 0x21, alpha, true);
        }
        hue = 90;
        if (per > 0) {
            bool poisoned;
            if (version >= ClientVersion.CV_7000) poisoned = UOLoginNet.TryHealthBar(serial, out var saPoison, out _) && saPoison;
            else poisoned = (flags & 0x04) != 0;
            if (poisoned) hue = 63;
            else if ((flags & 0x08) != 0) hue = 53;
            GumpSize(HP_GRAPHIC, out _, out var fillH);
            Paint(HP_GRAPHIC, x, y, per * MULTIPLER, fillH * MULTIPLER, hue, alpha, true);
        }
    }

    void Place(uint serial, out int sx, out int sy, out ushort body, out bool mounted) {
        Place(serial, out sx, out sy, out body, out mounted, out _);
    }

    void Place(uint serial, out int sx, out int sy, out ushort body, out bool mounted, out byte direction) {
        var px = UOLoginNet.PlayerX;
        var py = UOLoginNet.PlayerY;
        var pz = UOLoginNet.PlayerZ;
        var x = 0;
        var y = 0;
        var z = 0;
        body = 0;
        direction = 0;
        var found = false;
        UOLoginNet.CopyActors(_mobiles, _items);
        for (var i = 0; i < _mobiles.Count; i++) {
            var m = _mobiles[i];
            if (m.Serial != serial) continue;
            x = m.X;
            y = m.Y;
            z = m.Z;
            body = m.Body;
            direction = m.Direction;
            found = true;
            break;
        }
        if (!found && _world.Mobiles.TryGetValue(serial, out var obj) && obj is Mobile mob) {
            x = mob.X;
            y = mob.Y;
            z = mob.Z;
            body = mob.Body;
            direction = mob.Direction;
            found = true;
        }
        if (!found && serial == UOLoginNet.PlayerSerial) {
            x = px;
            y = py;
            z = pz;
            body = UOLoginNet.PlayerBody;
            direction = UOLoginNet.PlayerDirection;
        }
        WorldGump.ViewCenter(out var cx, out var cy);
        var dx = x - px;
        var dy = y - py;
        var dz = z - pz;
        var offX = 0;
        var offY = 0;
        var offZ = 0;
        // ClassicUO Place adds mobile.Offset. BoatMovingManager.TryOffset is that slide.
        if (_world.BoatMovingManager.TryOffset(serial, out var box, out var boy, out var boz)) {
            offX = box;
            offY = boy;
            offZ = boz;
        }
        var sox = 0;
        var soy = 0;
        var worldGump = UIManager.GetGump<WorldGump>();
        if (worldGump != null) worldGump.WalkSlide(serial, direction, x, y, out sox, out soy);
        var realX = cx + (dx - dy) * 22 - 22;
        var realY = cy + (dx + dy) * 22 - (dz << 2) - 22;
        // PaintGround origin is the gump minus the peek. HealthBarGump.Draw uses that same origin.
        sx = realX + offX + 22 + 5 + _originX + sox;
        sy = realY + (offY - offZ) + 22 + 5 + _originY + soy;
        mounted = WorldGump.Mounted(serial);
    }

    /// <summary>ClassicUO Mobile.GetGraphicForAnimation. Ghost bodies remap before the anim lookup.</summary>
    static int AnimGraphic(int body) {
        if (body == 0x0192 || body == 0x0193) return body - 2;
        if (body == 0x02B6) return 667;
        if (body == 0x02B7) return 666;
        return body;
    }

    /// <summary>ClassicUO GetGroupForAnimation stand-in. GroupFor is the play-path group WorldGump already uses. ConvertBodyIfNeeded stays out.</summary>
    int AnimGroup(Assets assets, uint serial, int body) {
        var moving = UOLoginNet.MobileMoving(serial, out var run);
        var war = serial == UOLoginNet.PlayerSerial ? UOLoginNet.InWarMode : (UOLoginNet.MobileFlags(serial) & 0x40) != 0;
        var two = false;
        ushort twoGraphic = 0;
        UOLoginNet.CopyEquip(serial, _equip);
        for (var i = 0; i < _equip.Count; i++)
            if (_equip[i].Layer == 0x02) { two = true; twoGraphic = _equip[i].Graphic; break; }
        UOLoginNet.TryServerAnim(serial, out var fromServer, out var raw, out _);
        // ClassicUO GetGroupForAnimation treats AnimationFromServer && group != 0xFF. A stored 0xFF is no animation.
        if (fromServer && raw == 0xFF) fromServer = false;
        var animBody = AnimGraphic(body);
        var worldGump = UIManager.GetGump<WorldGump>();
        if (worldGump != null) return worldGump.LiveGroup(assets, serial, body, animBody, moving, run, war, two, fromServer, raw);
        var group = assets.GroupFor((ushort)animBody, moving, run, war, two, fromServer, raw);
        // ClassicUO GetGroupForAnimation people and UOP animal. ConvertBodyIfNeeded stays out.
        if (!fromServer) group = (byte)PeopleOrAnimalGroup(assets, serial, animBody, body, moving, run, war, two, twoGraphic, group);
        // ClassicUO GetGroupForAnimation: a mounted person stands on 25, or 28 when the two-hand light AnimID is the body, walks on 23, and runs on 24.
        if (!fromServer && IdleAnimation.People(animBody) && WorldGump.Mounted(serial)) {
            if (!moving) {
                var tiles = TargetTiles();
                if (two && tiles != null && twoGraphic < tiles.Length && tiles[twoGraphic].IsLightSource && tiles[twoGraphic].AnimID == animBody) return 28;
                return 25;
            }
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
                if (gargoyle && !WorldGump.Mounted(serial)) {
                    if (!moving) return war ? 65 : 64;
                    var dead = body == 0x0192 || body == 0x0193 || (body >= 0x025F && body <= 0x0260) || body == 0x02B6 || body == 0x02B7 || UOLoginNet.IsDead(serial);
                    if (run || !war || dead) {
                        var hand2Fly = false;
                        ushort hand2FlyAnim = 0;
                        UOLoginNet.CopyEquip(serial, _equip);
                        for (var i = 0; i < _equip.Count; i++) {
                            if (_equip[i].Layer != 0x02) continue;
                            hand2Fly = true;
                            var flyTiles = TargetTiles();
                            if (flyTiles != null && _equip[i].Graphic < flyTiles.Length) hand2FlyAnim = (ushort)flyTiles[_equip[i].Graphic].AnimID;
                            break;
                        }
                        if (hand2Fly) {
                            if (hand2FlyAnim < 0x0240 || hand2FlyAnim > 0x03E1) return run ? 63 : 62;
                            for (var i = 0; i < Hand2BaseAnimId.Length; i++) {
                                if (Hand2BaseAnimId[i] == hand2FlyAnim) return run ? 63 : 62;
                            }
                        }
                        if ((IdleAnimation.FlagsOf(animBody) & 0x10000) != 0) return run ? 63 : 62;
                    }
                    else return 62;
                }
            }
        }
        return group;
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
    /// Mount and flying gargoyle stay on AnimGroup. ConvertBodyIfNeeded stays out. TryFrameCount is AnimationExists.
    /// </summary>
    int PeopleOrAnimalGroup(Assets assets, uint serial, int animBody, int body, bool moving, bool run, bool war, bool two, ushort twoGraphic, int group) {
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
        if (!IdleAnimation.People(animBody) || WorldGump.Mounted(serial)) return group;
        ushort hand1Anim = 0, hand2Anim = 0;
        var hand1 = false;
        var hand2 = two;
        var light = false;
        var tiles = TargetTiles();
        UOLoginNet.CopyEquip(serial, _equip);
        for (var i = 0; i < _equip.Count; i++) {
            var e = _equip[i];
            if (e.Layer == 0x01) {
                hand1 = true;
                if (tiles != null && e.Graphic < tiles.Length) hand1Anim = (ushort)tiles[e.Graphic].AnimID;
            }
            else if (e.Layer == 0x02) {
                hand2 = true;
                twoGraphic = e.Graphic;
                if (tiles != null && e.Graphic < tiles.Length) {
                    hand2Anim = (ushort)tiles[e.Graphic].AnimID;
                    light = tiles[e.Graphic].IsLightSource && tiles[e.Graphic].AnimID == animBody;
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
                    if (uop && type == 4 && !Exists(2)) walk = 3;
                    else {
                        walk = 2;
                        var ver = UltimaOnline.Current?.Version ?? default;
                        if ((ver >= ClientVersion.CV_7000 && body == 0x029A) || body == 0x029B) {
                            hand2 = false;
                            hand2Anim = 0;
                            for (var i = 0; i < _equip.Count; i++) {
                                var e = _equip[i];
                                if (e.Layer != 0x01) continue;
                                hand2 = true;
                                if (tiles != null && e.Graphic < tiles.Length) hand2Anim = (ushort)tiles[e.Graphic].AnimID;
                                break;
                            }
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

    static Binary_TileData.ItemData[] TargetTiles() {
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

    void Paint(ushort graphic, int x, int y, int w, int h, ushort hue, float alpha, bool tile) {
        Remember(x, y, w, h, hue, alpha);
        if (w <= 0 || h <= 0) return;
        GumpArtDraw.Pic(graphic, x, y, w, h, tile, hue);
    }

    void Remember(int x, int y, int w, int h, ushort hue, float alpha) {
        BarX = x;
        BarY = y;
        BarWidth = w;
        BarHeight = h;
        BarHue = hue;
        BarAlpha = alpha;
    }

    static int HitsPercentage(int hits, int maxHits) {
        if (hits <= 0 || maxHits <= 0) return 0;
        var perc = hits * 100 / maxHits;
        if (perc > 100) return 100;
        if (perc < 0) return 0;
        return perc;
    }

    static void GumpSize(uint graphic, out int w, out int h) {
        w = h = 0;
        if (graphic <= ushort.MaxValue) GumpMetrics.TrySize((ushort)graphic, out w, out h);
    }

    static void Drawn(ushort graphic, float x, float y, int w, int h) {
        if (graphic == 0 || w <= 0 || h <= 0) return;
        GumpArtDraw.Pic(graphic, (int)x, (int)y, w, h, false, 0);
    }
}
