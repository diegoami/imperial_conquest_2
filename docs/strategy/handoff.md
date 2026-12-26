# Handoff: the AI programme (#2175)

For the next agent or session, whatever its tool. Written 2026-12-25. Read `AGENTS.md`, `CLAUDE.md` and `docs/cloud-mode.md` first; labels on GitHub are the live status.

[Winning campaign guide, public reports and OpenIC2 notes](README.md)

## Where it stands

| Issue | What | State |
| --- | --- | --- |
| #2184 to #2187 | Pilot, tools, experiments, a session's own conquest and its [guide](classical-seleucid.md) | Merged |
| #2188 | The [strategist](strategist.md), a programmed player for any nation, version 1 | Merged |
| #2206 | Version 2: smaller nations | Done with this handoff |
| #2189 | [All sixteen nations and the verified Macedonia replay](../../artifacts/experiments/strategist-v2/classical-evaluation.md) | Evaluation and replay complete |
| #2175 | [Live Strategist in observer mode](live-observer.md) | v0.15 |
| #2207 | Tactical arena and Focus | [Focus v3](../../artifacts/experiments/focus-v3/README.md), [Focus v2](../../artifacts/experiments/focus-v2/README.md), [Focus results](../../artifacts/experiments/focus/README.md), [Measured baseline](../../artifacts/experiments/tactical-arena-baseline/README.md), v0.16 |

Version 2 on ten seeds it had never seen: Ptolemaic 9 wins of 10, Seleucid 5, Carthage 3, Macedonia 3, Rome 2, Greece 0. The production AI won none of its measured games.

## Next, in this order

1. **Review the completed #2189 evaluation and replay.** Strategist v2 won 24 of 160 instant-battle attempts on seeds 2001–2010. The last ten nations added two Media wins. The replay viewer plays the recorded Macedonia seed 2002 orders. The commands to reproduce both are in the evaluation report.
2. **Version 3**, if the owner wants more wins. In `strategist.md`, "Weak points of version 2": strikes by sea first. Reserve new evaluation seeds in the issue before tuning (3001 to 3010 are free); develop on 270 to 299.
3. **Tactics**, #2207: [Strategist v3](strategist-v3.md) with [Focus v3](focus-v3-campaigns.md) is the [live default](live-observer.md). Human delegation still offers Focus v2. See the [conservative campaign comparison](conservative-campaigns.md). Reserve new evaluation seeds before any further tuning.

## How to work on the player

- Code: `src/IC2.Strategist/`. The policy uses `Seat.Reads` and `Seat.Order`, the same interface used by the experimental host.
- Compare on the same games, at least 24, with `batch.py`. Single games mean nothing: the same version gives 0 and 330 towns on two seeds. Differences under about 15 towns in the mean are noise.
- Most plausible ideas did not help. The lists of what was tried are in `strategist.md`; read them before trying one again.
- `--trace` says why the player did what it did. `lost:` lines name what a lost stack had done last and which enemies it could see; `acts:` counts what stacks spend their turns on. Every large gain came from reading traces, none from turning numbers.
- `--tune Name=value,...` tries a setting without a build. Freeze: commit, write the prediction, then play the reserved seeds once.
- A change to the engine must keep recorded games equal: `verify artifacts/experiments/production-270` and `seat-271-b1`.

## Traps

- Some tests fail only locally: three host tests when run as root, tests that need PowerShell, and those that need the private original files. CI has them all.
- `batch.py` copies the build under `tools/Experiments/bin/`, because the program finds the repository from its own location. Delete old copies.
- Whole records are 4 to 5 MB. Commit one or two exemplary ones and a table, not the batch.
- Never commit original-game files, tokens, token hashes or private paths. No PR goes in without green CI; milestone reviews are not run by the author (`docs/milestone-review.md`).

## Waiting for the owner, not for you

- The v0.14.0 release steps: #2143. [PR 2172](https://github.com/diegoami/imperial_conquest_2/pull/2172) (#2152) stays unmerged until v0.14.0 is tagged.
- #2100 (a strength preview from the engine) is deferred by the owner.
