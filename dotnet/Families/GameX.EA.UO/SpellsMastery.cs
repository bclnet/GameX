// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Structs.UO;
using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO SpellsMastery, reduced to the mastery book's ability page.
/// GetActiveMasteryAbilities walks the book's property cliloc ids against the active-mastery table.
/// GetSpell returns the name, the spell id, GumpIconID, and the ClassicUO reagent list. Index 1 is Inspire, id 701, icon 0x945.
/// </summary>
public static class SpellsMastery {
    static readonly Dictionary<int, SpellDefinition> _spellsDict;

    // Property-list cliloc identifying the active mastery -> the abilities shown on the
    // book's right "Abilities" page, in display order (passive first when present).
    static readonly Dictionary<int, int[]> _activeMasteryAbilities = new() {
        { 0x1193CA, new[] { 1, 2 } },
        { 0x1193CB, new[] { 3, 4 } },
        { 0x1193C9, new[] { 5, 6 } },
        { 0x11A2BB, new[] { 15, 7, 8 } },
        { 0x11A2BC, new[] { 15, 9, 10 } },
        { 0x11A2BD, new[] { 15, 11, 12 } },
        { 0x11A2BE, new[] { 15, 13, 14 } },
        { 0x11A2BF, new[] { 18, 16, 17 } },
        { 0x11A2C0, new[] { 18, 19, 20 } },
        { 0x11A2C1, new[] { 18, 21, 22 } },
        { 0x11A2C2, new[] { 33, 25, 26 } },
        { 0x11A2C3, new[] { 33, 27, 28 } },
        { 0x11A2C4, new[] { 33, 29, 30 } },
        { 0x11A2C5, new[] { 33, 31, 32 } },
        { 0x11A2C6, new[] { 36, 34, 35 } },
        { 0x11A2C7, new[] { 39, 37, 38 } },
        { 0x11A2C8, new[] { 42, 40, 41 } },
        { 0x11A2C9, new[] { 45, 43, 44 } },
        { 0x11A2CA, new[] { 33, 23, 24 } },
    };

    static SpellsMastery() {
        _spellsDict = new Dictionary<int, SpellDefinition> {
            { 1, new SpellDefinition("Inspire", 701, 0x945) },
            { 2, new SpellDefinition("Invigorate", 702, 0x946) },
            { 3, new SpellDefinition("Resilience", 703, 0x947) },
            { 4, new SpellDefinition("Perseverance", 704, 0x948) },
            { 5, new SpellDefinition("Tribulation", 705, 0x949) },
            { 6, new SpellDefinition("Despair", 706, 0x94A) },
            { 7, new SpellDefinition("Death Ray", 707, 0x9B8B, Reagents.BlackPearl, Reagents.Bloodmoss, Reagents.SpidersSilk) },
            { 8, new SpellDefinition("Ethereal Burst", 708, 0x9B8C, Reagents.Bloodmoss, Reagents.Ginseng, Reagents.MandrakeRoot) },
            { 9, new SpellDefinition("Nether Blast", 709, 0x9B8D) },
            { 10, new SpellDefinition("Mystic Weapon", 710, 0x9B8E) },
            { 11, new SpellDefinition("Command Undead", 711, 0x9B8F, Reagents.DaemonBlood, Reagents.PigIron, Reagents.BatWing) },
            { 12, new SpellDefinition("Conduit", 712, 0x9B90, Reagents.NoxCrystal, Reagents.BatWing, Reagents.GraveDust) },
            { 13, new SpellDefinition("Mana Shield", 713, 0x9B91) },
            { 14, new SpellDefinition("Summon Reaper", 714, 0x9B92) },
            { 15, new SpellDefinition("Enchanted Summoning", 715, 0x9B93) },
            { 16, new SpellDefinition("Anticipate Hit", 716, 0x9B94) },
            { 17, new SpellDefinition("Warcry", 717, 0x9B95) },
            { 18, new SpellDefinition("Intuition", 718, 0x9B96) },
            { 19, new SpellDefinition("Rejuvenate", 719, 0x9B97) },
            { 20, new SpellDefinition("Holy Fist", 720, 0x9B98) },
            { 21, new SpellDefinition("Shadow", 721, 0x9B99) },
            { 22, new SpellDefinition("White Tiger Form", 722, 0x9B9A) },
            { 23, new SpellDefinition("Flaming Shot", 723, 0x9B9B) },
            { 24, new SpellDefinition("Playing The Odds", 724, 0x9B9C) },
            { 25, new SpellDefinition("Thrust", 725, 0x9B9D) },
            { 26, new SpellDefinition("Pierce", 726, 0x9B9E) },
            { 27, new SpellDefinition("Stagger", 727, 0x9B9F) },
            { 28, new SpellDefinition("Toughness", 728, 0x9BA0) },
            { 29, new SpellDefinition("Onslaught", 729, 0x9BA1) },
            { 30, new SpellDefinition("Focused Eye", 730, 0x9BA2) },
            { 31, new SpellDefinition("Elemental Fury", 731, 0x9BA3) },
            { 32, new SpellDefinition("Called Shot", 732, 0x9BA4) },
            { 33, new SpellDefinition("Warrior's Gifts", 733, 0x9BA5) },
            { 34, new SpellDefinition("Shield Bash", 734, 0x9BA6) },
            { 35, new SpellDefinition("Bodyguard", 735, 0x9BA7) },
            { 36, new SpellDefinition("Heighten Senses", 736, 0x9BA8) },
            { 37, new SpellDefinition("Tolerance", 737, 0x9BA9) },
            { 38, new SpellDefinition("Injected Strike", 738, 0x9BAA) },
            { 39, new SpellDefinition("Potency", 739, 0x9BAB) },
            { 40, new SpellDefinition("Rampage", 740, 0x9BAC) },
            { 41, new SpellDefinition("Fists of Fury", 741, 0x9BAD) },
            { 42, new SpellDefinition("Knockout", 742, 0x9BAE) },
            { 43, new SpellDefinition("Whispering", 743, 0x9BAF) },
            { 44, new SpellDefinition("Combat Training", 744, 0x9BB0) },
            { 45, new SpellDefinition("Boarding", 745, 0x9BB1) },
        };
    }

    public static int[] GetActiveMasteryAbilities(int[] propertyClilocs) {
        if (propertyClilocs != null) {
            for (var i = 0; i < propertyClilocs.Length; i++) {
                if (_activeMasteryAbilities.TryGetValue(propertyClilocs[i], out var ids)) return ids;
            }
        }
        return null;
    }

    public static SpellDefinition GetSpell(int spellIndex) {
        if (_spellsDict.TryGetValue(spellIndex, out var spell)) return spell;
        return SpellDefinition.EmptySpell;
    }
}
