# Handoff: the AI programme (#2175)

For the next agent or session, whatever its tool. Written 2026-12-25. Read `AGENTS.md`, `CLAUDE.md` and `docs/cloud-mode.md` first; labels on GitHub are the live status.

## Where it stands

| Issue | What | State |
| --- | --- | --- |
| #2184 to #2187 | Pilot, tools, experiments, a session's own conquest and its [guide](classical-seleucid.md) | Merged |
| #2188 | The [strategist](strategist.md), a programmed player for any nation, version 1 | Merged |
| #2206 | Version 2: smaller nations | Done with this handoff |
| **#2189** | **All 16 nations with the frozen player, and a win that can be watched** | **Next** |
| #2207 | Tactics on the battle board, a separate track | Not started |

Version 2 on ten seeds it had never seen: Ptolemaic 9 wins of 10, Seleucid 5, Carthage 3, Macedonia 3, Rome 2, Greece 0. The production AI won none of its measured games.

## Next, in this order

1. **Finish the table of #2189.** Ten nations are missing for version 2. The player must not change before this is done, because these seeds are its evaluation:

   ```bash
   dotnet build tools/Experiments -c Release --nologo -v q
   ```

   ```bash
   python3 tools/Experiments/batch.py /tmp/ic2-eval-v2 --seats gaul,celtiberia,media,bithynia,thracia,armenia,galatia,illyria,dacia,numidia --seeds 2001-2010
   ```

   About half an hour to an hour on four cores; run it again to go on after a stop. Verify every win (`verify <folder>`). Add one line a game to `artifacts/experiments/strategist-v2/evaluation.jsonl` in the format that is there, and update the
   table in `strategist.md`. Prediction already written there: 0 to 1 win for each.
2. **Show a win** (second half of #2189). Best candidate: `artifacts/experiments/strategist-macedonia-2002`, sixteen towns to 334. Look at the observer and spectator code first (`docs/observer-recordings.md`). A new game with the built-in AI is a different game: the
   recorded orders must be replayed and the final hash must match. No video upload.
3. **Version 3**, if the owner wants more wins. In `strategist.md`, "Weak points of version 2": strikes by sea first. Reserve new evaluation seeds in the issue before tuning (3001 to 3010 are free); develop on 270 to 299.
4. **Tactics**, #2207: build the arena and measure before anything else.

## How to work on the player

- Code: `tools/Experiments/Strategist/`. It may use only `Seat.Reads` and `Seat.Order`, which is what an MCP seat can do.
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
