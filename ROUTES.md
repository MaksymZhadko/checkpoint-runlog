# Checkpoint route database

Open **Route library** in the dashboard to search by game. The game panel contains authored steps, searchable Steam achievement goals, source links and any matching community timing project. Use **Community timing tools** to search the separate LiveSplit directory. In the Windows companion, open **Route flags** to pick the objective shown in the corner HUD.

| Route pack | Steam AppID | Flags | Evidence |
| --- | --- | ---: | --- |
| [Metro 2033 Redux](companion-src/routes/metro-2033-redux.json) | 286690 | 51 | Individual video links for all 51 Blogger diary pages, organized into 26 route areas. |
| [Metro Exodus](companion-src/routes/metro-exodus.json) | 412020 and 1449560 | 11 | Moscow and Volga collectible locations and delivery steps. Both editions use the same route pack. |
| [Celeste](companion-src/routes/celeste.json) | 504230 | 8 | Seven A-Side chapter clears and the Forsaken City cassette. The optional Everest integration separately supplies live strawberry events. |

## Reusable sources

| Data | Canonical location | Consumer |
| --- | --- | --- |
| Curated flag codes, hints, zones and prerequisites | `companion-src/routes/*.json` | Desktop overlay and both dashboards |
| Documented in-game event format | [event-format.txt](companion-src/routes/event-format.txt) | Game-specific adapters |
| Full Valve schemas with art | `companion-src/assets/steam-catalog/` | Steam catalog and route lists |
| Additional Steam goals, grouped by AppID | [goal index](companion-src/assets/goal-catalog/index.json) | Native and browser route lists |
| Public name lookup for game, software and DLC IDs | `companion-src/assets/app-names.json` | ID-only library imports |
| Community LiveSplit timing project links | `companion-src/assets/route-directory.json` | Exact title matching and independent directory search |
| Web manifest generated from canonical routes/catalogs | `docs/route-index.json` in the GitHub package | Web Route library |
| Compiled Windows installer | [Latest public release installer](https://github.com/MaksymZhadko/checkpoint-runlog/releases/latest/download/Checkpoint-Companion-Setup.zip) | Windows users |

Each Steam goal receives the letter **A** followed by the first 12 hexadecimal characters of SHA-256 over UTF-8 `AppID|SteamAPIName`. The schema identifier is case-sensitive. This produces a stable code across newly installed copies, sorting, and offline imports. An achievement goal describes the target; a curated route describes where or how to act. Live distance or an automatic split needs data from the relevant game or adapter. The LiveSplit directory links to existing third-party timing projects. Checkpoint does not execute those projects.

## Import and refresh

1. Save the signed-in Steam Store's [library JSON](https://store.steampowered.com/dynamicstore/userdata/) and import the file in **Route library**. Alternatively, import Valve GetOwnedGames output or a JSON array of AppID/name pairs. Keep personal exports outside the public repository.
2. In the Windows companion, select **Dashboard → Index library achievements** after importing games. The indexer requests public achievement definitions one title at a time, stores the results locally and resumes from previously saved data. Select a game to refresh its personal Steam unlocks. The offline route library has definitions for 33 app editions in the initial release. An entry without definitions still appears in the imported library and has a Steam Community guide link.
3. For a bulk definition refresh from a JSON export with named games, run the commands below from the repository root. They download public game metadata and rebuild the desktop/web data. Add a separate route JSON under `companion-src/routes/` when hand-authored steps are available.

```sh
python tools/refresh_goal_catalog.py my-games.json
python tools/build-web-routes.py --source companion-src --output docs
python tools/build-web-routes.py --source companion-src --output companion-src/assets/tracker
```

### Sources

- [Valve Steamworks player service](https://partner.steamgames.com/doc/webapi/IPlayerService) and [public achievement definitions](https://api.steampowered.com/IPlayerService/GetGameAchievements/v1/?appid=286690&language=english).
- [Metro 2033 Redux diary walkthrough and video timestamps](https://www.powerpyx.com/guide/metro-2033-redux-all-artyom-diary-page-locations-guide.html). The Metro Exodus and Celeste packs include sources on the individual entries.
- [LiveSplit's public AutoSplitters index](https://github.com/LiveSplit/LiveSplit.AutoSplitters). Entries and available platforms can change. Run `python tools/refresh_timing_directory.py` to rebuild the snapshot.
- [Steam AppID lookup data](https://github.com/jsnli/steamappidlist), sourced from the Steam Store. Run `python tools/refresh_app_names.py` to rebuild the display-name lookup.
