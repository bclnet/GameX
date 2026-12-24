// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO InfoBarGump. Rows come from World.InfoBars, or the five CreateDefault rows when World is null.
/// HP, mana, and stamina read TryStatus. Weight and the other player rows read TryPlayerStats.
/// InfoBarHighlightType 0, and NameNotoriety, use GetVarHue. Any other type leaves data hue 0x0481.
/// Highlight type 1 draws two 2px warning lines in the meter hue. DrawRaw cannot take a hue, so the line pixel is baked from hues.mul.
/// BGRA1555 has no partial alpha, so the 0.7 black fill is an opaque dark pixel. Right-click does not close.
/// </summary>
public sealed class InfoBarGump : Gump {
    const int FillKey = 0x57200001;
    const ushort DataHue = 0x0481;

    // r = g = b = 4, opaque. Stand-in for AlphaBlendControl(0.7).
    static readonly byte[] Dark = { 0x84, 0x90 };

    readonly List<InfoBarControl> _infobarControls = new List<InfoBarControl>();
    long _refreshTime;

    public InfoBarGump(World world) : base(world, 0, 0) {
        CanMove = true;
        AcceptMouseInput = true;
        AcceptKeyboardInput = false;
        CanCloseWithRightClick = false;
        WantUpdateSize = false;
        X = 300;
        Y = 300;
        Width = 40;
        Height = 20;
        ResetItems();
    }

    /// <summary>ClassicUO ResetItems. Disposes the current rows and rebuilds from World.InfoBars.</summary>
    public void ResetItems() {
        for (var i = 0; i < _infobarControls.Count; i++)
            _infobarControls[i].Dispose();
        _infobarControls.Clear();
        List<InfoBarItem> infoBarItems;
        if (World?.InfoBars != null) infoBarItems = World.InfoBars.GetInfoBars();
        else {
            infoBarItems = new List<InfoBarItem> {
                new InfoBarItem("", InfoBarVars.NameNotoriety, 0x3D2),
                new InfoBarItem("Hits", InfoBarVars.HP, 0x1B6),
                new InfoBarItem("Mana", InfoBarVars.Mana, 0x1ED),
                new InfoBarItem("Stam", InfoBarVars.Stamina, 0x22E),
                new InfoBarItem("Weight", InfoBarVars.Weight, 0x3D2),
            };
        }
        for (var i = 0; i < infoBarItems.Count; i++) {
            var item = infoBarItems[i];
            var info = new InfoBarControl(this, item.label, item.var, item.hue);
            _infobarControls.Add(info);
            Add(info);
        }
    }

    /// <summary>One gump. A second call disposes it and does not add another. World may be null.</summary>
    public static void Toggle(World world) {
        var open = UIManager.GetGump<InfoBarGump>();
        if (open != null) {
            open.Dispose();
            return;
        }
        UIManager.Add(new InfoBarGump(world));
    }

    public override void Update() {
        if (IsDisposed) return;
        if (_refreshTime < Time.Ticks) {
            _refreshTime = (long)Time.Ticks + 125;
            var x = 5;
            for (var i = 0; i < _infobarControls.Count; i++) {
                var c = _infobarControls[i];
                c.X = x;
                x += c.Width + 5;
            }
        }
        base.Update();
        InfoBarControl last = null;
        for (var i = 0; i < _infobarControls.Count; i++)
            if (!_infobarControls[i].IsDisposed) last = _infobarControls[i];
        if (last != null) Width = last.X + last.Width;
        Height = 20;
    }

    public override bool Draw(int x, int y) {
        if (IsDisposed || !IsVisible) return false;
        if (Width > 0 && Height > 0)
            GumpArt.Sink?.DrawRaw(FillKey, x, y, Width, Height, Dark, 1, 1);
        return base.Draw(x, y);
    }

    static ushort MeterHue(int cur, int max) {
        var percent = cur / (float)max;
        if (percent <= 0.25f) return 0x0021;
        if (percent <= 0.5f) return 0x0030;
        if (percent <= 0.75f) return 0x0035;
        return DataHue;
    }

    static ushort WeightHue(int cur, int max) {
        var percent = cur / (float)max;
        if (percent >= 1f) return 0x0021;
        if (percent >= 0.75f) return 0x0030;
        if (percent >= 0.5f) return 0x0035;
        return DataHue;
    }

    /// <summary>ClassicUO InfoBarControl. Data refreshes every 125 ms.</summary>
    sealed class InfoBarControl : Control {
        readonly Label _data;
        readonly Label _label;
        ushort _warningLinesHue;
        long _refreshTime;

        public InfoBarControl(InfoBarGump gump, string label, InfoBarVars var, ushort hue) {
            AcceptMouseInput = false;
            WantUpdateSize = false;
            CanMove = false;
            Height = 20;
            _label = new Label(label ?? "", true, hue, 1) { Height = 20 };
            Var = var;
            _data = new Label("", true, DataHue, 1) { Height = 20, X = _label.Width };
            Add(_label);
            Add(_data);
            Width = _data.X + _data.Width;
        }

        public InfoBarVars Var { get; }

        public override void Update() {
            if (IsDisposed) return;
            if (_refreshTime < Time.Ticks) {
                _refreshTime = (long)Time.Ticks + 125;
                _data.Text = GetVarData(Var);
                var highlight = UOSettings.GetInt("InfoBarHighlightType", 0);
                if (highlight == 0 || Var == InfoBarVars.NameNotoriety)
                    _data.Hue = GetVarHue(Var);
                else {
                    _data.Hue = DataHue;
                    _warningLinesHue = GetVarHue(Var);
                }
                _data.X = _label.Width;
                _data.Height = 20;
                _label.Height = 20;
                Width = _data.X + _data.Width;
            }
            Height = 20;
            base.Update();
        }

        public override bool Draw(int x, int y) {
            if (IsDisposed || !IsVisible) return false;
            var drawn = base.Draw(x, y);
            var highlight = UOSettings.GetInt("InfoBarHighlightType", 0);
            if (Var != InfoBarVars.NameNotoriety && highlight == 1 && _warningLinesHue != DataHue && _data.Width > 0) {
                var px = LinePx(_warningLinesHue);
                var key = unchecked(0x57210000 + _warningLinesHue);
                var sink = GumpArt.Sink;
                sink?.DrawRaw(key, x + _data.X, y + _data.Y, _data.Width, 2, px, 1, 1);
                sink?.DrawRaw(key, x + _data.X, y + Height - 2, _data.Width, 2, px, 1, 1);
            }
            return drawn;
        }

        string GetVarData(InfoBarVars var) {
            switch (var) {
                case InfoBarVars.HP:
                    return UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var hp) ? $"{hp.Hits}/{hp.HitsMax}" : "";
                case InfoBarVars.Mana:
                    return UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var mana) ? $"{mana.Mana}/{mana.ManaMax}" : "";
                case InfoBarVars.Stamina:
                    return UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var stam) ? $"{stam.Stam}/{stam.StamMax}" : "";
                case InfoBarVars.Weight:
                    return UOLoginNet.TryPlayerStats(out var weight) ? $"{weight.Weight}/{weight.WeightMax}" : "";
                case InfoBarVars.Followers:
                    return UOLoginNet.TryPlayerStats(out var followers) ? $"{followers.Followers}/{followers.FollowersMax}" : "";
                case InfoBarVars.Gold:
                    return UOLoginNet.TryPlayerStats(out var gold) ? gold.Gold.ToString() : "";
                case InfoBarVars.Damage:
                    return UOLoginNet.TryPlayerStats(out var damage) ? $"{damage.DamageMin}-{damage.DamageMax}" : "";
                case InfoBarVars.Armor:
                    return UOLoginNet.TryPlayerStats(out var armor) ? armor.Physical.ToString() : "";
                case InfoBarVars.Luck:
                    return UOLoginNet.TryPlayerStats(out var luck) ? luck.Luck.ToString() : "";
                case InfoBarVars.FireResist:
                    return UOLoginNet.TryPlayerStats(out var fire) ? fire.Fire.ToString() : "";
                case InfoBarVars.ColdResist:
                    return UOLoginNet.TryPlayerStats(out var cold) ? cold.Cold.ToString() : "";
                case InfoBarVars.PoisonResist:
                    return UOLoginNet.TryPlayerStats(out var poison) ? poison.Poison.ToString() : "";
                case InfoBarVars.EnergyResist:
                    return UOLoginNet.TryPlayerStats(out var energy) ? energy.Energy.ToString() : "";
                case InfoBarVars.LowerReagentCost:
                    return UOLoginNet.TryPlayerStats(out var reagent) ? reagent.LowerReagent.ToString() : "";
                case InfoBarVars.SpellDamageInc:
                    return UOLoginNet.TryPlayerStats(out var spell) ? spell.SpellDamage.ToString() : "";
                case InfoBarVars.FasterCasting:
                    return UOLoginNet.TryPlayerStats(out var cast) ? cast.FasterCast.ToString() : "";
                case InfoBarVars.FasterCastRecovery:
                    return UOLoginNet.TryPlayerStats(out var recover) ? recover.FasterRecovery.ToString() : "";
                case InfoBarVars.HitChanceInc:
                    return UOLoginNet.TryPlayerStats(out var hit) ? hit.HitChance.ToString() : "";
                case InfoBarVars.DefenseChanceInc:
                    return UOLoginNet.TryPlayerStats(out var defense) ? defense.Defense.ToString() : "";
                case InfoBarVars.LowerManaCost:
                    return UOLoginNet.TryPlayerStats(out var lowerMana) ? lowerMana.LowerMana.ToString() : "";
                case InfoBarVars.DamageChanceInc:
                    return UOLoginNet.TryPlayerStats(out var damageInc) ? damageInc.DamageInc.ToString() : "";
                case InfoBarVars.SwingSpeedInc:
                    return UOLoginNet.TryPlayerStats(out var swing) ? swing.Swing.ToString() : "";
                case InfoBarVars.StatsCap:
                    return UOLoginNet.TryPlayerStats(out var cap) ? cap.StatsCap.ToString() : "";
                case InfoBarVars.NameNotoriety:
                    if (UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var named) && !string.IsNullOrEmpty(named.Name))
                        return named.Name;
                    return UOLoginNet.NameOf(UOLoginNet.PlayerSerial) ?? "";
                case InfoBarVars.TithingPoints:
                    return UOLoginNet.TryPlayerStats(out var tithing) ? tithing.Tithing.ToString() : "";
                default: return "";
            }
        }

        ushort GetVarHue(InfoBarVars var) {
            switch (var) {
                case InfoBarVars.HP:
                    return UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var hp) ? MeterHue(hp.Hits, hp.HitsMax) : DataHue;
                case InfoBarVars.Mana:
                    return UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var mana) ? MeterHue(mana.Mana, mana.ManaMax) : DataHue;
                case InfoBarVars.Stamina:
                    return UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var stam) ? MeterHue(stam.Stam, stam.StamMax) : DataHue;
                case InfoBarVars.Weight:
                    return UOLoginNet.TryPlayerStats(out var weight) ? WeightHue(weight.Weight, weight.WeightMax) : DataHue;
                case InfoBarVars.NameNotoriety:
                    return Notoriety.GetHue((NotorietyFlag)UOLoginNet.Notoriety);
                default: return DataHue;
            }
        }

        static byte[] LinePx(ushort hue) {
            ushort c;
            var index = hue & 0x3FFF;
            if (index != 0) index--;
            if (index != 0 && UltimaOnline.Current != null && UltimaOnline.Current.TryHueRamp(index, out var ramp) && ramp != null && ramp.Length > 31)
                c = (ushort)(ramp[31] | 0x8000);
            else {
                var g = hue == 0 ? 31 : 31 * (hue & 31) / 31;
                c = (ushort)(0x8000 | (g << 10) | (g << 5) | g);
            }
            return new[] { (byte)c, (byte)(c >> 8) };
        }
    }
}
