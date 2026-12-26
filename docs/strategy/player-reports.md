# What the Strategist can see

[Watch the historical campaign reports](https://diegoami.github.io/imperial_conquest_2/play/?demo=carthage&information=campaign) · [Player-visibility victories](README.md) · [Machine-readable comparison](../../artifacts/experiments/strategy-atlas/player-reports.json)

The human seat already avoids the computer morale bonus. A separate setting controls which reports Strategist v3 can read when planning a campaign. The web demo and its [reference victories](README.md) default to player reports. Use `?information=full` for the older full-information catalog. Enable **Strategist uses player reports** on the desktop observer seat screen or **Settings** → **Player reports (restart)** in the web demo. Restarting clears the planner's memory.

## Contract for OpenIC2

[StrategistReads](../../src/IC2.Strategist/StrategistReads.cs) builds a private estimate before calculating field power, siege strength, city defence and forecast inputs. These are planning assumptions. The rules still resolve orders with the real state. The opposing Computer generals are unchanged.

- For each foreign army, sum men by troop type, sort the types by ID and create one estimated unit per nonempty type. Assume quality 5, morale 65 and no mercenary labels. Ignore enemy army stores, money and moves. Preserve the player's own roster.
- Replace numerical values with one estimate per [display word](../../godot/UI/InformationWords.cs), as shown below. This includes unity in the external runner's battle peace decision.
- For foreign cities, substitute zero for unknown supplies. Keep actual stocks for owned cities. Never treat that placeholder as evidence that an enemy has run out.

| Report | Very low | Low | Normal | High | Very high | Excellent | Blank |
|---|---:|---:|---:|---:|---:|---:|---:|
| Unity | 400 | 550 | 650 | 750 | 850 | 950 | 1000 |
| Loyalty | 35 | 55 | 65 | 75 | 85 | 95 | 100 |
| Own army morale | 52 | 57 | 61 | 65 | 69 | 73 | 75 |

## Battle reports

[Watch with both restrictions](https://diegoami.github.io/imperial_conquest_2/play/?demo=carthage&information=player) · [Results for these nine openings](../../artifacts/experiments/computer-battles/player-demos.json)

With `--information player`, [Focus v2 and v3](../../src/IC2.Engine/Battle/Tactical/General/BattleSight.cs) use enemy positions, names, types, troop counts and countable shots. They estimate enemy quality at 6 and morale at 80, using the initial assumptions in [GuestGeneral](https://github.com/diegoami/OpenIC2/blob/68a4f2f/src/OpenIC2.Trial/GuestGeneral.cs). We keep these estimates constant. Own quality stays visible. Own morale maps to 31, 39, 47, 55, 63 or 71 by the tactical display word, including its clamped extremes.

Focus v3 forecasts both the attack and the reply on a private estimated board with separate draws. Both generals give orders on the live board. Each subsequent decision sees a fresh report of the real outcome, including any routs. Estimates never enter combat resolution. The run header records campaign visibility in `information` and tactical visibility in `battleInformation`. Older headers without the latter used exact tactical values.

**Historical result at `3c75e1c3`, before #2266.** On the same nine selected openings with historical map rules, restricting both campaign and tactical information gave three replay-verified wins in 29,332 seat steps across nine runs. [Carthage](https://diegoami.github.io/imperial_conquest_2/play/?demo=carthage&information=player) and [Greece](https://diegoami.github.io/imperial_conquest_2/play/?demo=greece&information=player) retained wins. [Media](https://diegoami.github.io/imperial_conquest_2/play/?demo=media&information=player) gained one. Ptolemaic reached 328 cities, Seleucid 327, Armenia 318, Rome 317, Bithynia 285 and Macedonia 53. The [same-seed comparison](../../artifacts/experiments/staging/player-demos.json) at `0906afb5` retains all three wins and adds [Macedonia at round 444](https://diegoami.github.io/imperial_conquest_2/play/?demo=macedonia&information=player). All nine reruns matched independent order replays across 30,836 seat steps.

The [current demo catalog](../../artifacts/experiments/staging/player-victories.json) replaces the five nonwinning openings with selected wins.

## Historical paired showcase

This historical table uses the full opening catalog from `68587947` and the campaign-only results published in `58cb4241`. All nine campaign-only replays still match after #2266. The current full Seleucid win takes 346 rounds. This table restricts campaign information only. The links use `information=campaign` to retain exact tactical values and historical map rules. These seeds were selected for full-information victories. The comparison tests how those examples change, without retuning. It cannot estimate a win rate on fresh seeds. Both arms use the classical map, standard Strategist v3, Focus v3, tactical battles and the human seat. Each run has an independent replay of the submitted orders with matching output and state hashes after every seat.

| Civilization | Seed | Full win round | Player end round | Final cities | Peak cities | Player result |
|---|---:|---:|---:|---:|---:|---|
| [Carthage](https://diegoami.github.io/imperial_conquest_2/play/?demo=carthage&information=campaign) | 58172 | 247 | 397 | 334 | 334 | Win |
| [Ptolemaic](https://diegoami.github.io/imperial_conquest_2/play/?demo=ptolemaic&information=campaign) | 58172 | 268 | 318 | 334 | 334 | Win |
| [Seleucid](https://diegoami.github.io/imperial_conquest_2/play/?demo=seleucid&information=campaign) | 59152 | 349 | 338 | 334 | 334 | Win |
| [Greece](https://diegoami.github.io/imperial_conquest_2/play/?demo=greece&information=campaign) | 59151 | 354 | 358 | 334 | 334 | Win |
| [Media](https://diegoami.github.io/imperial_conquest_2/play/?demo=media&information=campaign) | 59151 | 368 | 480 | 316 | 316 | The campaign reached its time limit. |
| [Rome](https://diegoami.github.io/imperial_conquest_2/play/?demo=rome&information=campaign) | 58172 | 383 | 480 | 284 | 284 | The campaign reached its time limit. |
| [Armenia](https://diegoami.github.io/imperial_conquest_2/play/?demo=armenia&information=campaign) | 60181 | 395 | 356 | 334 | 334 | Win |
| [Bithynia](https://diegoami.github.io/imperial_conquest_2/play/?demo=bithynia&information=campaign) | 60182 | 402 | 426 | 334 | 334 | Win |
| [Macedonia](https://diegoami.github.io/imperial_conquest_2/play/?demo=macedonia&information=campaign) | 60182 | 420 | 450 | 334 | 334 | Win |

**7 of 9** retained the win across 30,043 replay-verified seat steps in the restricted arm.

## Reproduce

From the repository root, choose a new output directory. Both `observe-strategist` and the external experiment command `run` accept `--information player` or `--information full`. Omit the option for full information.

```sh
dotnet build tools/Experiments -c Release
dll=tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll
dotnet "$dll" observe-strategist --seat carthage --seed 58172 --information player --out carthage.jsonl --verify-orders carthage-orders.jsonl
python3 tools/Experiments/strategy/showcase.py rendered/player-runs --information player --dll "$dll"
python3 tools/Experiments/strategy/showcase.py rendered/old-runs --information campaign --dll "$dll"
```

Each Python command runs all nine campaigns. Omit `--dll` to check existing journals. Each restricted report includes its setting, seed, outcome, peak city count, final state hash and verified seat count. The planner never reads the catalog of outcomes.
