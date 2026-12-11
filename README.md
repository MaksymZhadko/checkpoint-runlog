# Checkpoint Runlog

A Windows game companion and a browser dashboard for tracking Steam achievements, route flags, challenge rules, and personal speedruns. Game libraries and progress are stored locally.

**Website** · [Open Checkpoint](https://maksymzhadko.github.io/checkpoint-runlog/) · [Browse route flags](https://maksymzhadko.github.io/checkpoint-runlog/#routes)  
**Windows download** · [Checkpoint Companion installer](https://github.com/MaksymZhadko/checkpoint-runlog/releases/latest/download/Checkpoint-Companion-Setup.zip) · [Release notes](https://github.com/MaksymZhadko/checkpoint-runlog/releases/latest)\
**Source** · [Visual Studio solution](CheckpointCompanion.sln) · [Build instructions](companion-build/BUILD.md)  
**Routes** · [Route library and data sources](ROUTES.md) · [Game route files](companion-src/routes) · [Achievement goal index](companion-src/assets/goal-catalog/index.json)

**Version 1.4.0** adds the speedrun workbench, public speedrun.com categories and leaderboards, structured personal challenges, and game-specific hard/completionist templates. Organized achievement menus and automatic Windows updates remain available. Download the installer from the public release above. Users of 1.2.0 need to install this version once to enable future automatic updates.

## Getting started with the released installer

1. Extract the installer ZIP on Windows, close any running copy of Checkpoint, and run `CheckpointCompanion-Setup.exe`. This is an unsigned per-user installer requiring .NET Framework 4.8 or later.
2. Use **Dashboard** to import your Steam library and **Index library achievements** to build offline flags for games in it. A Steam Store library JSON works for uninstalled titles. The optional Steam Web API key for authenticated library lookup is held in memory for that session.
3. Open **Route flags** to select a step for your overlay. Under **Recording** use **Preview desktop HUD** to check its position. For OBS, copy the displayed URL into a 480 × 180 Browser source above Game Capture.
4. Open the web dashboard's **Route library** to browse the same flag codes. Import individual or bundled personal snapshots to see Steam-verified states. Web and native HUD pins are stored separately.

## Speedruns and personal challenges

Open **Speedrun workbench** on Windows or **Speedrun timer** in the browser for named splits, undo/skip/reset, compatible PB comparisons, sum of best, and JSON/LiveSplit exports. The Windows timer supports real time, active practice time, adapter game time, and load removal with fresh load-state telemetry. The browser provides manual practice timing.

Use **speedrun.com** to search and explicitly select your game, category, level and required variables; read current rules and a filtered leaderboard, then choose **Use category for timer**. Public browsing needs no account login. Exports are prepared locally; submissions and community verification remain on the official site.

**Challenges** offers editable presets, a structured goal editor, linked timer attempts, recorded evidence, death/time limits, retries and history. Unknown difficulty, full-run restrictions and completion criteria require review rather than an automatic award. Read the [speedrun and challenge guide](docs/SPEEDRUN-GUIDE.md) for setup, shortcuts, automatic-event requirements and coverage limits.

## Organized tracker

The menu groups pages by what you are doing. The browser dashboard and Windows companion use the same three groups, while keeping their existing tools and destinations.

| Group | Browser dashboard | Windows companion |
| --- | --- | --- |
| **Play** | Overview · Available now · Achievements | Dashboard · Speedrun workbench · Available now · Achievements |
| **Plan** | Game library · Routes & exploration · Personal challenges · speedrun.com | Route flags · Challenges · speedrun.com |
| **Tools** | Speedrun timer · Desktop & overlay · Backup & restore | Steam & timing · Recording · Reports · Updates |

The companion's **Local dashboard** button opens its browser dashboard. Existing browser routes remain valid, including `#dashboard`, `#achievements`, `#routes`, `#speedrun` and `#backup`; the options page uses `#now` and the community connection uses `#community`.

## Automatic Windows updates in 1.3

Open **Tools → Updates** in the installed Windows companion. Update checks, background downloads, and installation on normal app close are enabled by default and can be switched off independently. The app checks on startup when due and about every six hours while open. **Check now** performs a manual check; **Restart to update** applies a prepared update when no run or tracked game is active.

Updates come from [published stable GitHub Releases](https://github.com/MaksymZhadko/checkpoint-runlog/releases). **No GitHub account, login, or access token is required** for these public downloads. Commits, draft releases and prereleases do not trigger an automatic update. The first updater-enabled version needs one manual installation: the existing 1.2.0 app cannot update itself. Portable and development copies can check versions and open downloads; use the full installer once to enable automatic installation.

The updater verifies the installer size and SHA-256 against the release checksum file and, when supplied, GitHub's asset digest. It waits for a normal close with no active run or tracked game, backs up the installation, applies the update, and verifies the installed version. A failed installation attempts to restore the previous application files. Settings and reports live in the user's application-data folder and are not replaced by the installer. A canceled close, an active run, Windows shutdown, or logoff does not start automatic installation.

The installer is still unsigned. Checksum verification detects a mismatch against the published release; it is not an Authenticode signature. See [build and release instructions](companion-build/BUILD.md) for the required `CheckpointCompanion-Setup.exe` and `SHA256SUMS.txt` assets. A version-matched tag builds and tests a **draft** release for review before a maintainer publishes it.

### Browse achievements by category

In the browser, open **Achievements**, choose **Steam database** or **My guides**, and use the category controls with the status filter and search. The companion provides a category dropdown in **Achievements** and **Available now**. A goal can belong to more than one category, so category counts can overlap. Personal guides can be tagged explicitly; other catalog entries use curated tags when available. The browser displays **Suggested category** when the classification comes from achievement text.

| Category | What it groups |
| --- | --- |
| **Story & Progression** | Chapters, quests, levels and other progression milestones |
| **Challenge & Difficulty** | Difficulty modes, demanding skill tests and combat feats |
| **Playstyle & Self-Imposed Rules** | Pacifist runs, speedruns, restricted equipment and other run rules |
| **Collectibles & Exploration** | Hidden items, secrets, lore and map exploration |
| **Grind** | Repeated actions, accumulated totals and farming goals |
| **Misc & Quirky** | Unusual, experimental or surprising actions |
| **Multiplayer / Online** | Co-op objectives, online matches and other shared play |
| **Missable & Timed** | Goals with a limited opportunity or a point of no return |
| **Completionist** | Finishing a collection of goals or the wider achievement set |

Category tags help you browse. Chapter availability is evaluated separately from those tags.

### Find something to pursue now

1. Select your game, then open **Available now**. The browser **Overview** also shows a short list under **What can I get now?**
2. Set your current chapter or level. In the browser, you can also select an area; changing either field switches to manual context. In the companion, enter a chapter or area and press **Use this context**. Turn off **Follow a supported game adapter or save file** when you want the companion to keep your manual selection.
3. Set difficulty and game mode or chapter side when a goal requires them. An unconfirmed requirement stays visible as a condition to check.
4. To use detected context, enable **Use game signals when available** in the browser or **Follow a supported game adapter or save file** in the companion. A supported adapter or save reader must supply the location for the selected game. Detected signals expire after two minutes; a running process alone does not identify your chapter. The companion's local dashboard can receive its context feed. The hosted website uses your manual selection.
5. Open **View conditions** in the browser or **View selected details** in the companion to read the reason, remaining requirements, missable warning and source guide where provided. Choose **Pin target** in the browser, or **Pin selected goal to HUD** in the companion, when you want to focus on one goal.

Manual selections are saved per game. Selecting a chapter does not check off achievements or infer your location from previously completed goals. Browser targets and native HUD pins are saved separately.

| Browser status | Meaning |
| --- | --- |
| **Available now** | A known locked Steam achievement matches the selected or fresh detected context and its modeled conditions |
| **Progress here** | This area can contribute to a cumulative goal; finishing the full achievement may require more work elsewhere |
| **Check conditions** | A relevant goal needs a Steam progress check, prerequisite confirmation or a run condition the tracker cannot observe |
| **Choose context** | The current location or a usable chapter/area rule is missing |
| **Later chapter** | The current context does not match the goal; this label does not establish whether replay is possible |

**Unknown Steam progress never becomes “Available now.”** A matching goal with unknown progress stays **Check conditions** (`needs-check`) until a Steam snapshot or supported check supplies its status. Personal checklist entries also remain separate from Steam verification. Unlocked goals leave the upcoming options list.

### Popups, spoilers and targets

Suggestions appear as quiet, dismissible popups when a known locked achievement becomes actionable. They show options and leave your pinned target under your control. Use **Suggestion popups** in the browser or **Show quiet achievement popups while playing** in the companion to turn them off.

The browser remembers announced options by game, chapter and area in the workspace and offers a **15-minute snooze**. The companion announces an option once per area during its session and offers a **10-minute snooze**; its popup closes after 12 seconds. Native suggestions appear while the selected game is running or a run is active. Browser suggestions appear in the open, visible dashboard.

Hidden achievement titles and descriptions are suppressed by default. Enable **Show hidden achievements** in the browser, or **Show hidden achievement details (spoilers)** in the companion, to include them. The browser still lets you inspect hidden achievements you have already unlocked. A pin selects a target; it does not change Steam progress.

### Current game coverage

The [curated opportunity rules](companion-src/assets/opportunity-rules.json) contain **280 achievement entries across five Steam AppIDs**. **113 entries have chapter or area mappings** that can support context-based suggestions. The remaining entries provide category or requirement information without a verified location match.

| Game | Steam AppID | Curated entries | With chapter/area mappings |
| --- | --- | ---: | ---: |
| Metro Exodus | `412020` | 68 | 36 |
| Metro Exodus Enhanced Edition | `1449560` | 68 | 36 |
| Celeste | `504230` | 32 | 26 |
| Hollow Knight | `367520` | 63 | 6 |
| Metro 2033 Redux | `286690` | 49 | 9 |
| **Total** | **5 AppIDs** | **280** | **113** |

Other games can still use catalog browsing, suggested categories and personal guides. Contextual coverage is limited to the authored rules and available signals: the tracker does not determine exact proximity, verify every past run action or guarantee an unlock from a chapter match. Some goals require you to confirm the remaining conditions yourself.

## Repository layout

| Path | Contents |
| --- | --- |
| `companion-src/` | .NET Framework 4.8 Windows Forms code and data |
| `companion-src/routes/` | Source-of-truth game route packs, prerequisites, and adapter event format |
| `companion-src/assets/steam-catalog/` | Valve achievement definitions and per-achievement art |
| `companion-src/assets/goal-catalog/` | Additional offline goals by AppID |
| `companion-src/assets/opportunity-rules.json` | Curated categories, chapter/area mappings and conditions shared by the browser and native engines |
| `companion-build/` | Windows installer and packaging inputs |
| `docs/` | GitHub Pages dashboard, screenshots and Windows downloads |
| `tools/` | Rebuild scripts for the public app-name, goal, timing and route indexes |
| `qa/` | [Test commands and coverage](qa/README.md), native checks and browser regression suites |
| `.github/workflows/` | Browser, source-package, Windows build and installer validation; draft release preparation |

## Development commands

Run these commands from the repository root. Browser tests use only Node.js built-in modules; no dependency installation is required.

| Task | Command |
| --- | --- |
| Test both browser bundles | `npm test` or `node qa/run.cjs` |
| Test only the hosted dashboard | `node qa/run.cjs docs` |
| Serve the hosted dashboard | `python -m http.server --directory docs 8000` |
| Check source packaging | `python companion-build/test_build.py` |
| Build a source ZIP without Windows tools | `python companion-build/build.py --source-only` |
| Run isolated native checks on Windows | `powershell -File companion-build/test-native.ps1` |
| Validate updater release assets | `python companion-build/build.py --verify-release` |
| Exercise the actual updater and installer on disposable Windows | `pwsh -File companion-build/test-update-install.ps1` |

For the local website, open `http://localhost:8000/#routes`. GitHub Pages serves `docs/` from `main`.

### Keep generated data in sync

Edit authored routes under `companion-src/routes/`, public catalogs under `companion-src/assets/`, and curated opportunity metadata in `companion-src/assets/opportunity-rules.json`. Rebuild both dashboards after changing these inputs:

```sh
python tools/build-web-routes.py --source companion-src --output docs
python tools/build-web-routes.py --source companion-src --output companion-src/assets/tracker
node qa/run.cjs
```

Shared browser scripts in `docs/` and `companion-src/assets/tracker/` must stay identical; the asset regression suite checks them. The hosted download page, installed local-sync script, entry-point HTML and platform-specific styling are intentionally different.

The browser runner executes **seven suites against two bundles: 14 suite runs**. The navigation suite has **10 integration groups**, and the opportunity engine suite has **eight regression groups** per bundle. The native runner covers library and opportunity logic, release parsing and downloads, Windows staging paths, backups, and recovery. Windows CI also builds the real installer and runs **13 installer/worker smoke checks** in a disposable profile. See [QA coverage and commands](qa/README.md) and the pull request checks for the observed results on a specific revision.

The source-only ZIP includes both editable dashboards, the Visual Studio solution, build tools and QA. It excludes `docs/downloads/` so release archives are not nested inside later source archives. Use the repository's release downloads when you need the published installer.

See [verification notes](VERIFICATION.md) for the test coverage. Game names, artwork, Steam achievement definitions and linked community work belong to their respective owners. Data source links and bundled font licenses are kept with the assets.
