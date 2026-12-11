# Test Checkpoint Runlog

## Browser regression suites

From the repository root, run `node qa/run.cjs` or `npm test`. The runner executes every standalone `qa/*.cjs` suite, except itself, against both `docs/` and `companion-src/assets/tracker/`. Each suite has its own Node.js process. No npm packages, Steam account, API key or network access are required.

There are currently **seven suites**, so the default run produces **14 suite runs** across the two browser bundles. A suite run contains multiple checks; this total is not a count of individual assertions.

Pass a browser root to limit the run, for example `node qa/run.cjs docs`. A failed suite produces a nonzero exit code, and the runner continues to report other failures.

| Suite | Behavior covered |
| --- | --- |
| `assets.cjs` | Shared script parity, entry-point assets, route-pack generation and canonical public catalog copies |
| `bridge.cjs` | Desktop report imports, duplicate run detection, interrupted runs and report validation |
| `catalog.cjs` | Bundled achievement definitions, unknown personal states, snapshot chronology and filtering |
| `navigation.cjs` | **10 integration groups** using each entry point's real production script order: grouped navigation and existing routes, all nine categories, category/status filtering, hidden achievement details, per-game manual context, detected context freshness and overrides, old backups and malformed preferences, popup deduplication, snooze, failed-write recovery and spoiler changes |
| `opportunities.cjs` | **8 regression groups** for the pure engine: multi-category tags, chapter/area matches, unknown Steam status, completed and hidden goals, cumulative progress, game-signal freshness, prerequisites and run conditions, Celeste sides, personal guides, rule purity and canonical metadata copies |
| `route-library.cjs` | Owned-game formats, stable flag codes, prerequisite chains, pinning, undo and batch imports |
| `workspace.cjs` | Failed backup writes, concurrent import edits, resolved game names, valid UTC dates, exact Steam library counts and installed local-sync races |

These are logic and data regression checks. They do not replace a real browser interaction test or a Windows game/OBS session.

For focused checks of the new tracker behavior:

```sh
node qa/navigation.cjs docs
node qa/opportunities.cjs docs
```

Pass `companion-src/assets/tracker` instead of `docs` to check the installed dashboard. The navigation harness uses a stub DOM and local file-backed requests. Its category and popup checks exercise the production event handlers, but it does not establish visual layout, focus behavior in an actual browser, or desktop popup placement.

The opportunity metadata currently covers **280 achievement entries across five Steam AppIDs**, with **113 chapter/area mappings**. The metadata checks verify that curated IDs exist in the bundled game catalogs and that both dashboards carry the canonical rules. They do not prove that every game condition or community guide is complete. A category suggestion alone must never establish current availability; unknown Steam progress remains `needs-check` when its context matches.

## Native checks

On Windows with Visual Studio Build Tools and the .NET Framework 4.8 developer pack, run:

```powershell
powershell -File companion-build/test-native.ps1
```

The script compiles `NativeCoreTests.cs` and `NativeOpportunityTests.cs` with the production core code, then runs their shared entry point. The isolated suite contains **19 library/parsing and duration checks plus 31 opportunity checks: 50 expected checks**. The opportunity cases cover category classification, known versus unknown Steam state, chapter/area matching, signals from another game, stale and future signals, manual context, prerequisites, mode/difficulty restrictions, unobserved run history, cumulative goals, spoilers and API aliases. It creates no window and does not access a user's progress profile. See `companion-build/BUILD.md` for the compiler and reference-assembly requirements.

The 50-check native total describes the configured suite. Check the pull request's Windows job for the observed execution result and commit; a configured test count alone does not establish a passing result.

`NativeLibraryTests.cs` is the broader WinForms integration suite. It must run with a fresh temporary local application-data profile and a graphical environment. Its safety guard rejects an existing or normal user profile. It covers installed/owned library separation, local feeds, progress persistence, account behavior and clearing a previous game's splits when switching games. The automated core suite does not claim to execute this UI suite.

## Packaging checks

Run `python companion-build/test_build.py` to check source-package contents, exclusions, archive integrity and installer file-list generation. Run `python companion-build/build.py --source-only` to generate `companion-build/release/CheckpointCompanion-Source.zip` and its `.sha256` file without a Windows compiler.

The source archive deliberately omits `docs/downloads/`; use a tagged release for prebuilt binaries. Extracted source should still pass the browser suites and contain the native build/test entry points.

## CI and release validation

The repository workflow runs browser and packaging tests, builds the Windows solution in Debug and Release, and executes the native core suite. It does not publish the website, create a release or replace installer downloads.

The organized menu and context-based achievement changes remain on the **review branch**. The downloadable installer is still **1.2.0**; no new installer or live website deployment accompanies these source changes. A workflow's configuration is not evidence that the current revision has passed it.

Before distributing a rebuilt installer, follow the build instructions, verify the generated checksums, and exercise installation, a game run, the overlay and an actual OBS capture on Windows. Record observed results separately from the historical release notes.
