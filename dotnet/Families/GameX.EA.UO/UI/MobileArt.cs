// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO MobileView equipment on a world body. The mount is layer 0x19 and paints under the body.
/// Other layers follow PaperdollOrder.BuildInWorld. Backpack, bank, and shop layers are not sprites.
/// The graphic is tiledata AnimID, then Equipconv.def. Assets does not expose AnimID.
/// Worn layers keep the body action and direction. A mount uses GroupFor on its own id.
/// </summary>
public static class MobileArt {
    const int N = 0x19;

    // PaperdollOrder T1, T2, T3. Leading 0 is the sentinel. Later index paints on top.
    static readonly byte[] T1 = [
        0x00, 0x14, 0x05, 0x04, 0x03, 0x18, 0x0D, 0x11, 0x08, 0x0E, 0x0F, 0x13, 0x07, 0x17, 0x16, 0x0C, 0x0A, 0x0B, 0x10, 0x12, 0x06, 0x01, 0x02, 0x15, 0x09,
    ];
    static readonly byte[] T2 = [
        0x00, 0x14, 0x05, 0x04, 0x03, 0x18, 0x13, 0x0D, 0x11, 0x08, 0x0E, 0x0F, 0x07, 0x17, 0x16, 0x0C, 0x0A, 0x0B, 0x10, 0x12, 0x06, 0x01, 0x02, 0x15, 0x09,
    ];
    static readonly byte[] T3 = [
        0x00, 0x14, 0x0D, 0x05, 0x04, 0x03, 0x18, 0x11, 0x08, 0x0E, 0x0F, 0x13, 0x07, 0x17, 0x16, 0x0C, 0x0A, 0x0B, 0x10, 0x12, 0x06, 0x01, 0x02, 0x15, 0x09,
    ];

    // ClassicUO Mounts. Item graphic, animation body, rider Y offset.
    static readonly MountRow[] MountRows = [
        new(0x3E90, 0x0114, 0), new(0x3E91, 0x0115, 0), new(0x3E92, 0x011C, 0), new(0x3E94, 0x00F3, 0),
        new(0x3E95, 0x00A9, 0), new(0x3E97, 0x00C3, 0), new(0x3E98, 0x00C2, 0), new(0x3E9A, 0x00C1, 0),
        new(0x3E9B, 0x00C0, -9), new(0x3E9D, 0x00C0, -9), new(0x3E9C, 0x00BF, 0), new(0x3E9E, 0x00BE, 0),
        new(0x3EA0, 0x00E2, 0), new(0x3EA1, 0x00E4, 0), new(0x3EA2, 0x00CC, 0), new(0x3EA3, 0x00D2, 0),
        new(0x3EA4, 0x00DA, 0), new(0x3EA5, 0x00DB, 0), new(0x3EA6, 0x00DC, 0), new(0x3EA7, 0x0074, 0),
        new(0x3EA8, 0x0075, 0), new(0x3EA9, 0x0072, 0), new(0x3EAA, 0x0073, 0), new(0x3EAB, 0x00AA, 0),
        new(0x3EAC, 0x00AB, 0), new(0x3EAD, 0x0084, 0), new(0x3EAF, 0x0078, 0), new(0x3EB0, 0x0079, 0),
        new(0x3EB1, 0x0077, 0), new(0x3EB2, 0x0076, 0), new(0x3EB3, 0x0090, 0), new(0x3EB4, 0x007A, -9),
        new(0x3EB5, 0x00B1, 0), new(0x3EB6, 0x00B2, 0), new(0x3EB7, 0x00B3, 0), new(0x3EB8, 0x00BC, 0),
        new(0x3EBA, 0x00BB, 0), new(0x3EBB, 0x0319, -9), new(0x3EBC, 0x0317, 0), new(0x3EBD, 0x031A, 0),
        new(0x3EBE, 0x031F, 0), new(0x3EC3, 0x02D4, 0), new(0x3ECE, 0x059A, 0), new(0x3EC5, 0x00D5, 0),
        new(0x3F3A, 0x00D5, 0), new(0x3EC6, 0x01B0, 9), new(0x3EC7, 0x04E6, 18), new(0x3EC8, 0x04E7, 18),
        new(0x3EC9, 0x042D, 3), new(0x3ECA, 0x0579, 9), new(0x3ECC, 0x0582, 0), new(0x3ED1, 0x05E6, 0),
        new(0x3ECB, 0x057F, 0), new(0x3ED0, 0x05A1, 18), new(0x3ED2, 0x05F6, 9), new(0x3ECD, 0x0580, 0),
        new(0x3ECF, 0x05A0, 9), new(0x3ED3, 0x05F7, 18), new(0x3ED4, 0x060A, 0), new(0x3ED5, 0x060B, 0),
        new(0x3ED6, 0x060C, 0), new(0x3ED7, 0x060D, 0), new(0x3ED8, 0x060F, 0), new(0x3ED9, 0x0610, 0),
        new(0x3EDA, 0x0590, 9), new(0x3EDB, 0x0611, 12), new(0x3EDC, 0x0666, 12), new(0x3EDD, 0x0581, 0),
        new(0x3EDE, 0x0673, -10), new(0x3EDF, 0x0674, -10), new(0x3EE0, 0x0675, -10), new(0x3EE1, 0x0678, -10),
        new(0x3EE2, 0x0679, -10), new(0x3EE4, 0x06C1, -4),
    ];

    static Binary_TileData.ItemData[] _tiles;
    static bool _tilesMiss;
    static Dictionary<int, Dictionary<ushort, ushort>> _conv;
    static bool _convMiss;

    public struct Sprite {
        public int Key, X, Y, W, H, Ord, Seq;
        public ushort Hue;
        public bool Partial;
        public byte[] Px;
    }

    readonly struct MountRow {
        public readonly ushort Item, Anim;
        public readonly sbyte Off;
        public MountRow(ushort item, ushort anim, sbyte off) {
            Item = item;
            Anim = anim;
            Off = off;
        }
    }

    /// <summary>
    /// Appends sprites for one mobile. ord is the body stamp. Mount is ord - 1 and seq 1, so it sits above a static and under the body.
    /// Worn pieces keep ord and take seq 1 and up, so they paint over the body.
    /// A nonzero overridedHue tints the mount and every layer. Zero uses FixHue on that item.
    /// </summary>
    public static void Draw(Assets assets, List<UOEquipState> worn, int body, int action, int direction, int frame, bool moving, bool run, bool war, bool twoHanded, int anchorX, int anchorY, int ord, List<Sprite> dest, ushort overridedHue, uint serial = 0, bool corpse = false, bool charSitting = false, int sitDir = -1, bool sitMirror = false) {
        if (assets == null || worn == null || dest == null || !Human(body)) return;
        var dir = direction & 7;
        var mount = Find(worn, 0x19);
        // ClassicUO MobileView sitting is the unmounted branch. Corpses stay unsitted.
        if (sitDir < 0 && mount.Serial != 0 && mount.Graphic != 0x3E96) {
            var id = MountBody(mount.Graphic);
            var act = id > 0 && id <= 0xFFFF ? assets.GroupFor((ushort)id, moving, run, war, twoHanded, false, 0) : action;
            if (!Put(assets, id, act, dir, frame, anchorX, anchorY - MountOff(mount.Graphic), ord - 1, 1, overridedHue, mount.Hue, mount.Graphic, true, dest) && act != action)
                Put(assets, id, action, dir, frame, anchorX, anchorY - MountOff(mount.Graphic), ord - 1, 1, overridedHue, mount.Hue, mount.Graphic, true, dest);
        }
        var gfx = new ushort[N];
        for (var i = 0; i < worn.Count; i++) {
            var e = worn[i];
            if (e.Layer == 0 || e.Layer >= N || gfx[e.Layer] != 0) continue;
            var anim = AnimId(e.Graphic);
            if (anim != 0) gfx[e.Layer] = (ushort)anim;
        }
        var built = new byte[N];
        var layers = new byte[N];
        // ClassicUO ItemView.DrawCorpse passes altTorsoTable false. Living MobileView uses IsFemale || isGargoyle. isGargoyle is the ghost set, and AddBody passes the remapped anim body.
        Build(gfx, corpse ? false : FemaleOf(serial, body) || GhostGargoyle(body), built);
        var count = Cloak(layers, Filter(built, layers), (byte)dir);
        var dead = Dead(body);
        var seq = 1;
        for (var i = 0; i < count; i++) {
            var layer = layers[i];
            if (dead && (layer == 0x0B || layer == 0x10)) continue;
            if (Covered(worn, layer, body)) continue;
            var item = Find(worn, layer);
            if (item.Serial == 0) continue;
            var anim = AnimId(item.Graphic);
            if (anim == 0) continue;
            // ClassicUO ItemView corpse equipment does not call FixGargoyleEquipments. MobileView does, when the local isGargoyle ghost set matches.
            var graphic = !corpse && GhostGargoyle(body) ? GargoyleFix(anim) : anim;
            graphic = Conv(corpse ? anim : body, anim, graphic);
            // ClassicUO equipment DrawInternal uses the direction FixSittingDirection left, including the dir 3 pose that is not charSitting.
            var frameDir = sitDir >= 0 ? sitDir : dir;
            // ClassicUO MobileView calls GetGroupForAnimation(this, graphic, true) when the local isGargoyle ghost set matches and seatData.Graphic is 0. Corpses stay on the body action. ConvertBodyIfNeeded stays out.
            var layerAction = action;
            if (!corpse && GhostGargoyle(body) && sitDir < 0)
                layerAction = EquipGroup(assets, worn, serial, body, graphic, moving, run, war, twoHanded);
            if (Put(assets, graphic, layerAction, frameDir, frame, anchorX, anchorY, ord, seq, overridedHue, item.Hue, item.Graphic, false, dest, charSitting, sitMirror, sitDir >= 0)) seq++;
        }
    }

    /// <summary>Unhued frame key. Hue 0 keeps this value.</summary>
    public static int FrameKey(int id, int action, int dir, int frame) =>
        0x30000 + (id << 16) + ((action & 0x7F) << 9) + ((dir & 7) << 6) + (frame & 0x3F);

    public static bool IsHuman(int body) => Human(body);

    /// <summary>ClassicUO MobileView.DrawInternal. A null entity keeps tile partial false. Hue 0 stays untinted.</summary>
    public static void ResolveHue(ushort overridedHue, ushort entityHue, bool tilePartial, out ushort hue, out bool partial) {
        hue = overridedHue;
        partial = false;
        if (hue != 0) return;
        hue = entityHue;
        partial = tilePartial;
        if ((hue & 0x8000) != 0) {
            partial = true;
            hue &= 0x7FFF;
        }
        if (hue == 0) {
            // ClassicUO DrawInternal's hueFromFile / equipconv-color branch is not in the anim reader.
            partial = false;
        }
    }

    /// <summary>StaticPic.Tint. Partial recolors a gray pixel only. Hue 0 returns the source.</summary>
    public static byte[] Tint(byte[] src, int w, int h, ushort hue, bool partial) {
        if (hue == 0 || src == null) return src;
        var count = w * h;
        if (w <= 0 || h <= 0 || src.Length < count * 2) return src;
        var uo = UltimaOnline.Current;
        ushort[] ramp = null;
        var index = hue & 0x7FFF;
        if (index != 0) index--;
        var useRamp = index != 0 && uo != null && uo.TryHueRamp(index, out ramp) && ramp != null && ramp.Length >= 32;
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

    // ClassicUO MobileAnimation HANDS_BASE_ANIMID and HAND2_BASE_ANIMID. The trailing 0 is the table end.
    static readonly ushort[] HandsBaseAnimId = [
        0x0263, 0x0264, 0x0265, 0x0266, 0x0267, 0x0268, 0x0269, 0x026D, 0x0270, 0x0272,
        0x0274, 0x027A, 0x027C, 0x027F, 0x0281, 0x0286, 0x0288, 0x0289, 0x028B, 0,
    ];
    static readonly ushort[] Hand2BaseAnimId = [
        0x0240, 0x0241, 0x0242, 0x0243, 0x0244, 0x0245, 0x0246, 0x03E0, 0x03E1, 0,
    ];
    static readonly Random EquipRng = new();

    /// <summary>
    /// ClassicUO GetGroupForAnimation(mobile, graphic, true) for one gargoyle equipment graphic.
    /// Type and flags come from that graphic. ConvertBodyIfNeeded stays out. TryFrameCount is AnimationExists.
    /// </summary>
    static int EquipGroup(Assets assets, List<UOEquipState> worn, uint serial, int body, int graphic, bool moving, bool run, bool war, bool twoHanded) {
        if (graphic <= 0 || graphic > 0xFFFF) return 0;
        var flags = IdleAnimation.FlagsOf(graphic);
        var type = IdleAnimation.TypeOf(graphic);
        UOLoginNet.TryServerAnim(serial, out var fromServer, out var raw, out _);
        if (fromServer && raw != 0xFF) return ServerEquip(assets, graphic, flags, type, raw, war);
        var uop = (flags & 0x10000) != 0;
        bool Exists(int g) => assets.TryFrameCount(graphic, g, 0, out _);
        var mounted = serial != 0 && WorldGump.Mounted(serial);
        var ver = UltimaOnline.Current?.Version ?? default;
        var flying = ver >= ClientVersion.CV_7000 && serial != 0 && (UOLoginNet.MobileFlags(serial) & 0x04) != 0;
        // ClassicUO GetGroupForAnimation reads Mobile.IsGargoyle, the living bodies, not MobileView's ghost set.
        var gargoyle = LivingGargoyle(body);
        var dead = Dead(body) || serial != 0 && UOLoginNet.IsDead(serial);
        if (type == 2) {
            if ((flags & 0x20) != 0) return HighEquip(assets, graphic, flags, moving, run, war, flying);
            if (!moving) {
                if (uop) {
                    if (war && Exists(1)) return 1;
                    return 25;
                }
                return 2;
            }
            if (run) return uop ? 24 : (Exists(1) ? 1 : 2);
            if (uop && (!war || !Exists(0))) return 22;
            return 0;
        }
        if (type == 0) return HighEquip(assets, graphic, flags, moving, run, war, flying);
        if (type == 1) {
            if (!moving) return 2;
            return run ? 1 : 0;
        }
        ushort hand1Anim = 0, hand2Anim = 0;
        var hand1 = false;
        var hand2 = false;
        var light = false;
        if (worn != null) {
            for (var i = 0; i < worn.Count; i++) {
                var e = worn[i];
                if (e.Layer == 0x01) {
                    hand1 = true;
                    hand1Anim = (ushort)AnimId(e.Graphic);
                }
                else if (e.Layer == 0x02) {
                    hand2 = true;
                    hand2Anim = (ushort)AnimId(e.Graphic);
                    var tiles = Tiles();
                    light = tiles != null && e.Graphic < tiles.Length && tiles[e.Graphic].IsLightSource && tiles[e.Graphic].AnimID == graphic;
                }
            }
        }
        if (!moving) {
            if (mounted) return light ? 28 : 25;
            if (gargoyle && flying) return war ? 65 : 64;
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
                if (gargoyle && flying) return 64;
                return 7;
            }
            return 7;
        }
        if (mounted) return run ? 24 : 23;
        if (run || !war || dead) {
            int walk;
            if (uop) {
                if (gargoyle && flying) walk = run ? 63 : 62;
                else if (run && Exists(24)) walk = 24;
                else if (run) walk = type == 4 && !Exists(2) ? 3 : 2;
                else walk = type == 4 && !Exists(0) ? 1 : 0;
            }
            else walk = run ? (hand2 ? 3 : 2) : (hand2 ? 1 : 0);
            // ClassicUO MobileAnimation assigns hand2 from Layer.OneHanded. A missing one-hand item clears the two-hand item.
            if (uop && gargoyle && !flying && run && walk == 2) {
                hand2 = false;
                hand2Anim = 0;
                if (worn != null) {
                    for (var i = 0; i < worn.Count; i++) {
                        var e = worn[i];
                        if (e.Layer != 0x01) continue;
                        hand2 = true;
                        hand2Anim = (ushort)AnimId(e.Graphic);
                        break;
                    }
                }
            }
            if (hand2) {
                if (hand2Anim < 0x0240 || hand2Anim > 0x03E1) {
                    if (gargoyle && flying) walk = run ? 63 : 62;
                    else walk = run ? 3 : 1;
                }
                else {
                    for (var i = 0; i < Hand2BaseAnimId.Length; i++) {
                        if (Hand2BaseAnimId[i] != hand2Anim) continue;
                        if (gargoyle && flying) walk = run ? 63 : 62;
                        else walk = run ? 3 : 1;
                        break;
                    }
                }
            }
            return walk;
        }
        if (gargoyle && flying) return 62;
        return 15;
    }

    /// <summary>
    /// ClassicUO GetGroupForAnimation AnimationFromServer path. ConvertBodyIfNeeded stays out, so originalType is the graphic type.
    /// GroupReplaces is not readable here, so IsReplacedObjectAnimation stays out. LABEL_190 still runs for Human and Equipment.
    /// </summary>
    static int ServerEquip(Assets assets, int graphic, uint flags, byte type, ushort raw, bool war) {
        ushort v13 = raw;
        if (v13 == 12) {
            if (!(type == 3 || type == 4 || (flags & 0x1000) != 0)) {
                if (type != 0) {
                    if (type == 3 || type == 4) v13 = 16;
                    else v13 = 5;
                }
                else v13 = 4;
            }
        }
        if (type != 0) {
            if (type != 1) {
                if (type == 2) {
                    if (v13 > 12) {
                        switch (v13) {
                            case 23: v13 = 0; break;
                            case 24: v13 = 1; break;
                            case 26:
                                if (!assets.TryFrameCount(graphic, 26, 0, out _) || (war && assets.TryFrameCount(graphic, 9, 0, out _))) v13 = 9;
                                break;
                            case 28: v13 = (ushort)(assets.TryFrameCount(graphic, 10, 0, out _) ? 10 : 5); break;
                            default: v13 = 2; break;
                        }
                    }
                }
            }
            else if (v13 > 8) v13 = 2;
        }
        else {
            if (!assets.TryFrameCount(graphic, (byte)v13, 0, out _)) v13 = 1;
            if ((flags & 0x10000) == 0 && v13 > 21) v13 = 1;
        }
        if (type == 3 || type == 4) {
            switch (v13) {
                case 0: v13 = 0; break;
                case 2: v13 = 21; break;
                case 3: v13 = 22; break;
                case 4:
                case 9: v13 = 9; break;
                case 5: v13 = 11; break;
                case 6: v13 = 13; break;
                case 7: v13 = 18; break;
                case 8: v13 = 19; break;
                case 10:
                case 21: v13 = 20; break;
                case 12:
                case 14: v13 = 16; break;
                case 13: v13 = 17; break;
                case 15:
                case 16: v13 = 30; break;
                case 17: v13 = 5; return Label190(flags, v13);
                case 18: v13 = 6; return Label190(flags, v13);
                case 19: v13 = 1; return Label190(flags, v13);
                default: v13 = 4; break;
            }
            return Label190(flags, v13);
        }
        return v13 & 0x7F;
    }

    // ClassicUO MobileAnimation.LABEL_190 then LABEL_222.
    static int Label190(uint flags, ushort v13) {
        if ((flags & 0x80) != 0 && v13 == 4) v13 = 5;
        if ((flags & 0x200) != 0) {
            if (v13 - 7 > 9) {
                if (v13 == 19) v13 = 0;
                else if (v13 > 19) v13 = 1;
                return Label222(flags, v13);
            }
        }
        else {
            if ((flags & 0x100) != 0) {
                switch (v13) {
                    case 10:
                    case 15:
                    case 16: v13 = 1; return Label222(flags, v13);
                    case 11: v13 = 17; return Label222(flags, v13);
                }
                return Label222(flags, v13);
            }
            if ((flags & 0x1) != 0) {
                if (v13 == 21) v13 = 10;
                return Label222(flags, v13);
            }
            if ((flags & 0x400) == 0) return Label222(flags, v13);
            switch (v13) {
                case 0: v13 = 0; break;
                case 2: v13 = 21; return Label222(flags, v13);
                case 3: v13 = 22; return Label222(flags, v13);
                case 4:
                case 9: v13 = 9; return Label222(flags, v13);
                case 5: v13 = 11; return Label222(flags, v13);
                case 6: v13 = 13; return Label222(flags, v13);
                case 7: v13 = 18; return Label222(flags, v13);
                case 8: v13 = 19; return Label222(flags, v13);
                case 10:
                case 21: v13 = 20; return Label222(flags, v13);
                case 11: v13 = 3; return Label222(flags, v13);
                case 12:
                case 14: v13 = 16; return Label222(flags, v13);
                case 13: v13 = 17; return Label222(flags, v13);
                case 15:
                case 16: v13 = 30; return Label222(flags, v13);
                case 17: v13 = 5; return Label222(flags, v13);
                case 18: v13 = 6; return Label222(flags, v13);
                case 19: v13 = 1; return Label222(flags, v13);
                default: v13 = 4; break;
            }
        }
        return Label222(flags, v13);
    }

    static int Label222(uint flags, ushort v13) {
        if ((flags & 0x20) != 0) {
            switch (v13) {
                case 0: v13 = 0; break;
                case 1: v13 = 19; break;
                case 5:
                case 6:
                    if ((flags & 0x4) != 0) v13 = 4;
                    else v13 = (ushort)(6 - (EquipRng.Next() % 2 != 0 ? 1 : 0));
                    break;
                case 8: v13 = 2; break;
                case 9: v13 = 17; break;
                case 10:
                    v13 = 18;
                    if ((flags & 0x4) != 0) v13--;
                    break;
                case 12: v13 = 3; break;
                default: v13 = 1; break;
            }
        }
        else if ((flags & 0x40) != 0) {
            switch (v13) {
                case 0: v13 = 0; break;
                case 2: v13 = 8; break;
                case 3: v13 = 12; break;
                case 4:
                case 6:
                case 7:
                case 8:
                case 9:
                case 12:
                case 13:
                case 14: v13 = 5; break;
                case 5: v13 = 6; break;
                case 10:
                case 21: v13 = 7; break;
                case 11: v13 = 3; break;
                case 17: v13 = 9; break;
                case 18: v13 = 10; break;
                case 19: v13 = 1; break;
                default: v13 = 2; break;
            }
        }
        return v13 & 0x7F;
    }

    // ClassicUO CalculateHight for a monster, or an animal with CalculateOffsetLowGroupExtended.
    static int HighEquip(Assets assets, int graphic, uint flags, bool moving, bool run, bool war, bool flying) {
        if ((flags & 0x400) != 0) return 0;
        if ((flags & 0x40) != 0) {
            if (!moving) return 2;
            return run ? 1 : 0;
        }
        if (flying) return 19;
        if (!moving) {
            if ((flags & 0x4) != 0 && assets.TryFrameCount(graphic, 8, 0, out _)) return 8;
            if ((flags & 0x10000) != 0 && !war) return 25;
            return 1;
        }
        if (run) {
            if ((flags & 0x8) != 0 && assets.TryFrameCount(graphic, 19, 0, out _)) return 19;
            if ((flags & 0x10000) != 0) return 24;
            return 0;
        }
        if ((flags & 0x10000) != 0 && !war) return 22;
        return 0;
    }

    static bool Put(Assets assets, int id, int action, int dir, int frame, int anchorX, int anchorY, int ord, int seq, ushort overridedHue, ushort rawHue, ushort itemGraphic, bool mount, List<Sprite> dest, bool charSitting = false, bool sitMirror = false, bool sitting = false) {
        if (id <= 0 || id > 0xFFFF) return false;
        if (assets.TryFrameCount(id, action, dir, out var count, sitting) && count > 0 && frame >= count) frame = count - 1;
        if (!assets.TryBodyFrame(id, action, dir, frame, out var px, out var w, out var h, out var cx, out var cy, sitting)) return false;
        ResolveHue(overridedHue, UOMobileState.FixHue(rawHue), !mount && PartialGraphic(itemGraphic), out var hue, out var partial);
        var x = anchorX - (sitting && sitMirror ? w - cx : cx);
        var y = anchorY - cy - h;
        var key = FrameKey(id, action, dir, frame);
        if (sitting && sitMirror && !charSitting) {
            px = Flip(px, w, h);
            key ^= 0x20000000;
        }
        if (charSitting && SitRaster(px, w, h, sitMirror, false, out var sitPx, out var sitW, out var sitH, out var sitDx, out var sitDy, y)) {
            px = sitPx;
            w = sitW;
            h = sitH;
            x += sitDx;
            y += sitDy;
            key ^= 0x40000000 ^ (sitMirror ? 0x20000000 : 0);
        }
        dest.Add(new Sprite {
            Key = key,
            X = x,
            Y = y,
            W = w,
            H = h,
            Px = px,
            Ord = ord,
            Seq = seq,
            Hue = hue,
            Partial = partial,
        });
        return true;
    }

    /// <summary>Horizontal mirror of a BGRA1555 frame. Sitting file directions 1 and 3 are stored unflipped.</summary>
    public static byte[] Flip(byte[] src, int w, int h) {
        if (src == null || w <= 0 || h <= 0 || src.Length < w * h * 2) return src;
        var dest = new byte[w * h * 2];
        for (var y = 0; y < h; y++) {
            for (var x = 0; x < w; x++) {
                var si = (y * w + (w - 1 - x)) * 2;
                var di = (y * w + x) * 2;
                dest[di] = src[si];
                dest[di + 1] = src[si + 1];
            }
        }
        return dest;
    }

    static int _sitStartY, _sitHeight, _sitWaistY, _sitKneesY, _sitFeetY;

    /// <summary>ClassicUO CalculateSitAnimation body branch. y is DrawInternal's sprite top.</summary>
    public static void BeginSit(int y, int frameHeight) {
        if (frameHeight == 0) frameHeight = 61;
        _sitStartY = y;
        _sitHeight = frameHeight;
        _sitWaistY = (int)(frameHeight * 0.35f) + _sitStartY;
        _sitKneesY = (int)(frameHeight * 0.60f) + _sitStartY;
        _sitFeetY = (int)(frameHeight * 0.94f) + _sitStartY;
    }

    /// <summary>
    /// ClassicUO DrawCharacterSitted. Three sections, +/- 8 pixel shift, flip, and UV height scale modValue.
    /// GameX TryBodyFrame already flips directions 5-7. Sitting loads file directions 1 or 3 unflipped, then this raster applies ClassicUO IsFlipped.
    /// </summary>
    public static bool SitRaster(byte[] src, int w, int h, bool flip, bool body, out byte[] dest, out int dw, out int dh, out int ox, out int oy, int drawY = 0) {
        dest = null;
        dw = dh = ox = oy = 0;
        if (src == null || w <= 0 || h <= 0 || src.Length < w * h * 2) return false;
        float modX = 0.35f, modY = 0.60f, modZ = 0.94f;
        if (!body) SitMods(drawY, h, out modX, out modY, out modZ);
        var h03 = h * modX;
        var h06 = h * modY;
        var h09 = h * modZ;
        var sitOff = flip ? -8f : 8f;
        var minX = (int)Math.Floor(Math.Min(0f, sitOff));
        var maxX = (int)Math.Ceiling(Math.Max(w, w + sitOff));
        var minY = 0;
        var maxY = (int)Math.Ceiling(Math.Max(h09, Math.Max(h06, h03)));
        if (maxY < h) maxY = h;
        dw = maxX - minX;
        dh = maxY - minY;
        if (dw <= 0 || dh <= 0) return false;
        dest = new byte[dw * dh * 2];
        ox = minX;
        oy = minY;
        if (modX != 0f) SitSection(src, w, h, dest, dw, dh, minX, minY, flip, modX, sitOff, 0f, w + sitOff, 0f, sitOff, h03, w + sitOff, h03, 0f);
        if (modY != 0f) SitSection(src, w, h, dest, dw, dh, minX, minY, flip, modY, sitOff, h03, w + sitOff, h03, 0f, h06, w, h06, h03);
        if (modZ != 0f) SitSection(src, w, h, dest, dw, dh, minX, minY, flip, modZ, 0f, h06, w, h06, 0f, h09, w, h09, h06);
        return true;
    }

    // ClassicUO CalculateSitAnimation equipment branch. y is this layer's DrawInternal top. The body call already stored the waist rows.
    static void SitMods(int y, int frameHeight, out float modX, out float modY, out float modZ) {
        modX = 0.35f;
        modY = 0.60f;
        modZ = 0.94f;
        var itemsEndY = y + frameHeight;
        if (y >= _sitWaistY) modX = 0f;
        else if (itemsEndY <= _sitWaistY) modX = 1f;
        else {
            modX = (_sitWaistY - y) / (float)frameHeight;
            if (modX < 0f) modX = 0f;
        }
        if (_sitWaistY >= itemsEndY || y >= _sitKneesY) modY = 0f;
        else if (_sitWaistY <= y && itemsEndY <= _sitKneesY) modY = 1f;
        else {
            float mid;
            if (y >= _sitWaistY) mid = _sitKneesY - y;
            else if (itemsEndY <= _sitKneesY) mid = itemsEndY - _sitWaistY;
            else mid = _sitKneesY - _sitWaistY;
            modY = modX + mid / frameHeight;
            if (modY < 0f) modY = 0f;
        }
        if (itemsEndY <= _sitKneesY) modZ = 0f;
        else if (y >= _sitKneesY) modZ = 1f;
        else {
            modZ = modY + (itemsEndY - _sitKneesY) / (float)frameHeight;
            if (modZ < 0f) modZ = 0f;
        }
    }

    static void SitSection(byte[] src, int sw, int sh, byte[] dest, int dw, int dh, int minX, int minY, bool flip, float modValue,
        float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3, float uvYOffset) {
        var invH = 1f / sh;
        var sourceY = 0.5f * invH;
        var sourceH = (sh - 1f) * invH;
        sourceY += uvYOffset * invH;
        sourceH -= uvYOffset * invH;
        var top = Math.Min(y0, y1);
        var bot = Math.Max(y2, y3);
        var yStart = (int)Math.Floor(top);
        var yEnd = (int)Math.Ceiling(bot);
        for (var py = yStart; py < yEnd; py++) {
            var cy = py + 0.5f;
            if (cy < top || cy >= bot || bot <= top) continue;
            var t = (cy - top) / (bot - top);
            var left = x0 + (x2 - x0) * t;
            var right = x1 + (x3 - x1) * t;
            if (right < left) { var tmp = left; left = right; right = tmp; }
            var xStart = (int)Math.Floor(left);
            var xEnd = (int)Math.Ceiling(right);
            var v = sourceY + (sourceH * modValue) * t;
            var sy = (int)(v * sh);
            if (sy < 0) sy = 0;
            if (sy >= sh) sy = sh - 1;
            for (var px = xStart; px < xEnd; px++) {
                var cx = px + 0.5f;
                if (cx < left || cx >= right || right <= left) continue;
                var u = (cx - left) / (right - left);
                if (flip) u = 1f - u;
                var sx = (int)(u * sw);
                if (sx < 0) sx = 0;
                if (sx >= sw) sx = sw - 1;
                var si = (sy * sw + sx) * 2;
                var c = (ushort)(src[si] | (src[si + 1] << 8));
                if (c == 0) continue;
                var dx = px - minX;
                var dy = py - minY;
                if (dx < 0 || dy < 0 || dx >= dw || dy >= dh) continue;
                var di = (dy * dw + dx) * 2;
                dest[di] = (byte)c;
                dest[di + 1] = (byte)(c >> 8);
            }
        }
    }

    static bool PartialGraphic(ushort graphic) {
        var items = Tiles();
        return items != null && graphic < items.Length && items[graphic].IsPartialHue;
    }

    // Item.GetGraphicForAnimation for a mount. Ethereal ids return before the table. AnimID wins after it.
    static int MountBody(ushort graphic) {
        if (graphic == 0x3E9B || graphic == 0x3E9D) return 0x00C0;
        if (graphic == 0x3E9C) return 0x00BF;
        var body = (int)graphic;
        if (TryMount(graphic, out var row)) body = row.Anim;
        var anim = AnimId(graphic);
        if (anim != 0) body = anim;
        return body;
    }

    static int MountOff(ushort graphic) => TryMount(graphic, out var row) ? row.Off : 0;

    static bool TryMount(ushort graphic, out MountRow row) {
        for (var i = 0; i < MountRows.Length; i++)
            if (MountRows[i].Item == graphic) { row = MountRows[i]; return true; }
        row = default;
        return false;
    }

    static bool Human(int g) =>
        g >= 0x0190 && g <= 0x0193
        || g >= 0x00B7 && g <= 0x00BA
        || g >= 0x025D && g <= 0x0260
        || g == 0x029A || g == 0x029B || g == 0x02B6 || g == 0x02B7
        || g == 0x03DB || g == 0x03DF || g == 0x03E2
        || g == 0x02E8 || g == 0x02E9 || g == 0x04E5;

    // AddBody remaps ghost graphics to 666 and 667 before MobileArt.Draw. ClassicUO IsDead tests the unmapped graphic.
    static bool Dead(int g) => g == 0x0192 || g == 0x0193 || g >= 0x025F && g <= 0x0260 || g == 0x02B6 || g == 0x02B7 || g == 666 || g == 667;

    static bool Female(int g) => g == 0x0191 || g == 0x0193 || g == 0x025E || g == 0x029B;

    // MobileView.BuildInWorld uses IsFemale. 0x11 stores Female only when the stat block is present.
    static bool FemaleOf(uint serial, int body) {
        if (serial != 0 && UOLoginNet.TryStatus(serial, out var status) && status.HasStats) return status.Female;
        return Female(body);
    }

    // ClassicUO MobileView local isGargoyle. Ghost bodies, including the anim remap 666 and 667. Client 7.0 or newer.
    static bool GhostGargoyle(int g) {
        var v = UltimaOnline.Current?.Version ?? 0;
        return v >= ClientVersion.CV_7000 && (g == 666 || g == 667 || g == 0x02B7 || g == 0x02B6);
    }

    // ClassicUO Mobile.IsGargoyle. The living bodies. The || binds after &&, so 0x029B matches on any client.
    static bool LivingGargoyle(int g) {
        var v = UltimaOnline.Current?.Version ?? 0;
        return v >= ClientVersion.CV_7000 && g == 0x029A || g == 0x029B;
    }

    static int GargoyleFix(int graphic) {
        switch (graphic) {
            case 0x01D5: return 0x0156;
            case 0x03CA: return 0x0223;
            case 0x03D8: return 329;
            case 0x0372: return 330;
            case 0x0374: return 328;
            case 0x036F: return 327;
            case 0x036E: return 328;
            case 0x0426: return 0x042B;
            case 1529: return 1531;
            case 1530: return 1532;
            default: return graphic;
        }
    }

    static void Build(ushort[] gfx, bool alt, byte[] order) {
        uint arms = gfx[0x13];
        var armsAlt = arms < 0x3D0 ? arms == 0x3CF || arms == 0x210 || arms == 0x3B3 : arms == 0x3DD;
        byte[] table;
        if (armsAlt) table = T1;
        else {
            uint torso = gfx[0x0D];
            if (torso == 0x21A) table = T1;
            else if (torso - 0x399 < 5 && alt) table = T3;
            else table = T2;
        }
        Array.Copy(table, order, N);
        if (gfx[0x05] != 0 && gfx[0x04] == 0x398) MoveTo(order, 0x04, 0x05);
        uint pants = gfx[0x04];
        var skip = false;
        if (pants < 0x201) {
            if (pants == 0x200 || pants == 0x1EB || pants == 0x1FA) {
                var iShoes = IndexOf(order, 0x03);
                var iPants = IndexOf(order, 0x04);
                if (iShoes >= 0 && iPants >= 0 && iPants < iShoes) {
                    order[iShoes] = 0x04;
                    order[iPants] = 0x03;
                }
            }
        }
        else if (pants - 0x513u < 2) {
            if (gfx[0x03] != 0) MoveTo(order, 0x04, 0x03);
            skip = true;
        }
        if (!skip && gfx[0x03] != 0 && gfx[0x04] == 0x3E4) MoveTo(order, 0x04, 0x03);
        if (gfx[0x11] == 0x238) {
            MoveAfter(order, 0x11, 0x0C);
            if (gfx[0x16] != 0) {
                uint r = gfx[0x16];
                if (r == 0x4E8 || r == 0x4E9 || r == 0x4EA || r == 0x4EB || r == 0x5E2 || r == 0x5E3 || r == 0x5E4 || r == 0x5E5)
                    MoveTo(order, 0x16, 0x0A);
            }
        }
        uint cloak = gfx[0x14];
        if (cloak == 0x380 || cloak == 0x5F3) MoveAfter(order, 0x14, 0x16);
        uint helm = gfx[0x06];
        if (helm < 0x202) {
            uint neck = gfx[0x0A];
            if ((helm == 0x201 || helm == 0x1A9) && (neck == 0x1C8 || neck > 0x1D6 && neck < 0x1D9)) {
                MoveAfter(order, 0x0A, 0x06);
                return;
            }
        }
        else if (helm - 0x5E9u < 2 && gfx[0x16] != 0 && (uint)gfx[0x16] - 0x5E2u < 4)
            MoveTo(order, 0x16, 0x06);
    }

    static int Filter(byte[] order, byte[] dest) {
        var c = 0;
        for (var i = 0; i < N; i++) {
            var layer = order[i];
            if (layer == 0 || layer == 0x19 || layer == 0x15) continue;
            dest[c++] = layer;
        }
        return c;
    }

    // Facing, not the paperdoll cloak rule. North on top, southeast behind, otherwise just under the helmet.
    static int Cloak(byte[] layers, int count, byte dir) {
        var idx = -1;
        for (var i = 0; i < count; i++)
            if (layers[i] == 0x14) { idx = i; break; }
        if (idx < 0) return count;
        for (var i = idx; i < count - 1; i++) layers[i] = layers[i + 1];
        count--;
        int insert;
        if (dir == 0) insert = count;
        else if (dir == 3) insert = 0;
        else {
            insert = count;
            for (var i = 0; i < count; i++)
                if (layers[i] == 0x06) { insert = i; break; }
        }
        for (var i = count; i > insert; i--) layers[i] = layers[i - 1];
        layers[insert] = 0x14;
        return count + 1;
    }

    static int IndexOf(byte[] a, byte v) {
        for (var i = 0; i < N; i++)
            if (a[i] == v) return i;
        return -1;
    }

    static void MoveTo(byte[] a, byte A, byte B) {
        var i1 = IndexOf(a, A);
        if (i1 < 0) return;
        var i2 = IndexOf(a, B);
        if (i2 < 0 || i2 == i1) return;
        if (i2 < i1) { for (var k = i1; k > i2; k--) a[k] = a[k - 1]; a[i2] = A; }
        else { for (var k = i1; k < i2; k++) a[k] = a[k + 1]; a[i2] = A; }
    }

    static void MoveAfter(byte[] a, byte A, byte B) {
        var i1 = IndexOf(a, A);
        if (i1 < 0) return;
        var i2 = IndexOf(a, B);
        if (i2 < 0 || i2 == i1) return;
        if (i2 < i1) { for (var k = i1; k > i2 + 1; k--) a[k] = a[k - 1]; a[i2 + 1] = A; }
        else { for (var k = i1; k < i2; k++) a[k] = a[k + 1]; a[i2] = A; }
    }

    // MobileView.IsCovered. Robe graphics are the item id. Pants, skirt, and robe tests use AnimID.
    static bool Covered(List<UOEquipState> equip, byte layer, int body) {
        var robe = Find(equip, 0x16);
        var robeGfx = robe.Serial == 0 ? 0 : robe.Graphic;
        var robeAnim = robe.Serial == 0 ? 0 : AnimId(robe.Graphic);
        var open = robeGfx == 0x9985 || robeGfx == 0x9986 || robeGfx == 0xA2CA || robeGfx == 0xA2CB || robeGfx == 0xA412 || robeGfx == 0xB1DE;
        switch (layer) {
            case 0x03: return ShoesCovered(equip, robeAnim);
            case 0x04: return PantsCovered(equip, robe, robeAnim);
            case 0x11: {
                var tunic = Find(equip, 0x11);
                if (tunic.Serial != 0 && AnimId(tunic.Graphic) == 0x0238) return robe.Serial != 0 && !open;
                break;
            }
            case 0x0D: {
                if (robeGfx != 0 && !open) return true;
                var tunic = Find(equip, 0x11);
                if (tunic.Serial != 0 && tunic.Graphic != 0x1541 && tunic.Graphic != 0x1542) {
                    var torso = Find(equip, 0x0D);
                    if (torso.Serial != 0 && (torso.Graphic == 0x782A || torso.Graphic == 0x782B)) return true;
                }
                break;
            }
            case 0x13: return robeGfx != 0 && !open;
            case 0x0A: {
                if (robe.Serial == 0) return false;
                if (robeAnim == 0x5F2 || robeAnim == 0x5F5 || robeAnim >= 0x4E8 && robeAnim <= 0x4EB || robeAnim >= 0x5E2 && robeAnim <= 0x5E5)
                    return false;
                var neck = Find(equip, 0x0A);
                return neck.Serial != 0 && AnimId(neck.Graphic) == 0x5EC;
            }
            case 0x0E: {
                var bracelet = Find(equip, 0x0E);
                return bracelet.Serial != 0 && bracelet.Graphic == 0xB1C0 && Find(equip, 0x13).Serial != 0;
            }
            case 0x0B: {
                var helmet = Find(equip, 0x06);
                if (helmet.Serial != 0 && (uint)(helmet.Graphic - 0xA42B) < 2) return true;
                goto case 0x06;
            }
            case 0x06: return HeadCovered(robeGfx, body);
            case 0x17: {
                var skirt = Find(equip, 0x17);
                var skirtAnim = skirt.Serial == 0 ? 0 : AnimId(skirt.Graphic);
                if (skirtAnim != 0x1C7 && skirtAnim != 0x1E4) return false;
                var pantsAnim = AnimOf(Find(equip, 0x04));
                return pantsAnim == 0x1EB || pantsAnim == 0x1FA || pantsAnim == 0x200;
            }
        }
        return false;
    }

    static bool ShoesCovered(List<UOEquipState> equip, int robeAnim) {
        var pants = Find(equip, 0x04);
        var pantsAnim = AnimOf(pants);
        if (robeAnim != 0x504 && pantsAnim != 0x513 && pantsAnim != 0x514) {
            var pantsGfx = pants.Serial == 0 ? 0 : pants.Graphic;
            if (pantsGfx < 0xAEB2) {
                if (pantsGfx == 0xAEB1 || pantsGfx == 0x1411) return true;
                if (pantsGfx != 0xAEA2) return Find(equip, 0x18).Serial != 0;
            }
            else {
                if (pantsGfx == 0xAEC0) return true;
                if (pantsGfx != 0xAECF) return Find(equip, 0x18).Serial != 0;
            }
        }
        return true;
    }

    static bool PantsCovered(List<UOEquipState> equip, UOEquipState robe, int robeAnim) {
        if (Find(equip, 0x18).Serial != 0 || robeAnim == 0x504) return true;
        var pantsAnim = AnimOf(Find(equip, 0x04));
        if (pantsAnim != 0x1EB && pantsAnim != 0x1FA && pantsAnim != 0x200) return false;
        var skirt = Find(equip, 0x17);
        if (skirt.Serial != 0) {
            var skirtAnim = AnimId(skirt.Graphic);
            if (skirtAnim != 0x1C7 && skirtAnim != 0x1E4) return true;
        }
        if (robe.Serial == 0) return false;
        if (robeAnim < 0x4EC) {
            if (robeAnim > 0x4E7) return false;
            return robeAnim != 0x229;
        }
        return (uint)(robeAnim - 0x5E2) > 3;
    }

    static bool HeadCovered(int robeGfx, int body) {
        if (robeGfx < 0x4B9E) {
            if (robeGfx != 0x4B9D) {
                if (robeGfx < 0x2FBA) {
                    if (robeGfx != 0x2FB9) {
                        if (robeGfx > 0x2687) return false;
                        if (robeGfx < 0x2683 && (robeGfx < 0x204E || robeGfx > 0x204F)) return false;
                    }
                }
                else if (robeGfx != 0x3173) return false;
                return true;
            }
        }
        else if (robeGfx < 0xA0B0) {
            if (robeGfx < 0xA0AB && robeGfx != 0x7816) return false;
        }
        else if (robeGfx != 0xB2B7) return false;
        var garg = body == 0x029A || body == 0x029B || body == 0x02B6 || body == 0x02B7;
        return !garg;
    }

    static int AnimOf(UOEquipState item) => item.Serial == 0 ? 0 : AnimId(item.Graphic);

    static UOEquipState Find(List<UOEquipState> equip, byte layer) {
        for (var i = 0; i < equip.Count; i++)
            if (equip[i].Layer == layer) return equip[i];
        return default;
    }

    static int AnimId(ushort graphic) {
        var items = Tiles();
        if (items == null || graphic >= items.Length) return 0;
        return (ushort)items[graphic].AnimID;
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

    static int Conv(int body, int anim, int graphic) {
        var map = ConvMap(body);
        if (map != null && map.TryGetValue((ushort)anim, out var neu)) return neu;
        return graphic;
    }

    static Dictionary<ushort, ushort> ConvMap(int body) {
        LoadConv();
        if (_conv != null && _conv.TryGetValue(body, out var map)) return map;
        return null;
    }

    // Equipconv.def is not a static table. Columns are body, anim, new anim, gump, color.
    static void LoadConv() {
        if (_conv != null || _convMiss) return;
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return;
        _conv = new Dictionary<int, Dictionary<ushort, ushort>>();
        _convMiss = true;
        var path = Path.Combine(root, "Equipconv.def");
        if (!File.Exists(path)) return;
        try {
            foreach (var raw in File.ReadAllLines(path)) {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || !char.IsDigit(line[0])) continue;
                var hash = line.IndexOf('#');
                if (hash >= 0) line = line.Substring(0, hash).Trim();
                var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 5) continue;
                var who = Tok(parts[0]);
                var graphic = Tok(parts[1]);
                var neu = Tok(parts[2]);
                var gump = Tok(parts[3]);
                if (who < 0 || graphic < 0 || graphic > ushort.MaxValue || neu < 0 || neu > ushort.MaxValue) continue;
                if (gump > ushort.MaxValue) continue;
                if (!_conv.TryGetValue(who, out var map)) {
                    map = new Dictionary<ushort, ushort>();
                    _conv[who] = map;
                }
                map[(ushort)graphic] = (ushort)neu;
            }
        }
        catch { _conv.Clear(); }
    }

    static int Tok(string token) {
        if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return int.TryParse(token.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var h) ? h : -1;
        return int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : -1;
    }
}
