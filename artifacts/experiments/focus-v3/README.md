# Focus v3 against Focus v2 and the Original Computer General

Focus v3 won 82 more battles than Focus v2 in 1,080 matched starts. On their 443 shared victories it brought home 73.26% of its troops on average, compared with 63.49% for v2. V3 still lost 189 of 225 defences against stronger armies.

## What changed

Focus v3 keeps the v2 deployment. Each movement half-round it considers up to seven plans. It can keep v2's orders, concentrate attacks and volleys on one of three reachable targets, lead with its strongest units, hold the line, or pull exposed units towards armoured neighbours. Holding and screening expire at half-round 20 to encourage pursuit.

For each plan it plays out its orders, melee and one reply by the original Computer General on an isolated board. Each hypothetical random draw uses half the bound rounded towards zero. The score weighs remaining troops by quality and morale, gives friendly strength a 25% premium, and prioritizes decisive results. V2 wins ties. Only the chosen plan issues real orders, reassessing positions and routs as it goes. Forecasts consume no live random draws and publish no battle frames.

This is a short forecast against a known opponent. Central draws cannot represent the odds of an extreme hit or morale cascade. No combat rule, original AI order or campaign attack threshold changed. V3 is selectable in the experimental runners. Improved Computer General in live play stays on Focus v2.

## Tactical evaluation

Each general took the human side against Original on the same 1,080 starts. Even the Original baseline receives human copy-in on the tested side. Each entry gives wins and average percentage of starting troops left after campaign write-back. Every battle has equal weight. Defeat in Classical Faithful destroys the army. No watchdog fired.

| Starts | Count | Original | Focus v2 | Focus v3 |
| --- | ---: | ---: | ---: | ---: |
| All | 1,080 | 442 / 27.27% | 479 / 27.12% | 561 / 35.08% |
| Attacking | 540 | 236 / 28.61% | 231 / 25.86% | 285 / 35.60% |
| Defending | 540 | 206 / 25.94% | 248 / 28.37% | 276 / 34.56% |
| Defending at lower instant power | 225 | 18 / 4.20% | 32 / 5.36% | 36 / 7.40% |
| More troops than the opponent | 450 | 254 / 44.38% | 236 / 39.51% | 258 / 46.32% |

Compared with v2, v3 gained 118 wins and gave up 36. Compared with Original it gained 149 and gave up 30. On the 412 shared wins with Original, v3 retained 74.87% versus 67.85%. These paired comparisons distinguish reducing casualties in victories from surviving by winning more battles.

### Attacking by initial power

| Attacker power divided by defender power | Starts | Original wins | V2 wins | V3 wins |
| --- | ---: | ---: | ---: | ---: |
| Below 0.50 | 75 | 0 | 0 | 0 |
| 0.50 to below 0.75 | 75 | 2 | 3 | 7 |
| 0.75 to below 1.00 | 75 | 21 | 17 | 34 |
| 1.00 to below 1.25 | 150 | 71 | 72 | 94 |
| 1.25 to below 2.00 | 90 | 67 | 66 | 75 |
| 2.00 and above | 75 | 75 | 73 | 75 |

V3 first clears half in the 1.00–1.25 band. The 15 seeds vary combat draws on six repeated formations. Composition, experience and morale vary between formations, so these bands do not establish attack odds for an arbitrary army.

## Full campaigns

The live Strategist v2 played each Classical Mediterranean nation on seed 3101 with each tactical policy. Both sides use observer copy-in. Other seats always use Original. Play continued to conquest, loss of Strategist control or the campaign time limit. Loss of control ends the player's run even if a nation still owns cities and the world verdict remains undecided. Battle counts cover the entire map.

| General | Wins / 16 | Mean peak cities | Mean final cities | Field battles |
| --- | ---: | ---: | ---: | ---: |
| Original | 7 | 164.5 | 158.3 | 2,347 |
| Focus v2 | 6 | 194.5 | 189.5 | 2,496 |
| Focus v3 | 7 | 182.5 | 178.6 | 2,175 |

V3 won the same seven nations as Original. Relative to v2, it added Rome and Armenia and lost Bithynia. Greece took 340 rounds, 80 fewer than v2. Celtiberia ended with 26 cities versus 222 and Galatia with zero versus 188. The tactical gains did not establish a campaign advantage. The next comparison should use more independent campaign seeds before considering a new default.

Each entry gives **final cities / round**. All wins reached 334 cities. Round 480 without conquest means expiry. Other non-wins ended with loss of control.

| Nation | Original | Focus v2 | Focus v3 |
| --- | ---: | ---: | ---: |
| Armenia | 334 / 395 | 253 / 480 | 334 / 406 |
| Bithynia | 18 / 348 | 334 / 440 | 240 / 480 |
| Carthage | 334 / 270 | 334 / 342 | 334 / 255 |
| Celtiberia | 44 / 480 | 222 / 480 | 26 / 475 |
| Dacia | 0 / 155 | 0 / 172 | 0 / 166 |
| Galatia | 6 / 96 | 188 / 480 | 0 / 63 |
| Gaul | 21 / 326 | 10 / 251 | 18 / 127 |
| Greece | 334 / 412 | 334 / 420 | 334 / 340 |
| Illyria | 0 / 135 | 0 / 33 | 0 / 33 |
| Macedonia | 17 / 45 | 17 / 45 | 17 / 45 |
| Media | 334 / 295 | 334 / 458 | 334 / 448 |
| Numidia | 26 / 480 | 6 / 186 | 167 / 480 |
| Ptolemaic | 334 / 352 | 334 / 289 | 334 / 314 |
| Rome | 334 / 407 | 310 / 480 | 334 / 362 |
| Seleucid | 334 / 330 | 334 / 333 | 334 / 357 |
| Thracia | 63 / 480 | 22 / 480 | 52 / 480 |

For the campaign logs the Original and v2 processes used the pre-planner build at `49fcce7c`. V3 used `ea88d8b3`, also used for all three tactical evaluations. Both builds use the same campaign and combat rules. Each process records the checkout at startup, which can differ from its compiled revision as development proceeded. The runner's header is therefore not a binary identifier. Use the frozen planner revision to reproduce all three policies together.

## Reproduction

The [protocol](protocol.md) records the seeds and selection before evaluation. [Development](development/) contains all three trials and both baselines. [Original](eval-computer.jsonl), [v2](eval-focus-v2.jsonl) and [v3](eval-focus-v3.jsonl) contain the held-out tactical results. [Campaign logs](campaigns/) include every round and final state hash.

Run from the repository root with .NET 10 and Python 3. Use the benchmark revision for exact simulation inputs. Later changes to campaign rules can affect results.

```bash
python3 artifacts/experiments/focus-v3/summarize.py
bash artifacts/experiments/focus-v3/reproduce.sh /tmp/new-focus-study
```
