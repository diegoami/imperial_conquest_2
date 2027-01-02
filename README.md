# Open Imperial Conquest

A modern, moddable reimplementation of *Imperial Conquest 2* (1996) — the game design, the build/release plans, and all code. Does **not** contain the game's executables, data, help files, sounds, or saves; supply files from your own installation when using the tools that read them.

**The reverse-engineering research lives in a separate repository: [diegoami/imperial-conquest-2-research](https://github.com/diegoami/imperial-conquest-2-research)** — save/DAT format writeups, decompiled formulas, evidence-based reports. This repo cites those reports directly.

[Play in your browser](https://diegoami.github.io/open-imperial-conquest/play/?play=1) · [Watch a winning campaign](https://diegoami.github.io/open-imperial-conquest/play/?demo=carthage) · [Strategy guide, campaign reports and OpenIC2 notes](docs/strategy/README.md)

## Quick start

### Watch the Strategist on Windows

In a desktop build containing **Watch Strategist**, open it from the main menu, choose a civilization and select **Watch campaign**. For screen capture, tick **Start paused for recording** first. The Windows package includes the fonts, engine and runtime. Older releases may predate the showcase menu.

### Play on Windows

Open the [v0.12.0 prerelease](https://github.com/diegoami/open-imperial-conquest/releases/tag/v0.12.0)
and choose the x64 installer (`-setup.exe`) or the portable x64 ZIP. For the ZIP,
extract the archive before launching the game. Check [Releases](https://github.com/diegoami/open-imperial-conquest/releases)
for subsequent builds.

### Play on Android

The v0.15.0 test APK runs the public campaign catalog and Strategist demo offline. See the [Android install and build guide](android/README.md).

### Save a campaign

For a Classical Faithful campaign on the strategic map, use **File → Save As**, choose **Original-compatible SAV** and enter a new filename. The game supplies window and interface settings automatically. You do not need another SAV. An explicitly configured `[sav-export]` template in `assets.local.ini` still takes precedence. Existing SAV files are never replaced. Choose **Native JSON** to keep all remake-specific progress and use ordinary Save on the same file. Strategist demos are read-only.

### 1. Install the source-build tools

- The **.NET 10 SDK**.
- **Godot 4.7.2, .NET edition**: the download named `Godot_v4.7.2-stable_mono_win64.zip`, not the standard build, which cannot run C#. Unzip it anywhere. It contains two executables: `Godot_v4.7.2-stable_mono_win64.exe` and `..._console.exe`. Use the `_console` one from a terminal, because it prints errors there.

No original game files are needed to build, test or play: the game reads the shipped data under `data/`.

### Windows shortcuts

With the SDK installed, point `GODOT_EXE` at the unzipped .NET console executable once.
If Godot is already on PATH as `godot` or `godot.cmd`, skip this step.

```powershell
$env:GODOT_EXE = 'C:\path to Godot\Godot_v4.7.2-stable_mono_win64_console.exe'
[Environment]::SetEnvironmentVariable('GODOT_EXE', $env:GODOT_EXE, 'User')
```

From the repository root, choose one command. Close the running game before rebuilding.
The scripts use the current checkout. Run `git pull --ff-only` on main to update it first.

```powershell
.\desktop.cmd                    # build both projects, import resources and open the menu
.\desktop.cmd build              # compile both projects only
.\desktop.cmd watch macedonia    # build and open a live showcase, then press Play
.\desktop.cmd verify macedonia   # build and check the same campaign headlessly
.\desktop.cmd help               # list available nations
```

You can also double-click `desktop.cmd` after Windows picks up the environment change.
For a one-off path append `-Godot "C:\path to Godot\godot.exe"`.
With PowerShell 7 use `pwsh -File scripts/desktop.ps1 watch rome`.
Verification checks one known outcome against its recorded hash. Use the
[experiment lab](https://github.com/diegoami/open_imperial_conquest_lab) for comparisons across seeds.

### 2. Build everything

From the repository root:

```bash
dotnet build IC2.sln                        # the engine, data parsers, CLI, inspector and tests
dotnet build godot/IC2.MapViewer.csproj     # the Godot game UI: NOT part of IC2.sln, so build it separately
```

Build both. `IC2.sln` deliberately leaves the Godot project out, because building it needs Godot's SDK. Godot does not compile the C# itself when you launch it from a terminal, so rebuild the Godot project after every pull.

### 3. Test (optional)

```bash
dotnet test IC2.sln
```

The data tests that read your own original game files skip without `assets.local.ini` ([below](#the-research-inspector-tools-ic2inspect)). CI runs the same: [Actions](https://github.com/diegoami/open-imperial-conquest/actions).

### 4. Play in Godot

In PowerShell, from the repository root, with the path to your unzipped Godot:

```powershell
$godot = "C:\path\to\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
& $godot --headless --path godot --import     # first time only: imports the textures and scenes
& $godot --path godot                         # the game: main menu, New Game, Load, Settings
```

In bash it is the same, with `godot` standing for that executable: `godot --path godot`.

A source checkout needs the import step above to create the font cache. If startup reports missing `.fontdata` files, close the game and repeat the import.

For a [live desktop showcase and real-time recording workflow](docs/strategy/live-observer.md#reproduce-a-browser-win-in-godot), run `& $godot --path godot -- --observe-demo=macedonia` and press **Play**.

Alternatively, start the Godot editor, import `godot/project.godot` and press **Play** (F5). The editor builds the C# itself.

**A packaged build** needs no Godot and no .NET SDK on the machine that runs it. `pwsh scripts/package.ps1` exports a self-contained Windows build to `rendered\export\ic2\`; start `rendered\export\ic2\game\IC2.MapViewer.exe`. Building it needs the Godot 4.7.2 .NET export templates; see [docs/packaging.md](docs/packaging.md).

The research inspector is the same project with its scene named: `& $godot --path godot res://MapViewer.tscn`. It reads your own original DAT and saves, so it needs `assets.local.ini` ([below](#the-research-inspector-tools-ic2inspect)).

### 5. Play in the terminal

Pick a scenario and the nation you play, and the AI plays every other seat:

```bash
dotnet run --project src/IC2.Cli -- --scenario classical-mediterranean --seat rome
```

- `--scenario <id>` loads a scenario from `data/scenarios/`; without it, the CLI loads `toy-3city`.
- `--ruleset <id>` replaces the scenario's ruleset: `classical-faithful` or `improved`.
- `--seat <nation>` makes that nation yours, for example `rome` or `carthage`.
- `--seed <n>` overrides the scenario's seed; every random draw in the game comes from it.

An unknown id is rejected with the list of valid ids. Type `help` for the commands. `save <path>` writes the game to a file, and `load <path>` (or `--load <path>` at start) resumes it. A scripted run on the small toy world: `dotnet run --project src/IC2.Cli -- --script tests/fixtures/cli/demo.txt`.

## Current state

The Godot project plays a game with the map, the context panel, the news log and the battle-result, diplomacy and hotseat-handoff screens, and saves and resumes it. `IC2.Cli` plays the same engine headless. What each release adds is in [release-plan.md §2](docs/release-plan.md#2-the-release-ladder).

Progress lives on GitHub, not in this file: each [task issue](https://github.com/diegoami/open-imperial-conquest/issues?q=label%3Atask)'s `status:*` label, and the [pull requests](https://github.com/diegoami/open-imperial-conquest/pulls). What is next is in the [task catalogue](docs/task-catalogue.md) (open tasks only). How to query the board: [Where the build stands](https://github.com/diegoami/open-imperial-conquest/wiki/Where-the-build-stands) on the wiki.

Operating the project — the task loop, review, bugs, milestone review: [docs/cloud-mode.md](docs/cloud-mode.md); where everything lives: [docs/operating-guide.md](docs/operating-guide.md). The earlier desktop-only process (worktrees, delegated runs) is frozen at the [`archive/desktop-2026-10-20`](https://github.com/diegoami/open-imperial-conquest/tree/archive/desktop-2026-10-20) tag.


## Building the reimplementation

`IC2.Engine` is the headless game engine; its rules are being filled in task by task ([task-catalogue.md](docs/task-catalogue.md)). `IC2.Cli` is a scriptable play harness: T41 shipped the thin demo above, and T23 extends it to every command type plus the view models the Godot UI binds to.

The shipped data is the 334-city `classical-mediterranean` world and scenario, exported from the original by T29, with the `classical-faithful` and `improved` rulesets. `toy-3city` is a deliberately small 3-city / 2-nation fixture for tests, and the `example-*` scenarios are authoring examples ([docs/scenario-authoring.md](docs/scenario-authoring.md)).

`tests/fixtures/corpus.json` is the evidence base the rules are built against: every exact number from the research reports, transcribed once, each with its source report and tag. `tests/fixtures/known-reports.json` pins the real report filenames so a typo'd or invented citation fails CI offline, without the research repo being cloned.

The [strategic-AI evidence](docs/investigations/original-ai-control-and-support.md#army-decision-comparison-after-t248) records the bounded 16-start, five-round T249 recheck and measured helper boundaries. The owner's 2026-10-31 policy reserves #925's reachable resupply/garrison/emergency tiers for Improved; T250 gives Classical Faithful the original destinations and swing/stay-put walk, without emergency. T251 keeps trade swaps in one ordered pass; T252 chooses the recruitment order city once. These bounded corrections do not establish whole-turn or native Windows parity. [The long-run account](docs/investigations/original-ai-control-and-support.md#long-run-execution-evidence-at-v090) separates first decisions from executed endpoints. #1726 fixes the spent-move gate; #1728 implements the then-measured continuation/city>100 walk contacts. The [research `4bacb8e`](https://github.com/diegoami/imperial-conquest-2-research/blob/4bacb8e/docs/reports/2026-11-02-remake-11f713e2-recheck.md) recheck of remake `11f713e2` replays 145 anchored turns without error: capital-army rows fall from 410 to 4 (the later-attributed war rows below), enemy-city rows from 17 to 1 (Sidon), and other-city rows to zero. Sidon measures a third D734 siege caller, EBE8 garrison fallback → DBA8 at `0x44ECD6`, with score 84, nine moves and war with the city owner; [PR #1731](https://github.com/diegoami/open-imperial-conquest/pull/1731), commit `e1772c52`, adds that guarded city contact to both remake garrison construction paths. The [later v0.9.1 recheck at research `570aff8`](https://github.com/diegoami/imperial-conquest-2-research/blob/570aff8/docs/reports/2026-11-03-remake-v091-recheck.md) independently confirms Sidon: enemy-city rows fall from one to zero over 145 anchored turns, with 144/145 turns retaining the same reported difference counts. A new Ptolemaic run finds the separate no-command full-budget gate omission ([#1739](https://github.com/diegoami/open-imperial-conquest/issues/1739)): one 19,300-troop army has eight moves against allowance ten. The [later Ptolemaic position attribution](https://github.com/diegoami/imperial-conquest-2-research/blob/bc8d720/docs/reports/2026-11-03-ptolemaic-longrun-positions.md) separates four causes across ten rows: the no-command budget gate, pending-human-battle capital defence (#1741), resupply-city table ties (#1742), and new-fleet launch placement (#628). Five further rows depend on draws, without identifying the particular random calls. These Wine/code findings do not establish native Windows or full state/RNG parity. The earlier four port/hunt fleet rows remain separate from the newly measured launch defect. Native Windows AI-contact and global-RNG parity remain unproved. The [diplomacy follow-up at research `264098b`](https://github.com/diegoami/imperial-conquest-2-research/blob/264098b/docs/reports/2026-11-03-diplomacy-longrun.md) attributes the four war rows to war/alliance rolls and battle/treaty changes to protection, rather than a measured deterministic diplomacy defect. Across seven starts and three rounds (330 seat-turns), it reports 326 matching, three roll-only and one after-divergence seat, with zero deterministic differences; hooked/plain saves agree in 21/21 rounds. This Wine sample does not measure distributions or native Windows parity. Its code-only D3 trade-order finding motivates T274/[#1732](https://github.com/diegoami/open-imperial-conquest/issues/1732): Original AI prioritizes first-sweep non-leading nations, then still-eligible skipped war leaders in table order if live capacity remains; Improved keeps its single scan. The initial scan shares the existing strict running-war predicate and retains its leader set across higher-priority war/alliance writes, while trade eligibility/caps remain live; this is a bounded correction within the scored driver, not full monolithic diplomacy parity. The report's intake did not independently recheck the individual battle/treaty/protection chains. The bounded Seleucid turn-26 replay in [research `e449768`](https://github.com/diegoami/imperial-conquest-2-research/blob/e449768/docs/reports/2026-11-02-seleucid-turn26-overthrow.md) confirms human overthrow under Wine, native Windows and remake `11f713e2` from the same start with the logged seed. Research independently verified identical executable bytes and both message screenshots; the public v2 asset uses a Windows game-window crop. This intake did not rerun or download them. The full campaign’s unpainted Wine battle window was not exactly reproduced and remains unexplained. Selected-seat watch continuation is an approved T83 design (owner decision on [PR #375](https://github.com/diegoami/open-imperial-conquest/pull/375), review N2/N3; `GameSession.cs:105–112`, distinguished from final-human hotseat exit at `1296–1312`). Native confirmation covers only this bounded overthrow, not other AI contacts, unmodified retail, global RNG or whole campaigns.

The [released v0.9.3 recheck](docs/investigations/original-ai-control-and-support.md#released-v093-recheck-cross-class-search-boundary) confirms live-map launch, the Caspian AI build-city correction and embarked-offer landing in the measured Wine replays. T276 covered same-class failed searches only. T277 extends the initial signal to no-ferry and adjacent-embark cases and continues capital defence while a tactical battle is pending (#1758/#1741); instant resolution remains unchanged. Adjacent-fleet failure signalling is code-confirmed but unmeasured. Human Build fleet #600 remains separate; no native Windows or general RNG parity is established.

The [SAV compatibility evidence](docs/game-design.md#original-save-compatibility--confirmed-format-designed-policy) distinguishes the current canonical writer policy from bounded callback/lifecycle/canary findings. Those findings add no owner-JSON conversion or native Windows acceptance, and leave GUI indirect calls and unexercised states open.

The [November 5 all-AI evidence evaluation](docs/investigations/original-ai-control-and-support.md#november-5-all-ai-audit-evidence) distinguishes measured v0.9.4 improvements and diplomacy draws from the phase/support timing, mobilisation, build-city and walk-end support corrections scoped by T282. The research coverage matrix is not a whole-AI parity claim; original runtime evidence remains Wine-only, and the owner's Instant and observer designs remain explicit exceptions.

## The research-inspector tools (`IC2.Inspect`)

Predates the reimplementation — a read-only C#/.NET CLI and Godot viewer for original `.DAT`/`.sav` files, built during the reverse-engineering phase and still useful for inspecting real save data. Point it at your own files:

```ini
# assets.local.ini (copy from assets.example.ini; git-ignored, machine-specific)
[assets]
directory = C:\path\to\imp_conq_original
```

Saves go in a `saves` subfolder of that directory; screenshots (`<save-number>.<image-number>.png`) and recordings (`.mp4`) in sibling `screenshots`/`recordings` folders — both git-ignored, reference material only.

```text
dotnet build src/IC2.Inspect/IC2.Inspect.csproj
dotnet run --project src/IC2.Inspect/IC2.Inspect.csproj -- --save "saves/1,sav.sav"
dotnet run --project src/IC2.Inspect/IC2.Inspect.csproj -- --compare-saves saves/1.sav saves/4.sav
dotnet run --project src/IC2.Inspect/IC2.Inspect.csproj -- --inspect-city saves/11_supply.sav Rome
dotnet run --project src/IC2.Inspect/IC2.Inspect.csproj -- --inspect-army saves/11_supply.sav 100 42
dotnet run --project src/IC2.Inspect/IC2.Inspect.csproj -- --inspect-nation saves/11_ptol.sav Ptolemaic
dotnet run --project src/IC2.Inspect/IC2.Inspect.csproj -- --inspect-turn saves/12_ptol.sav
dotnet run --project src/IC2.Inspect/IC2.Inspect.csproj -- --list-armies saves/11_supply.sav Rome
dotnet run --project src/IC2.Inspect/IC2.Inspect.csproj -- --list-fleets saves/11_supply.sav
dotnet run --project src/IC2.Inspect/IC2.Inspect.csproj -- --list-mercenaries saves/11_supply.sav
dotnet run --project src/IC2.Inspect/IC2.Inspect.csproj -- --to-json saves/11_supply.sav rendered/11_supply.json
dotnet run --project src/IC2.Inspect/IC2.Inspect.csproj -- --render-map rendered/map.svg
```

Run from the repository root. `--compare-saves` reports hashes, map transitions, and city/army/fleet-record byte changes between two saves. `--inspect-city`/`--inspect-army`/`--inspect-nation`/`--inspect-turn` print one entity's decoded fields. `--list-armies`/`--list-fleets`/`--list-mercenaries` enumerate without needing coordinates. `--to-json` dumps everything known about a save (turn, all nations, all cities with garrisons, all armies, all fleets, all mercenary offers) to one file. `--render-map` writes an SVG from the DAT's terrain/cities. `--config <path>` selects a different INI for automation. Never executes or modifies the original game.

### Godot map viewer (part of the inspector)

The Godot project's main scene is the game (above). The research inspector is its `res://MapViewer.tscn` scene: after setting `assets.local.ini`, run that scene. It draws the original's 320×140 map and 334 cities from your DAT and a save, with a click on a city/army/fleet marker for its decoded fields, a nation selector, and the save's calendar header. It is read-only and never touches the engine.

## Further reading

- [Cloud mode](docs/cloud-mode.md) — start here: the whole process on one page. [Operating guide](docs/operating-guide.md) — where everything lives.
- [Game design](docs/game-design.md) and the archived [design audit](docs/design-audit.md) — what the reimplementation will be, and the decisions behind it.
- [Task catalogue](docs/task-catalogue.md) — the build tasks and their dependency graph.
- [Build process](docs/build-process.md) — merge gates, labels and git conventions. [Milestone review](docs/milestone-review.md) and [artifacts](docs/artifacts.md).
- [Evidence pipeline](docs/evidence-pipeline.md) — the `/process-evidence` skill that turns new saves/recordings/notes into research-repo findings and then game-design implications.
- [Investigations](docs/investigations/README.md) — this repository's own evidence write-ups.
- [Browser game design](docs/design/web-brief.md) — the v0.13.0 interface brief with acceptance criteria and [mockups](docs/design/web/08-annotated-screen-flow.svg); rationale in [web-interface.md](docs/design/web-interface.md). Tracked under [#1905](https://github.com/diegoami/open-imperial-conquest/issues/1905).
- [Release plan](docs/release-plan.md) — how tasks turn into version tags and releases.
- Research repository ([diegoami/imperial-conquest-2-research](https://github.com/diegoami/imperial-conquest-2-research)): [roadmap](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/roadmap.md), [research notes](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/research.md), and the full [reports index](https://github.com/diegoami/imperial-conquest-2-research/tree/main/docs/reports) — the evidence-based findings the design cites throughout.

### Local diagnostics

The game keeps engine logs under `user://logs/` and a structured journal under
`user://logs/diagnostics/`. On Windows the usual expansion is
`%APPDATA%/Godot/app_userdata/Open Imperial Conquest/logs/`; engine user-data
overrides can change the actual location. Settings (`settings.json`) live in
the same folder. From v0.14.0 the running game's saves live in
`Documents/Open Imperial Conquest/saves/`; earlier builds kept them in `saves/`
in the user-data folder, and the first launch copies them across and leaves the
old folder untouched. If that folder cannot be written, saves stay in the
user-data folder. Builds before the rename to *Open Imperial Conquest* used
`app_userdata/Imperial Conquest 2 Map Viewer/`; the first launch copies that folder's saves and
settings across and leaves the old folder untouched.
Startup run ID, UTC time and build label link the engine log to its journal.
After a hang or crash, copy this entire logs folder before any further launch of
this project on the same machine: game, editor and headless checks can rotate the
engine logs and, when they create the app, the journal in the same user directory.
The journal retains five files of at most 1 MiB each and flushes operation boundaries
to the operating system. This is no power-loss guarantee. Engine logs retain five
files but their current file has no documented byte-size limit; see
[Godot file logging settings](https://docs.godotengine.org/en/4.6/classes/class_projectsettings.html#class-projectsettings-property-debug-file-logging-max-log-files).

Logs stay local. The custom journal restricts private fields; raw engine logs may
contain engine-generated paths, so review them before sharing. Diagnostics can
identify emitted errors and the last flushed operation, but provide no native
crash handler and cannot guarantee a native stack or a message the engine never
emitted. Diagnostic receipts are designed instrumentation, not recovered original-game evidence.

`DiagnosticsCheck` removes its generated `logs/diagnostics-check-<guid>` sandbox
after a normal or engine-error run. An explicit `--diagnostics-output=<directory>`
or child-flush mode retains output for independent readback; the caller must remove
that isolated directory after collecting the evidence.
