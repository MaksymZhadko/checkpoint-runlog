# Speedrun and challenge guide — Checkpoint 1.4

Checkpoint combines a Windows timer and overlay, a browser practice workspace, personal challenge checklists, and a read-only connection to speedrun.com. Its local timing records are evidence for your review. They are not automatically submitted or approved leaderboard runs.

## Start a normal speedrun

1. Select your game. Open **speedrun.com**, search its name, and choose the correct game and edition from the results.
2. Choose a full-game or individual-level category. Choose the level when required, then explicitly select the required version, difficulty, and other category variables. Read the displayed rules and their retrieval date.
3. Choose **Use category for timer**. On Windows, this copies the category and its timing method into **Speedrun workbench**. In the browser, game-time and load-removed categories remain practice timing; a persistent notice explains that they need a compatible desktop adapter.
4. Enter your ordered checkpoint names in **Run setup** / **Split setup**. Use a unique name for each checkpoint. The Windows page can copy the bundled route's area names as a starting point; edit them to match your chosen category.
5. On Windows, open **Steam & timing** and choose **Manual**, **Start event**, or **Game launch**. A game-launch timer includes intros and menus. It is useful for a session but does not identify a leaderboard's start condition.
6. Start, split, and finish using buttons or shortcuts. Finish saves the run. A configured final split fixes the final checkpoint timestamp; a later Finish saves that timestamp. Reset keeps an interruption report on Windows.
7. In **Run history & exports**, select an attempt and export its JSON evidence or LiveSplit `.lss` file. Review the video and official rules before submitting through speedrun.com.

The speedrun.com integration searches public games, loads category/level/variable rules, and reads filtered leaderboards. It does not need an API key or login. Account sign-in and submissions happen on the official website. Changing a community mapping does not rewrite a running attempt's captured selection.

## Timing methods

| Method | Windows companion | Browser timer |
| --- | --- | --- |
| Real time | Monotonic clock; includes practice pauses | Session clock; continues through practice pauses and persists across reloads |
| Active time | Excludes manual pauses; practice only | Excludes manual pauses; practice only |
| Game time | Explicit `CP|GameTime|milliseconds` samples from a compatible adapter | Use the desktop; the browser does not infer game time |
| Real time without loads | Explicit, fresh `CP|LoadState|0/1` heartbeat and continuous coverage | Use the desktop; the browser cannot observe game loading |

Game-time and load-state signals expire after three seconds. Missing or incomplete game-time/load evidence is displayed as unavailable. A Windows report falls back consistently to RTA for its legacy duration and split fields, while its detailed `timing` block preserves which selected-method samples were missing. That fallback does not become a valid game-time or load-removed PB.

Loading events alone are not a universal game integration. The adapter must know the selected game's loading state and its category start/finish conditions. See the exact event protocol in [event-format.txt](../companion-src/routes/event-format.txt). Arbitrary LiveSplit integrations in the route directory are links to community projects; Checkpoint does not download or execute them automatically.

## Splits, comparisons, and HUD

- **Split** records the next checkpoint. Adapter splits must match its configured name; duplicate and out-of-order events are ignored.
- **Undo split** removes the last checkpoint and revokes its linked challenge checkpoint evidence.
- **Skip checkpoint** leaves an explicit skipped entry. The attempt remains available in history but cannot set complete-route comparisons.
- **PB and sum of best** use compatible completed attempts. Windows also compares the start source and exact saved community or personal-challenge definition. Paused practice, skipped checkpoints, incomplete timing, and different categories do not mix into the same comparison.
- The Windows overlay can show the next speedrun checkpoint while a configured route is active. Use the split-HUD setting to keep achievement/collectible focus instead. Recording still controls visibility, display, corner, and the OBS Browser Source.
- LiveSplit exports contain cumulative checkpoint times and measured clocks. Browser exports require reliable RTA for each recorded split; older pause-excluded records without that evidence should be exported as JSON.

### Windows shortcuts

All shortcuts below use **Ctrl + Alt**. The Dashboard lists only shortcuts Windows successfully registered.

| Key | Action |
| --- | --- |
| F5 | Start |
| F6 | Toggle overlay |
| F7 | Split |
| F8 | Check selected route flag |
| F9 | Practice pause / resume |
| F10 | Undo split |
| F11 | Skip checkpoint |
| F12 | Finish |
| R | Reset current attempt, with confirmation |

In the browser's Speedrun page: **Space** starts/splits, **P** pauses/resumes controls, **Z** undoes, **S** skips, and **R** requests a reset. Shortcuts are suppressed while editing fields or using a dialog.

## Run a personal challenge

Open **Challenges** on Windows or **Personal challenges** in the browser. Add a preset for your selected game, then review its difficulty, completion scope, and goals before starting. Generic highest-difficulty/100%, no-death, and timed-practice templates work for custom games. Game templates cover Metro Exodus and Enhanced Edition, Metro 2033 Redux, Celeste, and Hollow Knight.

“100%” needs an explicit scope. Campaign collectibles, all Steam achievements, all optional content, and DLC completion can be different goals. Some achievement sets require separate playthroughs. Presets are editable personal routes and never pretend to be official speedrun.com categories.

A challenge can combine:

| Goal | What Checkpoint records |
| --- | --- |
| Full-run rule / checklist | Your explicit confirmation after finishing, such as difficulty, weapon restriction, or completed collection |
| Checkpoint | A matching split or supported route event; a manual check is labeled manual evidence |
| Achievement during attempt | A known baseline and later fresh unlock for the same game and tracked account |
| Previously owned achievement | Account progress, explicitly separate from an unlock in this attempt |
| Finish | The linked timer report ended as completed; this alone does not prove game completion |
| Time limit | Continuous real time, including manual pauses |
| Death limit | Deduplicated supported death events and manual death logging; full-attempt coverage still needs review |

**Start challenge + timer** takes a snapshot of the rules and binds them to that exact run. On Windows, **Arm for automatic start** waits for the configured game-launch or compatible start event; the next matching start binds the armed challenge. Manual start mode needs to be changed before arming. Rules cannot be edited while an attempt is active or awaiting review. Retry creates a new attempt; previous evidence stays in history. Duplicating or deleting a definition also preserves historical attempts.

Personal challenges use their own comparison identity. Campaign-only finish signals are ignored during a challenge so a normal story ending cannot automatically terminate a longer completionist route. Finish the challenge's linked timer when its stated scope is complete. Missing full-run evidence leaves the result in **Needs review**. A failed death or time limit remains failed; a later confirmation cannot erase it.

When a Steam achievement was already unlocked, Steam cannot unlock it again for every replay. Use a fresh compatible game event or a manual confirmation for repeated challenges. Unknown or incomplete snapshots do not establish a new-unlock baseline. New desktop snapshots include the selected Steam account ID so the browser can avoid mixing accounts; older snapshots remain usable for browsing and manual review.

## Data, connectivity, and practical limits

Settings and native reports remain under `%LOCALAPPDATA%\CheckpointCompanion`. Browser workspaces remain in that browser's local storage; use **Backup & restore** to transfer them. The installed dashboard can import native reports while the companion is open. Hosted and installed browser profiles remain independent.

Rules are cached for six hours and leaderboards for 90 seconds. A provider error may show a clearly dated stale cache for up to 30 days. Rules and board freshness are displayed separately. HTTP 420/429 responses trigger a cooldown. Public requests never submit runs or carry account credentials.

Actual game support depends on adapters. Existing Celeste save/add-on and Metro ending-unlock paths retain their documented scope. A process detector, Steam achievement bit, or generic save-file comparison cannot reveal arbitrary deaths, exact game time, all collectibles, or difficulty changes. Checkpoint keeps those limitations visible rather than awarding a challenge from missing data.

## Sources

- [speedrun.com API overview](https://github.com/speedruncomorg/api)
- [Categories and rules](https://github.com/speedruncomorg/api/blob/master/version1/categories.md)
- [Variables and scopes](https://github.com/speedruncomorg/api/blob/master/version1/variables.md)
- [Leaderboards and timing filters](https://github.com/speedruncomorg/api/blob/master/version1/leaderboards.md)
- [API throttling](https://github.com/speedruncomorg/api/blob/master/throttling.md)
- [LiveSplit XML run writer](https://github.com/LiveSplit/LiveSplit/blob/master/LiveSplit/Model/RunSavers/XMLRunSaver.cs)

Game rules and leaderboard data are provided by speedrun.com under CC BY-NC 4.0. Game-specific achievement definitions remain attributed through the bundled Steam catalogs and route source links.
