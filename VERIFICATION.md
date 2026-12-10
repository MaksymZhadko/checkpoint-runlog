# Checkpoint Companion verification

## Development regression coverage — December 10, 2026

The current source adds targeted fixes for failed backup restores, imports that lose resolved names, edits overwritten during local report synchronization, impossible snapshot dates, incomplete saved Steam libraries, extreme-duration formatting and stale split counts after changing games. New tests reproduce those behaviors. `node qa/run.cjs` runs the hosted and installed browser bundles; see [QA commands](qa/README.md) for the full test matrix.

The source-packaging path now includes the editable website, native project, development instructions and test runner while excluding nested release downloads. A source-only archive can be generated without compiling a Windows binary.

GitHub CI validates browser behavior, source packaging, Windows Debug/Release compilation and the isolated native core suite. A successful CI run does not establish that a live Windows game or OBS capture was tested. The broader native UI suite remains separate and requires a fresh temporary profile and a graphical environment. Installer ZIPs are still the previously published 1.2.0 artifacts until a new release is built.

## Historical 1.2 release verification

The sections below are the verification record shipped with the 1.2 release. They describe that release's tests, not a rerun of its live services or UI checks for the current development changes.

The Windows application and setup program target .NET Framework 4.8. The solution rebuilt in Debug and Release using Microsoft MSBuild and the official reference assemblies on Linux. The installer was compiled with NSIS. The released installer payload was extracted and compared byte for byte with the compiled program and staged files.

## Steam and game tracking

The integration audit exercised 79 checks across Steam game discovery and profile parsing, game save and route processing, collectible events, the achievement store, account switching and the local dashboard export. A live public Metro Exodus profile returned 4 unlocked and 64 locked. A private profile and a blank account each displayed 68 unknown. The JavaScript snapshot reader accepted all five outputs from the C# integration test, which contained no personal account ID or API key.

The bundled databases contain 68 entries for Metro Exodus, 68 for Metro Exodus Enhanced Edition, 63 for Hollow Knight and 32 for Celeste. An existing Celeste save loaded eight route flags without triggering a false finish. The independently rebuilt optional Everest mod and its packaged copy each resolved all 42 referenced game API members.

## Overlay and interface

The WinForms dashboard, achievement catalog, recording page and compact layout were exercised with Mono on a virtual display. The HUD was tested for placement, visibility, automatic dismissal of the 15-second preview and independence from the OBS browser feed. Tests exercised simultaneous HTTP requests and an idle browser connection while the feed was polling.

The hosted dashboard was checked in a browser for catalog search, switching games, displaying unknown states and switching between the database and the editable guide checklist. The following regression suites run with Node.js from the extracted source folder using only built-in modules.

```sh
node qa/bridge.cjs
node qa/catalog.cjs
```

The release has not been tested in a live Windows game or an actual OBS recording session. The optional mod has been compiled and its protocol tested without playing a live Everest session. Personal progress requires a result visible to Steam for that account and title.

## Version 1.2 route library

The hosted and local browser bundles were checked for library import, backup compatibility, flag code stability, prerequisites, pinning, undo, resolving title-only and ID-only imports, and matching the independent LiveSplit directory. An in-browser run checked Metro 2033 Redux's D01 against its source and verified that pinning and checking survived a reload. A verified private batch of 29 Steam snapshots was merged in both dashboards and the rendered counts matched the per-game source data. Personal records are excluded from this repository.

The native library suite passed 34 checks, including a large ID-only import, AppID/name lookup, JSON/XML/CSV parsing, separation of installed and owned games, the loopback library feed, signed-in reply validation, account-scoped personal states, bulk indexing, restart, pause and server retry timing. A separate live run fetched 15 Portal achievements and successfully reused the offline copy on the second pass.

Run the additional browser suite with `node qa/route-library.cjs`. Native QA entry point `NativeLibraryTests` is included in `qa/NativeLibraryTests.cs`. Compiling that file together with the companion C# files as a test executable allows it to exercise the production internals.
