# Recording a winning campaign in real time

[Choose a civilization](README.md) · [Recorder](../../scripts/record-strategist.mjs) · [Existing Godot observer pilot](../observer-recordings.md)

## Which recording shows the battles?

| Capture | Eligible field battles | What appears in the video |
| --- | --- | --- |
| [Godot desktop showcase](live-observer.md#reproduce-a-browser-win-in-godot) with OBS | Tactical simulation for all nations | Campaign map and animated tactical boards for the chosen nation |
| Browser demo with default settings | Same tactical simulation with showcase settings | Campaign map and cumulative field battle count |
| [Browser with battles enabled](https://diegoami.github.io/imperial_conquest_2/play/?demo=macedonia&show-battles=on) | Same tactical simulation | Campaign map and tactical moves for the chosen nation |
| Headless desktop verification | Same tactical simulation and watched timelines | Console result only, no video |

In the Macedonia showcase on seed 60182 the browser counted **178** field battles. Godot captured **106** tactical timelines involving Macedonia. The other **72** were between other nations. Both verification runs ended with the same hash, 334 cities on round 444. The headless command prints `fieldBattles=178 watched=106`.

The browser resolves each battle before updating the campaign map. Its counter includes battles between other nations. Desktop replays the watched encounters from the moves the generals just made. **Skip** only shortens the presentation. **Quick results** in a custom game changes how the battle is resolved and can change the campaign. Sieges and naval combat use separate rules.

## Record the desktop game in real time

Use the [Godot .NET setup](../../README.md#quick-start) from a checkout that includes the showcase launcher. From the repository root in PowerShell, run `& $godot --path godot -- --observe-demo=macedonia`. The game waits on the opening map. Add its window to OBS, check audio levels, set the observer speed and choose **Start Recording** before pressing **Play**. Leave battles running to record the full tactics. Stop after **Verified conquest** and keep the console summary with the video. The [desktop instructions](live-observer.md#reproduce-a-browser-win-in-godot) include a fast verification command. The older [movie writer pilot](../observer-recordings.md) uses a separate workflow.

### Record the tactical showcase in segments

Use the same build for each clip. `--observe-until` is the absolute campaign round. The game stops after the movement and battle playback leading into that round. `--observe-save` writes a new native JSON checkpoint with the Strategist's plans and battle settings. A new clip can start from that file or from any earlier checkpoint. Map and battle presentation start fresh on load.

From the repository root in PowerShell, create a folder for the clips and saves.

```powershell
$recording = Join-Path (Get-Location).Path 'rendered/macedonia-tactical'
New-Item -ItemType Directory -Force -Path $recording | Out-Null
$round40 = Join-Path $recording 'round-040.json'
$round80 = Join-Path $recording 'round-080.json'
$recordingLayout = @('--observe-panels=minimap,news', '--observe-minimap=towns,armies,fleets')
```

`--observe-panels` accepts `minimap`, `selection`, `news`, `log`, or `none`. When only the minimap and News are open, the minimap fits its content and News fills the rest of the column. `--observe-minimap` accepts `towns`, `armies`, `fleets`, or `none`. Separate multiple choices with commas. The marks are pinned to the Strategist's nation in a Strategist campaign, even when you inspect another nation. Pass the same layout flags to each clip. They do not change the campaign or your saved settings.

Record the first 40 rounds with the built-in Movie Maker.

```powershell
& $godot --path godot --windowed --resolution 1920x1080 --fixed-fps 30 `
  --write-movie (Join-Path $recording 'round-000-040.ogv') -- `
  --observe-demo=macedonia --observe-until=40 "--observe-save=$round40" `
  --observe-autoplay --observe-quit @recordingLayout
```

Resume that checkpoint and record through round 80.

```powershell
& $godot --path godot --windowed --resolution 1920x1080 --fixed-fps 30 `
  --write-movie (Join-Path $recording 'round-040-080.ogv') -- `
  "--observe-load=$round40" --observe-until=80 "--observe-save=$round80" `
  --observe-autoplay --observe-quit @recordingLayout
```

The exit finalizes the clip. Wait for `Observer segment complete` in the console, which reports the round, campaign hash and checkpoint path. The Windows package can also capture with `--write-movie` when you give it an `.avi` filename. AVI has a 4 GB limit per clip. Use the Godot editor build and `.ogv` for longer clips. [Godot Movie Maker formats](https://docs.godotengine.org/en/stable/tutorials/animation/creating_movies.html)

For Bandicam or OBS, omit `--write-movie`, `--fixed-fps`, `--observe-autoplay` and `--observe-quit`. Start capture before pressing **Play**. Stop capture when the paused game reaches the boundary. To redo a clip, use the same starting checkpoint and a new filename for the output and any new checkpoint. The final clip can end early if the campaign reaches its conclusion before the requested boundary.

## Record the browser game in real time

[Player reports](player-reports.md) are the default. To specify them explicitly, pass the URL `http://127.0.0.1:8781/?information=player` in quotes. The recorder uses the [restricted results](../../artifacts/experiments/staging/player-victories.json), checks the checkbox and winning hash, and adds `-player-focus` to filenames. To reproduce the earlier campaign-only recordings with exact Focus values, use `?information=campaign` and the historical `-player` suffix. In this mode `all` includes only verified restricted wins. Label the information setting in the video description. The [campaign-only references](../../web/IC2.Web/wwwroot/data/strategist-campaign.json) retain all nine starts. Rome and Media have no winning hash in this series. The original nine openings use full information.

Use a separate computer for unattended recording. The recorder opens a fresh Chromium session, captures the actual web app at 1920 × 1080 and 25 fps, and waits for the live campaign to finish. It leaves the game clock and delays alone. It records the strategic map and field battle counter. To include the tactical moves for your nation pass `"http://127.0.0.1:8781/?show-battles=on"` as the base URL. This adds real playback time. Leave the tab in the foreground. The browser recording is silent.

Use the shortest campaign, Rome, as a pilot. Let the computer stay awake. Avoid heavy competing work. The default pause between rounds is now 1.5 seconds. Earlier recordings used 0.35 seconds. Wall-clock time depends on CPU performance and the battles. A full batch takes the sum of the nine sessions plus encoding. Separate computers can take disjoint lists of civilizations.

### Set up the browser recording computer

Install Git, Node 22 or 24, .NET 10 SDK, Python 3 and FFmpeg with libx264 and ffprobe. Use a clean checkout of the same revision for the site, catalog and recorder. From the repository root run the following.

```sh
dotnet publish web/IC2.Web -c Release -o rendered/record-site
node scripts/check-web-publish.mjs rendered/record-site/wwwroot
npm install --prefix rendered/record-tools --no-package-lock playwright@1.56.1
npx --prefix rendered/record-tools playwright install chromium ffmpeg
python3 -m http.server 8781 --bind 127.0.0.1 --directory rendered/record-site/wwwroot
```

On Linux the Playwright install may need `--with-deps`. On Windows use `py -3` for Python. Leave the local server running. In another terminal at the same checkout run the pilot.

```sh
node scripts/record-strategist.mjs http://127.0.0.1:8781/ rendered/record-tools rendered/pilot rome
```

Use a new folder for the batch. Supply `all` for all nine, or pass just the remaining nations after reviewing the pilot.

```sh
node scripts/record-strategist.mjs http://127.0.0.1:8781/ rendered/record-tools rendered/batch carthage ptolemaic seleucid greece media armenia bithynia macedonia
```

### Verify and publish the browser capture

- The recorder checks the selected nation and seed, round progress, 334 cities, winning round and terminal state hash against the [catalog](../../web/IC2.Web/wwwroot/data/strategist-demos.json). It compares the WebM duration with elapsed wall time and the H.264 MP4 duration with the WebM. It leaves the victory visible for five seconds.
- Keep the raw WebM, MP4 and JSON receipt together. A failed check stops the batch. Investigate before retrying in a new directory. A partial MP4 or a raw capture alone does not establish a win.
- Before uploading, review the opening, a battle or a change in the battle counter and the ending. A suitable title is **Open Imperial Conquest | Carthage conquers 334 cities | Strategist v3 + Focus v3**. Include the demo link, seed, revision, victory turn and [public report](https://github.com/diegoami/imperial_conquest_2/tree/main/docs/strategy) in the description.
- The script performs no uploads. Keep channel access and publication decisions separate from the recording computer.
