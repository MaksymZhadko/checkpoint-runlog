# Test Checkpoint Runlog

## Browser regression suites

From the repository root, run `node qa/run.cjs` or `npm test`. The runner executes every standalone `qa/*.cjs` suite, except itself, against both `docs/` and `companion-src/assets/tracker/`. Each suite has its own Node.js process. No npm packages, Steam account, API key or network access are required.

Pass a browser root to limit the run, for example `node qa/run.cjs docs`. A failed suite produces a nonzero exit code, and the runner continues to report other failures.

| Suite | Behavior covered |
| --- | --- |
| `assets.cjs` | Shared script parity, entry-point assets, route-pack generation and canonical public catalog copies |
| `bridge.cjs` | Desktop report imports, duplicate run detection, interrupted runs and report validation |
| `catalog.cjs` | Bundled achievement definitions, unknown personal states, snapshot chronology and filtering |
| `route-library.cjs` | Owned-game formats, stable flag codes, prerequisite chains, pinning, undo and batch imports |
| `workspace.cjs` | Failed backup writes, concurrent import edits, resolved game names, valid UTC dates, exact Steam library counts and installed local-sync races |

These are logic and data regression checks. They do not replace a real browser interaction test or a Windows game/OBS session.

## Native checks

On Windows with Visual Studio Build Tools and the .NET Framework 4.8 developer pack, run:

```powershell
powershell -File companion-build/test-native.ps1
```

The script compiles and runs `NativeCoreTests.cs`. This isolated suite tests library parsing and duration formatting without creating a window or accessing a user's progress profile. See `companion-build/BUILD.md` for the compiler and reference-assembly requirements.

`NativeLibraryTests.cs` is the broader WinForms integration suite. It must run with a fresh temporary local application-data profile and a graphical environment. Its safety guard rejects an existing or normal user profile. It covers installed/owned library separation, local feeds, progress persistence, account behavior and clearing a previous game's splits when switching games. The automated core suite does not claim to execute this UI suite.

## Packaging checks

Run `python companion-build/test_build.py` to check source-package contents, exclusions, archive integrity and installer file-list generation. Run `python companion-build/build.py --source-only` to generate `companion-build/release/CheckpointCompanion-Source.zip` and its `.sha256` file without a Windows compiler.

The source archive deliberately omits `docs/downloads/`; use a tagged release for prebuilt binaries. Extracted source should still pass the browser suites and contain the native build/test entry points.

## CI and release validation

The repository workflow runs browser and packaging tests, builds the Windows solution in Debug and Release, and executes the native core suite. It does not publish the website, create a release or replace installer downloads.

Before distributing a rebuilt installer, follow the build instructions, verify the generated checksums, and exercise installation, a game run, the overlay and an actual OBS capture on Windows. Record observed results separately from the historical release notes.
