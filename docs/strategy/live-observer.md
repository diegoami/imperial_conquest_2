# Watch the Strategist play a live campaign

## Desktop

Start a **New Game**, choose a scenario, enable **Observer mode** on the seat screen, and choose **Strategist** for one civilization. Select **Start Game**, then **Play**. The other civilizations use the standard AI. Use **Pause** or **Next round** to inspect the map and **Watch civilizations** to change which movements are shown.

The campaign stops when the Strategist wins, loses its seat, or reaches the scenario's limit. The result appears in the observer controls. Strategist campaigns use quick battle results and run in a single session. Saving and resuming a Strategist observation is unavailable in v0.15.

The live player uses the validated Strategist v2 policy. It chooses its own orders as the campaign runs. The [sixteen-civilization evaluation](../../artifacts/experiments/strategist-v2/classical-evaluation.md) measured the policy through the experimental host and verified 24 wins. The same report links the recorded Macedonia win, which is available to replay.

## Web

The browser game's `/play/` page automatically starts a live Classical Faithful campaign. It picks one Strategist civilization from Ptolemaic, Rome, Macedonia and Seleucid, using a seed on which that civilization won or held more than three quarters of the map at the deadline in live testing. The campaign map and city count update as it plays. Select **Pause** to stop and inspect the map or **Play a campaign** to start or resume your own game. Adding `?play=1` opens the campaign picker directly. The demo has no autosave and leaves player save slots available.

## Reproduce a live Ptolemaic campaign

Ptolemaic won on seed 2004 in round 389 (254 BC) with all 334 cities. The [live run log](../../artifacts/experiments/strategist-observer-v015/ptolemaic-2004.jsonl) records the engine verdict and final state hash. Rome also won a live run on seed 2006 in round 464 (251 BC). Macedonia and Seleucid reached the 250 BC deadline with 268 and 266 cities respectively on seed 2002.

From the repository root, open the live campaign in the Godot .NET build:

```bash
godot --path godot -- --observe --observe-scenario=classical-mediterranean --observe-seed=2004 --observe-strategist=ptolemaic
```

The headless runner takes the same observer turns and writes round-by-round city counts and the engine's final victory verdict. Choose a new output file for each run.

```bash
dotnet run --project tools/Experiments -c Release -- observe-strategist --seat ptolemaic --seed 2004 --out /tmp/ptolemaic-2004.jsonl
```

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
