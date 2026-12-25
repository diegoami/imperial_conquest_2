# Audit of the remake against OpenIC2 (issue #2214)

**Status:** investigation note, 2026-12-25. Read-only audit: no source, ruleset, test or other
document was changed.

**Question.** Where does our reconstruction (`classical-faithful`, the engine under
`src/IC2.Engine`, the rulesets under `data/rulesets`, and the original-save import/export) differ from
what OpenIC2 (the parallel faithful-port checkout) has matched against the original's own code? This note
lists what OpenIC2 actually proves, the concrete discrepancies verified in code, the deliberate
differences, and what was not audited.

## 1. What OpenIC2 covers and what its checks are

OpenIC2's ledger (`docs/ledger.csv`, 447 rows) has one row per original game function plus three Delphi
library helpers (`Random`, `StrCopy`, `StrComp`). State on 2026-12-24/25:

| Ledger state | Rows | Share |
|---|---:|---:|
| `matched` | 343 (340 game functions + 3 library helpers) | 76.7% |
| `partial` | 14 | 3.1% |
| `unported` | 90 | 20.1% |

- The 90 `unported` and 14 `partial` rows are overwhelmingly window and paint handlers (battle map
  painting, information-window drawing, area/unit-map painting, menus, leader picker, balance-sheet OK,
  end-of-turn OK, `TAFSupply_CityOrFleet`). Rules and AI internals named without a class prefix are almost
  all `matched`.
- By milestone (OpenIC2 `docs/m1.md`–`m7.md`):
  - **M1** (docs/data/save/new game): 11 game functions + 2 Delphi helpers. Compared over the whole
    273,360-byte game state and whole files written: random generator 50/50 sequences of 200 draws;
    DAT load 16/16; new game 480/480; mercenaries/storms 480/480; **5,537 saves loaded and saved back
    identically** (4,986 made during a battle), plus window-moved/selected, mutated, truncated and
    trailing-byte saves, 100 each. 17 deliberate mutants all caught.
  - **M2** (end of turn): 33 more functions (44 total). 124 real saves × 24 turns, 400 stressed games ×
    4 turns, 100 diplomacy cases: state and window/sound requests compared, all same on inputs tried.
    Instruction coverage 2,725/2,749; 33 new mutants caught.
  - **M3** (orders): 41 more functions (85 total), including 10 window handlers. Part 1: 2,000 games,
    10,433 orders of 14 kinds, state + selection + messages compared. Part 2: 2,798 dialog cases,
    37,669 buttons across 14 dialogs. Coverage 3,870/3,900 and 8,017/8,025 instructions; 91 new
    mutants caught.
  - **M4** (battles): 67 more functions (266 total); **recorded battles from the original under Wine**:
    318/318 with a full random-draw log (28,554 draws identical), 5/5 without a log, 1 resumed, 11 from
    altered saves. Emulator clicks: 2,000 battles, 88,618 orders. Coverage 5,510/5,568; 50 mutants
    caught.
  - **M5** (computer nations): 61 more functions (327 total). **Recorded games**: 3 watched games of 150
    rounds (450/450 saves same), 16 single-human starts × 5 end turns (80/80), 2 one-round seeds.
    Emulator: 2,000 game sets / 62,146 nation turns, and 32 long games to 60 rounds (14,420 turns).
    Coverage 4,790/4,825; 55 mutants caught.
  - **M6** (windows): 240/240 window-text/layout comparisons against the original's own window code in
    the emulator; 160 games opened from 99 different saves; 46 battles finished. 2,806/2,869 instructions; 28 mutants
    caught.
  - **M7** (optional fixes): all off by default. Each fix is an option in `Fixes`; with all off the
    recorded saves and M2–M6 comparison samples still match.

**Evidence limits (important when reading the findings below):**

- "Matched" always means *matched on the inputs tried*, by emulation of the function or (M4/M5) by
  recorded runs — not a proof for all inputs. The specific coverage counts and uncovered instructions
  are stated in each milestone's `Limits` section.
- M1–M3 and M6 are emulator comparisons with Windows/Delphi calls answered by the harness, not
  necessarily a full running game. M4's recorded battles come from Wine, one pair of nations; M5's
  recorded games were all new games started in 270 BC (emulator cases covered rare states).
- OpenIC2 was designed to reproduce the original's **bugs** (`CLAUDE.md`), and keeps them unless marked
  otherwise. "Matched" code in OpenIC2 is therefore a high-confidence statement of original behaviour,
  including faults the remake may have chosen to fix.
- Original state includes dead records and leftover memory bytes. OpenIC2 reproduces them; the remake's
  model generally does not (section 4).

## 2. Confirmed discrepancies (verified in code)

These are places where `classical-faithful` does not do what OpenIC2's matched code does. Ordered by
likely impact. Line references are to both repositories.

### D1. Quarterly relation thaw runs before the economy and AI deposition, not last — fixed in #2219

**Status:** fixed and merged in #2219. `QuarterlyThawSystem` now registers at order 350, after the city tick (100), nation tick (200) and AI deposition (300) and before mercenary restock (400); applies to all rulesets on the shared quarter pipeline. The pre-fix references below are kept for history.

- **Original / OpenIC2:** `Game.EndSeason` runs fleet/army/recruit upkeep, the city loop, the nation
  loop (which includes the 1-in-9 AI debt deposition and its relation reset in
  `EndNationSeason`/`DeposeLeader`), and only **after** all that the relation thaw
  (`OpenIC2/src/OpenIC2.Engine/Game.Season.cs:34,37-46,92-107`; `Game.Nations.cs:53-76`).
- **Remake:** `QuarterlyThawSystem` has `[QuarterBoundaryHandler("diplomacy.quarterly-thaw")]` with no
  `Order` (`src/IC2.Engine/Diplomacy/QuarterlyThawSystem.cs:32`), so it sorts at order 0 ahead of
  `economy.quarterly-billing` (order 0 but alphabetically after `diplomacy.*`; tie broken by id in
  `Core/Pipeline/QuarterBoundary.cs`), then billing (0), city (100), nation (200), deposition (300),
  restock (400) (`Core/Pipeline/SystemRegistry.cs:174-178`; handler attributes in `Economy/*` and
  `Recruitment/*`).
- **Observable difference:** when a nation is deposed at a quarter boundary, the original resets its
  relations in `[-5..-1]` to 0 *and then* thaws the remaining negatives (`-6` becomes `-5`/`-3`,
  `-7` bonus becomes `-4`, etc.). The remake thaws first and then `Deposition.ResetRelations` clears
  every value that thaw just moved into `[-5..-1]` (`Economy/Deposition.cs`,
  `Economy/AiDepositionHandler.cs:78`), so those cooldowns end at 0 instead of surviving at `-5..-1`.
- **Follow-up:** give `QuarterlyThawSystem` an explicit order after `economy.ai-deposition` (and, to
  match the original draw position, after restock is acceptable since restock touches no relations; in
  the original `RefreshMercenaries` runs after `EndSeason`, so thaw is before restock). Add a test with
  a deposed nation at relation `-6`.

### D2. AI seat still acts in the remake when its Unity is <= 0 — fixed in #2221

**Status:** fixed and merged in #2221. `AiTurn.Run` skips ordinary AI seats at Unity <= 0 after the modern barbarian branch (barbarian arrivals keep their own system). Pre-fix references below.

- **Original / OpenIC2:** `PlayComputerTurn` wraps the whole turn (diplomacy, economy, armies, fleets) in
  `if (Nation.Unity > 0)`, then always advances the seat
  (`OpenIC2/src/OpenIC2.Engine/Computer/Turns.cs:46-56`).
- **Remake:** `AiTurn.Run` skips only when `nation.Eliminated`
  (`src/IC2.Engine/Ai/AiTurn.cs:117`). `Eliminated` is set only when the last city is lost
  (`Cities/Capture/NationElimination.cs:100-114`); a nation can keep cities while Unity falls to or below
  0 (e.g. `-25` field-battle losses with no floor in `Game.Attacks.cs` / `InstantBattleResolver`, or
  capture `-15` without floor). Such a nation still runs a full AI turn in the remake.
- **Follow-up:** skip AI orders when `Unity <= 0` (keep the seat rotation), and test a multi-city AI
  nation with Unity 0.

### D3. Rebirth picks its capital only from the qualifying cities, not all cities it owns; derived city
count differs in a dead-but-not-eliminated state — capital fixed in #2222; live count chosen

**Status:** capital scan fixed and merged in #2222 (scans every owned city). The remake has no stored city-count field; its live derived count is authoritative (in the pre-existing-city case the original stored count would say 8 defectors while the remake derives 9 owned cities). This is recorded as the chosen faithful representation on #2214; pre-fix references below.

- **Original / OpenIC2:** `ReviveNation` sets `Cities = 0`, transfers every city with matching allegiance
  and loyalty `< 40`, then scans **all 334 cities** for those now owned by the nation and picks the
  strongest as capital (`OpenIC2/src/OpenIC2.Engine/Game.Cities.cs:158-191`). Its stored `Cities` field
  ends as the number of defected cities, not pre-existing ones.
- **Remake:** `Rebirth.Run` scans only `qualifyingIds` for the new capital
  (`src/IC2.Engine/Economy/Rebirth.cs:233-252`) and city counts are derived from live ownership. For a
  nation that is dead by Unity (`<= 0`) but still owns other cities (same reachable state as D2), the
  original can choose a pre-existing city as capital and counts only the defectors; the remake chooses
  among the defectors and counts all owned cities.
- **Follow-up:** iterate all owned cities for the capital choice; decide explicitly how `classical-faithful`
  represents the original's stored-city-count inconsistency in this state.

### D4. Weekly supply/morale rule clamps morale on every branch, not only when decaying/regenerating — fixed in #2220

**Status:** fixed and merged in #2220. `SupplyMoraleRule.ApplyToMorale` now writes only on the original decay/regain branches and leaves dead-band and at/above-ceiling values untouched. Pre-fix references below.

- **Original / OpenIC2:** `Game.SupplyArmy` (`OpenIC2/src/OpenIC2.Engine/Game.Week.cs:68-83`):
  - `fed < 10`: `morale = max(51, morale - 2)` and moves `-1`;
  - `fed > 15 && morale < 70`: `morale += 1`;
  - dead band `10..15` (and `fed > 15` with morale `>= 70`): **morale is not written at all**.
- **Remake:** `SupplyMoraleRule.ApplyToMorale` computes a value and then always applies
  `Math.Clamp(unclamped, MoraleFloor, MoraleCeiling)` (`src/IC2.Engine/Economy/SupplyMoraleRule.cs:109`).
  Its own remark calls this a deliberate guard ("the clamp belongs here rather than at each caller",
  `:80-84`); it still changes the original's result for morale outside `[51,70]`, so either record it as
  a deliberate difference or make the write branch-local as the original does.
- **Observable difference:** an army with morale above 70 (which the tactical battle's computer-side
  `+3` produces and persists — `Battle/Tactical/TacticalCopyIn.cs:82`, documented as unclamped) or
  below 51 (imported save / hand-built state) is pulled into `[51,70]` at the next weekly tick even
  when the original would leave it untouched. E.g. morale 72, well supplied: original stays 72;
  remake sets 70. Morale 72, `fed < 10`: both end at 70; but morale 50, dead band: original stays 50,
  remake raises to 51.
- **Follow-up:** choose between the deliberate guard and the original's branch-local write; if faithful
  requires the latter, clamp only inside the branches and add tests for morale 72 with `fed > 15`,
  `fed` in 10..15, and `fed < 10`, and for morale 50 in the dead band.

### D5. Fleet-building port selection omits the original's launched-fleet collision fault and differs on the human path

- **Original / OpenIC2:** `FindShipyard` (`OpenIC2/src/OpenIC2.Engine/Dialogs/Works.cs:183-199`) picks the
  coastal city nearest the capital (excluding closed seas `x > 247 || (x > 213 && y > 98)` and requiring
  an adjacent live-map sea cell), and marks city `c` busy (distance 2000) when **any** own fleet has
  `Fleet.Condition == c`, regardless of countdown — i.e. a *launched* fleet whose condition percentage
  equals the city index also blocks that city (explicitly noted as an original fault, and the ledger
  marks `0x4496E0` matched, check `build`). `BuildNewFleet` also refuses only when `FleetCount == 99`
  (`Works.cs:147`).
- **Remake:**
  - AI `AiFaithfulEconomy.ChoosePort` checks only `f.IsUnderConstruction && f.BuildCityId == city.Id`
    (`src/IC2.Engine/Ai/AiFaithfulEconomy.cs:631-650`), so launched fleets with condition `c` no longer
    block city `c`.
  - AI `IsPort` (`Ai/OriginalFleetPort.cs`) excludes the eastern zone by the **city** coordinate and
    probes adjacent live-map codes; OpenIC2 applies `IsClosedSea` to the **adjacent cell** inside
    `FindNear` (`Game.Units.cs:146-158`) as well as to the city.
  - Human `BuildFleetDialogModel`/`CoastalCity.FleetBuildCity` use terrain adjacency only
    (`CoastalCity.IsCoastal`), with no closed-sea exclusion and no launched-condition test; the
    original's `BuildNewFleet` uses the same `FindShipyard` for humans.
  - `OrderFleetCommandHandler` itself enforces no fleet-table capacity; the 99 cap exists only in the
    dialog model (`godot/UI/Dialogs/StrategyDialogModels.cs:123,238`). CLI/API can create the 100th fleet.
- **Follow-up:** reproduce the `Condition == cityIndex` busy rule in the faithful selector, share one
  faithful shipyard selector between AI and human, apply closed-sea on the candidate sea cell, and
  enforce the 99 cap in the command (or document why not).

### D6. Regular-unit auto-naming differs from the matched original functions

Two different original rules are both collapsed into `ArmyNaming`'s one-past-highest scan
(`src/IC2.Engine/Armies/ArmyNaming.cs:108-185`):

- **Mobilisation, original `0x44A218` (`Game.NameUnit`, ledger matched `recruits`):**
  `OpenIC2/src/OpenIC2.Engine/Dialogs/Recruits.cs:245-265` builds the set of leading numbers of existing
  regular same-type units across the nation's **armies only** (slot 0 always checked, stops at the
  first zero-troop slot after slot 0; the bytes already in the new unit's own slot count too), then
  takes the **smallest unused integer 1..99**. The remake scans armies **and city garrisons**, parses
  full names by regex, and takes **one past the highest**. Consequences: with only "2nd Lancers"
  present the original names the next unit "1st Lancers" while the remake names it "3rd Lancers"; a
  garrison entry or a renamed unit affects the remake but not the original; a stale name in the target
  slot can consume a number in the original and cannot in the remake.
- **Unit split, original `0x4444CC` (`SplitDialog.Accept`, OpenIC2 `Dialogs/Units.cs`):** counts the
  nation's live regular units of that type in the army/other armies and names the new half
  `(count + 1) + label + "  Battalion"`, so duplicate names can occur (documented in `m3.md` faults).
  The remake calls `ArmyNaming.NextSplitUnitName` (regex one-past-highest) and never reproduces the
  count-based duplicate-name fault.
- **Follow-up:** split the two paths into two functions matching each original routine's scan and
  numbering. Note: the remake's comment for mobilisation cites a save pair showing "2nd Lancers" →
  "3rd Lancers"; that conflicts with OpenIC2's matched `0x44A218`. Re-check that save pair (e.g. whether
  another army or slot held "1st") before deciding which evidence wins.

### D7. Captured capitals keep the old owner's map marker in the original; the remake/export recomputes it

- **Original / OpenIC2:** `DrawCity` returns early whenever the city is any nation's capital
  (`OpenIC2/src/OpenIC2.Engine/Game.Cities.cs:246-250`). `CaptureCity` calls `DrawCity(c)` after taking a
  city (`Game.Attacks.cs:79-110`); a captured capital therefore keeps the **old owner's** marker
  (`20 + oldOwner + 16*4`). `CityOfNationNextTo` and several checks read that live map code, not
  `City.Owner` (`Game.Cities.cs:29-43`), so they treat a captured capital as still belonging to its old
  owner. This affects e.g. fleet storm-wear coast halving (`Game.Week.cs` `SupplyFleet`), disband/
  scuttle/repair city adjacency, "fleet docked at its own city" checks, and supply-provider detection.
- **Remake:** map markers are derived from current state; the original-save exporter writes
  `20 + city.Owner + 16 * variant` with variant 4 for any city named as a capital
  (`src/IC2.Engine/Import/OriginalSaveExporter.cs:178-180`), i.e. the **new owner's** capital sign,
  which the original's save would not hold for a captured capital. State predicates such as
  `IsNearFriendlyCoast` (`Naval/FleetTickSystem.cs`), `HostileArmyAdjacent` and commands use
  `CityState.Owner` rather than the marker. (A city that is *not* a capital is redrawn by the original
  on capture and again on population change, so the divergence is specific to captured capitals and
  other stale markers.)
- **Follow-up:** decide whether `classical-faithful` round-trip must preserve stale capital markers
  (exporter can write the original's old-owner sign when the city's `Owner != Allegiance`/was captured
  while still a capital pointer by another nation), and audit each `CityOfNationNextTo` caller against
  the model-owner check. At minimum document the export difference.

### D8. Generic AI disembark chooses the opposite corner of the 3×3 and ignores live-map markers

- **Original / OpenIC2:** `Disembark` re-resolves the landing cell for a computer nation with
  `FindNear(x,y,land:true)` (`OpenIC2/src/OpenIC2.Engine/Game.Moves.cs:239`,
  `Game.Units.cs:146-158`): expanding squares, `dx` outer / `dy` inner, **last** match wins (south-east
  when open), coordinates clamped to the map, and "land" is the **live map code in 2..11** — a cell
  holding a city/army/fleet marker is not land. This applies even when explicit x,y were passed.
- **Remake:** `DisembarkArmyCommandHandler` with no coordinates calls `LandingTile.FirstAdjacentLandTile`
  (`src/IC2.Engine/Naval/LandingTile.cs:36-52`), which scans `dy` outer / `dx` inner and returns the
  **first** match (north-west when open). Both the automatic and explicit paths validate with
  `IsPassableForArmy` / `IsPassableForFleet`, which test terrain passability only and ignore city/army/
  fleet marker occupancy (an explicit landing on an occupied city/army tile is accepted where the
  original's map-code test rejects it). Note the Classical-Faithful fleet AI's `OriginalFleetMove`
  passes an already-resolved `ClassicalFleetNavigation.LandingTarget` (which matches the last-cell,
  live-code scan), and `DisembarkArmyCommandHandler` accepts explicit coordinates without re-resolving
  — so the main classical fleet path is close, but the handler and any other caller (barbarians,
  direct commands) differ.
- **Follow-up:** make the AI auto branch use the last-cell live-code scan; for AI explicit landings
  resolve around the target as the original does; add live-map occupancy to the passability check used
  by landing.

### D9. "Besieged / hostile army adjacent" reads the relation matrix in the opposite direction — fixed in #2227

**Status:** fixed and merged in #2227. `HostileArmyAdjacent.IsThreatened` now reads `Relations.Get(army.Nation, city.Owner)` as original `IsBesieged` does; Rebel keeps the opposite direction. Pre-fix references below.

- **Original / OpenIC2:** `IsBesieged` (`OpenIC2/src/OpenIC2.Engine/Game.Cities.cs:6-21`) tests
  `Relations[armyOwner][cityOwner] == War`. (`Rebel` at line 80 tests the opposite direction:
  `Relations[cityOwner][armyOwner]`.)
- **Remake:** `HostileArmyAdjacent.IsThreatened` tests `Relations.Get(city.Owner, army.Nation)`
  (`src/IC2.Engine/Economy/HostileArmyAdjacent.cs:45`), the `Rebel` direction, for both quarterly
  growth/supply and weekly city supply. Normally the matrix is symmetric, so this only shows after a
  rebirth leaves it one-sided (`Economy/Rebirth.cs` deliberately preserves the original's directional
  reset in faithful mode). Then a city can be "besieged" for the remake (owner's row = War) but not in
  the original (reborn attacker's row = 0), or vice versa.
- **Follow-up:** use `Relations[army.Nation][city.Owner]` in the besieged predicate (keep `Rebel` as
  is), add a test with an asymmetric post-rebirth matrix.

### D10. Post-battle peace and AI deposition do not follow the original's random-draw discipline

- **Original / OpenIC2:**
  - `MakePeace` (`OpenIC2/src/OpenIC2.Engine/Game.Attacks.cs:278-336`) reseeds the generator to
    `winner + loser` and **always** draws `Random(loser.TaxBase / 4)`, even when the honourable
    (no-reparations) branch is taken. The same reseed+draw happens when the post-battle peace dialog
    opens (`Battles/AfterBattle.cs`, `PeaceOfferDialog`).
  - `EndNationSeason` draws `Random(9)` for **every** non-human nation with Unity > 0 before testing
    whether it is in debt (`Game.Season.cs:104-107`).
- **Remake:**
  - `PeaceTreatySystem.Apply` draws reparations only in the sues branch when `share > 0`
    (`src/IC2.Engine/Diplomacy/PeaceTreatySystem.cs:146-180`), and the code's own remarks at lines
    224-230 record that the reseed and unconditional draw are not reproduced.
  - `AiDepositionHandler` rolls `NextChance(1, 9)` only after `Deposition.InDebt` passes
    (`src/IC2.Engine/Economy/AiDepositionHandler.cs:51-57`), so non-debtor nations consume no draw.
- **Impact:** given the remake's per-system SplitMix streams this is primarily *draw/stream parity*
  (probability of each debtor being deposed is unchanged in the remake's independent-stream model), but
  it means `classical-faithful` cannot replay the original's sequence of random consumption, and the
  per-event reseed that changes every later original roll is absent. Report as a known limit or
  reproduce the draw positions per the original if seed-level replay is ever a goal.

### D11. Quarterly wealth/tax-base rebuild is deferred to the end of the city loop

- **Original / OpenIC2:** `EndSeason` zeroes wealth/tax base then, inside the per-city loop, credits the
  current owner immediately (`Add32(Owner()+Wealth, pop*3000)`; `Add16(Owner()+TaxBase, tribute*4)` —
  `OpenIC2/src/OpenIC2.Engine/Game.Season.cs:28-33,71-90`). If a rebellion/rebirth moves a city later
  in the loop, the city that quarter's growth still credits the owner at the moment it is processed.
- **Remake:** `QuarterlyCityEconomySystem` runs growth, loyalty, rebellion/rebirth for every city, then
  calls `NationTaxBaseRebuild.Rebuild` once at the end (`src/IC2.Engine/Economy/QuarterlyCityEconomySystem.cs:105-177`).
  Its own remarks (lines 38-56, 172-176) already label this a named divergence.
- **Observable difference:** any quarter with a mid-loop ownership change (rebellion, rebirth) leaves
  different wealth/tax base between the two shapes. The comment explains why a naive per-city fix was
  reverted; this audit confirms the discrepancy against OpenIC2's matched code and keeps it open as a
  known divergence.

### D12. Foreign-city tribute above 10,000 prints the raw tribute instead of the computed talent tribute — fixed in #2228

**Status:** fixed and merged in #2228; a zero `MaxPopulationThousands` falls back to the raw tribute rather than dividing by zero. Pre-fix references below.

- **Original / OpenIC2:** `ShowCity` computes `number = Number((short)CityTribute(c))` (i.e.
  `tribute * population / maxPopulation`) and, for a foreign city whose **raw** tribute is `>= 10001`,
  prints that computed number (`OpenIC2/src/OpenIC2.Engine/Windows/Information.cs:94-106`).
- **Remake:** `InformationPanelModel.City` prints `city.Tribute` (raw) when
  `InformationWords.Tribute` returns empty (`godot/UI/InformationPanelModel.cs:167-170`;
  `godot/UI/InformationWords.cs:167-187`, whose empty return is at `:189`).
- **Follow-up:** print `CityTaxContribution.Compute(city)` in that branch.

### D13. Text/format differences in the information window (modern UI, not just padding)

OpenIC2's matched `ShowNation`/`ShowCity`/`ShowArmy`/`ShowFleet`/`ShowMercenaries` texts
(`Windows/Information.cs`) differ from the remake's Godot models in more than layout:

- Original lines use the literal `Label -value` form (`Nation -Rome`, `Leader -…`, `Cities -25`,
  `Population -…`, relation rows `Name  -war`, `Army of Rome`, `Moves -3`, `Supply -142 tons  (x%)`,
  `No. of units-4`, `Regulars cost-…`, `Fleet of …`, `Sea-calm`); the remake uses `Label: value`
  (`NationStatusModel.cs:121-133`, `InformationPanelModel.cs`) and drops the `City -` prefix on the city
  line, the two-space dash in relation rows, and the original's fixed 10-column padding for Population /
  charge amounts.
- Foreign nation rows: original keeps `Mobilized -` / `Treasury -` as blank value rows;
  remake prints `Mobilized:` / `Treasury:` blank captions (same fields, different text).
- Mercenary list: original `Name    Type  <padded troops>Grade`; remake's listing adds "troops",
  quality captions and "/quarter" (`godot/UI/ContextPanel.cs:552-570`, `/quarter` at `:567`).
- Rename/other dialogs and end-of-turn warning texts were not compared here (see section 5).
- If `classical-faithful` is intended to include the information window text, these are concrete
  differences; if the Godot UI is an intentional modern reskin, record them as accepted differences
  instead.

### D14. Smaller verified deltas (lower reachability)

- **Tactical battle pause-setting copy omitted.** `Battle.Prepare` copies the opponent's
  `ShotPause`/`AttackPause` into the computer side's nation record when a battle opens (persisted in
  the SAV; `OpenIC2/src/OpenIC2.Engine/Battles/Battle.cs:121-131`). Remake's `TacticalCopyIn` explicitly
  leaves pauses to the caller/UI and stores them as template UI profile on export.
- **Capture removes 0-troop recruitment slots; defection does not.** OpenIC2 uses the same
  `RemoveRecruitsOf` for both (`Game.Cities.cs:116`, `Game.Attacks.cs:94`,
  `Game.Nations.cs:80-92`): only slots with `Troops > 0` are removed. Remake's forced capture calls
  `WithoutSlotsTargeting` which drops every matching slot regardless of troops
  (`Cities/Capture/CityCaptureResolver.cs:187,488-507`). Reachable only with a sparse imported save
  containing a 0-troop slot, which the remake's compacted model does not normally keep.
- **Human "250 BC" end check uses `<=` rather than `==`.** `Deposition.ShouldFallAtHumanTurnStart`
  (`Economy/Deposition.cs:150-156`) returns true for any year `<= 250`; original `StartHumanTurn` tests
  `Year == 250` (`Computer/Turns.cs`). Equal in normal play from 270 BC, differs on an imported save
  already below 250.
- **`JoinUnitsCommandHandler` merges into `indexes[0]`, not the lowest-index chosen unit.** OpenIC2's
  `UnitsDialog.Join` builds the chosen list in slot order and merges into `units[0]`, removing the rest
  (`Dialogs/Units.cs`). A command whose index list is unsorted picks a different surviving slot.
- **Split army from a fleet centre**: faithful split placement uses `SplitPlacement.ArmyCellFor`
  (embarked parent centred on the fleet, derived evidence) and `MobilizationArmyCreation` uses a
  `dx` outer / `dy` inner last-match scan; these match OpenIC2's `FreeCellNextTo`/`CreateArmy`
  documented behaviour, except OpenIC2 `CreateArmy` uses `CurrentNation` as the new army's owner
  (including from an AI path) while the remake always uses the army's nation. Equivalent in the
  normal AI/human contexts.

## 3. Deliberate / intended differences from OpenIC2 (not filed as faithful bugs unless desired)

1. **Modern rulesets / designed additions**: `improved` and campaign rulesets, data-driven formulas and
   thresholds, MCP/web/AI features; OpenIC2 is a literal port with optional `Fixes`.
2. **Random-number architecture**: remake uses per-system SplitMix64 streams derived from a persisted
   `RandomSeed` (`Core/Pipeline/TurnCoordinator.cs`, `Core/Rng/*`), whereas the original has one
   Delphi seed (not stored in SAV) and OpenIC2 replicates its exact draw order. Seed-for-seed replay
   against the original is not possible by design; D10 is the state-relevant corner of this.
3. **Model shape**: no dead army/fleet slots in the live model (survivors are swept/compacted per
   `flags.unitTableCompaction`), no raw map array mixing terrain and markers, no uninitialised bytes.
   Consequences: AI over-capacity embark refuses atomically instead of reproducing the original's
   unit loss and write into the city table (`OpenIC2 Game.Moves.cs:LeaveBehind` bug; remake
   `EmbarkArmyCommandHandler` and doc comment T224); disembarking/capture never writes marker codes into
   `CoveredTileCode`; the exporter omits dead slots and writes canonical zeros for leftover fields
   (e.g. newly ordered fleet record, export field mapping `OriginalSaveExportFieldMapping.cs`).
4. **Crash / UB guards**: siege by an army below attack strength 1 is refused (original `div by zero`);
   a besieger emptied by its own siege attrition fails instead of capturing an ownerless city;
   unordered `MakePeace` random reset is not done; `Random(0)`/negative-bound calls are guarded;
   unknown/invalid references throw typed errors rather than reading neighbouring memory.
5. **Overflow policy**: purse credits saturate at 32767 (`PurseAccounting.Credit`) instead of 16-bit wrap;
   `supply return to army/fleet/city`, army-provider resupply, and the 8-way adjacency `<=1` on attacks
   are documented design choices/additions (`docs/investigations/manual-restrictions-and-gui-evidence.md`,
   `Economy/Commands/BuySupplyCommandHandler.cs`, `ArmyTransferUnitAdmission.cs`).
6. **UI presentation**: Godot UI, information panel formatting/labels, menu structure, sprite/asset
   pipeline, window placement, "end turn" live re-check, browser/web layout, MCP tools; OpenIC2 supplies
   its own Avalonia windows built from original data files.
7. **Save export restrictions**: only shipped classical world/scenario/faithful, strategic state, no
   open battle/pending peace offer; UI profile from an explicit template; refuses original saves that
   exceed OpenIC2's capacity checks (OpenIC2 deliberately refuses >200 armies/100 fleets/40 news where
   original overflows memory too).

## 4. Areas inspected but not fully audited / evidence gaps

- **Movement walker**: spot-checked `Game.Moves.cs` (walk tail, supply-from-city, embark trim, disembark)
  against `MovementWalker`/`MoveArmyCommandHandler`/`ClassicalArmyNavigation`; the full lateral-step and
  AI march continuation code was not line-by-line compared. D8 is limited to the disembark handler.
- **Strategic AI**: `Computer/Turns.cs`, `Statecraft.cs`, `Armies.cs`, `Roads.cs` were compared
  selectively with `AiTurn`, `AiFaithfulEconomy`, `AiOwnDiplomacyRule`, `OriginalFleet*`. D1-D3, D5 and
  D10 were verified; the army-tree scoring/proposal code (`AiMilitaryPhase`, `AiArmyTargetTree`,
  `AiCapitalDefence`, `AiMercenaryHirePass`, `AiResupplyPass`) was not fully diffed against
  `Game.Attacks`/`Statecraft`/`Armies`.
- **Battles**: instant field/naval/siege formulas, casualties, promotions, peace gate and tactical copy-in
  /write-back headers were checked; the half-round tactical exchange (`General*`, `TacticalMovement`,
  `TacticalShooting`, `TacticalMelee`, `TacticalRout`) was not diffed against
  `OpenIC2/src/OpenIC2.Engine/Battles/Battle.cs`/`BattleComputer.cs` beyond spot checks. M4 recorded
  battles make OpenIC2 a strong oracle here; a dedicated diff is recommended.
- **Dialogs**: unit/army/fleet transfers, recruit/mobilize, mercenary hire, supply, tax, fortify,
  repair, build-fleet, politics *handlers* were sampled; supply dialog's provider-list bug
  (`TAFSupply_CityOrFleet` partial in ledger), **transfers edge cases** (army-to-army supply rebalance,
  split/join order, fleet-to-fleet OK without purse sweep), and **dialog refusal precedence/message
  order** were not exhaustively checked. Remake already implements several manual-measured deviations
  (e.g. partial fleet-transfer OK keeps over-cap purse) that are not obviously the same as OpenIC2's
  `FleetsDialog.Accept` (which copies the working arrays including any over-cap values and calls
  `PassOnSupplies`/`TakeGoods`) — worth a targeted pass.
- **Save import/export**: layout framing (`GameFiles.TransferGame` blocks/order, record counts, battle
  block, DAT loader) matches the exporter/importer's documented inventory; a byte-level round-trip
  comparison against OpenIC2's `GameFiles.LoadGame`/`SaveGame` (including dead slots, map markers
  D7, fleet record leftovers, `RouteY` sentinel `-1` vs canonical `0`, UI fields) was not run here.
- **Information window / dialog text**: D12/D13 only; the full set of original labels and refusal
  strings across all dialogs (OpenIC2 `Dialogs/*.cs` `Figures`/`Refuse`) was not exhaustively checked
  against Godot UI text.
- **News log**: templates were not diffed; OpenIC2 has exact punctuation/spacing (e.g. double spaces
  in capture lines, `sues … for peace and;`).
- **Original save quirks**: OpenIC2 `M2`/`M3` lists of original faults kept on purpose (relations thaw
  first-8-column double visit, deserting merc swap-skip, fleet lost in storm still moves computed,
  supply dialog fleet-line indexing, newly recruited line missing queue slot, mercenary hire cost
  gate, etc.) — I confirmed the remake implements or names several (thaw bug flag, mercenary gate,
  swap-skip) but did not verify every one against both code bases.

## 5. Prioritized follow-up list

1. **D1** ([#2219](https://github.com/diegoami/imperial_conquest_2/issues/2219)) — **fixed and merged** (order 350; deposition and same-quarter rebirth-thaw tests).
2. **D4** ([#2220](https://github.com/diegoami/imperial_conquest_2/issues/2220)) — **fixed and merged** (branch-local writes; out-of-range tests).
3. **D2** ([#2221](https://github.com/diegoami/imperial_conquest_2/issues/2221)) / **D3** ([#2222](https://github.com/diegoami/imperial_conquest_2/issues/2222)) — **fixed and merged** (Unity gate after barbarian branch; capital scans all owned cities, live derived count chosen).
4. **D5** ([#2223](https://github.com/diegoami/imperial_conquest_2/issues/2223)) — open: unify faithful shipyard selection (launched-condition collision fault, closed-sea on the
   sea cell), enforce the 99-fleet cap at command layer. Medium.
5. **D6** ([#2224](https://github.com/diegoami/imperial_conquest_2/issues/2224)) — open: split mobilization vs split-unit naming into two original-faithful functions; reconcile the
   conflicting save-pair evidence for "2nd Lancers → 3rd Lancers" against OpenIC2 `0x44A218`
   (smallest-unused). Small, visible names.
6. **D7** ([#2225](https://github.com/diegoami/imperial_conquest_2/issues/2225)) / **D8** ([#2226](https://github.com/diegoami/imperial_conquest_2/issues/2226)) — open; **D9** ([#2227](https://github.com/diegoami/imperial_conquest_2/issues/2227)) — **fixed and merged**. Map-marker faithfulness (captured capital stale marker and its consumers, export
   marker) and disembark AI scan/occupancy remain open. Medium/rare.
7. **D12** ([#2228](https://github.com/diegoami/imperial_conquest_2/issues/2228)) — **fixed and merged** (computed value, zero-denominator guard); **D13** remains a design question under #2214 (should faithful include the original
   information-window literals/padding/dash format?).
8. **D10/D11/D14** — open tracking notes under [#2214](https://github.com/diegoami/imperial_conquest_2/issues/2214): document or reproduce treaty reseed/unconditional draw and AI deposition draw
   discipline; keep the quarterly rebuild divergence documented (`#448`-class) unless a per-city fix is
   designed; pause-copy side effect, 0-troop slot removal, year `< 250`, unsorted join selection.
9. **Next audit passes** (new, focused): (a) full tactical half-round diff against OpenIC2 `Battle.cs`
   using M4-style recorded draws; (b) full AI army tree/order of `AiMilitaryPhase` vs OpenIC2
   `Computer/*`; (c) transfer/supply dialog edge cases vs OpenIC2 `Dialogs/Transfers.cs` and
   `Dialogs/Supply.cs`; (d) byte-level save round-trip vs `GameFiles.cs` including dead slots and
   sentinels; (e) news/dialog text corpus diff.

## Evidence limits of this note

- Only code and docs in the OpenIC2 checkout and the remake were read; no original game
  binary, saves, memory images, decompiler output or private paths were used or copied.
- Every "confirmed" item above was located on both sides by reading code; none was executed or compared
  by running either engine. Inputs that reach some items are rare (D3, D5 condition collision, D7
  captured capital, D9 asymmetric relations), and each suggested follow-up should add a targeted test.
- OpenIC2's "matched" is "matched on the inputs tried", as its own `CLAUDE.md` stresses; where the
  remake's research evidence disagrees (notably D6 mobilisation naming), the discrepancy is flagged for
  reconciliation rather than silently resolved.
