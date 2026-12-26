# Battles between computer nations

**Historical measurement.** Use revision `3c75e1c3` for the pre-staging Strategist and the exact simulation commands below. The later staging change can alter seed-based results. Use `replay-strategist --orders <journal>` on current builds to verify stored commands independently.

[Watch with the original rules](https://diegoami.github.io/imperial_conquest_2/play/?demo=carthage&computer-battles=formula&repeat-turn=on&information=player) · [Watch the historical showcase](https://diegoami.github.io/imperial_conquest_2/play/?demo=carthage) · [Observer guide](live-observer.md)

**Formula** is the original game's rule for an attack by one computer nation on another (0x44AEE4). **Map** plays an eligible field battle between them with the standard Computer generals. In a normal game it runs unseen. The observer may show it. Neither option selects a general for the human or the Strategist. Choosing formula leaves Strategist v3 and Focus v3 active for the Strategist's own tactical attacks and defences. Without a Strategist, every observer battle is between computers. Siege and naval combat are unchanged.

**Repeat interrupted turn** is the original rule for an AI attack that opens a person's battle board (0x451FDC and 0x45C1C8). Complete the outstanding fleet phase, settle the battle and start the same AI's decision phases again from the resulting position. Keep spending, moves and casualties. Only the completed pass ends the seat and advances the calendar. A new qualifying attack can interrupt that pass again. Neither a human attack nor an AI-only battle triggers the repeat.

| Path | Computer battle default | Interrupted turn default |
|---|---|---|
| Human campaign and external seat with interactive tactical battles | Formula | Already repeats in Classical Faithful. Other presets keep their prior continuation unless overridden. |
| Desktop tactical observer and live Strategist experiments | Map | Continue, preserving previous observer behavior |
| Web showcase link with no rule flags | Historical map | Continue |
| Headless instant observer | Formula | No human board opens |
| Existing external two-Computer general experiment | Map | Continue |

In desktop settings choose separate modes for playing and observing. In observer controls pause before changing the rules. In the web demo use **Settings**. Changing the computer mode or repeat option restarts the demo and writes the choice into the link. Ordinary web campaigns have separate settings. The simulation options are independent of game saves.

## Peace after a field victory

[Defect #2263](https://github.com/diegoami/imperial_conquest_2/issues/2263) was a missing roll. Both tactical conclusion paths restricted the offer to exactly one human participant. There was no offer waiting for an AI to answer.

With two non-barbarian computer nations, draw once after promotions. In Classical Faithful a roll of 0 or 1 out of 5 succeeds if the loser's post-battle unity exceeds 500 and it owns more than seven cities. No relative army strength gate applies. The shared treaty settlement writes the destruction news first, applies terms and allied peace immediately, then issues a receipt so SeatEnd cannot apply it twice. A capped battle without a decision does not trigger a treaty. Human consent rules remain separate.

## Reproduction and compatibility

Use `--computer-battles formula|map` and `--repeat-turn on|off` in IC2.Cli, `run` and `observe-strategist`. For example, from a clean checkout run the following with fresh output paths.

```sh
dotnet build tools/Experiments -c Release
dotnet tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll observe-strategist \
  --seat carthage --seed 58172 --player strategist-v3 --battles focus-v3 \
  --computer-battles formula --repeat-turn on --information player \
  --out carthage.jsonl --verify-orders carthage-orders.jsonl
python3 tools/Experiments/strategy/computer_battles.py rendered/history --reference --jobs 4
```

The live run and order journal share a header. Verification uses the same fixed configuration on a second engine, resubmitting only the Strategist's recorded commands and comparing output and state hashes after every seat. External campaigns store the choices in the host record and experiment manifest, including checkpoint recovery. The verify command does not accept rule overrides.

Use `--computer-battles map --map-peace legacy --repeat-turn off` to reproduce the old observer rule. Only this compatibility path omits automatic map peace. The ordinary map setting uses `--map-peace auto`. The catalog links and recorder retain historical rules and hashes. Explicit web links use `computer-battles=map` or `computer-battles=formula`, with `repeat-turn=on` or `off`. See [OpenIC2's option](https://github.com/diegoami/OpenIC2/blob/2786c4e/src/OpenIC2.Engine/Battles/ComputerBattles.cs) and [turn loop](https://github.com/diegoami/OpenIC2/blob/4a2eb87/src/OpenIC2.Engine/Computer/Turns.cs#L7-L57).

## Historical hash audit

We replayed all nine full-information wins and all nine [campaign-only examples](player-reports.md) with exact tactical information and repeat off. The legacy setting reproduced every submitted order and state hash across 56,899 seat steps. Automatic computer peace changed **all 18 final hashes**. It also consumes the peace draw, which can affect later events even if no treaty follows. Every rerun, including losses, passed independent order replay. The [36 records](../../artifacts/experiments/computer-battles/historical.csv) include both hashes. The original catalogs are unchanged.

Each pair of columns gives terminal cities with historical peace disabled and then with automatic peace enabled. A win requires all 334 cities.

| Nation | Seed | Full historical | Full corrected | Campaign historical | Campaign corrected |
|---|---:|---:|---:|---:|---:|
| Carthage | 58172 | 334 | 334 | 334 | 320 |
| Ptolemaic | 58172 | 334 | 334 | 334 | 334 |
| Seleucid | 59152 | 334 | 334 | 334 | 334 |
| Greece | 59151 | 334 | 334 | 334 | 275 |
| Media | 59151 | 334 | 58 | 316 | 171 |
| Rome | 58172 | 334 | 251 | 284 | 202 |
| Armenia | 60181 | 334 | 7 | 334 | 7 |
| Bithynia | 60182 | 334 | 20 | 334 | 25 |
| Macedonia | 60182 | 334 | 27 | 334 | 7 |

Full information retained four wins out of nine. Campaign-only reports retained two of the previous seven. These openings were chosen for past victories. Use the [paired holdout](battle-study.md) for estimates on fresh seeds.
