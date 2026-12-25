// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO WorldTextManager. Damage text is a private nested object (text, hue, X, Y, time).
/// Draw places those lines and draws them. An empty damage list is removed after Update.
/// </summary>
public class WorldTextManager : TextRenderer {
    private const int DamageYMovingTime = 25;

    /// <summary>Not a public TextObject. X and Y are the overhead screen pixels.</summary>
    private sealed class TextObject {
        public string Text;
        public ushort Hue;
        public int X, Y, OffsetY, Width, Height;
        public long Time, SecondTime;
        public bool IsDestroyed;
    }

    private sealed class Overhead {
        public object Parent;
        public WorldTextManager Owner;
        // ClassicUO OverheadDamage keeps the World it was constructed with.
        public World World;
        public readonly Deque<TextObject> Messages = new();
        public int RectX, RectY;
        public bool IsEmpty => Messages.Count == 0;

        public void Add(int damage) {
            // ClassicUO EntityTextContainer.Add: Parent?.AddDamage, then the DPS suffix when the option is on.
            uint key = 0;
            if (Parent is Mobile live) key = live.Serial;
            else if (Parent is Item worn) key = worn.Serial;
            if (Parent != null) Owner.NoteDamage(key, damage);
            string text = damage.ToString();
            if (UOSettings.GetBool("ShowDPSWithDamageNumbers", true) && Parent != null)
                text += $" (DPS: {Owner.CurrentDPS(key)})";
            MeasureLine(text, 3, out int width, out int height);
            ushort hue = 0x0021;
            if (Parent is Mobile mobile && mobile.Serial == UOLoginNet.PlayerSerial) hue = 0x0034;
            Messages.AddToFront(new TextObject {
                Text = text,
                Hue = hue,
                Time = Time.Ticks + 1500,
                Width = width,
                Height = height,
            });
            if (Messages.Count > 10) Messages.RemoveFromBack().IsDestroyed = true;
        }

        public void Update() {
            for (int i = 0; i < Messages.Count; i++) {
                TextObject c = Messages[i];
                float delta = c.Time - Time.Ticks;
                if (c.SecondTime < Time.Ticks) {
                    c.OffsetY += 1;
                    c.SecondTime = Time.Ticks + DamageYMovingTime;
                }
                if (delta <= 0) {
                    c.IsDestroyed = true;
                    Messages.RemoveAt(i--);
                }
            }
        }

        /// <summary>ClassicUO OverheadDamage.Draw. Places each line and draws it with GumpArt.Sink.</summary>
        public void Draw(int originX, int originY) {
            if (Messages.Count == 0) return;
            int offY = 0;
            int px = 0, py = 0;
            if (Parent is Mobile m) {
                Place(m.X, m.Y, m.Z, out RectX, out RectY);
                // PaintGround origin is the gump minus the peek. HealthBarGump.Draw uses that same origin.
                px = RectX + originX;
                py = RectY + originY;
                // ClassicUO OverheadDamage.Draw adds Offset. BoatMovingManager.TryOffset is that slide.
                if (World != null && World.BoatMovingManager.TryOffset(m.Serial, out var box, out var boy, out var boz)) {
                    px += box;
                    py += boy - boz;
                }
                // ClassicUO Offset also holds the walk slide. PaintGround origin is already the gump minus the peek.
                var sox = 0;
                var soy = 0;
                var worldGump = UIManager.GetGump<WorldGump>();
                if (worldGump != null) worldGump.WalkSlide(m.Serial, m.Direction, m.X, m.Y, out sox, out soy);
                px += sox;
                py += soy;
                // ClassicUO OverheadDamage.Draw: flying gargoyle offY += 22, else not mounted offY = -22.
                var version = UltimaOnline.Current?.Version ?? default;
                var gargoyle = (version >= ClientVersion.CV_7000 && m.Body == 0x029A) || m.Body == 0x029B;
                var flying = version >= ClientVersion.CV_7000 && (UOLoginNet.MobileFlags(m.Serial) & 0x04) != 0;
                if (gargoyle && flying) offY += 22;
                else if (!WorldGump.Mounted(m.Serial)) offY = -22;
                // ClassicUO GetAnimationDimensions falls back to height ismounted ? 100 : 60 and centerY 0 when the frame is missing.
                var height = WorldGump.Mounted(m.Serial) ? 100 : 60;
                var centerY = 0;
                var assets = UltimaOnline.Current?.Assets;
                // ClassicUO GetAnimationDimensions uses direction 0, group 0. GetAnimDirection maps direction 0 to slot 3. HealthLinesManager percent text uses the same TryBodyFrame.
                if (assets != null && assets.TryBodyFrame(AnimGraphic(m.Body), 0, 3, 0, out _, out _, out var frameH, out _, out var frameCy) && frameH > 0) {
                    height = frameH;
                    centerY = frameCy;
                }
                px += 22;
                py -= height + centerY + 8;
            }
            else if (Parent is Item it) {
                Place(it.X, it.Y, it.Z, out RectX, out RectY);
                px = RectX + originX;
                py = RectY + originY;
                var assets = UltimaOnline.Current?.Assets;
                // ClassicUO Arts.GetArt adds 0x4000. Height >> 1 is artInfo.UV.Height >> 1.
                if (assets != null && assets.TryArtPixels(it.Graphic + 0x4000, out _, out _, out var artH)) {
                    px += 22;
                    py -= artH >> 1;
                    if (it.IsCorpse) offY = -22;
                }
            }
            var sink = GumpArt.Sink;
            foreach (TextObject item in Messages) {
                if (item.IsDestroyed || string.IsNullOrEmpty(item.Text)) continue;
                item.X = px - (item.Width >> 1);
                item.Y = py - offY - item.Height - item.OffsetY;
                sink?.DrawText(item.X, item.Y, item.Text, item.Hue, 3);
                offY += item.Height;
            }
        }
    }

    private readonly Dictionary<uint, Overhead> _damages = [];
    private readonly Dictionary<uint, AverageOverTime> _averages = [];
    private readonly List<(uint From, uint To)> _subst = [];
    private readonly List<uint> _toRemoveDamages = [];

    public WorldTextManager(World world) : base(world) { }

    public override void Update() {
        base.Update();
        UpdateDamageOverhead();
        if (_toRemoveDamages.Count > 0) {
            foreach (uint s in _toRemoveDamages) _damages.Remove(s);
            _toRemoveDamages.Clear();
        }
    }

    public override void Draw(int startX, int startY, float layerDepth, bool isGump = false) {
        base.Draw(startX, startY, layerDepth, isGump);
        foreach (KeyValuePair<uint, Overhead> overheadDamage in _damages) {
            object mob = Find(overheadDamage.Key);
            if (mob == null) {
                uint ser = overheadDamage.Key | 0x80000000;
                // ClassicUO CorpseManager.Exists(0, serial | 0x80000000), then GetCorpseObject.
                if (World != null && World.CorpseManager.Exists(0, ser)) {
                    uint corpseSerial = World.CorpseManager.GetCorpseObject(ser);
                    if (corpseSerial != 0 && World.Items.TryGetValue(corpseSerial, out object obj) && obj is Item item && !ReferenceEquals(item, overheadDamage.Value.Parent)) {
                        _subst.Add((overheadDamage.Key, item.Serial));
                        overheadDamage.Value.Parent = item;
                    }
                }
                else {
                    // ClassicUO GameObject.Destroy clears the damage average.
                    _averages.Remove(overheadDamage.Key);
                    continue;
                }
            }
            else overheadDamage.Value.Parent = mob;
            overheadDamage.Value.Draw(startX, startY);
        }
    }

    private void UpdateDamageOverhead() {
        if (_subst.Count != 0) {
            foreach ((uint From, uint To) tuple in _subst) {
                if (_damages.TryGetValue(tuple.From, out Overhead dmg)) {
                    _damages.Remove(tuple.From);
                    _damages[tuple.To] = dmg;
                    // ClassicUO Destroy already cleared the mobile average. The corpse starts its own.
                    _averages.Remove(tuple.From);
                }
            }
            _subst.Clear();
        }
        foreach (KeyValuePair<uint, Overhead> overheadDamage in _damages) {
            overheadDamage.Value.Update();
            if (overheadDamage.Value.IsEmpty) _toRemoveDamages.Add(overheadDamage.Key);
        }
    }

    public void AddDamage(uint obj, int dmg) {
        if (!_damages.TryGetValue(obj, out Overhead dm) || dm == null) {
            dm = new Overhead { Parent = Find(obj), Owner = this, World = World };
            _damages[obj] = dm;
        }
        else {
            // RefreshActors replaces Mobile every update. A corpse parent stays until the serial is found again.
            object found = Find(obj);
            if (found != null) dm.Parent = found;
            else if (dm.Parent is Item corpse && corpse.IsCorpse && World != null && World.Items.ContainsKey(corpse.Serial)) { }
            else dm.Parent = null;
            dm.Owner = this;
        }
        dm.Add(dmg);
    }

    /// <summary>ClassicUO GameObject.AddDamage. The average stays on the serial because RefreshActors replaces Mobile.</summary>
    void NoteDamage(uint serial, int damage) {
        if (!_averages.TryGetValue(serial, out AverageOverTime average) || average == null) {
            average = new AverageOverTime(TimeSpan.FromSeconds(15));
            _averages[serial] = average;
        }
        average.AddValue(Time.Ticks, damage);
    }

    /// <summary>ClassicUO GameObject.GetCurrentDPS.</summary>
    double CurrentDPS(uint serial) {
        if (!_averages.TryGetValue(serial, out AverageOverTime average) || average == null) return 0;
        return Math.Round(average.LastAveragePerSecond, 1);
    }

    public override void Clear() {
        if (_toRemoveDamages.Count > 0) {
            foreach (uint s in _toRemoveDamages) _damages.Remove(s);
            _toRemoveDamages.Clear();
        }
        _subst.Clear();
        _averages.Clear();
        base.Clear();
    }

    /// <summary>Nested Overhead cannot call protected Measure. This wrapper is on the derived class.</summary>
    private static void MeasureLine(string text, byte font, out int width, out int height) =>
        Measure(text, font, out width, out height);

    private object Find(uint serial) {
        if (World == null) return null;
        if (World.Mobiles.TryGetValue(serial, out object mobile)) return mobile;
        if (World.Items.TryGetValue(serial, out object item)) return item;
        return null;
    }

    /// <summary>HealthLinesManager.Place tile origin: ViewCenter plus player-relative dx/dy.</summary>
    private static void Place(int x, int y, int z, out int sx, out int sy) {
        WorldGump.ViewCenter(out var cx, out var cy);
        var dx = x - UOLoginNet.PlayerX;
        var dy = y - UOLoginNet.PlayerY;
        var dz = z - UOLoginNet.PlayerZ;
        sx = cx + (dx - dy) * 22 - 22;
        sy = cy + (dx + dy) * 22 - (dz << 2) - 22;
    }

    /// <summary>ClassicUO Mobile.GetGraphicForAnimation. Ghost bodies remap before the anim lookup.</summary>
    static int AnimGraphic(int body) {
        if (body == 0x0192 || body == 0x0193) return body - 2;
        if (body == 0x02B6) return 667;
        if (body == 0x02B7) return 666;
        return body;
    }
}
