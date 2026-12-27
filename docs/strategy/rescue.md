# When the Strategist gets caught

[Study files and reproduction](../../artifacts/experiments/rescue/README.md) · [Plan committed before play](https://github.com/diegoami/imperial_conquest_2/blob/ddf47589/artifacts/experiments/rescue/plan.json) · [Every army lost](../../artifacts/experiments/rescue/destroyed.csv)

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
