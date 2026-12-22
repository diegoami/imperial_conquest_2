# MCP server and LLM players — design brief (Track B)

Design session for owner request [#2053](https://github.com/diegoami/imperial_conquest_2/issues/2053) (2026-12-18, after v0.13.0 at `74d59eb`): an MCP server so an LLM can discover and play the game; several LLMs each playing a civilisation in one campaign; the UI showing them take their turns; and a human playing against them. The owner's decisions are in section 12. Tracker: [Track B #2069](https://github.com/diegoami/imperial_conquest_2/issues/2069). Tasks: T310-T325 (section 13).

This track runs beside Track A ([#2056](https://github.com/diegoami/imperial_conquest_2/issues/2056), web tactical battles). It does not edit `web/IC2.Web/**` or the web check scripts, and its only engine change is the small seam in T310. Remote play in the web client is T324, which waits for Track A and the owner's go-ahead.

## 1. Goal and non-goals

**Goal.** One authoritative game host owns each campaign's `GameSession`. LLMs, humans and the engine's own AI hold seats. Every external seat reads structured state, plans with the engine's own legality and cost functions, acts through validated orders, and fights its field battles on the tactical board. Every submission is journaled and replayable.

**Non-goals for this track.** Public hosting with accounts; fog of war or any other new rule; a battle clock; a remote desktop client; any change to a rule's outcome.

## 2. What already exists (verified 2026-12-18 on `main` `74d59eb`)

| Fact | Where | Consequence |
| --- | --- | --- |
| `GameSession` is the headless rules facade: `Submit(line)`, `State`, `SessionOutput`, events, news, saves, AI seats, the tactical battle. | `src/IC2.Engine/Presentation/GameSession.cs` | The host owns one session per campaign and submits lines to it. Nothing else reaches the engine. |
| `Submit` has no caller identity. Every order is issued as `State.ActiveNationId`; only the dispatcher checks the active seat. | `GameSession.Commands.cs` `IssueCommand`; `Core/Commands/CommandDispatcher.cs` | The host refuses an order unless the token's seat is the active seat. |
| Hotseat works. With no `--seat` nation, `end` plays the computer seats and stops at the next `SeatControl.Human` seat. | `PausesHere`, `HandleEndSeated` | LLM and human seats are `Human` seats to the engine; one `Submit("end")` reaches the next external seat. |
| The typed outcome is visible for one path only: `LastDialogCommandResult` is internal and is set by `IssueCommand`, not by `move`, `buy` or `transfer-money`. A battle order's outcome (`TacticalBattleOrderResult`) is not kept either. | `Presentation/DialogCommandDraft.cs`; `HandleBattle` | T310 exposes a typed outcome for every order and for battle orders. |
| Saving goes through `save <path>`. It is refused while a peace-treaty offer is pending, and pending offers are not saved. It also refuses behind a suspended AI turn, before an acknowledged battle result, or between a battle's half-rounds. | `GameSession.Commands.cs` `HandleSave` | T310 adds an in-memory checkpoint with the same refusals. The journal, not the save, is the record (section 8). |
| A session with a designated seat (`humanSeatNationId`) turns into watch mode when that seat falls. A session without one ends the game only when its last human seat falls. | The two constructors; `AnnounceAndAdoptWatchModeIfSeatIsLost`; `AnnounceGameOverIfNoHumanSeatRemains` | The host constructs a campaign as desktop New Game does and fixes the seat set at creation (section 4). |
| There is no fog of war. The AI reads every nation's armies and cities. The engine reads `Scenario.BlindHotseat` nowhere; only the desktop's handoff screen uses it to hide the map. | `Ai/AiView.cs`; `Model/Scenario.cs`; `godot/Screens/HotseatHandoffDetector.cs` | Every seat sees the full state (decision D3). |
| There is no reachability API. The browser computes reach by dispatching one `MoveArmyCommand` per tile on a scratch dispatcher. | `web/IC2.Web/OrderPreview.cs` | The host reuses that technique; no terrain formula lives outside the engine (section 5). |
| `HumanBattleMode` defaults to `Instant` and is not saved. Under `Tactical`, a field attack with a human side opens a board battle instead of resolving at once; while it is open every verb but `help`, `quit`, `save` and `battle` is refused, and a computer seat's attack suspends its AI turn until the battle ends. Sieges and naval battles always resolve at once. A save may hold an open battle. | `GameSession.HumanBattles`; `TryOpenTacticalBattle`; `RouteVerb`; `FinishAiPhaseBattle` | The host sets `Tactical` at construction and after every resume (decision D5), and needs a second authority for battle orders (section 7). |
| Battle orders carry no caller identity either. `TacticalBattleView` names each side's nation, the side to move, and whether a side is computer-controlled or run by the Computer general. | `HandleBattle`; `Presentation/TacticalBattleSession.cs` | The host gates a battle order on the seat that owns the side to move. |
| An indebted human seat is deposed to `SeatControl.Ai` by the engine. No API hands one chosen seat to the AI. | `DepositActiveHumanSeatIfItShouldFallAtTurnStart` | A fallen LLM seat is played by the engine's AI from then on. Other takeovers are not offered (section 7). |
| The opening computer turns run inside the constructor. Their lines, battles and falls are flushed by the first `Submit`; their domain events are never published. | The constructor; `AdvanceToHumanSeat` | The host flushes the opening with one empty submission. Opening events are reported from lines, news, battles and falls. |
| Saves carry the full state including seats (`schemaVersion` 1). `SaveManager` serialises and loads text. | `Persistence/SaveManager.cs` | Checkpoints are native saves. |
| No server, MCP code, auth or turn orchestrator exists. Web and desktop read `_session.State` directly; they share no abstraction. | `web/IC2.Web`, `godot/UI` | The host API is new. The web client is adapted later (T324). |

## 3. Architecture

```
 LLM client A ── MCP, Streamable HTTP ──┐
 LLM client B ── MCP, stdio proxy ──────┤        ┌───────────────────── IC2.Server (ASP.NET Core) ──────────────────────┐
 Human ──────── diagnostic page, REST ──┼──────► │ auth, rate limits, REST views, SSE feed, MCP endpoint, stdio proxy, bot │
 Scripted bot ─ MCP client ─────────────┘        └───────────────────────────────┬───────────────────────────────────┘
                                                                               │ ICampaignSeatApi, ICampaignAdminApi
 ┌──────────────────────────────── IC2.Host (library, no HTTP) ────────────────▼─────────────────────────────────────────┐
 │ CampaignHost (one actor per campaign) · SeatAuthority · OrderGateway · Observation and planning views              │
 │ Journal and checkpoints · TurnOrchestrator (clocks, auto-pass, pause) · feed                                  │
 └───────────────────────────────────────────────┬─────────────────────────────────────────────────────────────────────┘
                                                 │ Submit(line), State, events, TryBuildSaveGame
                                    IC2.Engine.Presentation.GameSession — the one production rules engine, shared with web and desktop
```

- **`src/IC2.Host`** (new class library) holds everything that is tested without a socket. It references `IC2.Engine` and no web framework.
- **`src/IC2.Server`** (new executable) is the ASP.NET Core host: transports, auth, the MCP endpoint, the stdio proxy, the scripted player and the diagnostic page. It references `IC2.Host` and never calls the engine itself.
- **`tests/IC2.Host.Tests`** and **`tests/IC2.Server.Tests`** (new) join `IC2.sln`, so `ci.yml` and `nightly.yml` build and run them.
- **Engine seam (T310)**: three additions in `src/IC2.Engine/Presentation`. No rule, rendered line or save-format change.

One `ICampaignSeatApi` serves in-process callers, the REST endpoints and the MCP tools, so a scripted player, an LLM and a human all take the same path.

## 4. Campaigns, seats and authority

- A **campaign** is a scenario id, a seed, a seat assignment and options, identified by a ULID. Its data lives under `<data-dir>/campaigns/<id>/`. A campaign may also open from a native save; the seat kinds are then given for the save's human seats, and the host uses the same resume constructor a checkpoint uses.
- **Seat kinds**: `llm` and `human` are both `SeatControl.Human` to the engine; the kind only drives clocks and display. `computer` is `SeatControl.Ai`. A playable nation nobody takes is `computer`. The barbarian faction is never a seat.
- **Construction** mirrors desktop New Game (`godot/UI/NewGameSelection.CreateSession`): exactly one external seat passes `humanSeatNationId`; two or more override the scenario's seats and pass `null`. The set of engine-human seats is fixed when the campaign is created. Who holds a seat, and its kind, can change. A campaign opened from a save takes the same route from its human seats.
- **Strategic authority**. A strategic act call is refused unless the token's seat is the active nation, is `SeatControl.Human`, is not eliminated, and the campaign is running, not paused and not in a battle. A seat can read at any time. The host builds every engine line itself from typed arguments (section 5) and never forwards a client string to `Submit`.
- **Battle authority** (section 7). While a battle is open, only the seat that owns the side to move gives battle orders.
- **Tokens**. One 256-bit token per seat, plus a spectator token and an admin token per host. The host stores SHA-256 hashes, shows each token once, and the admin can rotate one.

## 5. Observation, planning and action

Every view is a compact DTO serialised as JSON. None dumps `GameState`: a classical save is about 226 KB.

| Group | View | Content | Engine source |
| --- | --- | --- | --- |
| Read | `status` | Turn, week, year, active seat, each seat's state, own treasury, unity, tax and force counts, pending decisions, deadline, open battle | `State`; `PendingPeaceOfferFor`; `State.PendingOffer`; `OpenTacticalBattle` |
| Read | `map(x, y, w, h)` | ASCII window of at most 80 × 50 tiles: terrain, cities, forces, owner marks | `World.Terrain`; `State` |
| Read | `nations`, `armies`, `fleets`, `cities` | Compact rows, filterable by nation | `State` |
| Read | `nation`, `city`, `force` | Balance sheet, relations, recruitment slots, mercenaries; garrison, queue, fortification; units, supply, moves | `BalanceSheet.For`; `State` |
| Read | `events(since_seq)` | Events that involve the seat, then public news | Journal; `EventsPublished`; `State.NewsLog` |
| Read | `rules(topic)` | How-to-play sections, the order reference, facts read from the loaded ruleset | `godot/UI/HowToPlay.cs`, linked the Godot-free way the engine tests link it; `Ruleset` |
| Read | `battle` | The board, both sides' slots, the side to move, placement state, half-round counter, which sides the computer runs | `OpenTacticalBattle` (`TacticalBattleView`) |
| Plan | `moves(unit_id)` | Tiles reachable this turn and the cost of each; only while the seat is active (D7) | One scratch dispatch of `MoveArmyCommand` or `MoveFleetCommand` per tile, as `web/IC2.Web/OrderPreview.cs` does |
| Plan | `check_attack(attacker_id)` | Per target: legal, or the typed reason; strengths; whether war is declared and which agreements end; whether a battle would open on the board. Only while the seat is active (D7) | `AttackLegality.Check`; `ArmyPower`; `SiegeStrength`; `FleetPower`; `RelationTransitions.DeclareWar`; `TacticalBattleSession.CanBeFought` |
| Plan | `city_orders(city_id)` | Fortify, recruit and ship quotes with refusal reasons; the current queue | `StandingRecruitmentCost`; `RecruitmentEligibility`; `CoastalCity`; the linked Godot-free dialog models |
| Plan | `tax_preview(rate)` | Income at one rate | `TaxIncome.Compute` |

**Orders.** The 37 engine order commands, the peace-treaty refusal and `end` are grouped into ten typed requests, and the nine battle orders form an eleventh. Each carries a `request_id` for idempotency.

| Request | Engine verbs |
| --- | --- |
| `move_unit` | `move`, `move-fleet` |
| `attack` | `attack-army`, `attack-fleet`, `besiege-city` |
| `army_order` | `join-armies`, `split-army`, `disband-army`, `army-transfer`, `join-units`, `split-unit`, `rename-unit`, `disband-unit` |
| `fleet_order` | `embark-army`, `disembark-army`, `join-fleets`, `split-fleet`, `fleet-transfer`, `repair-fleet`, `scuttle-fleet` |
| `supply_order` | `buy` (its three forms), `buy-fleet-supply`, `transfer-money` |
| `city_order` | `order-city`, `order-fleet`, `recruit-standing` |
| `recruitment_order` | `mobilize`, `hire-mercenary`, `disband-slot` |
| `diplomacy_order` | `declare-war`, `make-peace`, `propose-alliance`, `propose-trade`, `accept-offer`, `decline-offer`, `peace-yes`, `peace-no` |
| `set_tax` | `set-tax` |
| `end_turn` | `end` |
| `battle_order` | `battle show`, `place`, `move`, `attack`, `shoot`, `clear`, `end`, `general on`, `general off`, `surrender yes` |

A refusal is typed: `unknown_seat`, `not_your_seat`, `seat_fallen`, `not_your_turn`, `not_your_unit`, `not_your_city`, `not_your_battle_move`, `battle_open`, `campaign_paused`, `game_over`, `verb_not_allowed`, `invalid_arguments`, `session_refused` (the session refused the line before any dispatch; its sentence is the message), or the engine's own `RejectionCode` with its message. These verbs are never exposed: `save`, `load`, `quit`, `observe`, `observer-step`, `take-control`, `undo`, `battle undo` and `battle accept`.

**Undo** is not offered to remote seats in this track. Orders are final, and the journal stays at one line per submission.

## 6. MCP surface

- **Transport** (D3): Streamable HTTP at `/mcp` by default, and stdio through a thin proxy (`IC2.Server mcp --url --token`) for clients that speak only stdio. Both present the same tools.
- **Identity** (D3): `Authorization: Bearer <seat token>`. A connection is one seat. A spectator token may call read tools only.
- **Tools** (28). Read: `get_status`, `get_map`, `list_nations`, `list_armies`, `list_fleets`, `list_cities`, `get_nation`, `get_city`, `get_force`, `get_events`, `get_rules`, `await_turn`, `get_battle`. Plan: `plan_moves`, `check_attack`, `get_city_orders`, `preview_tax`. Act: the eleven requests above. Every tool returns `structuredContent` that matches its `outputSchema`. Read and plan tools carry `readOnlyHint`.
- **Resources**: `ic2://campaign/{id}/primer`, `/scenario`, `/map` (the static terrain, fetched once) and `/seat/{nation}/status`, for clients that prefer resources.
- **Sandbox**: the server exposes no file, shell or network tool and no raw command line. A name one player types (a renamed unit) is data to every other seat.
- **Waiting**: `await_turn(seconds)` blocks for at most 3600 s (55 s until #2152) and returns when the seat's turn starts or it is the seat's battle move. `get_status` always answers, so polling also works.
- **SDK**: the official `ModelContextProtocol` packages (2.5.0 on nuget.org on 2026-12-18), pinned when T316 starts.

## 7. Turn orchestration

- **One actor per campaign.** Every engine call is serialised. Observers read an immutable snapshot taken after each submission.
- **Seat states**: `waiting`, `active` (the clock runs), `in_battle` (the seat's side is to move), `passed`, `timed_out`, `computer`, `fallen`, `finished`.
- **Turn clock** (D4): 10 minutes for `llm` seats and none for `human` seats, configurable per campaign and seat. When it expires, the host submits `end` for the seat and journals it as `auto_pass`. A pending peace offer lapses, exactly as it does on the seat's own `end`. No AI takeover in this track.
- **Battles** (D5, D5a). A field battle with an external seat on either side opens on the tactical board. While it is open, every strategic order is refused `battle_open`, and only the seat that owns the side to move gives battle orders, in its own turn or outside it: an LLM defending against another LLM, or against a computer seat whose attack suspended its AI turn. The engine plays a computer-controlled side itself, and finishes the suspended AI turn when the battle ends. A seat may switch on the Computer general for its own side. No clock runs while a battle is open, and the active seat's deadline moves forward by the battle's length, because `end` is refused until the battle closes. The admin can switch a side's Computer general on, or hand the seat to a person.
- **Computer seats** play inside the same `Submit("end")`. The feed names the computer seats about to play and reports when they finish. The engine publishes their events in one batch on return, so there is no per-seat computer progress.
- **Pause and resume** (admin): clocks stop, act calls are refused, reads and the feed continue.
- **Automatic support** (D9): the optional automatic supply and purse top-up the apps offer stays off for host seats, as the engine default is. A model buys supply and pays its armies itself.
- **Take over a seat** (admin): rotate the seat's token to a person and change its kind. The engine seat does not change.
- **Reconnect**: a client keeps no session state. A seat re-reads `status` and `events(since_seq)`.
- **Fallen seats**: a seat that is eliminated or deposed is reported `fallen` and played by the engine's AI where the rules say so. The campaign ends when the session reports `IsGameOver`: at once in a one-seat campaign (the host offers no watch mode), and when the last external seat falls in a campaign with several.

## 8. Persistence, journal and replay

```
<data-dir>/host.json                      admin and spectator token hashes, host options
<data-dir>/campaigns/<id>/campaign.json   scenario or opening save, seed, seat kinds, options, engine assembly hash
<data-dir>/campaigns/<id>/journal.jsonl   append-only: one entry per submission and per system event
<data-dir>/campaigns/<id>/checkpoints/    native saves (SaveManager text), written atomically
```

- **The journal is the record.** An entry carries `seq`, time, actor (seat or system), kind, `request_id`, the engine line, the outcome code, the turn index and the state hash (`GameStateHash.Compute`). One journal line is one `Submit`, battle orders included. Seat tokens are stored as hashes in `campaign.json`, and a `request_id` is honoured once per seat, across restarts too.
- **Checkpoints** are native saves taken at each seat handoff and at each battle half-round start when the engine permits. Where it refuses (a pending peace offer, a suspended AI turn, a battle between half-rounds), no checkpoint is written and replay covers the gap, which also restores what a save cannot carry: the pending offer raised by the replayed lines.
- **Recovery**: load the newest checkpoint, replay the entries after it, and verify the hash at every entry. A replay from turn 0 with no checkpoint reaches the same hash. `HumanBattles` is set again on every resume.
- **Export**: `campaign.json` and `replay.txt` (the submission lines), so any campaign replays in a fresh host and compares by hash. Replay is deterministic only for the engine build that wrote the journal: `campaign.json` records a hash of the `IC2.Engine` assembly, and a different one is reported before anything is replayed.

## 9. Security

- The server binds to loopback (D1). Any other address needs an explicit `--urls`.
- No secret enters the repository. Tokens are generated at run time. The optional provider runner (T323) reads key *names* from a config outside the repository.
- Per-token rate limit (default 120 requests a minute, burst 30), 16 KB request cap, no CORS unless `--allow-origin` is given, no stack trace to a client.
- Ids must match the engine's id pattern, numbers are range-checked, the `rename_unit` text is one line, trimmed and length-capped, and every other argument is typed.
- **Prompt injection surface**: a unit name chosen by one seat is visible to the others. It is rendered as a JSON string, and the primer tells clients to treat it as data.

## 10. UI path

1. **Proof in this track (T320)**: a server-hosted diagnostic page in `src/IC2.Server/wwwroot`. It covers campaign setup with seat kinds and tokens, a seats table (thinking, acting, waiting or in battle, since when), a turn banner, a live action feed, a spectator view and a text-order console for a human seat that shows a battle board as text. It touches no Track A file.
2. **Product UI (T324, blocked)** (D6): remote sessions in `web/IC2.Web` behind a session abstraction (a local `GameSession` today, the host API tomorrow), with seat states, a turn banner, the feed, a human-versus-LLM lobby and spectator mode, built from the same components and Track A's battle board. It starts after Track A merges and the owner approves an addendum to the web brief.
3. **Desktop** stays in-process. No remote play.

## 11. Agent modes

- **External MCP clients** (D2, D10): any MCP client connects as a seat. Claude Code is verified and documented first; `docs/mcp-server.md` will carry its setup and mark other clients unverified until someone checks them.
- **Scripted player** (required): a real MCP client that replays a JSON-lines script on each of its turns. It powers CI and acceptance and gives a deterministic replay.
- **Built-in provider runner** (D12): optional. `IC2.Server agent run` plays one seat through the same MCP tools an external client uses. Its provider key and seat token are read from environment variables named in a config file outside the repository (`~/.ic2/agents.json`). It is a client like any other: it holds no engine reference, and nothing changes for the external clients.

## 12. Owner decisions, 2026-12-18

| # | Decision | Decided |
| --- | --- | --- |
| D1 | Hosting | A local host on loopback that anyone can self-host. No public service, accounts or abuse limits in this track. |
| D2 | Agents | External MCP clients plus the scripted player. No built-in model runner. |
| D3 | Transport, identity, visibility | Streamable HTTP plus a stdio proxy; one token per seat; the full state for every seat. |
| D4 | Clocks and takeover | 10 minutes per LLM turn, none for humans; on expiry the host ends that seat's turn; no AI takeover; the admin can pause and hand a seat to a person. |
| D5 | Battles | LLM seats fight field battles on the tactical board. |
| D5a | Battle clock | None. A battle waits; the admin can switch on a side's Computer general or hand the seat over. |
| D6 | UI | The diagnostic page now, the web client after Track A, desktop in-process. |
| D7 | Planning | Reach and attack previews answer only in a seat's own turn. |
| D8 | Undo | Not offered to remote seats. Orders are final. |
| D9 | Automatic support | The apps' optional automatic supply and purse top-up stay off for host seats. |
| D10 | First MCP client | Claude Code is verified and documented first and is the real player in T322. Other clients are marked unverified until someone checks them. |
| D11 | Review and release | Task PRs get a fresh-context reviewer; the cross-family review is the milestone review. No milestone until the first LLM has played a campaign end to end. |
| D12 | Built-in runner | Built (T323), as an option. It stands beside the external MCP clients and replaces them for nobody. Decided 2026-12-19. |
| D13 | Model play in v0.14.0 | Experimental. v0.14.0 ships the host as it stands: no recorded turn of a real model against a person, and a person plays from the diagnostic page's console. T322's evidence, the waiting behaviour of model sessions (#2152) and T324 are the next release's work. Decided 2026-12-20, after the first attempt with real sessions (`artifacts/mcp/t322-attempt/`). |
| D14 | Waiting for a turn | The session brief tells a model to call `await_turn` once with the campaign's seconds per model turn and, on `timeout` or a cut-off call, to call it again without saying anything in between; the host's cap on `seconds` rises from 55 to 3600. Decided 2026-12-20 (#2152). |

Recorded from the owner's answers of 2026-12-18 on the plan PR (D1-D6, D5a), after the first two merges (D7-D11), and from the owner's decisions of 2026-12-19 and 2026-12-20 (D12, D13, D14). A change to any of them is a new docs PR on this section.

## 13. Tasks

| Task | Title | After |
| --- | --- | --- |
| T310 | Engine seam for remote hosts: typed order outcomes and in-memory checkpoint | — |
| T311 | Game host core: campaign actor, seat authority, order gateway | T310 |
| T312 | Observation and planning API | T311 |
| T313 | Journal, checkpoints and deterministic replay | T311 |
| T314 | Turn orchestrator: clocks, auto-pass, pause, seat handover, feed | T313 |
| T315 | HTTP host API, seat tokens and rate limits | T314 |
| T316 | MCP server over Streamable HTTP: tools, resources, contract tests | T315 |
| T317 | MCP stdio proxy | T316 |
| T318 | Scripted seat player | T316 |
| T319 | Rules for LLM players | T312 |
| T320 | Server-hosted diagnostic page | T315, T318 |
| T325 | Tactical battles for LLM seats | T316 |
| T321 | End-to-end acceptance | T316-T320, T325 |
| T322 | Real LLM play evidence and client setup | T321 |
| T323 | Built-in provider runner (optional, D12) | T316 |
| T324 | Remote sessions in the web client (blocked: Track A, owner go-ahead) | — |

Contracts are `docs/tasks/T310.md` to `docs/tasks/T325.md`.

## 14. Acceptance

1. Two or three MCP clients play a shipped campaign turn by turn, and a human seat plays against them.
2. At every journal entry, a host-driven campaign's state hash equals that of a directly driven `GameSession` given the same scenario, seed and lines.
3. A restart after N submissions, including one after an auto-pass and one after the last checkpoint, reaches the same hash with every token still valid.
4. No seat acts outside its turn, outside its battle move, for another seat, or with a verb outside the order set, and the journal proves it.
5. `tools/list` exposes exactly the documented tools: no file, shell or raw-line access.
6. The UI shows seats waiting, thinking, acting, fighting and passing; computer seats playing; and the turn moving.
7. Two LLM seats fight a field battle on the board, and a computer seat's attack on an LLM seat suspends and resumes the AI turn; the replay crosses both.
8. A scripted replay is byte-identical across two runs, timestamps aside.

## 15. Risks and engine constraints

| Risk or constraint | Response |
| --- | --- |
| `Submit` and `HandleBattle` trust their caller. | The host is the only caller and gates every line on seat authority, strategic or battle. Tests cover both matrices. |
| A battle can wait forever (D5a). | The feed shows the side that is to move. The admin can switch on the Computer general or hand the seat to a person. |
| `HumanBattles` is not saved. | The host sets it on every construction and resume. A test replays a campaign across a battle. |
| Session state that saves do not carry (a pending peace offer, a suspended AI turn). | The journal replays the lines that raised it. Checkpoints are only a bound on replay time. |
| The opening computer turns publish no events. | Accepted for this track. Their lines, battles, falls and news are reported. An engine follow-up could publish them. |
| No engine reachability API; the host copies the browser's scratch-dispatch technique. | Plan equals act is tested (every planned move executes at the planned cost). Consolidating it into the engine is a follow-up once Track A has merged. |
| Computer seats play inside one call, with no per-seat progress. | The feed announces the computer seats together. A per-seat callback would be an engine seam, if the UI needs it. |
| The MCP SDK's API is unknown until T316 starts. | T316 begins with a protocol test through the SDK's client transport, or a raw `HttpClient` if that is unavailable. |
| Track A may change `GameSession` too. | T310 adds members and changes no existing line of behaviour. Track B edits no web file. |
| Player-authored text reaches other models. | It is JSON data; the primer says so; length and line caps apply. |
| Long classical turns on a big map. | The actor serialises them; watchers never block the actor; views are windowed and filtered. |
