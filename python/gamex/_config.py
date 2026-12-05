__current__ = None
__title__ = "gamex"
__version__ = "0.0.1"
# __current__ = "Arkane"
# __current__ = "Beamdog"
# __current__ = "Bethesda"
# __current__ = "Bioware"
# __current__ = "Black"
# __current__ = "Blizzard"
# __current__ = "Bohemia"
# __current__ = "Bullfrog"
# __current__ = "Capcom"
# __current__ = "Cig"
# __current__ = "Cryptic"
__current__ = "Crystal"
# __current__ = "Crytek"
# __current__ = "Cyanide"
# __current__ = "EA"
# __current__ = "Epic"
# __current__ = "Firaxis"
# __current__ = "Frictional"
# __current__ = "Frontier"
# __current__ = "Gamebryo"
# __current__ = "ID"
# __current__ = "IW"
# __current__ = "Lucas"
# __current__ = "Monolith"
# __current__ = "Mythic"
# __current__ = "Nintendo"
# __current__ = "Origin"
# __current__ = "Red"
# __current__ = "Rockstar"
# __current__ = "Ubisoft"
# __current__ = "Unity"
# __current__ = "Uncore"
# __current__ = "Valve"
# __current__ = "Volition"
# __current__ = "WB"
# __current__ = "X2K"
# __current__ = "Xbox"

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
    case 'Arkane':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:2",
            Family = "Arkane",
            Game = "AF", # Arx Fatalis
            # Game = "DOM", # Dark Messiah of Might and Magic [source]
            # Game = "D", # Dishonored [unreal]
            # Game = "D2", # Dishonored 2
            # Game = "P", # Prey [cryengine]
            # Game = "D:DOTO", # Dishonored: Death of the Outsider
            # Game = "W:YB", # Wolfenstein: Youngblood [idTech:6]
            # Game = "W:CP", # Wolfenstein: Cyberpilot [idTech:6]
            # Game = "DL", # Deathloop
            # Missing: Game = "RF", # Redfall (future)
        )
    case 'Beamdog':
        option = GlobalOption(
            Engine = "EX",
            ForceOpen = True,
            ForcePath = "sample:0",
            Family = "Beamdog",
            #Game = "MDK2:HD", # MDK2 HD
            #Game = "BG:EE", # Baldur's Gate: Enhanced Edition
            #Game = "BG2:EE", # Baldur's Gate II: Enhanced Edition
            Game = "ID:EE", # Icewind Dale: Enhanced Edition
            #Game = "P:TEE", # Planescape: Torment Enhanced Edition
            #Game = "NWN:EE", # Neverwinter Nights: Enhanced Edition
            #Game = "AA", # Neverwinter Nights: Enhanced Edition
            #Game = "M", # Mythforce
        )
    case 'Bethesda':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:2",
            Family = "Bethesda",
            Game = "Morrowind", # The Elder Scrolls III: Morrowind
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
        )
    case 'Bioware':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Bioware",
            # Game = "SS", # Shattered Steel
            # Game = "BG", # Baldur's Gate
            # Game = "MDK2", # MDK2
            # Game = "BG2", # Baldur's Gate II: Shadows of Amn
            # Game = "NWN", # Neverwinter Nights
            # Game = "KotOR", # Star Wars: Knights of the Old Republic
            # Game = "JE", # Jade Empire
            # Game = "ME", # Mass Effect
            # Game = "NWN2", # Neverwinter Nights 2
            # Game = "DA:O", # Dragon Age: Origins
            # Game = "ME2", # Mass Effect 2
            # Game = "DA2", # Dragon Age II
            Game = "SWTOR", # Star Wars: The Old Republic
            # Game = "ME3", # Mass Effect 3
            # Game = "DA:I", # Dragon Age: Inquisition
            # Game = "ME:A", # Mass Effect: Andromeda
            # Game = "A", # Anthem
            # Game = "ME:LE", # Mass Effect: Legendary Edition
        )
    case 'Black':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Black",
            # Game = "Fallout", # Fallout
            # Game = "Fallout2", # Fallout 2
        )
    case 'Blizzard':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Blizzard",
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
    case 'Bullfrog':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:0",
            Family = "Bullfrog",
            # Game = "P", # Populous
            # Game = "P2", # Populous II: Trials of the Olympian Gods
            Game = "S", # Syndicate
            # Game = "MC", # Magic Carpet
            # Game = "TP", # Theme Park
            # Game = "MC2", # Magic Carpet 2
            # Game = "S2", # Syndicate Wars
            # Game = "TH", # Theme Hospital
            # Game = "DK", # Dungeon Keeper
            # Game = "P3", # Populous: The Beginning
            # Game = "DK2", # Dungeon Keeper 2
            # Game = "PS:SH", # Psycho Santa [Shadow Hand Games]
            # Game = "GeneWars", # GeneWars
        )
    case 'Capcom':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Capcom",
            Game = "CAS", # [Kpka] Capcom Arcade Stadium
            # Game = "Fighting:C", # [] Capcom Fighting Collection
            # Game = "GNG:R", # Ghosts 'n Goblins Resurrection
            # Game = "MM:LC", # Mega Man Legacy Collection
            # Game = "MM:LC2", # Mega Man Legacy Collection 2
            # Game = "MM:XD", # Mega Man X DiVE [Unity]
            # Game = "MMZX:LC", # Mega Man Zero/ZX Legacy Collection
            # Game = "MHR", # Monster Hunter Rise
            # Game = "MH:S2", # Monster Hunter Stories 2: Wings of Ruin

            # Game = "PWAA:T", # Phoenix Wright: Ace Attorney Trilogy
            # Game = "RDR2", # Red Dead Redemption 2
            # Game = "RER", # Resident Evil Resistance
            # Game = "RE:RV", # Resident Evil Re:Verse

            # Game = "Disney:AC", # The Disney Afternoon Collection
            # Game = "TGAA:C", # The Great Ace Attorney Chronicles
            # Game = "USF4", # Ultra Street Fighter IV

            # Game = "BionicCommando", # Bionic Commando (2009 video game)
            # Game = "BionicCommando:R", # Bionic Commando Rearmed
            # Game = "Arcade:S", # Capcom Arcade 2nd Stadium
            # Game = "BEU:B", # Capcom Beat 'Em Up Bundle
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
            # Game = "DMC:DMC", # XX
            # Game = "Dragon", # XX
            # Game = "DT:R", # XX
            # Game = "Mercs:PP", # MERCS
            # Game = "Turok:DH", # Turok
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
    case 'Cryptic':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Cryptic",
            Game = "CO", # Champions Online [open, read]
            # Game = "STO", # Star Trek Online [open, read]
            # Game = "NVW", # Neverwinter [open, read]
        )
    case 'Crystal':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Crystal",
            # Game = "CnB", # Crash 'n Burn
            # Game = "TE", # Total Eclipse
            # Game = "OWI", # Off-World Interceptor
            # Game = "SS", # Samurai Shodown
            # Game = "Horde", # The Horde
            # Game = "SC2", # Star Control II
            # Game = "SE", # Solar Eclipse
            # Game = "SNJ95", # Slam 'N Jam '95
            Game = "Gex", # Gex
            # Game = "SNJ96", # Slam 'N Jam '96 Featuring Magic & Kareem
            # Game = "3DBB", # 3D Baseball
            # Game = "BD", # Blazing Dragons
            # Game = "P1", # Pandemonium
            # Game = "LoK:BO", # Blood Omen: Legacy of Kain
            # Game = "P2", # Pandemonium 2
            # Game = "Gex:2", # Gex: Enter the Gecko
            # Game = "Akuji", # Akuji the Heartless
            # Game = "Gex:3", # Gex 3: Deep Cover Gecko
            # Game = "LoK:SR", # Legacy of Kain: Soul Reaver
            # Game = "WDW", # Walt Disney World Quest: Magical Racing Tour
            # Game = "102D", # 102 Dalmatians: Puppies to the Rescue
            # Game = "LoK:SR2", # Soul Reaver 2
            # Game = "MDR", # Mad Dash Racing
            # Game = "LoK:BO2", # Blood Omen 2
            # Game = "LoK:D", # Legacy of Kain: Defiance
            # Game = "Whip", # Whiplash
            # Game = "PSB", # Project: Snowblind
            # Game = "TR:L", # Tomb Raider: Legend
            # Game = "TR:A", # Tomb Raider: Anniversary
            # Game = "TR:U", # Tomb Raider: Underworld
            # Game = "LC:GoL", # Lara Croft and the Guardian of Light
            # Game = "TR:2013", # Tomb Raider
            # Game = "LC:ToO", # Lara Croft and the Temple of Osiris
            # Game = "LC:RR", # Lara Croft: Relic Run
            # Game = "TR:R", # Rise of the Tomb Raider
            # Game = "TR:S", # Shadow of the Tomb Raider
            # Game = "Avengers", # Marvel's Avengers
            # Game = "TR:TBA", # Tomb Raider: Legacy of Atlantis
            # Game = "PDark", # Perfect Dark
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
    case 'Cyanide':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Cyanide",
            # Game = "Council", # Council
            # Game = "Werewolf:TA", # Werewolf: The Apocalypse - Earthblood
        )
    case 'EA':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "EA",
            # Game = "xx", # xx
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
    case 'Firaxis':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Firaxis",
            Game = "UE1", # Unreal
            # Game = "BioShock", # BioShock
            # Game = "BioShockR", # BioShock Remastered
            # Game = "BioShock2", # BioShock 2
            # Game = "BioShock2R", # BioShock 2 Remastered
            # Game = "BioShock:Inf", # BioShock Infinite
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
    case 'ID':
        option = GlobalOption(
            Engine = "PD",
            ForceOpen = True,
            ForcePath = "sample:0",
            Family = "ID",
            Game = "Q", # Quake
            # Game = "Q2", # Quake II
            # Game = "Q3:A", # Quake III Arena
            # Game = "D3", # Doom 3
            # Game = "Q:L", # Quake Live
            # Game = "R", # Rage
            # Game = "D", # Doom
            # Game = "D:VFR", # Doom VFR
            # Game = "R2", # Rage 2
            # Game = "D:E", # Doom Eternal
            # Game = "Q:C", # Quake Champions
        )
    case 'IW':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:0",
            Family = "IW",
            Game = "COD", # Call of Duty - IWD
            # Game = "COD2", # Call of Duty 2 - IWD
            # Game = "#COD3", # Call of Duty 3 - XBOX only
            # Game = "COD4", # Call of Duty 4: Modern Warfare - IWD, FF
            # Game = "WaW", # Call of Duty: World at War - IWD, FF
            # Game = "MW2", # Call of Duty: Modern Warfare 2
            # Game = "COD:BO", # Call of Duty: Black Ops - IWD, FF
            # Game = "MW3", # Call of Duty: Call of Duty: Modern Warfare 3
            # Game = "COD:BO2", # Call of Duty: Black Ops 2 - FF
            # Game = "COD:AW", # Call of Duty: Advanced Warfare
            # Game = "COD:BO3", # Call of Duty: Black Ops III - XPAC,FF
            # Game = "MW3", # Call of Duty: Modern Warfare 3
            # Game = "WWII", # Call of Duty: WWII
            # Game = "BO4", # Call of Duty Black Ops 4
            # Game = "BOCW", # Call of Duty Black Ops Cold War
            # Game = "Vanguard", # Call of Duty Vanguard
        )
    case 'Lucas':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Lucas",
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
    case 'Monolith':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Monolith",
            # Game = "FEAR", # F.E.A.R.
            # Game = "FEAR:EP", # F.E.A.R.: Extraction Point
            # Game = "FEAR:PM", # F.E.A.R.: Perseus Mandate
            # Game = "FEAR2", # F.E.A.R. 2: Project Origin
            # Game = "FEAR3", # F.E.A.R. 3
        )
    case 'Mythic':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:0",
            Family = "Mythic",
            # Game = "RM", # Rolemaster: Magestorm
            # Game = "AO", # Aliens Online
            # Game = "GO", # Godzilla Online
            # Game = "DAoC", # Dark Age of Camelot
            # Game = "WAR", # Warhammer Online: Age of Reckoning
            Game = "UO", # Ultima Online: Stygian Abyss
            # Game = "DA2", # Dragon Age II
        )
    case 'Nintendo':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Nintendo",
            # Game = "XX", # XX
        )
    case 'Origin':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:0",
            Family = "Origin",
            # Game = "U8", # Ultima 8
            Game = "UO", # Ultima Online
            # Game = "U9", # Ultima IX
            # Game = "Windwalker:R", # Windwalker [Rev Dev Studios]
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
    case 'Rockstar':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Rockstar",
            # Game = "GTA", # Grand Theft Auto
            # Game = "MTM64", # Monster Truck Madness 64
            # Game = "GTA2", # Grand Theft Auto 2
            # Game = "CP77", # Cyberpunk 2077
            # Game = "EWJ3D", # Earthworm Jim 3D
            # Game = "TSaD", # Thrasher: Skate and Destroy
            # Game = "EK", # Evel Knievel
            # Game = "AP:OB", # Austin Powers: Oh, Behave!
            # Game = "AP:WtMUL", # Austin Powers: Welcome to My Underground Lair!
            # Game = "MC:SR", # Midnight Club: Street Racing
            # Game = "SR", # Smuggler's Run
            # Game = "SH", # Surfing H3O
            # Game = "ON", # Oni
            # Game = "YDKJ", # You Don't Know Jack
            # Game = "GTA3", # Grand Theft Auto III
            # Game = "SR2", # Smuggler's Run 2: Hostile Territory
            # Game = "MP", # Max Payne
            # Game = "TIJ", # The Italian Job
            # Game = "SoE", # State of Emergency
            # Game = "SR:W", # Smuggler's Run: Warzones
            # Game = "GTA:VC", # Grand Theft Auto: Vice City
            # Game = "MC2", # Midnight Club II
            # Game = "MP2", # Max Payne 2: The Fall of Max Payne
            # Game = "MH", # Manhunt
            # Game = "RDV", # Red Dead Revolver
            # Game = "GTA:A", # Grand Theft Auto Advance
            # Game = "GTA:SA", # Grand Theft Auto: San Andreas
            # Game = "MC3:DE", # Midnight Club 3: DUB Edition
            # Game = "TW", # The Warriors
            # Game = "GTA:LCS", # Grand Theft Auto: Liberty City Stories
            # Game = "MC3:DER", # Midnight Club 3: DUB Edition Remix
            # Game = "RTT", # Rockstar Games Presents Table Tennis
            # Game = "B", # Bully
            # Game = "GTA:VCS", # Grand Theft Auto: Vice City Stories
            # Game = "MH2", # Manhunt 2
            # Game = "B:SE", # Bully: Scholarship Edition
            # Game = "GTA4", # Grand Theft Auto IV
            # Game = "MC:LA", # Midnight Club: Los Angeles
            # Game = "GTA:CW", # Grand Theft Auto: Chinatown Wars
            # Game = "BTR", # Beaterator
            # Game = "RDR", # Red Dead Redemption
            # Game = "LAN", # L.A. Noire
            # Game = "MP3", # Max Payne 3
            # Game = "GTA5", # Grand Theft Auto V
            # Game = "GTAO", # Grand Theft Auto Online
            # Game = "LAN:VR", # L.A. Noire: The VR Case Files
            # Game = "RDR2", # Red Dead Redemption 2
            # Game = "RDO", # Red Dead Online
        )
    case 'Ubisoft':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Ubisoft",
            # Game = "XX", # xx
            # Game = "Intruder:S", # Intruder [Superboss Games]
            # Game = "Fred:R", # Fred [Regen]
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
    case 'Uncore':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Uncore",
            Game = "APP" # Application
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
    case 'Volition':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "Volition",
            # Game = "D", # Descent
            Game = "D2", # Descent II
            # Game = "FS", # Descent: FreeSpace - The Great War
            # Game = "FS2", # FreeSpace 2
            # Game = "S", # Summoner
            # Game = "RF", # Red Faction
            # Game = "S2", # Summoner 2 [missing]
            # Game = "RF2", # Red Faction II
            # Game = "TP", # The Punisher [missing]
            # Game = "SR06", # Saints Row [missing]
            # Game = "SR2", # Saints Row 2
            # Game = "RF:G", # Red Faction: Guerrilla
            # Game = "RF:A", # Red Faction: Armageddon
            # Game = "SR3", # Saints Row: The Third
            # Game = "SR4", # Saints Row IV
            # Game = "D3", # Saints Row 2
            # Game = "SR:G", # Descent 3
            # Game = "AoM", # Agents of Mayhem
            # Game = "RF:GR", # Red Faction: Guerrilla Re-Mars-tered
            # Game = "SR", # Saints Row
        )
    case 'WB':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "WB",
            Game = "AC", # Asheron's Call [open, read, texture:GL]
        )
    case 'X2K':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:*",
            Family = "X2K",
            # Game = "XX", # XX
        )
    case 'Xbox':
        option = GlobalOption(
            Engine = "GL",
            ForceOpen = True,
            ForcePath = "sample:5",
            Family = "Xbox",
            # Game = "AxiomVerge", # Axiom Verge
            Game = "StardewValley", # Stardew Valley
            # Game = "Celeste", # Celeste
            # Game = "AxiomVerge2", # Axiom Verge 2
        )
    case _:
        option = GlobalOption()

familyIds = [ "Arkane", "Beamdog", "Bethesda", "Bioware", "Black", "Blizzard", "Bohemia", "Bullfrog", "Capcom", "Cig", "Cryptic", "Crystal", "Crytek", "Cyanide", "EA", "Epic", "Firaxis", "Frictional", "Frontier", "Gamebryo", "ID", "IW", "Lucas", "Monolith", "Mythic", "Nintendo", "Origin", "Red", "Rockstar", "Ubisoft", "Uncore", "Unity", "Valve", "Volition", "WB", "X2K", "Xbox" ]
