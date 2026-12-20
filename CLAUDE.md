# Imperial Conquest 2

Cloud-first. The previous, desktop-only process (worktrees, delegated OpenCode runs, mandatory
cross-family review) is frozen on the `local` branch and is **not** in force here. Read
[`docs/cloud-mode.md`](docs/cloud-mode.md) first: it is the whole process on one page. Then
[`docs/operating-guide.md`](docs/operating-guide.md) for where things live.

## Rules that must never be forgotten

1. **Work in the checkout you are given.** No git worktrees, no second clones. Branch, commit, push, open a PR.
2. **Review is optional and belongs to the harness.** Use the default harness (`/code-review`, a subagent, or none) when it helps. No required reviewer family, fresh checkout, worktree, or posted verdict. Merge needs green CI; nothing else.
3. **Milestones get one big review, by another model.** The session's job ends at the freeze: claims in the plan, the `review/` and `review-base/` branches, and the review PR whose description is the brief. Never run the review yourself, start a reviewer CLI or `scripts/review-milestone.sh`, or post a verdict; the owner hands the PR to the other model ([docs/milestone-review.md](docs/milestone-review.md)).
4. **Status lives on GitHub labels only.** No document carries a status snapshot.
5. **Everything we produce stays reachable**: small files in the repo, big ones in a release or the Drive location ([docs/artifacts.md](docs/artifacts.md)). Original-game files, and anything derived from them, never enter the repo or a release (copyright).
6. **A question is not a request to edit files.** Answer it; propose a fix and wait.
7. **Upstream defects go through the bug list** (file an issue; do not patch another task's files).
8. **Research-repo work** (`imperial-conquest-2-research`): commit and push without asking.
9. **At session start**, check the triage queue (`gh issue list --label triage:needed --state open`; if GraphQL is blocked, the REST form in [docs/cloud-mode.md](docs/cloud-mode.md#github-from-the-cloud-rest-only)) and anything `status:in-progress`, and tell the user where things stand.
10. **Use the manual before GUI work.** Read the relevant original-game manual sections and screenshots through [the operating-guide entry point](docs/operating-guide.md#original-game-ui-reference-private). Cite the expected behavior and any specifically approved exception; do not infer permission for a different screen from a narrow convenience change. Find and record discrepancies proactively before asking the owner to rediscover them through playtesting.
11. **Author hills and passes deliberately.** For authored historical/random maps, reserve mountains for severe high relief, use forest terrain as the hill/foothill metaphor, and create usable plain passes through ranges. Follow [the owner's terrain-authoring rule](docs/design/terrain-authoring.md); correct tile placement rather than changing movement penalties.

## Task entry points

Shipped in v0.11.0: New Game setup, independent panels, campaign guidance, product naming (T291), Near East terrain revision 2 (#1822; the original worlds are frozen for old saves, new games use the `-r2` worlds, see `docs/design/near-east-passes.md`), the Diadochi campaigns (#1837; brief `docs/design/diadochi-campaigns.md`, authoring in `tools/Diadochi/`) and the observer pilot. Contracts with the owner's 2026-11-09 decisions: `docs/tasks/T292.md` (original assets), `T293.md` (eleven campaigns), `T294.md` (random maps); sub-issues #1837-#1853. Design context: `docs/design/v011-campaigns-and-random-maps.md`. **China campaigns (T293.5): delivered on main via PR #1896** (208x220 authored map, 79 authored-hint centres, both openings' worlds/rulesets/scenarios/guides, engine and Godot checks; CI green). **Random-map chain: T294a-g all delivered** (#1842 audit; #1843/#1899/#1900/#1901 generator core, five style recipes, authored name banks and force profiles, save embedding; T294f New Game random-map flow in `godot/UI/RandomMapScreen.cs` — style and seed, three previews, choose one, seats; T294g measured AI rounds on every style — zero rejections, mismatches and stalls; `docs/tasks/T294.md`). The chain is complete; longer multi-year AI soaks on generated worlds remain a possible follow-up if the owner wants them. Still awaiting the owner: playthroughs of the new openings (Mediterranean, India, and now China's Wei/Qin seats), the #1826 private fixture-repo write go, and the decision on the classical world's Seleucid dominance if a Rome-first classical campaign matters. Read GitHub labels, not this file, for status.

**Browser game (v0.13.0, #1905): UI design is decided before building.** Read [`docs/design/web-brief.md`](docs/design/web-brief.md) (screens, behaviour rules, acceptance criteria AC-01..AC-27) and its rationale [`docs/design/web-interface.md`](docs/design/web-interface.md). Approved mockups, all in `docs/design/web/` (regenerate with `python docs/design/web/make_mockups.py`): [annotated screen flow](docs/design/web/08-annotated-screen-flow.svg), [orders](docs/design/web/02-direction-b-war-room-orders.svg), [overview](docs/design/web/03-direction-b-war-room-overview.svg), [turn aftermath](docs/design/web/04-direction-b-war-room-aftermath.svg), [map layers by zoom](docs/design/web/05-map-layers-by-zoom.svg), [tile interaction states](docs/design/web/06-tile-interaction-states.svg), [narrow and touch](docs/design/web/07-narrow-and-touch.svg); [01](docs/design/web/01-direction-a-cartographers-table-orders.svg) is the rejected direction. Owner decisions 2026-11-28: War Room direction, no tactical board in v0.13.0, static map plus report for AI turns. Mockups are illustrative; the brief's text wins.

**MCP server and LLM players (Track B, [#2069](https://github.com/diegoami/imperial_conquest_2/issues/2069), owner request #2053):** read [`docs/design/mcp-llm-players.md`](docs/design/mcp-llm-players.md); contracts `docs/tasks/T310.md`-`T325.md` (T298-T309 are Track A's, #2056, closed on 2026-12-19 with the owner's visual sign-off). The fence that kept this track out of `web/IC2.Web/**` and the web check scripts ended with Track A. The track's only engine change is T310's seam. Owner decisions D1-D13 are recorded in the brief's section 12. Model play is experimental (D13): no real model has played a recorded turn, and a person plays from the diagnostic page's console.

Still awaiting the owner:

- **The v0.14.0 release**: the browser game and the MCP host, as a pre-release with the site updated. The scope, the decisions and the claims C1-C8 are in section 2.23 of [`docs/release-plan.md`](docs/release-plan.md); the order of the last steps is [#2143](https://github.com/diegoami/imperial_conquest_2/issues/2143). Done: the two findings of #2054 ([#2142](https://github.com/diegoami/imperial_conquest_2/issues/2142), #2154). Left before the freeze: the owner plays one tactical battle in the browser ([#2141](https://github.com/diegoami/imperial_conquest_2/issues/2141)). Then the freeze: `review/v0.14.0` at a commit of `main`, `review-base/v0.14.0` at `v0.13.0`, and the review PR whose description is the brief, with the claims of 2.23 and what [`docs/milestone-review.md`](docs/milestone-review.md) asks of it; the owner hands it to another model. No play run gates this release: the owner stopped the first attempt on 2026-12-20 after Rome's first turn, and D13 lifted D11's gate by decision.
- **Model play in the next release**: the approval of the T324 addendum proposed in #2136 ([`docs/design/web-remote-campaigns.md`](docs/design/web-remote-campaigns.md)), so that a person plays from the game's UI; the rest of T322's evidence (#2084); and #2152, a Claude Code session that stops waiting for its turn. What the first attempt taught is in `artifacts/mcp/README.md`: four defects of the diagnostic page, since fixed but guarded only by text assertions (a browser check of the page in CI is [#2155](https://github.com/diegoami/imperial_conquest_2/issues/2155)), and a session that went quiet after eight minutes of waiting. A new attempt follows "Play with real models" in [`docs/mcp-server.md`](docs/mcp-server.md), with the campaign paused until both sessions are waiting.

Observer delivery is T285/T286/T287, [PR 1829](https://github.com/diegoami/imperial_conquest_2/pull/1829)
and `docs/observer-recordings.md`. The owner authorized **one
YouTube video first only**, on lynxsupercluster in a separate Open Imperial Conquest playlist;
Pages uses excerpts linked to that full campaign and to the repository/releases. No recurring
uploads before pilot review. Keep ai-player's GeoClick queues and uploader records untouched.
The recording guide and `artifacts/observer/v0.11/full-campaign-verification.json` locate the
verified full MP4 and private archive. The pilot is **done**: uploaded (receipt `artifacts/observer/v0.11/youtube-receipt.json`), public excerpt on the
`observer-media` release, Pages live at https://diegoami.github.io/imperial_conquest_2/ and checked in Chromium and
Firefox (`browser-check.json`). No recurring upload before the owner reviews the pilot; never create a second upload to resolve an uncertain upload identity.

## Token economy

- Never read a large file whole: `docs/task-catalogue.md` is an index (a task is `docs/tasks/T<nn>.md`); use `jq` on `data/worlds/*.json` and `data/rulesets/*.json` (`jq 'del(.cities)'`); never open `*.terrain.b64` or `tests/fixtures/corpus.json`; for the long design docs `grep -n` a heading, then `sed -n`.
- Scope searches (`grep -rn x src tests`), never `.`. Skip `bin/ obj/ .godot/ rendered/ screenshots/ recordings/ assets/packs/`.
- Quiet terminal: `dotnet build|test IC2.sln --nologo -v q`; report counts and the failing assertion with file:line.
- Minimal diffs; do not paste files back.
