# T2184: a cloud session plays 20 Classical Faithful turns as Seleucid through MCP

Report for [#2184](https://github.com/diegoami/imperial_conquest_2/issues/2184), part of
[#2175](https://github.com/diegoami/imperial_conquest_2/issues/2175). Played 2026-12-23 by a Claude Code cloud session that made
every decision itself. The strategic diary is [diary.md](diary.md).

## Result

20 accepted Seleucid `end_turn` calls (turns 0 to 19), no terminal state, seat alive. Cities 61 → **71**
(8 by siege, 2 by defection), treasury 2,700 → 5,622, unity 653 → 891, forces 83,500 men in 2 armies →
95,388 in 5, plus 77,500 in training. Ptolemaic 47 → 39 cities, Galatia 9 → 7. 13 sieges (8 taken, 5 failed),
7 field attacks (7 won). Two of my armies were destroyed: 25,363 (turn 9→10, Bithynia) and 30,000
(turn 19→20, Galatia), both by my own positioning mistakes.

**Is it on course to win?** Not yet. Total conquest needs 263 more cities before 250 BC, about 460 turns:
0.57 cities a turn. This run averaged 0.5.

## Setup

| | |
| --- | --- |
| Build | `main` at `016de3e`, `IC2.Server` unmodified, engine hash `de1e3b2c…9289c` ([campaign.json](campaign.json)) |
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

## Verification

From a fresh checkout (no credential of the original run is needed):

```bash
dotnet build IC2.sln --nologo -v q
python3 tools/McpPlay/replay.py artifacts/mcp/t2184
```

- Fresh host, new tokens, 173 commands resubmitted from the opening: accepted, code and state hash match after
  every one; final `831ecd0696673529d3b92bdad2e4c49ce55de46591feb25b9a008deedff5b24f`.
- The host's own recovery, with every checkpoint deleted (replay of the journal from zero): no issues.
- Negative test, `--alter 86` (one move shifted by a tile): `DIVERGED at seq 86 (turn 8, move)`.

`--stats <file>` regenerates [turns.jsonl](turns.jsonl). The replay needs the same engine build.

## Files

| File | Holds |
| --- | --- |
| `commands.jsonl` | The 173 journalled orders in order (149 accepted, 24 refused): verb, arguments, request id, code, state hash |
| `journal.jsonl` | The host's journal (194 entries, with event lines) |
| `turns.jsonl` | Opening and per-turn hash and statistics |
| `calls.jsonl` | Every client exchange: tool, arguments, bytes sent and received, latency, order results, hashes of reads |
| `campaign.json` | Scenario, seed, seats, engine hash (no token hashes) |

## Measured friction (from `calls.jsonl`)

| Measure | Value |
| --- | --- |
| Exchanges during play | 453 (450 tool calls, 2 resource reads, 1 initialize; `calls.jsonl` has one more, the `tools/list` measured afterwards) |
| Orders | 173 journalled, 24 refused (14%); plus 2 refused calls that never reached the journal |
| Sent / received | 63 KB / **5.55 MB** |
| Of which `list_cities` | 21 calls, **3.43 MB** (58 KB of data per answer, about 163 KB on the wire) |
| Tool results as data only | 1.91 MB: what a native client would read at the least |
| `tools/list` | 41.6 KB |
| Server time | 13.9 s in all; slowest tool `end_turn` (about 0.15 s each) |
| Wall time, first to last call | 407 s, decisions included |

**Context use is an estimate, not a measurement.** The session's usage counter reported 0. The client kept
large results in files and printed summaries; what reached the model from the game is roughly 40–70 thousand
tokens. Passing every result through a native client would have been about 500 thousand (1.91 MB / 4).

Refusals by code: `recruitment.slot-not-ready` 6, `diplomacy.trade-cap-reached` 5,
`supply.city-owner-at-war` 3, `recruitment.duplicate-army-id` 3, `diplomacy.peace-refused` 2,
`recruitment.ineligible-town` 2, and one each of `supply.unknown-army`, `supply.city-not-within-range`,
`armies.not-adjacent`; outside the journal, `invalid_arguments` from `get_events` and `attack`.

## Friction ranked by impact

1. **Sieges are impossible through MCP** ([#2190](https://github.com/diegoami/imperial_conquest_2/issues/2190)).
2. **No city defence figure** (see [#2100](https://github.com/diegoami/imperial_conquest_2/issues/2100)). `check_attack` returns `defenderStrength: null` for cities. 5 of 13 sieges failed,
   each costing men. My fitted estimate (fortification × loyalty × ~10) was 35% low on Aila (18k against 28,850).
3. **Strength cannot be judged before committing.** `check_attack` lists a target only once adjacent, when the
   moves to retreat are spent. Men are a poor guide: fresh recruits (quality 4) gave 60,000 men a strength of
   10,200 against 57,600 men's 15,444. No tool shows an enemy's reach.
4. **Recruit slots hide what matters.** No city, no ready threshold (16 appears only in a refusal). A slot
   mobilizes at the city that trained it, and joins an army only if that army stands there; otherwise the
   refusal says `duplicate-army-id`.
5. **Undocumented side effects.** `join-armies` leaves the army with 0 moves; a split army has 0 moves and
   morale back near 59.
6. **Read volume.** `list_cities` has a nation filter only and no "changed since". Each result is sent twice
   (text and structured), so the wire carries about three times the data.
7. **No route tool.** `move_unit` takes a tile reachable this turn. I wrote a shortest-path helper over the map
   resource; it routed one army toward an enemy, which then destroyed it.
8. **`get_events` repeats the whole news log** whatever `since_seq` says, with pre-game history and no turn
   stamps. What happened to me on the others' turns has to be picked out of it and the events.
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

1. Use one veteran army (quality 6–8) per front to kill field armies, always as the attacker.
2. Use recruit armies only for sieges, each just big enough for its target, and keep them outside enemy reach.
3. Before each siege estimate defence with population in it, from the recorded battles; skip any margin under 1.3.
4. Take neighbours of wavering cities first: both defections followed a siege next door.
5. Recruit light infantry early and everywhere eligible (15,000 for 150 talents); the treasury was idle.
6. Target: at least 1 city a turn by turn 60. If that fails with this rule set, the pace is the thing to study.
