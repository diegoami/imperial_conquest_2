# Strategist v5 study

**Keep Strategist v3 with the staging fix.** None of the five candidates met the rule fixed before confirmation. No player setting or experimental policy was added to the live build. Each arm played 242 games with the same 22 seeds and eleven nations. All 216 confirmation wins passed order replay over 725,817 seat steps.

* Caution won 51 games against 45, reached at least 300 cities in 76 against 68, and lost 78 seats against 85. The mean gain of 9.43 cities had a paired interval of −11.32 to +30.18. Even with the best observed total we cannot establish a gain.
* Dynamic recruitment and hunting won 35 games. Adding caution won 31. Rome won four games in that combination against zero in the baseline, but Ptolemaic wins fell from 16 to nine. Treat these nation-level patterns as exploratory.
* Specialists improved the local battle tests while losing 25.37 cities per campaign on average. The paired interval was −43.85 to −6.89. Specialists lost 109 seats and won only 24 campaigns. Caution softened that loss without recovering baseline performance. These comparisons change formation building and exchanges together. They cannot isolate the cost of a particular transfer.
* No arm won with Macedonia, Armenia, Bithynia, Thracia or Numidia in confirmation. Macedonia reached 300–333 cities twice with caution. The selected wins in the showcase use different computer rules and are unsuitable as estimates of win probability.

[OpenIC2 porting prompt](openic2-prompt.md) · [Frozen research source](https://github.com/diegoami/imperial_conquest_2/tree/e702d780/src/IC2.Strategist) · [Research changes only](https://github.com/diegoami/imperial_conquest_2/compare/0906afb5...e702d780) · [Production changes since 68587947](https://github.com/diegoami/imperial_conquest_2/compare/68587947...603c0c4c)

## What changed since 68587947

For OpenIC2, keep the production fixes distinct from these experimental rules. The [data and reproduction files](../../artifacts/experiments/adaptive/README.md) link the exact source revisions. They add no switches to the shipped player.

* **Production baseline.** In `src/IC2.Strategist`, `March.cs` now retreats from dangerous staging sites, `StrategistReads.cs` projects player information and `ObserverStrategist.cs` wires the player-visible general and observations. See [staging](staging.md) and [player reports](player-reports.md).
* **Engine parity.** Under `src/IC2.Engine`, `Battle/Tactical/General/{BattleSight,FocusV3,ImprovedComputerGeneral}.cs` separates estimates from real orders. `Battle/InstantBattleResolver.cs`, `Diplomacy/PeaceTreatySystem.cs` and `Presentation/{GameSession,GameSession.ObserverBattles,TacticalBattleSession}.cs` cover resolution, peace, interrupted turns and battle setup. Use the [combat study](battle-study.md) to compare rules.
* **A, caution.** Experimental `Adaptive.cs` calculates three values in [0,1] each turn. The budget looks at bills, available credit, towns and losses, relaxing under immediate pressure. Expansion weighs recent losses, nearby hostile strength and town count. Battle caution also discounts risk for nearby friendly support. Each retains 35% of the previous value after the first turn and fades as the deadline and conquest approach. `Strategist.cs` scales usable credit from 80% to 55%. `Aims.cs`, `Ferries.cs` and `March.cs` use a unity threshold from 740 to 790. `FocusForecast.cs` and `March.cs` move the usual win and retention thresholds towards 82% and 40%, with capital and late-game exceptions.
* **B, roles.** `Strategist.cs` and `Adaptive.cs` score all five types against the nearby army plus units in training. Local pressure, friendly cover, enemy size, nearby walls, cash, projected upkeep, own mobilization and both capacity limits affect the choice. Own mobilization is the percentage shown in the nation panel. The experimental adapter in `ObserverStrategist.cs` supplies it directly. `March.cs` considers intercepts within four turns and prioritizes threats near siege armies. `FocusPlanning.cs` lowers tolerated destruction risk and raises required retained strength as siege specialization increases. A siege army can still fight a weak opponent. Roles are inferred again from the current roster.
* **Specialists.** The follow-up in `Adaptive.cs` puts more weight on completing one formation at a recruiting town. `Specialize.cs` runs after movement, protects recruiters and missions, excludes nearby threats and prefers spent armies. A two-way exchange must raise the field score and the siege score while respecting 20 units and 100,000 men even between transfer steps. A one-way transfer sends up to three units, leaves at least eight and can split and join across one intervening square. Orders go through the engine and stacks are read again. It is a greedy local search. Two full armies may have no legal first step.
* **Instrumentation.** `tools/Experiments/ObserverStrategistRun.cs` and `ObserverStrategist.cs` select the research arm and collect reasons. The [sample](../../artifacts/experiments/adaptive/reasons.txt) shows the estimates behind caution, recruitment and exchanges. No new player preference is needed.

## How much does a unit add on the battle map?

On development boards a human-side Focus v3 with player reports fought the original Computer general. We added one full unit to each of two five-unit cores, matched by opponent, side and seed. The mixed and armored opponents had 6, 8 or 10 units. Starting quality was 5 and morale 70. There were 576 trials per row. Survivors count men left in the entire friendly force.

| Addition | Wins | Extra wins | Mean survivors |
| --- | ---: | ---: | ---: |
| None | 49 | 0 | 550 |
| Heavy infantry | 174 | 125 | 3,399 |
| Light cavalry | 125 | 76 | 2,694 |
| Light infantry | 103 | 54 | 2,666 |
| Heavy cavalry | 103 | 54 | 1,456 |
| Archers | 73 | 24 | 1,052 |

The recruitment score uses these extra wins relative to heavy infantry for field value. Siege value counts men with archers weighted three times. Light cavalry did well in isolation. Its 7,000 men and price still kept it out of the selected training mix in development. The specialist arm proposed 4,796 archer, 3,364 heavy infantry, 102 heavy cavalry and 101 light infantry orders. These are decisions before order acceptance. Existing and hired units also contribute to army composition. These tests do not establish the best mix for large armies or a universal ranking.

## Did specialization slow expansion?

Yes. This follow-up uses the same confirmation games. Each value is the mean number of cities at the start of the named round across all 242 games per arm. Games that ended earlier retain their terminal count. The [per-game data](../../artifacts/experiments/adaptive/pace.csv) join to confirmation.csv by arm, nation and seed. We checked each journal's terminal hash against that file.

| Policy | Round 100 | Round 200 | Round 300 | Final | Reached 100 cities | Wins | Seats lost |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Baseline | 66.9 | 92.9 | 126.9 | 179.2 | 162 | 45 | 85 |
| Roles | 56.8 | 84.6 | 116.5 | 178.5 | 155 | 35 | 87 |
| Specialists | 58.7 | 77.8 | 106.5 | 153.9 | 135 | 24 | 109 |

Among the 131 pairs where both baseline and roles reached 100 cities, roles arrived a median 12 rounds later. For specialists the median delay was 10.5 rounds over 108 pairs. The subsets differ and exclude campaigns that never reached 100. Roles nearly caught up in mean cities but won fewer campaigns. Specialists also lost more seats.

Hunting can draw armies away from towns. Avoiding a fight or arranging transfers can also delay the next siege. The tests below show that concentrating field strength leaves the siege force more vulnerable. The campaigns changed several decisions together, so we cannot assign the delay to one of them.

## Do the exchanges help?

The two specialist development arms made 1,480 exchanges and 205 one-way transfers, including 117 direct and 88 split-and-join transfers. In 157 one-way cases the recipient had no moves left. From 68 runs we sampled 132 pairs of armies, up to two non-overlapping pairs per run with at least six units each. We held the pooled troops, quality and type counts fixed. Each formation faced the same opponents on both sides over eight seeds, with morale standardized. These 16,896 battles reuse armies and scenarios.

| Formation | Heavy infantry | Archers | Light infantry | Light cavalry | Heavy cavalry | Field wins / 4,224 | Mean survivors |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Field before | 44.7% | 33.4% | 12.2% | 5.1% | 4.6% | 1,174 | 8,471 |
| Field after | 55.9% | 18.0% | 11.3% | 7.1% | 7.6% | 1,904 | 11,915 |
| Siege before | 21.0% | 56.1% | 14.6% | 4.6% | 3.8% | 473 | 4,391 |
| Siege after | 10.9% | 70.0% | 15.4% | 2.7% | 1.1% | 310 | 3,297 |

Field wins rose from 27.8% to 45.1% with 785 new wins and 55 lost wins. Mean siege strength before morale rose from 84,946 to 93,655 equivalent men (+10.3%). This measures the siege formula. Town capture rates require a separate test. The siege armies became more vulnerable in the field. The campaign comparison also includes movement costs and the risk of missing an interception.

## Reading the campaign tables

Each cell gives **wins / 300–333 cities at expiry / seats lost / mean final cities**. Add the first two counts for 300 or more cities. Each arm uses the same four development and 22 reserved confirmation seeds across 11 civilizations. Baseline is standard Strategist v3 with the staging fix. All use player reports on both maps, Focus v3 without the computer bonus, formula between computer nations and repeated interrupted turns. These are different computer rules from the historical showcases.

Caution tests A alone, roles tests B alone and both combines them. Specialists extends B with formation building and exchanges. Combined adds A to specialists. An earlier exchange prototype won 3 and 5 of 44 games without and with caution, losing 19 seats each. It was superseded during development and excluded from confirmation. Fixing caution at zero and one reproduced standard and conservative respectively in ten matched games each, including orders and hashes across 70,079 seat steps.

We froze the specialist extension before examining confirmation outcomes. It reuses the reserved seeds, so it is not an independent replication. The decision rule requires at least as many wins, no more lost seats and a paired city interval wholly above zero. Average the eleven within-nation differences for each seed and compute a t interval across 22 seed means. The [original plan](../../artifacts/experiments/adaptive/plan.json) uses 98.33% intervals for the first three comparisons. The [extension](../../artifacts/experiments/adaptive/specialization.md) uses 99% for the other two. Development wins were checked by replaying orders and comparing the campaign records.

## Development

| Nation | baseline | caution | roles | both | specialists | combined |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Ptolemaic | 3/1/0/332.0 | 3/1/0/332.5 | 4/0/0/334.0 | 1/2/0/320.8 | 4/0/0/334.0 | 3/1/0/327.8 |
| Seleucid | 1/2/0/318.2 | 4/0/0/334.0 | 1/1/0/305.2 | 1/1/1/312.0 | 1/1/1/303.2 | 3/0/0/316.5 |
| Carthage | 4/0/0/334.0 | 3/0/0/320.8 | 1/0/0/234.8 | 1/0/0/249.2 | 1/0/1/205.2 | 3/0/0/318.8 |
| Rome | 0/0/4/118.2 | 0/0/0/234.8 | 0/0/1/205.5 | 1/0/1/236.0 | 0/1/0/279.2 | 0/0/0/264.0 |
| Greece | 0/0/1/215.5 | 1/3/0/318.0 | 0/2/0/276.5 | 0/1/0/279.5 | 0/0/0/258.8 | 0/0/1/220.5 |
| Macedonia | 0/0/0/211.0 | 0/0/1/176.2 | 0/1/2/143.5 | 0/0/2/132.0 | 0/1/2/152.8 | 0/0/1/181.2 |
| Media | 0/1/0/235.0 | 0/0/0/250.0 | 0/0/0/210.5 | 0/1/1/214.2 | 0/1/1/204.0 | 0/0/1/183.0 |
| Armenia | 0/0/2/83.5 | 0/1/2/92.5 | 0/0/4/8.8 | 0/0/2/84.8 | 0/0/2/100.5 | 0/0/4/4.2 |
| Bithynia | 0/0/3/48.5 | 0/0/1/121.8 | 0/0/2/107.5 | 0/0/2/84.5 | 0/0/3/68.0 | 0/0/0/166.5 |
| Thracia | 0/0/2/108.8 | 0/0/3/85.0 | 0/0/2/104.0 | 0/0/2/78.0 | 0/0/3/78.8 | 0/0/3/57.8 |
| Numidia | 0/0/4/4.0 | 0/0/2/11.0 | 0/0/4/6.0 | 0/0/4/7.0 | 0/0/4/2.2 | 0/0/4/5.8 |
| Total | 8/4/16/182.6 | 11/5/9/207.0 | 6/4/15/176.0 | 4/5/15/181.6 | 6/4/17/180.6 | 9/1/14/186.0 |

44 wins verified over 148,084 seat steps.

## Confirmation

| Nation | baseline | caution | roles | both | specialists | combined |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Ptolemaic | 16/6/0/331.2 | 18/3/1/328.9 | 12/5/1/306.9 | 9/6/1/289.8 | 12/8/1/316.5 | 14/2/2/312.9 |
| Seleucid | 14/5/2/319.4 | 18/4/0/331.3 | 11/8/1/319.0 | 11/9/1/322.3 | 6/12/0/314.6 | 9/7/1/314.2 |
| Carthage | 12/4/1/303.5 | 12/5/0/309.3 | 10/3/0/294.7 | 7/4/0/280.8 | 4/3/1/274.6 | 4/3/0/259.3 |
| Rome | 0/2/4/230.8 | 1/3/5/227.5 | 2/5/4/254.0 | 4/5/1/268.9 | 1/0/12/133.7 | 1/2/9/177.2 |
| Greece | 3/4/5/244.1 | 1/2/5/243.5 | 0/2/1/237.0 | 0/6/4/244.4 | 0/0/5/203.0 | 2/1/3/229.0 |
| Macedonia | 0/0/10/138.5 | 0/2/8/178.9 | 0/1/12/121.3 | 0/1/11/136.4 | 0/0/14/93.4 | 0/1/10/118.7 |
| Media | 0/2/3/183.2 | 1/5/4/198.8 | 0/1/6/167.0 | 0/2/8/150.5 | 1/3/12/133.6 | 0/3/6/188.1 |
| Armenia | 0/0/15/52.2 | 0/0/14/64.7 | 0/1/14/75.2 | 0/1/13/83.2 | 0/0/15/61.5 | 0/0/13/77.8 |
| Bithynia | 0/0/14/51.8 | 0/1/9/93.1 | 0/0/10/92.5 | 0/0/13/74.7 | 0/0/12/93.2 | 0/0/13/78.0 |
| Thracia | 0/0/10/110.6 | 0/0/12/95.6 | 0/1/17/90.5 | 0/0/13/80.8 | 0/1/17/63.3 | 0/0/17/67.3 |
| Numidia | 0/0/21/6.2 | 0/0/20/3.7 | 0/0/21/5.5 | 0/0/18/17.5 | 0/0/20/4.9 | 0/0/19/5.4 |
| Total | 45/23/85/179.2 | 51/25/78/188.7 | 35/27/87/178.5 | 31/34/83/177.2 | 24/27/109/153.9 | 30/19/93/166.2 |

216 wins verified over 725,817 seat steps.

| Change | Both won | Baseline only | Candidate only | City difference | SE | Interval | Qualifies |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| caution | 36 | 9 | 15 | +9.43 | 7.98 | [-11.32, +30.18] | False |
| roles | 19 | 26 | 16 | -0.72 | 5.67 | [-15.48, +14.04] | False |
| both | 17 | 28 | 14 | -2.02 | 6.37 | [-18.60, +14.56] | False |
| specialists | 11 | 34 | 13 | -25.37 | 6.53 | [-43.85, -6.89] | False |
| combined | 19 | 26 | 11 | -13.06 | 7.30 | [-33.74, +7.62] | False |
