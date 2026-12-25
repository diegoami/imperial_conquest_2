# T2184: a cloud session plays 20 Classical Faithful turns as Seleucid through MCP

Report for [#2184](https://github.com/diegoami/imperial_conquest_2/issues/2184), part of
[#2175](https://github.com/diegoami/imperial_conquest_2/issues/2175). Played 2026-12-23 by a Claude Code cloud session that made
the strategic decisions itself. The strategic diary is [diary.md](diary.md).

**This is a partial result against #2184:** sieges did not go through MCP (below). The report was reviewed after
the run and corrected on 2026-12-24; engine formulas cited here were read from the source then, not known in play.

**Rebased 2026-12-25 for #2219:** after the quarterly thaw order was corrected to match the original, the recorded
state hashes were re-simulated from the same journal on `main` at `f59ccbd5` — same 173 orders, 20 end turns,
149 accepted / 24 refused, 21 turn rows and every figure; 19 `commands.jsonl`, 22 `journal.jsonl` and 3
`turns.jsonl` state hashes changed (plus 19 `result.stateHash` values in `calls.jsonl`, the final hash and the
engine hash). The pre-rebase record remains in git history. Future engine corrections should write a new sibling
artifact directory rather than overwriting this one.

## Result

20 accepted Seleucid `end_turn` calls (turns 0 to 19), no terminal state, seat alive. Cities 61 → **71**
(8 by siege, 2 by defection), treasury 2,700 → 5,622, unity 653 → 891, forces 83,500 men in 2 armies →
95,388 in 5, with 35,200 → 77,500 in training. Ptolemaic 47 → 39 cities, Galatia 9 → 7. 13 sieges (8 taken, 5 failed),
7 field attacks (7 won). Both enemy-initiated field battles were lost. Two of my armies were destroyed: 25,363 (turn 9→10, Bithynia) and 30,000
(turn 19→20, Galatia), both by my own positioning mistakes.

**Is it on course to win?** Not yet. Total conquest needs 263 more cities before 250 BC, about 460 turns:
0.57 cities a turn. This run averaged 0.5.

## Setup

| | |
| --- | --- |
| Build | originally `main` at `016de3e`, engine hash `de1e3b2c…9289c`; rebased 2026-12-25 on `main` at `f59ccbd5`, engine hash `55cd984d…772ab` ([campaign.json](campaign.json)) |
| Campaign | `classical-mediterranean` (classical-faithful), seed 270, battles instant, `{"seleucid":"llm"}`, 15 computer seats, no turn timeout |
| Host | loopback, fresh data directory, `--no-clock` |
| Client | [`tools/McpPlay`](../../../tools/McpPlay/): a thin Streamable HTTP client to `/mcp`, with a terrain-aware move helper and a start-of-turn briefing built only from seat reads |
| Model | Claude Code cloud session; no other model and no provider API |

### One deviation: sieges used the seat HTTP API

**`attack` cannot besiege a city** ([#2190](https://github.com/diegoami/imperial_conquest_2/issues/2190)): it
answers `No army or fleet has the id '<city>'`. No other MCP tool carries `besiege-city`, so through MCP alone
no city can ever be taken. The 13 sieges went to `POST /api/campaigns/{id}/orders` with the same seat token:
the same order gateway and validation, marked `"via":"http"` in [commands.jsonl](commands.jsonl). Everything
else went through MCP. Admin was used only to create the campaign and to check recovery.
[#2190](https://github.com/diegoami/imperial_conquest_2/issues/2190) has since been fixed.

`goto.py` chose move tiles: the player named a unit and a destination, and the helper picked and submitted the
reachable tile. On turn 9 that tile took an army from seven tiles off the Bithynian army to two, and it was destroyed.

**Not met or not tested:** progress was not committed during play, so an interrupted session could not have resumed;
the diary was written after the run; `calls.jsonl` keeps hashes of read results, so what the player saw cannot be
checked from it; no disconnect or host restart happened.

## Verification

From a fresh checkout (no credential of the original run is needed):

```bash
dotnet build IC2.sln --nologo -v q
python3 tools/McpPlay/replay.py artifacts/mcp/t2184
```

- Fresh host, new tokens, 173 commands resubmitted from the opening: accepted, code and state hash match after
  every one; final `f2721aeb3046b46fc883ca1f0a54526f77bf5822492d184da37e54556b7749f7`. All 194 journal entries
  (reply lines and checkpoints included) and `turns.jsonl` match too.
- A record with fewer commands, journal entries or turn rows than `campaign.json` and each other say is rejected.
- The host's own recovery, with every checkpoint deleted (replay of the journal from zero): no issues.
- Negative test, `--alter 86` (one move shifted by a tile): `DIVERGED at seq 86 (turn 8, move)`.

`--stats <file>` regenerates [turns.jsonl](turns.jsonl). The state hashes also reproduce on builds whose engine
fingerprint differs from the recorded one (the script says so); reopening the original campaign folder in a host
needs the same fingerprint. The current hashes are those of the 2026-12-25 rebase (`f59ccbd5`), not the original
2026-12-23 recording (`016de3e`).

## Files

| File | Holds |
| --- | --- |
| `commands.jsonl` | The 173 journalled orders in order (149 accepted, 24 refused): verb, arguments, request id, code, state hash |
| `journal.jsonl` | The host's journal (194 entries, with event lines) |
| `turns.jsonl` | Opening and per-turn hash and statistics |
| `calls.jsonl` | Every client exchange: tool, arguments, bytes sent and received, latency, order results, hashes of reads |
| `campaign.json` | Scenario, seed, seats, engine hash, expected totals (no token hashes) |

## Measured friction (from `calls.jsonl`)

| Measure | Value |
| --- | --- |
| Exchanges during play | 453 (437 MCP tool calls, 13 HTTP orders, 2 resource reads, 1 initialize; `calls.jsonl` has one more, the `tools/list` measured afterwards) |
| Orders | 173 journalled, 24 refused (14%); plus 2 refused calls that never reached the journal |
| Sent / received | 63 KB / **5.55 MB** |
| Of which `list_cities` | 21 calls, **3.43 MB** (58 KB of data per answer, about 163 KB on the wire) |
| Tool results as data only | 1.91 MB: what a native client would read at the least |
| `tools/list` | 38.6 KB received, 41.6 K characters rendered |
| Latency seen by the client | 13.9 s in all; `end_turn` about 0.15 s each |
| Wall time, first to last call | 407 s, decisions included |

Byte counts cover message bodies only. **Context use was not measured:** the session's usage counter reported 0.
"40–70 thousand tokens reached the model" is an unsupported guess. 1.91 MB / 4, about 500 thousand tokens, is
only a bytes-per-token rule of thumb for a client that passes every result through.

Refusals by code: `recruitment.slot-not-ready` 6, `diplomacy.trade-cap-reached` 5,
`supply.city-owner-at-war` 3, `recruitment.duplicate-army-id` 3, `diplomacy.peace-refused` 2,
`recruitment.ineligible-town` 2, and one each of `supply.unknown-army`, `supply.city-not-within-range`,
`armies.not-adjacent`; outside the journal, `invalid_arguments` from `get_events` and `attack`.

## Friction ranked by impact

The first item is certain. The order of the rest is judgement from one run.

1. **Sieges are impossible through MCP** ([#2190](https://github.com/diegoami/imperial_conquest_2/issues/2190)).
2. **No city defence figure** (see [#2100](https://github.com/diegoami/imperial_conquest_2/issues/2100)).
   `check_attack` returns `defenderStrength: null` for cities. 5 of 13 sieges failed, each costing men. My fitted
   estimate (fortification × loyalty × 10) was the wrong shape: defence is a weighted **sum** of loyalty,
   fortification and population, with further modifiers
   ([SiegeStrength.cs](../../../src/IC2.Engine/Strength/SiegeStrength.cs)). On Aila it was 38% low (17,820 against 28,850).
3. **Strength cannot be judged before committing.** `check_attack` lists a target only once adjacent, often with
   few or no moves left to retreat. Men are a poor guide, because field strength is unit-type weight × troops ×
   army morale ([ArmyPower.cs](../../../src/IC2.Engine/Strength/ArmyPower.cs)): light infantry weighs 20, heavy
   infantry 100. My 60,000 recruits, all light infantry, showed 10,200 against 57,600 mixed troops' 15,444. No tool
   gives the weights or an enemy's reach.
4. **Recruit slots hide what matters.** No city, no ready threshold (16 appears only in a refusal). A slot
   mobilizes at the city that trained it, and joins an army only if that army stands there; otherwise the
   refusal says `duplicate-army-id`.
5. **Undocumented side effects.** `join-armies` leaves the army with 0 moves; a split army has 0 moves and
   morale back near 59.
6. **Read volume.** `list_cities` has a nation filter only and no "changed since". Each result is sent twice
   (text and structured), so the wire carries about three times the data.
7. **No route tool.** `move_unit` takes a tile reachable this turn. I wrote a shortest-path helper over the map
   resource; it routed one army toward an enemy, which then destroyed it.
8. **`get_events` repeats its rolling `news` log** whatever `since_seq` says, with pre-game history and no turn
   stamps. Its `events` are filtered by `since_seq` and numbered.
9. **Limits found by refusal**: three trade partners, recruiting only at the capital or towns of fortification
   75 or more. The first is not in `get_rules` facts.

## What worked

- Refusals are precise and change nothing; `request_id` made ordering safe.
- Order replies and `get_events` give both strengths after every battle, enough to learn the model from play.
- Deterministic replay held with no effort: every hash, first try.
- The host and tools were fast and never failed. No disconnect or restart happened, so resume behaviour was
  **not** exercised (that is #2185's).

## Next strategic hypothesis

Conquest speed is the number of armies that can each take a city every turn, without ever losing one.

1. Build field armies from heavy infantry and cavalry: the army has 20 unit places, and weight per place matters.
   Attacker and defender use the same field formula (a tie goes to the defender), so strike when the figures are
   better, not for the sake of striking first.
2. Use recruit armies only for sieges, each just big enough for its target, and keep them outside enemy reach.
3. Before each siege compute defence from the real formula, or get the engine to expose it (#2100).
4. Take neighbours of wavering cities first: both defections followed a siege next door.
5. Recruit early and everywhere eligible, since the treasury sat idle: light infantry for sieges, heavier types for field armies.
6. Target: at least 1 city a turn by turn 60. If that fails with this rule set, the pace is the thing to study.
