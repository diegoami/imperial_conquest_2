# Strategist v3 with human-seat Focus v2 (#2175)

Reserved before development on 6e39b565. Classical Faithful campaign seeds
57101–57110, all sixteen seats, 480 rounds, external human rules against
production opponents. Pair v2 and v3 with unchanged Focus v2 and verify every
conquest. Development uses seeds 290–299. Synthetic training uses 5712001
and the reserved field test uses 5713001. Keep the final samples closed
until the policy and predictions are frozen. Report wins, seat losses,
cities, field results, attrition and probability calibration.

## Default after #2251

The live observer now defaults to [Focus v3](focus-v3-campaigns.md).
After the embarkation fix landed in `62b249ee`, the live observer and
`run --player strategist --battles focus-v2` initially used Strategist v3 with
human-seat Focus v2. Select `--player strategist-v2` for current controls.
The historical commands below use the aliases at their pinned revisions.
Quick battles still use v2. The [Focus v3 observer experiment](focus-v3-campaigns.md) pairs v3 planning with recalibrated estimates.

## Paired results before #2250 and #2251

Strategist v3 preserved more troops
and took fewer risks but won 7/160 campaigns against 11/160. Of 12 pairs
with a different winner for the seat, four favored v3 and eight favored
v2. With only 12 discordant pairs the result is inconclusive about a
general advantage. The 63 v3 deadlines versus 56 for v2 show why simply
keeping an army alive is insufficient.

All 320 games finished. All 18 holdout conquests verified against the
frozen build. **Every win used at least one embarkation with zero moves**
(41 such boardings in 11 v2 wins and 29 in 7 v3 wins). The verifier
checked the pre-order army state. Sequence numbers are in
[paired.jsonl](../../artifacts/experiments/strategist-v3/paired.jsonl)
under `zeroMoveSeq`. Null means the run was not audited for embarkations.
The original rules would disallow these orders ([#2251](https://github.com/diegoami/imperial_conquest_2/issues/2251)).
The budget read could also understate regular upkeep when mercenaries
could not be paid ([#2250](https://github.com/diegoami/imperial_conquest_2/issues/2250)).
The number of outcomes changed by either defect is unknown. Replay
agreement establishes reproducibility on the old engine only.

One row per civilization. Slash-separated cells show v2 then v3.
Both and neither refer to a complete conquest in the paired runs.
Cities are means including holdings when the seat fell. Rounds to win
are means over each version's own victories, which are different samples.

| Seat | Pairs | Both | V2 only | V3 only | Neither | Wins | Seats lost | Final cities | Peak cities | Rounds to win |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| ptolemaic | 10 | 2 | 4 | 3 | 1 | 6 / 5 | 1 / 0 | 309.2 / 313.3 | 311.7 / 314.8 | 441.3 / 385.4 |
| seleucid | 10 | 1 | 3 | 1 | 5 | 4 / 2 | 0 / 1 | 304.4 / 303.1 | 304.8 / 305.7 | 455.5 / 417.0 |
| carthage | 10 | 0 | 1 | 0 | 9 | 1 / 0 | 0 / 0 | 293.2 / 300.2 | 293.4 / 301.4 | 472.0 / – |
| rome | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 2 / 2 | 225.1 / 208.8 | 232.4 / 215.6 | – / – |
| greece | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 0 / 3 | 268.7 / 230.7 | 270.2 / 240.0 | – / – |
| macedonia | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 7 / 4 | 85.9 / 124.1 | 101.5 / 132.5 | – / – |
| gaul | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 10 / 10 | 20.3 / 21.2 | 28.9 / 29.4 | – / – |
| celtiberia | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 8 / 9 | 27.9 / 40.8 | 38.4 / 49.3 | – / – |
| media | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 4 / 5 | 114.1 / 134.1 | 122.0 / 142.2 | – / – |
| bithynia | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 7 / 8 | 28.8 / 39.6 | 37.0 / 45.3 | – / – |
| thracia | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 7 / 4 | 57.6 / 61.4 | 73.5 / 70.5 | – / – |
| armenia | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 8 / 7 | 44.7 / 70.6 | 53.0 / 79.9 | – / – |
| galatia | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 10 / 10 | 2.9 / 2.5 | 9.1 / 9.3 | – / – |
| illyria | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 10 / 10 | 0.6 / 0.6 | 9.4 / 9.4 | – / – |
| dacia | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 10 / 10 | 4.5 / 4.5 | 9.4 / 9.4 | – / – |
| numidia | 10 | 0 | 0 | 0 | 10 | 0 / 0 | 9 / 7 | 5.0 / 39.2 | 12.8 / 42.9 | – / – |
| All | 160 | 3 | 8 | 4 | 145 | 11 / 7 | 93 / 90 | 112.1 / 118.4 | 119.2 / 124.8 | 449.3 / 394.4 |

Macedonia and Thracia each avoided three seat losses with v3, while
Greece lost three more. Numidia survived three deadlines instead of one.
Neither policy won with Gaul, Illyria, Dacia or Numidia. Both lost all
ten seats with each of the first three.

### Focus v2 tactical boards

| Measure | Strategist v2 | Strategist v3 |
|---|---:|---:|
| Attacks won | 4,557 / 4,878 | 4,089 / 4,276 |
| Defences won | 1,388 / 2,510 | 1,897 / 2,878 |
| Armies destroyed on the board | 1,443 | 1,168 |
| Mean fraction retained | 56.81% | 61.46% |
| Troops lost from own armies | 122,409,099 | 114,457,086 |
| Troops lost from opposing armies | 210,959,708 | 214,511,489 |

Each board contributes one survivor fraction, including zero on defeat.
These totals include repeated engagements and write-back removals.
The two policies selected different fights. V3 attacked 602 fewer times
and defended 368 more times. These rates therefore describe campaigns,
not a change in tactical skill. Ptolemaic v2 seed 57110 also lost a
zero-power army to Bithynia at sequence 4083 without a tactical board.
That extra ledger loss is reported under `nonBoard`.

### Calibration

| Sample | Boards | Forecast win | Actual win | Win Brier score | Own loss MAE | Enemy loss MAE |
|---|---:|---:|---:|---:|---:|---:|
| Reserved synthetic | 1,200 | 46.0% | 47.9% | 0.0691 | 9.6 pp | 11.7 pp |
| V2 campaigns, scored retrospectively | 7,388 | 77.2% | 80.5% | 0.0558 | 10.6 pp | 7.4 pp |
| V3 campaigns | 7,154 | 81.5% | 83.7% | 0.0450 | 10.6 pp | 5.9 pp |

Brier score is the mean squared probability error. MAE measures the mean
absolute error in the fraction of troops lost in percentage points.
The model understated chances in close battles. For the 181 v3 boards
in the 40–60% band it predicted 53.9% and won 70.2%. Decisions that
decline such attacks may miss opportunities. The outcomes of declined
fights are unobserved, so these results cannot quantify the cost.

## Seat and comparisons

The existing `focus-v2` path opens a tactical board for the external human
seat and sends legal placement, move, shot and melee orders through the host.
Only the opposing Computer receives its +3 morale and automatic sorting.
The separate `human-seat-general` experiment delegates the board to the
original Computer, so it would change the tactical player. Both arms here
use the same Focus v2 from [#2238](https://github.com/diegoami/imperial_conquest_2/pull/2238).

V2 uses the old Focus v1 odds for campaign orders, as in the
[Focus v2 openings](../../artifacts/experiments/focus-v2/README.md).
The [30/160 reference](tactical-campaign-comparison.md) and the earlier
Computer planning trial used Computer generals on **both** sides. They
answer a different question. Neither supplies the control for this study.

## Forecast

The training tool generates 3,000 pairs of legal-sized synthetic rosters,
each played with Focus v2 attacking and defending. The Computer faces
the same troops in both roles. Sizes, quality, morale and unit mixes vary.
Only the 6,000 development fights enter the fits. A second random stream
supplies 600 new pairs for the final field test.

The [fit](../../tools/Experiments/strategy/model.py) estimates win probability
and two conditional survivor fractions with regularized logistic regression.
It uses differences in log troop and unit counts, average quality, approximate
tactical morale, concentration in the largest unit, and troop shares by
type. Role and own composition have separate effects. The forecast reads
the same force details available to a human. It approximates the morale draw
by twice unit quality and clamps to 60–90 after adding the opponent bonus.
The field traces come from opening rosters after copy-in, so the calibration
script skips that bonus on traces. No battle draw enters a campaign decision.

Classical Faithful destroys the losing army. Expected own survivors equal
the chance of victory times the fraction retained on victory. Enemy survival
uses the chance of defeat. Scaling siege strength by expected survivors
assumes a proportional mix and ignores promotions. The forecasts cannot
anticipate individual routs, positioning or which battalions will survive.

## Decisions and development

A normal attack needs at least 68% predicted victory and 27% expected
retention. For a force with at least half the nation's troops or a large
veteran unit those limits rise to 82% and 40%. A threatened capital, recent
raid or last 30 turns can justify 53% and 14%. Among eligible targets, the
player ranks the expected troop exchange and gives priority to capital
threats. It forecasts defence separately when seeking safety, fleeing or
meeting a compatible army to merge. Existing siege and economy rules remain.

In the seed 290 pilot Gaul lost a depleted army after an attack. Dacia's
idle stack was caught by Macedonia. Illyria lost a blocked stack and then
lost an attack. Numidia lost an attack on Carthage and lost its seat by
round 26. The four nations have little room to replace an army. A better
field forecast alone cannot remove their budget and geography constraints.

| Development policy | Wins / 24 | Seats lost | Final cities | Field armies lost | Mean retained |
|---|---:|---:|---:|---:|---:|
| V2 | 0 | 15 | 115.2 | 211 | 57.7% |
| [A](../../artifacts/experiments/strategist-v3/dev-a.jsonl) | 0 | 13 | 108.4 | 192 | 59.8% |
| [B](../../artifacts/experiments/strategist-v3/dev-b.jsonl) | 1 | 11 | 120.5 | 211 | 61.6% |

All three used all seats on 291 and Rome, Greece, Macedonia, Armenia, Gaul,
Illyria, Dacia and Numidia on 292. A (`d49e568e`) protected armies but gave
up cities. After seeing depleted armies caught following victories and
repeated losses at the same landing, B (`a00d708a`) estimated the defence
of survivors against nearby counterattacks, relaxed avoidance on the march
and penalized guarded landing sites. B's Ptolemaic 291 conquest replayed
through round 356. These changes were tested together.

**Freeze and prediction before opening the holdouts.** Select B on wins,
seat survival and mean cities. Predict higher troop retention and fewer
seat losses. One development conquest gives little evidence about win
rates. Test the prediction on the reserved 160 pairs once, without tuning.

## Embarkation check after integration

After the holdout, sync with main at `157e0291` and check remaining moves
before v3 splits or boards a passenger. Reserve seeds 57201–57204 for a
separate compatibility check on Ptolemaic and Seleucid, the two nations
that won with v3. Verify all eight runs and audit boardings. This selected
sample has no v2 control and cannot estimate a general win rate.

[All eight games](../../artifacts/experiments/strategist-v3/embark-check.jsonl)
at `c231c79f` replayed. Of 311 accepted boardings, zero had no moves left.
Ptolemaic 57202 conquered all 334 cities in round 374 with 34 boardings.
The other seven reached the deadline with 293–328 cities. The budget read
still predates #2250. This check also includes intervening main changes,
so the effect of #2251 alone cannot be inferred. The readiness check is
in the Strategist and leaves the engine fix to its separate issue.

```bash
python3 tools/Experiments/batch.py "$OUT/check-moves-v3" --seats ptolemaic,seleucid \
  --seeds 57201-57204 --player strategist-v3 --battles focus-v2
for run in "$OUT/check-moves-v3"/*/; do
  dotnet tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll verify "$run"
done
```

## Reproduction

The paired campaigns ran at `77c7b08c`, based on `6e39b565`. For reproduction
use `d647e082`, which adds the boarding audit to verification on the same
engine and policy. Later main includes changes to morale, diplomacy,
seat handling and the shared tactical general. Use the archived commit
for old journals. The following takes .NET 10, Python 3, NumPy and SciPy.
Use a fresh checkout build directory or ensure that the ignored
`tools/Experiments/bin/batch-v2` and `batch-v3` copies match the build.
Set OUT to a new directory outside the checkout.

```bash
: "${OUT:?Set OUT}"
mkdir -p "$OUT"
dotnet build tools/Experiments -c Release
dll=tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll
dotnet "$dll" focus-training --split development --out "$OUT/train.jsonl"
dotnet "$dll" focus-training --split evaluation --out "$OUT/test.jsonl"
python3 tools/Experiments/strategy/model.py "$OUT/train.jsonl"
seats=ptolemaic,seleucid,carthage,rome,greece,macedonia,gaul,celtiberia,media,bithynia,thracia,armenia,galatia,illyria,dacia,numidia
python3 tools/Experiments/batch.py "$OUT/v2" --seats "$seats" --seeds 57101-57110 \
  --player strategist --battles focus-v2
python3 tools/Experiments/batch.py "$OUT/v3" --seats "$seats" --seeds 57101-57110 \
  --player strategist-v3 --battles focus-v2
python3 tools/Experiments/strategy/compare.py "$OUT" "$OUT/train.jsonl" \
  "$OUT/paired.jsonl" --field-test "$OUT/test.jsonl"
```

The comparison checks the opening records, inputs, player settings, engine
source, final state and journal-to-roster correspondence. It runs `verify`
for every win. For development runs use the same directory layout with
the development subsets above and `--development` instead of `--field-test`.
A's policy is in `d49e568e`, B's in `a00d708a`. The Ptolemaic 291
development victory replayed without zero-move embarkations.
