# When the Strategist gets caught

[Study files and reproduction](../../artifacts/experiments/rescue/README.md) · [Plan committed before play](https://github.com/diegoami/imperial_conquest_2/blob/ddf47589/artifacts/experiments/rescue/plan.json) · [Every army lost](../../artifacts/experiments/rescue/destroyed.csv)

**Decision.** Keep live play unchanged. The clearest avoidable waits were on reserved assignments. Early pay won the screen but missed the registered confirmation threshold. [See the paired results and proposal](#confirmation-on-33-fresh-pairs).

## Where the losses came from

Two independent starts for each of 11 nations gave 1,434 field battles. We lost 216 armies to incoming attacks and 31 on deliberate attacks. The incoming losses are the comparison with the owner's 148 from OpenIC2. The samples differ in size, seeds and engine. No incoming death lacked an end-of-turn snapshot.

| At the last own turn end | Here | Of which hiring | Mean men at killing blow | OpenIC2 |
|---|---:|---:|---:|---:|
| Danger, moves left, no safe destination | 75 | 44 | 17,549 | 58 |
| Danger, no moves left | 75 | 4 | 24,803 | 50 |
| No danger detected | 60 | 2 | 34,404 | 35 |
| Danger, safe destination available | 6 | 1 | 18,220 | 5 |

- Of 75 trapped, 54 had no accepted order addressed to that army in the turn. Five of the six with a safe exit were reserved for missions and the sixth was hiring. The [recruiter pass](../../src/IC2.Strategist/Recruiters.cs#L98-L166) prefers safe steps but can reserve an army and find none. [March skips reserved armies](../../src/IC2.Strategist/Strategist.cs#L191-L217).
- The 75 spent armies had 24 siege decisions, 18 blocked, 8 strikes, 7 already spent on entering March, 5 idle, 4 missions, 4 hiring, 3 battering, 1 approach to a boarding point and 1 shopping. All seven marked spent opened the turn with 6–9 moves. [Pursue](../../src/IC2.Strategist/March.cs#L158-L165) permits an unsafe siege at town value 9 or higher.
- Only 7 of 216 were already adjacent to a compatible partner. 53 were within 11 squares including those seven, 154 farther away and 9 had none. [Merge](../../src/IC2.Strategist/Strategist.cs#L598-L616) wants two armies under 16 units. [Regroup](../../src/IC2.Strategist/FocusPlanning.cs#L55-L72) can move beside a partner on safe ground and defer the join. The [actual order](../../src/IC2.Engine/Armies/Commands/JoinArmiesCommandHandler.cs#L46-L97) allows adjacent armies fitting 20 units and 100,000 men combined. It exhausts the survivor's moves.
- **53 of 60 unflagged losses came in a single attack.** Seven took two attacks by distinct armies between own turns. None took three. Across all 216 losses there were nine double attacks. At the previous end the 60 had zero, one, two or three hostiles within 11 in 6, 36, 13 and 5 cases respectively. Multiple nearby enemies do not establish multiple attacks. The data do not establish why each single attack won. [Threatened](../../src/IC2.Strategist/March.cs#L38-L40) checks [individual defensive forecasts](../../src/IC2.Strategist/FocusPlanning.cs#L39-L45) for destruction risk above 45% or expected retention below 25%. [CanStrike](../../src/IC2.Strategist/March.cs#L277-L296) already considers a follow-up when choosing attacks.
- Media seed 908538363 started with 37,700 men. Two sieges cost 3,235 and a successful defence on turn index 11 cost 4,983. At index 14 the army had pursued a field target, had no moves left and saw two nearby enemies without flagging danger. One 53,400-man army destroyed its remaining 29,482 men. On seed 1327792893 the starting ID was still present at the opening of turn 62 after moving beside a compatible partner on 61. Neither starting army lost men to unpaid wages.

## Losses by civilization

Totals over two games each, including early exits. The field column includes casualties in victories and defeats on both sides of the initiative. The caught column counts only men removed in the lethal defensive attack and is a subset of field losses. Siege counts losses in the Strategist's besieging armies. No measured land troops were lost aboard fleets in this sample. Garrison changes, disbanding and national elimination are outside these flows.

| Nation | Armies caught | Men caught | Field | Siege | Deserted |
|---|---:|---:|---:|---:|---:|
| Ptolemaic | 18 | 526,525 | 2,316,000 | 1,246,875 | 28,343 |
| Seleucid | 23 | 594,159 | 2,516,464 | 1,240,446 | 24,678 |
| Carthage | 43 | 1,480,303 | 3,770,181 | 968,123 | 9,113 |
| Rome | 13 | 354,141 | 1,630,841 | 536,152 | 46,272 |
| Greece | 32 | 653,242 | 2,698,426 | 919,717 | 4,371 |
| Macedonia | 18 | 249,736 | 1,316,993 | 300,042 | 2,435 |
| Media | 25 | 650,515 | 2,684,792 | 746,506 | 0 |
| Armenia | 2 | 39,205 | 39,205 | 3,613 | 0 |
| Bithynia | 22 | 422,405 | 1,416,508 | 141,928 | 0 |
| Thracia | 19 | 331,903 | 1,797,520 | 665,185 | 0 |
| Numidia | 1 | 47,857 | 55,659 | 27,510 | 0 |
| **Total** | **216** | **5,349,991** | **20,242,589** | **6,796,097** | **115,212** |

[Quarterly billing](../../src/IC2.Engine/Economy/MercenaryDesertion.cs#L85-L118) produced 14 desertion events, all with zero nearby hostiles at the last snapshot. [Pay](../../src/IC2.Strategist/Strategist.cs#L738-L755) already requests estimated mercenary wages plus 20 just before billing. [Direct treasury transfers](../../src/IC2.Engine/Economy/Commands/TransferMoneyCommandHandler.cs#L76-L99) lack the explicit fleet proximity check. In a separate run of Media 908538363, army-13 at (278,98) received 128 talents on turn index 5 while two squares from the nearest town or fleet of any owner. Across that game, 113 of 300 positive direct army payments (26,370 talents) occurred beyond one square. The terminal hash matched the baseline. See [#2280](https://github.com/diegoami/imperial_conquest_2/issues/2280). This difference limits the comparison with OpenIC2. We did not change payment legality.

## Matched experiment

Base 6b0b6e13 includes the staging fix. All games use classical-mediterranean, faithful rules, standard Strategist v3 in a human seat without the AI bonus, Focus v3, player reports for both, formula between computers, automatic peace and interrupted turns repeated. Stop at normal ending, loss of the seat or 480. The planner uses player observations. Outcome logging reads actual casualties separately. The logging control reproduced the published Ptolemaic 2003116928 terminal hash.

[Research code](../../artifacts/experiments/rescue/research.patch) runs outside the game build. The screen reuses the first diagnostic seed per nation. Each component runs alone and in combination. Checks at the end use refreshed rosters, remaining moves and real orders, weakest stacks first.

| Arm | Decision tested |
|---|---|
| merge | For threatened ordinary armies, walk into joining range and immediately merge. Prefer a partner on safe ground, then more men. Exclude reserved and hiring partners. |
| siege | Veto the high-value exception for an unsafe siege unless gathered. The existing finishing flag is inactive in v3. |
| fight | For threatened non-hiring armies including missions, take a safe exit. If trapped, try the reachable attack with highest win chance that beats the worst defensive win chance and retains at least a quarter in expectation. Otherwise move to maximize minimum distance, then total distance. |
| pair | Also flag two nearby opponents if survival through both in the worse order falls below 55%, using the two lowest defensive win forecasts and DefenceAfterWin. |
| hire | Give threatened recruiters the same immediate join, then safe exit or distance move. Breakout attacks require fight as well. |
| pay | At turn end use spare funds beside a friendly town or fleet to cover one quarter of estimated wages up to the purse cap. Keep the existing pre-billing pass. |
| all | Combine the six, with joins before exits and breakout attacks. |

### Screen on 11 matched starts

Counts cover 11 games in each row. Near means 300–333 cities at the deadline. Lost means the Strategist lost control, even if the country still held cities. Means include losses. Caught and attacked count armies destroyed defending and initiating field battles respectively. Identical counts matching terminal hashes against base. The groups are small and game lengths differ. Early elimination can itself lower casualty counts.

| Arm | Wins | Near | Lost | Mean cities | Caught | Attacked | Deserted men | Identical |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Base | 1 | 1 | 4 | 178.45 | 113 | 18 | 59,827 | 11 |
| Merge | 0 | 2 | 4 | 180.91 | 110 | 20 | 57,695 | 7 |
| Siege | 1 | 1 | 4 | 178.45 | 113 | 18 | 59,827 | 11 |
| Fight | 1 | 1 | 5 | 161.36 | 106 | 12 | 41,047 | 1 |
| Pair | 2 | 1 | 3 | 183.64 | 128 | 14 | 94,523 | 4 |
| Hire | 3 | 0 | 4 | 173.91 | 71 | 19 | 37,016 | 2 |
| Pay | 3 | 0 | 3 | 206.91 | 101 | 19 | 21,868 | 2 |
| All | 1 | 1 | 2 | 179.64 | 90 | 20 | 26,513 | 0 |

- The veto never fired. A threatened army **after** a siege need not have chosen an unsafe square **before** it. This screen gives no estimate of what a binding veto would do.
- The standalone merge pass joined five times. Fight issued three breakout attacks and 146 withdrawals. Recruiter protection produced 13 joins and 87 moves. It cut defensive losses by 42 but mean cities fell by 4.54.
- Media 908538363 illustrates the tradeoff. All six together reduced armies caught from 17 to 6 while final cities fell from 262 to 161. Combined won with Seleucid but gave up the Ptolemaic win.
- Pay and hire both won with Ptolemaic, Seleucid and Carthage. The registered ranking chooses **pay** on fewer lost seats. Pay made 1,450 early transfers. These are exploratory results. Only the nominated arm advances. We did not specialize by nation or adjust thresholds.

### Confirmation on 33 fresh pairs

**Early pay did not pass.** It won 9 games against 8 and lost 13 seats against 14. Mean cities rose by 23.61. The paired 95% interval was −10.10 to +57.32. The registered rule required more wins, no more lost seats and a strictly positive lower bound (mean paired difference minus 2.04 sample standard errors). Only the first two conditions held. No rescue change or player setting enters live play.

Five pairs won with both, four only with pay, three only with base and 21 with neither. Cities rose in 12, fell in 11 and tied in 10. The two arms each had two near finishes. All 17 confirmation wins matched on order replay across 55,244 seat steps. [Campaigns, seeds, hashes and verified step counts](../../artifacts/experiments/rescue/campaigns.csv) include early exits. We did not replay the exploratory wins as part of this verification.

Each row below covers three matched seeds. Values are base / early pay. The last three columns use the order of the three confirmation seeds in the plan.

| Nation | Wins | Near | Lost | Mean cities | Caught | Cities 1 | Cities 2 | Cities 3 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Ptolemaic | 3 / 3 | 0 / 0 | 0 / 0 | 334.0 / 334.0 | 18 / 13 | 334 / 334 | 334 / 334 | 334 / 334 |
| Seleucid | 3 / 2 | 0 / 1 | 0 / 0 | 334.0 / 329.3 | 28 / 27 | 334 / 320 | 334 / 334 | 334 / 334 |
| Carthage | 1 / 2 | 1 / 0 | 1 / 0 | 264.3 / 291.7 | 30 / 50 | 147 / 334 | 334 / 207 | 312 / 334 |
| Rome | 0 / 0 | 0 / 1 | 1 / 1 | 204.7 / 235.0 | 52 / 46 | 247 / 238 | 128 / 143 | 239 / 324 |
| Greece | 1 / 0 | 0 / 0 | 1 / 1 | 197.0 / 194.3 | 31 / 34 | 73 / 245 | 334 / 280 | 184 / 58 |
| Macedonia | 0 / 0 | 0 / 0 | 1 / 2 | 105.3 / 150.3 | 35 / 33 | 62 / 272 | 11 / 33 | 243 / 146 |
| Media | 0 / 2 | 1 / 0 | 2 / 0 | 122.7 / 293.7 | 19 / 47 | 23 / 213 | 326 / 334 | 19 / 334 |
| Armenia | 0 / 0 | 0 / 0 | 2 / 3 | 45.3 / 56.0 | 17 / 13 | 6 / 6 | 123 / 155 | 7 / 7 |
| Bithynia | 0 / 0 | 0 / 0 | 1 / 1 | 104.0 / 105.0 | 36 / 22 | 194 / 138 | 88 / 154 | 30 / 23 |
| Thracia | 0 / 0 | 0 / 0 | 2 / 2 | 76.0 / 57.7 | 37 / 31 | 43 / 17 | 29 / 18 | 156 / 138 |
| Numidia | 0 / 0 | 0 / 0 | 3 / 3 | 2.0 / 2.0 | 5 / 5 | 0 / 0 | 6 / 6 | 0 / 0 |

The two Media wins (865961525 and 1905328712) cannot be explained by saving men who deserted in the controls. Media lost zero men to desertion in all three controls and 20,182 with pay. Media alone accounts for 513 of the 779 extra cities summed over all pairs. Early transfers also change money available for hiring and other orders. We did not isolate the causal sequence.

| Confirmation totals | Base | Early pay |
|---|---:|---:|
| Caught, trapped | 112 | 110 |
| Caught, spent | 94 | 105 |
| Caught, unflagged | 97 | 103 |
| Caught, safe exit available | 4 | 2 |
| Caught before first own turn | 1 | 1 |
| **All caught** | **308** | **321** |
| Destroyed attacking | 52 | 49 |
| Men in killing defensive blows | 8,475,140 | 8,272,976 |
| Men lost in field battles | 30,367,682 | 31,734,311 |
| Men lost besieging | 9,247,228 | 9,918,113 |
| Men deserted | 81,651 | 96,595 |

In both runs of Ptolemaic 70145097, army-6 lost 27,700 men before the Strategist's first turn. Those two records have no possible prior snapshot. Across the 165 primary runs the observer counts reconcile with 10,885 field reports. The log separates 1,564 defensive deaths, 254 offensive deaths and two armies sunk at sea.

## Proposal

1. Check the original's treasury access in #2280 first. If eligibility changes, measure desertion afresh before drawing conclusions about early pay.
2. For the next movement trial, intervene **before committing the last move**. Forecast defence using the projected post-siege roster. End a recruiter or ferry assignment when it would leave the army exposed and a compatible join or safe step is available. If neither exists, compare a deliberate attack with retreat and record the reason. The current end pass comes too late for spent armies.
3. For single-attack misses, record the eventual attacker's prior position, diplomatic status and predicted odds at turn end. Compare forecasts with all defences, including survivors. Measuring only deaths cannot distinguish a badly calibrated forecast from an occasional loss at good odds. Use new paired seeds for any candidate. The screen does not validate any movement component or country exception.
