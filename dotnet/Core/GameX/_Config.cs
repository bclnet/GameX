//#define Arkane
//#define Beamdog
//#define Bethesda
//#define Bioware
//#define Black
//#define Blizzard
//#define Bohemia
//#define Bullfrog
//#define Bungie
//#define Capcom
//#define Cig
//#define CreativeAssembly
//#define Cryptic
#define Crystal
//#define Crytek
//#define Cyanide
//#define DICE
//#define EA
//#define Epic
//#define FourA
//#define Frictional
//#define FromSoftware
//#define Frontier
//#define Gamebryo
//#define HoYoverse
//#define ID
//#define IO
//#define IW
//#define Larian
//#define Lucas
//#define Monolith
//#define Mythic
//#define Nintendo
//#define Origin
//#define Paradox
//#define Red
//#define Remedy
//#define RenderWare
//#define Rockstar
//#define Ubisoft
//#define Uncore
//#define Unity
//#define Valve
//#define Volition
//#define Warhorse
//#define WB
//#define X2K
//#define Xbox

namespace GameX;

public partial class FamilyManager {
    /// <summary>
    /// Options.
    /// </summary>
    public class GlobalOption {
        public string Engine;
        public string FindKey;
        public string Family;
        public string Game;
        public string Edition;
        public string ForcePath;
        public bool ForceOpen;
    }

#if Arkane
    public static GlobalOption Option = new() {
        Engine = "VK",
        ForceOpen = true,
        ForcePath = "sample:1",
        Family = "Arkane",
        Game = "AF", // Arx Fatalis
        //Game = "DOM", // Dark Messiah of Might and Magic [source]
        //Game = "D", // Dishonored [unreal]
        //Game = "D2", // Dishonored 2
        //Game = "P", // Prey [cryengine]
        //Game = "D:DOTO", // Dishonored: Death of the Outsider
        //Game = "W:YB", // Wolfenstein: Youngblood [idTech:6]
        //Game = "W:CP", // Wolfenstein: Cyberpilot [idTech:6]
        //Game = "DL", // Deathloop
        //Missing: Game = "RF", // Redfall (future)
    };
#elif Beamdog
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "Beamdog",
        //Game = "MDK2:HD", // MDK2 HD
        Game = "BG:EE", // Baldur's Gate: Enhanced Edition
        //Game = "BG2:EE", // Baldur's Gate II: Enhanced Edition
        //Game = "ID:EE", // Icewind Dale: Enhanced Edition
        //Game = "P:TEE", // Planescape: Torment Enhanced Edition
        //Game = "NWN:EE", // Neverwinter Nights: Enhanced Edition
        //Game = "AA", // Neverwinter Nights: Enhanced Edition
        //Game = "M", // Mythforce
    };
#elif Bethesda
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:2",
        Family = "Bethesda",
        Game = "Morrowind", // The Elder Scrolls III: Morrowind
        //Game = "Oblivion", // The Elder Scrolls IV: Oblivion
        //Game = "Fallout3", // Fallout 3
        //Game = "FalloutNV", // Fallout New Vegas
        //Game = "Skyrim", // The Elder Scrolls V: Skyrim
        //Game = "Fallout4", // Fallout 4
        //Game = "SkyrimSE", // The Elder Scrolls V: Skyrim – Special Edition
        //Game = "Fallout:S", // Fallout Shelter
        //Game = "Fallout4VR", // Fallout 4 VR
        //Game = "SkyrimVR", // The Elder Scrolls V: Skyrim VR
        //Game = "Fallout76", // Fallout 76
        //Game = "Starfield", // Starfield
        //Game = "Oblivion:R", // The Elder Scrolls IV: Oblivion Remastered
    };
#elif Bioware
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "Bioware",
        //Game = "SS", // Shattered Steel
        //Game = "BG", // Baldur's Gate
        //Game = "MDK2", // MDK2
        //Game = "BG2", // Baldur's Gate II: Shadows of Amn
        //Game = "NWN", // Neverwinter Nights
        //Game = "KotOR", // Star Wars: Knights of the Old Republic
        //Game = "JE", // Jade Empire
        //Game = "ME", // Mass Effect
        //Game = "NWN2", // Neverwinter Nights 2
        //Game = "DA:O", // Dragon Age: Origins
        //Game = "ME2", // Mass Effect 2
        //Game = "DA2", // Dragon Age II
        Game = "SWTOR", // Star Wars: The Old Republic
        //Game = "ME3", // Mass Effect 3
        //Game = "DA:I", // Dragon Age: Inquisition
        //Game = "ME:A", // Mass Effect: Andromeda
        //Game = "A", // Anthem
        //Game = "ME:LE", // Mass Effect: Legendary Edition
    };
#elif Black
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Black",
        //Game = "Fallout", // Fallout
        //Game = "Fallout2", // Fallout 2
    };
#elif Blizzard
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Blizzard",
        //Game = "SC", // StarCraft
        //Game = "D2R", // Diablo II: Resurrected
        //Missing: Game = "W3", // Warcraft III: Reign of Chaos
        //Game = "WOW", // World of Warcraft
        //Missing: Game = "WOWC", // World of Warcraft: Classic
        //Game = "SC2", // StarCraft II: Wings of Liberty
        //Game = "D3", // Diablo III
        //Game = "HS", // Hearthstone
        //Game = "HOTS", // Heroes of the Storm
        //Game = "DI", // Diablo Immortal
        //Game = "OW2", // Overwatch 2
        //Game = "D4", // Diablo IV
    };
#elif Bohemia
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Bohemia",
        //Game = "FTaFFIaN", // Fairy Tale about Father Frost, Ivan and Nastya
        //Game = "OF", // Operation Flashpoint: Cold War Crisis
        //Game = "A", // Arma: Armed Assault
        //Game = "A2", // Arma 2
        //Game = "A2:OA", // Arma 2: Operation Arrowhead
        //Game = "TOH", // Take On Helicopters
        //Game = "MM2", // Memento Mori 2: Guardians of Immortality
        //Game = "CC:GM", // Carrier Command: Gaea Mission
        //Game = "AT", // Arma Tactics [unity]
        //Game = "A3", // Arma 3
        //Game = "TOM", // Take On Mars
        //Game = "DZ", // DayZ
        //Game = "V", // Vigor
        //Game = "YL", // Ylands [unity]
        //Game = "AR", // Arma Reforger
        //Game = "SYR", // Someday You'll Return [unreal]
        //Game = "SL", // Silica
        //Game = "AG:R", // Argo [RocRac]
    };
#elif Bullfrog
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "Bullfrog",
        //Game = "P", // Populous
        //Game = "P2", // Populous II: Trials of the Olympian Gods
        Game = "S", // Syndicate
        //Game = "MC", // Magic Carpet
        //Game = "TP", // Theme Park
        //Game = "MC2", // Magic Carpet 2
        //Game = "S2", // Syndicate Wars
        //Game = "TH", // Theme Hospital
        //Game = "DK", // Dungeon Keeper
        //Game = "P3", // Populous: The Beginning
        //Game = "DK2", // Dungeon Keeper 2
        //Game = "PS:SH", // Psycho Santa [Shadow Hand Games]
        //Game = "GeneWars", // GeneWars
    };
#elif Bungie
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Bungie",
        //Game = "Destiny2", // Destiny 2
        //Game = "Marathon:R", // Marathon
    };
#elif Capcom
    public static GlobalOption Option = new() {
        Engine = "GL",
        //ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Capcom",
        // 0+D
        //Game = "AAI:ME", // Ace Attorney Investigations: Miles Edgeworth
        //Game = "AoB", // Age of Booty [console]
        //Game = "AJ:AA", // Apollo Justice: Ace Attorney
        //Game = "AYSTa5G", // Are You Smarter Than a 5th Grader? 2009 Edition [mobile]
        //Game = "RE7:BH", // Resident Evil 7: Biohazard
        //Game = "RE7:CV", // Resident Evil - Code: Veronica [console]
        //Game = "BC", // Bionic Commando
        //Game = "BC:R", // Bionic Commando Rearmed
        //Game = "BC:R2", // Bionic Commando Rearmed 2
        //Game = "BlackCommand", // Black Command [mobile]
        //Game = "BoF4", // Breath of Fire IV
        //Game = "CAS2", // Capcom Arcade 2nd Stadium
        //Game = "CAS", // Capcom Arcade Stadium
        //Game = "CAC", // Capcom Arcade Cabinet [console]
        //Game = "BEUB", // Capcom Beat 'Em Up Bundle
        //Game = "DV", // Dark Void
        //Game = "DV:Z", // Dark Void Zero
        //Game = "DR", // Dead Rising
        //Game = "DR2", // Dead Rising 2
        //Game = "DR2:OtR", // Dead Rising 2: Off the Record
        //Game = "DR3", // Dead Rising 3
        //Game = "DR4", // Dead Rising 4
        //Game = "DR4:FBP", // Dead Rising 4: Frank's Big Package [console]
        //Game = "DmC", // Devil May Cry [missing]
        //Game = "DmC2", // Devil May Cry 2 [missing]
        //Game = "DmC3:DA", // Devil May Cry 3: Dante's Awakening [missing]
        //Game = "DmC3:S", // Devil May Cry 3: Special Edition
        //Game = "DmC4:S", // Devil May Cry 4: Special Edition
        //Game = "DmC5", // Devil May Cry 5
        //Game = "DmC5:S", // Devil May Cry 5: Special Edition
        //Game = "DmC:HD", // Devil May Cry: HD Collection
        //Game = "DmC:X", // DmC: Devil May Cry
        //Game = "DD", // Dragon's Dogma
        //Game = "DD2", // Dragon's Dogma II
        //Game = "DT:R", // DuckTales: Remastered
        //Game = "DnD:CoM", // Dungeons & Dragons: Chronicles of Mystara

        // 0+D
        //Game = "Fighting:C", // [] Capcom Fighting Collection
        //Game = "GNG:R", // Ghosts 'n Goblins Resurrection
        //Game = "MM:LC", // Mega Man Legacy Collection
        //Game = "MM:LC2", // Mega Man Legacy Collection 2
        //Game = "MM:XD", // Mega Man X DiVE [Unity]
        //Game = "MMZX:LC", // Mega Man Zero/ZX Legacy Collection
        //Game = "MHR", // Monster Hunter Rise
        //Game = "MH:S2", // Monster Hunter Stories 2: Wings of Ruin

        //Game = "PWAA:T", // Phoenix Wright: Ace Attorney Trilogy
        //Game = "RDR2", // Red Dead Redemption 2
        //Game = "RER", // Resident Evil Resistance
        //Game = "RE:RV", // Resident Evil Re:Verse

        //Game = "Disney:AC", // The Disney Afternoon Collection
        //Game = "TGAA:C", // The Great Ace Attorney Chronicles
        //Game = "USF4", // Ultra Street Fighter IV
        //Game = "Mercs:PP", // MERCS
        //Game = "Turok:DH", // Turok
    };
#elif Cig
    public static GlobalOption Option = new() {
        //ForcePath = "app:DataForge",
        //ForcePath = "app:StarWords",
        //ForcePath = "app:Subsumption",
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Cig",
        Game = "StarCitizen", // Star Citizen
    };
#elif CreativeAssembly
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "CreativeAssembly",
        //Game = "RomeTotalWar", // Rome: Total War
        //Game = "RomeTotalWarAlexander", // Rome: Total War: Alexander
        //Game = "VikingBattleForAsgard", // Viking: Battle for Asgard
        //Game = "TotalWarShogun2", // Total War: Shogun 2
        //Game = "TotalWarBattlesShogun", // Total War Battles: Shogun
        //Game = "AlienIsolation", // Alien: Isolation
        //Game = "TotalWarAttila", // Total War: Attila
        //Game = "TotalWarArena", // Total War: Arena
        //Game = "TotalWarWarhammer", // Total War: Warhammer
        //Game = "TotalWarWarhammerII", // Total War: Warhammer II
        //Game = "TotalWarThreeKingdoms", // Total War: Three Kingdoms
        //Game = "TotalWarWarhammerIII", // Total War: Warhammer III
        //Game = "TotalWarPharaoh", // Total War: Pharaoh
        //Game = "AlienIsolation2", // Alien: Isolation 2
        //Game = "TotalWarWarhammer40000", // Total War: Warhammer 40,000
        //Game = "Hyenas", // Hyenas
    };
#elif Cryptic
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:1",
        Family = "Cryptic",
        Game = "CO", // Champions Online [open, read]
        //Game = "STO", // Star Trek Online [open, read]
        //Game = "NVW", // Neverwinter [open, read]
    };
#elif Crystal
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Crystal",
        //Game = "CnB", // Crash 'n Burn
        //Game = "TE", // Total Eclipse
        //Game = "OWI", // Off-World Interceptor
        //Game = "SS", // Samurai Shodown
        //Game = "Horde", // The Horde
        //Game = "SC2", // Star Control II
        //Game = "SE", // Solar Eclipse
        //Game = "SNJ95", // Slam 'N Jam '95
        Game = "Gex", // Gex
        //Game = "SNJ96", // Slam 'N Jam '96 Featuring Magic & Kareem
        //Game = "3DBB", // 3D Baseball
        //Game = "BD", // Blazing Dragons
        //Game = "P1", // Pandemonium
        //Game = "LoK:BO", // Blood Omen: Legacy of Kain
        //Game = "P2", // Pandemonium 2
        //Game = "Gex:2", // Gex: Enter the Gecko
        //Game = "Akuji", // Akuji the Heartless
        //Game = "Gex:3", // Gex 3: Deep Cover Gecko
        //Game = "LoK:SR", // Legacy of Kain: Soul Reaver
        //Game = "WDW", // Walt Disney World Quest: Magical Racing Tour
        //Game = "102D", // 102 Dalmatians: Puppies to the Rescue
        //Game = "LoK:SR2", // Soul Reaver 2
        //Game = "MDR", // Mad Dash Racing
        //Game = "LoK:BO2", // Blood Omen 2
        //Game = "LoK:D", // Legacy of Kain: Defiance
        //Game = "Whip", // Whiplash
        //Game = "PSB", // Project: Snowblind
        //Game = "TR:L", // Tomb Raider: Legend
        //Game = "TR:A", // Tomb Raider: Anniversary
        //Game = "TR:U", // Tomb Raider: Underworld
        //Game = "LC:GoL", // Lara Croft and the Guardian of Light
        //Game = "TR:2013", // Tomb Raider
        //Game = "LC:ToO", // Lara Croft and the Temple of Osiris
        //Game = "LC:RR", // Lara Croft: Relic Run
        //Game = "TR:R", // Rise of the Tomb Raider
        //Game = "TR:S", // Shadow of the Tomb Raider
        //Game = "Avengers", // Marvel's Avengers
        //Game = "TR:TBA", // Tomb Raider: Legacy of Atlantis
        //Game = "PDark", // Perfect Dark
    };
#elif Crytek
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:1",
        Family = "Crytek",
        //Game = "FarCry", // Far Cry
        //Game = "CrysisWarhead", // Crysis Warhead
        Game = "FarCry2", // Far Cry 2
        //Game = "Warface", // Warface: Clutch
        //Game = "FarCry3", // Far Cry 3
        //Game = "FarCry3:BD", // Far Cry 3 - Blood Dragon
        //Game = "Ryse", // Ryse: Son of Rome
        //Game = "FarCry4", // Far Cry 4
        //Game = "ArcheAge", // ArcheAge
        //Game = "MWO", // MechWarrior Online
        //Game = "FarCryP", // Far Cry Primal
        //Game = "Robinson", // Robinson: The Journey
        //Game = "FarCry5", // Far Cry 5
        //Game = "Snow", // SNOW - The Ultimate Edition
        //Game = "FarCryND", // Far Cry New Dawn
        //Game = "Hunt", // Hunt: Showdown 1896
        //Game = "Wolcen", // Wolcen: Lords of Mayhem
        //Game = "Crysis", // Crysis Remastered
        //Game = "Crysis2", // Crysis 2 Remastered
        //Game = "Crysis3", // Crysis 3 Remastered
        //Game = "FarCry6", // Far Cry 6
    };
#elif Cyanide
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Cyanide",
        //Game = "Council", // Council
        //Game = "Werewolf:TA", // Werewolf: The Apocalypse - Earthblood
    };
#elif DICE
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "DICE",
        //Game = "Motorhead", // Motorhead
        //Game = "BF2", // Battlefield 2
        //Game = "ME", // Mirror's Edge
        //Game = "BF:BC2", // Battlefield: Bad Company 2
        //Game = "BF3", // Battlefield 3
        //Game = "BF4", // Battlefield 4
        //Game = "BattlefieldHardline", // Battlefield Hardline
        //Game = "SWB", // Star Wars Battlefront
        //Game = "MEC", // Mirror's Edge Catalyst
        //Game = "BF1", // Battlefield 1
        //Game = "SWB2", // Star Wars Battlefront II
        //Game = "BFV", // Battlefield V
        //Game = "BF2042", // Battlefield 2042
        //Game = "Battlefield6", // Battlefield 6
    };
#elif EA
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "EA",
        //Game = "MULE", // M.U.L.E.
        //Game = "TimothyLearySMindMirror", // Timothy Leary's Mind Mirror
        //Game = "TKO", // TKO
        //Game = "TrainEscapeNormandy", // The Train: Escape to Normandy
        //Game = "ZanyGolf", // Zany Golf
        //Game = "BattleSquadron", // Battle Squadron
        //Game = "BattleChessIIChineseChess", // Battle Chess II: Chinese Chess
        //Game = "RiskyWoods", // Risky Woods
        //Game = "Noctropolis", // Noctropolis
        //Game = "Cyberia", // Cyberia
        //Game = "CommandConquerRemasteredCollection", // Command & Conquer Remastered Collection
        //Game = "RiskFactions", // Risk: Factions
        //Game = "RocketArena", // Rocket Arena
        //Game = "Nox", // Nox
        //Game = "MaddenNFL21", // Madden NFL 21
        //Game = "StarWarsSquadrons", // Star Wars: Squadrons
        //Game = "SidMeierSAlphaCentauriPlanetaryPack", // Sid Meier's Alpha Centauri Planetary Pack
        //Game = "CommandConquer4TiberianTwilight", // Command & Conquer 4: Tiberian Twilight
        //Game = "ItTakesTwo", // It Takes Two
        //Game = "KnockoutCity", // Knockout City
        //Game = "MaddenNFL22", // Madden NFL 22
        //Game = "LostRandom", // Lost in Random
        //Game = "FIFA22", // FIFA 22
        //Game = "DeathSpank", // DeathSpank
        //Game = "DragonSLair", // Dragon's Lair
        //Game = "MaddenNFL23", // Madden NFL 23
        //Game = "Shank", // Shank
        //Game = "WildHearts", // Wild Hearts
        //Game = "EASportsPGATour", // EA Sports PGA Tour
        //Game = "SuperMegaBaseball4", // Super Mega Baseball 4
        //Game = "MaddenNFL24", // Madden NFL 24
        //Game = "ImmortalsAveum", // Immortals of Aveum
        //Game = "EASportsFC24", // EA Sports FC 24
        //Game = "TalesKenzeraZau", // Tales of Kenzera: Zau
        //Game = "DeltaForceLandWarrior", // Delta Force: Land Warrior
        //Game = "FIFAManager11", // FIFA Manager 11
        //Game = "EASportsFC25", // EA Sports FC 25
        //Game = "SplitFiction", // Split Fiction
        //Game = "EASportsFC26", // EA Sports FC 26
        //Game = "Battlefield6", // Battlefield 6
        //Game = "PlantsVsZombiesReplanted", // Plants vs. Zombies: Replanted
        //Game = "EASportsCollegeFootball27", // EA Sports College Football 27
        //Game = "DeadSpace2", // Dead Space 2
        //Game = "Bulletstorm", // Bulletstorm
        //Game = "EASportsFC27", // EA Sports FC 27
        //Game = "Crysis2", // Crysis 2
        //Game = "SubCommand", // Sub Command
        //Game = "Shift2Unleashed", // Shift 2: Unleashed
        //Game = "AliceMadnessReturns", // Alice: Madness Returns
        //Game = "Immortal", // The Immortal
        //Game = "Comanche4", // Comanche 4
        //Game = "CommandConquerRenegade", // Command & Conquer: Renegade
        //Game = "KingdomsAmalurReckoning", // Kingdoms of Amalur: Reckoning
        //Game = "Shank2", // Shank 2
        //Game = "Warp", // Warp
        //Game = "CommandConquerTiberiumAlliances", // Command & Conquer: Tiberium Alliances
        //Game = "TyTasmanianTiger", // Ty the Tasmanian Tiger
        //Game = "DeadSpace3", // Dead Space 3
        //Game = "Crysis3", // Crysis 3
        //Game = "CommandConquerGenerals", // Command & Conquer: Generals
        //Game = "Bejeweled3", // Bejeweled 3
        //Game = "CommandConquerGeneralsZeroHour", // Command & Conquer: Generals – Zero Hour
        //Game = "FreedomFighters", // Freedom Fighters
        //Game = "BattlefieldHardline", // Battlefield Hardline
        //Game = "NeedSpeed", // Need for Speed
        //Game = "Unravel", // Unravel
        //Game = "AloneDark2", // Alone in the Dark 2
        //Game = "NeedSpeedPayback", // Need for Speed Payback
        //Game = "Fe", // Fe
        //Game = "KnightsHonor", // Knights of Honor
        //Game = "WayOut", // A Way Out
        //Game = "UnravelTwo", // Unravel Two
        //Game = "MedalHonorPacificAssault", // Medal of Honor: Pacific Assault
        //Game = "SeaSolitude", // Sea of Solitude
        //Game = "PlantsVsZombiesBattleNeighborville", // Plants vs. Zombies: Battle for Neighborville
        //Game = "MotoRacer", // Moto Racer
        //Game = "WarhammerDarkOmen", // Warhammer: Dark Omen
        //Game = "MotoRacer2", // Moto Racer 2
        //Game = "CommandConquer3TiberiumWars", // Command & Conquer 3: Tiberium Wars
        //Game = "LandsLoreIII", // Lands of Lore III
        //Game = "MedalHonorAirborne", // Medal of Honor: Airborne
        //Game = "MySims", // MySims
        //Game = "F22Lightning3", // F-22 Lightning 3
        //Game = "Crysis", // Crysis
        //Game = "DeltaForce2", // Delta Force 2
        //Game = "CommandConquer3KaneSWrath", // Command & Conquer 3: Kane's Wrath
        //Game = "CommandConquerRedAlert3", // Command & Conquer: Red Alert 3
        //Game = "MySimsKingdom", // MySims Kingdom
        //Game = "FIFAManager09", // FIFA Manager 09
        //Game = "NeedSpeedUndercover", // Need for Speed: Undercover
        //Game = "CommandConquerRedAlert3Uprising", // Command & Conquer: Red Alert 3 – Uprising
        //Game = "BattleForge", // BattleForge
        //Game = "Sims3", // The Sims 3
        //Game = "NeedSpeedShift", // Need for Speed: Shift
        //Game = "BrTalLegend", // Brütal Legend
        //Game = "JewelQuestMysteries", // Jewel Quest Mysteries
        //Game = "Auditorium", // Auditorium
        //Game = "Saboteur", // The Saboteur
    };
#elif Epic
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Epic",
        Game = "UE1", // Unreal
        //Game = "BioShock", // BioShock
        //Game = "BioShockR", // BioShock Remastered
        //Game = "BioShock2", // BioShock 2
        //Game = "BioShock2R", // BioShock 2 Remastered
        //Game = "BioShock:Inf", // BioShock Infinite
    };
#elif Firaxis
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Firaxis",
        Game = "UE1", // Unreal
        //Game = "BioShock", // BioShock
        //Game = "BioShockR", // BioShock Remastered
        //Game = "BioShock2", // BioShock 2
        //Game = "BioShock2R", // BioShock 2 Remastered
        //Game = "BioShock:Inf", // BioShock Infinite
    };
#elif FourA
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "FourA",
        //Game = "M2033", // Metro 2033
        //Game = "M2033:R", // Metro 2033 Redux
        //Game = "M:LL:R", // Metro: Last Light Redux
        //Game = "ME", // Metro Exodus
        //Game = "ME:EE", // Metro Exodus Enhanced Edition
        //Game = "M2039", // Metro 2039
    };
#elif Frictional
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Frictional",
        //Game = "P:O", // Penumbra: Overture
        //Game = "P:BP", // Penumbra: Black Plague
        //Game = "P:R", // Penumbra: Requiem
        //Game = "A:TDD", // Amnesia: The Dark Descent
        //Game = "A:AMFP", // Amnesia: A Machine for Pigs
        //Game = "SOMA", // SOMA
        //Game = "A:R", // Amnesia: Rebirth
    };
#elif FromSoftware
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "FromSoftware",
        //Game = "AC:LR", // Armored Core: Last Raven
        //Game = "CH", // Chromehounds
        //Game = "AC4", // Armored Core 4
        //Game = "NB", // Ninja Blade
        //Game = "DS2", // Dark Souls II
        //Game = "DS2:S", // Dark Souls II: Scholar of the First Sin
        //Game = "DS3", // Dark Souls III
        //Game = "Sekiro", // Sekiro: Shadows Die Twice
        //Game = "ER", // Elden Ring
        //Game = "AC6", // Armored Core VI: Fires of Rubicon
        //Game = "ER:NR", // Elden Ring Nightreign
    };
#elif Frontier
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Frontier",
        Game = "ED"
    };
#elif Gamebryo
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Gamebryo",
        Game = "XX"
    };
#elif HoYoverse
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "HoYoverse",
        //Game = "ZZZ", // Zenless Zone Zero
    };
#elif ID
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:1",
        Family = "ID",
        Game = "Q", // Quake [2]
        //Game = "Q2", // Quake II [25]
        //Game = "Q3", // Quake III Arena [3]
        //Game = "D3", // Doom 3 [4]
        //Game = "Q:L", // Quake Live [3]
        //Game = "R", // Rage [5]
        //Game = "D", // Doom (2016) [6]
        //Game = "D:VFR", // Doom VFR [6]
        //Game = "R2", // Rage 2 [Apex]
        //Game = "D:E", // Doom Eternal [7]
        //Game = "Q:C", // Quake Champions [7]
    };
#elif IO
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "IO",
        //Game = "H:C47", // Hitman: Codename 47
        //Game = "H2:SA", // Hitman 2: Silent Assassin
        //Game = "FreedomFighters", // Freedom Fighters
        //Game = "H:Con", // Hitman: Contracts
        //Game = "H:BM", // Hitman: Blood Money
        //Game = "KL", // Kane & Lynch: Dead Men
        //Game = "MN", // Mini Ninjas
        //Game = "KL2", // Kane & Lynch 2: Dog Days
        //Game = "H:Abs", // Hitman: Absolution
        //Game = "H", // Hitman
        //Game = "H2", // Hitman 2
        //Game = "007:FL", // 007 First Light
        //Game = "H:CTR", // Hitman Classic Trilogy Remastered
    };
#elif IW
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "IW",
        //Game = "COD", // Call of Duty - IWD
        //Game = "COD2", // Call of Duty 2 - IWD
        //Game = "COD4", // Call of Duty 4: Modern Warfare - IWD, FF
        Game = "WaW", // Call of Duty: World at War - IWD, FF
        //Game = "MW2", // Call of Duty: Modern Warfare 2
        //Game = "COD:BO", // Call of Duty: Black Ops - IWD, FF
        //Game = "MW3", // Call of Duty: Call of Duty: Modern Warfare 3
        //Game = "COD:BO2", // Call of Duty: Black Ops 2 - FF
        //Game = "COD:AW", // Call of Duty: Advanced Warfare
        //Game = "COD:BO3", // Call of Duty: Black Ops III - XPAC,FF
        //Game = "MW3", // Call of Duty: Modern Warfare 3
        //Game = "WWII", // Call of Duty: WWII
        //Game = "BO4", // Call of Duty Black Ops 4
        //Game = "BOCW", // Call of Duty Black Ops Cold War
        //Game = "Vanguard", // Call of Duty Vanguard
    };
#elif Larian
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Larian",
        //Game = "DD", // Divine Divinity
        //Game = "BD", // Beyond Divinity
        //Game = "D2", // Divinity II: Ego Draconis
        //Game = "D:DC", // Divinity: Dragon Commander
        //Game = "DOS2", // Divinity: Original Sin II
        //Game = "BG3", // Baldur's Gate 3
    };
#elif Lucas
    public static GlobalOption Option = new() {
        //Edition = "enhanced",
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "Lucas",
        //Game = "PP", // PHM Pegasus
        Game = "MM", // Maniac Mansion - Scumm
        //Game = "SF", // Strike Fleet
        //Game = "B1942", // Battlehawks 1942
        //Game = "ZMatAM", // Zak McKracken and the Alien Mindbenders - Scumm
        // Game = "IJatLC:TAG", // Indiana Jones and the Last Crusade: The Action Game
        //Game = "IJatLC", // Indiana Jones and the Last Crusade: The Graphic Adventure
        //Game = "TFH", // Their Finest Hour
        //Game = "TFM:V1", // Their Finest Missions: Volume One
        //Game = "L", // Loom
        //Game = "M", // Masterblazer
        //Game = "NS", // Night Shift
        //Game = "SWotL", // Secret Weapons of the Luftwaffe
        //Game = "MI2:LR", // Monkey Island 2: LeChuck's Revenge
        //Game = "IJatFoA", // Indiana Jones and the Fate of Atlantis
        //Game = "SW:XW", // Star Wars: X-Wing
        //Game = "DotT", // Day of the Tentacle - Missing
        //Game = "ZAMN", // Zombies Ate My Neighbors
        //Game = "SaMHtR", // Sam & Max Hit the Road
        //Game = "SWC", // Star Wars Chess
        //Game = "SW:TF", // Star Wars: TIE Fighter
        //Game = "GP", // Ghoul Patrol
        //Game = "SW:DF", // Star Wars: Dark Forces
        //Game = "FT", // Full Throttle
        //Game = "TD", // The Dig
        //Game = "SW:RA2", // Star Wars: Rebel Assault II: The Hidden Empire
        //Game = "IJaHDA", // Indiana Jones and His Desktop Adventures
        //Game = "A", // Afterlife
        //Game = "MatRotM", // Mortimer and the Riddles of the Medallion
        //Game = "SW:SotE", // Star Wars: Shadows of the Empire
        //Game = "SW:YS", // Star Wars: Yoda Stories
        //Game = "O", // Outlaws
        //Game = "SW:XvT", // Star Wars: X-Wing vs. TIE Fighter
        //Game = "SWJK:DF2", // Star Wars Jedi Knight: Dark Forces II
        //Game = "MSW", // Monopoly Star Wars
        //Game = "TCoMI", // The Curse of Monkey Island
        //Game = "SWJK:MotS", // Star Wars Jedi Knight: Mysteries of the Sith
        //Game = "SW:R", // Star Wars: Rebellion
        //Game = "SW:BtM", // Star Wars: Behind the Magic
        //Game = "SW:DW", // Star Wars: DroidWorks
        //Game = "GF", // Grim Fandango
        //Game = "SW:RS", // Star Wars: Rogue Squadron
        //Game = "SW:XA", // Star Wars: X-Wing Alliance
        //Game = "SW1:TPM", // Star Wars Episode I: The Phantom Menace
        //Game = "SW1:R", // Star Wars Episode I: Racer
        //Game = "SW1:TGF", // Star Wars Episode I: The Gungan Frontier
        //Game = "SW:YCAC", // Star Wars: Yoda's Challenge Activity Center
        //Game = "SW:PD", // Star Wars: Pit Droids
        //Game = "IJatIM", // Indiana Jones and the Infernal Machine
        //Game = "SW:FC", // Star Wars: Force Commander
        //Game = "EfMI", // Escape from Monkey Island
        //Game = "SW:S", // Star Wars: Starfighter
        //Game = "SWGB", // Star Wars: Galactic Battlegrounds
        //Game = "SWJK2:JO", // Star Wars Jedi Knight II: Jedi Outcast
        //Game = "IJatET", // Indiana Jones and the Emperor's Tomb
        //Game = "SWG", // Star Wars Galaxies (closed)
        //Game = "SW:KotOR", // Star Wars: Knights of the Old Republic
        //Game = "SWJK:JA", // Star Wars Jedi Knight: Jedi Academy
        //Game = "AaD", // Armed and Dangerous
        //Game = "SW:B", // Star Wars: Battlefront
        //Game = "SW:KotOR2", // Star Wars Knights of the Old Republic II: The Sith Lord
        //Game = "SW:RC", // Star Wars: Republic Commando
        //Game = "SW:B2", // Star Wars: Battlefront II
        //Game = "SW:EaW", // Star Wars: Empire at War
        //Game = "T:OtR", // Thrillville: Off the Rails
        //Game = "LSW:TCS", // Lego Star Wars: The Complete Saga
        //Game = "LIJ:TOA", // Lego Indiana Jones: The Original Adventures
        //Game = "SW:TFU", // Star Wars: The Force Unleashed
        //Game = "ToMI", // Tales of Monkey Island
        //Game = "TSoMI:SE", // The Secret of Monkey Island: Special Edition
        //Game = "SWTCW:RH", // Star Wars: The Clone Wars - Republic Heroes
        //Game = "LU", // Lucidity
        //Game = "LIJ2:TAC", // Lego Indiana Jones 2: The Adventure Continues
        //Game = "MI2SE:LCR", // Monkey Island 2 Special Edition: LeChuck's Revenge
        //Game = "SW:TFU2", // Star Wars: The Force Unleashed II
        //Game = "LS3:TCW", // Lego Star Wars III: The Clone Wars
        //Game = "SW:TOR", // Star Wars: The Old Republic
    };
#elif Monolith
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Monolith",
        //Game = "FEAR", // F.E.A.R.
        //Game = "FEAR:EP", // F.E.A.R.: Extraction Point
        //Game = "FEAR:PM", // F.E.A.R.: Perseus Mandate
        //Game = "FEAR2", // F.E.A.R. 2: Project Origin
        //Game = "FEAR3", // F.E.A.R. 3
    };
#elif Mythic
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "Mythic",
        //Game = "RM", // Rolemaster: Magestorm
        //Game = "AO", // Aliens Online
        //Game = "GO", // Godzilla Online
        //Game = "DAoC", // Dark Age of Camelot
        //Game = "WAR", // Warhammer Online: Age of Reckoning
        Game = "UO", // Ultima Online: Stygian Abyss
        //Game = "DA2", // Dragon Age II
    };
#elif Nintendo
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "Nintendo",
        Game = "Z:TFH", // The Legend of Zelda: Tri Force Heroes
        //Game = "AC:AF", // Animal Crossing: Amiibo Festival
        //Game = "SFZ", // Star Fox Zero
        //Game = "SFG", // Star Fox Guard
        //Game = "Z:BotW", // The Legend of Zelda: Breath of the Wild
        //Game = "MK8D", // Mario Kart 8 Deluxe
        //Game = "CaptainToad:TT", // Captain Toad: Treasure Tracker
        //Game = "NSMB:UD", // New Super Mario Bros. U Deluxe
        //Game = "Pikmin3D", // Pikmin 3 Deluxe
        //Game = "XX", // XX
        //Game = "XX", // XX
        //Game = "XX", // XX
        //Game = "XX", // XX
        //Game = "XX", // XX
        //Game = "XX", // XX
        //Game = "XX", // XX
        //Game = "XX", // XX
    };
#elif Origin
    public static GlobalOption Option = new() {
        Engine = "MG",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "Origin",
        //Game = "U8", // Ultima 8
        Game = "UO", // Ultima Online
        //Game = "U9", // Ultima IX
        //Game = "Windwalker:R", // Windwalker [Rev Dev Studios]
    };
#elif Paradox
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Paradox",
        //Game = "EuropaUniversalis", // Europa Universalis
        //Game = "EuropaUniversalisII", // Europa Universalis II
        //Game = "HoI", // Hearts of Iron
        //Game = "EU3", // Europa Universalis III
        //Game = "HoI3", // Hearts of Iron III
        //Game = "V2", // Victoria II
        //Game = "Sengoku", // Sengoku
        //Game = "CK2", // Crusader Kings II
        //Game = "MotE", // March of the Eagles
        //Game = "EU4", // Europa Universalis IV
        //Game = "Stellaris", // Stellaris
        //Game = "HoI4", // Hearts of Iron IV
        //Game = "IR", // Imperator: Rome
        //Game = "CK3", // Crusader Kings III
        //Game = "V3", // Victoria 3
        //Game = "EU5", // Europa Universalis V
    };
#elif Red
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Red",
        Game = "Witcher", // The Witcher Enhanced Edition
        //Game = "Witcher2", // The Witcher 2
        //Game = "Witcher3", // The Witcher 3: Wild Hunt
        //Game = "CP77", // Cyberpunk 2077
        //Game = "Witcher4", // The Witcher 4 Polaris (future)
    };
#elif Remedy
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Remedy",
        //Game = "MP", // Max Payne
        //Game = "MP2", // Max Payne 2: The Fall of Max Payne
        //Game = "AlanWake", // Alan Wake
        //Game = "DR:2011", // Death Rally
        //Game = "AlanWakeSAmericanNightmare", // Alan Wake's American Nightmare
        //Game = "FBC", // FBC: Firebreak
        //Game = "ControlResonant", // Control Resonant
    };
#elif RenderWare
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "RenderWare",
        Game = "xx"
    };
#elif Rockstar
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "Rockstar",
        //Game = "GTA", // Grand Theft Auto
        //Game = "MTM64", // Monster Truck Madness 64
        Game = "GTA2", // Grand Theft Auto 2
        //Game = "CP77", // Cyberpunk 2077
        //Game = "EWJ3D", // Earthworm Jim 3D
        //Game = "TSaD", // Thrasher: Skate and Destroy
        //Game = "EK", // Evel Knievel
        //Game = "AP:OB", // Austin Powers: Oh, Behave!
        //Game = "AP:WtMUL", // Austin Powers: Welcome to My Underground Lair!
        //Game = "MC:SR", // Midnight Club: Street Racing
        //Game = "SR", // Smuggler's Run
        //Game = "SH", // Surfing H3O
        //Game = "ON", // Oni
        //Game = "YDKJ", // You Don't Know Jack
        //Game = "GTA3", // Grand Theft Auto III
        //Game = "SR2", // Smuggler's Run 2: Hostile Territory
        //Game = "MP", // Max Payne
        //Game = "TIJ", // The Italian Job
        //Game = "SoE", // State of Emergency
        //Game = "SR:W", // Smuggler's Run: Warzones
        //Game = "GTA:VC", // Grand Theft Auto: Vice City
        //Game = "MC2", // Midnight Club II
        //Game = "MP2", // Max Payne 2: The Fall of Max Payne
        //Game = "MH", // Manhunt
        //Game = "RDV", // Red Dead Revolver
        //Game = "GTA:A", // Grand Theft Auto Advance
        //Game = "GTA:SA", // Grand Theft Auto: San Andreas
        //Game = "MC3:DE", // Midnight Club 3: DUB Edition
        //Game = "TW", // The Warriors
        //Game = "GTA:LCS", // Grand Theft Auto: Liberty City Stories
        //Game = "MC3:DER", // Midnight Club 3: DUB Edition Remix
        //Game = "RTT", // Rockstar Games Presents Table Tennis
        //Game = "B", // Bully
        //Game = "GTA:VCS", // Grand Theft Auto: Vice City Stories
        //Game = "MH2", // Manhunt 2
        //Game = "B:SE", // Bully: Scholarship Edition
        //Game = "GTA4", // Grand Theft Auto IV
        //Game = "MC:LA", // Midnight Club: Los Angeles
        //Game = "GTA:CW", // Grand Theft Auto: Chinatown Wars
        //Game = "BTR", // Beaterator
        //Game = "RDR", // Red Dead Redemption
        //Game = "LAN", // L.A. Noire
        //Game = "MP3", // Max Payne 3
        //Game = "GTA5", // Grand Theft Auto V
        //Game = "GTAO", // Grand Theft Auto Online
        //Game = "LAN:VR", // L.A. Noire: The VR Case Files
        //Game = "RDR2", // Red Dead Redemption 2
        //Game = "RDO", // Red Dead Online
    };
#elif Ubisoft
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Ubisoft",
        //Game = "XX", // xx
        //Game = "Intruder:S", // Intruder [Superboss Games]
        //Game = "Fred:R", // Fred [Regen]
    };
#elif Uncore
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "Uncore",
        Game = "APP", // Application
    };
#elif Unity
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Unity",
        //Game = "AmongUs", // Among Us
        //Game = "Cities", // Cities: Skylines
        //Game = "Tabletop", // Tabletop Simulator
        //Game = "UBoat", // Destroyer: The U-Boat Hunter
        //Game = "7D2D", // 7 Days to Die
    };
#elif Valve
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "Valve",
        //Game = "HL", // Half-Life
        //Game = "TF", // Team Fortress Classic
        //Game = "HL:OF", // Half-Life: Opposing Force
        //Game = "Ricochet", // Ricochet
        //Game = "CS", // Counter-Strike
        //Game = "DM", // Deathmatch Classic
        //Game = "HL:BS", // Half-Life: Blue Shift
        //Game = "DOD", // Day of Defeat
        //Game = "CS:CZ", // Counter-Strike: Condition Zero
        //# Source
        //Game = "CS:Src", // Counter-Strike: Source
        Game = "HL:Src", // Half-Life: Source
        //Game = "HL2", // Half-Life 2
        //Game = "HL2:DM", // Half-Life 2: Deathmatch
        //Game = "DOD:Src", // Day of Defeat: Source
        //Game = "HL2:LC", // Half-Life 2: Lost Coast
        //Game = "HL:DM:Src", // Half-Life Deathmatch: Source
        //Game = "HL2:E1", // Half-Life 2: Episode One
        //Game = "HL2:E2", // Half-Life 2: Episode Two
        //Game = "Portal", // Portal
        //Game = "TF2", // Team Fortress 2
        //Game = "L4D", // Left 4 Dead
        //Game = "L4D2", // Left 4 Dead 2
        //Game = "AlienSwarm", // Alien Swarm
        //Game = "Portal2", // Portal 2
        //# Source2
        //Game = "CS2", // Counter-Strike: Global Offensive
        //Game = "D2", // Dota 2
        //Game = "CS:NZ", // Counter-Strike Nexon
        //Game = "TheLab:RR", // The Lab: Robot Repair
        //Game = "TheLab:SS", // The Lab: Secret Shop [!unity]
        //Game = "TheLab:TL", // The Lab: The Lab [!unity]
        //Game = "Artifact", // Artifact Classic
        //Game = "DU", // Dota Underlords
        //Game = "HL:A", // Half-Life: Alyx
        //Game = "ArtifactF", // Artifact Foundry
        //Game = "Aperture:DJ", // Aperture Desk Job
        //Game = "CodenameGordon", // Codename Gordon
        //Game = "GarrysMod", // Garry's Mod
        //Game = "Aperture:HL", // Aperture Hand Lab [!unity]
    };
#elif Volition
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "Volition",
        //Game = "D", // Descent
        Game = "D2", // Descent II
        //Game = "FS", // Descent: FreeSpace - The Great War
        //Game = "FS2", // FreeSpace 2
        //Game = "S", // Summoner
        //Game = "RF", // Red Faction
        //Game = "S2", // Summoner 2 [missing]
        //Game = "RF2", // Red Faction II
        //Game = "TP", // The Punisher [missing]
        //Game = "SR06", // Saints Row [missing]
        //Game = "SR2", // Saints Row 2
        //Game = "RF:G", // Red Faction: Guerrilla
        //Game = "RF:A", // Red Faction: Armageddon
        //Game = "SR3", // Saints Row: The Third
        //Game = "SR4", // Saints Row IV
        //Game = "D3", // Saints Row 2
        //Game = "SR:G", // Descent 3
        //Game = "AoM", // Agents of Mayhem
        //Game = "RF:GR", // Red Faction: Guerrilla Re-Mars-tered
        //Game = "SR", // Saints Row
    };
#elif Warhorse
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:*",
        Family = "Warhorse",
        //Game = "KC:D", // Kingdom Come: Deliverance
        //Game = "KC:D2", // Kingdom Come: Deliverance II
    };
#elif WB
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "WB",
        Game = "AC", // Asheron's Call [open, read, texture:GL]
    };
#elif X2K
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:0",
        Family = "X2K",
        Game = "XX", // XX
    };
#elif Xbox
    public static GlobalOption Option = new() {
        Engine = "GL",
        ForceOpen = true,
        ForcePath = "sample:5",
        Family = "Xbox",
        //Game = "DungeonSiege", // Dungeon Siege
        //Game = "ImpossibleCreatures", // Impossible Creatures
        //Game = "Sudeki", // Sudeki
        //Game = "KingdomUnderFireCrusaders", // Kingdom Under Fire: The Crusaders
        //Game = "DungeonSiegeII", // Dungeon Siege II
        //Game = "FableLostChapters", // Fable: The Lost Chapters
        //Game = "KingdomUnderFireHeroes", // Kingdom Under Fire: Heroes
        //Game = "MutantStormReloaded", // Mutant Storm Reloaded
        //Game = "Braid", // Braid
        //Game = "KingdomKeflings", // A Kingdom for Keflings
        //Game = "DeathTank", // Death Tank
        //Game = "ToySoldiers", // Toy Soldiers
        //Game = "AlanWake", // Alan Wake
        //Game = "SnoopyFlyingAce", // Snoopy Flying Ace
        //Game = "AncientsOoga", // Ancients of Ooga
        //Game = "RocketRiot", // Rocket Riot
        //Game = "FableIII", // Fable III
        //Game = "PinballFX2", // Pinball FX2
        //Game = "WorldKeflings", // A World of Keflings
        //Game = "Torchlight", // Torchlight
        //Game = "DishwasherVampireSmile", // The Dishwasher: Vampire Smile
        //Game = "IronBrigade", // Iron Brigade
        //Game = "MsSplosionMan", // Ms. Splosion Man
        //Game = "InsanelyTwistedShadowPlanet", // Insanely Twisted Shadow Planet
        //Game = "AgeEmpiresOnline", // Age of Empires Online
        //Game = "ToySoldiersColdWar", // Toy Soldiers: Cold War
        //Game = "RadiantSilvergun", // Radiant Silvergun
        //Game = "WormsUltimateMayhem", // Worms: Ultimate Mayhem
        //Game = "OrcsMustDie", // Orcs Must Die!
        //Game = "FarmFrenzy2", // Farm Frenzy 2
        //Game = "AlanWakeSAmericanNightmare", // Alan Wake's American Nightmare
        //Game = "SineMora", // Sine Mora
        //Game = "MicrosoftFlight", // Microsoft Flight
        //Game = "AnomalyWarzoneEarth", // Anomaly: Warzone Earth
        //Game = "Fez", // Fez
        //Game = "DragonSLair", // Dragon's Lair
        //Game = "Spelunky", // Spelunky
        //Game = "DustElysianTail", // Dust: An Elysian Tail
        //Game = "Shoot1UP", // Shoot 1UP
        //Game = "MarkNinja", // Mark of the Ninja
        //Game = "JoeDanger2Movie", // Joe Danger 2: The Movie
        //Game = "HappyWars", // Happy Wars
        //Game = "SkullsShogun", // Skulls of the Shogun
        //Game = "BattleBlockTheater", // BattleBlock Theater
        //Game = "CastleStorm", // CastleStorm
        //Game = "StateDecay", // State of Decay
        //Game = "TYTasmanianTiger", // TY the Tasmanian Tiger
        //Game = "HaloSpartanAssault", // Halo: Spartan Assault
        //Game = "CharlieMurder", // Charlie Murder
        //Game = "AscendHandKul", // Ascend: Hand of Kul
        //Game = "KillerInstinct", // Killer Instinct
        //Game = "LocoCycle", // LocoCycle
        //Game = "MaxCurseBrotherhood", // Max: The Curse of Brotherhood
        //Game = "FableAnniversary", // Fable: Anniversary
        //Game = "Warface", // Warface
        //Game = "AgeMythologyExtendedEdition", // Age of Mythology: Extended Edition
        //Game = "RiseNationsExtendedEdition", // Rise of Nations: Extended Edition
        //Game = "JetCarStunts", // Jet Car Stunts
        //Game = "D4DarkDreamsDonTDie", // D4: Dark Dreams Don't Die
        //Game = "SunsetOverdrive", // Sunset Overdrive
        //Game = "HaloMasterChiefCollection", // Halo: The Master Chief Collection
        //Game = "Kalimba", // Kalimba
        //Game = "OriBlindForest", // Ori and the Blind Forest
        //Game = "HaloSpartanStrike", // Halo: Spartan Strike
        //Game = "AxiomVerge", // Axiom Verge
        //Game = "WorldTanks", // World of Tanks
        //Game = "Cobalt", // Cobalt
        Game = "StardewValley", // Stardew Valley
        //Game = "HaloWarsDefinitiveEdition", // Halo Wars: Definitive Edition
        //Game = "DisneylandAdventures", // Disneyland Adventures
        //Game = "RushDisneyPixarAdventure", // Rush: A Disney Pixar Adventure
        //Game = "SuperLuckySTale", // Super Lucky's Tale
        //Game = "Celeste", // Celeste
        //Game = "AgeEmpiresDefinitiveEdition", // Age of Empires: Definitive Edition
        //Game = "SeaThieves", // Sea of Thieves
        //Game = "StateDecay2", // State of Decay 2
        //Game = "ReCoreDefinitiveEdition", // ReCore: Definitive Edition
        //Game = "ForzaHorizon4", // Forza Horizon 4
        //Game = "Gears5", // Gears 5
        //Game = "OriBlindForestDefinitiveEdition", // Ori and the Blind Forest: Definitive Edition
        //Game = "AgeEmpiresIIDefinitiveEdition", // Age of Empires II: Definitive Edition
        //Game = "WastelandRemastered", // Wasteland Remastered
        //Game = "OriWillWisps", // Ori and the Will of the Wisps
        //Game = "BleedingEdge", // Bleeding Edge
        //Game = "GearsTactics", // Gears Tactics
        //Game = "MinecraftDungeons", // Minecraft Dungeons
        //Game = "Battletoads", // Battletoads
        //Game = "TellMeWhy", // Tell Me Why
        //Game = "AgeEmpiresIIIDefinitiveEdition", // Age of Empires III: Definitive Edition
        //Game = "Psychonauts2", // Psychonauts 2
        //Game = "ForzaHorizon5", // Forza Horizon 5
        //Game = "HaloInfinite", // Halo Infinite
        //Game = "AsDuskFalls", // As Dusk Falls
        //Game = "AxiomVerge2", // Axiom Verge 2
        //Game = "Grounded", // Grounded
        //Game = "AgeEmpiresIVAnniversaryEdition", // Age of Empires IV: Anniversary Edition
        //Game = "Pentiment", // Pentiment
        //Game = "MinecraftLegends", // Minecraft Legends
        //Game = "AgeMythologyRetold", // Age of Mythology: Retold
        //Game = "AraHistoryUntold", // Ara: History Untold
        //Game = "MicrosoftFlightSimulator2024", // Microsoft Flight Simulator 2024
        //Game = "Avowed", // Avowed
        //Game = "SouthMidnight", // South of Midnight
        //Game = "HellbladeSenuaSSacrifice", // Hellblade: Senua's Sacrifice
        //Game = "GearsWarReloaded", // Gears of War: Reloaded
        //Game = "Keeper", // Keeper
        //Game = "NinjaGaiden4", // Ninja Gaiden 4
        //Game = "OuterWorlds2", // The Outer Worlds 2
        //Game = "Towerborne", // Towerborne
        //Game = "Kiln", // Kiln
        //Game = "ForzaHorizon6", // Forza Horizon 6
        //Game = "HaloCampaignEvolved", // Halo: Campaign Evolved
        //Game = "MinecraftDungeonsII", // Minecraft Dungeons II
        //Game = "GearsWarEDay", // Gears of War: E-Day
        //Game = "ClockworkRevolution", // Clockwork Revolution
        //Game = "Senua", // Senua
        //Game = "Adera:R", // Adera [HitPoint Inc.]
        //Game = "Taptiles:R", // Taptiles [Arkadium]
        //Game = "Breeze:R", // Breeze [FOF Game]
        //Game = "ForzaMotorsport:R", // Forza Motorsport [Turn 10]
        //Game = "GameRoom:R", // Game Room [Games For Humans]
        //Game = "Fable:R", // Fable [Playground Games]
        //Game = "Whacked:R", // Whacked! [Backwards Lazy Studios]
        //Game = "HarborMaster:R", // Harbor Master [J1900 Games]
    };
#else
    public static GlobalOption Option = new() { };
#endif
    static readonly string[] FamilyIds = ["Arkane", "Beamdog", "Bethesda", "Bioware", "Black", "Blizzard", "Bohemia", "Bullfrog", "Bungie", "Capcom", "Cig", "CreativeAssembly", "Cryptic", "Crystal", "Crytek", "Cyanide", "DICE", "EA", "Epic", "Firaxis", "FourA", "Frictional", "FromSoftware", "Frontier", "Gamebryo", "HoYoverse", "ID", "IO", "IW", "Larian", "Lucas", "Monolith", "Mythic", "Nintendo", "Origin", "Paradox", "Red", "Remedy", "RenderWare", "Rockstar", "Ubisoft", "Uncore", "Unity", "Valve", "Volition", "Warhorse", "WB", "X2K", "Xbox"];
}
