# Family rule

A family is a format lineage. The games in it share one archive format, or a later version that only modifies that format. A new format is a different family.

The studio that made the format is the usual family id. The company that owns an engine is the family, and the engine is a `Formats` folder. Epic owns Unreal (`Formats/Unreal`). Gamebase owns Gamebryo (`Formats/Gamebryo`). EA owns Criterion, and Criterion owns RenderWare (`Formats/Criterion+RenderWare`, studio `EA+Criterion`). `Uncore` holds formats that have no family of their own.

A studio name that starts with a digit is not a legal code id. Prefix `X`. 2K is `X2K`. 4A Games is `X4A`.

## What a sale does

A sale moves the studio into the buyer's family. Bring that sale to the owner. Ask before changing the family id, the games, or the configs. That includes EA, Microsoft, Sony, Take-Two, and a holding company. Embracer is the example. Wait for a yes. Until then the family id stays, and the games stay with it.

A holding company is asked the same way. The yes is recorded. The children are Embracer+Beamdog, Embracer+Crystal, Embracer+Volition, Embracer+Warhorse, and Embracer+X4A. Record the sale in `history`.

Criterion Software made RenderWare. EA bought Criterion on 2004-10-19. The family is EA, studio `EA+Criterion`. The readers live in `Formats/Criterion+RenderWare`, namespace `GameX.EA.Formats.RenderWare`.

`history` on the family spec is the record of those sales. The C#, Python, and Rust loaders do not read it. It is there so the next session can see the buyer before asking.

Closing a studio is not a sale to a new buyer. The games stay with the last owner. Ask before moving them. Interplay+Black is the accepted case.

A minority stake is not a sale. Record it. Leave the studio where it is.

## Where a game goes

Take the games from that studio's Wikipedia list. Keep `*` first. Then sort by `date`. When two games share a date, keep the Wikipedia order.

A game that is built in another family's format goes in that format's family. Set `dev` to the studio that made it. Deus Ex and BioShock sit in `Epic` because they are Unreal packages. That filing is the format, not a sale.

The same id may also stay in a second family. One row is the publisher. The other is the developer, or the company that owns the engine. Morrowind is in `Bethesda` and in `Gamebase`. Grand Theft Auto III, Vice City, San Andreas, Manhunt, The Warriors, Bully, and Manhunt 2 stay in `TakeTwo+Rockstar`, and the same ids are in `EA+Criterion`. `dev` on the Criterion row names the studio that built the game. GTA IV and later stay in `Rockstar` only, because they use RAGE. That engine folder is `Formats/Rockstar+Rage`. Liberty City Stories and Vice City Stories are not in Wikipedia's RenderWare category, so they stay in `Rockstar` only.

`files.key` stays on the row whose library holds that install. An `Archive` key looks under `E:\ArchiveLibrary\{family}`, so the same file name on the second family is a different folder. A store id for a remaster that uses another engine stays on the publisher row. Vice City's Definitive Edition is `GTA:VCDE` on `Rockstar`. The Definitive Edition Steam ids for GTA III and San Andreas stay on those Rockstar rows. The `EA+Criterion` row for GTA III names the developer DMA Design. The Rockstar row still names War Drum Studios, the studio on the Definitive Edition.

Do not invent a family that only dumps a publisher's whole catalog. EA keeps its own list. Microsoft's list is the children Microsoft+Xbox and Microsoft+Mojang. A studio they own moves into that buyer only after a yes. A holding company is asked the same way.

## How the tree already does this

These sales are accepted as splits of the buyer. Microsoft+ is Xbox and Mojang. Activision+ is IW, Blizzard, Treyarch, Sledgehammer, Raven, Beenox, and King. ZeniMax+ is ID, Arkane, and Bethesda. WB+ includes Monolith. Sega+ includes Creative Assembly. EA+ is BioWare, Bullfrog, Origin, Mythic, DICE, Maxis, Respawn, Codemasters, and Criterion. Sony+ is Insomniac, Naughty Dog, Guerrilla, Sucker Punch, Santa Monica, and Bungie. TakeTwo+ is X2K, Rockstar, and Firaxis. One-studio parents are Interplay+Black, Disney+Lucas, Kadokawa+FromSoftware, Nacon+Cyanide, Tencent+Techland, and Sagard+Asobo. Embracer+ is Beamdog, Crystal, Volition, Warhorse, and X4A. GoldenArc+ is ArcGames and Cryptic. Ubisoft+ is Red Storm, Massive, Blue Byte, and Reflections. Bohemia, Frictional, Frontier, HoYoverse, IO, Larian, Paradox, and Remedy have not been moved. The forward rule is still: ask, then wait for a yes. A holding company is included in that ask.

`Microsoft` is the family. Xbox Game Studios is the child `Microsoft+Xbox`. Mojang Studios is the child `Microsoft+Mojang`, and the archive class is `MojangArchive`. The project is `GameX.Microsoft`, and the Xbox archive class stays `XboxArchive`. Readers live in `Formats/Xbox+Xna`, `Formats/Xbox+xTile`, `Formats/Xbox+StardewValley`, and `Formats/Xbox+AxiomVerge2`. That list is the Xbox Game Studios catalog, including studios Microsoft bought that do not already have a family. King is the child `Activision+King` and uses `ActivisionArchive`. Activision and ZeniMax stay their own families. The MonoGame games stay on `Microsoft+Xbox`. `WB` is Turbine. It is not every Warner game.

`EA+Criterion` lists the seven Rockstar titles that Wikipedia's RenderWare category also lists. The category has 179 pages. The rest are not filed yet. The readers live in `GameX.EA` `Formats/Criterion+RenderWare`. `GameX.Rockstar` stays the empty stub.

`Sagard` is the family. Asobo Studio is the child `Sagard+Asobo`. Sagard NewGen's 2021 stake is a minority stake, just over 30 percent, and the parent was accepted. The project is `GameX.Sagard`, and the archive class stays `AsoboArchive`. `Paradox`, `IO`, `Remedy`, and `HoYoverse` have not moved. `X4A` is still 4A Games under the digit rule, now the child id `Embracer+X4A`. Kingdom Come: Deliverance and Kingdom Come: Deliverance II are also in `Crytek`, with `dev` set, because they use CryEngine. Their store keys stay on the Warhorse rows.

## Where files come from

`files.key` is how the finder locates an install. A key is a prefix, a colon, and a value. The text after `#` is the container type (`#zip`, `#iso`, `#cue.ps2`). The finder strips that suffix, then looks up the file name. The lists saved for later matching are in `docs/Stores/`.

`url` is information: Wikipedia, a publisher page, a fandom page. A download link does not stay in `url`.

`dnl` is the download list. One URL is a string. Several are a list. Each entry is a direct file, or a page whose main download button is the file. MyAbandonware `/game/` and `/download/` pages go here. So do Steam, GOG, PlayStation, and Xbox store pages, Internet Archive `/details/` and `/download/` links, and a Myrient file URL. `files.download` and `dls` are the old names for this list. New rows use `dnl`.

The host of each `dnl` entry is the key prefix, and the id is the part of that same URL that is already the store's id.

- `store.steampowered.com/app/{id}/` is `Steam:{id}` plus `WinReg:Microsoft/Windows/CurrentVersion/Uninstall/Steam App {id}`.
- `store.playstation.com/.../product/{id}` is `Play:{id}`. Max Payne's product is `Play:UP1004-CUSA03513_00-SLUS202300000001`.
- `xbox.com/.../games/store/{name}/{id}` is `Xbox:{id}`. The id is the product segment, `9NTGH3ZZ3PX3`, not the name `max-payne`. A trailing `/0010` or `/0001` is not part of the id.
- `archive.org/download/{item}/{file}` is `Archive:{file name}`, with the percent-encoding decoded. The finder looks under `E:\ArchiveLibrary\{family}` for that file. A Myrient file URL uses the same file name. A container suffix already stored on that file name stays. A new key does not gain a suffix the row did not already have for that file.
- `archive.org/details/{item}` is the whole item saved as a folder. The key is `Archive:{item}` when the row already uses that id, as Mythic `GO` does with `Archive:godzilla_202212`. A details page alone does not invent a key.
- `myabandonware.com/game/{slug}`, `myabandonware.com/download/{slug}`, and `abandonwaredos.com` use the prefix `Abandon`. The slug is not the zip name. `hq-phm-pegasus` does not say `PHM-Pegasus_DOS_EN.zip`. The key is `Abandon:{filename}` only when that filename is already on the row, and the finder looks under `E:\AbandonLibrary\{family}`. A page with no filename gets no `Abandon` key. Do not invent a `Title_DOS_EN.zip`.
- `gog.com/game/{slug}` does not contain the product id. `Gog:{id}` is written only when the 10-digit id is already known, plus `WinReg:GOG.com/Games/{id}`. Skip a GOG pack. A key shorter than 10 digits is not a product id. A `gog` value in `docs/Stores/links.json` is a slug.

`Local:{folder}` is a folder that was seen on a machine. Do not invent the folder name.

There is no downloader. The file named by `Abandon:` or `Archive:` is saved by hand into that library folder. A later downloader would read `dnl`, take a direct file as itself, and on a page take the main download button, then save those bytes under the key's file name. `Store.GetPathByKey` returns null for `Play` and `Xbox`. Those keys are still written from `dnl`. The finder for them is the same roadmap item.

A Steam or GOG id that is not already in a URL is a whole-title match. Lowercase it, drop apostrophes, turn `&` into `and`, and turn every other non-letter into a space. The two titles are equal, or they are skipped. One store id for one title. A later remake stays on its own row. `II` and `2` match only when that whole word is the only difference and the result is still one id. The appid comes from `docs/Stores/steam-games.json`. The GOG product id is a 10-digit key in `docs/Stores/gog-games.json`. Xbox and PlayStation catalogs in `docs/Stores/` are for a later pass over games that do not already have the store URL.

## When the store page is a different game

A whole-title match writes `files` only when the store page is that game. A page for a different game leaves the original row without `files`. The row stays.

A later product from the same publisher, when the developer has no family, is a new row in that publisher's family. Set `dev` to the studio that made it. Dead Space (2023, Motive, Steam 1693980) and skate. (2025, Full Circle, Steam 3354750) are that case for EA. They are not added yet. The same shape is already in Xbox: `Fable:R`, `ForzaMotorsport:R`, `Whacked:R`, `GameRoom:R`, `HarborMaster:R`, `Adera:R`, `Breeze:R`, and `Taptiles:R`.

A later product from a studio that has no family is not added to the publisher's list, and a shared title does not start a family. Space Hulk (2013, Full Control, GOG 1233233578), the 2018 Bard's Tale Trilogy (inXile / Krome, Steam 843260 and GOG 2147483059), and Hellgate: London (2018, T3 Entertainment / HanbitSoft, Steam 939520) are that case. SNOOD on Steam 964040 is Snood LLC, and the spec row names Iron Galaxy, so it stays off. The Star Trek row is a list page, and Steam 203250 returned no page.

An unrelated game that only shares the name is not filed. Worms on Steam 70640 is Team17. The spec row is Worms? (1983), David Maynard.

A title that matches more than one store app gets no id.

The twenty EA pages from this pass, and the titles that were never unique, are listed in `docs/Families/gamestofile.md`.

## Asking

When `history` gains a sale, name the studio, the buyer, the date, and the family the studio would move into. Ask before changing the family id, the games, or the configs. That includes EA, Microsoft, Sony, Take-Two, and a holding company. Wait for a yes.
