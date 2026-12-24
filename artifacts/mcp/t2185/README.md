# T2185: resumable MCP play and cheaper reads

Report for [#2185](https://github.com/diegoami/imperial_conquest_2/issues/2185), part of
[#2175](https://github.com/diegoami/imperial_conquest_2/issues/2175), measured on 2026-12-24 on the decisions recorded in
[#2184](../t2184/README.md). How to launch, play and resume: [tools/McpPlay](../../../tools/McpPlay/README.md).
The tools: [docs/mcp-tools.md](../../../docs/mcp-tools.md).

## What changed for a player

- **Resume.** `get_my_orders` says what the host recorded of an order or of this turn's orders. `attack` sent again with its key returns
  the first answer even when the battle removed its target; before, it answered `invalid_arguments`, as if nothing had happened.
  `play.py` launches, reopens, saves (without tokens) and restores; `mcp.py resume` prints where the seat stands and what became of
  unanswered orders.
- **Turn digest.** `get_turn_digest`: treasury, unity, cities that changed hands, battles, own forces that changed or are gone, relations,
  ready training slots, news. It is stored beside the checkpoint, so a restart does not lose it.
- **Cheaper reads.** `list_cities` takes `compact`, `near` with `within`, and `changed_since_seq`; `plan_moves` takes `compact`;
  `get_nation` can leave out the mercenaries; `get_events` can leave out the rolling news and no longer requires `since_seq`.
- **What could not be seen.** A city's `defenceStrength` (`check_attack`, `get_city`, compact rows); every army's `fieldStrength` and
  `siegeStrength` at any distance; each training slot's city, threshold, whether it is ready, and the army it would join.

No game rule and no engine file changed. Unchanged calls keep their answers, with fields added.

## Before and after

`bench.py` gives the 173 recorded orders again in a fresh host, with every read between them, and stops unless each order gets the recorded
seq, result and state hash. *Before* is the recorded calls on `main` at `510b758`; *after* replaces only the reads.

| | Before | After | Change |
| --- | --- | --- | --- |
| Calls | 452 | 452 | 0 |
| Bytes received | 5,585,338 | 1,436,963 | −74% |
| Tool results as data only | 2,019,689 | 593,564 | −71% |
| `list_cities`, 21 calls | 3,427,733 | 104,611 | −97% |
| `plan_moves`, 52 calls | 702,338 | 139,364 | −80% |
| `get_nation`, 23 calls | 365,261 | 145,639 | −60% |
| `get_events` → `get_turn_digest`, 22 calls | 155,013 | 49,782 | −68% |
| Time in calls, one run each | 34.0 s | 34.0 s | none |

- At each of the 21 briefings the city table kept from the changed rows equalled the whole list, supply left out.
- **Time did not improve.** `plan_moves` takes 58% of it (about 0.38 s a call, the host tries every tile) and `end_turn` 22%.
  The pilot's own machine measured 13.9 s for these calls; compare only the two columns here.
- A client that changes nothing now receives 5,680,049 bytes, 1.7% more: strengths in `list_armies`, slot facts in `get_nation`, two more
  tools in `tools/list` (38.6 → 45.3 KB).
- One recorded call is left out both ways: an attack on a city that the pilot's host refused and that #2190 has since made work.

Data: [before.json](before.json), [after.json](after.json), [unchanged-client.json](unchanged-client.json). To repeat it, with *before* built
from a checkout of `510b758`:

```bash
python3 tools/McpPlay/bench.py artifacts/mcp/t2184 --reads recorded --server <that checkout>/src/IC2.Server/bin/Debug/net10.0/IC2.Server.dll
```

```bash
python3 tools/McpPlay/bench.py artifacts/mcp/t2184 --reads compact
```

## Demonstrated against the real host

`python3 tools/McpPlay/smoke.py` (39 s here) starts its own host and checks:

| Case | Result |
| --- | --- |
| Client disconnects before reading the answer | same key sent again: one journal entry, the first answer |
| Host killed (SIGKILL) after it executed `end_turn`, answer never read | `resume` reports it executed; sent again, no second turn ends |
| Order sent while the host is down | `resume` reports it not executed; sent again it executes once |
| Host killed at a turn boundary | status, digest, cities, armies and orders identical after `play.py up` |
| Record saved, restored in a new directory with new tokens | same position; play goes on |
| Refused orders | code given, nothing changed |
| A seat that really falls (its only city taken by the other seat) | `await_turn` says `fallen`, orders `seat_fallen`, the digest shows the loss |
| A game played to its last year | `await_turn` says `game_over`, orders `game_over`, reads and old keys still answer |

The host tests replay the pilot's 13 sieges and 7 field battles: each time both strengths shown before the attack were the ones the engine
then reported. A toy siege covers the case where the besieger is the population's own nation.

## Limits

- `changed_since_seq` does not count supply, because supply changed in up to 334 cities a turn. Kept rows show old supply.
- The host puts the siege figure together from the engine's public parts; the engine still has no preview of its own, and fleets still show
  null ([#2100](https://github.com/diegoami/imperial_conquest_2/issues/2100), deferred by the owner). A change to the engine's siege
  rule must be made in `SiegeDefence.cs` too; the tests above fail otherwise.
- `get_events` holds nothing from before the last checkpoint after a restart, and now says so (`heldAfterSeq`).
- Context use in a model's session was not measured, only bytes.
- Not changed: how a session waits for its turn (#2152, [PR #2172](https://github.com/diegoami/imperial_conquest_2/pull/2172), held for v0.14.0),
  a route tool, enemy reach, and undocumented side effects such as `join-armies` leaving no moves.
