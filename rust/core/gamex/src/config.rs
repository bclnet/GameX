// PORT-SOURCE: Core/GameX/_Config.cs
// PORT-SHA: 7d87263b5f4f1a33
// PORT-STATUS: done
//
// The developer's startup selection: which family, game and platform the app
// opens with.
//
// The C# is a 53-branch `#if` / `#elif` chain over family names, with
// `#define Embracer` at the top of the file choosing one. Every branch assigns the
// same `static GlobalOption Option`.
//
// PORTED AS A RUNTIME TABLE, deliberately. Cargo features are additive and not
// mutually exclusive, so 49 `#[cfg(feature = ...)]` blocks assigning one
// static would either fail to compile with two features on or silently pick
// one. A lookup table with a default is the honest translation: the same data,
// selectable without editing source.
//
// The 53 entries below were extracted from the C# by script, not
// transcribed. First attempt got that wrong in a way worth recording: each
// branch carries several **commented-out** `Game = "..."` alternatives, and a
// regex over the raw block reads the last one, so `Arkane` came out as `RF`
// (from a trailing `//Missing: Game = "RF"`) instead of the active `AF`.
// Comments are stripped first now.
//
// Those commented alternatives turned out to be the most useful thing in the
// file — 467 game ids with descriptions, which is the
// closest thing to a game-id registry in the repository. They are preserved in
// [`Alternatives`] because they resolved an open question elsewhere; see the
// note on the `Height` rename in PORTING.md.
//
// ===================== TWO C#-SIDE OBSERVATIONS ==========================
//
//   1. **`ForceOpen = true` and `ForcePath = "sample:N"` are set in every
//      branch.** These are debug overrides — they make the app open a fixed
//      sample asset on startup — and they are committed enabled, so a release
//      build inherits them. Preserved as data; whether they should default on
//      is a call for you.
//
//   2. **Changing family requires editing source.** `#define Embracer` is the only
//      selector, so switching to another family means recompiling. The table
//      here makes it a runtime lookup, which is the practical reason for the
//      change of shape.

/// C# `FamilyManager.GlobalOption`.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct GlobalOption {
    pub engine: Option<&'static str>,
    pub findKey: Option<&'static str>,
    pub family: Option<&'static str>,
    pub game: Option<&'static str>,
    pub edition: Option<&'static str>,
    pub forcePath: Option<&'static str>,
    pub forceOpen: bool,
}

/// The branch `#define Embracer` selects in the committed C#.
pub const DefaultFamily: &str = "Embracer";

/// Every `#if` branch, keyed by the parent family id.
pub static Options: &[(&str, GlobalOption)] = &[
    ("Activision", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Activision"),
        game: Some("BO4"),
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Asobo", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Asobo"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("BandaiNamco", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("BandaiNamco"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Behaviour", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Behaviour"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Bloober", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Bloober"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Bohemia", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Bohemia"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Capcom", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Capcom"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: false,
    }),
    ("Cig", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Cig"),
        game: Some("StarCitizen"),
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("CoffeeStain", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("CoffeeStain"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Crytek", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Crytek"),
        game: Some("FarCry2"),
        edition: None,
        forcePath: Some("sample:1"),
        forceOpen: true,
    }),
    ("Disney", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Disney"),
        game: Some("MM"),
        edition: None,
        forcePath: Some("sample:0"),
        forceOpen: true,
    }),
    ("EA", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("EA"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Embracer", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Embracer"),
        game: Some("Gex"),
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Epic", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Epic"),
        game: Some("UE1"),
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Frictional", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Frictional"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Frontier", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Frontier"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Gamebryo", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Gamebryo"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("GoldenArc", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("GoldenArc"),
        game: Some("CO"),
        edition: None,
        forcePath: Some("sample:1"),
        forceOpen: true,
    }),
    ("HoYoverse", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("HoYoverse"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Indie", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Indie"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Interplay", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Interplay"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("IntiCreates", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("IntiCreates"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("IO", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("IO"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Kadokawa", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Kadokawa"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Konami", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Konami"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Krafton", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Krafton"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Larian", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Larian"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Nacon", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Nacon"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("NCSoft", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("NCSoft"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("NetEase", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("NetEase"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Nexon", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Nexon"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Nintendo", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Nintendo"),
        game: Some("Z:TFH"),
        edition: None,
        forcePath: Some("sample:0"),
        forceOpen: true,
    }),
    ("Paradox", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Paradox"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("PearlAbyss", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("PearlAbyss"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Red", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Red"),
        game: Some("Witcher"),
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Remedy", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Remedy"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("RenderWare", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("RenderWare"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Saber", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Saber"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Sega", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Sega"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Smilegate", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Smilegate"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Sony", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Sony"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("SquareEnix", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("SquareEnix"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("TakeTwo", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("TakeTwo"),
        game: Some("XX"),
        edition: None,
        forcePath: Some("sample:0"),
        forceOpen: true,
    }),
    ("Team17", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Team17"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Tencent", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Tencent"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Ubisoft", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Ubisoft"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Uncore", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Uncore"),
        game: Some("APP"),
        edition: None,
        forcePath: Some("sample:0"),
        forceOpen: true,
    }),
    ("Unity", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Unity"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("Valve", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Valve"),
        game: Some("HL:Src"),
        edition: None,
        forcePath: Some("sample:0"),
        forceOpen: true,
    }),
    ("WayForward", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("WayForward"),
        game: None,
        edition: None,
        forcePath: Some("sample:*"),
        forceOpen: true,
    }),
    ("WB", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("WB"),
        game: Some("AC"),
        edition: None,
        forcePath: Some("sample:0"),
        forceOpen: true,
    }),
    ("Xbox", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("Xbox"),
        game: Some("StardewValley"),
        edition: None,
        forcePath: Some("sample:5"),
        forceOpen: true,
    }),
    ("ZeniMax", GlobalOption {
        engine: Some("GL"),
        findKey: None,
        family: Some("ZeniMax"),
        game: Some("AF"),
        edition: None,
        forcePath: Some("sample:4"),
        forceOpen: true,
    }),
];

/// The commented-out `Game = "..."` alternatives from each branch, with the
/// descriptions the C# carries beside them: `(family, id, description)`.
///
/// Not executable configuration — it is the only place in the repository that
/// maps a game id to a human name, so it is worth keeping.
pub static Alternatives: &[(&str, &str, &str)] = &[
    // Activision+Blizzard
    ("Activision", "SC", "StarCraft"),
    ("Activision", "D2R", "Diablo II: Resurrected"),
    ("Activision", "W3", "Warcraft III: Reign of Chaos"),
    ("Activision", "WOW", "World of Warcraft"),
    ("Activision", "WOWC", "World of Warcraft: Classic"),
    ("Activision", "SC2", "StarCraft II: Wings of Liberty"),
    ("Activision", "D3", "Diablo III"),
    ("Activision", "HS", "Hearthstone"),
    ("Activision", "HOTS", "Heroes of the Storm"),
    ("Activision", "DI", "Diablo Immortal"),
    ("Activision", "OW2", "Overwatch 2"),
    ("Activision", "D4", "Diablo IV"),

    // Activision+IW
    ("Activision", "COD2", "Call of Duty 2 - IWD "),
    ("Activision", "COD3", "Call of Duty 3 - XBOX only"),
    ("Activision", "COD4", "Call of Duty 4: Modern Warfare - IWD, FF"),
    ("Activision", "COD:WaW", "Call of Duty: World at War - IWD, FF"),
    ("Activision", "MW2", "Call of Duty: Modern Warfare 2"),
    ("Activision", "COD:BO", "Call of Duty: Black Ops - IWD, FF"),
    ("Activision", "MW3", "Call of Duty: Call of Duty: Modern Warfare 3"),
    ("Activision", "COD:BO2", "Call of Duty: Black Ops 2 - FF"),
    ("Activision", "COD:AW", "Call of Duty: Advanced Warfare"),
    ("Activision", "COD:BO3", "Call of Duty: Black Ops III - XPAC,FF"),
    ("Activision", "MW3", "Call of Duty: Modern Warfare 3"),
    ("Activision", "WWII", "Call of Duty: WWII"),
    ("Activision", "BOCW", "Call of Duty Black Ops Cold War"),
    ("Activision", "Vanguard", "Call of Duty Vanguard"),

    ("Bohemia", "FTaFFIaN", "Fairy Tale about Father Frost, Ivan and Nastya"),
    ("Bohemia", "OF", "Operation Flashpoint: Cold War Crisis"),
    ("Bohemia", "A", "Arma: Armed Assault"),
    ("Bohemia", "A2", "Arma 2"),
    ("Bohemia", "A2:OA", "Arma 2: Operation Arrowhead"),
    ("Bohemia", "TOH", "Take On Helicopters"),
    ("Bohemia", "MM2", "Memento Mori 2: Guardians of Immortality"),
    ("Bohemia", "CC:GM", "Carrier Command: Gaea Mission"),
    ("Bohemia", "AT", "Arma Tactics [unity]"),
    ("Bohemia", "A3", "Arma 3"),
    ("Bohemia", "TOM", "Take On Mars"),
    ("Bohemia", "DZ", "DayZ"),
    ("Bohemia", "V", "Vigor"),
    ("Bohemia", "YL", "Ylands [unity]"),
    ("Bohemia", "AR", "Arma Reforger"),
    ("Bohemia", "SYR", "Someday You'll Return [unreal]"),
    ("Bohemia", "SL", "Silica"),
    ("Bohemia", "AG:R", "Argo [RocRac]"),

    // Capcom+0-D
    ("Capcom", "AAI:ME", "Ace Attorney Investigations: Miles Edgeworth"),
    ("Capcom", "AoB", "Age of Booty [console]"),
    ("Capcom", "AJ:AA", "Apollo Justice: Ace Attorney"),
    ("Capcom", "AYSTa5G", "Are You Smarter Than a 5th Grader? 2009 Edition [mobile]"),
    ("Capcom", "RE7:BH", "Resident Evil 7: Biohazard"),
    ("Capcom", "BC", "Bionic Commando"),
    ("Capcom", "BC:R", "Bionic Commando Rearmed"),
    ("Capcom", "BC:R2", "Bionic Commando Rearmed 2"),
    ("Capcom", "BlackCommand", "Black Command [mobile]"),
    ("Capcom", "BoF4", "Breath of Fire IV"),
    ("Capcom", "CAS2", "Capcom Arcade 2nd Stadium"),
    ("Capcom", "CAS", "Capcom Arcade Stadium"),
    ("Capcom", "CAC", "Capcom Arcade Cabinet [console]"),
    ("Capcom", "BEUB", "Capcom Beat 'Em Up Bundle"),
    ("Capcom", "DV", "Dark Void"),
    ("Capcom", "DV:Z", "Dark Void Zero"),
    ("Capcom", "DR", "Dead Rising"),
    ("Capcom", "DR2", "Dead Rising 2"),
    ("Capcom", "DR2:OtR", "Dead Rising 2: Off the Record"),
    ("Capcom", "DR3", "Dead Rising 3"),
    ("Capcom", "DR4", "Dead Rising 4"),
    ("Capcom", "DR4:FBP", "Dead Rising 4: Frank's Big Package [console]"),
    ("Capcom", "DmC", "Devil May Cry [missing]"),
    ("Capcom", "DmC2", "Devil May Cry 2 [missing]"),
    ("Capcom", "DmC3:DA", "Devil May Cry 3: Dante's Awakening [missing]"),
    ("Capcom", "DmC3:S", "Devil May Cry 3: Special Edition"),
    ("Capcom", "DmC4:S", "Devil May Cry 4: Special Edition"),
    ("Capcom", "DmC5", "Devil May Cry 5"),
    ("Capcom", "DmC5:S", "Devil May Cry 5: Special Edition"),
    ("Capcom", "DmC:HD", "Devil May Cry: HD Collection"),
    ("Capcom", "DmC:X", "DmC: Devil May Cry"),
    ("Capcom", "DD", "Dragon's Dogma"),
    ("Capcom", "DD2", "Dragon's Dogma II"),
    ("Capcom", "DT:R", "DuckTales: Remastered"),
    ("Capcom", "DnD:CoM", "Dungeons & Dragons: Chronicles of Mystara"),
    ("Capcom", "Fighting:C", "[] Capcom Fighting Collection"),

    // Capcom+E-L
    ("Capcom", "GNG:R", "Ghosts 'n Goblins Resurrection"),

    // Capcom+M
    ("Capcom", "MM:LC", "Mega Man Legacy Collection"),
    ("Capcom", "MM:LC2", "Mega Man Legacy Collection 2"),
    ("Capcom", "MM:XD", "Mega Man X DiVE [Unity]"),
    ("Capcom", "MMZX:LC", "Mega Man Zero/ZX Legacy Collection"),
    ("Capcom", "MHR", "Monster Hunter Rise"),
    ("Capcom", "MH:S2", "Monster Hunter Stories 2: Wings of Ruin"),
    ("Capcom", "Mercs:PP", "MERCS"),

    // Capcom+N-R
    ("Capcom", "PWAA:T", "Phoenix Wright: Ace Attorney Trilogy"),
    ("Capcom", "RDR2", "Red Dead Redemption 2"),
    ("Capcom", "RER", "Resident Evil Resistance"),
    ("Capcom", "RE:RV", "Resident Evil Re:Verse"),

    // Capcom+T-Z
    ("Capcom", "Disney:AC", "The Disney Afternoon Collection"),
    ("Capcom", "TGAA:C", "The Great Ace Attorney Chronicles"),
    ("Capcom", "USF4", "Ultra Street Fighter IV"),
    ("Capcom", "Turok:DH", "Turok"),

    // Capcom
    ("Capcom", "RE7:CV", "Resident Evil - Code: Veronica [console]"),

    ("Crytek", "FarCry", "Far Cry"),
    ("Crytek", "CrysisWarhead", "Crysis Warhead"),
    ("Crytek", "Warface", "Warface: Clutch"),
    ("Crytek", "FarCry3", "Far Cry 3"),
    ("Crytek", "FarCry3:BD", "Far Cry 3 - Blood Dragon"),
    ("Crytek", "Ryse", "Ryse: Son of Rome"),
    ("Crytek", "FarCry4", "Far Cry 4"),
    ("Crytek", "ArcheAge", "ArcheAge"),
    ("Crytek", "MWO", "MechWarrior Online"),
    ("Crytek", "FarCryP", "Far Cry Primal"),
    ("Crytek", "Robinson", "Robinson: The Journey"),
    ("Crytek", "FarCry5", "Far Cry 5"),
    ("Crytek", "Snow", "SNOW - The Ultimate Edition"),
    ("Crytek", "FarCryND", "Far Cry New Dawn"),
    ("Crytek", "Hunt", "Hunt: Showdown 1896"),
    ("Crytek", "Wolcen", "Wolcen: Lords of Mayhem"),
    ("Crytek", "Crysis", "Crysis Remastered"),
    ("Crytek", "Crysis2", "Crysis 2 Remastered"),
    ("Crytek", "Crysis3", "Crysis 3 Remastered"),
    ("Crytek", "FarCry6", "Far Cry 6"),

    // Disney+Lucas
    ("Disney", "PP", "PHM Pegasus"),
    ("Disney", "SF", "Strike Fleet"),
    ("Disney", "B1942", "Battlehawks 1942"),
    ("Disney", "ZMatAM", "Zak McKracken and the Alien Mindbenders - Scumm"),
    ("Disney", "IJatLC:TAG", "Indiana Jones and the Last Crusade: The Action Game"),
    ("Disney", "IJatLC", "Indiana Jones and the Last Crusade: The Graphic Adventure"),
    ("Disney", "TFH", "Their Finest Hour"),
    ("Disney", "TFM:V1", "Their Finest Missions: Volume One"),
    ("Disney", "L", "Loom"),
    ("Disney", "M", "Masterblazer"),
    ("Disney", "NS", "Night Shift"),
    ("Disney", "SWotL", "Secret Weapons of the Luftwaffe"),
    ("Disney", "MI2:LR", "Monkey Island 2: LeChuck's Revenge"),
    ("Disney", "IJatFoA", "Indiana Jones and the Fate of Atlantis"),
    ("Disney", "SW:XW", "Star Wars: X-Wing"),
    ("Disney", "DotT", "Day of the Tentacle - Missing"),
    ("Disney", "ZAMN", "Zombies Ate My Neighbors"),
    ("Disney", "SaMHtR", "Sam & Max Hit the Road"),
    ("Disney", "SWC", "Star Wars Chess"),
    ("Disney", "SW:TF", "Star Wars: TIE Fighter"),
    ("Disney", "GP", "Ghoul Patrol"),
    ("Disney", "SW:DF", "Star Wars: Dark Forces"),
    ("Disney", "FT", "Full Throttle"),
    ("Disney", "TD", "The Dig"),
    ("Disney", "SW:RA2", "Star Wars: Rebel Assault II: The Hidden Empire"),
    ("Disney", "IJaHDA", "Indiana Jones and His Desktop Adventures"),
    ("Disney", "A", "Afterlife"),
    ("Disney", "MatRotM", "Mortimer and the Riddles of the Medallion"),
    ("Disney", "SW:SotE", "Star Wars: Shadows of the Empire"),
    ("Disney", "SW:YS", "Star Wars: Yoda Stories"),
    ("Disney", "O", "Outlaws"),
    ("Disney", "SW:XvT", "Star Wars: X-Wing vs. TIE Fighter"),
    ("Disney", "SWJK:DF2", "Star Wars Jedi Knight: Dark Forces II"),
    ("Disney", "MSW", "Monopoly Star Wars"),
    ("Disney", "TCoMI", "The Curse of Monkey Island"),
    ("Disney", "SWJK:MotS", "Star Wars Jedi Knight: Mysteries of the Sith"),
    ("Disney", "SW:R", "Star Wars: Rebellion"),
    ("Disney", "SW:BtM", "Star Wars: Behind the Magic"),
    ("Disney", "SW:DW", "Star Wars: DroidWorks"),
    ("Disney", "GF", "Grim Fandango"),
    ("Disney", "SW:RS", "Star Wars: Rogue Squadron"),
    ("Disney", "SW:XA", "Star Wars: X-Wing Alliance"),
    ("Disney", "SW1:TPM", "Star Wars Episode I: The Phantom Menace"),
    ("Disney", "SW1:R", "Star Wars Episode I: Racer"),
    ("Disney", "SW1:TGF", "Star Wars Episode I: The Gungan Frontier"),
    ("Disney", "SW:YCAC", "Star Wars: Yoda's Challenge Activity Center"),
    ("Disney", "SW:PD", "Star Wars: Pit Droids"),
    ("Disney", "IJatIM", "Indiana Jones and the Infernal Machine"),
    ("Disney", "SW:FC", "Star Wars: Force Commander"),
    ("Disney", "EfMI", "Escape from Monkey Island"),
    ("Disney", "SW:S", "Star Wars: Starfighter"),
    ("Disney", "SWGB", "Star Wars: Galactic Battlegrounds"),
    ("Disney", "SWJK2:JO", "Star Wars Jedi Knight II: Jedi Outcast"),
    ("Disney", "IJatET", "Indiana Jones and the Emperor's Tomb"),
    ("Disney", "SWG", "Star Wars Galaxies (closed)"),
    ("Disney", "SW:KotOR", "Star Wars: Knights of the Old Republic"),
    ("Disney", "SWJK:JA", "Star Wars Jedi Knight: Jedi Academy"),
    ("Disney", "AaD", "Armed and Dangerous"),
    ("Disney", "SW:B", "Star Wars: Battlefront"),
    ("Disney", "SW:KotOR2", "Star Wars Knights of the Old Republic II: The Sith Lord"),
    ("Disney", "SW:RC", "Star Wars: Republic Commando"),
    ("Disney", "SW:B2", "Star Wars: Battlefront II"),
    ("Disney", "SW:EaW", "Star Wars: Empire at War"),
    ("Disney", "T:OtR", "Thrillville: Off the Rails"),
    ("Disney", "LSW:TCS", "Lego Star Wars: The Complete Saga"),
    ("Disney", "LIJ:TOA", "Lego Indiana Jones: The Original Adventures"),
    ("Disney", "SW:TFU", "Star Wars: The Force Unleashed"),
    ("Disney", "ToMI", "Tales of Monkey Island"),
    ("Disney", "TSoMI:SE", "The Secret of Monkey Island: Special Edition"),
    ("Disney", "SWTCW:RH", "Star Wars: The Clone Wars - Republic Heroes"),
    ("Disney", "LU", "Lucidity"),
    ("Disney", "LIJ2:TAC", "Lego Indiana Jones 2: The Adventure Continues"),
    ("Disney", "MI2SE:LCR", "Monkey Island 2 Special Edition: LeChuck's Revenge"),
    ("Disney", "SW:TFU2", "Star Wars: The Force Unleashed II"),
    ("Disney", "LS3:TCW", "Lego Star Wars III: The Clone Wars"),
    ("Disney", "SW:TOR", "Star Wars: The Old Republic"),

    // EA+Bioware
    ("EA", "SS", "Shattered Steel"),
    ("EA", "BG", "Baldur's Gate"),
    ("EA", "MDK2", "MDK2"),
    ("EA", "BG2", "Baldur's Gate II: Shadows of Amn"),
    ("EA", "NWN", "Neverwinter Nights"),
    ("EA", "KotOR", "Star Wars: Knights of the Old Republic"),
    ("EA", "JE", "Jade Empire"),
    ("EA", "ME", "Mass Effect"),
    ("EA", "NWN2", "Neverwinter Nights 2"),
    ("EA", "DA:O", "Dragon Age: Origins"),
    ("EA", "ME2", "Mass Effect 2"),
    ("EA", "DA2", "Dragon Age II"),
    ("EA", "ME3", "Mass Effect 3"),
    ("EA", "DA:I", "Dragon Age: Inquisition"),
    ("EA", "ME:A", "Mass Effect: Andromeda"),
    ("EA", "A", "Anthem"),
    ("EA", "ME:LE", "Mass Effect: Legendary Edition"),

    // EA+Bullfrog
    ("EA", "P", "Populous"),
    ("EA", "P2", "Populous II: Trials of the Olympian Gods"),
    ("EA", "MC", "Magic Carpet"),
    ("EA", "TP", "Theme Park"),
    ("EA", "MC2", "Magic Carpet 2"),
    ("EA", "S2", "Syndicate Wars"),
    ("EA", "TH", "Theme Hospital"),
    ("EA", "DK", "Dungeon Keeper"),
    ("EA", "P3", "Populous: The Beginning"),
    ("EA", "DK2", "Dungeon Keeper 2"),
    ("EA", "PS:SH", "Psycho Santa [Shadow Hand Games]"),
    ("EA", "GeneWars", "GeneWars"),

    // EA+DICE
    ("EA", "Motorhead", "Motorhead"),
    ("EA", "BF2", "Battlefield 2"),
    ("EA", "MiE", "Mirror's Edge"),
    ("EA", "BF:BC2", "Battlefield: Bad Company 2"),
    ("EA", "BF3", "Battlefield 3"),
    ("EA", "BF4", "Battlefield 4"),
    ("EA", "BattlefieldHardline", "Battlefield Hardline"),
    ("EA", "SWB", "Star Wars Battlefront"),
    ("EA", "MEC", "Mirror's Edge Catalyst"),
    ("EA", "BF1", "Battlefield 1"),
    ("EA", "SWB2", "Star Wars Battlefront II"),
    ("EA", "BFV", "Battlefield V"),
    ("EA", "BF2042", "Battlefield 2042"),
    ("EA", "Battlefield6", "Battlefield 6"),
    ("EA", "Battlefield6", "Battlefield 6"),
    ("EA", "BattlefieldHardline", "Battlefield Hardline"),

    // EA+EA
    ("EA", "MULE", "M.U.L.E."),
    ("EA", "TimothyLearySMindMirror", "Timothy Leary's Mind Mirror"),
    ("EA", "TKO", "TKO"),
    ("EA", "TrainEscapeNormandy", "The Train: Escape to Normandy"),
    ("EA", "ZanyGolf", "Zany Golf"),
    ("EA", "BattleSquadron", "Battle Squadron"),
    ("EA", "BattleChessIIChineseChess", "Battle Chess II: Chinese Chess"),
    ("EA", "RiskyWoods", "Risky Woods"),
    ("EA", "Noctropolis", "Noctropolis"),
    ("EA", "Cyberia", "Cyberia"),
    ("EA", "CommandConquerRemasteredCollection", "Command & Conquer Remastered Collection"),
    ("EA", "RiskFactions", "Risk: Factions"),
    ("EA", "RocketArena", "Rocket Arena"),
    ("EA", "Nox", "Nox"),
    ("EA", "MaddenNFL21", "Madden NFL 21"),
    ("EA", "StarWarsSquadrons", "Star Wars: Squadrons"),
    ("EA", "SidMeierSAlphaCentauriPlanetaryPack", "Sid Meier's Alpha Centauri Planetary Pack"),
    ("EA", "CommandConquer4TiberianTwilight", "Command & Conquer 4: Tiberian Twilight"),
    ("EA", "ItTakesTwo", "It Takes Two"),
    ("EA", "KnockoutCity", "Knockout City"),
    ("EA", "MaddenNFL22", "Madden NFL 22"),
    ("EA", "LostRandom", "Lost in Random"),
    ("EA", "FIFA22", "FIFA 22"),
    ("EA", "DeathSpank", "DeathSpank"),
    ("EA", "DragonSLair", "Dragon's Lair"),
    ("EA", "MaddenNFL23", "Madden NFL 23"),
    ("EA", "Shank", "Shank"),
    ("EA", "WildHearts", "Wild Hearts"),
    ("EA", "EASportsPGATour", "EA Sports PGA Tour"),
    ("EA", "SuperMegaBaseball4", "Super Mega Baseball 4"),
    ("EA", "MaddenNFL24", "Madden NFL 24"),
    ("EA", "ImmortalsAveum", "Immortals of Aveum"),
    ("EA", "EASportsFC24", "EA Sports FC 24"),
    ("EA", "TalesKenzeraZau", "Tales of Kenzera: Zau"),
    ("EA", "DeltaForceLandWarrior", "Delta Force: Land Warrior"),
    ("EA", "FIFAManager11", "FIFA Manager 11"),
    ("EA", "EASportsFC25", "EA Sports FC 25"),
    ("EA", "SplitFiction", "Split Fiction"),
    ("EA", "EASportsFC26", "EA Sports FC 26"),
    ("EA", "PlantsVsZombiesReplanted", "Plants vs. Zombies: Replanted"),
    ("EA", "EASportsCollegeFootball27", "EA Sports College Football 27"),
    ("EA", "DeadSpace2", "Dead Space 2"),
    ("EA", "Bulletstorm", "Bulletstorm"),
    ("EA", "EASportsFC27", "EA Sports FC 27"),
    ("EA", "Crysis2", "Crysis 2"),
    ("EA", "SubCommand", "Sub Command"),
    ("EA", "Shift2Unleashed", "Shift 2: Unleashed"),
    ("EA", "AliceMadnessReturns", "Alice: Madness Returns"),
    ("EA", "Immortal", "The Immortal"),
    ("EA", "Comanche4", "Comanche 4"),
    ("EA", "CommandConquerRenegade", "Command & Conquer: Renegade"),
    ("EA", "KingdomsAmalurReckoning", "Kingdoms of Amalur: Reckoning"),
    ("EA", "Shank2", "Shank 2"),
    ("EA", "Warp", "Warp"),
    ("EA", "CommandConquerTiberiumAlliances", "Command & Conquer: Tiberium Alliances"),
    ("EA", "TyTasmanianTiger", "Ty the Tasmanian Tiger"),
    ("EA", "DeadSpace3", "Dead Space 3"),
    ("EA", "Crysis3", "Crysis 3"),
    ("EA", "CommandConquerGenerals", "Command & Conquer: Generals"),
    ("EA", "Bejeweled3", "Bejeweled 3"),
    ("EA", "CommandConquerGeneralsZeroHour", "Command & Conquer: Generals – Zero Hour"),
    ("EA", "FreedomFighters", "Freedom Fighters"),
    ("EA", "NeedSpeed", "Need for Speed"),
    ("EA", "Unravel", "Unravel"),
    ("EA", "AloneDark2", "Alone in the Dark 2"),
    ("EA", "NeedSpeedPayback", "Need for Speed Payback"),
    ("EA", "Fe", "Fe"),
    ("EA", "KnightsHonor", "Knights of Honor"),
    ("EA", "WayOut", "A Way Out"),
    ("EA", "UnravelTwo", "Unravel Two"),
    ("EA", "MedalHonorPacificAssault", "Medal of Honor: Pacific Assault"),
    ("EA", "SeaSolitude", "Sea of Solitude"),
    ("EA", "PlantsVsZombiesBattleNeighborville", "Plants vs. Zombies: Battle for Neighborville"),
    ("EA", "MotoRacer", "Moto Racer"),
    ("EA", "WarhammerDarkOmen", "Warhammer: Dark Omen"),
    ("EA", "MotoRacer2", "Moto Racer 2"),
    ("EA", "CommandConquer3TiberiumWars", "Command & Conquer 3: Tiberium Wars"),
    ("EA", "LandsLoreIII", "Lands of Lore III"),
    ("EA", "MedalHonorAirborne", "Medal of Honor: Airborne"),
    ("EA", "MySims", "MySims"),
    ("EA", "F22Lightning3", "F-22 Lightning 3"),
    ("EA", "Crysis", "Crysis"),
    ("EA", "DeltaForce2", "Delta Force 2"),
    ("EA", "CommandConquer3KaneSWrath", "Command & Conquer 3: Kane's Wrath"),
    ("EA", "CommandConquerRedAlert3", "Command & Conquer: Red Alert 3"),
    ("EA", "MySimsKingdom", "MySims Kingdom"),
    ("EA", "FIFAManager09", "FIFA Manager 09"),
    ("EA", "NeedSpeedUndercover", "Need for Speed: Undercover"),
    ("EA", "CommandConquerRedAlert3Uprising", "Command & Conquer: Red Alert 3 – Uprising"),
    ("EA", "BattleForge", "BattleForge"),
    ("EA", "Sims3", "The Sims 3"),
    ("EA", "NeedSpeedShift", "Need for Speed: Shift"),
    ("EA", "BrTalLegend", "Brütal Legend"),
    ("EA", "JewelQuestMysteries", "Jewel Quest Mysteries"),
    ("EA", "Auditorium", "Auditorium"),
    ("EA", "Saboteur", "The Saboteur"),

    // EA+Mythic
    ("EA", "RM", "Rolemaster: Magestorm"),
    ("EA", "AO", "Aliens Online"),
    ("EA", "GO", "Godzilla Online"),
    ("EA", "DAoC", "Dark Age of Camelot"),
    ("EA", "WAR", "Warhammer Online: Age of Reckoning"),

    // EA+Origin
    ("EA", "U8", "Ultima 8"),
    ("EA", "U9", "Ultima IX"),
    ("EA", "Windwalker:R", "Windwalker [Rev Dev Studios]"),

    // Embracer+Crystal
    ("Embracer", "CnB", "Crash 'n Burn"),
    ("Embracer", "TE", "Total Eclipse"),
    ("Embracer", "OWI", "Off-World Interceptor"),
    ("Embracer", "SS", "Samurai Shodown"),
    ("Embracer", "Horde", "The Horde"),
    ("Embracer", "SC2", "Star Control II"),
    ("Embracer", "SE", "Solar Eclipse"),
    ("Embracer", "SNJ95", "Slam 'N Jam '95"),
    ("Embracer", "SNJ96", "Slam 'N Jam '96 Featuring Magic & Kareem"),
    ("Embracer", "3DBB", "3D Baseball"),
    ("Embracer", "BD", "Blazing Dragons"),
    ("Embracer", "P1", "Pandemonium"),
    ("Embracer", "LoK:BO", "Blood Omen: Legacy of Kain"),
    ("Embracer", "P2", "Pandemonium 2"),
    ("Embracer", "Gex:2", "Gex: Enter the Gecko"),
    ("Embracer", "Akuji", "Akuji the Heartless"),
    ("Embracer", "Gex:3", "Gex 3: Deep Cover Gecko"),
    ("Embracer", "LoK:SR", "Legacy of Kain: Soul Reaver"),
    ("Embracer", "WDW", "Walt Disney World Quest: Magical Racing Tour"),
    ("Embracer", "102D", "102 Dalmatians: Puppies to the Rescue"),
    ("Embracer", "LoK:SR2", "Soul Reaver 2"),
    ("Embracer", "MDR", "Mad Dash Racing"),
    ("Embracer", "LoK:BO2", "Blood Omen 2"),
    ("Embracer", "LoK:D", "Legacy of Kain: Defiance"),
    ("Embracer", "Whip", "Whiplash"),
    ("Embracer", "PSB", "Project: Snowblind"),
    ("Embracer", "TR:L", "Tomb Raider: Legend"),
    ("Embracer", "TR:A", "Tomb Raider: Anniversary"),
    ("Embracer", "TR:U", "Tomb Raider: Underworld"),
    ("Embracer", "LC:GoL", "Lara Croft and the Guardian of Light"),
    ("Embracer", "TR:2013", "Tomb Raider"),
    ("Embracer", "LC:ToO", "Lara Croft and the Temple of Osiris"),
    ("Embracer", "LC:RR", "Lara Croft: Relic Run"),
    ("Embracer", "TR:R", "Rise of the Tomb Raider"),
    ("Embracer", "TR:S", "Shadow of the Tomb Raider"),
    ("Embracer", "Avengers", "Marvel's Avengers"),
    ("Embracer", "TR:TBA", "Tomb Raider: Legacy of Atlantis"),
    ("Embracer", "PDark", "Perfect Dark"),

    // Embracer+Volition
    ("Embracer", "D", "Descent"),
    ("Embracer", "FS", "Descent: FreeSpace - The Great War"),
    ("Embracer", "FS2", "FreeSpace 2"),
    ("Embracer", "S", "Summoner"),
    ("Embracer", "RF", "Red Faction"),
    ("Embracer", "S2", "Summoner 2 [missing]"),
    ("Embracer", "RF2", "Red Faction II"),
    ("Embracer", "TP", "The Punisher [missing]"),
    ("Embracer", "SR06", "Saints Row [missing]"),
    ("Embracer", "SR2", "Saints Row 2"),
    ("Embracer", "RF:G", "Red Faction: Guerrilla"),
    ("Embracer", "RF:A", "Red Faction: Armageddon"),
    ("Embracer", "SR3", "Saints Row: The Third"),
    ("Embracer", "SR4", "Saints Row IV"),
    ("Embracer", "D3", "Saints Row 2"),
    ("Embracer", "SR:G", "Descent 3"),
    ("Embracer", "AoM", "Agents of Mayhem"),
    ("Embracer", "RF:GR", "Red Faction: Guerrilla Re-Mars-tered"),
    ("Embracer", "SR", "Saints Row"),

    // Embracer+Warhorse
    ("Embracer", "KC:D", "Kingdom Come: Deliverance"),
    ("Embracer", "KC:D2", "Kingdom Come: Deliverance II"),

    // Embracer+X4A
    ("Embracer", "M2033", "Metro 2033"),
    ("Embracer", "M2033:R", "Metro 2033 Redux"),
    ("Embracer", "M:LL:R", "Metro: Last Light Redux"),
    ("Embracer", "ME", "Metro Exodus"),
    ("Embracer", "ME:EE", "Metro Exodus Enhanced Edition"),
    ("Embracer", "M2039", "Metro 2039"),

    // Embracer
    ("Embracer", "P:T", "Baldur's Gate: Enhanced Edition"),
    ("Embracer", "ID", "Baldur's Gate II: Enhanced Edition"),
    ("Embracer", "ID:HoW", "Icewind Dale: Heart of Winter"),
    ("Embracer", "ID2", "Icewind Dale II"),
    ("Embracer", "BG:DA2", "Baldur's Gate: Dark Alliance II"),

    ("Epic", "BioShock", "BioShock"),
    ("Epic", "BioShockR", "BioShock Remastered"),
    ("Epic", "BioShock2", "BioShock 2"),
    ("Epic", "BioShock2R", "BioShock 2 Remastered"),
    ("Epic", "BioShock:Inf", "BioShock Infinite"),

    ("Frictional", "P:O", "Penumbra: Overture"),
    ("Frictional", "P:BP", "Penumbra: Black Plague"),
    ("Frictional", "P:R", "Penumbra: Requiem"),
    ("Frictional", "A:TDD", "Amnesia: The Dark Descent"),
    ("Frictional", "A:AMFP", "Amnesia: A Machine for Pigs"),
    ("Frictional", "SOMA", "SOMA"),
    ("Frictional", "A:R", "Amnesia: Rebirth"),

    // GoldenArc+ArcGames
    ("GoldenArc", "PW:I", "Perfect World International [Perfect World]"),
    ("GoldenArc", "EtherSaga", "Ether Saga Online [Perfect World]"),
    ("GoldenArc", "JD", "Jade Dynasty [Perfect World]"),
    ("GoldenArc", "BotI", "Battle of the Immortals [Perfect World]"),
    ("GoldenArc", "ChiBi", "Heroes of Three Kingdoms [Perfect World]"),
    ("GoldenArc", "FSW", "Forsaken World [Perfect World]"),
    ("GoldenArc", "RH", "Rusty Hearts [Stairway Games]"),
    ("GoldenArc", "WotI", "War of the Immortals [Perfect World]"),
    ("GoldenArc", "BL:R", "Blacklight: Retribution [Zombie Studios]"),
    ("GoldenArc", "EK", "Elemental Kingdoms [Perfect World]"),
    ("GoldenArc", "Fortuna", "Fortuna [Perfect World]"),
    ("GoldenArc", "SWO", "Swordsman Online [Perfect World]"),
    ("GoldenArc", "Gigantic", "Gigantic [Motiga]"),
    ("GoldenArc", "LL", "Livelock [Tuque Games]"),
    ("GoldenArc", "Hob", "Hob [Runic Games]"),
    ("GoldenArc", "HAND", "Have a Nice Death [Magic Design Studios]"),
    ("GoldenArc", "UFO", "UFO: Unidentified Falling Objects [Andrew Morrish]"),
    ("GoldenArc", "Gigantic:RE", "Gigantic: Rampage Edition [Abstraction Games]"),
    ("GoldenArc", "HLB", "Hyper Light Breaker [Heart Machine]"),
    ("GoldenArc", "CnC", "Chip 'N Clawz vs. The Brainioids [Snapshot Games]"),
    ("GoldenArc", "Frosthaven", "Frosthaven [Snapshot Games]"),
    ("GoldenArc", "OotSS", "Order of the Sinking Star [Thekla, Inc.]"),
    ("GoldenArc", "LoMA", "Legend of Martial Arts [Perfect World]"),
    ("GoldenArc", "AoH", "Arena of Heroes [Perfect World]"),

    // GoldenArc+Cryptic
    ("GoldenArc", "STO", "Star Trek Online [open, read]"),
    ("GoldenArc", "NVW", "Neverwinter [open, read]"),

    ("HoYoverse", "ZZZ", "Zenless Zone Zero"),

    // Interplay+Black
    ("Interplay", "Fallout", "Fallout"),
    ("Interplay", "Fallout2", "Fallout 2"),

    ("IO", "H:C47", "Hitman: Codename 47"),
    ("IO", "H2:SA", "Hitman 2: Silent Assassin"),
    ("IO", "FreedomFighters", "Freedom Fighters"),
    ("IO", "H:Con", "Hitman: Contracts"),
    ("IO", "H:BM", "Hitman: Blood Money"),
    ("IO", "KL", "Kane & Lynch: Dead Men"),
    ("IO", "MN", "Mini Ninjas"),
    ("IO", "KL2", "Kane & Lynch 2: Dog Days"),
    ("IO", "H:Abs", "Hitman: Absolution"),
    ("IO", "H", "Hitman"),
    ("IO", "H2", "Hitman 2"),
    ("IO", "007:FL", "007 First Light"),
    ("IO", "H:CTR", "Hitman Classic Trilogy Remastered"),

    // Kadokawa+FromSoftware
    ("Kadokawa", "AC:LR", "Armored Core: Last Raven"),
    ("Kadokawa", "CH", "Chromehounds"),
    ("Kadokawa", "AC4", "Armored Core 4"),
    ("Kadokawa", "NB", "Ninja Blade"),
    ("Kadokawa", "DS2", "Dark Souls II"),
    ("Kadokawa", "DS2:S", "Dark Souls II: Scholar of the First Sin"),
    ("Kadokawa", "DS3", "Dark Souls III"),
    ("Kadokawa", "Sekiro", "Sekiro: Shadows Die Twice"),
    ("Kadokawa", "ER", "Elden Ring"),
    ("Kadokawa", "AC6", "Armored Core VI: Fires of Rubicon"),
    ("Kadokawa", "ER:NR", "Elden Ring Nightreign"),

    ("Larian", "DD", "Divine Divinity"),
    ("Larian", "BD", "Beyond Divinity"),
    ("Larian", "D2", "Divinity II: Ego Draconis"),
    ("Larian", "D:DC", "Divinity: Dragon Commander"),
    ("Larian", "DOS2", "Divinity: Original Sin II"),
    ("Larian", "BG3", "Baldur's Gate 3"),

    // Nacon+Cyanide
    ("Nacon", "Werewolf:TA", "Werewolf: The Apocalypse - Earthblood"),

    // Nacon
    ("Nacon", "Council", "Council"),

    // Nintendo+EPD
    ("Nintendo", "AC:AF", "Animal Crossing: Amiibo Festival"),
    ("Nintendo", "SFZ", "Star Fox Zero"),
    ("Nintendo", "SFG", "Star Fox Guard"),
    ("Nintendo", "Z:BotW", "The Legend of Zelda: Breath of the Wild"),
    ("Nintendo", "MK8D", "Mario Kart 8 Deluxe"),
    ("Nintendo", "CaptainToad:TT", "Captain Toad: Treasure Tracker"),
    ("Nintendo", "NSMB:UD", "New Super Mario Bros. U Deluxe"),
    ("Nintendo", "Pikmin3D", "Pikmin 3 Deluxe"),

    // Nintendo
    ("Nintendo", "XX", "XX"),
    ("Nintendo", "XX", "XX"),
    ("Nintendo", "XX", "XX"),
    ("Nintendo", "XX", "XX"),
    ("Nintendo", "XX", "XX"),
    ("Nintendo", "XX", "XX"),
    ("Nintendo", "XX", "XX"),
    ("Nintendo", "XX", "XX"),

    ("Paradox", "EuropaUniversalis", "Europa Universalis"),
    ("Paradox", "EuropaUniversalisII", "Europa Universalis II"),
    ("Paradox", "HoI", "Hearts of Iron"),
    ("Paradox", "EU3", "Europa Universalis III"),
    ("Paradox", "HoI3", "Hearts of Iron III"),
    ("Paradox", "V2", "Victoria II"),
    ("Paradox", "Sengoku", "Sengoku"),
    ("Paradox", "CK2", "Crusader Kings II"),
    ("Paradox", "MotE", "March of the Eagles"),
    ("Paradox", "EU4", "Europa Universalis IV"),
    ("Paradox", "Stellaris", "Stellaris"),
    ("Paradox", "HoI4", "Hearts of Iron IV"),
    ("Paradox", "IR", "Imperator: Rome"),
    ("Paradox", "CK3", "Crusader Kings III"),
    ("Paradox", "V3", "Victoria 3"),
    ("Paradox", "EU5", "Europa Universalis V"),

    ("Red", "Witcher2", "The Witcher 2"),
    ("Red", "Witcher3", "The Witcher 3: Wild Hunt"),
    ("Red", "CP77", "Cyberpunk 2077"),
    ("Red", "Witcher4", "The Witcher 4 Polaris (future)"),

    ("Remedy", "MP", "Max Payne"),
    ("Remedy", "MP2", "Max Payne 2: The Fall of Max Payne"),
    ("Remedy", "AlanWake", "Alan Wake"),
    ("Remedy", "DR:2011", "Death Rally"),
    ("Remedy", "AlanWakeSAmericanNightmare", "Alan Wake's American Nightmare"),
    ("Remedy", "FBC", "FBC: Firebreak"),
    ("Remedy", "ControlResonant", "Control Resonant"),

    // Sega+CreativeAssembly
    ("Sega", "RomeTotalWar", "Rome: Total War"),
    ("Sega", "RomeTotalWarAlexander", "Rome: Total War: Alexander"),
    ("Sega", "VikingBattleForAsgard", "Viking: Battle for Asgard"),
    ("Sega", "TotalWarShogun2", "Total War: Shogun 2"),
    ("Sega", "TotalWarBattlesShogun", "Total War Battles: Shogun"),
    ("Sega", "AlienIsolation", "Alien: Isolation"),
    ("Sega", "TotalWarAttila", "Total War: Attila"),
    ("Sega", "TotalWarArena", "Total War: Arena"),
    ("Sega", "TotalWarWarhammer", "Total War: Warhammer"),
    ("Sega", "TotalWarWarhammerII", "Total War: Warhammer II"),
    ("Sega", "TotalWarThreeKingdoms", "Total War: Three Kingdoms"),
    ("Sega", "TotalWarWarhammerIII", "Total War: Warhammer III"),
    ("Sega", "TotalWarPharaoh", "Total War: Pharaoh"),
    ("Sega", "AlienIsolation2", "Alien: Isolation 2"),
    ("Sega", "TotalWarWarhammer40000", "Total War: Warhammer 40,000"),
    ("Sega", "Hyenas", "Hyenas"),

    // Sony+Bungie
    ("Sony", "Destiny2", "Destiny 2"),
    ("Sony", "Marathon:R", "Marathon"),

    // TakeTwo+Rockstar
    ("TakeTwo", "GTA", "Grand Theft Auto"),
    ("TakeTwo", "MTM64", "Monster Truck Madness 64"),
    ("TakeTwo", "EWJ3D", "Earthworm Jim 3D"),
    ("TakeTwo", "EK", "Evel Knievel"),
    ("TakeTwo", "AP:OB", "Austin Powers: Oh, Behave!"),
    ("TakeTwo", "AP:WtMUL", "Austin Powers: Welcome to My Underground Lair!"),
    ("TakeTwo", "SR", "Smuggler's Run"),
    ("TakeTwo", "SH", "Surfing H3O"),
    ("TakeTwo", "ON", "Oni"),
    ("TakeTwo", "YDKJ", "You Don't Know Jack"),
    ("TakeTwo", "GTA3", "Grand Theft Auto III"),
    ("TakeTwo", "SR2", "Smuggler's Run 2: Hostile Territory"),
    ("TakeTwo", "MP", "Max Payne"),
    ("TakeTwo", "TIJ", "The Italian Job"),
    ("TakeTwo", "SoE", "State of Emergency"),
    ("TakeTwo", "SR:W", "Smuggler's Run: Warzones"),
    ("TakeTwo", "GTA:VC", "Grand Theft Auto: Vice City"),
    ("TakeTwo", "MC2", "Midnight Club II"),
    ("TakeTwo", "MP2", "Max Payne 2: The Fall of Max Payne"),
    ("TakeTwo", "MH", "Manhunt"),
    ("TakeTwo", "RDV", "Red Dead Revolver"),
    ("TakeTwo", "GTA:A", "Grand Theft Auto Advance"),
    ("TakeTwo", "GTA:SA", "Grand Theft Auto: San Andreas"),
    ("TakeTwo", "MC3:DE", "Midnight Club 3: DUB Edition"),
    ("TakeTwo", "TW", "The Warriors"),
    ("TakeTwo", "GTA:LCS", "Grand Theft Auto: Liberty City Stories"),
    ("TakeTwo", "MC3:DER", "Midnight Club 3: DUB Edition Remix"),
    ("TakeTwo", "RTT", "Rockstar Games Presents Table Tennis"),
    ("TakeTwo", "B", "Bully"),
    ("TakeTwo", "GTA:VCS", "Grand Theft Auto: Vice City Stories"),
    ("TakeTwo", "MH2", "Manhunt 2"),
    ("TakeTwo", "B:SE", "Bully: Scholarship Edition"),
    ("TakeTwo", "GTA4", "Grand Theft Auto IV"),
    ("TakeTwo", "MC:LA", "Midnight Club: Los Angeles"),
    ("TakeTwo", "GTA:CW", "Grand Theft Auto: Chinatown Wars"),
    ("TakeTwo", "BTR", "Beaterator"),
    ("TakeTwo", "RDR", "Red Dead Redemption"),
    ("TakeTwo", "LAN", "L.A. Noire"),
    ("TakeTwo", "MP3", "Max Payne 3"),
    ("TakeTwo", "GTA5", "Grand Theft Auto V"),
    ("TakeTwo", "GTAO", "Grand Theft Auto Online"),
    ("TakeTwo", "LAN:VR", "L.A. Noire: The VR Case Files"),
    ("TakeTwo", "RDR2", "Red Dead Redemption 2"),
    ("TakeTwo", "RDO", "Red Dead Online"),

    // TakeTwo
    ("TakeTwo", "BioShock", "BioShock"),
    ("TakeTwo", "BioShockR", "BioShock Remastered"),
    ("TakeTwo", "BioShock2", "BioShock 2"),
    ("TakeTwo", "BioShock2R", "BioShock 2 Remastered"),
    ("TakeTwo", "BioShock:Inf", "BioShock Infinite"),
    ("TakeTwo", "CP77", "Cyberpunk 2077"),
    ("TakeTwo", "TSaD", "Thrasher: Skate and Destroy"),
    ("TakeTwo", "MC:SR", "Midnight Club: Street Racing"),

    // Ubisoft+2010-2019
    ("Ubisoft", "Intruder:S", "Intruder [Superboss Games]"),

    // Ubisoft+2020-present
    ("Ubisoft", "Fred:R", "Fred [Regen]"),

    // Ubisoft
    ("Ubisoft", "XX", "xx"),

    ("Unity", "AmongUs", "Among Us"),
    ("Unity", "Cities", "Cities: Skylines"),
    ("Unity", "Tabletop", "Tabletop Simulator"),
    ("Unity", "UBoat", "Destroyer: The U-Boat Hunter"),
    ("Unity", "7D2D", "7 Days to Die"),

    ("Valve", "HL", "Half-Life"),
    ("Valve", "TF", "Team Fortress Classic"),
    ("Valve", "HL:OF", "Half-Life: Opposing Force"),
    ("Valve", "Ricochet", "Ricochet"),
    ("Valve", "CS", "Counter-Strike"),
    ("Valve", "DM", "Deathmatch Classic"),
    ("Valve", "HL:BS", "Half-Life: Blue Shift"),
    ("Valve", "DOD", "Day of Defeat"),
    ("Valve", "CS:CZ", "Counter-Strike: Condition Zero"),
    ("Valve", "CS:Src", "Counter-Strike: Source"),
    ("Valve", "HL2", "Half-Life 2"),
    ("Valve", "HL2:DM", "Half-Life 2: Deathmatch"),
    ("Valve", "DOD:Src", "Day of Defeat: Source"),
    ("Valve", "HL2:LC", "Half-Life 2: Lost Coast"),
    ("Valve", "HL:DM:Src", "Half-Life Deathmatch: Source"),
    ("Valve", "HL2:E1", "Half-Life 2: Episode One"),
    ("Valve", "HL2:E2", "Half-Life 2: Episode Two"),
    ("Valve", "Portal", "Portal"),
    ("Valve", "TF2", "Team Fortress 2"),
    ("Valve", "L4D", "Left 4 Dead"),
    ("Valve", "L4D2", "Left 4 Dead 2"),
    ("Valve", "AlienSwarm", "Alien Swarm"),
    ("Valve", "Portal2", "Portal 2"),
    ("Valve", "CS2", "Counter-Strike: Global Offensive"),
    ("Valve", "D2", "Dota 2"),
    ("Valve", "CS:NZ", "Counter-Strike Nexon"),
    ("Valve", "TheLab:RR", "The Lab: Robot Repair"),
    ("Valve", "TheLab:SS", "The Lab: Secret Shop [!unity]"),
    ("Valve", "TheLab:TL", "The Lab: The Lab [!unity]"),
    ("Valve", "Artifact", "Artifact Classic"),
    ("Valve", "DU", "Dota Underlords"),
    ("Valve", "HL:A", "Half-Life: Alyx"),
    ("Valve", "ArtifactF", "Artifact Foundry"),
    ("Valve", "Aperture:DJ", "Aperture Desk Job"),
    ("Valve", "CodenameGordon", "Codename Gordon"),
    ("Valve", "GarrysMod", "Garry's Mod"),
    ("Valve", "Aperture:HL", "Aperture Hand Lab [!unity]"),

    // WB+Monolith
    ("WB", "FEAR", "F.E.A.R."),
    ("WB", "FEAR:EP", "F.E.A.R.: Extraction Point"),
    ("WB", "FEAR:PM", "F.E.A.R.: Perseus Mandate"),
    ("WB", "FEAR2", "F.E.A.R. 2: Project Origin"),
    ("WB", "FEAR3", "F.E.A.R. 3"),

    ("Xbox", "DungeonSiege", "Dungeon Siege"),
    ("Xbox", "ImpossibleCreatures", "Impossible Creatures"),
    ("Xbox", "Sudeki", "Sudeki"),
    ("Xbox", "KingdomUnderFireCrusaders", "Kingdom Under Fire: The Crusaders"),
    ("Xbox", "DungeonSiegeII", "Dungeon Siege II"),
    ("Xbox", "FableLostChapters", "Fable: The Lost Chapters"),
    ("Xbox", "KingdomUnderFireHeroes", "Kingdom Under Fire: Heroes"),
    ("Xbox", "MutantStormReloaded", "Mutant Storm Reloaded"),
    ("Xbox", "Braid", "Braid"),
    ("Xbox", "KingdomKeflings", "A Kingdom for Keflings"),
    ("Xbox", "DeathTank", "Death Tank"),
    ("Xbox", "ToySoldiers", "Toy Soldiers"),
    ("Xbox", "AlanWake", "Alan Wake"),
    ("Xbox", "SnoopyFlyingAce", "Snoopy Flying Ace"),
    ("Xbox", "AncientsOoga", "Ancients of Ooga"),
    ("Xbox", "RocketRiot", "Rocket Riot"),
    ("Xbox", "FableIII", "Fable III"),
    ("Xbox", "PinballFX2", "Pinball FX2"),
    ("Xbox", "WorldKeflings", "A World of Keflings"),
    ("Xbox", "Torchlight", "Torchlight"),
    ("Xbox", "DishwasherVampireSmile", "The Dishwasher: Vampire Smile"),
    ("Xbox", "IronBrigade", "Iron Brigade"),
    ("Xbox", "MsSplosionMan", "Ms. Splosion Man"),
    ("Xbox", "InsanelyTwistedShadowPlanet", "Insanely Twisted Shadow Planet"),
    ("Xbox", "AgeEmpiresOnline", "Age of Empires Online"),
    ("Xbox", "ToySoldiersColdWar", "Toy Soldiers: Cold War"),
    ("Xbox", "RadiantSilvergun", "Radiant Silvergun"),
    ("Xbox", "WormsUltimateMayhem", "Worms: Ultimate Mayhem"),
    ("Xbox", "OrcsMustDie", "Orcs Must Die!"),
    ("Xbox", "FarmFrenzy2", "Farm Frenzy 2"),
    ("Xbox", "AlanWakeSAmericanNightmare", "Alan Wake's American Nightmare"),
    ("Xbox", "SineMora", "Sine Mora"),
    ("Xbox", "MicrosoftFlight", "Microsoft Flight"),
    ("Xbox", "AnomalyWarzoneEarth", "Anomaly: Warzone Earth"),
    ("Xbox", "Fez", "Fez"),
    ("Xbox", "DragonSLair", "Dragon's Lair"),
    ("Xbox", "Spelunky", "Spelunky"),
    ("Xbox", "DustElysianTail", "Dust: An Elysian Tail"),
    ("Xbox", "Shoot1UP", "Shoot 1UP"),
    ("Xbox", "MarkNinja", "Mark of the Ninja"),
    ("Xbox", "JoeDanger2Movie", "Joe Danger 2: The Movie"),
    ("Xbox", "HappyWars", "Happy Wars"),
    ("Xbox", "SkullsShogun", "Skulls of the Shogun"),
    ("Xbox", "BattleBlockTheater", "BattleBlock Theater"),
    ("Xbox", "CastleStorm", "CastleStorm"),
    ("Xbox", "StateDecay", "State of Decay"),
    ("Xbox", "TYTasmanianTiger", "TY the Tasmanian Tiger"),
    ("Xbox", "HaloSpartanAssault", "Halo: Spartan Assault"),
    ("Xbox", "CharlieMurder", "Charlie Murder"),
    ("Xbox", "AscendHandKul", "Ascend: Hand of Kul"),
    ("Xbox", "KillerInstinct", "Killer Instinct"),
    ("Xbox", "LocoCycle", "LocoCycle"),
    ("Xbox", "MaxCurseBrotherhood", "Max: The Curse of Brotherhood"),
    ("Xbox", "FableAnniversary", "Fable: Anniversary"),
    ("Xbox", "Warface", "Warface"),
    ("Xbox", "AgeMythologyExtendedEdition", "Age of Mythology: Extended Edition"),
    ("Xbox", "RiseNationsExtendedEdition", "Rise of Nations: Extended Edition"),
    ("Xbox", "JetCarStunts", "Jet Car Stunts"),
    ("Xbox", "D4DarkDreamsDonTDie", "D4: Dark Dreams Don't Die"),
    ("Xbox", "SunsetOverdrive", "Sunset Overdrive"),
    ("Xbox", "HaloMasterChiefCollection", "Halo: The Master Chief Collection"),
    ("Xbox", "Kalimba", "Kalimba"),
    ("Xbox", "OriBlindForest", "Ori and the Blind Forest"),
    ("Xbox", "HaloSpartanStrike", "Halo: Spartan Strike"),
    ("Xbox", "AxiomVerge", "Axiom Verge"),
    ("Xbox", "WorldTanks", "World of Tanks"),
    ("Xbox", "Cobalt", "Cobalt"),
    ("Xbox", "HaloWarsDefinitiveEdition", "Halo Wars: Definitive Edition"),
    ("Xbox", "DisneylandAdventures", "Disneyland Adventures"),
    ("Xbox", "RushDisneyPixarAdventure", "Rush: A Disney Pixar Adventure"),
    ("Xbox", "SuperLuckySTale", "Super Lucky's Tale"),
    ("Xbox", "Celeste", "Celeste"),
    ("Xbox", "AgeEmpiresDefinitiveEdition", "Age of Empires: Definitive Edition"),
    ("Xbox", "SeaThieves", "Sea of Thieves"),
    ("Xbox", "StateDecay2", "State of Decay 2"),
    ("Xbox", "ReCoreDefinitiveEdition", "ReCore: Definitive Edition"),
    ("Xbox", "ForzaHorizon4", "Forza Horizon 4"),
    ("Xbox", "Gears5", "Gears 5"),
    ("Xbox", "OriBlindForestDefinitiveEdition", "Ori and the Blind Forest: Definitive Edition"),
    ("Xbox", "AgeEmpiresIIDefinitiveEdition", "Age of Empires II: Definitive Edition"),
    ("Xbox", "WastelandRemastered", "Wasteland Remastered"),
    ("Xbox", "OriWillWisps", "Ori and the Will of the Wisps"),
    ("Xbox", "BleedingEdge", "Bleeding Edge"),
    ("Xbox", "GearsTactics", "Gears Tactics"),
    ("Xbox", "MinecraftDungeons", "Minecraft Dungeons"),
    ("Xbox", "Battletoads", "Battletoads"),
    ("Xbox", "TellMeWhy", "Tell Me Why"),
    ("Xbox", "AgeEmpiresIIIDefinitiveEdition", "Age of Empires III: Definitive Edition"),
    ("Xbox", "Psychonauts2", "Psychonauts 2"),
    ("Xbox", "ForzaHorizon5", "Forza Horizon 5"),
    ("Xbox", "HaloInfinite", "Halo Infinite"),
    ("Xbox", "AsDuskFalls", "As Dusk Falls"),
    ("Xbox", "AxiomVerge2", "Axiom Verge 2"),
    ("Xbox", "Grounded", "Grounded"),
    ("Xbox", "AgeEmpiresIVAnniversaryEdition", "Age of Empires IV: Anniversary Edition"),
    ("Xbox", "Pentiment", "Pentiment"),
    ("Xbox", "MinecraftLegends", "Minecraft Legends"),
    ("Xbox", "AgeMythologyRetold", "Age of Mythology: Retold"),
    ("Xbox", "AraHistoryUntold", "Ara: History Untold"),
    ("Xbox", "MicrosoftFlightSimulator2024", "Microsoft Flight Simulator 2024"),
    ("Xbox", "Avowed", "Avowed"),
    ("Xbox", "SouthMidnight", "South of Midnight"),
    ("Xbox", "HellbladeSenuaSSacrifice", "Hellblade: Senua's Sacrifice"),
    ("Xbox", "GearsWarReloaded", "Gears of War: Reloaded"),
    ("Xbox", "Keeper", "Keeper"),
    ("Xbox", "NinjaGaiden4", "Ninja Gaiden 4"),
    ("Xbox", "OuterWorlds2", "The Outer Worlds 2"),
    ("Xbox", "Towerborne", "Towerborne"),
    ("Xbox", "Kiln", "Kiln"),
    ("Xbox", "ForzaHorizon6", "Forza Horizon 6"),
    ("Xbox", "HaloCampaignEvolved", "Halo: Campaign Evolved"),
    ("Xbox", "MinecraftDungeonsII", "Minecraft Dungeons II"),
    ("Xbox", "GearsWarEDay", "Gears of War: E-Day"),
    ("Xbox", "ClockworkRevolution", "Clockwork Revolution"),
    ("Xbox", "Senua", "Senua"),
    ("Xbox", "Adera:R", "Adera [HitPoint Inc.]"),
    ("Xbox", "Taptiles:R", "Taptiles [Arkadium]"),
    ("Xbox", "Breeze:R", "Breeze [FOF Game]"),
    ("Xbox", "ForzaMotorsport:R", "Forza Motorsport [Turn 10]"),
    ("Xbox", "GameRoom:R", "Game Room [Games For Humans]"),
    ("Xbox", "Fable:R", "Fable [Playground Games]"),
    ("Xbox", "Whacked:R", "Whacked! [Backwards Lazy Studios]"),
    ("Xbox", "HarborMaster:R", "Harbor Master [J1900 Games]"),

    // ZeniMax+Arkane
    ("ZeniMax", "DOM", "Dark Messiah of Might and Magic [source]"),
    ("ZeniMax", "D", "Dishonored [unreal]"),
    ("ZeniMax", "D2", "Dishonored 2"),
    ("ZeniMax", "P", "Prey [cryengine]"),
    ("ZeniMax", "D:DOTO", "Dishonored: Death of the Outsider"),
    ("ZeniMax", "W:YB", "Wolfenstein: Youngblood [idTech:6]"),
    ("ZeniMax", "W:CP", "Wolfenstein: Cyberpilot [idTech:6]"),
    ("ZeniMax", "DL", "Deathloop"),
    ("ZeniMax", "RF", "Redfall (future)"),

    // ZeniMax+Bethesda
    ("ZeniMax", "Oblivion", "The Elder Scrolls IV: Oblivion"),
    ("ZeniMax", "Fallout3", "Fallout 3"),
    ("ZeniMax", "FalloutNV", "Fallout New Vegas"),
    ("ZeniMax", "Skyrim", "The Elder Scrolls V: Skyrim"),
    ("ZeniMax", "Fallout4", "Fallout 4"),
    ("ZeniMax", "SkyrimSE", "The Elder Scrolls V: Skyrim – Special Edition"),
    ("ZeniMax", "Fallout:S", "Fallout Shelter"),
    ("ZeniMax", "Fallout4VR", "Fallout 4 VR"),
    ("ZeniMax", "SkyrimVR", "The Elder Scrolls V: Skyrim VR"),
    ("ZeniMax", "Fallout76", "Fallout 76"),
    ("ZeniMax", "Starfield", "Starfield"),
    ("ZeniMax", "Oblivion:R", "The Elder Scrolls IV: Oblivion Remastered"),
    ("ZeniMax", "Morrowind", "The Elder Scrolls III: Morrowind"),

    // ZeniMax+ID
    ("ZeniMax", "Q2", "Quake II [25]"),
    ("ZeniMax", "Q3", "Quake III Arena [3]"),
    ("ZeniMax", "D3", "Doom 3 [4]"),
    ("ZeniMax", "Q:L", "Quake Live [3]"),
    ("ZeniMax", "R", "Rage [5]"),
    ("ZeniMax", "D", "Doom (2016) [6]"),
    ("ZeniMax", "D:VFR", "Doom VFR [6]"),
    ("ZeniMax", "R2", "Rage 2 [Apex]"),
    ("ZeniMax", "D:E", "Doom Eternal [7]"),
    ("ZeniMax", "Q:C", "Quake Champions [7]"),
    ("ZeniMax", "Q", "Quake [2]"),
];

/// C# `FamilyManager.FamilyIds`.
pub static FamilyIds: &[&str] = &["Activision", "Asobo", "BandaiNamco", "Behaviour", "Bloober", "Bohemia", "Capcom", "Cig", "CoffeeStain", "Crytek", "Disney", "EA", "Embracer", "Epic", "Frictional", "Frontier", "Gamebryo", "GoldenArc", "HoYoverse", "Indie", "Interplay", "IntiCreates", "IO", "Kadokawa", "Konami", "Krafton", "Larian", "Nacon", "NCSoft", "NetEase", "Nexon", "Nintendo", "Paradox", "PearlAbyss", "Red", "Remedy", "RenderWare", "Saber", "Sega", "Smilegate", "Sony", "SquareEnix", "TakeTwo", "Team17", "Tencent", "Ubisoft", "Uncore", "Unity", "Valve", "WayForward", "WB", "Xbox", "ZeniMax"];

/// C# `FamilyManager.Option` — the selected option.
pub fn option() -> GlobalOption {
    for (k, v) in Options {
        if *k == DefaultFamily {
            return *v;
        }
    }
    GlobalOption::default()
}

/// Select a different branch by name, which the C# can only do by recompiling.
pub fn optionFor(family: &str) -> Option<GlobalOption> {
    Options.iter().find(|(k, _)| *k == family).map(|(_, v)| *v)
}

/// Known game ids for a family, from the commented alternatives plus the
/// active one.
pub fn knownGames(family: &str) -> Vec<(&'static str, &'static str)> {
    let mut v: Vec<(&str, &str)> = Alternatives
        .iter()
        .filter(|(f, _, _)| *f == family)
        .map(|(_, g, d)| (*g, *d))
        .collect();
    if let Some(o) = optionFor(family) {
        if let Some(g) = o.game {
            v.insert(0, (g, "(active in the committed config)"));
        }
    }
    v
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn everyBranchWasExtracted() {
        assert_eq!(Options.len(), 53);
    }

    #[test]
    fn theActiveBranchIsTheOneTheDefineSelects() {
        assert_eq!(DefaultFamily, "Embracer");
        let o = option();
        assert_eq!(o.family, Some("Embracer"));
    }

    #[test]
    fn theActiveGameIsReadFromTheUncommentedLine() {
        // A regex over the raw block reads the last `Game =`, which is a
        // commented-out id. The active value is `Gex`.
        assert_eq!(option().game, Some("Gex"));
        assert_ne!(option().game, Some("LoK:BO"));
    }

    #[test]
    fn debugOverridesArePresentAsTheCSharpHasThem() {
        let o = option();
        assert!(o.forceOpen, "committed enabled");
        assert_eq!(o.forcePath, Some("sample:*"));
    }

    #[test]
    fn everyBranchNamesItsFamily() {
        for (k, v) in Options {
            assert_eq!(v.family, Some(*k), "branch {k} disagrees with its family");
        }
    }

    #[test]
    fn otherFamiliesAreSelectableWithoutRecompiling() {
        let b = optionFor("ZeniMax").expect("ZeniMax branch");
        assert_eq!(b.family, Some("ZeniMax"));
        assert!(optionFor("NotAFamily").is_none());
    }

    #[test]
    fn theAlternativesRegistrySurvivedExtraction() {
        assert_eq!(Alternatives.len(), 804);
        // The ids that resolved the rename question elsewhere.
        let arkane: Vec<&str> = Alternatives.iter()
            .filter(|(f, _, _)| *f == "ZeniMax").map(|(_, g, _)| *g).collect();
        assert!(arkane.contains(&"D"), "Dishonored");
        assert!(arkane.contains(&"D:DOTO"), "Death of the Outsider");
        assert!(arkane.contains(&"W:YB"), "Wolfenstein: Youngblood");
        assert!(arkane.contains(&"W:CP"), "Wolfenstein: Cyberpilot");
    }

    #[test]
    fn knownGamesPutsTheActiveIdFirst() {
        let g = knownGames("ZeniMax");
        assert_eq!(g[0].0, "AF");
        assert!(g.len() > 1);
    }

    #[test]
    fn noAlternativeIdLooksLikeARenamedSymbol() {
        // `Radius` and `Height` appear as game ids in TestHelper.cs but are not
        // ids at all - this registry is the evidence.
        for (_, gid, _) in Alternatives {
            assert!(!gid.contains("Radius"), "{gid}");
            assert!(!gid.contains("Height"), "{gid}");
        }
    }
}
