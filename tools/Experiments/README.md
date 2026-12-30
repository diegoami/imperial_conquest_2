# Experiments: run, verify and compare whole campaigns

[Computer battle options, original rules and historical replays](../../docs/strategy/computer-battles.md)

Headless, no server and no credentials (#2186). One campaign is one directory; a record is never overwritten.

```bash
dotnet build tools/Experiments -c Release --nologo -v q
```

```bash
dotnet run --project tools/Experiments -c Release --no-build -- run --out artifacts/experiments/production-270
```

```bash
dotnet run --project tools/Experiments -c Release --no-build -- verify artifacts/experiments/production-270
```

```bash
dotnet run --project tools/Experiments -c Release --no-build -- compare artifacts/experiments/production-270 artifacts/experiments/pass-270
```

- `run`: `--player production|pass|strategist`, `--scenario`, `--seat`, `--seed`, `--rounds` (default: Classical Faithful, Seleucid, seed 270, 480
  rounds, which is 270 to 250 BC). `production` lets the engine's AI play the seat too; `pass` ends every turn at once.
  `strategist` is the programmed player for any nation ([how it works and how well](../../docs/strategy/strategist.md)); `--trace <file>` writes its reasons, `--tune Name=value,...` changes its settings,
  which the record keeps.
- `batch.py <out> --seats rome,greece --seeds 281-286`: many strategist games at once, resumable, with a score. Use it to compare two versions on the same games.
- `adopt <dir> --out <dir> --player <name> --version <v>`: the same record from a campaign played through the MCP host, which is what
  `tools/McpPlay/play.py save` writes, or the pilot in `artifacts/mcp/t2184`.
- `verify`: checks the files and the input data, then plays the campaign again from the opening. Every round's row must be equal, and for
  an external seat every order's result and state hash. It stops at the first difference. `verify <dir> --alter <seq>` changes one order by 1
  to show that; it must fail.
- `compare`: a table, and what is not the same in every run. `--json <file>` writes it for a program.

Exit codes: 0 done, 1 the record does not hold, 2 usage, 3 the run failed (its record is kept, with the reason in `status`).

## The record

| File | Holds |
| --- | --- |
| `manifest.json` | Format version, player and its version and settings, setup, engine (commit, source hash, build fingerprint), hashes of the input data, result, timing, hashes of the other files |
| `rounds.jsonl` | One row a round: the seat's cities, peak, gains and losses, treasury, unity, forces, orders, opponents left, every nation's cities, state hash |
| `journal.jsonl` | External seats only: every order with its result and state hash, as the host wrote it |

A **round** is every nation once; a **nation turn** is one nation's move. They are counted separately. For the production AI a row is taken
when the round closes, for an external seat when its turn comes back, so round 0 of an external seat already holds the moves of the
nations before it. Orders of the production AI are counted, not listed: replaying the seed gives them again.

## Watch a verified replay

Use the [pinned v2 replay instructions](../../artifacts/experiments/strategist-v2/classical-evaluation.md#watch-the-recorded-macedonia-win)
for Macedonia 2002. That quick-battle record needs the historical engine to reproduce
the computer nations' orders. The commands export the HTML without switching branches.

Open the HTML in a browser. Use play/pause, the order buttons, the timeline, speed, and nation focus.
Circles mark towns, triangles mark armies, and diamonds mark fleets. With all nations selected, the map shows forces
of the recorded seat. A light ring shows towns that changed hands on this order. The map uses campaign coordinates on a grid.

The export is produced only after the external-seat journal passes every order and round comparison and the final result matches.
Each frame represents the state after one recorded order. Ending a turn can include several computer seats, so their effects appear
together. The last frame displays the verified hash. The HTML works offline.

`outcome` is scored from the engine's state, never by the player:

| Outcome | Means |
| --- | --- |
| `won` | The engine's own verdict names the seat, and it holds every city |
| `seat-lost` | The nation was conquered or its leader deposed; `seatLostInRound` says when. A production run goes on to show who prevails |
| `other-won`, `expired` | Another nation won; the last year came without a winner |
| `stalled` | Not over, and at least one whole round changed nothing of substance |
| `incomplete` | Not over: the cap, or the end of the orders |

## What to keep in mind when comparing

- The engine gives a computer seat and an external seat different rules (`controllerNote` in the manifest). The production baseline is a
  reference for an external player, not the same task. `compare` says when controllers differ.
- `engine.sourceHash` is the same in every checkout of the same sources. `fingerprint` is the hash of the built file and is not.
- Checkpoints: a production run has none, since a whole game takes about two minutes. A run through the host has the host's own.
- Programmed campaigns use one external seat and default to instant battles. Pass `--battles computer-generals` to `run` or `observe-strategist` to play eligible field battles with two original Computer generals. Use `run --player strategist --battles tactical` to give the Strategist's side to Focus on the board. Both campaign modes support `verify`, and `compare` identifies the recorded mode. [Computer general comparison](../../docs/strategy/tactical-campaign-comparison.md) · [Focus evaluation](../../artifacts/experiments/focus/README.md)
- Use `run --player strategist --battles human-seat-general` to delegate every human-seat attack and defence to the Computer general. Computer pairs use the instant resolver. The replay includes immediate peace decisions. See the [160-campaign comparison](../../docs/strategy/human-seat-general.md).

## Adding a player

Implement `IPlayer` in `Player.cs` and add it to `Players.All`. It gets the seat's reads and orders and gives orders for one turn; the runner ends
the turn, journals and scores.

## Benchmark tactical field battles

```bash
dotnet run --project tools/Experiments -c Release --no-build -- arena --out rendered/arena-baseline
```

The arena pairs separate generals through the production tactical driver and measures the paired
instant battle on the same initial armies. It writes one tactical and one instant record per case.
See the [fixed match-ups and seed sets](../../docs/strategy/tactical-arena.md).

Use `--attacker focus` or `--defender focus` for the experimental general.
The [Focus study](../../artifacts/experiments/focus/README.md) covers the held-out
arena and the 24 paired campaign openings. Use distinct batch output folders
for different battle modes.

## Focus v2

Select `--player strategist --battles focus-v2` for Strategist v3 with the live
tactical general. The original Focus stays available as `--battles tactical`. Either side in `arena` can select
`focus-v2`. For campaign-sized armies and human-seat rules, use
`field-study --general focus-v2 --split development --out rendered/field-v2.jsonl`
with a new file in an existing directory. The other selector is `focus`.
See [study results and reproduction](../../artifacts/experiments/focus-v2/README.md).

## Strategist v3

With `--battles focus-v2`, both `run` and `batch.py` select v3 for
`--player strategist`. Use `--player strategist-v2` for a control with the
same human-seat general. These external runs require Focus v2 with explicit `--player strategist-v3`.
The live observer defaults to `observe-strategist --player strategist-v3 --battles focus-v3`
with [separate odds and loss estimates](../../docs/strategy/focus-v3-campaigns.md).
Quick battles keep the v2 strategy. The [v3 comparison](../../docs/strategy/strategist-v3.md)
explains training, the development trials, the paired runs and replay checks.

## City-loss reserve diagnostic

Use `observe-strategist --player strategist-reserve --information player --battles focus-v3`
with the current automatic peace policy. Compare against `--player strategist` on
the same seat and seed. Both use Guard. Give each run fresh `--out`, `--trace`
and `--verify-orders` paths. The trace marks deferred orders with `city-loss reserve`.

The candidate sets aside part of the borrowing target when training regular units
during a war with an army already in the field. It estimates the share at risk
from the larger of the number of enemies and the last six turns' city losses,
up to three average cities and at most one quarter of the target. It leaves
the desktop defaults, army purses and mercenary budget unchanged.

The alternative `--player strategist-surplus` reduces the extra reserve by the
positive part of the reported quarterly balance. Even a large surplus cannot
raise the ordinary recruitment budget. This is a forecast at the start of
the recruitment batch. A subsequent city loss can still reduce that income.

Use `--player strategist-pressure` to apply the original extra reserve only
when debt reaches half the reported limit and either condition holds.

- A city was lost in the last six turns and the reported limit is below its
  highest value in the preceding six turns.
- The projected quarter runs a deficit and a single enemy holds at least twice
  as many cities as the Strategist.

The check runs before regular recruitment. The trace records the inputs and
whether the reserve applies. On recovery normal recruitment resumes immediately.
As with the other variants, peace and forming the first army are exempt.

The `strategist-defence` experiment (D) rechecks each otherwise affordable order
that `strategist-pressure` (C) would defer. It permits the order during net
expansion over six turns, or if a town within ten tiles of the recruiting town
has a stronger enemy than its strongest friendly field army within ten tiles.
Both armies and both towns must have access to the same landmass. Distance
is a proxy for reach, not a path or a prediction of training time. The trace
records the exception, local strengths or growth, price and order acceptance.

## Strategist v4 experiment

Use `run --player strategist-v4 --battles focus-v2` to record a human-seat
campaign or `observe-strategist --player strategist-v4` for the live observer
path. The latter also resolves battles between other nations tactically.
Use `--player strategist-conservative` with the live Focus v3 observer for the [army preservation study](../../docs/strategy/conservative-campaigns.md). V4 still defaults to Focus v2. See the [five-civilization comparison](../../docs/strategy/multi-civ.md)
for paired runs and replay checks.

Add `--verify-orders <new-file.jsonl>` to `observe-strategist` to check a
second observer in lockstep. Its Strategist seat submits only the recorded
commands. The tool checks the output lines, state hash and game-over flag
after every seat. A complete journal has a header, an entry per seat step
and a final verdict. A mismatch stops the run before that verdict.
