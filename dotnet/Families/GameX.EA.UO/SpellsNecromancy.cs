// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Structs.UO;
using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO SpellsNecromancy, reduced to the reagent list the book page draws.
/// GetSpell returns the name, the spell id, GumpIconID, and the ClassicUO reagent list. Index 1 is Animate Dead, id 101, icon 0x5000.
/// Power words, mana, and min skill stay out: GameX SpellDefinition does not store them.
/// </summary>
public static class SpellsNecromancy {
    static readonly Dictionary<int, SpellDefinition> _spellsDict;

    static SpellsNecromancy() {
        _spellsDict = new Dictionary<int, SpellDefinition> {
            { 1, new SpellDefinition("Animate Dead", 101, 0x5000, Reagents.DaemonBlood, Reagents.GraveDust) },
            { 2, new SpellDefinition("Blood Oath", 102, 0x5001, Reagents.DaemonBlood) },
            { 3, new SpellDefinition("Corpse Skin", 103, 0x5002, Reagents.BatWing, Reagents.GraveDust) },
            { 4, new SpellDefinition("Curse Weapon", 104, 0x5003, Reagents.PigIron) },
            { 5, new SpellDefinition("Evil Omen", 105, 0x5004, Reagents.BatWing, Reagents.NoxCrystal) },
            { 6, new SpellDefinition("Horrific Beast", 106, 0x5005, Reagents.BatWing, Reagents.DaemonBlood) },
            { 7, new SpellDefinition("Lich Form", 107, 0x5006, Reagents.DaemonBlood, Reagents.GraveDust, Reagents.NoxCrystal) },
            { 8, new SpellDefinition("Mind Rot", 108, 0x5007, Reagents.BatWing, Reagents.DaemonBlood, Reagents.PigIron) },
            { 9, new SpellDefinition("Pain Spike", 109, 0x5008, Reagents.GraveDust, Reagents.PigIron) },
            { 10, new SpellDefinition("Poison Strike", 110, 0x5009, Reagents.NoxCrystal) },
            { 11, new SpellDefinition("Strangle", 111, 0x500A, Reagents.DaemonBlood, Reagents.NoxCrystal) },
            { 12, new SpellDefinition("Summon Familiar", 112, 0x500B, Reagents.BatWing, Reagents.DaemonBlood, Reagents.GraveDust) },
            { 13, new SpellDefinition("Vampiric Embrace", 113, 0x500C, Reagents.BatWing, Reagents.NoxCrystal, Reagents.PigIron) },
            { 14, new SpellDefinition("Vengeful Spirit", 114, 0x500D, Reagents.BatWing, Reagents.GraveDust, Reagents.PigIron) },
            { 15, new SpellDefinition("Wither", 115, 0x500E, Reagents.GraveDust, Reagents.NoxCrystal, Reagents.PigIron) },
            { 16, new SpellDefinition("Wraith Form", 116, 0x500F, Reagents.NoxCrystal, Reagents.PigIron) },
            { 17, new SpellDefinition("Exorcism", 117, 0x5010, Reagents.NoxCrystal, Reagents.GraveDust) },
        };
    }

    public static SpellDefinition GetSpell(int spellIndex) {
        if (_spellsDict.TryGetValue(spellIndex, out var spell)) return spell;
        return SpellDefinition.EmptySpell;
    }
}
