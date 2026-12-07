# Checkpoint Runlog

A Windows game companion and a browser dashboard for tracking Steam achievements, route flags, challenge rules, and personal speedruns. Game libraries and progress are stored locally.

**Website** · [Open Checkpoint](https://maksymzhadko.github.io/checkpoint-runlog/) · [Browse route flags](https://maksymzhadko.github.io/checkpoint-runlog/#routes)  
**Windows download** · [Checkpoint Companion installer](docs/downloads/Checkpoint-Companion-Setup.zip)  
**Source** · [Visual Studio solution](CheckpointCompanion.sln) · [Build instructions](companion-build/BUILD.md)  
**Routes** · [Route library and data sources](ROUTES.md) · [Game route files](companion-src/routes) · [Achievement goal index](companion-src/assets/goal-catalog/index.json)

## Getting started

1. Extract the installer ZIP on Windows, close any running copy of Checkpoint, and run `CheckpointCompanion-Setup.exe`. This is an unsigned per-user installer requiring .NET Framework 4.8 or later.
2. Use **Dashboard** to import your Steam library and **Index library achievements** to build offline flags for games in it. A Steam Store library JSON works for uninstalled titles. The optional Steam Web API key for authenticated library lookup is held in memory for that session.
3. Open **Route flags** to select a step for your overlay. Under **Recording** use **Preview desktop HUD** to check its position. For OBS, copy the displayed URL into a 480 × 180 Browser source above Game Capture.
4. Open the web dashboard's **Route library** to browse the same flag codes. Import individual or bundled personal snapshots to see Steam-verified states. Web and native HUD pins are stored separately.

## Repository layout

| Path | Contents |
| --- | --- |
| `companion-src/` | .NET Framework 4.8 Windows Forms code and data |
| `companion-src/routes/` | Source-of-truth game route packs, prerequisites, and adapter event format |
| `companion-src/assets/steam-catalog/` | Valve achievement definitions and per-achievement art |
| `companion-src/assets/goal-catalog/` | Additional offline goals by AppID |
| `companion-build/` | Windows installer and packaging inputs |
| `docs/` | GitHub Pages dashboard, screenshots and Windows downloads |
| `tools/` | Rebuild scripts for the public app-name, goal, timing and route indexes |
| `qa/` | Native and JavaScript regression checks |

To serve the dashboard locally, run `python -m http.server --directory docs 8000` and open `http://localhost:8000/#routes`. A GitHub project site can serve the same files from the `docs` directory on `main`. Run `node qa/route-library.cjs docs` to verify route files after editing them.

See [verification notes](VERIFICATION.md) for the test coverage. Game names, artwork, Steam achievement definitions and linked community work belong to their respective owners. Data source links and bundled font licenses are kept with the assets.
