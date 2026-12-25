# Strategist v2 with two computer generals

The campaign comparison uses the same Strategist v2 policy, Classical Faithful scenario, opponents, and sixteen nations on seeds 2001–2010 as the [quick-battle benchmark](../../artifacts/experiments/strategist-v2/classical-evaluation.md). The tactical run plays eligible army-versus-army encounters on the board with the existing Computer general on both sides. The Strategist keeps control of the campaign orders for its seat. Sieges and naval battles use their campaign rules.

The tactical baseline measures the effect of changing field battle resolution. Work on a stronger general is tracked in [#2207](https://github.com/diegoami/imperial_conquest_2/issues/2207).

## What the 30 wins measure

The experiment used `computer-generals` at commit `6e0aebef`. Six nations accounted for 25 wins in 60 games (Ptolemaic, Seleucid, Carthage, Rome, Greece and Macedonia). These results describe the following rules.

- The Strategist occupied a human campaign seat. For battle setup, both armies gained 3 strategic morale and lined up strongest first. The surviving army kept the morale increase. In the original, only a computer nation gets that preparation, even when a person delegates to the Computer general.
- All eligible field battles used the map, including fights between two computer nations. In the original those two nations use the short formula.
- A computer nation continued its turn after the battle. In the original it starts the turn again from the changed state after a map battle against a person.
- Two computer nations on the map got no post-battle peace roll or offer. The short formula gives them a 2-in-5 chance of peace when the loser has more than 500 unity after the loss and more than seven cities. Battles involving the Strategist still used the human offer rules. An offer also required the winner to have less total army power than the loser. The Strategist could accept or decline.

The [battle dispatcher](../../src/IC2.Engine/Presentation/GameSession.ObserverBattles.cs), [map settlement](../../src/IC2.Engine/Presentation/TacticalBattleSession.cs) and [instant resolver](../../src/IC2.Engine/Battle/InstantBattleResolver.cs) implement these distinctions. The comparison changes several rules together. It cannot isolate the effect of the general or predict the win rate for a person delegating battles in the original.

## Results

All 160 tactical games finished. There were 30 total conquests, compared with 24 in quick battles. Thirteen nation and seed pairs won in both modes, 17 won only with tactical field battles, 11 won only with quick battles, and 119 did not win in either mode. All 30 tactical victories passed replay verification on the recorded build. [Paired records and final state hashes](../../artifacts/experiments/strategist-tactical-v2/classical-paired-results.jsonl)

| Nation | Quick wins | Tactical wins | Tactical deadlines | Tactical seats lost | Best tactical peak |
| --- | ---: | ---: | ---: | ---: | ---: |
| Ptolemaic | 9 | 8 | 1 | 1 | 334 |
| Seleucid | 5 | 7 | 2 | 1 | 334 |
| Carthage | 3 | 8 | 2 | 0 | 334 |
| Rome | 2 | 1 | 7 | 2 | 334 |
| Greece | 0 | 1 | 7 | 2 | 334 |
| Macedonia | 3 | 0 | 5 | 5 | 316 |
| Gaul | 0 | 0 | 0 | 10 | 33 |
| Celtiberia | 0 | 0 | 3 | 7 | 120 |
| Media | 2 | 2 | 8 | 0 | 334 |
| Bithynia | 0 | 0 | 6 | 4 | 287 |
| Thracia | 0 | 0 | 2 | 8 | 258 |
| Armenia | 0 | 3 | 6 | 1 | 334 |
| Galatia | 0 | 0 | 1 | 9 | 326 |
| Illyria | 0 | 0 | 0 | 10 | 30 |
| Dacia | 0 | 0 | 1 | 9 | 49 |
| Numidia | 0 | 0 | 0 | 10 | 22 |
| **Total** | **24** | **30** | **51** | **79** | |

- Macedonia seed 2002 won in round 389 with quick battles and lost its seat in round 161 with tactical field battles, while still holding 23 cities.
- Seleucid seed 2001 finished at the quick-battle deadline with 316 cities and won in round 362 with tactical field battles.
- Galatia seed 2010 lost its seat with quick battles and reached the tactical deadline with 326 of 334 cities.

## Reproduce the tactical batch

For the historical results, use commit `6e0aebef`. Later changes to unit order can change morale draws and state hashes. From the repository root, build the experiment tool and set `IC2_TACTICAL_OUT` to a directory outside the checkout.

```bash
: "${IC2_TACTICAL_OUT:?Set the tactical output directory}"
dotnet build tools/Experiments -c Release
python3 tools/Experiments/batch.py "$IC2_TACTICAL_OUT" \
  --seats ptolemaic,seleucid,carthage,rome,greece,macedonia,gaul,celtiberia,media,bithynia,thracia,armenia,galatia,illyria,dacia,numidia \
  --seeds 2001-2010 --battles computer-generals --jobs 4
dotnet run --project tools/Experiments -c Release --no-build -- verify "$IC2_TACTICAL_OUT/macedonia-2002"
```

The experiment manifest records the battle mode, the final outcome, and the final state hash. The verifier replays the recorded campaign orders through the same battle mode and checks every recorded round and state hash.

The tactical matrix used commit `6e0aebefdb82cc0052c1c004990670d66f05b203` and engine source hash `49e588b582cf584fae84b69d030e5c3eaa38d61864b611d1ffc05b76afb85922`.
