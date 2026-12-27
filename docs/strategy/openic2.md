# Porting the winning policy to OpenIC2

[Strategist v5 study](adaptive.md) · [OpenIC2 porting prompt](openic2-prompt.md)

[Campaign results](README.md) · [Portable forecast and fixture](../../artifacts/experiments/strategy-atlas/forecast.json) · [Opening orders](../../artifacts/experiments/staging/player-victories.json)

**Correction to the reference results** — The live reference now uses player reports on both maps. The earlier nine full-information wins remain historical. For the four visibility restrictions identified by OpenIC2, use the [player report contract and paired results](player-reports.md) and [input projection](../../src/IC2.Strategist/StrategistReads.cs). Compute forecast features from the projected rosters, including unit count and quality. Exact combat outcomes still use the real armies.

The results were measured in Open Imperial Conquest. OpenIC2 runs the original rules against the player's files. It has different identifiers, random streams and handling of battles between computer nations. Treat the policy as an optional player for OpenIC2's extensions. Keep the original Computer player and default behavior intact. No OpenIC2 victories are claimed here.

## Adapter boundary

Run an opt-in adviser or controller on the human seat. Use the same legal order and decision paths as a person, including peace decisions and movement restrictions. Read visible information only. Translate by role and coordinates, using the port's own identifiers. A recorded army ID, seed or final hash belongs to one engine. Do not copy campaign orders blindly between engines.

| Phase | Inputs from the port | Action |
|---|---|---|
| Start of turn | Treasury, credit limit, quarterly incomes and bills, unity, loyalty, trade, war, training | Resolve offers and tax, mobilize and merge, then choose aims and recruit. |
| Campaign | Town positions and ownership, capitals, terrain, shore access, last target, recent raids | Rank reachable rivals, assign siege forces and transport, pay and fortify. Retain the last target bonus while a nearby town is reachable. |
| March | Visible rosters, legal destinations, movement, money and supply | Supply and consolidate. Look for an acceptable strike, regroup under threat, then pursue siege or movement. Re-read units after roster changes. |
| Field | Attacking side, visible slots, legal shots, ranges, movement and terrain | Keep the human setup. Simulate candidate orders privately and submit only the selected legal moves. No computer bonus or sorting for the human side. |
| Audit | Initial scenario, settings, orders and state after each seat | Replay in the same engine, checking results after every seat. Record a fall separately from a deadline. |

Reference implementation at revision `68587947` in [Strategist](../../src/IC2.Strategist/Strategist.cs), [campaign aims](../../src/IC2.Strategist/Aims.cs), [movement](../../src/IC2.Strategist/March.cs), [transport](../../src/IC2.Strategist/Ferries.cs) and [observer adapter](../../src/IC2.Strategist/ObserverStrategist.cs).

## Field forecast

Use the [JSON model](../../artifacts/experiments/strategy-atlas/forecast.json) on **pre-battle** armies. Compute in double precision. An empty friendly roster gives (0, 0, 1). An empty enemy roster gives (1, 1, 0). For each nonempty roster form nine values in order.

1. Natural logarithms of total troops and unit count.
2. Troop-weighted mean quality divided by 5.
3. Troop-weighted mean of `clamp(armyMorale + bonus + 2 * unitQuality, 60, 90)` divided by 70. Use 70 for missing army morale. Use bonus 0 for the player, 3 for the opposing Computer. Never add it again to copied battle slots.
4. Fraction of troops in the largest unit.
5. Fractions in heavy infantry, archers, light cavalry and heavy cavalry. Other troops still contribute to the denominator.

For friendly vector A and opposing vector B, concatenate 1, the player attack flag (0 or 1), A minus B, and the last five components of A. Apply each coefficient row to this 16-element vector with a dot product and the logistic function `1 / (1 + exp(-z))`.

- The Victory output is p. Expected own retention is p times the Own output. Expected enemy retention is (1 − p) times the Enemy output. Multiply one minus each retention by its respective troop count for expected losses. This assumes destruction on defeat.
- For a hypothetical second battle, forecast defence using the original army. Let d be its chance of winning that defence. Let f be the expected retention in the first battle divided by p, clamped to [0,1]. Return zero if p is zero. Otherwise set `x = d * f ^ Victory[2]` using zero-based indexing. Adjusted defence is `x / (x + 1 - d)`, or zero when x is zero.
- For the supplied symmetric example the attacking player should get 0.59238269 victory, 0.28473694 own retention and 0.13168020 enemy retention. The ordinary attack is declined. [Executable reference tests](../../tests/IC2.Host.Tests/Experiments/FocusPlanningTests.cs).

## From estimates to orders

Use both minima in the model. A precious army has at least half the nation's troops or a unit of at least 3,000 troops at quality 8 or better. Urgent takes precedence for an enemy within eight tiles of the capital, a recent raid nearby, or turn 450 onward in the 480-round scenario.

For a local attack, unless protecting the capital or in the last 30 turns, check other hostile armies within eight tiles of the target. Require at least 60% adjusted defence if the army is precious or its expected remaining siege strength is below 12,000. Otherwise require 35%. Rank eligible targets by enemy troops expected lost minus friendly troops expected lost, adding 50,000 for a capital threat. Resolve ties deterministically. Require legal reach and enough remaining moves to attack.

## Focus v3

Start with the [Focus v2 order generator](../../src/IC2.Engine/Battle/Tactical/General/ImprovedComputerGeneral.cs). [Focus v3](../../src/IC2.Engine/Battle/Tactical/General/FocusV3.cs) compares its baseline plan, concentration on up to three supported targets, an assault, and hold and screen options before the pursuit threshold. For each candidate, clone state, play through the next original Computer reply, and use integer midpoint draws in the preview. Never inspect or advance the real random stream during search.

Score a live unit as `troops * (1 + (10 * quality + morale) / 160)`. Multiply the friendly sum by 1.25, subtract the enemy sum, and add 10 million for a terminal win or subtract it for a terminal loss. Keep the first plan on ties. Execute the winning plan using the game's real resolution.

## Validation in the port

First test the forecast fixture, including reversing attack and defence. Confirm that the adviser leaves the game and its random state unchanged until an order is accepted. Compare the original with the extension disabled against the existing OpenIC2 regression corpus. Then reserve new seeds and test the optional player against stock opponents in both roles. Measure win calibration, losses, seat survival and final cities. Refit on port-specific development data if needed. Keep all original inputs local to the player.
