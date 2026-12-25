# Multi-civilization campaign planning (#2175)

Reserve before tuning on main `1625304e`, including #2250 and #2251.
Development reserved 58101–58103 and used 58101. Hold out 58151 and 58152 for paired
campaigns as Ptolemaic, Seleucid, Carthage, Rome and Greece. These
are the five largest mean final city counts in the historical v3 table.
This tests finishing conquests and does not represent every start.

Use Classical Faithful, human-seat Focus v2, 480 rounds, unchanged
opponents and the external host. Compare against v3. Freeze the candidate
before reading holdout results. Report paired wins, seat losses and final
city counts by civilization. Verify each win from the journal.

## Selection

Freeze the opt-in v4 policy at `7aec060d` before inspecting either holdout
arm. The v3 control runs from a separate build
of the merged baseline. Both builds use the same engine, data and settings.
The external journal is the source for replay verification.

For additional evidence of play in the desktop observer path, separately
reserve 58171 and 58172 as live demonstrations with the same five seats.
These resolve AI vs AI field battles tactically. The initial plan was to
repeat v4 wins without a control. After seeing the first wins, we added a
retrospective v3 comparison on the same starts. Neither policy was tuned
on these seeds.

## External holdout

Keep Strategist v3 as the default. V4 won neither of the pairs that v3
won and took no additional wins. V4 finished behind v3 in nine of ten
pairs. The exception was Greece on 58152. Losing fewer Greek seats
came with one additional Seleucid seat loss. Two seeds per nation are
too few to estimate a reliable win rate.

[Paired results](../../artifacts/experiments/strategist-v4/paired.jsonl).
Each cell shows v3 / v4. Cities are means over both seeds, including
the final city count when a seat was lost.

| Seat | Pairs | Both | V3 only | V4 only | Neither | Wins | Seats lost | Final cities | Peak cities | Rounds to win |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| ptolemaic | 2 | 0 | 1 | 0 | 1 | 1 / 0 | 0 / 0 | 330.0 / 267.0 | 330.0 / 268.0 | 402.0 / – |
| seleucid | 2 | 0 | 0 | 0 | 2 | 0 / 0 | 0 / 1 | 310.0 / 248.0 | 310.5 / 258.5 | – / – |
| carthage | 2 | 0 | 1 | 0 | 1 | 1 / 0 | 0 / 0 | 326.0 / 151.0 | 326.0 / 152.0 | 427.0 / – |
| rome | 2 | 0 | 0 | 0 | 2 | 0 / 0 | 0 / 0 | 298.0 / 169.0 | 298.0 / 169.5 | – / – |
| greece | 2 | 0 | 0 | 0 | 2 | 0 / 0 | 2 / 1 | 125.5 / 155.0 | 155.5 / 166.0 | – / – |
| All | 10 | 0 | 2 | 0 | 8 | 2 / 0 | 2 / 2 | 277.9 / 198.0 | 284.0 / 202.8 | 414.5 / – |

Carthage 58151 and Ptolemaic 58152 won with v3 and passed order replay.
The armies v4 brought into field battles lost more often on defence.
V4 won 229 of 384 defensive battles against 252 of 367 with v3.
On attack the records were 482 of 516 and 483 of 514. The tactical
player was the same. Different battles and troop mixes prevent
attributing the result to one recruitment decision.

## Live observer

The [observer pairs](../../artifacts/experiments/strategist-v4/observer.jsonl)
use different seeds and tactical battles between standard AI nations.
Keep them separate from the external holdout. Each pair of values is
v3 / v4. Final cities are means. Each civilization played both seeds.

| Seat | Both | V3 only | V4 only | Neither | Wins | Seats lost | Final cities |
|---|---:|---:|---:|---:|---:|---:|---:|
| ptolemaic | 0 | 0 | 1 | 1 | 0 / 1 | 1 / 0 | 247.0 / 305.5 |
| seleucid | 1 | 1 | 0 | 0 | 2 / 1 | 0 / 0 | 334.0 / 295.0 |
| carthage | 1 | 0 | 1 | 0 | 1 / 2 | 0 / 0 | 330.0 / 334.0 |
| rome | 0 | 0 | 0 | 2 | 0 / 0 | 1 / 1 | 318.5 / 215.5 |
| greece | 0 | 1 | 0 | 1 | 1 / 0 | 1 / 0 | 297.5 / 221.0 |
| All | 2 | 2 | 2 | 4 | 4 / 4 | 3 / 1 | 305.4 / 274.2 |

V3 won as Greece (58171, round 390), Seleucid (58171, 467 and 58172,
349) and Carthage (58172, 382). V4 won as Carthage (58171, 404 and
58172, 351), Ptolemaic (58171, 450) and Seleucid (58171, 468).
Rome was still short at 319 cities in the best final result.

Every live win was repeated. All round rows and final state hashes
matched. The build metadata can differ when recording is enabled.
For each winning run, a second session with the campaign planner
disabled submitted the recorded orders and checked output lines,
game-over status and state hash after every seat. Both games run their
own tactical generals. The journal stores campaign orders, not individual
board moves. To reproduce the observer comparison, run the command below
for each nation on 58171 and 58172, once per player (`strategist` for v3,
`strategist-v4` for v4) with unique output paths.

## Development

[All 35 runs](../../artifacts/experiments/strategist-v4/development.jsonl)
share one development seed. They informed the candidate and are excluded
from the holdout. Each win passed replay. Cities below are end counts.
W indicates conquest and L indicates loss of the seat.

| Trial | Ptolemaic | Seleucid | Carthage | Rome | Greece |
|---|---:|---:|---:|---:|---:|
| v3 baseline | 334 W | 334 W | 231 | 223 | 221 L |
| A · train longer and recruit forward | 334 W | 334 W | 321 | 34 L | 175 |
| B · delay training changes, enable sea strikes | 334 W | 215 | 172 | 135 L | 247 |
| C · mixed cavalry waves | 271 | 152 | 158 | 127 L | 152 L |
| D · later recruitment changes, prioritize vulnerable capitals | 334 W | 334 W | 223 | 196 | 243 |
| E · protect small openings, retain forces on active shores | 334 W | 274 | 302 | 159 L | 247 |
| F · reserve dedicated sea strikes for late play | 334 W | 334 W | 327 | 159 L | 247 |

The final policy was frozen while the last development runs were still
in progress. Trial D retained all five seats. F was chosen to reduce
the diversion of armies into early naval missions, a problem in B and E.

## Campaign decisions

* A new unit keeps its mobilization quality. Week eight gives quality 4
  and week twelve gives 6. Wait for 6 when a field force is available,
  except near enemies, during the first 20 turns with fewer than 30 cities,
  and in the last twelve turns.
* At 60 cities with stable unity, look for a supplied recruiting town with
  walls on the same landmass as several targets. Favor under-supported
  fronts outside immediate enemy reach and keep up to 16 recruits together.
  Fall back to the capital. After the opening batches, order two archer
  units per heavy infantry unit to replenish siege strength.
* With stable unity and at most 40 towns left to conquer, pursue smaller
  capitals, skip mercenary detours near targets and retain a local force
  when moving troops between shores.
* A dedicated sea strike counts whole units that fit on 100 ships. The
  old estimate divided morale-weighted troop strength by 8,000. Classical
  siege strength divides the archer-weighted count by 80 **before**
  multiplying by morale. A waiting force under threat can resume normal
  orders. Reserve these expeditions for the last rivals.

All decisions use the same seat reads and order gateway as v3. No civilization,
seed, named city or fixed map coordinate enters the policy.

## Reproduction

Use separate fresh output directories outside the checkout. The batch
tool caches the build by output directory name under `tools/Experiments/bin`.
Use a fresh cache when changing builds. The audit needs Python with NumPy
and checks the engine, inputs, player settings, opening state and finals.

```bash
dotnet build tools/Experiments -c Release
for version in v3 v4; do
  python3 tools/Experiments/batch.py "$OUT/$version" \
    --player "strategist-$version" --battles focus-v2 \
    --seats carthage,rome,greece,ptolemaic,seleucid --seeds 58151-58152
done
python3 tools/Experiments/strategy/multi.py "$OUT" "$OUT/paired.jsonl"
dotnet tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll observe-strategist \
  --player strategist-v4 --seat carthage --seed 58171 --out "$OUT/live.jsonl" --verify-orders "$OUT/orders.jsonl"
```
