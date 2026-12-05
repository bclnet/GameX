# Store lists

Saved 2026-12-04 so a later match can use the whole catalog. These files are not family specs. A `files.key` is written only after a unique title match, or when an archive file name was seen.

| File | Source | Key |
| -- | -- | -- |
| `steam-games.json` | https://raw.githubusercontent.com/Austrum-lab/steam-appdb/master/data/game.json | Steam appid. 213954 games, `{appid, name}`. Public `ISteamApps/GetAppList` returned 404. |
| `gog-games.json` | https://atlas.boreale.dev/data/platforms/gog/games.json | The numeric key under `games`. Atlas generated this file on 2026-11-30. |
| `xbox-games.json` | https://cdn.jsdelivr.net/gh/JigSawFr/Atlas@data/platforms/xbox/games.lite.json | Microsoft Store product id. Roadmap only. |
| `ps4-games.json` | https://cdn.jsdelivr.net/gh/JigSawFr/Atlas@data/platforms/ps4/games.lite.json | PlayStation. Roadmap only. |
| `ps5-games.json` | https://cdn.jsdelivr.net/gh/JigSawFr/Atlas@data/platforms/ps5/games.lite.json | PlayStation. Roadmap only. |
| `links.json` | https://atlas.boreale.dev/data/links.json | Wikidata QID crosswalk. `steam` values are appid strings. `gog` values are slugs. `xbox` values are Microsoft product ids. |

GOG product ids in this file are 10 digits. Seven shorter keys (`4` through `10`) are not product ids. Skip a game with `"pack": true`. `games.lite.json` uses a different key and is not stored here.

`Store.GetPathByKey` returns null for `Xbox` and `Play`. A game that already has the store URL in `dnl` still gets `Play:{id}` or `Xbox:{id}` from that URL. These catalogs stay here for games that do not have the URL yet. The finder for those two prefixes is roadmap, with the downloader. The key rule is in `docs/Families/FamilyRule.md`.
