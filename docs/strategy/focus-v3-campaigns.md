# Strategist v3 with Focus v3

Reserve before fitting on main 63dcf4ed. Keep human copy-in, production
opponents and live tactical battles. Compare Focus v2 with its original
forecast against Focus v3 with a new forecast. Both use Strategist v3.
Use the previous observer seeds 58171 and 58172 as historical checks and
reserve 59151 and 59152 as the fresh paired holdout for Rome, Macedonia,
Media, Carthage, Greece, Ptolemaic and Seleucid. Fit only on synthetic
stream 5912001 and evaluate on 5913001. Use 59201 onward for a separate
victory search in the three requested seats. No tuning on holdout games.
Verify every conquest with the second observer running recorded orders.

Count a deadline at 300–333 cities as a near-conquest. Report seat losses
separately even with 300 or more cities. A win requires all 334 cities.

## Reading the result

Focus v3 won **20/28** against **9/28** for Focus v2. Including near-conquests
gives 23/28 against 17/28. On the fresh seeds alone the margin narrowed
to 8/14 against 5/14, or 10/14 against 9/14 including near-conquests.
Only five fresh pairs differed in victory status and the seven seats share
just two fresh world seeds. Treat this as a promising result for this panel,
not a win rate across the full game.

Rome, Macedonia and Media all won with Focus v3 on 58171 in rounds 471,
477 and 397 respectively. No extra search seeds were needed. Only Media
also won on a fresh seed. Rome lost both fresh seats while Focus v2 kept
both, so this comparison initially retained Focus v2. The [next study](conservative-campaigns.md) made Focus v3 the live default.

[Paired results and replay hashes](../../artifacts/experiments/strategist-focus-v3/paired.jsonl)
cover all 56 games. Ten historical Focus v2 results were reused from the
previous observer comparison. The other controls used the same baseline
build. All runs share the same engine source hash.

## Campaign results

Each pair starts from the same civilization and seed. All columns with a slash
show Focus v2 first and Focus v3 second. Mean cities includes the last count
at a seat loss. Near means 300–333 cities at the deadline with control intact.
The 30/160 two-Computer tactical reference used different rules and seeds.
It is historical context, outside the paired comparison.

### Historical

| Civilization | Both won | Only v2 | Only v3 | Neither | Wins | Near | Seat losses | Mean cities |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Rome | 0 | 0 | 2 | 0 | 0 / 2 | 1 / 0 | 1 / 0 | 318.5 / 334.0 |
| Macedonia | 0 | 0 | 1 | 1 | 0 / 1 | 0 / 0 | 0 / 0 | 151.0 / 308.5 |
| Media | 0 | 0 | 2 | 0 | 0 / 2 | 2 / 0 | 0 / 0 | 312.5 / 334.0 |
| Carthage | 1 | 0 | 1 | 0 | 1 / 2 | 1 / 0 | 0 / 0 | 330.0 / 334.0 |
| Greece | 1 | 0 | 1 | 0 | 1 / 2 | 0 / 0 | 1 / 0 | 297.5 / 334.0 |
| Ptolemaic | 0 | 0 | 2 | 0 | 0 / 2 | 0 / 0 | 1 / 0 | 247.0 / 334.0 |
| Seleucid | 1 | 1 | 0 | 0 | 2 / 1 | 0 / 1 | 0 / 0 | 334.0 / 324.0 |
| All | 3 | 1 | 9 | 1 | 4 / 12 | 4 / 1 | 3 / 0 | 284.4 / 328.9 |

### Holdout

| Civilization | Both won | Only v2 | Only v3 | Neither | Wins | Near | Seat losses | Mean cities |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Rome | 0 | 0 | 0 | 2 | 0 / 0 | 1 / 0 | 0 / 2 | 292.0 / 132.5 |
| Macedonia | 0 | 0 | 0 | 2 | 0 / 0 | 1 / 1 | 1 / 1 | 177.0 / 171.5 |
| Media | 0 | 0 | 1 | 1 | 0 / 1 | 0 / 0 | 1 / 0 | 125.5 / 296.5 |
| Carthage | 2 | 0 | 0 | 0 | 2 / 2 | 0 / 0 | 0 / 0 | 334.0 / 334.0 |
| Greece | 0 | 0 | 2 | 0 | 0 / 2 | 2 / 0 | 0 / 0 | 316.0 / 334.0 |
| Ptolemaic | 0 | 1 | 1 | 0 | 1 / 1 | 0 / 1 | 1 / 0 | 281.0 / 331.0 |
| Seleucid | 2 | 0 | 0 | 0 | 2 / 2 | 0 / 0 | 0 / 0 | 334.0 / 334.0 |
| All | 4 | 1 | 4 | 5 | 5 / 8 | 4 / 2 | 3 / 3 | 265.6 / 276.2 |

### Combined

| Civilization | Both won | Only v2 | Only v3 | Neither | Wins | Near | Seat losses | Mean cities |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Rome | 0 | 0 | 2 | 2 | 0 / 2 | 2 / 0 | 1 / 2 | 305.2 / 233.2 |
| Macedonia | 0 | 0 | 1 | 3 | 0 / 1 | 1 / 1 | 1 / 1 | 164.0 / 240.0 |
| Media | 0 | 0 | 3 | 1 | 0 / 3 | 2 / 0 | 1 / 0 | 219.0 / 315.2 |
| Carthage | 3 | 0 | 1 | 0 | 3 / 4 | 1 / 0 | 0 / 0 | 332.0 / 334.0 |
| Greece | 1 | 0 | 3 | 0 | 1 / 4 | 2 / 0 | 1 / 0 | 306.8 / 334.0 |
| Ptolemaic | 0 | 1 | 3 | 0 | 1 / 3 | 0 / 1 | 2 / 0 | 264.0 / 332.5 |
| Seleucid | 3 | 1 | 0 | 0 | 4 / 3 | 0 / 1 | 0 / 0 | 334.0 / 329.0 |
| All | 7 | 2 | 13 | 6 | 9 / 20 | 8 / 3 | 6 / 3 | 275.0 / 302.6 |

### Final cities by seed

W marks a verified victory, N a near-conquest, L a seat loss and D another deadline.

| Civilization | 58171 | 58172 | 59151 | 59152 |
|---|---:|---:|---:|---:|
| Rome | 318L / 334W | 319N / 334W | 278D / 53L | 306N / 212L |
| Macedonia | 68D / 334W | 234D / 283D | 325N / 320N | 29L / 23L |
| Media | 309N / 334W | 316N / 334W | 54L / 334W | 197D / 259D |
| Carthage | 326N / 334W | 334W / 334W | 334W / 334W | 334W / 334W |
| Greece | 334W / 334W | 261L / 334W | 306N / 334W | 326N / 334W |
| Ptolemaic | 291D / 334W | 203L / 334W | 228L / 334W | 334W / 328N |
| Seleucid | 334W / 314N | 334W / 334W | 334W / 334W | 334W / 334W |

Verified seat steps across winning campaigns (v2 / v3) 27755 / 59134.

## Forecast check

The observer previously fell back to Strategist v2 when selecting Focus v3.
It now uses the same Strategist v3 decision thresholds and campaign logic
with a policy-specific logistic win model and two conditional survival
models. Defeat destroys the losing army. The probability of winning scales
the predicted share retained on victory. The counterattack estimate also
uses the new headcount coefficient. No civilization or seed gets special
planning rules. Quick battles and the two-Computer arm still use Strategist v2.

The 6,000 training battles and 1,200 evaluation battles use separate streams.
Each roster pair fights once in each direction. Only the opponent gets
automatic sorting and +3 morale. On the same held-out Focus v3 fights,
the observed win rate was 50.50%. Lower Brier score and lower mean absolute
error in the fraction of troops lost are better.

| Forecast | Predicted wins | Brier | Own loss error | Enemy loss error |
|---|---:|---:|---:|---:|
| Original Focus v2 fit | 43.86% | 0.08344 | 11.85 pp | 13.32 pp |
| Focus v3 fit | 49.82% | 0.07237 | 10.01 pp | 11.78 pp |

These measure prediction quality on synthetic battles. The paired campaigns
compare the two complete combinations of general and forecast. They cannot
attribute any difference to the tactical policy alone.

## Reproduction

Use an empty output directory and Python with NumPy and SciPy.

```sh
dotnet build tools/Experiments -c Release
dll=tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll
mkdir -p rendered/focus3
dotnet "$dll" focus-training --general focus-v3 --split development --out rendered/focus3/train.jsonl
dotnet "$dll" focus-training --general focus-v3 --split evaluation --out rendered/focus3/test.jsonl
python3 tools/Experiments/strategy/model.py --general focus-v3 rendered/focus3/train.jsonl
python3 tools/Experiments/strategy/focus_campaigns.py rendered/focus3 --dll "$dll" --evaluation rendered/focus3/test.jsonl
```

The last command runs both generals under the live observer, including
tactical battles between other nations. Omit `--dll` to audit existing
files only. Each win must reproduce every round and final verdict, with a
second independent session executing only recorded Strategist commands.
After each seat step the tool compares game state hashes, output and
game-over flags. The paired file lists verified step counts and final hashes.

For one campaign use `observe-strategist --player strategist-v3 --battles focus-v3 --seat rome --seed 58171 --out rome.jsonl --verify-orders rome-orders.jsonl`.
