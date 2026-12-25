# The strategist: a programmed player for any nation

`tools/Experiments/Strategist` ([#2188](https://github.com/diegoami/imperial_conquest_2/issues/2188)). It plays a Classical campaign alone, for whichever nation it is given, through
the same reads and orders as the MCP seat. Nothing in it names a nation, a town or a coast. The production AI is unchanged and plays every other nation.

## Frozen version 2: prediction before the evaluation

[#2206](https://github.com/diegoami/imperial_conquest_2/issues/2206). Tuned on development seeds 281 to 286. Seeds 2001 to 2010 were reserved there and had not been played by anything when this was committed.

| Nation (towns at start) | On development seeds, full games | Predicted wins of 10 |
| --- | --- | --- |
| Ptolemaic (46) | 3 of 3 won | 7 to 10 |
| Seleucid (62) | 3 of 3 won | 6 to 9 |
| Carthage (34) | 5 of 6 won | 5 to 9 |
| Macedonia (16) | 1 of 6 won, the others 263 to 324 towns | 1 to 3 |
| Rome (25) | 0 of 6 won, 247 to 322 towns | 0 to 2 |
| Greece (21) | 0 of 6 won, two seats lost, best 306 towns | 0 to 1 |
| The other ten | not tried in full, except that Gaul and Celtiberia lost every short game | 0 to 1 each |

## Frozen version 1: prediction before the evaluation

Tuned on development seeds 270 to 276. Seeds 1001 to 1010 were reserved in #2187 and had not been played by anything when this was committed.

| Nation (towns at start) | On development seeds | Predicted wins of 10 |
| --- | --- | --- |
| Seleucid (62) | 4 of 6 won, the others 303 and 316 towns | 5 to 8 |
| Ptolemaic (46) | 5 of 6 won, the other 297 towns | 6 to 9 |
| Rome (25) | 0 of 6 won, best 268 towns | 0 to 2 |
| Macedonia (16) | 0 of 6 won, best 320 towns; three seats lost before round 120 | 0 to 1 |

## Result on the reserved seeds 1001 to 1010

Player and settings frozen at commit `2a46d23`; every game played once and kept. The table of all forty is [`evaluation.jsonl`](../../artifacts/experiments/strategist-v1/evaluation.jsonl).

| Nation | Won | Alive at the deadline | Seat lost | Rounds of the wins | Best otherwise | Mean towns at round 120 / 240 / 360 | Production AI at the end, same seeds |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Ptolemaic (46) | **7** | 1 | 2 | 344 to 454 | 326 | 163 / 231 / 274 | 43 |
| Seleucid (62) | **4** | 6 | 0 | 399 to 449 | 326 | 156 / 200 / 272 | 94 |
| Rome (25) | 0 | 2 | 8 | | 253 | 94 / 110 / 71 | 37 |
| Macedonia (16) | 0 | 3 | 7 | | 288 | 58 / 87 / 72 | 19 |

A win counts as 334 and a lost seat as 0 in the means. Seleucid did worse than predicted (5 to 8); the other three are within their predictions. The control is `production` in all seats
([`control.jsonl`](../../artifacts/experiments/strategist-v1/control.jsonl)); it plays by the rules of an AI seat, so it is a reference and not a contest. It won no game.

**The other twelve nations**, one development game each (seed 271, [`survey-271.jsonl`](../../artifacts/experiments/strategist-v1/survey-271.jsonl)). A first look, not a measurement; #2189 measures.

| Ends alive | Seat lost |
| --- | --- |
| Greece 21 to 307 towns, Media 14 to 183, Numidia 8 to 162, Bithynia 13 to 147 | Carthage after a peak of 219, Thracia 56, Armenia 27, Celtiberia 21, Dacia 11, Gaul 28, Galatia 9, Illyria 9 |

## Watch it decide

```bash
dotnet run --project tools/Experiments -c Release -- run --player strategist --seat ptolemaic --seed 1007 --out /tmp/strategist --trace /tmp/strategist.log
```

This plays the game of [`strategist-ptolemaic-1007`](../../artifacts/experiments/strategist-ptolemaic-1007) again, in two to three minutes, to the same final state. Its `trace.log` has the reasons. The turns that decided it:

| Round | What the trace says | Why |
| --- | --- | --- |
| 0 | `aim: seleucid`; treasury to -5,596 | The rival at war with towns beside ours; recruits on credit |
| 13 | `s5 (field 37347) struck army-4 of seleucid (27930): destroyed` | A field victory swings unity by 25 on both sides |
| 36 | `s83 (110250) took mazaca (105250)` | Seleucid's new capital, with its unity at 339: 60 more towns come over, 57 to 117 |
| 90 | `s63 (87368) took hippo-regius (77500)` | The same stroke ends Carthage: 22 towns |
| before 151 | `crossing: board at (159, 47), land at (159, 47)` | A tile that touches both shores, found on the map: all stacks cross in one turn |
| 351 | `s44 (69496) took rome (53300)` | The last nation, 9 towns |

## How it works

- **Aims** (`Aims.cs`). Rivals are ranked by how many of their towns lie beside ours, whether we are at war, and how brittle they are (low unity). Others are left in peace while there is work in the wars we have.
- **Prize.** An enemy capital whose fall ends its nation, with eight towns or more. Stacks go for it, by sea too.
- **Marches** (`March.cs`). Strike a weaker army in reach, take a town that brings most for the way, batter a capital together, hire, forage, rest. An army that is taking our towns is hunted from up to 14 turns away.
- **Ferries** (`Ferries.cs`). Crossings come from the map. Fleets are ordered while the last wars on a landmass go on, wait in port, where they cannot be attacked, and the first landing is made by four stacks together.
- **Money** (`Strategist.cs`). Borrow four fifths of the debt limit. Tax 40 unless unity is low, a town is near rebellion, or a dead nation is near rebirth. Before a bill that would break the limit, dismiss single battalions.
- **When things fail.** A refused order is dropped for the turn and noted once in the trace. A target nobody can reach gets no score. Stacks with nothing to do for four turns make the player open the next war, gather at a wall or cross the sea.
  The turn is one pass over the stacks, so it always ends.

## What the development games taught

Each change was tried on the same 12 to 16 games. Mean towns at round 300 rose from 145 to 200 over the last three.

| Change | Effect |
| --- | --- |
| Come back for an army that is taking our towns (each loss costs 15 unity, a conquest brings 9) | 163 to 200 |
| Heavy infantry once credit allows, instead of light infantry | 145 to 163 |
| Crossing tiles that touch both shores, fleets in port, ships ordered early | One Ptolemaic game from 245 to 300 towns at round 300 |
| Recruits leave their town together, not one by one | Macedonia's worst seed from 35 to 97 towns |
| Follow the rebirth rule instead of a fixed tax | Rome's worst seed from a seat lost in round 103 to 113 towns |

What did not help and is gone from the code: marching far for mercenaries (about 50 towns worse), weak stacks waiting at home, avoiding crowds of enemies, a reserve for hiring, refusing light infantry, recruiting only archers for a prize,
playing sieges ahead, a check of strength before a new war, and attacking everybody once dominant (three of six strong games then lost the seat).

## Weak points, and what to try next

1. **Small nations live on one or two stacks.** Rome and Macedonia lose their seats, often after a peak of 130 to 170 towns, when several wars meet too small an army: one lost seat had 1,600 men a town, where the winners have about 2,700. They need more men per town, or fewer enemies at once.
2. **Seleucid finishes too slowly**: six games ended alive with 288 to 326 towns. The last nations are attacked one after the other.
3. **Nations under about ten towns** go bankrupt or are overrun before their first stack counts.

Seeds 1001 to 1010 are spent: the next version needs new reserved seeds.
