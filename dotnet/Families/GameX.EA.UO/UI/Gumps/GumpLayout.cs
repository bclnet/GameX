// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO Profile.SaveGumps / ReadGumps. The file is Data/Client/gumps.xml next to the executable,
/// the same folder as userMarkers.usr and containers.txt. HealthBarGumpCustom restores when CustomBarsToggled is on.
/// SpellButton, SkillButton, and RacialButton restore from id/graphic attributes. PaperDoll, AbilityButton, Container, and TipNotice stay skipped.
/// </summary>
public static class GumpLayout {
    public static GumpType TypeOf(Gump gump) => gump switch {
        BuffGump => GumpType.Buff,
        CounterBarGump => GumpType.CounterBar,
        MobileHealthGump => GumpType.HealthBar,
        HealthBarGumpCustom => GumpType.HealthBar,
        InfoBarGump => GumpType.InfoBar,
        JournalGump => GumpType.Journal,
        ResizableJournal => GumpType.Journal,
        MacroButtonGump => GumpType.MacroButton,
        MiniMapGump => GumpType.MiniMap,
        PaperdollGump => GumpType.PaperDoll,
        StandardSkillsGump => GumpType.SkillMenu,
        SkillGumpAdvanced => GumpType.SkillMenu,
        SpellbookGump => GumpType.SpellBook,
        UseSpellButtonGump => GumpType.SpellButton,
        SkillButtonGump => GumpType.SkillButton,
        RacialAbilityButton => GumpType.RacialButton,
        WorldMapGump => GumpType.WorldMap,
        DebugGump => GumpType.Debug,
        NetworkStatsGump => GumpType.NetStats,
        NameOverHeadHandlerGump => GumpType.NameOverHeadHandler,
        TipNoticeGump => GumpType.TipNotice,
        UseAbilityButtonGump => GumpType.AbilityButton,
        _ => GumpType.None,
    };

    public static void Save(World world) {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "Client");
        if (!Directory.Exists(path)) Directory.CreateDirectory(path);
        path = Path.Combine(path, "gumps.xml");
        using var xml = new XmlTextWriter(path, System.Text.Encoding.UTF8) {
            Formatting = Formatting.Indented,
            IndentChar = '\t',
            Indentation = 1
        };
        xml.WriteStartDocument(true);
        xml.WriteStartElement("gumps");
        AnchorableGump.Anchors.Save(xml);
        for (var n = UIManager.Gumps.First; n != null; n = n.Next) {
            var gump = n.Value;
            if (gump == null || gump.IsDisposed) continue;
            if (TypeOf(gump) == GumpType.None) continue;
            if (gump is AnchorableGump anchored && AnchorableGump.Anchors[anchored] != null) continue;
            xml.WriteStartElement("gump");
            gump.Save(xml);
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        xml.WriteEndDocument();
    }

    public static void Load(World world) {
        if (world == null) return;
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "Client", "gumps.xml");
        if (!File.Exists(path)) return;
        var doc = new XmlDocument();
        try { doc.Load(path); }
        catch { return; }
        var root = doc["gumps"];
        if (root == null) return;
        foreach (XmlNode node in root.ChildNodes) {
            if (node is not XmlElement xml || xml.Name != "gump") continue;
            try {
                var type = (GumpType)int.Parse(xml.GetAttribute("type"));
                var x = int.Parse(xml.GetAttribute("x"));
                var y = int.Parse(xml.GetAttribute("y"));
                uint.TryParse(xml.GetAttribute("serial"), out var serial);
                Gump gump = type switch {
                    GumpType.Buff => new BuffGump(world),
                    GumpType.CounterBar => new CounterBarGump(world),
                    GumpType.HealthBar => UOSettings.GetBool("CustomBarsToggled", false)
                        ? serial != 0 ? new HealthBarGumpCustom(world, serial) : new HealthBarGumpCustom(world)
                        : serial != 0 ? new MobileHealthGump(world, serial) : null,
                    GumpType.InfoBar => new InfoBarGump(world),
                    GumpType.Journal => UOSettings.GetBool("UseAlternateJournal", false)
                        ? new ResizableJournal(world) : new JournalGump(world),
                    GumpType.MacroButton => new MacroButtonGump(world),
                    GumpType.MiniMap => new MiniMapGump(world),
                    GumpType.SkillMenu => UOSettings.GetBool("StandardSkillsGump", true)
                        ? new StandardSkillsGump(world) : new SkillGumpAdvanced(world),
                    GumpType.WorldMap => new WorldMapGump(world),
                    GumpType.Debug => new DebugGump(world, x, y),
                    GumpType.NetStats => new NetworkStatsGump(world, x, y),
                    GumpType.SpellBook => serial != 0 ? new SpellbookGump(serial) : null,
                    GumpType.SpellButton => int.TryParse(xml.GetAttribute("id"), out var spellId) && spellId != 0
                        ? new UseSpellButtonGump(world, spellId) : null,
                    GumpType.SkillButton => SkillButtonFrom(world, xml, x, y),
                    GumpType.RacialButton => ushort.TryParse(xml.GetAttribute("graphic"), out var graphic) && graphic != 0
                        ? new RacialAbilityButton(world, graphic) : null,
                    GumpType.NameOverHeadHandler => null,
                    _ => null,
                };
                if (type == GumpType.NameOverHeadHandler) {
                    NameOverHeadHandlerGump.SetLastPosition(x, y);
                    continue;
                }
                if (gump == null) continue;
                gump.LocalSerial = serial;
                gump.Restore(xml);
                gump.X = x;
                gump.Y = y;
                if (gump.LocalSerial != 0) UIManager.SavePosition(gump.LocalSerial, x, y);
                if (!gump.IsDisposed) UIManager.Add(gump);
            }
            catch { }
        }
    }

    static Gump SkillButtonFrom(World world, XmlElement xml, int x, int y) {
        if (!int.TryParse(xml.GetAttribute("id"), out var index) || index < 0) return null;
        var skills = new List<UOSkillState>();
        UOLoginNet.CopySkills(skills);
        var name = "skill " + index;
        for (var i = 0; i < skills.Count; i++) {
            if (skills[i].Id != index) continue;
            if (!string.IsNullOrEmpty(skills[i].Name)) name = skills[i].Name;
            break;
        }
        return new SkillButtonGump(world, index, name, x, y);
    }
}
