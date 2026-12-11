# Test Checkpoint Runlog

## Browser regression suites

From the repository root, run `node qa/run.cjs` or `npm test`. The runner executes every standalone `qa/*.cjs` suite, except itself, against both `docs/` and `companion-src/assets/tracker/`. Each suite has its own Node.js process. No npm packages, Steam account, API key or network access are required.

There are currently **ten suites**, so the default run produces **20 suite runs** across the two browser bundles. A suite run contains multiple checks; this total is not a count of individual assertions.

Pass a browser root to limit the run, for example `node qa/run.cjs docs`. A failed suite produces a nonzero exit code, and the runner continues to report other failures.

| Suite | Behavior covered |
| --- | --- |
| `assets.cjs` | Shared script parity, entry-point assets, route-pack generation and canonical public catalog copies |
| `bridge.cjs` | Desktop report imports, duplicate run detection, interrupted runs and report validation |
| `catalog.cjs` | Bundled achievement definitions, unknown personal states, snapshot chronology and filtering |
| `navigation.cjs` | **10 integration groups** using each entry point's real production script order: grouped navigation and existing routes, all nine categories, category/status filtering, hidden achievement details, per-game manual context, detected context freshness and overrides, old backups and malformed preferences, popup deduplication, snooze, failed-write recovery and spoiler changes |
| `opportunities.cjs` | **8 regression groups** for the pure engine: multi-category tags, chapter/area matches, unknown Steam status, completed and hidden goals, cumulative progress, game-signal freshness, prerequisites and run conditions, Celeste sides, personal guides, rule purity and canonical metadata copies |
| `route-library.cjs` | Owned-game formats, stable flag codes, prerequisite chains, pinning, undo and batch imports |
| `speedrun-com.cjs` | Public API selection, scopes, selected timing, caching, offline fallback, cooldowns and mismatched responses |
| `challenges.cjs` | Structured goals, baselines, attempt identity, time/death limits, evidence, undo and immutable history |
| `workbench.cjs` | Timer and challenge UI integration, rollback, practice isolation, final split timestamps, explicit community choices and lookup races |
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

The script compiles the core, opportunity, updater, timing, speedrun.com and challenge test suites with the production core code, then runs their shared entry point. It creates no window and does not access a user's progress profile. Updater network tests use a fake HTTP transport; filesystem tests write only under unique temporary directories. See `companion-build/BUILD.md` for compiler and reference-assembly requirements.

The existing 19 library/parsing and duration checks and 31 opportunity checks cover Steam state, chapter/area matching, stale and mismatched signals, manual context, prerequisites, run conditions, cumulative goals and spoilers. The updater suites cover stable versions, legacy releases, missing or ambiguous assets, official download URLs and redirects, server retry timing, bounded downloads, cancellation, SHA-256 failures, staging paths, manifests, pending-release reconciliation, backups and selective rollback. A symlink check explicitly reports a skip if the runner cannot create unprivileged links. The runner prints its actual assertion total; check the pull request's Windows job for the result and commit.

### Actual installer and worker smoke test

After building the full Windows release, run `pwsh -File companion-build/test-update-install.ps1` **only on disposable Windows with PowerShell 7**. The script refuses existing Checkpoint data, registration, shortcuts, or running app/update mutexes. It uses the actual updater worker and NSIS installer with a compiled prior-version fixture, then checks 13 behaviors: waiting for the parent, installing into a path with spaces, exact new executable/version, backup, preserved reports/preferences/unowned files, pending cleanup, and recovery after a verified invalid installer fails to launch. It removes only its own fixture state.

This exercises real installation and the worker's launch-failure recovery. The temporary-file core cases exercise restoration after partial replacement and cleanup of newly introduced files. These tests do not establish that the complete WinForms UI, a live game, or OBS capture was exercised.

`NativeLibraryTests.cs` is the broader WinForms integration suite. It must run with a fresh temporary local application-data profile and a graphical environment. Its safety guard rejects an existing or normal user profile. It covers installed/owned library separation, local feeds, progress persistence, account behavior and clearing a previous game's splits when switching games. The automated core suite does not claim to execute this UI suite.

## Packaging checks

Run `python companion-build/test_build.py` for eight checks covering source-package contents and exclusions, archive integrity, installer manifests, version/tag consistency, and complete release checksums. Run `python companion-build/build.py --source-only` to generate `companion-build/release/CheckpointCompanion-Source.zip` and its `.sha256` file without a Windows compiler.

The source archive deliberately omits `docs/downloads/`; use a tagged release for prebuilt binaries. Extracted source should still pass the browser suites and contain the native build/test entry points.

## CI and release validation

The verification workflow runs browser and packaging tests, builds Windows Debug and Release, executes the native core suite, builds and verifies the NSIS installer, and exercises the actual installer/worker smoke test. It uploads the reviewed build as an Actions artifact with 14-day retention. It does not publish the website or a stable release.

The release workflow validates the version, tests and builds the installer, performs the smoke test, then prepares a **draft GitHub release**. It can run from a version tag or manually from `main`; see [release instructions](../companion-build/BUILD.md). The updater sees a release only after a maintainer publishes it as stable. For the 1.3 updater, [verification run 48685484269](https://github.com/MaksymZhadko/checkpoint-runlog/actions/runs/48685484269) passed 196 native checks, 13 installer/worker checks, 14 browser suite runs and eight packaging tests. Release builds repeat these gates for their own source commit.

Before distributing a rebuilt installer, follow the build instructions, verify the generated checksums, and exercise installation, a game run, the overlay and an actual OBS capture on Windows. Record observed results separately from the historical release notes.

## Speedrun and challenge coverage in 1.4

`qa/workbench.cjs` exercises production script order, real-time/practice pause semantics, clock rollback, final checkpoint timestamps, split undo/skip, comparison isolation, LiveSplit escaping and measured RTA, challenge/timer binding, unknown Steam baselines, legacy challenge migration and async community lookup races. `qa/speedrun-com.cjs` covers public request validation, selected timing and variable scope, mismatched responses, caching, offline fallback and cooldowns. `qa/challenges.cjs` covers definition snapshots, attempt identity/freshness, death deduplication, time limits, review, retries and evidence validation.

Windows core tests compile the production timing, public-API and challenge engines with fixture-driven regression suites. Native UI wiring and real gameplay still need Windows/manual game testing; passing core and installer tests does not certify a community-valid run.
