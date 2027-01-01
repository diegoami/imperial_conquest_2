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

The scored comparison confirmed the direct menu starts on seeds `73611001` for Dacia–Thracia, `73611004` for Galatia–Bithynia, and `73611005` for Illyria–Greece. Both order streams replayed in all 12 two-seat games. Illyria and Greece both reached the deadline on both joint seeds, while one seat fell on each matched normal seed. Dacia fell earlier under the joint rule on both seeds. Galatia and Bithynia lost their two deadline finishes on one seed and matched the normal endings on the other. The fixed grid also replayed six starts with an AI-led ally. [Permanent two-seat receipts](https://github.com/diegoami/open_imperial_conquest_lab/tree/474b6edc611de5c172fa5a1446bc140f92f036c6/runs/classical-pairs/53193166214-1/fixed)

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

## Scored Watch results

The survival pilot and its eligible confirmation replayed all 56 campaigns under standard rules. The catalogue adds a scored start for each tested civilization, alongside the historical starts. The strongest deadline finishes were Thracia with 235 towns, Armenia with 197, and Galatia with 140. The remaining five starts end in defeat and retain the recorded loss turn and final and peak towns. The standard-rules runs produced zero conquests. [Permanent pilot and confirmation receipts](https://github.com/diegoami/open_imperial_conquest_lab/tree/2230a2879085e4d805b4ee13fd84380dd130e1e2/runs/classical-survival/53192203911-1)

## Reproduction

The Lab runs and publishes the scored grids. The [Lab setup PR](https://github.com/diegoami/open_imperial_conquest_lab/pull/45) contains the plans for the matched survival pilot and the fixed three-arm two-seat comparison. The survival plan reserves sixteen seeds for confirmation. The matched comparison uses six pinned remake seeds, previously exercised in local joint-start checks. OpenIC2 seeds 157, 165 and 171 are reference cases only.

Build from the game revision pinned in the experiment. Extract the start configuration from the matching row in the published receipt. For example, the confirmation receipt contains Armenia's seed `73612001` under the survival profile. Use a fresh journal path.

```sh
mkdir -p rendered
jq 'select(.nation == "armenia" and .seed == 73612001 and .arm == "survival")
  | .trial.header.config | del(.profile.mode, .rules.playerReports, .rules.battleReports)' results.jsonl \
  > rendered/scored-start.json
dotnet build tools/Experiments -c Release
dotnet tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll campaign-trial \
  --config rendered/scored-start.json --orders rendered/campaign.orders.jsonl
dotnet tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll campaign-trial \
  --config rendered/scored-start.json --orders rendered/campaign.orders.jsonl --replay yes
```

A replay compares the state after each seat, with both Strategists' orders routed to the original seats. The terminal receipt contains the winner, turn, final and peak towns, loss cause and conqueror when applicable, plus alliance breaks. Peak towns here are the maximum observed at the opening and after completed seat steps. A deposed seat's town count is recorded at deposition. Keep the working journals and private saves outside public source control.
