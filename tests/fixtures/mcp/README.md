# MCP scripts

JSON-lines scripts for the scripted seat player, `IC2.Server bot --script <file>`. One object per line: `turn` and `orders`. A script is data only: the player is an MCP client and never touches the engine.

- `turn` is the calendar's `turnIndex` as `get_status` reports it. That is the round: on `example-tiny-duel` both seats act in round 0, then in round 1, and so on. `"*"` means every turn.
- `orders` is a list of `{"tool": ..., "arguments": {}}`. The player calls each through the tools, then calls `end_turn`.
- The player adds `request_id` where a script leaves it out: `<turn>:<index>` for an order and `<turn>:end` for the turn's end.
- Between orders the player pauses a quarter of a second, and it stays under the host''s rate limit.
- A line with `"turn": "battle"` holds the seat''s board orders for an open battle. Each time its side is to move, the player gives orders from that list up to the next `battle_order` with action `end`, then waits for its next move; when the list is used up, it only ends its half-rounds. A turn line''s orders are given one at a time, so an `attack` that opens a battle does not lose the orders after it.
- A script with nothing for the turn the seat has reached stops the player, whoever's turn it is; that is not an error. A round a script leaves out therefore ends it. To pass a round without orders, give the round an empty `orders` list: the player only ends the turn.

## Scripts

| Script | Seat and scenario | What it plays |
| --- | --- | --- |
| `duel-north.jsonl` | `north-realm` on `example-tiny-duel` | Rounds 0 to 4: a tax change and a move on round 0, then moves between (0,2) and (1,2), and another tax change on round 3 |
| `duel-south.jsonl` | `south-realm` on `example-tiny-duel` | Rounds 0 to 4: the mirror image, between (4,2) and (3,2) |
| `tax-every-turn.jsonl` | any seat | `set_tax` 20 on every turn |
| `sparse.jsonl` | any seat that starts | Round 0, then nothing until round 7 |
| `many-orders.jsonl` | any seat that starts | Eight tax changes in round 0 |
| `battle-north.jsonl` | `north-realm` on `example-tiny-duel`, with `battles: "tactical"` | Round 0: walks `north-army-1` next to the southern army and attacks, which opens a board; then the board orders of the attacker: ends placement, closes to column 0 row 8, and attacks unit 20 until the battle is over |
| `battle-south.jsonl` | `south-realm`, same campaign | Round 0: a tax change; then the board orders of the defender: ends placement, closes to column 0 row 9, and attacks unit 0 until the battle is over |

## CLI success-script lines reused

The engine line each tool call produces, and where the CLI script has the same line:

| Engine line | Tool call | CLI line |
| --- | --- | --- |
| `set-tax 20` | `set_tax` with `rate` 20 | `tests/fixtures/cli/success.txt` line 75 |
| `end` | `end_turn` | `tests/fixtures/cli/success.txt` line 13 |
| `move north-army-1 1 2`, `move north-army-1 0 2`, `move south-army-1 3 2`, `move south-army-1 4 2`, `move north-army-1 3 2` | `move_unit` | none; see below |
| `attack-army north-army-1 south-army-1` | `attack` | `tests/fixtures/cli/tactical-battle.txt` line 2 |
| `battle end`, `battle move 0 0 4`, `battle move 0 0 8`, `battle move 20 0 9`, `battle attack 0 20`, `battle attack 20 0` | `battle_order` | none: the CLI script moves other units to other cells, on `toy-3city` |
| `set-tax 21` to `set-tax 28` | `set_tax` in `many-orders.jsonl` | none; the script needs many orders, not a tax the CLI scripts use |

The moves are new lines. `tests/fixtures/cli/demo.txt` line 4 moves the same army, `north-army-1`, but to (4,2): a tile of the 8 by 6 `toy-3city` world, and on the 5 by 5 `example-tiny-duel` world the tile the south army starts on. The coordinates here are the two tiles each army can move between without meeting the other army.

Per script:

| Script | Round | Engine lines |
| --- | --- | --- |
| `duel-north.jsonl` | 0 | `set-tax 20`, `move north-army-1 1 2`, `end` |
| | 1 | `move north-army-1 0 2`, `end` |
| | 2 | `move north-army-1 1 2`, `end` |
| | 3 | `set-tax 20`, `end` |
| | 4 | `move north-army-1 0 2`, `end` |
| `duel-south.jsonl` | 0 | `set-tax 20`, `move south-army-1 3 2`, `end` |
| | 1 | `move south-army-1 4 2`, `end` |
| | 2 | `move south-army-1 3 2`, `end` |
| | 3 | `set-tax 20`, `end` |
| | 4 | `move south-army-1 4 2`, `end` |
| `tax-every-turn.jsonl` | every | `set-tax 20`, `end` |
| `sparse.jsonl` | 0 | `set-tax 20`, `end` |
| `many-orders.jsonl` | 0 | `set-tax 21` to `set-tax 28`, `end` |
| `battle-north.jsonl` | 0 | `move north-army-1 3 2`, `attack-army north-army-1 south-army-1`, `end` |
| | battle | `battle end`, `battle move 0 0 4`, `battle end`, `battle move 0 0 8`, `battle end`, then `battle attack 0 20`, `battle end` while the board is open |
| `battle-south.jsonl` | 0 | `set-tax 20`, `end` |
| | battle | `battle end`, `battle move 20 0 9`, `battle end`, then `battle attack 20 0`, `battle end` while the board is open |
