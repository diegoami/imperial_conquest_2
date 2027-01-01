# Classical campaign research

The remake baseline is [ec4da948](https://github.com/diegoami/imperial_conquest_2/tree/ec4da9480073c0d174b69913d0d8fb6a9e3bd9a4). The Lab plans pin the experiment executable and two-seat rules at [cc7f725a](https://github.com/diegoami/imperial_conquest_2/tree/cc7f725a08ce5b406eb6f3e7921d62280b824def) and data tree `f62722c4694f34f1ebc7cfec7dfc9790c4286e0a`. The trials use Classical Faithful and its normal 480-round deadline.

- **Player information** comes from the same Strategist reads and orders as the previous observer. Focus v3 uses player reports for battle decisions. The Strategist has human-seat privileges.
- **Field battles** use Focus v3 on each Strategist side and the Original Computer general on the opposite computer side. Computer-only fights use the standard formula. Siege and naval combat follow the ruleset.
- **Automatic peace** uses the standard computer peace roll. When an AI attack interrupts a Strategist's automatic field battle, fleets finish their pass, the battle settles, and the same AI's decision phases resume from the resulting state. Only the completed pass ends its seat turn.
- **Historical Watch entries** retain their own map resolution, legacy computer peace and uninterrupted AI turns. Full, campaign-only and player reports remain separate variants. Their receipts come from the [published replay results](../../artifacts/experiments/staging/player-victories.json).

## Two-seat openings

| Preset | Relation in Classical Faithful | Opening war | Preset change |
|---|---|---|---|
| Dacia–Thracia | Allied | None | Uses the existing alliance |
| Galatia–Bithynia | Allied | Both at war with the Seleucids | Uses the existing alliance and wars |
| Illyria–Greece | At peace | None | Forms an alliance before the opening turn in both modes |

Choose **Two-seat campaigns** from the desktop main menu, or choose the pair under **Seats** in the browser's Classical campaign. Each pair takes its turns in the normal seed-drawn order and each seat has its own total-conquest objective. The surviving seat retains control if the other is deposed or conquered.

**Joint alliance** keeps the two seats allied while both are under player control. It shares opening and newly declared wars, including declarations caused by other alliances. A separate treaty with an enemy leaves the pact and the other seat's war in force. Use a native save to keep the pact. The original SAV export refuses this rule because its format has no field for it.

The direct menu starts are Dacia–Thracia on 73611001, Galatia–Bithynia on 73611004 and Illyria–Greece on 73611005. Every start replayed both order streams. The menu favors retaining both seats, followed by the weaker seat's survival turn and towns. These are replay-checked starts from local gameplay checks. The registered matched comparison uses Actions. [Joint start checks and seat endings](https://github.com/diegoami/open_imperial_conquest_lab/blob/4ece31c974b69d6fbb76e3e634b3026b79ed018b/results/classical-catalogue/README.md#replay-checked-two-seat-menu-starts)

## Survival profiles

The pilot compares standard planning, guarded field decisions with standard finances, and a survival profile. Survival uses guarded field decisions, borrows against 50% of the debt limit rather than 80%, checks 12 quarters of mercenary affordability rather than eight, and extends the response horizon to towns threatened by raiders from 14 to 18 turns. It seeks a nearby ally before turn 18 if the seat is at peace and unallied, avoids sieging peaceful nations before turn 26, and raises the unity threshold for expansion from 740 to 790. An early alliance can bring its partner's wars. Guarded and survival runs retain the capital defence exception.

## Preserved Watch results

| Civilization | Seed | Profile | Ending | Turn | Final towns | Peak towns |
|---|---:|---|---|---:|---:|---:|
| Thracia | 60406 | Conservative | Deadline | 480 | 323 | 323 |
| Numidia | 60604 | Archers then saving | Deadline | 480 | 320 | 320 |
| Celtiberia | 60407 | Conservative | Deadline | 480 | 270 | 272 |
| Galatia | 60182 | Conservative | Deadline | 480 | 244 | 244 |
| Gaul | 60410 | Budget | Deadline | 480 | 222 | 222 |
| Dacia | 60182 | Standard | Conquered by Illyria | 419 | 0 | 8 |
| Illyria | 60605 | Saving | Conquered by Greece | 177 | 0 | 12 |

These historical starts reproduce the previously published terminal hashes from recorded orders. The budget profiles keep the old staging behavior that produced the original finishes. The two existing conquest checks reproduced Armenia's 334 towns at turn 402 and Carthage's 334 at turn 355. The [Lab replay receipts](https://github.com/diegoami/open_imperial_conquest_lab/blob/71a5ecd94c087df19f14479d80bc96bd280988b9/results/classical-catalogue/replays.json) give the exact configurations, build revisions and end states.

## Reproduction

The Lab runs and publishes the scored grids. The [Lab setup PR](https://github.com/diegoami/open_imperial_conquest_lab/pull/45) contains the plans for the matched survival pilot and the fixed three-arm two-seat pilot. The plans reserve sixteen seeds for confirmation. OpenIC2 seeds 157, 165 and 171 are reference cases only. The campaigns in the matched remake grid use fresh seeds.

From the game root, use a fresh path for the journal and the JSON configuration published with the result.

```sh
dotnet build tools/Experiments -c Release
dotnet tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll campaign-trial \
  --config /path/to/config.json --orders rendered/campaign.orders.jsonl
dotnet tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll campaign-trial \
  --config /path/to/config.json --orders rendered/campaign.orders.jsonl --replay yes
```

A replay compares the state after each seat, with both Strategists' orders routed to the original seats. The terminal receipt contains the winner, turn, final and peak towns, loss cause and conqueror when applicable, plus alliance breaks. Peak towns here are the maximum observed at the opening and after completed seat steps. A deposed seat's town count is recorded at deposition. Keep the working journals and private saves outside public source control.
