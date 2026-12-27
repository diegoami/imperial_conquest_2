# When a living nation has zero or negative unity

[Living rebirth #2275](https://github.com/diegoami/imperial_conquest_2/issues/2275) · [Tactical stacks #2276](https://github.com/diegoami/imperial_conquest_2/issues/2276) · [Campaign counts and hashes](../../artifacts/experiments/living-rebirth/campaigns.csv)

## Follow-up after #2277

Improved now checks for surviving holdings before rebirth. Separately, surviving owners receive the normal quarterly nation update even at nonpositive unity. Classical-faithful keeps both original gates. The investigation below describes the earlier rules at [101923bb](https://github.com/diegoami/imperial_conquest_2/tree/101923bb).

We reran the improved Greece opening, seed 2003116928, with the same campaign settings and probes through round 60. With only the rebirth correction the old hash matched. With recovery enabled as well, Macedonia went from −125 to 300 after round 53 and resumed play for rounds 54–57. Its unity fell to −20 in round 57. It missed turns 53 and 58 and fell in round 58, one round later. Greece still held 37 cities at the checkpoint. This case demonstrates recovery, not an overall improvement in survival. [Paired checkpoints](../../artifacts/experiments/living-rebirth/recovery.csv)

During manual play in either preset, click a shared cell on desktop or web to choose a unit. Right-click for shooting or clearing a target. The chooser displays only public details. It sends the existing order with the chosen slot. In Improved, the board also restores occupied markers and Focus v2 and v3 can take an adjacent step to permit melee. The no-ammunition Focus mirror now finishes by combat before 100 half-rounds. The existing Improved cap and observer budget remain in place. There is no additional inactivity handoff.

## Original investigation

**Both presets reset a living country. All of its cities remain accounted for.** A separate problem can leave that country idle even if no city rebels. In battle, friendly and opposing units can share a square. A hidden opponent can still be shot by Focus. There is no guarantee of a legal melee attack or a completed result.

Investigation only. Engine, Strategist and data are unchanged between the owner's 65382b17, the audit base c8768964 and the test base d1e1ed2e. The [OpenIC2 report](https://github.com/diegoami/OpenIC2/blob/6a6e7a52ea6d6ee944d792d770fc0d5441c0e518/docs/strategist-v5.md#a-living-nation-that-rises-again) describes the emulation of the original. The tests below run this repository's engine.

## A quarter with 65 Seleucid cities

[LivingRebirthTests.cs](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/tests/IC2.Engine.Tests/Economy/LivingRebirthTests.cs) uses the Classical Mediterranean world. Lines 16–46 construct an AI Seleucid nation with 65 holdings and nine non-capital cities held by Rome with Seleucid allegiance and loyalty 1. The test branches from this constructed state.

* A separate forced capture from unity 10 leaves **−5 and 64 cities**. [CityCaptureResolver.cs lines 181–187](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Cities/Capture/CityCaptureResolver.cs#L181-L187) subtracts 15 without a floor (0x44BB18). A field defeat can also subtract 25, in [instant](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Battle/InstantBattleResolver.cs#L1157-L1162) and [tactical](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Battle/Tactical/TacticalWriteBack.cs#L220-L226) combat.
* Starting at −90, the test runs the entire first quarter boundary via the coordinator. It checks every old holding and every incoming city individually, then successfully captures one of the original holdings for Rome. The remaining count is **73**. [GameState.cs lines 123–134](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Model/GameState.cs#L123-L134) counts owner fields directly. There is no separately reset list length here.

| Value | Before | Classical faithful after | Improved after |
|---|---:|---:|---:|
| Owned cities | 65 | 74 | 74 |
| Unity | −90 | 483 | 483 |
| Treasury | 123,456 | 3,149 | 3,149 |
| Tax base | 12,345 | 6,884 | 6,884 |
| Tax rate | 30% | 20% | 20% |
| Mobilized | 75% | 47% | 47% |
| Archers in training | 3,500 | 0 | 0 |
| Leader | Incumbent | Naramsin | Naramsin |
| Capital | Antioch | Antioch | Antioch |
| Relations with Media, outgoing / incoming | 1 / 1 | 0 / 1 | 0 / 0 |
| Outgoing relation with Rome | | −4 | −5 |

The sequence explains why the final values differ from the reset constants.

1. [QuarterlyCityEconomySystem.cs lines 150–176](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Economy/QuarterlyCityEconomySystem.cs#L150-L176) checks rebellion after the city's loyalty roll. [Rebellion.cs lines 100–109](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Economy/Rebellion.cs#L100-L109) treats nonpositive unity alone as death (0x44C204). [Rebirth.cs lines 136–149](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Economy/Rebirth.cs#L136-L149) counts **all** cities of that allegiance below 40 loyalty, including own cities and capitals. With seven or fewer the attempt returns unchanged, so even ordinary defection is missed.
2. With eight or more, [Rebirth.cs lines 157–221](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Economy/Rebirth.cs#L157-L221) draws a leader, sets unity to 450, tax to 20%, mobilization to 50% and treasury, tax base and recruit troop counts to zero (0x44C360). It clears outgoing relations in faithful and both directions in improved. It sets relations with former owners to −8 and transfers qualifying cities. Defection credits, tax rebuild, the nation tick and diplomatic thaw contribute to the final numbers above.
3. [Lines 224–271](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Economy/Rebirth.cs#L224-L271) choose a capital again. Even the same capital gets the bonus. The test checks Antioch's capacity rises by 20,000. The [other gains](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/data/rulesets/classical-faithful.json#L1060-L1065) are 10,000 population, 8 loyalty, 10 fortification code points and 25 tribute, subject to caps.

## Can it recover on its own?

In the quiet branch (test lines 85–101) loyalty starts at 90 everywhere. Four calls to the ordinary AI and four successive seasonal quarter boundaries in **each preset** gave zero orders, unchanged −90 unity and unchanged 75% mobilization. This isolates those systems without simulating intervening wars.

* [AiTurn.cs lines 130–138](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Ai/AiTurn.cs#L130-L138) skips the ordinary computer seat. The human-controlled [observer Strategist](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Presentation/GameSession.Observer.cs#L58-L93) issues orders through a different path.
* [QuarterlyNationEconomySystem.cs lines 44–59](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Economy/QuarterlyNationEconomySystem.cs#L44-L59) skips mobilization decay, income and unity recovery for either control type. The [unity floor of 300](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Economy/NationUnityUpdate.cs#L33-L43) is inside the skipped calculation. [AI deposition](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Economy/AiDepositionHandler.cs#L51) also skips the nation.
* This can persist indefinitely in isolation. Other systems still run. Winning a defensive battle can add unity. Even **losing** a city through [defection](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Cities/Capture/CityCaptureResolver.cs#L280-L289) floors the old owner's unity at 250. A spurious rebirth can itself end the idle period.

## Campaign audit

We followed **all non-barbarian nations with at least one city**, irrespective of which seat the Strategist played. The ordinary AI skip count measures own turns missed. A nation may appear many times while other seats move. Those observations are not extra missed turns. A rebirth is counted only after the qualifying-city threshold passes and before the reset.

| Sample | Runs | Living nations at ≤0 | AI turns missed | Nation quarters missed | Living rebirths |
|---|---:|---:|---:|---:|---:|
| Published player-report showcases | 9 | 0 | 0 | 0 | 0 |
| Published confirmation baseline, formula | 11 | 0 | 0 | 0 | 0 |
| Matched faithful, historical map | 11 | 0 | 0 | 0 | 0 |
| Improved formula through round 60 or earlier end | 11 | 1 | 5 | 1 | 0 |
| Faithful formula, Macedonia 575 | 1 | 0 | 0 | 0 | 0 |

All use Strategist v3 on a human seat and Focus v3 with player reports for campaign and battle. We took seed **2003116928** from the [published confirmation CSV](../../artifacts/experiments/adaptive/confirmation.csv) across all eleven baseline nations. We ran those seats with the historical showcase settings as well. Formula uses repeat turn on and automatic peace. Historical uses map, legacy peace and no repeat. Several settings differ, so this is a search for the fault, not a causal comparison of battle modes. The improved sample matches the formula settings and scenario except for the ruleset. It covers the opening only. The faithful runs go to their normal end including early seat losses. One shared seed gives limited evidence about frequency.

**An actual freeze in improved.** When Greece played the Strategist, AI Macedonia entered round 52 at +25 unity with 15 cities. Three tactical defeats during Greece's turn took it to 0, −25 and −50. It skipped its own turns in rounds **53–57 inclusive** and its nation tick at the end of 53. Further defeats took it to −225. A forced capture briefly left 14 cities and −240 before conquest eliminated it on Greece's turn in round 57. There was no recovery or rebirth. At that size the [capital branch of ConquestTrigger.cs lines 122–134](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Cities/Capture/ConquestTrigger.cs#L122-L134) can end the nation because moving the capital requires unity above 400. A [repeat with extra logging](../../artifacts/experiments/living-rebirth/macedonia.csv) matched the round-60 hash. This shows missed opportunities to act, without establishing that recovery would have saved Macedonia.

All nine [showcases](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/web/IC2.Web/wwwroot/data/strategist-demos.json) again won with 334 cities. **All 20 published terminal hashes checked matched** (nine showcases and eleven baseline results). These were reruns from seeds. Separately, the 18 archived `artifacts/experiments/**/rounds.jsonl` files contained 5,123 scored-seat snapshots with cities, minimum unity 406. These snapshots miss other nations and events between rounds and are excluded from the table. No basis to withdraw a checked win. We cannot clear every historical trial. Even Macedonia seed 575, the failure in the other engine, expired here at round 480 with 305 cities and no such event. Identical seed numbers do not reproduce the other engine's game.

Among the **1,440 showcase battles**, 700 involved the Strategist. Eight battles had friendly stacks at a sampled point. In Rome seed 937054015, a computer-only battle also had a mixed stack and ended in 13 half-rounds. The longest showcase battle took 53 half-rounds. Across all 4,057 battles with overlap logging, 7 had opposing units on the same square, all between computer nations. None involved the Strategist in the 2,087 battles it fought in this sample. The longest mixed case lasted 17 half-rounds. No automation abort or combat cap was observed.

### How to check the counts

The [per-run CSV](../../artifacts/experiments/living-rebirth/campaigns.csv) includes end round, city count, state hash and battle counts. Improved hashes at round 60 are checkpoints. Blank tactical detail columns mean the initial baseline pass measured only the campaign and total battles. The [diagnostic patch](../../artifacts/experiments/living-rebirth/audit.patch) is for a disposable source copy at c8768964. Copy the patch into the audit checkout first. It is not applied in a normal build. It combines the counters used across passes, including the later field-loss and overlap probes. The initial baseline pass sampled living nations before each observer seat, forced captures, actual AI and quarter skips and living rebirths. It could miss a transient battle loss reversed within a seat. The later passes additionally checked both battle write-backs and capital relocation.

```sh
git apply artifacts/experiments/living-rebirth/audit.patch
dotnet build tools/Experiments -c Release
AUDIT_IMPROVED=1 dotnet run --no-build -c Release --project tools/Experiments -- \
  observe-strategist --seat greece --seed 2003116928 --information player \
  --computer-battles formula --repeat-turn on --out greece.jsonl 2>greece.log
```

Use a new output file per run. Omit the environment variable for faithful. For historical and showcase rows replace the last two battle options with `--computer-battles map --map-peace legacy`. Each `battle` row records completed half-rounds, friendly overlap, opposing overlap, cap and Strategist involvement. Check live slots after each general's movement phase before melee. This can miss a placement stack or an overlap that clears within the phase. Each flag counts a battle at most once and both can be true. The main campaign records use event, zero-based round, nation, unity and holdings. The extra `after` records show Macedonia after each acting seat around the observed incident.

## Can an enemy hide under a friendly unit?

Yes. [GeneralPlacement.cs lines 94–144](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Battle/Tactical/General/GeneralPlacement.cs#L94-L144) reuses the third row after filling a three-by-three block. Heavy infantry and archers share a block. [PlacementTests.cs lines 131–176](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/tests/IC2.Engine.Tests/Battle/Tactical/General/PlacementTests.cs#L131-L176) reproduce this. [Faithful](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/data/rulesets/classical-faithful.json#L874-L876) allows it. [Improved](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/data/rulesets/improved.json#L798-L800) searches for a free home cell instead.

[StackedTargetTests.cs](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/tests/IC2.Engine.Tests/Battle/Tactical/StackedTargetTests.cs) separates three questions.

* **Can opposing units overlap?** One unit moves out of a friendly stack. Its icon clears. An opposing unit can now legally enter the apparently empty square while a live unit remains. [TacticalBoard.cs lines 157–180 and 200–211](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Battle/Tactical/TacticalBoard.cs#L157-L211) uses one icon for occupancy and returns the last live slot at a coordinate. The shared [click mapping](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/godot/Screens/TacticalBattleViewModel.cs#L593-L607) selects one occupant ([attack](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/godot/Screens/TacticalBattleViewModel.cs#L754-L770), [shoot](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/godot/Screens/TacticalBattleViewModel.cs#L802), [web](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/web/IC2.Web/TacticalBoard.razor#L258-L265)).
* **Can Focus attack?** Both v2 and v3 with player reports shoot a covered enemy by slot from two squares away. [Focus v3](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Battle/Tactical/General/FocusV3.cs#L21-L38) uses the [same order path](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Battle/Tactical/General/ImprovedComputerGeneral.cs#L40-L58) as v2. It sees live slots independently of which marker wins a click. But [TacticalOrders.cs lines 121–165](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Battle/Tactical/TacticalOrders.cs#L121-L165) requires exactly one square for melee. At zero distance with no shots, Focus v3 stayed put without a target. The original Computer general moved off and attacked in reply.
* **Must the battle finish?** In a deliberately harsher test, two Focus v3 sides on that square exhaust the faithful observer's budget. Improved ends the same constructed overlap at counter 100. The stock Strategist normally faces Computer. The stress case does not establish a stock hang.

[Observer dispatch](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Presentation/GameSession.ObserverBattles.cs#L34-L73) passes a default 1,000 half-round budget [to the driver](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Presentation/TacticalBattleSession.cs#L314-L319). [TacticalDriver.cs lines 60–82](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Battle/Tactical/TacticalDriver.cs#L60-L82) throws before the next half-round. [The observer rolls back](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/tests/IC2.Engine.Tests/Presentation/ObserverTacticalTests.cs#L263-L270). There is no 20-turn inactivity handoff, wall-clock timeout or guaranteed result. The ordinary [human delegation path](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Battle/Tactical/TacticalOrders.cs#L193-L208) supplies no such budget. The [experiment arena](../../tools/Experiments/TacticalArena.cs#L145-L153) has its own limit. Improved also has a [combat cap](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Battle/Tactical/TacticalHalfRound.cs#L118-L125) including placement, with natural victory taking precedence and [attacker withdrawal](https://github.com/diegoami/imperial_conquest_2/blob/101923bb/src/IC2.Engine/Battle/Tactical/TacticalWriteBack.cs#L262-L277) otherwise.

## Decisions for the owner

1. Preserve classical-faithful. In improved, only attempt rebirth when unity is nonpositive **and** the allegiance nation owns zero cities. Otherwise use ordinary defection for the triggering city, even below the eight-city threshold. Preserve the existing leader, treasury, capital, recruitment and diplomacy subject to normal defection effects. No new leader draw. This matches the [OpenIC2 ownership check](https://github.com/diegoami/OpenIC2/blob/6a6e7a52ea6d6ee944d792d770fc0d5441c0e518/src/OpenIC2.Engine/Game.Cities.cs#L63-L104).
2. Decide recovery separately. A single defection adds only three unity. Consider allowing the regular improved nation tick for surviving non-barbarian owners with cities, keeping the AI skip until recovery. This restores income and mobilization changes as well as unity. Check debt, strategic outcomes and replay hashes separately.
3. For stacks, consider a choice of occupants on click and a Focus move to a legal adjacent square when stuck. Measure those independently from any inactivity handoff. Keep the final automation guard even if the general changes.

Run the characterization tests from the repository root with .NET 10.

```sh
dotnet test tests/IC2.Engine.Tests -c Release --filter 'FullyQualifiedName~LivingRebirthTests|FullyQualifiedName~StackedTargetTests|FullyQualifiedName~ObserverTacticalTests|FullyQualifiedName~General.PlacementTests'
```
