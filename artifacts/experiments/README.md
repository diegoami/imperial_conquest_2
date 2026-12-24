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

## Verified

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
