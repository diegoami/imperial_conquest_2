# Winning campaigns

[540 paired campaigns and replay results](battle-study.md) · [Computer battle options, original rules and historical replays](computer-battles.md)

[Watch Carthage](https://diegoami.github.io/imperial_conquest_2/play/?demo=carthage) · [OpenIC2 implementation notes](openic2.md) · [Data and trial profiles](../../artifacts/experiments/strategy-atlas/README.md) · [Record a live game](recording.md)

**Information setting** — The nine examples below and the earlier strategy studies use full campaign information. The [player reports setting](player-reports.md) hides the details identified by OpenIC2. See the same nine openings replayed with those limits.

Nine civilizations have conquered all 334 cities with **Strategist v3 and Focus v3** in Classical Faithful. The Strategist plays a human seat and receives no computer morale bonus. Other civilizations use the original Computer general. Eligible field battles between other nations also run tactically.

Each link starts a live simulation from a selected winning seed. Leaving the improved general on preserves the tested conditions. Changing the general can change the outcome. These are selected examples. For a measure of reliability, see the [paired comparison](focus-v3-campaigns.md). Carthage and Greece won on all four tested seeds apiece, including both fresh seeds. Four seeds are a small sample.

## Pick a campaign

All nine examples use **standard** planning. The numbers under 100 and 300 are the first recorded rounds at or above that many cities. The last column counts field battles across the campaign. Select a nation to watch.

| Civilization | Seed | Starts with | 100 | 300 | Won in round | Battles |
|---|---:|---:|---:|---:|---:|---:|
| [Carthage](https://diegoami.github.io/imperial_conquest_2/play/?demo=carthage) | 58172 | 34 | 114 | 213 | 247 | 130 |
| [Ptolemaic](https://diegoami.github.io/imperial_conquest_2/play/?demo=ptolemaic) | 58172 | 46 | 36 | 234 | 268 | 125 |
| [Seleucid](https://diegoami.github.io/imperial_conquest_2/play/?demo=seleucid) | 59152 | 62 | 47 | 319 | 349 | 123 |
| [Greece](https://diegoami.github.io/imperial_conquest_2/play/?demo=greece) | 59151 | 21 | 68 | 323 | 354 | 153 |
| [Media](https://diegoami.github.io/imperial_conquest_2/play/?demo=media) | 59151 | 14 | 68 | 346 | 368 | 139 |
| [Rome](https://diegoami.github.io/imperial_conquest_2/play/?demo=rome) | 58172 | 25 | 135 | 367 | 383 | 167 |
| [Armenia](https://diegoami.github.io/imperial_conquest_2/play/?demo=armenia) | 60181 | 10 | 133 | 387 | 395 | 184 |
| [Bithynia](https://diegoami.github.io/imperial_conquest_2/play/?demo=bithynia) | 60182 | 13 | 131 | 360 | 402 | 178 |
| [Macedonia](https://diegoami.github.io/imperial_conquest_2/play/?demo=macedonia) | 60182 | 16 | 131 | 361 | 420 | 170 |

Carthage is the shortest example. Armenia shows a small opening, starting with ten cities and taking 118 rounds to reach 50. Rome shows how long the last campaigns can take. It reached 200 in round 182 and took another 185 rounds to get to 300.

[First orders and verification records](../../artifacts/experiments/strategy-atlas/victories.json) include the complete opening turn for each seat. All nine were checked on base revision `68587947`. A second observer submitted only recorded Strategist commands and independently resolved battles and opponents. State hashes, output lines and game termination matched after each of 26,856 seat steps. The browser checks the terminal hash again before displaying **Verified conquest**.

## How to play the strategy

1. **Keep the seat.** Check the next two quarterly bills before recruiting. Use higher taxes when the nation can absorb them and cut taxes when loyalty or unity is weak. Keep money for supplies, pay and ships. One unpaid quarter can end the campaign even with hundreds of cities.
2. **Concentrate force.** Train in defended towns. Bring ready units out in groups, merge small armies, and use heavy infantry for field strength and archers for sieges. A lone battalion is vulnerable. Check nearby enemies before mobilizing.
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
