# McpPlay: play one seat of a local host, and come back to it

A thin client for a cloud session that holds one seat. It forwards calls and gives facts; it decides nothing. Python standard library
only. Written for #2184, made resumable in #2185.

```bash
dotnet build IC2.sln --nologo -v q
```

```bash
python3 tools/McpPlay/play.py new /tmp/ic2-play --seat seleucid
```

```bash
source /tmp/ic2-play/env.sh && python3 tools/McpPlay/mcp.py resume
```

`new` starts the host on loopback (port 5173 unless `--port`), creates the campaign (`classical-mediterranean`, seed 270, instant
battles, no turn timeout, unless you say otherwise), and leaves tokens and settings in the play directory, which must be outside any
git checkout. A native MCP client can use the same seat: the URL is `$IC2_MCP_URL`, the bearer token is in `$IC2_SEAT_TOKEN_FILE`.

## A turn

```bash
python3 tools/McpPlay/brief.py
python3 tools/McpPlay/mcp.py call check_attack '{"attacker_id":"army-4"}'
python3 tools/McpPlay/mcp.py call attack '{"attacker_id":"army-4","target_id":"aradus","request_id":"t01-01"}'
python3 tools/McpPlay/mcp.py call end_turn '{"request_id":"t01-end"}'
python3 tools/McpPlay/play.py save /tmp/ic2-play artifacts/mcp/<run>
```

`save` writes the record without any token. Commit and push it after each turn: that is what survives the container.

## Coming back

| What happened | Do |
| --- | --- |
| The client stopped, the host runs | `source <play dir>/env.sh`, then `mcp.py resume` |
| The host stopped | `play.py up <play dir>`, then `mcp.py resume` |
| The container is gone | `play.py restore <run dir> <new play dir>`, then `mcp.py resume` |
| A call ended with exit code 3 (`NO ANSWER`) | `play.py status` or `up`, then `mcp.py resume` |

`resume` only reads. It prints every order that was sent and never answered with what the host knows of it (executed once, and how; or
not executed), then whose turn it is, the orders already given this turn, and the digest since the last turn. If an order was not
executed and you still want it, send the same call with the same `request_id`.

Why an order has its effect once: `mcp.py` writes the order and its `request_id` to the log before it sends it, and after a broken
connection it sends the same key again, for up to `IC2_MCP_RETRY_SECONDS` (20). The host answers a key it has executed from its journal,
also after a restart. An order whose `request_id` this log already used for something else is not sent. Without a `request_id` the client
makes one up.

## Files

- `play.py`: `new`, `up`, `down`, `status`, `save`, `restore`.
- `mcp.py`: `call`, `run` (JSON lines on stdin), `resume`, `read`, `list`; `--fmt` prints compact lists.
- `brief.py`: the start-of-turn reads. It keeps the city table and asks only for what changed.
- `goto.py <unit> <x> <y> <request_id>`: one `move_unit` along a shortest path. **It ignores enemies**; in #2184 that cost an army.
- `commander.py <directives.json> [--turns <n>]`: plays turns by the directives a session wrote: which nations to break, what to recruit, when to
  cross the sea, and phases that change them. It uses the seat's own reads and orders only, prints one line a turn, and keeps each change of directives
  with its turn in the play directory. The strategy is the player's, not the tool's: the one that won is
  [`docs/strategy/classical-seleucid.json`](../../docs/strategy/classical-seleucid.json), explained in
  [`classical-seleucid.md`](../../docs/strategy/classical-seleucid.md). Orders by hand between two runs are fine.
- `replay.py <run dir> [--alter <seq>] [--stats <file>]`: replay and verify a recorded run from the opening. It needs the
  `commands.jsonl` and `turns.jsonl` of #2184, which `save` does not write. For a saved record use [tools/Experiments](../Experiments/README.md): `adopt`, then `verify`.
- `bench.py <run dir> --reads recorded|compact [--server <dll>]`: calls, bytes and time of a run's decisions with the old and the new reads.
- `smoke.py`: launch, disconnect, ambiguous answer, restart, restore, refused orders, a fallen seat and a finished game against a real
  host, in under a minute:

```bash
python3 tools/McpPlay/smoke.py
```

## Limits

- One external seat per play directory, no turn timeout, loopback only.
- `restore` replays the whole journal. A record from another engine build is accepted only if every state hash still matches.
- The play directory holds the admin and seat tokens in plain text (mode 0600).
