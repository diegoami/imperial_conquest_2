# Strategist v3 with human-seat Focus v2 (#2175)

Reserved before development on 6e39b565. Classical Faithful campaign seeds
57101–57110, all sixteen seats, 480 rounds, external human rules against
production opponents. Pair v2 and v3 with unchanged Focus v2 and verify every
conquest. Development uses seeds 290–299. Synthetic training uses 5712001
and the reserved field test uses 5713001. Keep the final samples closed
until the policy and predictions are frozen. Report wins, seat losses,
cities, field results, attrition and probability calibration.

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
