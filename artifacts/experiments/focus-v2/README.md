# Focus v2 on campaign-sized armies

**Focus v2 kept 71.4% of its troops in the 129 field battles both versions won.**
V1 kept 59.2%. V2 also won 62 battles v1 lost, while losing five that v1 won.
The clearest remaining weakness is a depleted army facing a stronger opponent.

## Field study

The [protocol](protocol.md) fixes the cases, measures and input correction.
Each version faced the unchanged Computer general on the same 432 starts
with human-seat movement, copy-in and morale. Six synthetic formations span
5–20 units, quality 2–8, strategic morale 57–64 and 15,940–99,990 troops
in evaluation. Development also covers morale 54–69. The six evaluation
seeds change combat draws. The same six formations recur, so these results
cannot establish odds for an arbitrary army. No watchdog fired.

| Starts | Cases | V1 wins | V2 wins | V1 retained | V2 retained |
| --- | ---: | ---: | ---: | ---: | ---: |
| All | 432 | 134 | 191 | 18.0% | 27.5% |
| Attacking | 216 | 69 | 94 | 18.8% | 26.6% |
| Defending | 216 | 65 | 97 | 17.1% | 28.3% |
| Defending at lower instant power | 90 | 2 | 13 | 0.8% | 4.4% |
| More troops than the opponent | 180 | 73 | 94 | 29.7% | 39.8% |
| Archer-heavy formation | 72 | 12 | 21 | 11.3% | 20.7% |
| Cavalry-heavy formation | 72 | 18 | 32 | 16.7% | 23.3% |
| Depleted formation | 72 | 6 | 5 | 1.3% | 1.2% |

Each start contributes its fraction of troops left after write-back. A lost
army contributes zero. The rows overlap. Among the 129 shared wins, the
mean fraction of archers retained rose from 17.9% to 48.3% and cavalry
from 44.9% to 65.7%. These comparisons measure the whole policy. They
cannot isolate which individual changes caused the gains.

[Full v1 results](eval-focus.jsonl) · [Full v2 results](eval-focus-v2.jsonl).
The first evaluation levy exceeded the army limit. The [original records](over-cap/)
remain available. Scaling the levy to 99,990 troops changed only the 132
cases per version involving that formation. Every other case reproduced
exactly. A further replay added counts by unit type with the same outcomes,
losses, half-round counts and final hashes.

## What changed

Focus v2 puts infantry in front, archers behind them and cavalry in the
middle row when space permits. An exposed archer can step out of contact
and fire from range. Cavalry favours lightly armoured targets with support
or a numerical advantage. The army presses earlier when it has more troops
and at least as many units. Otherwise defenders initially hold until enemies
approach. Shooters prioritise vulnerable targets close to routing. After the
volleys, up to four adjacent units concentrate on a single target, and weak
units can decline an unfavourable solo attack.

The [five development trials](protocol.md) used 216 starts each. All runs
are retained. The final choice preceded evaluation.

| Trial | Wins | Mean retained |
| --- | ---: | ---: |
| [V1](dev-v1.jsonl) | 68 | 20.1% |
| [A, screen and group melee](dev-a.jsonl) | 95 | 25.8% |
| [B, tighter flank](dev-b.jsonl) | 91 | 24.2% |
| [C, archer withdrawal and earlier advance](dev-c.jsonl) | 92 | 26.4% |
| [D, require sufficient units to press](dev-d.jsonl) | 97 | 26.5% |
| [E, defensive hold and stronger cavalry support](dev-e.jsonl) | 101 | 28.3% |

## Classical Faithful campaigns

On seeds 280–287, v2 ended round 24 with more towns in 17 pairs, the
same in five and fewer in two. The strategist used the same v1 attack
odds in both batches to isolate the board policy. Each pair began at
the same state hash. Later battles differ as campaigns diverge, so the
field results here are descriptive. All 48 games reached the round cap.
This study does not measure conquest rates.

| Nation | V1 mean towns | V2 mean towns | V1 field wins | V2 field wins |
| --- | ---: | ---: | ---: | ---: |
| Rome | 42.13 | 52.13 | 30/43 | 34/36 |
| Greece | 27.00 | 37.00 | 13/25 | 16/18 |
| Macedonia | 24.38 | 26.75 | 12/16 | 18/21 |
| All | 31.17 | 38.63 | 55/84 | 68/75 |

V2 won 23/28 defences versus 20/35 for v1. Mean troop retention in
victories rose from 56.6% to 61.8%. No board order was refused.
[Campaign records for v1](campaigns-v1.jsonl) and [v2](campaigns-v2.jsonl)
include each field report's role, initial troops and survivors.

**Separate regression case.** On [Greece 277](greece-277/manifest.json),
both versions lost their first battle. V2 inflicted more casualties there,
so its next opponent had 9,053 troops compared with 11,095 in the
[v1 replay](../focus/greece-277/manifest.json). V2 brought 65,919 of
73,331 troops home from that second battle. V1 lost the army. Both
records replayed exactly.

## Reproduce

From the repository root with .NET 10 and Python 3, use fresh output
paths. The first Python command audits the committed records. The
collector validates the new journals and writes the two campaign tables
to the new study directory. The over-limit files are used only to check
the unchanged cases.

```bash
dotnet build tools/Experiments -c Release -v q
study=artifacts/experiments/focus-v2
python3 tools/Experiments/focus-v2-study.py "$study"
out=rendered/focus-v2
mkdir -p "$out"
cp -r "$study/over-cap" "$out/"
for general in focus focus-v2; do
  dotnet run --project tools/Experiments -c Release --no-build -- field-study \
    --general "$general" --split evaluation --out "$out/eval-$general.jsonl"
done
for mode in tactical focus-v2; do
  python3 tools/Experiments/batch.py "../study-$mode" --battles "$mode" \
    --seats rome,greece,macedonia --seeds 280-287 --rounds 24 --jobs 3
done
python3 tools/Experiments/focus-v2-study.py "$out" --collect ../study-tactical ../study-focus-v2
dotnet run --project tools/Experiments -c Release --no-build -- verify "$study/greece-277"
```
