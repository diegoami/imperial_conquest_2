# The strategist: a programmed player for any nation

`src/IC2.Strategist` ([#2188](https://github.com/diegoami/imperial_conquest_2/issues/2188)). It plays a Classical campaign alone, for whichever nation it is given, through
the same reads and orders as the MCP seat. Nothing in it names a nation, a town or a coast. The production AI is unchanged and plays every other nation.
The [live observer guide](live-observer.md) shows how to select a Strategist civilization in-game.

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

## Result of version 2 on the reserved seeds 2001 to 2010

Frozen at commit `036f512`; six nations, every game played once and kept: [`evaluation.jsonl`](../../artifacts/experiments/strategist-v2/evaluation.jsonl). All 22 wins were verified by replay.

| Nation (towns at start) | Won | Alive at the deadline (towns) | Seat lost | Rounds of the wins | Version 1, on seeds 1001 to 1010 |
| --- | --- | --- | --- | --- | --- |
| Ptolemaic (46) | **9** | 1 (326) | 0 | 321 to 400 | 7 |
| Seleucid (62) | **5** | 4 (297 to 328) | 1 | 330 to 448 | 4 |
| Carthage (34) | **3** | 4 (210 to 328) | 3 | 376 to 440 | not played |
| Macedonia (16) | **3** | 4 (214 to 325) | 3 | 389 to 476 | 0 |
| Rome (25) | **2** | 5 (244 to 311) | 3 | 422 and 477 | 0 |
| Greece (21) | 0 | 6 (237 to 325) | 4 | | not played |

Against the predictions: Seleucid and Carthage did worse, the other four were within them. The two versions were scored on different seeds. The ten remaining nations completed the same evaluation in #2189. Media won twice. [All sixteen results and the verified Macedonia replay](../../artifacts/experiments/strategist-v2/classical-evaluation.md)

What version 2 added. Mean towns at round 240 are over 24 games, four nations on seeds 281 to 286:

| Change | Effect |
| --- | --- |
| A stack that no tile in reach makes safe runs as far as it can. The stronger army always wins, so standing still loses the stack | 120 to 142 |
| No light infantry is recruited; a poor nation saves for heavy | 142 to 168, and all 24 seats alive |
| One battalion goes round for mercenaries and comes back as a stack (`Recruiters.cs`) | 71 to 87 on an earlier set of six nations |
| Strikes: one stack that can take a capital that ends its nation drops everything and goes (`Strikes.cs`) | On 30 full games 2 wins to 12, score 220 to 289 |

Tried without gain: stacks of at most 45,000, 60,000 or 75,000 men (135, 141 and 155 towns against 168, though most stacks starve), recruiters that skip light infantry (132), two or four recruiters.

[`strategist-macedonia-2002`](../../artifacts/experiments/strategist-macedonia-2002) is a whole win from sixteen towns, with its trace. Use the [historical verifier](../../artifacts/experiments/strategist-v2/classical-evaluation.md#watch-the-recorded-macedonia-win) for this record. It was played a second time from a fresh clone, to the same final state. Five strikes carried it: Athens in round 32,
Nimes (22 towns came over), Rome, Antioch (55 towns, 170 to 225) and Alexandria.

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

With version 1 (commit `2a46d23`) this plays the game of [`strategist-ptolemaic-1007`](../../artifacts/experiments/strategist-ptolemaic-1007) again, in two to three minutes, to the same final state; version 2 plays another game. Its `trace.log` has the reasons. The turns that decided it:

| Round | What the trace says | Why |
| --- | --- | --- |
| 0 | `aim: seleucid`; treasury to -5,596 | The rival at war with towns beside ours; recruits on credit |
| 13 | `s5 (field 37347) struck army-4 of seleucid (27930): destroyed` | A field victory swings unity by 25 on both sides |
| 36 | `s83 (110250) took mazaca (105250)` | Seleucid's new capital, with its unity at 339: 60 more towns come over, 57 to 117 |
| 90 | `s63 (87368) took hippo-regius (77500)` | The same stroke ends Carthage: 22 towns |
| before 151 | `crossing: board at (159, 47), land at (159, 47)` | A tile that touches both shores, found on the map: all stacks cross in one turn |
| 351 | `s44 (69496) took rome (53300)` | The last nation, 9 towns |

## How it works

- **Strikes and recruiters** (`Strikes.cs`, `Recruiters.cs`), new in version 2: see above.
- **Aims** (`Aims.cs`). Rivals are ranked by how many of their towns lie beside ours, whether we are at war, and how brittle they are (low unity). Others are left in peace while there is work in the wars we have.
- **Prize.** An enemy capital whose fall ends its nation, with eight towns or more. One stack that can take it alone strikes; several that stand near batter it together.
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

## Weak points of version 2, and what to try next

1. **Strikes never go by sea.** The code for it exists (`PlanStrike`, `Cross`), but all of the more than 600 strikes of the development and evaluation games went on foot. Nations with unity 250 to 400 stand for a hundred rounds because nobody can walk to their
   capital. This is probably the cheapest next gain. Greece needs it most.
2. **Large stacks starve.** Average morale is 55 to 63 of 70, which costs a tenth to a fifth of their strength. Smaller stacks are not the answer.
3. **Time.** Eighteen of the 24 evaluation games that ended alive without a win had more than 280 towns.
4. **Gaul and Celtiberia** lost every short game: their income feeds about 45,000 men, and a strong neighbour is at war with them from the first round. Nations of about ten towns or fewer are as fragile.

The evaluation used seeds 1001 to 1010 for version 1 and 2001 to 2010 for version 2. The latter set has now been played for all sixteen nations.
