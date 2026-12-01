# The evidence-processing pipeline: `/process-evidence`

A second pipeline, separate from the build pipeline in [build-process.md](build-process.md). That one turns a settled design into code; this one turns new play evidence (saves, recordings, session notes) and the results of experiments on the original game into settled design — the step that has to happen *before* the task catalogue can be trusted. It runs as a Claude Code skill (`.claude/skills/process-evidence/SKILL.md`), invoked as `/process-evidence [path or description]`. This document is the source of truth for the skill's content, the same relationship [build-process.md Appendix C](https://github.com/diegoami/imperial_conquest_2/blob/archive/desktop-2026-10-20/docs/build-process.md#appendix-c-the-run-task-skill) has to `/run-task`: the skill is a local, git-ignored install, reinstalled verbatim from the fenced block below if it is ever missing.

## What triggers it

New files in the **unprocessed** side of the original game directory's evidence folders — the ones with a `-processed/` sibling (`saves/`, `recordings/`, `screenshots/`) — plus new or updated files under `notes/`, where the user writes free-text session notes correlating a save pair with what happened between them (see `notes/2_rome_s.txt` for the shape: a save pair, an optional recording filename, a list of observed events). A note file is the usual trigger, since it tells a save-diff *what to look for*.

**A recording needs no note.** This paragraph used to end *"raw saves or recordings with no note are lower priority and can wait until one is written"* — which was wrong, and expensively so: three recordings sat unannotated for a week and were nearly left out of the evidence releases on the grounds that nothing mapped them, when in fact four reports cite them. A recording plus the saves either side plus **rough timestamps** is a complete input, handled by [`/parse-recording`](recording-analysis.md). Writing notes by hand is the most expensive part of producing evidence and the first thing skipped, so the pipeline no longer depends on it.

**A research report this repository has not evaluated.** Reports are also written and corrected in the research repository's own sessions, for example when its findings intake promotes a draft from the bot repository, and nothing here sees that happen. A report counts as **evaluated** once an issue or PR in this repository carries, in its body or a conversation comment, the line `Evaluated: <file name> @ <commit>`. The commit is the 7-character research commit the report was at when the evaluation started: the one `scripts/unevaluated-reports.sh` printed for it. The main session posts that line when the run has dealt with the report (the skill's step 8). A plain mention in a discussion is not an evaluation, and a later change to the report needs a new line.

At session start (CLAUDE.md rule 10) the main session runs `bash scripts/unevaluated-reports.sh`. It fetches the research repository, reads its `origin/main` (it never pulls or touches the checkout), takes every report added, changed or renamed since the script's `FLOOR` date, when the marker was introduced (earlier reports were evaluated without leaving one), and prints each one without the line for its current commit. For each it also prints the **range** to read: from the report's newest earlier marker, or from the start date when it has none, to its current commit, and how many commits that is. An evaluation reads the whole range, never only the last commit, because a small edit can follow a substantive one. The script always scans from `FLOOR`, so a long gap between sessions misses nothing; `FLOOR` is raised by a reviewed change, and only to a date up to which the script reports 0. It makes two GitHub listing calls and matches locally, because one search per report exceeds the search API's limit of 30 a minute, and it stops with an error rather than guess when a listing fails or hits its row limit. The state is GitHub's: nothing is recorded in a document.

## Prerequisites, and where to get each one

| Prerequisite | What it's for | Where it comes from |
| --- | --- | --- |
| **The research repo**, `diegoami/imperial-conquest-2-research` | Stage 1 writes new or updated reports here. | Read via `gh api repos/diegoami/imperial-conquest-2-research/contents/<path>` (no clone needed). **Writing uses the local checkout** at `C:\Users\diego\projects\RE-imperial-conquest-2`: run `git pull --ff-only` first, then commit and push to its `main` (the standing rule is to do this without asking). |
| **`assets.local.ini`** (this repo's root, git-ignored) | Points at the user's own copy of the original game, where all raw evidence lives. | Supplied by the user — copy `assets.example.ini`, set `directory` to the installation path. Claude cannot obtain the original files itself; if this file is missing, stop and ask the user rather than guessing a path. |
| **The evidence folders**, under that `directory` | The saves, recordings, screenshots and notes to process. | `saves/` + `saves-processed/`, `recordings/` + `recordings-processed/`, `screenshots/` + `screenshots-processed/`, and `notes/` (no `-processed` sibling). Move a file to its `-processed` sibling once a report cites it — don't invent a new convention. |
| **The private decompilation and optional Ghidra/JDK toolchain** (only for code-level confirmation) | Drive `gdrive:IC2/decompilation/` is the source of truth; `IC2_DECOMPILE` points to a local cache. See [the toolchain entry point](operating-guide.md#private-decompilation). Look up `delphi_symbols.tsv` and `all_app_functions.txt` before starting Ghidra. | Windows `%LOCALAPPDATA%\ReTools\` and WSL `~/ic2-decompile/` are caches, not prerequisites on other machines. A text dump is not a Ghidra project; tools/projects need separate setup. Most save-pair evidence only needs `IC2.Inspect`. |
| **`IC2.Inspect`**, this repo's read-only CLI | Comparing saves, listing armies/fleets/nations, rendering the map. | `dotnet build src/IC2.Inspect/IC2.Inspect.csproj`, then `--compare-saves`, `--inspect-army`, `--list-armies`, `--inspect-turn`, etc. — the full list is in the [README](../README.md#the-research-inspector-tools-ic2inspect). |

## The stages

Stages 1 and 2 are the skill's two dispatches, unchanged. Stage 0 has two runners, which differ in how they are reached and in where their results go:
- **The research repository's runner** runs before the skill and outside it. Its output enters stage 1 the way a note does, as the path or description the skill is given.
- **The EXPLORE runner** is reached from the skill's step 1, by a request the main session sends it directly (the user's decision of 2026-10-06). Its result returns as a research report, through the research repository's findings intake, not as stage 1's input.

**Stage 0 — experiments: a rule question → a controlled run of the original.** The original game runs headless under Wine and Xvfb in a cloud container, and its fast variant finishes turns with no human at the keyboard ([autosave-hook feasibility report](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/archive/2026-09-28-autosave-hook-feasibility.md), §5). An experiment uses that to answer a question by running the original on purpose, instead of waiting for a play-through to happen to show the answer.

- **What triggers it.** An open rule question in the research repository's [roadmap](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/roadmap.md); a corpus mismatch, where the clone's reading of a save or its next turn disagrees with the original's; or a new save whose next turn would settle something.
- **What it produces.** One of two shapes, each small enough for a report to cite:
  - a **before-and-after pair**: a save, the original's next turn run on it, and the save the original writes at the end of that turn, both parsed into the clone's model (`IC2.Inspect`, [prerequisites](#prerequisites-and-where-to-get-each-one)) and diffed;
  - a **sweep table**: one save crafted several times, with one field varied across a range at the offset [decompiled-sav-file-layout.md](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/reports/decompiled-sav-file-layout.md) gives, each copy run through one turn, one row per value with the fields that moved.
- **Where it runs, and where its outputs go.** The runner lives in the research repository, under `scripts/`, in the same repository as the [evidence index](https://github.com/diegoami/imperial-conquest-2-research/blob/main/docs/evidence-index.md) that maps its outputs. It runs in a cloud environment for the research repository with Wine, Xvfb and the fixtures repository attached ([operating-guide.md §1.3](operating-guide.md#13-local-toolchain-outside-both-repositories)). The saves it starts from, the crafted ones and the ones the original writes are game files, so they go to a release in [`diegoami/imp_conquest_fixtures`](https://github.com/diegoami/imp_conquest_fixtures/releases), as saves do today, and the evidence index gains their entries. The diff or the table is what the report cites.
- **What stage 1 receives** (from the research repository's runner). When an experiment can answer the question, stage 1 receives the diff or the table, never a recording. A recording stays the input for what an experiment cannot produce, above all the tactical battle panel's per-exchange counts ([recording-analysis.md](recording-analysis.md)), and **a recording still needs no note**.
- **A second runner: the EXPLORE session.** The bot repository [`diegoami/ic2-conquest`](https://github.com/diegoami/ic2-conquest) runs the same patched original headless under Wine, in WSL on the desktop. It has an order driver (move, attack, recruit, mobilise, tax, fleets, split, join and more, each checked by a save diff), seeded and byte-repeatable turns, and experiments under its `runs/experiments/`. A Claude session the user runs there, **IC2 CONQUEST EXPLORE**, takes experiment requests. **Which runner:** a question settled by issuing orders and watching the next turn goes to EXPLORE, because its driver already issues the orders. A crafted-save sweep, with one SAV field varied across a range, goes to the research repository's runner.
  - **The hand-off is a message the main session sends** (the user's decision of 2026-10-06; until then it was a prompt the user relayed, because the EXPLORE session was not reachable). The EXPLORE session runs in WSL as a **Remote Control** session, so it is listed by `ListAgents` as **IC2 CONQUEST EXPLORE** and can both receive messages and send them back. The main session writes a self-contained request ([template below](#an-explore-experiment-request)) and sends it with `SendMessage` to that name, copied exactly as `ListAgents` prints it (with its `[ref]` when two rows share the name; pick the one that is **running** or **idle**, never an offline row). The request counts as **sent only when `SendMessage` succeeds**; the main session then tells the user that it sent a request and what it asks. If no EXPLORE row is running or idle, or the send fails, it tells the user so and gives them the request to paste there, as before, and never reports an unsent request as delivered (Sol's review of PR 812, R1). A message asks EXPLORE to run an experiment; nothing in this repository writes to ic2-conquest, and EXPLORE's notes back are FYIs, never results: **results still come back only through the research intake**, as promoted reports.
  - **The result comes back through the research intake.** The EXPLORE session writes a `findings/` draft in ic2-conquest, with its saves in that repository's `run-<id>` release. The research repository's own findings intake reviews it and promotes it into `docs/reports/`. Session start (CLAUDE.md rule 10) then lists the new report as unevaluated, and `/process-evidence` evaluates it like any other. This repository never reads the drafts.
- **Wine is not the desktop.** A result seen only under Wine gets one confirmation on the desktop, the user's Windows machine where the game is played, before it settles a rule. Until then the report carries it as a candidate. Both runners use Wine.
- **Prerequisites.** Stage 0 runs only once all three exist, and cannot build any of them for itself: (a) the **fast** variant of the executable; (b) the **autosave and log hook**, which saves at the end of every player turn and logs each firing (the feasibility report above is its design); (c) a **batch** variant that ends the turn on load, autosaves and exits. The variants are built by `patch_exe.py` in the originals folder.

**Stage 1 — evidence → RE findings.** One Opus agent, dispatched fresh (no shared context assumed). Give it: the specific note file (or a description of what's new), the research-repo write instructions above, the local evidence-folder paths, and the toolchain paths in case it needs them. Its job: read the note, correlate the named saves/recording, run controlled comparisons, decompile further only if the note's claim needs code-level confirmation and isn't already covered by an existing report, write a new report or update an existing one in the research repo following its `[confirmed]`/`[derived]`/`[designed]` discipline (any existing report shows the house style), commit and push to the research repo's `main` directly, and move the now-cited save/recording files to their `-processed/` siblings. Report back: which report(s) changed, the commit hash, a plain summary of what was newly confirmed or corrected, and anything it could not settle.

**Stage 2 — RE findings → this repository**, dispatched only after stage 1 reports back (never both at once — a real sequential dependency). A second, fresh Opus agent. Give it exactly what stage 1 changed (report names and commit hash — don't make it re-discover this). For an unevaluated research report there is no stage 1, because the report is already its output: give stage 2 the report names and each one's range of research commits, as `scripts/unevaluated-reports.sh` printed it. Its job is to check **every document claim** the new evidence touches, applied to the new evidence instead of a merged task. Each finding takes exactly one of four routes:

1. **Claims.** For each document — `design-audit.md` and `game-design.md` claims, the investigations index, release-plan gates, the operating guide's §7 open items, the README — decide whether the new evidence confirms, corrects or closes something, and draft the fix in place (current fact only, cited).
2. **Defects in merged code.** A merged constant, field or rule the evidence shows to be wrong is **filed as a `bug` issue, labelled `triage:needed`**, with the evidence ([cloud-mode.md](cloud-mode.md#bugs-follow-ups-and-triage)), never patched. The main session's triage decides what happens to it.
3. **Tasks not yet dispatched.** A scope or DoD change to a task that has not started is drafted as an edit to that task's entry, `docs/tasks/T<nn>.md`, on the same review branch; a DoD only changes by a reviewed commit ([build-process.md §4.3](https://github.com/diegoami/imperial_conquest_2/blob/archive/desktop-2026-10-20/docs/build-process.md#43-the-dod-is-not-negotiable-by-an-agent)).
4. **Design decisions.** A genuine judgment call is **not decided**: pose it plainly, the way `design-audit.md` §3's questions were raised, and stop.

Stage 2 writes no status, because status lives only in GitHub labels. It works on **a new branch** off `origin/main`, pushes that branch, and does not merge: evidence-driven changes are new content, so they go through review rather than straight to `main`. **Report back to the main session**: the branch, what changed and why, any bug issues filed, and any open question for the human. The planner triages the bugs ([cloud-mode.md](cloud-mode.md#bugs-follow-ups-and-triage)), takes the branch and the open questions to the user, and decides what enters the build.

**The main session invokes `/process-evidence`** and coordinates both dispatches: dispatch stage 1, wait for its completion notification (don't poll), dispatch stage 2 with stage 1's actual output as input, then relay the result to the user. Neither stage dispatches build tasks. If stage 1 finds nothing worth writing up, stop there and say so — no stage 2 over nothing.

## An EXPLORE experiment request

The main session fills this in and sends it to the IC2 CONQUEST EXPLORE session with `SendMessage`, or, when that session is not reachable, gives it to the user to paste there. It must stand alone: that session knows ic2-conquest, not this repository.

```text
Experiment request from the imperial_conquest_2 main session (sent directly, or relayed by the user).

QUESTION: <one rule question, e.g. "Does the original accept a recruit order in an owned non-capital
town, and does the answer depend on the town's fortification?">
WHY: <what the clone does today and which issue or report it bears on, with links>
WHAT IS ALREADY KNOWN: <the research reports that touch it, by file name, and what they leave open>

DESIGN (adjust if the driver needs it, and say what you changed):
- start save: <bare file name, and where it comes from: a run-<id> release, the fixtures repository, or a new game>
- seed: fixed, so the run repeats byte for byte
- shape: a before-and-after pair | a sweep of <field> over <values> (offsets from decompiled-sav-file-layout.md)
- orders: <the driver orders to issue, in order>
- measure: <the SAV fields or dialog contents to compare>

DELIVER, in ic2-conquest's usual way:
- the saves in a run-<id> release, cited by bare file name;
- a findings/ draft with Method, Observations (with the save names) and Inferences kept apart, and a
  "What this does not establish" section; a Wine-only result is a candidate until the desktop confirms it;
- tell the user the draft's file name and branch, so the research repository's findings intake can review it.
Do not write to imperial_conquest_2 or the research repository.
```

## The actual skill file

```markdown
---
name: process-evidence
description: Process new save/recording/note evidence into research-repo findings, then evaluate what they change in this repository. Two sequential Opus dispatches.
---

# /process-evidence [path or description]

Full context and prerequisites: `docs/evidence-pipeline.md` in `imperial_conquest_2` — read it in
full before dispatching anything. It has the repo and toolchain paths and the standing conventions
(commit and push to the research repo without asking; a review branch for anything in this repo).

## Input

If given a path (e.g. a `notes/*.txt` file) or a description, that's the evidence to process. If
given nothing, scan the original game directory's `notes/` folder (path from this repo's
`assets.local.ini`) for a note not yet cited by any research-repo report — check the research repo's
existing reports for the note's referenced save names before assuming it's new. Also list the
unevaluated research reports: `bash scripts/unevaluated-reports.sh` ("What triggers it").

## Steps

1. Verify the prerequisites in `docs/evidence-pipeline.md`'s table: `assets.local.ini` configured,
   the named evidence files exist, `gh` can reach `diegoami/imperial-conquest-2-research`. Stop and
   ask the user if any are missing rather than guessing.
   Unevaluated research reports skip steps 2 to 4. First triage each one's whole range, as the
   script printed it (`git -C <research checkout> diff <range> -- <report>`: every commit in it,
   not only the last). A range is trivial only if it adds or fixes cross-reference links or counts
   of cited evidence (how many saves, a sample size), and changes no rule value (no amount, cost,
   rate or count the game uses), no `[confirmed]`/`[derived]`/`[designed]` tag and no confirmation
   note. A trivial range goes straight to step 8. Everything else, and anything in doubt, goes to
   step 5, with those reports and their ranges as stage 1's output.
   A rule question with no evidence yet, which issuing orders in a run of the original would
   settle, goes to stage 0 instead (docs/evidence-pipeline.md, "Stage 0"; a crafted-save sweep
   goes to the research repository's runner). Write an EXPLORE experiment request from the
   template "An EXPLORE experiment request", send it with SendMessage to the IC2 CONQUEST
   EXPLORE session (its name as ListAgents prints it, a running or idle row); only a successful
   send counts, and then tell the user what was sent. When no such row exists or the send fails,
   tell the user and give them the request to paste there. Stop for that question alone: the run's other notes and
   unevaluated reports keep their routes. Its result returns as a research report, which a
   later session start lists as unevaluated.
2. Dispatch **stage 1** (Opus, fresh agent, a full self-contained brief per the "Stage 1" section).
   Do not dispatch stage 2 yet.
3. Wait for stage 1's completion notification. Do not poll.
4. If stage 1 found nothing worth writing up, stop and report that to the user — no stage 2 for
   the note. Unevaluated research reports from step 1 still go to step 5.
5. Otherwise dispatch **stage 2** (Opus, fresh agent, given exactly what stage 1 changed) per the
   "Stage 2" section: every document claim the new evidence touches, defects in merged code
   filed as `bug` issues labelled `triage:needed` (never patched), catalogue edits only for tasks
   not yet dispatched, design decisions posed and not made, no status edits. It works on its
   own branch (`evidence/<slug>`, off `origin/main`) and pushes it without merging.
6. Wait for stage 2's completion notification; stage 2 reports back to you, the main session.
7. Relay to the user: what stage 1 found and where (research-repo commit), what stage 2 proposes and
   where (this repo's branch), the bug issues it filed (in your `triage:needed` queue,
   build-process.md §4.6), and any open question for a human decision.
8. Mark every report this run dealt with: post one line per report, `Evaluated: <file name> @ <commit>`,
   in a conversation comment (not a review). The commit is the one the script printed at step 1, or,
   for a report stage 1 changed in this run, the commit stage 1 reported; never one read now: a
   research session may have pushed since, and that change is unread.
   Where to post it:
   - stage 2 pushed a branch: on the PR you open for that branch;
   - stage 2 filed a bug and pushed no branch: on that bug;
   - no branch and no bug, or the triage skipped stage 2: in an issue "Evidence evaluated, no
     change here" that you open and close at once.
   Without that line the report stays unevaluated.

This skill is run by the main session. It never dispatches build tasks; `/run-task` does that.
```

Install this at `.claude/skills/process-evidence/SKILL.md` (local, git-ignored — reinstall from the block above if it is ever missing).
