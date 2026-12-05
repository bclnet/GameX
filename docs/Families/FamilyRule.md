# Family rule

A family is a format lineage. The games in it share one archive format, or a later version that only modifies that format. A new format is a different family.

The studio that made the format is the usual family id. An engine family (`Epic` for Unreal, `Gamebryo`, `Unity`, `RenderWare`) is the same idea when the format belongs to the engine rather than to one studio. `Uncore` holds formats that have no family of their own.

A studio name that starts with a digit is not a legal code id. Prefix `X`. 2K is `X2K`. 4A Games is `X4A`.

## What a sale does

A sale moves the studio into the buyer's family, unless the buyer is a holding group or too large to be one family.

A holding group does not become a family. Embracer is the example. Crystal stays Crystal after Embracer bought it. Record the sale in `history`. Do not ask to move the studio.

EA and Microsoft are too large. A studio they buy stays its own family. Bullfrog, Origin, BioWare, and Mythic stay themselves under EA. id, Arkane, Bethesda, Blizzard, and Infinity Ward stay themselves under Microsoft. Record the sale. Do not ask to move the studio.

Criterion Software made RenderWare. EA bought Criterion on 2004-10-19. EA is too large, so Criterion's games stay out of `EA`. The format family is `RenderWare`, not Criterion. DICE, Maxis, Respawn, and Codemasters stay future families and are not rows inside `EA`.

Any other sale moves the studio. Do not move it until the owner says yes for that studio. Until then the family id stays, and the games stay with it.

`history` on the family spec is the record of those sales. The C#, Python, and Rust loaders do not read it. It is there so the next session can see the buyer before asking.

Closing a studio is not a sale. Record it. Leave the family where it is.

A minority stake is not a sale. Record it. Do not ask to move the studio.

## Where a game goes

Take the games from that studio's Wikipedia list. Keep `*` first. Then sort by `date`. When two games share a date, keep the Wikipedia order.

A game that is built in another family's format goes in that format's family. Set `dev` to the studio that made it. Deus Ex and BioShock sit in `Epic` because they are Unreal packages. That filing is the format, not a sale.

The same id may also stay in a second family. One row is the publisher. The other is the developer, or the engine, when that format has its own family. Morrowind is in `Bethesda` and in `Gamebryo`. Grand Theft Auto III, Vice City, San Andreas, Manhunt, The Warriors, Bully, and Manhunt 2 stay in `Rockstar`, and the same ids are in `RenderWare`. `dev` on the engine row names the studio that built the game. GTA IV and later stay in `Rockstar` only, because they use RAGE. Liberty City Stories and Vice City Stories are not in Wikipedia's RenderWare category, so they stay in `Rockstar` only.

`files.key` stays on the row whose library holds that install. An `Archive` key looks under `E:\ArchiveLibrary\{family}`, so the same file name on the second family is a different folder. A store id for a remaster that uses another engine stays on the publisher row. The Definitive Edition Steam ids for GTA III, Vice City, and San Andreas stay on `Rockstar`. The RenderWare row for GTA III names the developer DMA Design. The Rockstar row still names War Drum Studios, the studio on the Definitive Edition.

Do not invent a family that only dumps a publisher's whole catalog, and do not move a studio into that publisher. EA and Xbox keep their own lists. A studio they own that already has a family stays in that family. A holding group such as Embracer is not a family.

## How the tree already does this

Bullfrog, Origin, and BioWare stayed themselves because EA is too large. id, Arkane, Bethesda, Blizzard, and Infinity Ward stayed themselves because Microsoft is too large. Crystal stayed itself because Embracer is a holding group. Firaxis stayed itself after Take-Two, and Monolith stayed itself after Warner Bros. Those two are still a sale that would move the studio, and they have not been accepted.

`Xbox` is Xbox Game Studios. Its list includes that division's games and the studios Microsoft bought that do not already have a family. The MonoGame games stay in that list. `WB` is Turbine. It is not every Warner game.

`RenderWare` lists the seven Rockstar titles that Wikipedia's RenderWare category also lists. The category has 179 pages. The rest are not filed yet. The readers for `.dff`, `.txd`, `.col`, `.ifp`, `.img`, `.dir`, `.ide`, `.ipl`, `.scm`, and `.gxt` are still to do, in `GameX.RenderWare`. `GameX.Rockstar` stays the empty stub.

`Paradox`, `DICE`, `IO`, `Remedy`, `CreativeAssembly`, `Bungie`, `HoYoverse`, `X4A`, and `Warhorse` are studio families. `X4A` is 4A Games, under the digit rule above. DICE stays DICE after EA bought it on 2006-10-02. Creative Assembly stays itself after Sega (2005-03-09), and Bungie stays itself after Sony (2022-07-15). Those two sales are not accepted. X4A and Warhorse stay themselves because Embracer is a holding group. Kingdom Come: Deliverance and Kingdom Come: Deliverance II are also in `Crytek`, with `dev` set, because they use CryEngine. Their store keys stay on the Warhorse rows.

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

When `history` gains a sale, and the buyer is not a holding group and not EA or Microsoft, name the studio, the buyer, the date, and the family the studio would move into. Wait for a yes before changing the id, the games, or the configs.
