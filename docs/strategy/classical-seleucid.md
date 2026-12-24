# Conquering the Classical world as Seleucid

Written for a player who can only use the seat's own orders, whether a person, a model or a program ([#2187](https://github.com/diegoami/imperial_conquest_2/issues/2187),
part of [#2175](https://github.com/diegoami/imperial_conquest_2/issues/2175)). Classical Faithful, instant battles, 270 to 250 BC, fifteen production AI opponents.

**Best confirmed result: total conquest, twice.** Both runs hold all 334 cities before the deadline, were played through the seat's MCP interface only, were
never rewound, and replay from the opening to the same final state.

| Run | Seed | How it was played | Result |
| --- | --- | --- | --- |
| [`seat-270-a4`](../../artifacts/experiments/seat-270-a4) | 270, used for practice games before | The session changed the plan five times and gave the siege of Rhodes by hand | 334 cities, round 419 of 480 (253 BC) |
| [`seat-271-b1`](../../artifacts/experiments/seat-271-b1) | 271, never played by the session before | The plan file alone, nothing changed during the game | 334 cities, round 385 (254 BC) |

The plan does not always win: the same file reached 325 cities on seed 272 and lost the seat on seed 273. See [How far it carries](#how-far-it-carries).

`tools/McpPlay/commander.py` carries the plan out; [`classical-seleucid.json`](classical-seleucid.json) is the plan. A round is one turn of every nation.

## The idea in five lines

1. **Conquest is ending nations, not taking cities.** Fifteen nations have to end. The last cities of each come over at once.
2. **Borrow on the first turn.** Recruit to the mobilization limit and hire every mercenary. Debt costs nothing until -20,000.
3. **One front.** Finish Asia and Africa (178 cities) before crossing. Every lost game crossed to Europe, or fought far away, with Ptolemaic alive behind it.
4. **Keep unity above 740.** It is the seat's life, and high unity is what makes the army large. Winning sieges and field battles raises it.
5. **Break capitals by repeated assault.** A failed assault still wears a city down, and a capital loses its bonus when its loyalty falls to 59.

## Rules that decide the game

Numbers come from the rules, the engine source and the journals. They hold for `classical-faithful`.

| Rule | What it means for the player |
| --- | --- |
| Siege strength = (men, archers counted three times) / 80 x morale | Archers are the siege arm. Twenty archer units (70,000 men, 1,400 talents) are 154,000 new and 184,000 at morale 70 |
| Field strength weighs light infantry 20, archers 40, light cavalry 60, heavy infantry 100, heavy cavalry 120 | A pure archer stack loses to a third of its men. Mix in heavy infantry, or keep a mixed stack beside it |
| City defence = loyalty x 150 + fortification x 250 + population (thousands) x 200, plus half the men in training there | `defenceStrength` in `list_cities` is this number. Compare it with `siegeStrength` |
| A capital with loyalty above 59 counts 5/3 | Rhodes fell from 78,800 to 48,950 in one failed assault, because its loyalty went from 61 to 58 |
| A failed assault takes about 5% off loyalty, walls and people, whatever its size | Several stacks batter one capital in the same turn, the weakest first and the strongest last |
| Siege losses are about 6% x defence / attack, at least 1%, at most 15% | Attack at 1.1 to 1 or better; below that only to batter |
| Taking a capital ends the nation when its unity is 400 or less, or it holds 6 cities or fewer | Watch `unity` in `list_nations`. Above that, the capital moves and the nation goes on |
| A nation left with fewer than 6 cities ends | Island cities need no landing if the owner's mainland falls first |
| A capture gives +9 unity and costs the loser 15; a lost field battle costs 25 | Beat the armies in the field first, then the small towns, then the capital |
| Loyalty rises when tax is below 11%, and unity gains 25 - tax/2 - mobilization/5 a quarter | Tax 10 while unity is under 760 or three towns are below loyalty 38, else 40 |
| The seat falls below unity 400, or below -20,000 talents | Below 700, stop opening wars. Below -18,000 with a negative quarter, send an army home |
| A recruit order costs about 1% mobilization, which decays 3 a quarter, up to 100 | About 100 orders at once at the start, then three a quarter. Mercenaries do not count: hire them every quarter |

## The plan

**Rounds 0 to 35: Ptolemaic, with Bithynia and Galatia on the way.**
Recruit at Antioch in this order: 10 heavy infantry, 22 archers, 10 heavy infantry, 20 archers, 8 heavy infantry, 20 archers. Hire everything on offer
down to -16,000. Field armies march at 16 units. Archer trains march with a mixed stack within 40 tiles. In A4 Galatia ended in round 10, Bithynia in 14,
and Alexandria fell in round 30 to a stack of 123,760, with Ptolemaic below unity 400: 32 more cities came over at once (98 to 130).

**Rounds 35 to 65: Armenia and Media.** Same stacks, nearest targets first. Armenia ended in round 45, Media in 65. Peace with everybody else, whenever offered.

**Rounds 65 to 155: Africa.** Cities stand still at about 150 here while the army grows from 420,000 to 620,000 men. That is not a failure. Hold the interior,
hire each quarter, and beat Carthage's armies when they come. Then gather every stack at Carthago. Four stacks battered it from 120,000 to 28,000 in
three rounds; Carthage ended in round 154 with 23 cities still standing (174 to 197).

The plan file crosses in round 200 at the latest.

**Rounds 200 to 360: Europe.** Two fleets of 100 ships, each carrying 50,000 men a trip. One waits at (163,44) beside Lampsacus, the other at (160,46) beside Cyzicus. Both tiles
touch both shores, so an army embarks and lands in the same turn. Nine stacks cross. Thracia ended in round 248, Macedonia in 298, Rome in 360 (23 cities at once).

**Rounds 360 to 420: Spain and the islands.** Celtiberia ended in round 385. Greece's capital had moved to Rhodes, so its nine towns on Sicily, Crete, Cyprus and Rhodes
needed that one island. See the third worked order.

## Triggers

| When | Do |
| --- | --- |
| A stack's siege strength is 1.1 x a town's defence and the town is within a turn or two | Take it. Near targets beat rich ones: value falls with distance |
| An enemy army within reach has at most 80% of the stack's field strength | Attack it. This is the largest source of unity |
| An enemy army nearby has more than about 1.2 x the stack | Step away, or join another stack. Most men lost in the failed games died in whole stacks caught alone |
| Morale is under 59, or units are thin | Merge, hire, rest beside an own town |
| A nation's unity is 520 or less, and three stacks of 40,000 or more are in reach of its capital | Gather and batter until it falls |
| Ptolemaic, Media, Armenia, Galatia and Bithynia hold 10 cities or fewer each, and Carthage is gone or it is round 200 | Cross |
| An offer of peace from a nation outside the current plan | Accept |

**Target ranking.** First the armies of the nation being broken, then its towns nearest to an own town, then its capital once unity is low. Order of nations: Ptolemaic
(with Bithynia and Galatia on the way), Armenia, Media, Carthage and Numidia, Thracia, Macedonia, Greece, Rome, Celtiberia.

**Stopping rules.** Stop opening wars when unity is under 740. Stop a siege when the stack's strength falls below 40,000, unless a stronger one is a few turns away. Stop the crossing when Asia
has fewer than two stacks left: armies that roam in an undefended interior ended the best practice games.

**Contingencies.** *Unity falling below 700*: tax 10, peace with everyone who offers, stacks home, retake the towns nearest to Antioch. It is hard to stop below 650: one practice game went from 779
to under 400 in nine rounds. *Treasury near the limit*: the war loot of a few towns is worth more than any tax. *A stack trapped without supply*: attack the weakest town in reach.

## Worked orders

Names of tools and verbs are those of [`docs/mcp-tools.md`](../mcp-tools.md). Every order also takes a fresh `request_id`.

1. Opening, on turn 0, at tax 10:
   `city_order {"verb":"recruit-standing","arguments":{"city_id":"antioch","unit_type_id":"heavy_infantry","troops":6000}}`, and so on down the list above.
   A4 gave 35 on turn 0, which filled the 40 training places, and went on as places came free, until the answer was `recruitment.mobilization-at-cap`.
2. Crossing, in one turn, with the fleet at (163,44) and the army on a tile beside it:
   `fleet_order {"verb":"embark-army","arguments":{"army_id":"s82","fleet_id":"bridge0-1"}}`, then
   `fleet_order {"verb":"disembark-army","arguments":{"army_id":"s82","x":162,"y":43}}`.
3. An island capital, rounds 409 to 418 of A4. A fleet at (165,66) lands an army on (165,67), the only landing tile, beside Rhodes.
   `attack {"attacker_id":"s302","target_id":"rhodus"}` every turn with 49,000 against 78,800. The city falls to 48,950 after one assault and 32,050 after seven.
   On the turn the second army arrives, move the first to (165,68) to free the landing tile. The next turn both attack, the weak one first. The city falls, and with it the nation.

## What failed

| Hypothesis | Result | Runs |
| --- | --- | --- |
| Heavy stacks cross to Europe early, trains finish the south | 138 cities, then the seat fell in round 119: Ptolemaic kept 45 towns inside the empire | `seat-270-a1` |
| No debt, tax 10, medium stacks, Media first | 77 cities; the seat fell in round 42. Too few men, and too many wars at once | `seat-270-a2` |
| Media first with mixed heavy stacks and credit | 95 cities; the seat fell in round 63 | `seat-270-a3` |
| Buy only the largest units (light and heavy infantry) | Weak sieges and wasted supply | practice |
| Batter Alexandria late | Its recruits in training raise it to 211,000. Take it by round 35, or gather everything | practice |
| Chase every enemy army at 1.9 to 1 | Few battles qualify, so enemy armies roam free. 1.25 to 1 is better | practice |
| Cross as soon as the south is quiet (round 90) | 201 cities, then unity fell from 990 to 482 in 36 rounds when Rome joined the war | practice |

Practice games were played on seeds 270 and 275 to 278. They are not scored and not recorded.

## How far it carries

The plan file ran on three seeds the session had not played, with nothing changed during the game.

| Run | Seed | Result | What stopped it |
| --- | --- | --- | --- |
| `seat-271-b1` | 271 | **Won**, round 385 | |
| `seat-272-b1` | 272 | 325 cities at the deadline, one opponent left | Carthage's last nine towns are on Sicily, Sardinia and Corsica, with the capital at Agrigentum (defence 64,366). They were alone from round 374 on, with up to 923,000 men idle and 135,000 talents unspent, and the plan has no landing there |
| `seat-273-b1` | 273 | Seat lost in round 432, from 291 cities | Carthage was left alone until 55 towns strong. 721,000 men cost more than the towns paid at tax 10: 20,452 talents in round 350, -20,211 in round 425, while unity fell from 990 to 440 |

With A4 that is two wins in four games of this plan. Four games show that it can win, not what its odds are. The production AI ends with 85 to 106 cities on these seeds; its seat has other
rules, so that is a reference and not a contest.

**The geography that is left when it does not win:** Sicily (Agrigentum, Syracusae, Messana, Mylae, Panormus, Lilybaeum), Sardinia (Olbia, Corales) and Corsica (Aleria). From the mainland, the sea tiles
at (114,63) to (114,65) touch both Italy and Sicily, but no run has used them yet.

## The next change to test

For the programmed player of [#2188](https://github.com/diegoami/imperial_conquest_2/issues/2188), in this order:

1. **Land wherever the last capital is.** Derive the ferry from the map: a sea tile that touches the capital's island and a coast you hold. That is what seed 272 lacked. Move the first army off the
   landing tile when the second arrives.
2. **Do not leave Carthage alive behind the crossing.** Seeds 270 and 271 ended it in rounds 154 and 188 and won; seed 273 never did and lost. The plan crosses in round 200 whatever happens: make the fall of Carthage the only trigger, and test it.
3. **Size the army to the income.** When two quarters ahead the treasury is under -10,000, stop hiring and raise the tax if unity allows, before sending armies home at -12,000.
4. **Count a capital's loyalty.** Between 60 and about 63, one assault by any army takes away two fifths of the defence. The commander does not know this; the session gave those orders in A4.
5. **Use the idle rounds 65 to 150.** A4 had 420,000 to 620,000 men and gained about 20 cities in 85 rounds.

## Reproduce

```bash
dotnet build tools/Experiments -c Release --nologo -v q
```

```bash
dotnet tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll verify artifacts/experiments/seat-270-a4
```

Play the plan on another seed (the evaluation seeds 1001 to 1010 are reserved for #2188 and were never played):

```bash
python3 tools/McpPlay/play.py new /tmp/ic2-play --seat seleucid --seed 271
```

```bash
source /tmp/ic2-play/env.sh && python3 tools/McpPlay/commander.py docs/strategy/classical-seleucid.json --turns 480
```

The predictions made before each attempt are in [`t2187-predictions.md`](t2187-predictions.md), with their outcomes. Each run's `directives.json` lists what the session changed and in which round.
