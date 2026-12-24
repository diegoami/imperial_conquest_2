# T2187: predictions, written before the scored attempts

Written 2026-12-24, before the first scored turn. Classical Faithful, Seleucid, seed 270, instant battles, 15 production opponents, through the seat's
MCP tools (`tools/McpPlay/commander.py` carries out the directives; the session writes and changes them). Unscored research games on seeds 275 to 277
shaped the directives. **Reserved for evaluation, never played: seeds 1001 to 1010.**

| Attempt | Idea | Prediction |
| --- | --- | --- |
| A1 | Credit; siege trains of 20 archer units for capitals, heavy infantry guards; Ptolemaic first | 110 to 135 cities by round 50; peak 150 to 190; no win |
| A2 | No debt, tax 10, many medium stacks of archers and light infantry; Media first | 85 to 100 by round 50; peak 110 to 140; stacks lost one by one; risk of being overthrown |
| A3 | Credit; mixed heavy stacks of archers and heavy infantry, no trains; Media first | 120 to 150 by round 50; peak 160 to 190; no win, because capitals hold |

Common expectation: the opening army is spent by round 50 to 60; from then on the quarterly mercenaries decide. Failure means unity under 400.
A run ends at the last year (round 480), at the fall of the seat, or at a stated compute cap.

## Second round, written after A1 to A3 and more research games, before A4's first turn

A1 to A3 all lost the seat (rounds 119, 42 and 63). A4 on seed 270 is the session's fourth scored attempt. Research games on seed 270 were played in
between, so A4 is not an unseen test.

| Attempt | Idea | Prediction |
| --- | --- | --- |
| A4 | Phase 1: one connected front in Asia and Africa, Ptolemaic first, its capital battered by every stack; no crossing, no new wars; hire mercenaries every quarter. Phase 2, when the south is won and 700,000 men stand ready: ferries, then capital after capital | 165 to 180 cities and 700,000 men by round 150; above 200 by round 220; seat alive at round 480; a win is possible but less likely than not |

## Third round, written after A4 won and before any turn of these games

A4 won on seed 270 in round 419, with directives the session changed five times and a siege of Rhodes given by hand. `classical-seleucid.json` holds
that schedule as phases. It runs on seeds 271, 272 and 273 without any change during the game. None of them was played before by this session; the
production AI was measured on them in #2186.

| Attempt | Seeds | Prediction |
| --- | --- | --- |
| B1, B2, B3 | 271, 272, 273 | Seat alive at the end in at least two; 200 cities or more in at least two; a win in at most one. The likely failure is unity falling in long wars, as in the research games on 276 and 278 |

## Outcomes, written after the games

| Attempt | Predicted | Happened | Prediction |
| --- | --- | --- | --- |
| A1 | 110 to 135 cities at round 50, peak 150 to 190, no win | About 120 at 50, peak 138, seat lost in round 119 | Right at 50, peak too high |
| A2 | 85 to 100 at 50, peak 110 to 140 | Peak 77, seat lost in round 42 | Wrong: far too high |
| A3 | 120 to 150 at 50, peak 160 to 190 | About 92 at 50, peak 95, seat lost in round 63 | Wrong: far too high |
| A4 | 165 to 180 cities and 700,000 men by 150; above 200 by 220; alive at 480; a win less likely than not | 174 cities and 568,000 men at 150; 189 at 222, above 200 at 250; won in round 419 | Cities right, men too high, Europe later than predicted, and it won |
| B1, B2, B3 | Alive in at least two; 200 cities in at least two; a win in at most one | Won; 325 cities; seat lost from 291 | Right, and stronger than expected: all three passed 200 |

No scored game was rewound, edited or previewed. Practice games were separate campaigns. The evaluation seeds 1001 to 1010 were not played. The compute cap was the container's session; no scored game was cut
short by it.
