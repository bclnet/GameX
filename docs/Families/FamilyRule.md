# Family rule

A family is a format lineage. The games in it share one archive format, or a later version that only modifies that format. A new format is a different family.

The studio that made the format is the usual family id. An engine family (`Epic` for Unreal, `Gamebryo`, `Unity`) is the same idea when the format belongs to the engine rather than to one studio. `Uncore` holds formats that have no family of their own.

## What a sale does

A sale moves the studio into the buyer's family, unless the buyer is a holding group or too large to be one family.

A holding group does not become a family. Embracer is the example. Crystal stays Crystal after Embracer bought it. Record the sale in `history`. Do not ask to move the studio.

EA and Microsoft are too large. A studio they buy stays its own family. Bullfrog, Origin, BioWare, and Mythic stay themselves under EA. id, Arkane, Bethesda, Blizzard, and Infinity Ward stay themselves under Microsoft. Record the sale. Do not ask to move the studio.

Any other sale moves the studio. Do not move it until the owner says yes for that studio. Until then the family id stays, and the games stay with it.

`history` on the family spec is the record of those sales. The C#, Python, and Rust loaders do not read it. It is there so the next session can see the buyer before asking.

Closing a studio is not a sale. Record it. Leave the family where it is.

A minority stake is not a sale. Record it. Do not ask to move the studio.

## Where a game goes

Take the games from that studio's Wikipedia list. Keep `*` first. Then sort by `date`. When two games share a date, keep the Wikipedia order.

A game that is built in another family's format goes in that format's family. Set `dev` to the studio that made it. Deus Ex and BioShock sit in `Epic` because they are Unreal packages. That filing is the format, not a sale.

Do not invent a family that only dumps a publisher's whole catalog, and do not move a studio into that publisher. EA and Xbox keep their own lists. A studio they own that already has a family stays in that family. A holding group such as Embracer is not a family.

## How the tree already does this

Bullfrog, Origin, and BioWare stayed themselves because EA is too large. id, Arkane, Bethesda, Blizzard, and Infinity Ward stayed themselves because Microsoft is too large. Crystal stayed itself because Embracer is a holding group. Firaxis stayed itself after Take-Two, and Monolith stayed itself after Warner Bros. Those two are still a sale that would move the studio, and they have not been accepted.

`Xbox` is Xbox Game Studios. Its list includes that division's games and the studios Microsoft bought that do not already have a family. The MonoGame games stay in that list. `WB` is Turbine. It is not every Warner game.

## Where files come from

`files.key` is how the finder locates an install. A key is a prefix, a colon, and a value. Write a key when that value was checked against a list or a file name that was actually seen. The lists saved for later matching are in `docs/Stores/`.

Steam is `Steam:{appid}` plus `WinReg:Microsoft/Windows/CurrentVersion/Uninstall/Steam App {appid}`. The appid is a unique title from `docs/Stores/steam-games.json`.

GOG is `Gog:{product id}` plus `WinReg:GOG.com/Games/{product id}`. The product id is a 10-digit key in `docs/Stores/gog-games.json`. Skip a row with `"pack": true`. A key shorter than 10 digits is not a product id. A `gog` value in `docs/Stores/links.json` is a slug.

`Local:{folder}` is a folder that was seen on a machine. Do not invent the folder name.

MyAbandonware follows Lucas. The game page can be the first `url`, and `tag` can be `Abandon`. When the zip file name is known, `files.download` is `https://www.myabandonware.com/download/{slug}` and `files.key` is `Abandon:{filename}` plus the same `Local:{filename}`. PHM Pegasus is that shape (`Abandon:PHM-Pegasus_DOS_EN.zip#zip`). The finder looks under `E:\AbandonLibrary\{family}`. A page URL and `tag` with no `files`, as on Labyrinth, is the shape used when the zip name is not known. Do not invent a `Title_DOS_EN.zip`.

Internet Archive uses the `Archive` key. The finder looks under `E:\ArchiveLibrary\{family}`.

Mythic `GO` (Godzilla Online) is an item identifier. `dnl` is `https://archive.org/details/godzilla_202212` and `files.key` is `Archive:godzilla_202212`. That value is the folder name.

Nintendo, in `NintendoFamily+EPD.json`, is a stored file name. `dls` is the file URL and `files.key` is `Archive:{filename}#{suffix}`, for example `Archive:Legend of Zelda, The - Tri Force Heroes (USA) (En,Fr,Es).3ds#3ds`. Use that only when the file name was seen.

A match is the whole title. Lowercase it, drop apostrophes, turn `&` into `and`, and turn every other non-letter into a space. The two titles are equal, or they are skipped. One store id for one title. A later remake stays on its own row. `II` and `2` match only when that whole word is the only difference and the result is still one id. A console row stays without `files` until a checked store id, abandonware file name, or archive identifier exists.

Xbox and PlayStation catalogs are in `docs/Stores/` for a later pass. `Store.GetPathByKey` returns null for `Xbox` and `Play`. Those prefixes stay off the specs until the finder opens them.

## Asking

When `history` gains a sale, and the buyer is not a holding group and not EA or Microsoft, name the studio, the buyer, the date, and the family the studio would move into. Wait for a yes before changing the id, the games, or the configs.
