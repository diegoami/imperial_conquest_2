# Winning campaigns

[Classical Watch catalogue and two-seat starts](classical-campaign-research.md)

[Guard in live Focus v3 campaigns](guard.md)

[Armies caught between turns and the rescue experiment](rescue.md)

[Strategist v5 study](adaptive.md) · [OpenIC2 porting prompt](openic2-prompt.md)

[Living nations at zero unity and tactical overlaps](living-rebirth.md)

[540 paired campaigns and replay results](battle-study.md) · [Computer battle options, original rules and historical replays](computer-battles.md)

[Watch Carthage](https://diegoami.github.io/imperial_conquest_2/play/?demo=carthage) · [OpenIC2 implementation notes](openic2.md) · [Data and trial profiles](../../artifacts/experiments/strategy-atlas/README.md) · [Record a live game](recording.md)

**All nine reference wins use player reports for the campaign and for Focus v3.** Strategist v3 plays a human seat without the computer morale bonus. See [what it can see](player-reports.md).

These are selected openings for the web demo. They use historical map battles between computer nations without automatic computer peace or interrupted turn repeats. Those rules make conquest easier. For the original computer rules and unselected seeds see the [paired comparison](battle-study.md) and [staging study](staging.md).

## Pick a campaign

Each link runs the Strategist from the seed. Keep the demo settings unchanged for the verified result. Milestones give the first round at or above 100 and 300 cities. Battles include other nations.

| Civilization | Seed | Starts with | 100 | 300 | Won in round | Battles |
|---|---:|---:|---:|---:|---:|---:|
| [Carthage](https://diegoami.github.io/imperial_conquest_2/play/?demo=carthage) | 58172 | 34 | 124 | 297 | 355 | 166 |
| [Ptolemaic](https://diegoami.github.io/imperial_conquest_2/play/?demo=ptolemaic) | 102039693 | 46 | 33 | 276 | 351 | 132 |
| [Seleucid](https://diegoami.github.io/imperial_conquest_2/play/?demo=seleucid) | 102039693 | 62 | 51 | 309 | 345 | 114 |
| [Greece](https://diegoami.github.io/imperial_conquest_2/play/?demo=greece) | 59151 | 21 | 75 | 360 | 379 | 138 |
| [Media](https://diegoami.github.io/imperial_conquest_2/play/?demo=media) | 59151 | 14 | 87 | 406 | 452 | 184 |
| [Rome](https://diegoami.github.io/imperial_conquest_2/play/?demo=rome) | 937054015 | 25 | 55 | 223 | 306 | 127 |
| [Armenia](https://diegoami.github.io/imperial_conquest_2/play/?demo=armenia) | 308837099 | 10 | 73 | 374 | 402 | 199 |
| [Bithynia](https://diegoami.github.io/imperial_conquest_2/play/?demo=bithynia) | 62002 | 13 | 200 | 444 | 475 | 202 |
| [Macedonia](https://diegoami.github.io/imperial_conquest_2/play/?demo=macedonia) | 60182 | 16 | 94 | 357 | 444 | 178 |

Rome finishes first at round 306. Bithynia wins with five rounds left. [First orders, milestones and hashes](../../artifacts/experiments/staging/player-victories.json) cover 28,612 replay-verified seat steps. A second session submitted only recorded campaign commands and resolved all opponents and battles independently. The browser checks the terminal state before displaying **Verified conquest**.

Four wins came from the previous openings. We searched separately for the other five after the staging fix. This selection cannot measure win rates. For historical comparison, the [original full-information records](../../artifacts/experiments/strategy-atlas/victories.json) came from `68587947`. The [post-fix historical catalog](../../artifacts/experiments/staging/victories.json) is available with `?information=full`.

## How to play the strategy

1. **Keep the seat.** Check the next two quarterly bills before recruiting. Use higher taxes when the nation can absorb them and cut taxes when loyalty or unity is weak. Keep money for supplies, pay and ships. One unpaid quarter can end the campaign even with hundreds of cities.
2. **Concentrate force.** Train in defended towns. Bring ready units out in groups, merge small armies, and use heavy infantry for field strength and archers for sieges. A lone battalion is vulnerable. Check nearby enemies before mobilizing. A waiting army that faces a dangerous attack now looks for a safe step or tries to flee.
3. **Choose a reachable rival.** Prefer nearby hostile towns and vulnerable capitals. Stay with a target while it remains accessible. Prioritize a capital whose capture would eliminate a rival and transfer its towns. Coordinate fleets and siege armies before opening a distant front.
4. **Price the victory.** A lost field battle destroys the army. For an ordinary attack require at least 68% predicted victory and 27% expected troops retained. Raise those to 82% and 40% for a key force. Check how the survivors would fare against the next nearby army. [Exact inputs and exceptions](openic2.md).
5. **Leave time for the last shore.** Watch the remaining turns, stranded armies and transport capacity. A comfortable lead at 300 cities still falls short if the clock runs out.

## What worked outside the nine

A near-conquest means 300–333 cities at the deadline with the seat intact. A loss is still a loss at any city count. The trials below are exploratory and use different seed sets. Each listed best finish was checked by order replay.

| Civilization | Best finish | Seed | Policy | What to take away |
|---|---:|---:|---|---|
| Thracia | 323 | 60406 | Conservative | Four near-conquests in twelve conservative games. Guarded had two and standard had none. |
| Numidia | 320 | 60604 | Archers then saving | The fresh eight-seed comparison favored standard on best finish, 305 against 187. Both held the seat once. |
| Celtiberia | 270 | 60407 | Conservative | Four seat losses in twelve games, against seven for standard. |
| Gaul | 222 | 60410 | Budget | Standard lost all twelve initial games. Each policy survived just once in eight follow-ups. |

**Illyria** lost all 73 attempts in the opening study. Its peak was 21. Saving alone led to twelve conquests by Greece or Macedonia. Test capital defence before assuming that more savings will help. For Dacia and Galatia see the [nine-civilization screen](conservative-campaigns.md#other-civilizations).

### Reproduce and interpret the studies

- [Focus v3 versus v2](focus-v3-campaigns.md) covers 28 matched pairs, including 14 fresh pairs. [Army preservation](conservative-campaigns.md) covers the standard, guarded and conservative policies. [Earlier tactical benchmark](tactical-campaign-comparison.md) used the Computer general on both sides and different morale conditions.
- [Western campaign data](../../artifacts/experiments/strategy-atlas/western-campaigns.csv) contains 136 games. The first 12 seeds, 60401–60412, compare three policies per civilization. Gaul also tested budget on those seeds after five observed depositions. Then budget and standard were paired on 60501–60508.
- [Opening budget data](../../artifacts/experiments/strategy-atlas/opening-budgets.csv) contains 146 games. Illyria started with 580 in cash and Numidia with 410. Neither had field troops. The starting amounts were fixed. Seeds 60601–60612 compared standard, saving, budget and archers then saving. The last variant was added after observing early games. Archers alone was checked on 60604 and joined standard and archers then saving on 60701–60708.
- On the first twelve Numidia seeds, unpaid troops ended nine standard games. Saving eliminated those depositions but Carthage conquered Numidia ten times. The archer opening combined with savings kept control four times. Compare matched outcomes before adopting any setting.

To reproduce the nine complete victories, run these commands from the repository root with .NET 10 and Python 3. Use a new folder. Omit `--dll` to audit completed journals without starting new games.

```sh
dotnet build tools/Experiments -c Release
python3 tools/Experiments/strategy/showcase.py rendered/victories --dll tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll
```

[Observer controls](live-observer.md) · [Research handoff](handoff.md)
