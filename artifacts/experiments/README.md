# Recorded campaigns

Records of whole campaigns, written, verified and compared by [tools/Experiments](../../tools/Experiments/README.md)
([#2186](https://github.com/diegoami/imperial_conquest_2/issues/2186), part of
[#2175](https://github.com/diegoami/imperial_conquest_2/issues/2175)). All are Classical Faithful, Seleucid scored, instant battles.

## The production baseline (2026-12-24)

**The production AI does not win.** In four whole games, 270 to 250 BC, no nation got near the 334 cities; the best was 106.

| Run | Player | Seed | Outcome | Rounds | Nation turns | Cities start/peak/end | Gained | Lost | Opponents left | ms a round |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| production-270 | production | 270 | expired | 480 | 6082 | 62/106/106 | 73 | 29 | 10 | 219 |
| production-271 | production | 271 | expired | 480 | 5329 | 62/85/85 | 34 | 11 | 8 | 324 |
| production-272 | production | 272 | expired | 480 | 6320 | 62/100/100 | 54 | 16 | 9 | 282 |
| production-273 | production | 273 | expired | 480 | 5795 | 62/96/96 | 52 | 18 | 9 | 287 |
| pass-270 | nobody plays | 270 | seat-lost, round 38 | 38 | 608 | 61/61/42 | 0 | 19 | 15 | 344 |
| pilot-t2184 | the #2184 session | 270 | incomplete | 20 | 320 | 61/71/71 | 10 | 0 | 15 | |

- Seleucid ends first in all four games, and grows late: 67 to 83 cities in round 240, 85 to 106 at the end.
- After 20 rounds of seed 270: the pilot 71 cities, the production AI 69, nobody 57. The pilot's seat has the external seat's rules, so
  this is a reference and not a contest.
- A seat that only ends its turns is overthrown by its army in round 38, for its unpopularity, while it still holds 42 cities.
- **Throughput** on this four-core container: a whole game alone took 105 s (219 ms a round, 17 ms a nation turn, slowest round 0.75 s).
  Three at once, with a fourth short run beside them, took 135 to 156 s each, so about 75 games an hour. The pilot's row has no time, because
  the clock ran on a replay.

Cities at the end (highest in brackets), for every nation:

| Nation | Start | 270 | 271 | 272 | 273 |
| --- | --- | --- | --- | --- | --- |
| seleucid | 62 | 106 (106) | 85 (85) | 100 (100) | 96 (96) |
| greece | 21 | 28 (28) | 55 (68) | 50 (50) | 54 (54) |
| carthage | 34 | 38 (42) | 40 (42) | 42 (47) | 55 (56) |
| ptolemaic | 46 | 34 (48) | 47 (55) | 46 (47) | 42 (46) |
| rome | 25 | 37 (57) | 49 (54) | 36 (48) | 0 (35) |
| celtiberia | 19 | 22 (23) | 14 (30) | 19 (27) | 21 (31) |
| macedonia | 16 | 25 (37) | 0 (27) | 11 (33) | 25 (30) |
| thracia | 12 | 4 (16) | 20 (22) | 20 (20) | 17 (17) |
| media | 14 | 14 (14) | 8 (14) | 4 (14) | 5 (15) |
| bithynia | 13 | 0 (21) | 0 (13) | 6 (17) | 11 (18) |
| armenia | 10 | 0 (10) | 16 (16) | 0 (14) | 0 (10) |
| gaul | 28 | 16 (28) | 0 (28) | 0 (28) | 0 (29) |
| dacia | 8 | 10 (10) | 0 (8) | 0 (8) | 0 (8) |
| numidia | 8 | 0 (8) | 0 (9) | 0 (9) | 8 (8) |
| galatia | 9 | 0 (9) | 0 (9) | 0 (9) | 0 (9) |
| illyria | 9 | 0 (9) | 0 (9) | 0 (9) | 0 (11) |

Four seeds are enough for a baseline, not for a ranking of nations.

## The session's scored attempts (#2187)

Played by a session through the seat's MCP interface, with `tools/McpPlay/commander.py` carrying out its directives. The strategy, the lessons and the reasons for each
result are in [`docs/strategy/classical-seleucid.md`](../../docs/strategy/classical-seleucid.md). `directives.json` in each `a` run lists the directives and the round each change took effect; the `b` runs
use `docs/strategy/classical-seleucid.json` unchanged.

| Run | Seed | Outcome | Cities start/peak/end | Gained | Lost | Opponents left | Refused orders |
| --- | --- | --- | --- | --- | --- | --- | --- |
| seat-270-a1 | 270 | seat-lost, round 119 | 61/138/114 | 104 | 51 | 8 | 110 of 1666 |
| seat-270-a2 | 270 | seat-lost, round 42 | 61/77/65 | 26 | 22 | 13 | 4 of 347 |
| seat-270-a3 | 270 | seat-lost, round 63 | 61/95/68 | 54 | 47 | 13 | 9 of 789 |
| seat-270-a4 | 270 | **won, round 419** | 61/334/334 | 312 | 39 | 0 | 576 of 7668 |
| seat-271-b1 | 271 | **won, round 385** | 62/334/334 | 344 | 72 | 0 | 434 of 6077 |
| seat-272-b1 | 272 | expired | 61/325/325 | 304 | 40 | 1 | 630 of 8820 |
| seat-273-b1 | 273 | seat-lost, round 432 | 62/291/270 | 285 | 77 | 2 | 1009 of 8492 |

All seven were replayed from the opening in a fresh clone and are equal. A4 is the only one with orders given by hand (request ids `hand-...`). Seed 270 was also used for practice games; 271 to 273 were not.

## The strategist, version 2 (#2206)

- [Strategist v2 evaluation](strategist-v2/classical-evaluation.md): all sixteen nations on seeds 2001 to 2010, with one line per game in `strategist-v2/evaluation.jsonl`. `development.jsonl` and `development-before-strikes.jsonl`: the same 30 development games with and without strikes.
- `strategist-macedonia-2002`: a whole win from sixteen towns, with its trace. Results: [strategist.md](../../docs/strategy/strategist.md).

## The strategist, version 1 (#2188)

A programmed player for any nation, frozen and then scored on ten seeds nobody had played: [results and explanation](../../docs/strategy/strategist.md).

- `strategist-v1/evaluation.jsonl`: all forty games on seeds 1001 to 1010, one line each with outcome, towns over time and final state hash. `control.jsonl`: the production AI on the same seeds. `survey-271.jsonl`: the other
  twelve nations once. `development.jsonl`: the last development games. The journals of all games would be 200 MB; the player is deterministic, so `run` with the seat and seed of a line makes its record again.
- `strategist-ptolemaic-1007` and `strategist-seleucid-1002`: two whole wins, each with its `trace.log`. They need the player of commit `2a46d23` to be played again; `verify` works with any version. Both were played a second time from a fresh clone, with equal rounds and final state. All eleven wins were verified by replay.

## Verified (#2186)

A clean copy of the sources in another directory, built fresh and without any credential, replayed all six records: every round equal, and
every order of the pilot and of `pass-270`. The pilot with one order altered (`--alter 86`) diverged at seq 86. Repeat it with:

```bash
dotnet build tools/Experiments -c Release --nologo -v q
```

```bash
dotnet run --project tools/Experiments -c Release --no-build -- verify artifacts/experiments/production-270
```

The commit in the manifests is on the task's branch, which was squashed into `main`; `engine.sourceHash` identifies the engine. When the
engine changes, a record stays valid evidence for its own source hash but may no longer replay.

Seeds 270 to 273 are used here, so they are development seeds. #2187 must reserve others for evaluation before it tunes anything.
