# MCP track screenshots

From T320, the server-hosted diagnostic page. Taken on 2026-12-19 from a local host (the built `IC2.Server`) in headless Chrome at 1400 by 1100.

The campaign is `italy-500bc` with seed 9. A person holds Rome and plays it in the seat console. Two `IC2.Server bot` players hold `etruria` and `samnites` with `tests/fixtures/mcp/tax-every-turn.jsonl`. The computer holds every other seat.

| File | Shows |
| --- | --- |
| `t320-seats-taking-turns.png` | The campaign view while seats take turns: the turn banner, the seats table with state, since when and last action, and the action feed with computer seats played |
| `t320-seat-console.png` | The seat console for Rome: its status, an offer waiting for an answer, the order form with the answer to an accepted `end turn`, and the armies view |

# T322, first attempt with real sessions

`t322-attempt/` holds the journal and `replay.txt` of the first run with real Claude Code sessions, on 2026-12-20. The owner stopped it after Rome's first turn and decided that model play ships in v0.14.0 as experimental (D13).

The campaign is `italy-500bc` with seed 2026 and 600 seconds per model turn, battles resolving at once, created from the diagnostic page. The owner holds Rome in the page's seat console. Two Claude Code sessions hold `etruria` and `samnites`, each registered in its own folder with its seat token over HTTP and briefed by the file that `docs/mcp-server.md` gives. The computer holds every other seat.

| File | Holds |
| --- | --- |
| `t322-attempt/journal.jsonl` | Seven entries: the campaign start; Samnites' first turn passed by the clock, because its session was registered after its ten minutes had run; the checkpoint; Rome's `set-tax 20`; an `end` refused because the console sent the arguments box with it; Rome's `end`; the checkpoint |
| `t322-attempt/replay.txt` | The three accepted submissions: `end`, `set-tax 20`, `end` |

What the sessions did, from their own transcripts, which are not stored here because they hold local paths: Etruria made 12 tool calls in about eight minutes, 9 of them `await_turn` and 3 `get_status`, and then stopped calling anything; its turn began five minutes later. Samnites was still waiting after 33 calls, 25 of them `await_turn`. Neither model played a turn.

Four defects of the diagnostic page came out of the attempt and are fixed: the scenario list did not load after the token was pasted (#2145), the seat tokens never showed (#2147), the error banner never cleared (#2149), and End turn sent the arguments box (#2151). A fifth finding is open: a session does not keep waiting for its turn (#2152).

The journal holds no key, token or personal path: seat tokens are kept as hashes, and the request ids are `auto-pass:0:samnites` and three console ids.

# T2184, one cloud session alone

`t2184/` holds 20 Classical Faithful turns as Seleucid played through the tools, with the report, the diary and the replay record: see [t2184/README.md](t2184/README.md).
