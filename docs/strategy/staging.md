# When to leave a recruiting town

[Defect #2266](https://github.com/diegoami/imperial_conquest_2/issues/2266) · [Reserved plan](../../artifacts/experiments/staging/plan.json) · [360 games](../../artifacts/experiments/staging/games.csv) · [Per-army decisions](../../artifacts/experiments/staging/armies.csv) · [Player victories](README.md)

**A staging army now takes the usual retreat when threatened.** The old early return cost 16 armies before their next turn. With the fix, one was destroyed. Player-report wins were unchanged. Full information gained one win. This removes a blunder without establishing a higher win rate.

The [plan](https://github.com/diegoami/imperial_conquest_2/commit/393ad1fe) predicted fewer staging deaths and a possible collection delay. We kept both arms on the Focus visibility rules published at `3c75e1c3`, separate from #2265's holdout. The baseline trace build is the source committed as `5dc9fe98`, unchanged through `351e6761`. Its first headers identify the working tree before the trace commit. [The fix](https://github.com/diegoami/imperial_conquest_2/commit/0906afb5) changes only the decision at staging and adds regression tests. No switch or alternative version is required.

Standard Strategist v3 played a human seat without the computer morale bonus. Focus v3 fought tactical battles, computer nations used formula, and interrupted AI turns repeated. We used the same ten fresh seeds across all nine nations. Player reports restrict campaign and battle information. The full control exposes both. Every win was replayed from submitted orders, 107 wins across 342,922 seat steps. A lost seat contributes its actual city count. Near wins include only 300–333 at expiry.

Count each visit to the staging branch, including weak stacks omitted by the old periodic summary. Threat counts use the actual planner forecast at that decision. Army counts are distinct IDs within each game. A death requires a tactical defeat identifying that army and its removal on write-back before the next own seat. Merges and ordinary disappearances do not count. All staging deaths followed a threat. Moves away count actual tile changes. The forecast can still leave an army in place when no reachable square improves its position. No campaign without threatened staging changed its terminal hash.

## Player reports

Each column gives wait → retreat. Ten paired seeds per nation.

| Nation | Staging decisions | Threatened decisions | Armies threatened | Destroyed | Moves away | Wins | 300–333 | Seat lost | Mean cities | Ready at +8 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Ptolemaic | 166 → 166 | 0 → 0 | 0 → 0 | 0 → 0 | 0 → 0 | 8 → 8 | 2 → 2 | 0 → 0 | 331.5 → 331.5 | 0 → 0 |
| Seleucid | 184 → 168 | 7 → 8 | 5 → 6 | 2 → 0 | 0 → 8 | 7 → 7 | 1 → 2 | 2 → 1 | 318.2 → 323.8 | 1 → 25 |
| Carthage | 102 → 102 | 0 → 0 | 0 → 0 | 0 → 0 | 0 → 0 | 4 → 4 | 0 → 0 | 1 → 1 | 262.5 → 262.5 | 0 → 0 |
| Rome | 125 → 125 | 0 → 0 | 0 → 0 | 0 → 0 | 0 → 0 | 0 → 0 | 5 → 5 | 2 → 2 | 261.1 → 261.1 | 0 → 0 |
| Greece | 184 → 187 | 3 → 3 | 3 → 3 | 0 → 0 | 0 → 2 | 1 → 1 | 1 → 2 | 1 → 1 | 256.7 → 270.9 | 2 → 2 |
| Macedonia | 243 → 239 | 11 → 5 | 7 → 5 | 2 → 0 | 0 → 5 | 0 → 0 | 1 → 1 | 4 → 3 | 141.7 → 182.5 | 8 → 3 |
| Media | 185 → 185 | 0 → 0 | 0 → 0 | 0 → 0 | 0 → 0 | 1 → 1 | 1 → 1 | 1 → 1 | 218.5 → 218.5 | 0 → 0 |
| Armenia | 109 → 105 | 2 → 2 | 2 → 2 | 1 → 0 | 0 → 2 | 0 → 0 | 0 → 0 | 7 → 7 | 56.4 → 53.7 | 4 → 4 |
| Bithynia | 96 → 149 | 7 → 5 | 4 → 3 | 2 → 1 | 0 → 5 | 0 → 0 | 0 → 0 | 8 → 6 | 51.3 → 78.5 | 8 → 6 |
| All | 1394 → 1426 | 30 → 23 | 21 → 19 | 7 → 1 | 0 → 22 | 21 → 21 | 11 → 13 | 26 → 22 | 210.9 → 220.3 | 23 → 40 |

Of 90 paired games, 20 won in both, 1 only under waiting and 1 only with retreat. 73 terminal hashes matched.

## Full information control

Each column gives wait → retreat. Ten paired seeds per nation.

| Nation | Staging decisions | Threatened decisions | Armies threatened | Destroyed | Moves away | Wins | 300–333 | Seat lost | Mean cities | Ready at +8 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Ptolemaic | 145 → 145 | 0 → 0 | 0 → 0 | 0 → 0 | 0 → 0 | 10 → 10 | 0 → 0 | 0 → 0 | 334.0 → 334.0 | 0 → 0 |
| Seleucid | 170 → 183 | 9 → 8 | 7 → 7 | 2 → 0 | 0 → 8 | 9 → 9 | 1 → 1 | 0 → 0 | 333.4 → 333.3 | 27 → 2 |
| Carthage | 130 → 130 | 0 → 0 | 0 → 0 | 0 → 0 | 0 → 0 | 9 → 9 | 0 → 0 | 0 → 0 | 322.0 → 322.0 | 0 → 0 |
| Rome | 71 → 71 | 3 → 2 | 1 → 1 | 1 → 0 | 0 → 2 | 2 → 3 | 2 → 2 | 1 → 1 | 253.7 → 265.2 | 0 → 4 |
| Greece | 168 → 171 | 5 → 8 | 3 → 4 | 1 → 0 | 0 → 5 | 0 → 0 | 1 → 1 | 2 → 1 | 249.6 → 266.2 | 8 → 8 |
| Macedonia | 240 → 237 | 9 → 8 | 7 → 6 | 3 → 0 | 0 → 8 | 0 → 0 | 1 → 2 | 4 → 2 | 170.4 → 212.0 | 52 → 19 |
| Media | 230 → 230 | 0 → 0 | 0 → 0 | 0 → 0 | 0 → 0 | 2 → 2 | 0 → 0 | 1 → 1 | 246.2 → 246.2 | 0 → 0 |
| Armenia | 136 → 135 | 3 → 2 | 1 → 1 | 0 → 0 | 0 → 2 | 0 → 0 | 1 → 2 | 5 → 5 | 128.4 → 139.0 | 6 → 4 |
| Bithynia | 184 → 190 | 4 → 3 | 2 → 2 | 2 → 0 | 0 → 3 | 0 → 0 | 1 → 1 | 4 → 3 | 149.9 → 153.1 | 8 → 16 |
| All | 1474 → 1492 | 33 → 31 | 21 → 21 | 9 → 0 | 0 → 28 | 32 → 33 | 7 → 9 | 17 → 13 | 243.1 → 252.3 | 101 → 53 |

Of 90 paired games, 32 won in both, 0 only under waiting and 1 only with retreat. 74 terminal hashes matched.

## Did retreat strand recruits?

In the corrected games, 38 armies moved away. Twenty-six did so once, twelve twice and none more often. Eleven of the twelve never received another unit from the original town under the same ID. Merging can retire an ID. For eleven cases at least one army collected units from the town within eight further own turns after the second retreat. In the remaining case Bithynian s126 left eight units ready in Sinope with no pickup in that window.

Ready at +8 counts ready slots still at a threatened staging site after eight more own turns, once per town and observation turn. All windows were observable. It is a stock measurement, so a unit can appear at multiple dates and new recruits can enter the queue. With player reports the stock rose from 23 across 30 observations to 40 across 23. With full information it fell from 101 across 33 to 53 across 31. Across all towns on the last observed own turn it fell from 63 to 58 and from 66 to 56 respectively. The short-term delay with player reports deserves attention.

## Decision audit

- **Staging.** Fewer than 16 units, no `army-` prefix, and at least the smaller of four or the missing unit count in nearby training within eight state codes of readiness. A town must be within two squares. Strike and regroup still come first. A dangerous hostile stack within 11 squares triggers Idle. It tries the cheapest safe step, then Flee scores separation and supplies. A safe army waits. The test uses one Greek army, four training slots, no partner and a stronger Roman army at distance 11, then removes the Romans.
- **Batter, shop and forage.** Each filters candidate squares by danger. Batter accepts siege losses for a designated capital, but requires a safe approach. Shop and forage can stay on a safe tile. A refused move has no universal retreat retry.
- **Pursue.** Approach excludes danger for towns and army targets. Rest selects safe supplies but can hold when no safe step exists. Siege prefers safety and deliberately allows risk for a high-value town. Strike can relax its odds for capital defence, recent raids or the deadline. None of those exceptions justifies waiting for recruits.
- **Recruiters.** Dispatch and refuelling check safety. A recruiter with a goal retreats to a safe tile even without progress. It can be reserved with no safe step and no Flee fallback. A recruiter without a goal normally returns to March. An exhausted army cannot move.
- **Ferries and missions.** Ordinary passengers exclude staging stacks. Approach checks safety, but passengers already at the boarding point can wait for muster or a fleet without checking danger. Standard strike missions can reserve an army while waiting for a ship. The experimental reinforcement policy releases threatened waiters. Land missions prefer safer assault tiles, may attack despite risk and try Flee after a failed approach. These deliberate mission commitments can expose armies.
- **Landing.** Landing checks occupancy, terrain and distance to the goal. It does not check enemy strength. A blocked passenger stays aboard. Ashore, Idle checks danger before clearing the landing for others. A newly landed or exhausted army can be exposed. Only staging changed here.

## Recorded campaigns

The web demo and real-time recorder launch a new campaign from a seed. We reran nine original seeds under all three visibility modes. All previous wins held. Full Seleucid changed from round 349 to 346. Macedonia with player reports went from 53 cities to victory in round 444. All other 25 order sequences and outcomes matched. The unchanged historical Carthage recording still matches. The [new reference](README.md) uses only player reports, replacing five nonwinning seeds. Bithynia won on the seventh additional opening tried. Rome, Armenia, Ptolemaic and Seleucid each won on the first additional try. Selection used earlier experiments after they closed.

Stored observer journals contain the submitted commands and each resulting seat hash. The [220 checks](../../artifacts/experiments/staging/stored-orders.csv) cover 696,598 steps across 27 previous showcase files, 36 peace audit records and 157 paired wins. Some files cover the same campaigns. All passed without running the planner. External host journals use their own verify command. Browser videos and captured frames are static evidence.

## Reproduction

Build tools/Experiments in Release separately at each source revision. Run observe-strategist with the reserved plan, `--computer-battles formula --repeat-turn on --battles focus-v3 --player strategist-v3`, and the appropriate `--information`. Under a fresh root use the path prefix `{wait or retreat}/{information}/{nation}-{seed}`. Write `.jsonl` with `--out` and `-trace.jsonl` with `--staging-trace`. For wins run again with `-replay.jsonl`, `-replay-trace.jsonl` and `--verify-orders` pointing to `-orders.jsonl`. Audit with `python3 tools/Experiments/strategy/staging.py ROOT`. For an existing observer journal use `replay-strategist --orders FILE`. It accepts no rule overrides.
