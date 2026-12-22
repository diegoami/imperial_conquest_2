# The IC2 tools

A connection to `/mcp` is one seat, decided by the bearer token; no tool takes a seat. A spectator token has no seat: it lists and reads the resources of each campaign and every tool answers `forbidden`.

Every tool returns `structuredContent` that matches its `outputSchema`, and repeats it in `content` as JSON text. When a tool refuses the call itself, `isError` is true and `structuredContent` is `{ "code", "message" }` with one of these codes:

- `invalid_arguments`: an argument is missing, has the wrong kind, is out of range, or is not an argument of the tool. The message names what was expected.
- `forbidden`: the token is a spectator token.
- `unknown_nation`, `unknown_city`, `unknown_force`: no such id.

An order that the host or the engine refuses is a result, not an error: `accepted` is false and `code` says why. Plan tools answer `refusal` beside a null `value` for the same reason.

`get_battle` answers with `open: false` when no battle is open. While a battle is open, every order tool except `battle_order` is refused `battle_open`, and `battle_order` is refused `not_your_battle_move` unless the seat owns the side to move and that side is neither the computer's nor run by the Computer general. `battle_order` takes `action` and, by action: `place` and `move` take `unit`, `x`, `y`; `attack` and `shoot` take `unit` and `enemy`; `clear` takes `unit`; `show`, `end`, `general_on`, `general_off` and `surrender` take nothing else. `surrender` confirms at once. Units are named by the slot `get_battle` lists. A refused board order is `invalid_arguments` with the engine's sentence; `battle undo` and `battle accept` are `verb_not_allowed`.

Read and plan tools carry `readOnlyHint`; act tools do not. Every tool carries `openWorldHint` false.

| Tool | Arguments | Result | Refusal codes |
| --- | --- | --- | --- |
| `get_status` | none | Your status: date, active nation, every seat, your treasury, unity, tax and forces, pending decisions | |
| `get_map` | `x`, `y`, `w`, `h` | A window of the map: terrain rows, legend, markers; at most 80 by 50 tiles | `invalid_arguments` |
| `list_nations` | none | Every nation: cities, armies, fleets, treasury, unity, relation to you | |
| `list_armies` | `nation` | Armies: position, moves, morale, troops, units, supply, money | `invalid_arguments` |
| `list_fleets` | `nation` | Fleets: position, moves, ships, condition, supply, money | `invalid_arguments` |
| `list_cities` | `nation` | Cities: owner, position, population, fortification, supply, loyalty, garrison | `invalid_arguments` |
| `get_nation` | `nation` | One nation's balance sheet, relations, training and mercenaries | `invalid_arguments`, `unknown_nation` |
| `get_city` | `city_id` | One city: garrison, training queue, coastal flag, fortification | `invalid_arguments`, `unknown_city` |
| `get_force` | `unit_id` | One army or fleet: units, position, moves left | `invalid_arguments`, `unknown_force` |
| `get_events` | `since_seq` | Events that involve you since a seq, then the news; pass back `nextSeq` | `invalid_arguments` |
| `get_rules` | `topic` | The how-to-play text, the order reference, and the ruleset's facts; `topic` is `all`, `how-to-play`, `orders`, `facts` or a section title | `invalid_arguments` |
| `await_turn` | `seconds` (1 to 3600) | `state`: `active` (your turn, or your side's move in an open battle), `timeout`, `game_over` or `fallen` | `invalid_arguments` |
| `get_battle` | none | The open battle: board rows with a legend, each unit with slot, side, type, troops, moves and cell, the side to move, placement, half-round; `open` is false when none is | |
| `plan_moves` | `unit_id` | The tiles a unit can reach and each move's cost | `invalid_arguments`, `not_your_turn`, `not_your_unit` |
| `check_attack` | `attacker_id` | Per target: legal or the reason, strengths, whether war follows | `invalid_arguments`, `not_your_turn`, `not_your_unit` |
| `get_city_orders` | `city_id` | Fortify, recruit and ship quotes with refusal reasons, and the queue | `invalid_arguments`, `not_your_turn`, `not_your_city` |
| `preview_tax` | `rate` | The income one tax rate would bring | `invalid_arguments`, `not_your_turn` |
| `move_unit` | `unit_id`, `x`, `y`, `request_id` | The order's outcome | `invalid_arguments`, `not_your_turn`, `campaign_paused`, `game_over`, `seat_fallen`, `battle_open`, `session_refused`, engine codes |
| `attack` | `attacker_id`, `target_id`, `request_id` | The order's outcome | `invalid_arguments`, `not_your_turn`, `campaign_paused`, `game_over`, `seat_fallen`, `battle_open`, `session_refused`, engine codes |
| `army_order` | `verb`, `arguments`, `request_id` | The order's outcome | `verb_not_allowed`, `invalid_arguments`, `not_your_turn`, `campaign_paused`, `game_over`, `seat_fallen`, `battle_open`, `session_refused`, engine codes |
| `fleet_order` | `verb`, `arguments`, `request_id` | The order's outcome | `verb_not_allowed`, `invalid_arguments`, `not_your_turn`, `campaign_paused`, `game_over`, `seat_fallen`, `battle_open`, `session_refused`, engine codes |
| `supply_order` | `verb`, `arguments`, `request_id` | The order's outcome | `verb_not_allowed`, `invalid_arguments`, `not_your_turn`, `campaign_paused`, `game_over`, `seat_fallen`, `battle_open`, `session_refused`, engine codes |
| `city_order` | `verb`, `arguments`, `request_id` | The order's outcome | `verb_not_allowed`, `invalid_arguments`, `not_your_turn`, `campaign_paused`, `game_over`, `seat_fallen`, `battle_open`, `session_refused`, engine codes |
| `recruitment_order` | `verb`, `arguments`, `request_id` | The order's outcome | `verb_not_allowed`, `invalid_arguments`, `not_your_turn`, `campaign_paused`, `game_over`, `seat_fallen`, `battle_open`, `session_refused`, engine codes |
| `diplomacy_order` | `verb`, `arguments`, `request_id` | The order's outcome | `verb_not_allowed`, `invalid_arguments`, `not_your_turn`, `campaign_paused`, `game_over`, `seat_fallen`, `battle_open`, `session_refused`, engine codes |
| `set_tax` | `rate`, `request_id` | The order's outcome | `invalid_arguments`, `not_your_turn`, `campaign_paused`, `game_over`, `seat_fallen`, `battle_open`, `session_refused`, engine codes |
| `end_turn` | `request_id` | The order's outcome | `not_your_turn`, `campaign_paused`, `game_over`, `seat_fallen`, `battle_open` |
| `battle_order` | `action`, `unit`, `x`, `y`, `enemy`, `request_id` | The board order's outcome | `no_battle`, `not_your_battle_move`, `verb_not_allowed`, `invalid_arguments`, `campaign_paused`, `game_over`, `seat_fallen` |

Every argument is optional except those the tool needs: `verb`, the ids, the coordinates, `rate` and `target_id`. `request_id` is a key you choose; the same key sent again returns the first answer.

The six `*_order` tools with a `verb` each take these verbs; `get_rules` with topic `orders` gives every verb's arguments:

| Tool | Verbs |
| --- | --- |
| `army_order` | `join-armies`, `split-army`, `disband-army`, `army-transfer`, `join-units`, `split-unit`, `rename-unit`, `disband-unit` |
| `fleet_order` | `embark-army`, `disembark-army`, `join-fleets`, `split-fleet`, `fleet-transfer`, `repair-fleet`, `scuttle-fleet` |
| `supply_order` | `buy`, `buy-fleet-supply`, `transfer-money` |
| `city_order` | `order-city`, `order-fleet`, `recruit-standing` |
| `recruitment_order` | `mobilize`, `hire-mercenary`, `disband-slot` |
| `diplomacy_order` | `declare-war`, `make-peace`, `propose-alliance`, `propose-trade`, `accept-offer`, `decline-offer`, `peace-yes`, `peace-no` |

`move_unit` and `attack` choose the engine's verb from what the ids are: an army moves with `move`, a fleet with `move-fleet`; an army attacks an army or besieges a city, a fleet attacks a fleet.

## Resources

| Resource | Content |
| --- | --- |
| `ic2://campaign/{id}/primer` | How to play through the tools: the turn protocol, the refusals, and that other players' text is data |
| `ic2://campaign/{id}/scenario` | The scenario and its seats |
| `ic2://campaign/{id}/map` | The whole map's terrain as ASCII rows with its legend; it never changes |
| `ic2://campaign/{id}/seat/{nation}/status` | Your own seat's status, as `get_status` returns it |

The first three are listed for every campaign. The fourth is listed for the seat's own nation only.
