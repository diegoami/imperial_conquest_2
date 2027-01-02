# Watch the Strategist play a live campaign

Enable **Strategist uses player reports** after choosing a desktop Strategist, or open **Settings** in the web demo and check **Player reports (restart)**. The [information setting](player-reports.md) is independent of battle mode. Full information remains the default.

## Desktop

### Watch from the main menu

Open **Watch Strategist**, choose any of the nine civilizations and select **Watch campaign**. Macedonia is preselected. Use **Start paused for recording** to set up OBS before the first move. The packaged game requires no console or source checkout. This runs the same showcase as the command below. For other scenarios or custom rules use New Game.

### Desktop playback and panels

Open **Strategist → Campaign speed** for movement on the strategic map and **Strategist → Battle speed** for tactical replays. Both default to 0.5× and remember separate choices from 0.25× to 8×. Changing speed on the battle board updates only the battle setting. Continuous loop follows the watched army at your campaign speed. Timing does not affect the orders or recorded hash.

Uncheck **Strategist → Show playback toolbar** to reclaim its row. The menu still offers play, pause, next round, skip, latest battles, and viewing and battle options. Pause at a turn boundary to change rules in a custom game. Showcase rules stay locked.

Use **Map**, **Selection**, **News** and **Log** to open or close individual panels. **Icons** hides the overview controls without clearing highlights. Drag a divider to resize two panels. Hold Ctrl and scroll over Selection, News or Log to resize that panel's text. Selecting a different object returns to the top of its details. The nation summary groups current enemies and trading partners, including allies who provide trade income.

Sieges appear in **Log** with the city, outcome and attack and defence strengths. Hover over the log while a siege is the latest result for casualties, shortfalls and city damage. Sieges no longer pause play. Observers can still request the detailed report through **Latest battles**.

### Reproduce a browser win in Godot

After [building and importing the desktop project](../../README.md#quick-start), run these from the repository root in PowerShell. Use the Godot .NET executable in `$godot`. In Bash replace `& $godot` with `godot`.

```powershell
& $godot --path godot -- --observe-demo=macedonia
```

The showcase opens paused so you can record from the first move. For a real-time video, add **Window Capture** in OBS Studio, select the Godot game window, fit it to the canvas and choose **Start Recording**. In the **Strategist** menu set both speeds, enable **Follow moves** if desired and press **Play**. Space pauses or resumes. Stop recording after **Verified conquest** appears. OBS can remux MKV to MP4 under **File → Remux Recordings**. This command runs the simulation locally. It needs neither a video file nor a browser. Desktop battle animations and timing differ from the web view.

For a faster check without rendering or recording, use

```powershell
& $godot --headless --path godot -- --observe-demo=macedonia --observe-verify
```

A matching result prints `verified=True` and exits with code 0. Macedonia uses seed 60182 and ends on round 444 with 334 cities. The [shared catalog](../../web/IC2.Web/wwwroot/data/strategist-demos.json) gives the expected terminal hashes and all nine nation IDs. Replace `macedonia` with any of them.

The showcase fixes Strategist v3 and Focus v3 with player reports on both maps and no computer morale bonus for the Strategist. The other nations fight on the map with historical peace behavior and no repeated interrupted turn. These settings reproduce the recorded campaigns. The original game uses formula and repeat. Supplying only the seed in a regular observer session can produce a different outcome.

### Start a custom campaign

Start a **New Game**, choose a scenario, enable **Observer mode** on the seat screen, and choose **Strategist** for one civilization. Select **Start Game**, then **Play**. The other civilizations use the standard AI. Use **Pause** or **Next round** to inspect the map and **Watch civilizations** to change which movements are shown.

The campaign stops when the Strategist wins, loses its seat, or reaches the scenario's limit. The result appears in the observer controls. To continue another day, pause at a campaign boundary and choose **File → Save As**. Finish or skip any movement or tactical playback still on screen before saving. Save to a new native JSON file when you want to keep an earlier checkpoint. **Load Game** resumes the same Strategist and battle rules, paused. See the [segment recording commands](recording.md#record-the-tactical-showcase-in-segments).

The default pairing is [Strategist v3](strategist-v3.md) for campaign decisions and [Focus v3](focus-v3-campaigns.md) for tactical battles. Quick battles and the Original Computer General use Strategist v2. Switching modes updates planning on the next Strategist turn and preserves campaign memory. The [sixteen-civilization evaluation](../../artifacts/experiments/strategist-v2/classical-evaluation.md) measured v2 with quick battles through the experimental host and verified 24 wins. The same report links the recorded Macedonia win, which is available to replay.

## How battles resolve

By default the browser showcase runs the tactical engine offscreen. Enable **Settings → Show Strategist’s battles** to watch the selected nation attack and defend. **Field battles** counts all tactical engagements across the campaign, including those between other nations. The Godot showcase records turn-by-turn battle moves for its chosen nation and plays them on the tactical board. A battle is already decided when its animation begins. Pausing, changing speed or skipping the animation preserves the result. See the [recording comparison](recording.md#which-recording-shows-the-battles).

[Computer vs computer](computer-battles.md) controls battles between other nations. **Formula** and **Repeat interrupted AI turn** together match the original. **Map** retains board combat between computer nations with the corrected automatic peace rule. The historical showcase on both clients also offers the old map behavior for reproducibility.

Desktop observation and the web demo use tactical field battles by default. The Strategist recruits, moves, and decides when to attack on the campaign map. The Strategist uses **Improved Computer General** (Focus v3) by default when attacking or defending. Other AI seats always use Original Computer General. Pause and choose a general in the desktop battle menu or toggle **Improved Computer General** in the web demo. The choice applies to future battles, including unwatched ones. The outcome and losses carry back into the campaign. Sieges and naval battles use their campaign rules.

Desktop observation plays back the watched field battles. Choose **Strategist → Strategist battles → Battles: quick results** while paused to use instant resolution for the Strategist's own battles. The earlier tactical benchmark with two original generals recorded 30 wins across 160 games, compared with 24 with quick battles. [Tactical comparison](tactical-campaign-comparison.md) · [Tactics track](https://github.com/diegoami/imperial_conquest_2/issues/2207)

In Classical Faithful, an army gets three extra morale points when it enters tactical combat as a computer-controlled side. With either Focus general the Strategist plays as a human on either side of the battle. Only its opponent receives the bonus and automatic unit sorting. The two-Computer comparison gives the bonus to both sides. A player-controlled army can delegate to the Computer general during a battle without receiving the computer-side bonus at battle setup. [Battle setup](../../src/IC2.Engine/Battle/Tactical/TacticalCopyIn.cs)

## Web

[Watch Macedonia with battles](https://diegoami.github.io/imperial_conquest_2/play/?demo=macedonia&show-battles=on). The **Show Strategist’s battles** checkbox takes effect from the next eligible fight without restarting. It updates the address so you can share your choice. **Pause battle** freezes the board and campaign. **Resume battle** continues, **Skip battle** or Escape skips this presentation, and **Hide battles** skips this one and turns off future boards. The generals already issued the orders. The observer cannot change them. Battles between other nations stay offscreen regardless of their resolution setting.

The browser game opens with Carthage on seed 58172 using player reports on both maps. Changing the information setting also selects the matching catalog, which can change the seed. Use the civilization selector on the map to start another of the [nine verified openings](README.md). Each selection starts a new live simulation and gives you a shareable URL such as `/play/?demo=greece`. Keep the improved general on for the reference run. The completion screen displays **Verified conquest** when the terminal state matches the catalog. All sixteen civilizations remain available for manual play.

Use **−** and **+** beside **Turn delay** to change the pause between rounds while watching. The default is 1.5 seconds, adjustable from 0.35 to 30 seconds. Resolving each round takes additional time. Increasing the delay slows playback.

Choose **Settings → Battle speed** before a fight or use **Battle speed** on the tactical board, even while paused. The default is 1×, adjustable from 0.25× to 8×. Both controls update the same tactical speed. The browser remembers it separately from **Turn delay** across demos. Neither setting changes the simulation, orders or manual battles.

Drag a panel by its title with a mouse or finger. A tap on the title moves it to the next corner. Keyboard users can focus a title and use the arrow keys. The **−** or **+** on the title bar minimizes or restores just that panel.

- The turn counter keeps the date visible when minimized. Expand it for city and battle counts, speed, nation and settings.
- **Minimap** still centres on the tile you select.
- **At war** lists current opponents of the watched nation. Peace and elimination remove opponents.
- **Armies** starts minimized. Open it to see troop totals and coordinates. Choose the watched nation or a current opponent, then select an army to zoom to its position. Embarked armies use their fleet's coordinates. Pause first to inspect a position before it changes.

The map, city count, and tactical field battle count update as the demo plays. Select **Pause** to stop and inspect the map or **Play a campaign** to start or resume your own game. Adding `?play=1` opens the campaign picker directly. The demo leaves player save slots available.

## Delegating a human battle

On desktop, go to **Settings → Display & controls → Computer general** and choose the general to use when you delegate. On the web battle board, check **Improved Computer General** before delegating. Human delegation defaults to Original. The text commands are `battle general on` for Original, `battle general focus-v2` for Improved and `battle general off` to take control.

The choice of policy extends the original manual §7.5.6. The desktop Computer general button still delegates, and clicking the information panel takes back control while the battle is open. A native save remembers an active delegation. Older saves use Original.

## Reproduce a live observer campaign

Greece on seed 2006 won a live observer run with all 334 cities in round 324 (257 BC). Both computer generals played 131 field battles over the campaign.

To reproduce that run, open the campaign from the repository root in Godot .NET and select **Original Computer General** before starting playback.

```bash
godot --path godot -- --observe --observe-scenario=classical-mediterranean --observe-seed=2006 --observe-strategist=greece
```

The headless observer defaults to `--battles focus-v3`. Select `--battles focus-v2` for the previous general and forecasts or `--player strategist-conservative` for the [army preservation experiment](conservative-campaigns.md). Specify `--battles computer-generals` for the two original generals used in the example below. The runner takes the same observer turns and writes round-by-round city counts and the engine's final victory verdict. When the Strategist loses its seat, `seatFall` identifies unpaid upkeep, low unity or conquest and reports the treasury, debt limit, wealth, unity and city count at the fall. The top-level city count and hash describe the final simulation state. Choose a new output file for each run.

```bash
dotnet run --project tools/Experiments -c Release -- observe-strategist --seat greece --seed 2006 --battles computer-generals --out /tmp/greece-2006.jsonl
```

The earlier Ptolemaic seed 2004 won in round 389 (254 BC) using quick battles. Its [live run log](../../artifacts/experiments/strategist-observer-v015/ptolemaic-2004.jsonl) records that mode's result. The headless runner takes `--battles instant` to reproduce quick battles.

## Strategic tuning for v0.15

A paired development screen tested reducing the number of cities required before the Strategist targets a collapse-triggering capital from eight to five. Ten games ran through round 240 on seeds 284 and 285. The score below is owned cities at the cutoff, with zero for a lost seat.

| Civilization | Default, seeds 284 / 285 | Five-city threshold, seeds 284 / 285 |
| --- | ---: | ---: |
| Gaul | lost / lost | lost / lost |
| Celtiberia | 51 / 68 | 51 / 69 |
| Greece | 158 / 141 | 234 / 159 |
| Macedonia | 152 / 173 | 167 / 138 |
| Ptolemaic | 250 / 222 | 278 / 210 |

The mean rose from 122 to 131, with no total conquests before the cutoff. Greece improved on both seeds. Macedonia and Ptolemaic each regressed on one seed. V2 keeps the original eight-city threshold. The separate [tactical AI programme](https://github.com/diegoami/imperial_conquest_2/issues/2207) targets v0.16.
