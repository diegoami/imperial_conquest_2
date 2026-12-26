# What the Strategist can see

[Watch with player reports](https://diegoami.github.io/imperial_conquest_2/play/?demo=carthage&information=player) · [Full-information examples](README.md) · [Machine-readable comparison](../../artifacts/experiments/strategy-atlas/player-reports.json)

The human seat already avoids the computer morale bonus. A separate setting controls which reports Strategist v3 can read when planning a campaign. Full information remains the default to reproduce previous work. Enable **Strategist uses player reports** on the desktop observer seat screen or **Settings** → **Player reports (restart)** in the web demo. Restarting clears the planner's memory.

## Contract for OpenIC2

[StrategistReads](../../src/IC2.Strategist/StrategistReads.cs) builds a private estimate before calculating field power, siege strength, city defence and forecast inputs. These are planning assumptions. The rules still resolve orders with the real state. Focus v3 and the opposing Computer generals are unchanged. This covers the reported campaign fields. It is not a complete audit of tactical visibility or every piece of information in the original executable.

- For each foreign army, sum men by troop type, sort the types by ID and create one estimated unit per nonempty type. Assume quality 5, morale 65 and no mercenary labels. Ignore enemy army stores, money and moves. Preserve the player's own roster.
- Replace numerical values with one estimate per [display word](../../godot/UI/InformationWords.cs), as shown below. This includes unity in the external runner's battle peace decision.
- For foreign cities, substitute zero for unknown supplies. Keep actual stocks for owned cities. Never treat that placeholder as evidence that an enemy has run out.

| Report | Very low | Low | Normal | High | Very high | Excellent | Blank |
|---|---:|---:|---:|---:|---:|---:|---:|
| Unity | 400 | 550 | 650 | 750 | 850 | 950 | 1000 |
| Loyalty | 35 | 55 | 65 | 75 | 85 | 95 | 100 |
| Own army morale | 52 | 57 | 61 | 65 | 69 | 73 | 75 |

## Paired showcase

These seeds were selected for full-information victories. The comparison tests how those examples change, without retuning. It cannot estimate a win rate on fresh seeds. Both arms use the classical map, standard Strategist v3, Focus v3, tactical battles and the human seat. Each run has an independent replay of the submitted orders with matching output and state hashes after every seat.

| Civilization | Seed | Full win round | Player end round | Final cities | Peak cities | Player result |
|---|---:|---:|---:|---:|---:|---|
| [Carthage](https://diegoami.github.io/imperial_conquest_2/play/?demo=carthage&information=player) | 58172 | 247 | 397 | 334 | 334 | Win |
| [Ptolemaic](https://diegoami.github.io/imperial_conquest_2/play/?demo=ptolemaic&information=player) | 58172 | 268 | 318 | 334 | 334 | Win |
| [Seleucid](https://diegoami.github.io/imperial_conquest_2/play/?demo=seleucid&information=player) | 59152 | 349 | 338 | 334 | 334 | Win |
| [Greece](https://diegoami.github.io/imperial_conquest_2/play/?demo=greece&information=player) | 59151 | 354 | 358 | 334 | 334 | Win |
| [Media](https://diegoami.github.io/imperial_conquest_2/play/?demo=media&information=player) | 59151 | 368 | 480 | 316 | 316 | The campaign reached its time limit. |
| [Rome](https://diegoami.github.io/imperial_conquest_2/play/?demo=rome&information=player) | 58172 | 383 | 480 | 284 | 284 | The campaign reached its time limit. |
| [Armenia](https://diegoami.github.io/imperial_conquest_2/play/?demo=armenia&information=player) | 60181 | 395 | 356 | 334 | 334 | Win |
| [Bithynia](https://diegoami.github.io/imperial_conquest_2/play/?demo=bithynia&information=player) | 60182 | 402 | 426 | 334 | 334 | Win |
| [Macedonia](https://diegoami.github.io/imperial_conquest_2/play/?demo=macedonia&information=player) | 60182 | 420 | 450 | 334 | 334 | Win |

**7 of 9** retained the win across 30,043 replay-verified seat steps in the restricted arm.

## Reproduce

From the repository root, choose a new output directory. Both `observe-strategist` and the external experiment command `run` accept `--information player` or `--information full`. Omit the option for full information.

```sh
dotnet build tools/Experiments -c Release
dll=tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll
dotnet "$dll" observe-strategist --seat carthage --seed 58172 --information player --out carthage.jsonl --verify-orders carthage-orders.jsonl
python3 tools/Experiments/strategy/showcase.py rendered/player-runs --information player --dll "$dll"
```

The Python command runs all nine campaigns. Omit `--dll` to check existing journals. Each restricted report includes its setting, seed, outcome, peak city count, final state hash and verified seat count. The planner never reads the catalog of outcomes.
