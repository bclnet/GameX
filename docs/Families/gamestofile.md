# Games to file

The EA whole-title match did not remove any row. Twenty store pages shared a title with an EA game and were left without a `files` key, because the page is a different game. The original row is still in `EAFamily.json`.

Two of those pages are later EA products. They belong as new rows in EA, with `dev` set, the same way a same-name Xbox game got its own row. The other eighteen are a different studio's game. None of those studios has a family, and a shared title is not a reason to start one. They stay off the spec until a family for that studio is built, or until you ask for the row.

## New row in EA

| Spec row left empty | Store page | Developer | Where it belongs |
| -- | -- | -- | -- |
| `DeadSpace`, Dead Space (2008), EA Redwood Shores | Steam 1693980, Dead Space (2023) | Motive | New EA row. Motive has no family |
| `Skate`, Skate (2007), EA Black Box | Steam 3354750, skate. (2025) | Full Circle | New EA row. Full Circle has no family |

## Different game, no family yet

These pages are real later products. They are not the EA row, and the studio that made them has no family.

| Spec row left empty | Store page | Developer | Where it belongs |
| -- | -- | -- | -- |
| `SpaceHulk`, Space Hulk (1993), Electronic Arts | GOG 1233233578, Space Hulk (2013) | Full Control | Leave it. Full Control has no family |
| `BardSTaleTrilogy`, The Bard's Tale Trilogy (1990), Interplay | Steam 843260 and GOG 2147483059, the 2018 trilogy | inXile / Krome | Leave it. inXile has no family |
| `HellgateLondon`, Hellgate: London, Flagship Studios | Steam 939520, the 2018 release | T3 Entertainment / HanbitSoft | Leave it. That studio has no family |
| `SNOOD`, Snood, Iron Galaxy | Steam 964040 | Snood LLC | Leave it. The developer does not match the spec row |
| `StarTrek`, Star Trek, EA Mobile. The url is the Star Trek games list | Steam 203250, and that app lookup returned no page | | Leave it. The spec row is a list, not one game |

## Same title, unrelated game

These store pages only share the name. They are not a later edition of the EA game, and they are not a reason to open a family.

| Spec row left empty | Store page | Developer |
| -- | -- | -- |
| `Worms`, Worms? (1983), David Maynard | Steam 70640, Worms | Team17 |
| `UltimateWizard`, Ultimate Wizard (1986) | Steam 4326030 | Vector Interactive |
| `Amnesia`, Amnesia (1986), Cognetics | Steam 1823380, Amnesia (2022) | Super Alex |
| `MarbleMadness`, Marble Madness (1986), Mark Cerny | Steam 2963370, a 2024 pinball | WhiteOrange |
| `Tomahawk`, Tomahawk (1987), Digital Integration | Steam 3759790, Diesel Ants | ReBitz |
| `EscapeFromHell`, Escape from Hell (1990), Electronic Arts | Steam 3015780 | Manushins |
| `Imperium`, Imperium (1990) | Steam 4806180, a 2026 4X | Petroff |
| `Rampart`, Rampart (1991), Bitmasters | Steam 4071770, a 2027 release | Sazanami |
| `BlackWhite`, Black & White, Lionhead Studios | Steam 1998450, a 2023 release | Zerocreation |
| `Fuse`, Fuse, Insomniac Games | Steam 4033000, a 2026 puzzle | Fuse Team |
| `Ghosthunter`, Ghosthunter, SCE Cambridge Studio | Steam 1715830 | 谷雨工作室 |
| `Breakdown`, Breakdown, Namco | Steam 1807920, a bouncing-ball game | DIG Games |
| `WarGames`, WarGames: Defcon 1, Interactive Studios | Steam 779420, #WarGames | Eko |

## Titles that were never unique

These names matched more than one store app, so no id was written. They are not among the twenty pages above. The Immortal's GOG id 2125479846 was kept. The Steam copies of that name were not.

Dark Castle (2), DeathSpank: Thongs of Virtue (2), Zuma's Revenge (2), The Immortal on Steam (2), ReBoot (3), Sin Episodes (2), Recoil (5), Sudoku (5), The Game of Life (2), FIFA Manager 10 (2). No GOG product id was ambiguous.

## Pages that were kept

A thin Steam page was still the same game, and it has a `files` key: Battle Squadron 383110, FIFA Manager 11 47850, Bulletstorm 99810, Medal of Honor: Pacific Assault 24940 plus its GOG id, FIFA Manager 09 17400, and BattleForge 24760.
