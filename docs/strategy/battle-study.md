# How computer battles affect Strategist v3

**Historical measurement.** Use revision `3c75e1c3` for the pre-staging Strategist and the exact simulation commands below. The later staging change can alter seed-based results. Use `replay-strategist --orders <journal>` on current builds to verify stored commands independently.

[Rules and historical hashes](computer-battles.md) · [Player visibility](player-reports.md) · [All 540 games](../../artifacts/experiments/computer-battles/results.csv) · [Reserved seeds](../../artifacts/experiments/computer-battles/holdout.json)

**Restoring automatic peace had the largest effect.** On the map, adding peace reduced wins from 40 to 20 with interrupted turns repeated, and from 40 to 16 without repeats. Repeating the turn alone changed wins by −3 under formula, +4 on the corrected map and zero on the historical map. Even that zero hides 12 gains and 12 losses.

**The original rules are formula with repeat on.** Strategist won 19 of 90. The corrected map with repeat on gave 20 of 90. Fourteen victories were shared, five were unique to formula and six unique to map. Both reached at least 300 cities at victory or at the deadline in 32 games. Formula lost seven fewer seats. A one-win difference on these seeds gives little reason to prefer either resolver for winning.

Under the original rules, Seleucid won 8 of 10, Ptolemaic 7 and Carthage 4. Those same three nations account for all 13 victories in [OpenIC2's reference](https://github.com/diegoami/OpenIC2/blob/main/docs/strategist-trial.md) with 5, 6 and 2 respectively. That comparison uses different implementations and seeds. Only the six arms below were paired here. Ten games per nation give limited precision.

Rome won once with formula and repeat off. Greece won once in each corrected map arm and once under formula without repeat. Macedonia, Media, Armenia and Bithynia won only when computer peace was disabled. The historical showcase wins depend strongly on that rule.

## Results per 90 games

Each row uses the same ten seeds for each of nine nations. Wins require 334 cities. The 300–333 column counts campaigns that expired at round 480 in that range. Losing control of a nation counts as a lost seat even if it still owns cities. Means include every final city count, including losses.

| Computer fights | Repeat | Wins | 300–333 | Lost seat | Mean cities |
| --- | ---: | ---: | ---: | ---: | ---: |
| Formula | on | 19 | 13 | 20 | 213.0 |
| Map | on | 20 | 12 | 27 | 209.9 |
| Map without peace | on | 40 | 15 | 12 | 275.4 |
| Formula | off | 22 | 14 | 25 | 209.5 |
| Map | off | 16 | 11 | 25 | 205.5 |
| Map without peace | off | 40 | 10 | 5 | 268.5 |

All 157 wins passed independent order replay across 498,882 seat steps.

## Paired outcomes

Each row compares the same 90 nation and seed pairs. The last column subtracts the mean terminal city count for B from that for A. Comparing map to map without peace isolates the peace rule, including the draw it consumes.

| A | B | Both won | Only A | Only B | Neither | A minus B cities |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Formula · on | Map · on | 14 | 5 | 6 | 65 | +3.1 |
| Map · on | Map without peace · on | 16 | 4 | 24 | 46 | -65.6 |
| Formula · off | Map · off | 11 | 11 | 5 | 63 | +4.0 |
| Map · off | Map without peace · off | 15 | 1 | 25 | 49 | -63.0 |
| Formula · on | Formula · off | 13 | 6 | 9 | 62 | +3.5 |
| Map · on | Map · off | 11 | 9 | 5 | 65 | +4.4 |
| Map without peace · on | Map without peace · off | 28 | 12 | 12 | 38 | +6.9 |

## Repeat on

Each cell gives **wins / 300–333 at the deadline / lost seats / mean cities** for ten seeds.

| Nation | Formula | Map | Map without peace |
| --- | ---: | ---: | ---: |
| Ptolemaic | 7 / 3 / 0 / 329.4 | 9 / 1 / 0 / 333.0 | 10 / 0 / 0 / 334.0 |
| Seleucid | 8 / 1 / 0 / 325.6 | 6 / 2 / 2 / 294.3 | 7 / 1 / 2 / 316.6 |
| Carthage | 4 / 4 / 0 / 316.2 | 4 / 4 / 0 / 296.8 | 7 / 3 / 0 / 329.8 |
| Rome | 0 / 1 / 1 / 223.6 | 0 / 3 / 3 / 196.2 | 2 / 4 / 1 / 282.1 |
| Greece | 0 / 3 / 0 / 267.5 | 1 / 2 / 0 / 275.4 | 4 / 2 / 1 / 310.9 |
| Macedonia | 0 / 0 / 7 / 97.3 | 0 / 0 / 4 / 159.7 | 2 / 1 / 3 / 208.1 |
| Media | 0 / 1 / 2 / 178.8 | 0 / 0 / 2 / 228.3 | 4 / 2 / 1 / 255.5 |
| Armenia | 0 / 0 / 5 / 98.6 | 0 / 0 / 10 / 6.0 | 2 / 1 / 3 / 223.0 |
| Bithynia | 0 / 0 / 5 / 79.8 | 0 / 0 / 6 / 99.1 | 2 / 1 / 1 / 218.8 |

## Repeat off

Each cell gives **wins / 300–333 at the deadline / lost seats / mean cities** for ten seeds.

| Nation | Formula | Map | Map without peace |
| --- | ---: | ---: | ---: |
| Ptolemaic | 7 / 2 / 0 / 328.4 | 6 / 3 / 1 / 324.1 | 10 / 0 / 0 / 334.0 |
| Seleucid | 6 / 3 / 0 / 326.2 | 7 / 3 / 0 / 331.4 | 8 / 2 / 0 / 331.6 |
| Carthage | 7 / 1 / 1 / 305.2 | 2 / 1 / 1 / 268.3 | 8 / 0 / 0 / 323.6 |
| Rome | 1 / 3 / 2 / 235.7 | 0 / 1 / 1 / 233.1 | 1 / 1 / 1 / 239.6 |
| Greece | 1 / 4 / 2 / 272.4 | 1 / 2 / 2 / 249.6 | 7 / 2 / 0 / 317.7 |
| Macedonia | 0 / 0 / 4 / 185.8 | 0 / 1 / 4 / 153.8 | 1 / 1 / 1 / 222.3 |
| Media | 0 / 1 / 3 / 144.3 | 0 / 0 / 2 / 189.7 | 2 / 4 / 1 / 278.5 |
| Armenia | 0 / 0 / 7 / 37.0 | 0 / 0 / 9 / 25.4 | 3 / 0 / 2 / 175.5 |
| Bithynia | 0 / 0 / 6 / 50.2 | 0 / 0 / 5 / 74.1 | 0 / 0 / 0 / 193.6 |

## Method and verification

[Seeds were reserved before implementation](https://github.com/diegoami/imperial_conquest_2/commit/c3f5ad72fa18a7e59b93bd4da9220e2317bf03d3). No tuning or selection used them. All games ran Classical Mediterranean with standard Strategist v3, Focus v3, player reports for campaign and battle, and the human seat without the computer morale bonus. The standard Computer generals handled other nations. The Strategist’s own eligible field battles always used the tactical board.

The historical map arm suppresses the computer peace roll only for tactical computer fights. Formula uses its normal peace rule throughout. Compare repeat on and off within each mode to measure interrupted turns separately. A peace roll also advances the random stream, so the peace comparison measures the whole rule and cannot isolate the diplomatic effect from subsequent random draws.

Each winner ran again with a second session consuming the submitted campaign orders. Verification checked output and state hashes after each seat, then matched the entire terminal result against the initial run. All holdout headers have the same compiled engine fingerprint, `b197c7509f0f91c1e40e754d273ddfe7b76512b5350af5bba2aefa8e4841cb66`. The running build stayed fixed while the working tree changed, so the recorded checkout and source metadata vary. The historical audit used exact tactical information and a separate build.

From the repository root, choose a fresh directory. The script refuses to overwrite results.

```sh
dotnet build tools/Experiments -c Release
python3 tools/Experiments/strategy/computer_battles.py rendered/paired --jobs 4
```

To audit existing JSONL evidence, use a copy without results.csv and pass `--check`. Add `--reference` for the separate historical audit.
