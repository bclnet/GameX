__current__ = None
__title__ = "gamex"
__version__ = "0.0.1"
# __current__ = "Activision"
# __current__ = "ArcSystemWorks"
# __current__ = "Asobo"
# __current__ = "BandaiNamco"
# __current__ = "Behaviour"
# __current__ = "Bloober"
# __current__ = "Bohemia"
# __current__ = "Capcom"
# __current__ = "Cig"
# __current__ = "CoffeeStain"
# __current__ = "Crytek"
# __current__ = "Disney"
# __current__ = "EA"
# __current__ = "Embracer"
# __current__ = "Epic"
# __current__ = "Falcom"
# __current__ = "Frictional"
# __current__ = "Frontier"
# __current__ = "Gamebryo"
# __current__ = "GoldenArc"
# __current__ = "HoYoverse"
# __current__ = "Indie"
# __current__ = "Interplay"
# __current__ = "IntiCreates"
# __current__ = "IO"
# __current__ = "Kadokawa"
# __current__ = "KoeiTecmo"
# __current__ = "Konami"
# __current__ = "Krafton"
# __current__ = "Larian"
# __current__ = "Level5"
# __current__ = "Marvelous"
# __current__ = "Nacon"
# __current__ = "NCSoft"
# __current__ = "NetEase"
# __current__ = "Nexon"
# __current__ = "Nintendo"
# __current__ = "NipponIchi"
# __current__ = "Paradox"
# __current__ = "PearlAbyss"
# __current__ = "PlatinumGames"
# __current__ = "Red"
# __current__ = "Remedy"
# __current__ = "RenderWare"
# __current__ = "Saber"
# __current__ = "Sega"
# __current__ = "Smilegate"
# __current__ = "SNK"
# __current__ = "Sony"
# __current__ = "SquareEnix"
# __current__ = "TakeTwo"
# __current__ = "Team17"
# __current__ = "Tencent"
# __current__ = "Ubisoft"
# __current__ = "Uncore"
# __current__ = "Unity"
# __current__ = "Valve"
# __current__ = "WayForward"
# __current__ = "WB"
# __current__ = "Xbox"
# __current__ = "ZeniMax"

class GlobalOption:
    def __init__(self, Engine:str=None, FindKey:str=None, Family:str=None, Game:str=None, Edition:str=None, ForcePath:str=None, ForceOpen:bool=False):
        self.Engine = Engine
        self.FindKey = FindKey
        self.Family = Family
        self.Game = Game
        self.Edition = Edition
        self.ForcePath = ForcePath
        self.ForceOpen = ForceOpen

match __current__:
    case 'Activision':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Activision",

            # Activision+Blizzard
            # Game = "SC", # StarCraft
            # Game = "D2R", # Diablo II: Resurrected
            #Missing: Game = "W3", # Warcraft III: Reign of Chaos
            # Game = "WOW", # World of Warcraft
            #Missing: Game = "WOWC", # World of Warcraft: Classic
            # Game = "SC2", # StarCraft II: Wings of Liberty
            # Game = "D3", # Diablo III
            # Game = "HS", # Hearthstone
            # Game = "HOTS", # Heroes of the Storm
            # Game = "DI", # Diablo Immortal
            # Game = "OW2", # Overwatch 2
            # Game = "D4", # Diablo IV

            # Activision+IW
            Game = "COD", # Call of Duty - IWD
            # Game = "COD2", # Call of Duty 2 - IWD
            # Game = "COD4", # Call of Duty 4: Modern Warfare - IWD, FF
            # Game = "WaW", # Call of Duty: World at War - IWD, FF
            # Game = "MW2", # Call of Duty: Modern Warfare 2
            # Game = "MW3", # Call of Duty: Call of Duty: Modern Warfare 3
            # Game = "MW3", # Call of Duty: Modern Warfare 3
            # Game = "WWII", # Call of Duty: WWII
            # Game = "BO4", # Call of Duty Black Ops 4
            # Game = "BOCW", # Call of Duty Black Ops Cold War
            # Game = "Vanguard", # Call of Duty Vanguard

            # Activision
            # Game = "#COD3", # Call of Duty 3 - XBOX only
            # Game = "COD:BO", # Call of Duty: Black Ops - IWD, FF
            # Game = "COD:BO2", # Call of Duty: Black Ops 2 - FF
            # Game = "COD:AW", # Call of Duty: Advanced Warfare
            # Game = "COD:BO3", # Call of Duty: Black Ops III - XPAC,FF
        )
    case 'ArcSystemWorks':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "ArcSystemWorks",
        )
    case 'Asobo':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Asobo",
        )
    case 'BandaiNamco':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "BandaiNamco",
        )
    case 'Behaviour':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Behaviour",
        )
    case 'Bloober':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Bloober",
        )
    case 'Bohemia':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Bohemia",
            #Game = "FTaFFIaN", # Fairy Tale about Father Frost, Ivan and Nastya
            #Game = "OF", # Operation Flashpoint: Cold War Crisis
            #Game = "A", # Arma: Armed Assault
            #Game = "A2", # Arma 2
            #Game = "A2:OA", # Arma 2: Operation Arrowhead
            #Game = "TOH", # Take On Helicopters
            #Game = "MM2", # Memento Mori 2: Guardians of Immortality
            #Game = "CC:GM", # Carrier Command: Gaea Mission
            #Game = "AT", # Arma Tactics [unity]
            #Game = "A3", # Arma 3
            #Game = "TOM", # Take On Mars
            #Game = "DZ", # DayZ
            #Game = "V", # Vigor
            #Game = "YL", # Ylands [unity]
            #Game = "AR", # Arma Reforger
            #Game = "SYR", # Someday You'll Return [unreal]
            #Game = "SL", # Silica
            #Game = "AG:R", # Argo [RocRac]
        )
    case 'Capcom':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Capcom",

            # Capcom+0-D
            Game = "CAS", # [Kpka] Capcom Arcade Stadium
            # Game = "Fighting:C", # [] Capcom Fighting Collection
            # Game = "DV", # Dark Void
            # Game = "DV:Z", # Dark Void Zero
            # Game = "DR", # Dead Rising
            # Game = "DR2", # Dead Rising 2
            # Game = "DR2:OtR", # Dead Rising 2: Off the Record
            # Game = "DR3", # Dead Rising 3
            # Game = "DR4", # Dead Rising 4
            # Game = "DMC3:S", # XX
            # Game = "DMC4:S", # XX
            # Game = "DMC5", # XX
            # Game = "DMC:HD", # XX
            # Game = "DT:R", # XX

            # Capcom+E-L
            # Game = "GNG:R", # Ghosts 'n Goblins Resurrection

            # Capcom+M
            # Game = "MM:LC", # Mega Man Legacy Collection
            # Game = "MM:LC2", # Mega Man Legacy Collection 2
            # Game = "MM:XD", # Mega Man X DiVE [Unity]
            # Game = "MMZX:LC", # Mega Man Zero/ZX Legacy Collection
            # Game = "MHR", # Monster Hunter Rise
            # Game = "MH:S2", # Monster Hunter Stories 2: Wings of Ruin
            # Game = "Mercs:PP", # MERCS

            # Capcom+N-R
            # Game = "PWAA:T", # Phoenix Wright: Ace Attorney Trilogy
            # Game = "RDR2", # Red Dead Redemption 2
            # Game = "RER", # Resident Evil Resistance
            # Game = "RE:RV", # Resident Evil Re:Verse

            # Capcom+T-Z
            # Game = "Disney:AC", # The Disney Afternoon Collection
            # Game = "TGAA:C", # The Great Ace Attorney Chronicles
            # Game = "USF4", # Ultra Street Fighter IV
            # Game = "Turok:DH", # Turok

            # Capcom
            # Game = "BionicCommando", # Bionic Commando (2009 video game)
            # Game = "BionicCommando:R", # Bionic Commando Rearmed
            # Game = "Arcade:S", # Capcom Arcade 2nd Stadium
            # Game = "BEU:B", # Capcom Beat 'Em Up Bundle
            # Game = "DMC:DMC", # XX
            # Game = "Dragon", # XX
        )
    case 'Cig':
        option = GlobalOption(
            # ForcePath = "app:DataForge",
            # ForcePath = "app:StarWords",
            # ForcePath = "app:Subsumption",
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Cig",
            Game = "StarCitizen", # Star Citizen
        )
    case 'CoffeeStain':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "CoffeeStain",
        )
    case 'Crytek':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:1",
            Family = "Crytek",
            # Game = "FarCry", # Far Cry
            # Game = "CrysisWarhead", # Crysis Warhead
            Game = "FarCry2", # Far Cry 2
            # Game = "Warface", # Warface: Clutch
            # Game = "FarCry3", # Far Cry 3
            # Game = "FarCry3:BD", # Far Cry 3 - Blood Dragon
            # Game = "Ryse", # Ryse: Son of Rome
            # Game = "FarCry4", # Far Cry 4
            # Game = "ArcheAge", # ArcheAge
            # Game = "MWO", # MechWarrior Online
            # Game = "FarCryP", # Far Cry Primal
            # Game = "Robinson", # Robinson: The Journey
            # Game = "FarCry5", # Far Cry 5
            # Game = "Snow", # SNOW - The Ultimate Edition
            # Game = "FarCryND", # Far Cry New Dawn
            # Game = "Hunt", # Hunt: Showdown 1896
            # Game = "Wolcen", # Wolcen: Lords of Mayhem
            # Game = "Crysis", # Crysis Remastered
            # Game = "Crysis2", # Crysis 2 Remastered
            # Game = "Crysis3", # Crysis 3 Remastered
            # Game = "FarCry6", # Far Cry 6
        )
    case 'Disney':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Disney",

            # Disney+Lucas
            # Game = "PP", # PHM Pegasus
            Game = "MM", # Maniac Mansion - Scumm
            # Game = "SF", # Strike Fleet
            # Game = "B1942", # Battlehawks 1942
            # Game = "ZMatAM", # Zak McKracken and the Alien Mindbenders - Scumm
            # Game = "IJatLC:TAG", # Indiana Jones and the Last Crusade: The Action Game
            # Game = "IJatLC", # Indiana Jones and the Last Crusade: The Graphic Adventure
            # Game = "TFH", # Their Finest Hour
            # Game = "TFM:V1", # Their Finest Missions: Volume One
            # Game = "L", # Loom
            # Game = "M", # Masterblazer
            # Game = "NS", # Night Shift
            # Game = "SWotL", # Secret Weapons of the Luftwaffe
            # Game = "MI2:LR", # Monkey Island 2: LeChuck's Revenge
            # Game = "IJatFoA", # Indiana Jones and the Fate of Atlantis
            # Game = "SW:XW", # Star Wars: X-Wing
            # Game = "DotT", # Day of the Tentacle - Missing
            # Game = "ZAMN", # Zombies Ate My Neighbors
            # Game = "SaMHtR", # Sam & Max Hit the Road
            # Game = "SWC", # Star Wars Chess
            # Game = "SW:TF", # Star Wars: TIE Fighter
            # Game = "GP", # Ghoul Patrol
            # Game = "SW:DF", # Star Wars: Dark Forces
            # Game = "FT", # Full Throttle
            # Game = "TD", # The Dig
            # Game = "SW:RA2", # Star Wars: Rebel Assault II: The Hidden Empire
            # Game = "IJaHDA", # Indiana Jones and His Desktop Adventures
            # Game = "A", # Afterlife
            # Game = "MatRotM", # Mortimer and the Riddles of the Medallion
            # Game = "SW:SotE", # Star Wars: Shadows of the Empire
            # Game = "SW:YS", # Star Wars: Yoda Stories
            # Game = "O", # Outlaws
            # Game = "SW:XvT", # Star Wars: X-Wing vs. TIE Fighter
            # Game = "SWJK:DF2", # Star Wars Jedi Knight: Dark Forces II
            # Game = "MSW", # Monopoly Star Wars
            # Game = "TCoMI", # The Curse of Monkey Island
            # Game = "SWJK:MotS", # Star Wars Jedi Knight: Mysteries of the Sith
            # Game = "SW:R", # Star Wars: Rebellion
            # Game = "SW:BtM", # Star Wars: Behind the Magic
            # Game = "SW:DW", # Star Wars: DroidWorks
            # Game = "GF", # Grim Fandango
            # Game = "SW:RS", # Star Wars: Rogue Squadron
            # Game = "SW:XA", # Star Wars: X-Wing Alliance
            # Game = "SW1:TPM", # Star Wars Episode I: The Phantom Menace
            # Game = "SW1:R", # Star Wars Episode I: Racer
            # Game = "SW1:TGF", # Star Wars Episode I: The Gungan Frontier
            # Game = "SW:YCAC", # Star Wars: Yoda's Challenge Activity Center
            # Game = "SW:PD", # Star Wars: Pit Droids
            # Game = "IJatIM", # Indiana Jones and the Infernal Machine
            # Game = "SW:FC", # Star Wars: Force Commander
            # Game = "EfMI", # Escape from Monkey Island
            # Game = "SW:S", # Star Wars: Starfighter
            # Game = "SWGB", # Star Wars: Galactic Battlegrounds
            # Game = "SWJK2:JO", # Star Wars Jedi Knight II: Jedi Outcast
            # Game = "IJatET", # Indiana Jones and the Emperor's Tomb
            # Game = "SWG", # Star Wars Galaxies (closed)
            # Game = "SW:KotOR", # Star Wars: Knights of the Old Republic
            # Game = "SWJK:JA", # Star Wars Jedi Knight: Jedi Academy
            # Game = "AaD", # Armed and Dangerous
            # Game = "SW:B", # Star Wars: Battlefront
            # Game = "SW:KotOR2", # Star Wars Knights of the Old Republic II: The Sith Lord
            # Game = "SW:RC", # Star Wars: Republic Commando
            # Game = "SW:B2", # Star Wars: Battlefront II
            # Game = "SW:EaW", # Star Wars: Empire at War
            # Game = "T:OtR", # Thrillville: Off the Rails
            # Game = "LSW:TCS", # Lego Star Wars: The Complete Saga
            # Game = "LIJ:TOA", # Lego Indiana Jones: The Original Adventures
            # Game = "SW:TFU", # Star Wars: The Force Unleashed
            # Game = "ToMI", # Tales of Monkey Island
            # Game = "TSoMI:SE", # The Secret of Monkey Island: Special Edition
            # Game = "SWTCW:RH", # Star Wars: The Clone Wars - Republic Heroes
            # Game = "LU", # Lucidity
            # Game = "LIJ2:TAC", # Lego Indiana Jones 2: The Adventure Continues
            # Game = "MI2SE:LCR", # Monkey Island 2 Special Edition: LeChuck's Revenge
            # Game = "SW:TFU2", # Star Wars: The Force Unleashed II
            # Game = "LS3:TCW", # Lego Star Wars III: The Clone Wars
            # Game = "SW:TOR", # Star Wars: The Old Republic
        )
    case 'EA':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "EA",

            # EA+Bioware
            # Game = "SS", # Shattered Steel [BioWare]
            # Game = "BG", # Baldur's Gate [BioWare]
            # Game = "MDK2", # MDK2 [BioWare]
            # Game = "BG2", # Baldur's Gate II: Shadows of Amn [BioWare]
            # Game = "NWN", # Neverwinter Nights [BioWare]
            # Game = "KotOR", # Star Wars: Knights of the Old Republic [BioWare]
            # Game = "JE", # Jade Empire [BioWare]
            # Game = "ME", # Mass Effect [BioWare]
            # Game = "NWN2", # Neverwinter Nights 2 [BioWare]
            # Game = "DA:O", # Dragon Age: Origins [BioWare]
            # Game = "ME2", # Mass Effect 2 [BioWare]
            # Game = "DA2", # Dragon Age II [BioWare]
            # Game = "SWTOR", # Star Wars: The Old Republic [BioWare]
            # Game = "ME3", # Mass Effect 3 [BioWare]
            # Game = "DA:I", # Dragon Age: Inquisition [BioWare]
            # Game = "ME:A", # Mass Effect: Andromeda [BioWare]
            # Game = "A", # Anthem [BioWare]
            # Game = "ME:LE", # Mass Effect: Legendary Edition [BioWare]

            # EA+Bullfrog
            # Game = "P", # Populous [Bullfrog]
            # Game = "P2", # Populous II: Trials of the Olympian Gods [Bullfrog]
            # Game = "S", # Syndicate [Bullfrog]
            # Game = "MC", # Magic Carpet [Bullfrog]
            # Game = "TP", # Theme Park [Bullfrog]
            # Game = "MC2", # Magic Carpet 2 [Bullfrog]
            # Game = "S2", # Syndicate Wars [Bullfrog]
            # Game = "TH", # Theme Hospital [Bullfrog]
            # Game = "DK", # Dungeon Keeper [Bullfrog]
            # Game = "P3", # Populous: The Beginning [Bullfrog]
            # Game = "DK2", # Dungeon Keeper 2 [Bullfrog]
            # Game = "PS:SH", # Psycho Santa [Shadow Hand Games] [Bullfrog]
            # Game = "GeneWars", # GeneWars [Bullfrog]

            # EA+DICE
            # Game = "Battlefield6", # Battlefield 6
            # Game = "BattlefieldHardline", # Battlefield Hardline
            # Game = "Motorhead", # Motorhead [DICE]
            # Game = "BF2", # Battlefield 2 [DICE]
            # Game = "MiE", # Mirror's Edge [DICE]
            # Game = "BF:BC2", # Battlefield: Bad Company 2 [DICE]
            # Game = "BF3", # Battlefield 3 [DICE]
            # Game = "BF4", # Battlefield 4 [DICE]
            # Game = "BattlefieldHardline", # Battlefield Hardline [DICE]
            # Game = "SWB", # Star Wars Battlefront [DICE]
            # Game = "MEC", # Mirror's Edge Catalyst [DICE]
            # Game = "BF1", # Battlefield 1 [DICE]
            # Game = "SWB2", # Star Wars Battlefront II [DICE]
            # Game = "BFV", # Battlefield V [DICE]
            # Game = "BF2042", # Battlefield 2042 [DICE]
            # Game = "Battlefield6", # Battlefield 6 [DICE]

            # EA+EA
            # Game = "MULE", # M.U.L.E.
            # Game = "TimothyLearySMindMirror", # Timothy Leary's Mind Mirror
            # Game = "TKO", # TKO
            # Game = "TrainEscapeNormandy", # The Train: Escape to Normandy
            # Game = "ZanyGolf", # Zany Golf
            # Game = "BattleSquadron", # Battle Squadron
            # Game = "BattleChessIIChineseChess", # Battle Chess II: Chinese Chess
            # Game = "RiskyWoods", # Risky Woods
            # Game = "Noctropolis", # Noctropolis
            # Game = "Cyberia", # Cyberia
            # Game = "CommandConquerRemasteredCollection", # Command & Conquer Remastered Collection
            # Game = "RiskFactions", # Risk: Factions
            # Game = "RocketArena", # Rocket Arena
            # Game = "Nox", # Nox
            # Game = "MaddenNFL21", # Madden NFL 21
            # Game = "StarWarsSquadrons", # Star Wars: Squadrons
            # Game = "SidMeierSAlphaCentauriPlanetaryPack", # Sid Meier's Alpha Centauri Planetary Pack
            # Game = "CommandConquer4TiberianTwilight", # Command & Conquer 4: Tiberian Twilight
            # Game = "ItTakesTwo", # It Takes Two
            # Game = "KnockoutCity", # Knockout City
            # Game = "MaddenNFL22", # Madden NFL 22
            # Game = "LostRandom", # Lost in Random
            # Game = "FIFA22", # FIFA 22
            # Game = "DeathSpank", # DeathSpank
            # Game = "DragonSLair", # Dragon's Lair
            # Game = "MaddenNFL23", # Madden NFL 23
            # Game = "Shank", # Shank
            # Game = "WildHearts", # Wild Hearts
            # Game = "EASportsPGATour", # EA Sports PGA Tour
            # Game = "SuperMegaBaseball4", # Super Mega Baseball 4
            # Game = "MaddenNFL24", # Madden NFL 24
            # Game = "ImmortalsAveum", # Immortals of Aveum
            # Game = "EASportsFC24", # EA Sports FC 24
            # Game = "TalesKenzeraZau", # Tales of Kenzera: Zau
            # Game = "DeltaForceLandWarrior", # Delta Force: Land Warrior
            # Game = "FIFAManager11", # FIFA Manager 11
            # Game = "EASportsFC25", # EA Sports FC 25
            # Game = "SplitFiction", # Split Fiction
            # Game = "EASportsFC26", # EA Sports FC 26
            # Game = "PlantsVsZombiesReplanted", # Plants vs. Zombies: Replanted
            # Game = "EASportsCollegeFootball27", # EA Sports College Football 27
            # Game = "DeadSpace2", # Dead Space 2
            # Game = "Bulletstorm", # Bulletstorm
            # Game = "EASportsFC27", # EA Sports FC 27
            # Game = "Crysis2", # Crysis 2
            # Game = "SubCommand", # Sub Command
            # Game = "Shift2Unleashed", # Shift 2: Unleashed
            # Game = "AliceMadnessReturns", # Alice: Madness Returns
            # Game = "Immortal", # The Immortal
            # Game = "Comanche4", # Comanche 4
            # Game = "CommandConquerRenegade", # Command & Conquer: Renegade
            # Game = "KingdomsAmalurReckoning", # Kingdoms of Amalur: Reckoning
            # Game = "Shank2", # Shank 2
            # Game = "Warp", # Warp
            # Game = "CommandConquerTiberiumAlliances", # Command & Conquer: Tiberium Alliances
            # Game = "TyTasmanianTiger", # Ty the Tasmanian Tiger
            # Game = "DeadSpace3", # Dead Space 3
            # Game = "Crysis3", # Crysis 3
            # Game = "CommandConquerGenerals", # Command & Conquer: Generals
            # Game = "Bejeweled3", # Bejeweled 3
            # Game = "CommandConquerGeneralsZeroHour", # Command & Conquer: Generals – Zero Hour
            # Game = "FreedomFighters", # Freedom Fighters
            # Game = "NeedSpeed", # Need for Speed
            # Game = "Unravel", # Unravel
            # Game = "AloneDark2", # Alone in the Dark 2
            # Game = "NeedSpeedPayback", # Need for Speed Payback
            # Game = "Fe", # Fe
            # Game = "KnightsHonor", # Knights of Honor
            # Game = "WayOut", # A Way Out
            # Game = "UnravelTwo", # Unravel Two
            # Game = "MedalHonorPacificAssault", # Medal of Honor: Pacific Assault
            # Game = "SeaSolitude", # Sea of Solitude
            # Game = "PlantsVsZombiesBattleNeighborville", # Plants vs. Zombies: Battle for Neighborville
            # Game = "MotoRacer", # Moto Racer
            # Game = "WarhammerDarkOmen", # Warhammer: Dark Omen
            # Game = "MotoRacer2", # Moto Racer 2
            # Game = "CommandConquer3TiberiumWars", # Command & Conquer 3: Tiberium Wars
            # Game = "LandsLoreIII", # Lands of Lore III
            # Game = "MedalHonorAirborne", # Medal of Honor: Airborne
            # Game = "MySims", # MySims
            # Game = "F22Lightning3", # F-22 Lightning 3
            # Game = "Crysis", # Crysis
            # Game = "DeltaForce2", # Delta Force 2
            # Game = "CommandConquer3KaneSWrath", # Command & Conquer 3: Kane's Wrath
            # Game = "CommandConquerRedAlert3", # Command & Conquer: Red Alert 3
            # Game = "MySimsKingdom", # MySims Kingdom
            # Game = "FIFAManager09", # FIFA Manager 09
            # Game = "NeedSpeedUndercover", # Need for Speed: Undercover
            # Game = "CommandConquerRedAlert3Uprising", # Command & Conquer: Red Alert 3 – Uprising
            # Game = "BattleForge", # BattleForge
            # Game = "Sims3", # The Sims 3
            # Game = "NeedSpeedShift", # Need for Speed: Shift
            # Game = "BrTalLegend", # Brütal Legend
            # Game = "JewelQuestMysteries", # Jewel Quest Mysteries
            # Game = "Auditorium", # Auditorium
            # Game = "Saboteur", # The Saboteur

            # EA+FullCircle
            # EA+Motive

            # EA+Mythic
            # Game = "RM", # Rolemaster: Magestorm [Mythic]
            # Game = "AO", # Aliens Online [Mythic]
            # Game = "GO", # Godzilla Online [Mythic]
            # Game = "DAoC", # Dark Age of Camelot [Mythic]
            # Game = "WAR", # Warhammer Online: Age of Reckoning [Mythic]
            # Game = "UO:SA", # Ultima Online: Stygian Abyss [Mythic]

            # EA+Origin
            # Game = "U8", # Ultima 8 [Origin]
            # Game = "UO", # Ultima Online [Origin]
            # Game = "U9", # Ultima IX [Origin]
            # Game = "Windwalker:R", # Windwalker [Rev Dev Studios] [Origin]

            # EA+PopCap
        )
    case 'Embracer':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:0",
            Family = "Embracer",

            # Embracer+Aspyr

            # Embracer+Beamdog
            #Game = "MDK2:HD", # MDK2 HD [Beamdog]
            #Game = "BG:EE", # Baldur's Gate: Enhanced Edition [Beamdog]
            #Game = "BG2:EE", # Baldur's Gate II: Enhanced Edition [Beamdog]
            Game = "ID:EE", # Icewind Dale: Enhanced Edition [Beamdog]
            #Game = "P:TEE", # Planescape: Torment Enhanced Edition [Beamdog]
            #Game = "NWN:EE", # Neverwinter Nights: Enhanced Edition [Beamdog]
            #Game = "AA", # Neverwinter Nights: Enhanced Edition [Beamdog]
            #Game = "M", # Mythforce [Beamdog]

            # Embracer+Crystal
            # Game = "CnB", # Crash 'n Burn [Crystal]
            # Game = "TE", # Total Eclipse [Crystal]
            # Game = "OWI", # Off-World Interceptor [Crystal]
            # Game = "SS", # Samurai Shodown [Crystal]
            # Game = "Horde", # The Horde [Crystal]
            # Game = "SC2", # Star Control II [Crystal]
            # Game = "SE", # Solar Eclipse [Crystal]
            # Game = "SNJ95", # Slam 'N Jam '95 [Crystal]
            # Game = "Gex", # Gex [Crystal]
            # Game = "SNJ96", # Slam 'N Jam '96 Featuring Magic & Kareem [Crystal]
            # Game = "3DBB", # 3D Baseball [Crystal]
            # Game = "BD", # Blazing Dragons [Crystal]
            # Game = "P1", # Pandemonium [Crystal]
            # Game = "LoK:BO", # Blood Omen: Legacy of Kain [Crystal]
            # Game = "P2", # Pandemonium 2 [Crystal]
            # Game = "Gex:2", # Gex: Enter the Gecko [Crystal]
            # Game = "Akuji", # Akuji the Heartless [Crystal]
            # Game = "Gex:3", # Gex 3: Deep Cover Gecko [Crystal]
            # Game = "LoK:SR", # Legacy of Kain: Soul Reaver [Crystal]
            # Game = "WDW", # Walt Disney World Quest: Magical Racing Tour [Crystal]
            # Game = "102D", # 102 Dalmatians: Puppies to the Rescue [Crystal]
            # Game = "LoK:SR2", # Soul Reaver 2 [Crystal]
            # Game = "MDR", # Mad Dash Racing [Crystal]
            # Game = "LoK:BO2", # Blood Omen 2 [Crystal]
            # Game = "LoK:D", # Legacy of Kain: Defiance [Crystal]
            # Game = "Whip", # Whiplash [Crystal]
            # Game = "PSB", # Project: Snowblind [Crystal]
            # Game = "TR:L", # Tomb Raider: Legend [Crystal]
            # Game = "TR:A", # Tomb Raider: Anniversary [Crystal]
            # Game = "TR:U", # Tomb Raider: Underworld [Crystal]
            # Game = "LC:GoL", # Lara Croft and the Guardian of Light [Crystal]
            # Game = "TR:2013", # Tomb Raider [Crystal]
            # Game = "LC:ToO", # Lara Croft and the Temple of Osiris [Crystal]
            # Game = "LC:RR", # Lara Croft: Relic Run [Crystal]
            # Game = "TR:R", # Rise of the Tomb Raider [Crystal]
            # Game = "TR:S", # Shadow of the Tomb Raider [Crystal]
            # Game = "Avengers", # Marvel's Avengers [Crystal]
            # Game = "TR:TBA", # Tomb Raider: Legacy of Atlantis [Crystal]
            # Game = "PDark", # Perfect Dark [Crystal]

            # Embracer+EidosMontreal

            # Embracer+PiranhaBytes

            # Embracer+Plaion

            # Embracer+THQNordic

            # Embracer+Volition
            # Game = "D", # Descent [Volition]
            # Game = "D2", # Descent II [Volition]
            # Game = "FS", # Descent: FreeSpace - The Great War [Volition]
            # Game = "FS2", # FreeSpace 2 [Volition]
            # Game = "S", # Summoner [Volition]
            # Game = "RF", # Red Faction [Volition]
            # Game = "S2", # Summoner 2 [missing] [Volition]
            # Game = "RF2", # Red Faction II [Volition]
            # Game = "TP", # The Punisher [missing] [Volition]
            # Game = "SR06", # Saints Row [missing] [Volition]
            # Game = "SR2", # Saints Row 2 [Volition]
            # Game = "RF:G", # Red Faction: Guerrilla [Volition]
            # Game = "RF:A", # Red Faction: Armageddon [Volition]
            # Game = "SR3", # Saints Row: The Third [Volition]
            # Game = "SR4", # Saints Row IV [Volition]
            # Game = "D3", # Saints Row 2 [Volition]
            # Game = "SR:G", # Descent 3 [Volition]
            # Game = "AoM", # Agents of Mayhem [Volition]
            # Game = "RF:GR", # Red Faction: Guerrilla Re-Mars-tered [Volition]
            # Game = "SR", # Saints Row [Volition]

            # Embracer+Warhorse
            # Game = "KC:D", # Kingdom Come: Deliverance [Warhorse]
            # Game = "KC:D2", # Kingdom Come: Deliverance II [Warhorse]

            # Embracer+X4A
            # Game = "M2033", # Metro 2033 [X4A]
            # Game = "M2033:R", # Metro 2033 Redux [X4A]
            # Game = "M:LL:R", # Metro: Last Light Redux [X4A]
            # Game = "ME", # Metro Exodus [X4A]
            # Game = "ME:EE", # Metro Exodus Enhanced Edition [X4A]
            # Game = "M2039", # Metro 2039 [X4A]
        )
    case 'Epic':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Epic",
            Game = "UE1", # Unreal
            # Game = "BioShock", # BioShock
            # Game = "BioShockR", # BioShock Remastered
            # Game = "BioShock2", # BioShock 2
            # Game = "BioShock2R", # BioShock 2 Remastered
            # Game = "BioShock:Inf", # BioShock Infinite
        )
    case 'Falcom':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Falcom",
        )
    case 'Frictional':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Frictional",
            # Game = "P:O", # Penumbra: Overture
            # Game = "P:BP", # Penumbra: Black Plague
            # Game = "P:R", # Penumbra: Requiem
            # Game = "A:TDD", # Amnesia: The Dark Descent
            # Game = "A:AMFP", # Amnesia: A Machine for Pigs
            # Game = "SOMA", # SOMA
            # Game = "A:R", # Amnesia: Rebirth
        )
    case 'Frontier':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Frontier",
            Game = "ED"
        )
    case 'Gamebryo':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Gamebryo",
            Game = "XX"
        )
    case 'GoldenArc':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:1",
            Family = "GoldenArc",

            # GoldenArc+ArcGames
            # Game = "PW:I", # Perfect World International [Perfect World]
            # Game = "EtherSaga", # Ether Saga Online [Perfect World]
            # Game = "JD", # Jade Dynasty [Perfect World]
            # Game = "BotI", # Battle of the Immortals [Perfect World]
            # Game = "ChiBi", # Heroes of Three Kingdoms [Perfect World]
            # Game = "FSW", # Forsaken World [Perfect World]
            # Game = "RH", # Rusty Hearts [Stairway Games]
            # Game = "WotI", # War of the Immortals [Perfect World]
            # Game = "BL:R", # Blacklight: Retribution [Zombie Studios]
            # Game = "EK", # Elemental Kingdoms [Perfect World]
            # Game = "Fortuna", # Fortuna [Perfect World]
            # Game = "SWO", # Swordsman Online [Perfect World]
            # Game = "Gigantic", # Gigantic [Motiga]
            # Game = "LL", # Livelock [Tuque Games]
            # Game = "Hob", # Hob [Runic Games]
            # Game = "HAND", # Have a Nice Death [Magic Design Studios]
            # Game = "UFO", # UFO: Unidentified Falling Objects [Andrew Morrish]
            # Game = "Gigantic:RE", # Gigantic: Rampage Edition [Abstraction Games]
            # Game = "HLB", # Hyper Light Breaker [Heart Machine]
            # Game = "CnC", # Chip 'N Clawz vs. The Brainioids [Snapshot Games]
            # Game = "Frosthaven", # Frosthaven [Snapshot Games]
            # Game = "OotSS", # Order of the Sinking Star [Thekla, Inc.]
            # Game = "LoMA", # Legend of Martial Arts [Perfect World]
            # Game = "AoH", # Arena of Heroes [Perfect World]

            # GoldenArc+Cryptic
            Game = "CO", # Champions Online [open, read]
            # Game = "STO", # Star Trek Online [open, read]
            # Game = "NVW", # Neverwinter [open, read]
        )
    case 'HoYoverse':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "HoYoverse",
            # Game = "ZZZ", # Zenless Zone Zero
        )
    case 'Indie':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Indie",
            # Indie+Drinkbox
            # Indie+Facepunch
            # Indie+HelloGames
            # Indie+StudioMDHR
            # Indie+Supergiant
            # Indie+TeamCherry
            # Indie+YachtClub
        )
    case 'Interplay':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Interplay",

            # Interplay+Black
            # Game = "Fallout", # Fallout
            # Game = "Fallout2", # Fallout 2
        )
    case 'IntiCreates':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "IntiCreates",
        )
    case 'IO':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "IO",
            # Game = "H:C47", # Hitman: Codename 47
            # Game = "H2:SA", # Hitman 2: Silent Assassin
            # Game = "FreedomFighters", # Freedom Fighters
            # Game = "H:Con", # Hitman: Contracts
            # Game = "H:BM", # Hitman: Blood Money
            # Game = "KL", # Kane & Lynch: Dead Men
            # Game = "MN", # Mini Ninjas
            # Game = "KL2", # Kane & Lynch 2: Dog Days
            # Game = "H:Abs", # Hitman: Absolution
            # Game = "H", # Hitman
            # Game = "H2", # Hitman 2
            # Game = "007:FL", # 007 First Light
            # Game = "H:CTR", # Hitman Classic Trilogy Remastered
        )
    case 'Kadokawa':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Kadokawa",

            # Kadokawa+FromSoftware
            # Game = "AC:LR", # Armored Core: Last Raven
            # Game = "CH", # Chromehounds
            # Game = "AC4", # Armored Core 4
            # Game = "NB", # Ninja Blade
            # Game = "DS2", # Dark Souls II
            # Game = "DS2:S", # Dark Souls II: Scholar of the First Sin
            # Game = "DS3", # Dark Souls III
            # Game = "Sekiro", # Sekiro: Shadows Die Twice
            # Game = "ER", # Elden Ring
            # Game = "AC6", # Armored Core VI: Fires of Rubicon
            # Game = "ER:NR", # Elden Ring Nightreign
        )
    case 'KoeiTecmo':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "KoeiTecmo",
        )
    case 'Konami':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Konami",
        )
    case 'Krafton':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Krafton",
            # Krafton+Tango
        )
    case 'Larian':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Larian",
            # Game = "DD", # Divine Divinity
            # Game = "BD", # Beyond Divinity
            # Game = "D2", # Divinity II: Ego Draconis
            # Game = "D:DC", # Divinity: Dragon Commander
            # Game = "DOS2", # Divinity: Original Sin II
            # Game = "BG3", # Baldur's Gate 3
        )
    case 'Level5':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Level5",
        )
    case 'Marvelous':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Marvelous",
        )
    case 'Nacon':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Nacon",

            # Nacon+Cyanide
            # Game = "Werewolf:TA", # Werewolf: The Apocalypse - Earthblood

            # Nacon
            # Game = "Council", # Council
        )
    case 'NCSoft':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "NCSoft",
        )
    case 'NetEase':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "NetEase",
        )
    case 'Nexon':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Nexon",
        )
    case 'Nintendo':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Nintendo",
            # Game = "XX", # XX
        )
    case 'NipponIchi':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "NipponIchi",
        )
    case 'Paradox':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Paradox",
            # Game = "EuropaUniversalis", # Europa Universalis
            # Game = "EuropaUniversalisII", # Europa Universalis II
            # Game = "HoI", # Hearts of Iron
            # Game = "EU3", # Europa Universalis III
            # Game = "HoI3", # Hearts of Iron III
            # Game = "V2", # Victoria II
            # Game = "Sengoku", # Sengoku
            # Game = "CK2", # Crusader Kings II
            # Game = "MotE", # March of the Eagles
            # Game = "EU4", # Europa Universalis IV
            # Game = "Stellaris", # Stellaris
            # Game = "HoI4", # Hearts of Iron IV
            # Game = "IR", # Imperator: Rome
            # Game = "CK3", # Crusader Kings III
            # Game = "V3", # Victoria 3
            # Game = "EU5", # Europa Universalis V
        )
    case 'PearlAbyss':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "PearlAbyss",
        )
    case 'PlatinumGames':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "PlatinumGames",
        )
    case 'Red':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Red",
            Game = "Witcher", # The Witcher Enhanced Edition
            # Game = "Witcher2", # The Witcher 2
            # Game = "Witcher3", # The Witcher 3: Wild Hunt
            # Game = "CP77", # Cyberpunk 2077
            # Game = "Witcher4", # The Witcher 4 Polaris (future)
        )
    case 'Remedy':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Remedy",
            # Game = "MP", # Max Payne
            # Game = "MP2", # Max Payne 2: The Fall of Max Payne
            # Game = "AlanWake", # Alan Wake
            # Game = "DR:2011", # Death Rally
            # Game = "AlanWakeSAmericanNightmare", # Alan Wake's American Nightmare
            # Game = "FBC", # FBC: Firebreak
            # Game = "ControlResonant", # Control Resonant
        )
    case 'RenderWare':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "RenderWare",
            Game = "xx"
        )
    case 'Saber':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Saber",
        )
    case 'Sega':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Sega",

            # Sega+CreativeAssembly
            # Game = "RomeTotalWar", # Rome: Total War [Creative Assembly]
            # Game = "RomeTotalWarAlexander", # Rome: Total War: Alexander [Creative Assembly]
            # Game = "VikingBattleForAsgard", # Viking: Battle for Asgard [Creative Assembly]
            # Game = "TotalWarShogun2", # Total War: Shogun 2 [Creative Assembly]
            # Game = "TotalWarBattlesShogun", # Total War Battles: Shogun [Creative Assembly]
            # Game = "AlienIsolation", # Alien: Isolation [Creative Assembly]
            # Game = "TotalWarAttila", # Total War: Attila [Creative Assembly]
            # Game = "TotalWarArena", # Total War: Arena [Creative Assembly]
            # Game = "TotalWarWarhammer", # Total War: Warhammer [Creative Assembly]
            # Game = "TotalWarWarhammerII", # Total War: Warhammer II [Creative Assembly]
            # Game = "TotalWarThreeKingdoms", # Total War: Three Kingdoms [Creative Assembly]
            # Game = "TotalWarWarhammerIII", # Total War: Warhammer III [Creative Assembly]
            # Game = "TotalWarPharaoh", # Total War: Pharaoh [Creative Assembly]
            # Game = "AlienIsolation2", # Alien: Isolation 2 [Creative Assembly]
            # Game = "TotalWarWarhammer40000", # Total War: Warhammer 40,000 [Creative Assembly]
            # Game = "Hyenas", # Hyenas [Creative Assembly]
        )
    case 'Smilegate':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Smilegate",
        )
    case 'SNK':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "SNK",
        )
    case 'Sony':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Sony",

            # Sony+Bend
            # Sony+Bluepoint

            # Sony+Bungie
            # Game = "Destiny2", # Destiny 2 [Bungie]
            # Game = "Marathon:R", # Marathon [Bungie]

            # Sony+Firesprite
            # Sony+Guerrilla
            # Sony+Haven
            # Sony+Housemarque
            # Sony+Insomniac
            # Sony+MediaMolecule
            # Sony+NaughtyDog
            # Sony+Nixxes
            # Sony+Polyphony
            # Sony+SantaMonica
            # Sony+SuckerPunch
            # Sony+TeamAsobi
        )
    case 'SquareEnix':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "SquareEnix",
        )
    case 'TakeTwo':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "TakeTwo",

            # TakeTwo+Firaxis
            # Game = "UE1", # Unreal [Firaxis]
            # Game = "BioShock", # BioShock [Firaxis]
            # Game = "BioShockR", # BioShock Remastered [Firaxis]
            # Game = "BioShock2", # BioShock 2 [Firaxis]
            # Game = "BioShock2R", # BioShock 2 Remastered [Firaxis]
            # Game = "BioShock:Inf", # BioShock Infinite [Firaxis]

            # TakeTwo+Gearbox
            # TakeTwo+Hangar13

            # TakeTwo+Rockstar
            # Game = "GTA", # Grand Theft Auto [Rockstar]
            # Game = "MTM64", # Monster Truck Madness 64 [Rockstar]
            # Game = "GTA2", # Grand Theft Auto 2 [Rockstar]
            # Game = "CP77", # Cyberpunk 2077 [Rockstar]
            # Game = "EWJ3D", # Earthworm Jim 3D [Rockstar]
            # Game = "TSaD", # Thrasher: Skate and Destroy [Rockstar]
            # Game = "EK", # Evel Knievel [Rockstar]
            # Game = "AP:OB", # Austin Powers: Oh, Behave! [Rockstar]
            # Game = "AP:WtMUL", # Austin Powers: Welcome to My Underground Lair! [Rockstar]
            # Game = "MC:SR", # Midnight Club: Street Racing [Rockstar]
            # Game = "SR", # Smuggler's Run [Rockstar]
            # Game = "SH", # Surfing H3O [Rockstar]
            # Game = "ON", # Oni [Rockstar]
            # Game = "YDKJ", # You Don't Know Jack [Rockstar]
            # Game = "GTA3", # Grand Theft Auto III [Rockstar]
            # Game = "SR2", # Smuggler's Run 2: Hostile Territory [Rockstar]
            # Game = "MP", # Max Payne [Rockstar]
            # Game = "TIJ", # The Italian Job [Rockstar]
            # Game = "SoE", # State of Emergency [Rockstar]
            # Game = "SR:W", # Smuggler's Run: Warzones [Rockstar]
            # Game = "GTA:VC", # Grand Theft Auto: Vice City [Rockstar]
            # Game = "MC2", # Midnight Club II [Rockstar]
            # Game = "MP2", # Max Payne 2: The Fall of Max Payne [Rockstar]
            # Game = "MH", # Manhunt [Rockstar]
            # Game = "RDV", # Red Dead Revolver [Rockstar]
            # Game = "GTA:A", # Grand Theft Auto Advance [Rockstar]
            # Game = "GTA:SA", # Grand Theft Auto: San Andreas [Rockstar]
            # Game = "MC3:DE", # Midnight Club 3: DUB Edition [Rockstar]
            # Game = "TW", # The Warriors [Rockstar]
            # Game = "GTA:LCS", # Grand Theft Auto: Liberty City Stories [Rockstar]
            # Game = "MC3:DER", # Midnight Club 3: DUB Edition Remix [Rockstar]
            # Game = "RTT", # Rockstar Games Presents Table Tennis [Rockstar]
            # Game = "B", # Bully [Rockstar]
            # Game = "GTA:VCS", # Grand Theft Auto: Vice City Stories [Rockstar]
            # Game = "MH2", # Manhunt 2 [Rockstar]
            # Game = "B:SE", # Bully: Scholarship Edition [Rockstar]
            # Game = "GTA4", # Grand Theft Auto IV [Rockstar]
            # Game = "MC:LA", # Midnight Club: Los Angeles [Rockstar]
            # Game = "GTA:CW", # Grand Theft Auto: Chinatown Wars [Rockstar]
            # Game = "BTR", # Beaterator [Rockstar]
            # Game = "RDR", # Red Dead Redemption [Rockstar]
            # Game = "LAN", # L.A. Noire [Rockstar]
            # Game = "MP3", # Max Payne 3 [Rockstar]
            # Game = "GTA5", # Grand Theft Auto V [Rockstar]
            # Game = "GTAO", # Grand Theft Auto Online [Rockstar]
            # Game = "LAN:VR", # L.A. Noire: The VR Case Files [Rockstar]
            # Game = "RDR2", # Red Dead Redemption 2 [Rockstar]
            # Game = "RDO", # Red Dead Online [Rockstar]

            # TakeTwo+VisualConcepts

            # TakeTwo+X2K
            Game = "XX", # XX [X2K]
        )
    case 'Team17':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Team17",
        )
    case 'Tencent':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Tencent",

            # Tencent+Funcom

            # Tencent+GrindingGear

            # Tencent+Riot

            # Tencent+Supercell

            # Tencent+Techland
        )
    case 'Ubisoft':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Ubisoft",

            # Ubisoft+2010-2019
            # Game = "Intruder:S", # Intruder [Superboss Games]

            # Ubisoft+2020-present
            # Game = "Fred:R", # Fred [Regen]

            # Ubisoft
            # Game = "XX", # xx
        )
    case 'Uncore':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Uncore",
            Game = "APP" # Application
        )
    case 'Unity':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Unity",
            # Game = "AmongUs", # Among Us
            # Game = "Cities", # Cities: Skylines
            # Game = "Tabletop", # Tabletop Simulator
            # Game = "UBoat", # Destroyer: The U-Boat Hunter
            # Game = "7D2D", # 7 Days to Die
        )
    case 'Valve':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:0",
            Family = "Valve",
            # Game = "HL", # Half-Life
            # Game = "TF", # Team Fortress Classic
            # Game = "HL:OF", # Half-Life: Opposing Force
            # Game = "Ricochet", # Ricochet
            # Game = "CS", # Counter-Strike
            # Game = "DM", # Deathmatch Classic
            # Game = "HL:BS", # Half-Life: Blue Shift
            # Game = "DOD", # Day of Defeat
            # Game = "CS:CZ", # Counter-Strike: Condition Zero
            # Source
            # Game = "CS:Src", # Counter-Strike: Source
            Game = "HL:Src", # Half-Life: Source
            # Game = "HL2", # Half-Life 2
            # Game = "HL2:DM", # Half-Life 2: Deathmatch
            # Game = "DOD:Src", # Day of Defeat: Source
            # Game = "HL2:LC", # Half-Life 2: Lost Coast
            # Game = "HL:DM:Src", # Half-Life Deathmatch: Source
            # Game = "HL2:E1", # Half-Life 2: Episode One
            # Game = "HL2:E2", # Half-Life 2: Episode Two
            # Game = "Portal", # Portal
            # Game = "TF2", # Team Fortress 2
            # Game = "L4D", # Left 4 Dead
            # Game = "L4D2", # Left 4 Dead 2
            # Game = "AlienSwarm", # Alien Swarm
            # Game = "Portal2", # Portal 2
            # Source 2
            # Game = "CS2", # Counter-Strike: Global Offensive
            # Game = "D2", # Dota 2
            # Game = "CS:NZ", # Counter-Strike Nexon
            # Game = "TheLab:RR", # The Lab: Robot Repair
            # Game = "TheLab:SS", # The Lab: Secret Shop [!unity]
            # Game = "TheLab:TL", # The Lab: The Lab [!unity]
            # Game = "Artifact", # Artifact Classic
            # Game = "DU", # Dota Underlords
            # Game = "HL:A", # Half-Life: Alyx
            # Game = "ArtifactF", # Artifact Foundry
            # Game = "Aperture:DJ", # Aperture Desk Job
            # Game = "CodenameGordon", # Codename Gordon
            # Game = "GarrysMod", # Garry's Mod
            # Game = "Portal:SA", # Portal: Still Alive
            # Game = "Aperture:HL", # Aperture Hand Lab [!unity]
        )
    case 'WayForward':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "WayForward",
        )
    case 'WB':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "WB",

            # WB+Boston
            Game = "AC", # Asheron's Call [open, read, texture:GL]

            # WB+Monolith
            # Game = "FEAR", # F.E.A.R.
            # Game = "FEAR:EP", # F.E.A.R.: Extraction Point
            # Game = "FEAR:PM", # F.E.A.R.: Perseus Mandate
            # Game = "FEAR2", # F.E.A.R. 2: Project Origin
            # Game = "FEAR3", # F.E.A.R. 3
        )
    case 'Xbox':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:5",
            Family = "Xbox",
            # Game = "DungeonSiege", # Dungeon Siege
            # Game = "ImpossibleCreatures", # Impossible Creatures
            # Game = "Sudeki", # Sudeki
            # Game = "KingdomUnderFireCrusaders", # Kingdom Under Fire: The Crusaders
            # Game = "DungeonSiegeII", # Dungeon Siege II
            # Game = "FableLostChapters", # Fable: The Lost Chapters
            # Game = "KingdomUnderFireHeroes", # Kingdom Under Fire: Heroes
            # Game = "MutantStormReloaded", # Mutant Storm Reloaded
            # Game = "Braid", # Braid
            # Game = "KingdomKeflings", # A Kingdom for Keflings
            # Game = "DeathTank", # Death Tank
            # Game = "ToySoldiers", # Toy Soldiers
            # Game = "AlanWake", # Alan Wake
            # Game = "SnoopyFlyingAce", # Snoopy Flying Ace
            # Game = "AncientsOoga", # Ancients of Ooga
            # Game = "RocketRiot", # Rocket Riot
            # Game = "FableIII", # Fable III
            # Game = "PinballFX2", # Pinball FX2
            # Game = "WorldKeflings", # A World of Keflings
            # Game = "Torchlight", # Torchlight
            # Game = "DishwasherVampireSmile", # The Dishwasher: Vampire Smile
            # Game = "IronBrigade", # Iron Brigade
            # Game = "MsSplosionMan", # Ms. Splosion Man
            # Game = "InsanelyTwistedShadowPlanet", # Insanely Twisted Shadow Planet
            # Game = "AgeEmpiresOnline", # Age of Empires Online
            # Game = "ToySoldiersColdWar", # Toy Soldiers: Cold War
            # Game = "RadiantSilvergun", # Radiant Silvergun
            # Game = "WormsUltimateMayhem", # Worms: Ultimate Mayhem
            # Game = "OrcsMustDie", # Orcs Must Die!
            # Game = "FarmFrenzy2", # Farm Frenzy 2
            # Game = "AlanWakeSAmericanNightmare", # Alan Wake's American Nightmare
            # Game = "SineMora", # Sine Mora
            # Game = "MicrosoftFlight", # Microsoft Flight
            # Game = "AnomalyWarzoneEarth", # Anomaly: Warzone Earth
            # Game = "Fez", # Fez
            # Game = "DragonSLair", # Dragon's Lair
            # Game = "Spelunky", # Spelunky
            # Game = "DustElysianTail", # Dust: An Elysian Tail
            # Game = "Shoot1UP", # Shoot 1UP
            # Game = "MarkNinja", # Mark of the Ninja
            # Game = "JoeDanger2Movie", # Joe Danger 2: The Movie
            # Game = "HappyWars", # Happy Wars
            # Game = "SkullsShogun", # Skulls of the Shogun
            # Game = "BattleBlockTheater", # BattleBlock Theater
            # Game = "CastleStorm", # CastleStorm
            # Game = "StateDecay", # State of Decay
            # Game = "TYTasmanianTiger", # TY the Tasmanian Tiger
            # Game = "HaloSpartanAssault", # Halo: Spartan Assault
            # Game = "CharlieMurder", # Charlie Murder
            # Game = "AscendHandKul", # Ascend: Hand of Kul
            # Game = "KillerInstinct", # Killer Instinct
            # Game = "LocoCycle", # LocoCycle
            # Game = "MaxCurseBrotherhood", # Max: The Curse of Brotherhood
            # Game = "FableAnniversary", # Fable: Anniversary
            # Game = "Warface", # Warface
            # Game = "AgeMythologyExtendedEdition", # Age of Mythology: Extended Edition
            # Game = "RiseNationsExtendedEdition", # Rise of Nations: Extended Edition
            # Game = "JetCarStunts", # Jet Car Stunts
            # Game = "D4DarkDreamsDonTDie", # D4: Dark Dreams Don't Die
            # Game = "SunsetOverdrive", # Sunset Overdrive
            # Game = "HaloMasterChiefCollection", # Halo: The Master Chief Collection
            # Game = "Kalimba", # Kalimba
            # Game = "OriBlindForest", # Ori and the Blind Forest
            # Game = "HaloSpartanStrike", # Halo: Spartan Strike
            # Game = "AxiomVerge", # Axiom Verge
            # Game = "WorldTanks", # World of Tanks
            # Game = "Cobalt", # Cobalt
            Game = "StardewValley", # Stardew Valley
            # Game = "HaloWarsDefinitiveEdition", # Halo Wars: Definitive Edition
            # Game = "DisneylandAdventures", # Disneyland Adventures
            # Game = "RushDisneyPixarAdventure", # Rush: A Disney Pixar Adventure
            # Game = "SuperLuckySTale", # Super Lucky's Tale
            # Game = "Celeste", # Celeste
            # Game = "AgeEmpiresDefinitiveEdition", # Age of Empires: Definitive Edition
            # Game = "SeaThieves", # Sea of Thieves
            # Game = "StateDecay2", # State of Decay 2
            # Game = "ReCoreDefinitiveEdition", # ReCore: Definitive Edition
            # Game = "ForzaHorizon4", # Forza Horizon 4
            # Game = "Gears5", # Gears 5
            # Game = "OriBlindForestDefinitiveEdition", # Ori and the Blind Forest: Definitive Edition
            # Game = "AgeEmpiresIIDefinitiveEdition", # Age of Empires II: Definitive Edition
            # Game = "WastelandRemastered", # Wasteland Remastered
            # Game = "OriWillWisps", # Ori and the Will of the Wisps
            # Game = "BleedingEdge", # Bleeding Edge
            # Game = "GearsTactics", # Gears Tactics
            # Game = "MinecraftDungeons", # Minecraft Dungeons
            # Game = "Battletoads", # Battletoads
            # Game = "TellMeWhy", # Tell Me Why
            # Game = "AgeEmpiresIIIDefinitiveEdition", # Age of Empires III: Definitive Edition
            # Game = "Psychonauts2", # Psychonauts 2
            # Game = "ForzaHorizon5", # Forza Horizon 5
            # Game = "HaloInfinite", # Halo Infinite
            # Game = "AsDuskFalls", # As Dusk Falls
            # Game = "AxiomVerge2", # Axiom Verge 2
            # Game = "Grounded", # Grounded
            # Game = "AgeEmpiresIVAnniversaryEdition", # Age of Empires IV: Anniversary Edition
            # Game = "Pentiment", # Pentiment
            # Game = "MinecraftLegends", # Minecraft Legends
            # Game = "AgeMythologyRetold", # Age of Mythology: Retold
            # Game = "AraHistoryUntold", # Ara: History Untold
            # Game = "MicrosoftFlightSimulator2024", # Microsoft Flight Simulator 2024
            # Game = "Avowed", # Avowed
            # Game = "SouthMidnight", # South of Midnight
            # Game = "HellbladeSenuaSSacrifice", # Hellblade: Senua's Sacrifice
            # Game = "GearsWarReloaded", # Gears of War: Reloaded
            # Game = "Keeper", # Keeper
            # Game = "NinjaGaiden4", # Ninja Gaiden 4
            # Game = "OuterWorlds2", # The Outer Worlds 2
            # Game = "Towerborne", # Towerborne
            # Game = "Kiln", # Kiln
            # Game = "ForzaHorizon6", # Forza Horizon 6
            # Game = "HaloCampaignEvolved", # Halo: Campaign Evolved
            # Game = "MinecraftDungeonsII", # Minecraft Dungeons II
            # Game = "GearsWarEDay", # Gears of War: E-Day
            # Game = "ClockworkRevolution", # Clockwork Revolution
            # Game = "Senua", # Senua
            # Game = "Adera:R", # Adera [HitPoint Inc.]
            # Game = "Taptiles:R", # Taptiles [Arkadium]
            # Game = "Breeze:R", # Breeze [FOF Game]
            # Game = "ForzaMotorsport:R", # Forza Motorsport [Turn 10]
            # Game = "GameRoom:R", # Game Room [Games For Humans]
            # Game = "Fable:R", # Fable [Playground Games]
            # Game = "Whacked:R", # Whacked! [Backwards Lazy Studios]
            # Game = "HarborMaster:R", # Harbor Master [J1900 Games]
        )
    case 'ZeniMax':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:2",
            Family = "ZeniMax",

            # ZeniMax+Arkane
            Game = "AF", # Arx Fatalis
            # Game = "DOM", # Dark Messiah of Might and Magic [source]
            # Game = "DH", # Dishonored [unreal]
            # Game = "DH2", # Dishonored 2
            # Game = "P", # Prey [cryengine]
            # Game = "D:DOTO", # Dishonored: Death of the Outsider
            # Game = "W:YB", # Wolfenstein: Youngblood [idTech:6]
            # Game = "W:CP", # Wolfenstein: Cyberpilot [idTech:6]
            # Game = "DL", # Deathloop
            # Missing: Game = "RF", # Redfall (future)

            # ZeniMax+Bethesda
            # Game = "Morrowind", # The Elder Scrolls III: Morrowind
            # Game = "Oblivion", # The Elder Scrolls IV: Oblivion
            # Game = "Fallout3", # Fallout 3
            # Game = "FalloutNV", # Fallout New Vegas
            # Game = "Skyrim", # The Elder Scrolls V: Skyrim
            # Game = "Fallout4", # Fallout 4
            # Game = "SkyrimSE", # The Elder Scrolls V: Skyrim – Special Edition
            # Game = "Fallout:S", # Fallout Shelter
            # Game = "Fallout4VR", # Fallout 4 VR
            # Game = "SkyrimVR", # The Elder Scrolls V: Skyrim VR
            # Game = "Fallout76", # Fallout 76
            # Game = "Starfield", # Starfield

            # ZeniMax+ID
            # Game = "Q", # Quake
            # Game = "Q2", # Quake II
            # Game = "D3", # Doom 3
            # Game = "Q:L", # Quake Live
            # Game = "R", # Rage
            # Game = "D", # Doom
            # Game = "D:VFR", # Doom VFR
            # Game = "R2", # Rage 2
            # Game = "D:E", # Doom Eternal
            # Game = "Q:C", # Quake Champions

            # ZeniMax+MachineGames

            # ZeniMax
            # Game = "Q3:A", # Quake III Arena
        )
    case _:
        option = GlobalOption()

familyIds = [ "Activision", "ArcSystemWorks", "Asobo", "BandaiNamco", "Behaviour", "Bloober", "Bohemia", "Capcom", "Cig", "CoffeeStain", "Crytek", "Disney", "EA", "Embracer", "Epic", "Falcom", "Frictional", "Frontier", "Gamebryo", "GoldenArc", "HoYoverse", "Indie", "Interplay", "IntiCreates", "IO", "Kadokawa", "KoeiTecmo", "Konami", "Krafton", "Larian", "Level5", "Marvelous", "Nacon", "NCSoft", "NetEase", "Nexon", "Nintendo", "NipponIchi", "Paradox", "PearlAbyss", "PlatinumGames", "Red", "Remedy", "RenderWare", "Saber", "Sega", "Smilegate", "SNK", "Sony", "SquareEnix", "TakeTwo", "Team17", "Tencent", "Ubisoft", "Uncore", "Unity", "Valve", "WayForward", "WB", "Xbox", "ZeniMax" ]
