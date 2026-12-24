# Hosted campaigns in the web client

Proposed addendum to the [War Room brief](web-brief.md) and [web tactical battle brief](web-tactical-battles.md). It defines the scope and acceptance of [T324 / #2086](https://github.com/diegoami/imperial_conquest_2/issues/2086) under [decision D6](mcp-llm-players.md#12-owner-decisions-2026-12-18). Owner approval of this addendum is required before implementation starts.

## Join or watch a campaign

The host serves the web game from its own loopback origin under `/play/`. Its diagnostic page at `/` still creates campaigns, assigns seats and issues tokens. The existing public web build still offers local play. The hosted web game adds **Join hosted campaign** to the campaign chooser. The first implementation covers the authored campaigns available to both the browser and the host.

The join screen takes a campaign ID and either a human seat token or a spectator token. Show the campaign title, seat names and controller kinds. **Play** opens the map for the authenticated human nation. **Watch** opens the same map with the live feed and read-only inspection. The host resolves the nation from the token. Keep the token in memory and use the Authorization header for both reads and the feed. A reload asks for the token again. The campaign ID can be used to return to the join screen without carrying credentials.

## Play in the War Room

- Keep the map, minimap, dock, camera controls and order confirmations from local play. Use host projections for current state, previews, legal actions and refusals. The host runs the game session and commits orders. Keep the camera and focus stable when remote state updates, subject to the existing blocking-decision rules.
- Show whose turn it is, the seat status, and any deadline supplied by the host. An active model seat can be shown as thinking between published actions and acting when an order arrives. Waiting, passed, timed out, paused, fallen and in-battle states come from the host. Show completed computer seats as a group when the host reports them.
- Show the action feed in the dock, including battle results, peace decisions and seat falls. Waiting seats can inspect the map and feed. Enable strategic and tactical controls only for the authenticated seat at the corresponding opportunity. Display the host's reason if it refuses a submitted order.
- Reuse Track A's tactical board, art and rosters when an eligible field battle opens. The defending human can play their side during another seat's strategic turn. Spectators can inspect the board from a fixed orientation. Play the engine's timeline where supplied and keep the existing Skip and reduced-motion behavior. Show the battle report even when the host has already resumed the turn. **Continue** dismisses that report. Undo is unavailable in hosted mode, per D8.
- The host keeps the journal and checkpoints. Use **Leave campaign** in hosted mode and rejoin the same campaign by ID. The named slots, native save import/export, and turn-start browser autosave remain features of local play.

## Session and connection contract

Use a session interface in `web/IC2.Web` with an in-process `GameSession` adapter and a host-backed adapter. Share the existing UI components. Keep the local regression suite on its existing entry points. Use the existing [host API](../mcp-server.md#endpoints) for orders and connection wherever its payloads suffice. A hosted client renders from an authoritative snapshot and an event cursor supplied by the host. The server-sent events stream resumes after its last fully received journal index. Apply each completed group once. Re-read state on reconnect and ignore stale responses. Disable order submission while disconnected. If an order's response is lost, retry the same intent with the same `request_id`; a fresh intent gets a fresh ID. Honor the host's `Retry-After` on rate limiting.

The current spectator endpoint supplies turn state and the feed. The current tactical endpoint supplies live units and positions. The implementation may add browser-specific, role-checked read projections for the map and inspection, board state, ordered timeline and structured results that the existing views lack. Draw these from the host's engine session and its outputs. Keep the existing MCP tools, journal format and game rules intact. Keep admin operations on the diagnostic page. Treat names, order text and feed entries as display text.

## Hosted acceptance criteria

These extend AC-01–27 for the hosted path. Run the existing Browser proof for local play and add a real local-host browser run for the hosted path.

- **AC-28 · Join and watch.** Join a host-created authored campaign with a human token and watch the same campaign in another browser context with spectator access. Both show the correct map and seat kinds. Invalid, stale or wrong-campaign credentials get a clear response. Spectator controls provide inspection only, and the host refuses any attempted spectator order.
- **AC-29 · Human and two model seats.** Play a human turn against two scripted MCP seats. Verify an accepted human order changes the authoritative state, **End turn** advances the seats, and both browser contexts show the resulting actions in feed order and the correct active seat. Compare the human's map and enabled actions with the host's current view.
- **AC-30 · Tactical handoff.** Open a tactical battle that interrupts another seat's turn. The human can place and issue an order only when their side is to act, and the watcher sees the same board updates without order controls. Verify the exchange log, reduced motion or Skip, and the battle result. Dismissing the result preserves the map camera and returns the client to the state the host has reached.
- **AC-31 · Reconnect and recovery.** Disconnect a client mid-turn, resume after the last complete feed index, and verify that no completed entries are lost or duplicated. Simulate a lost order response and check that retrying its `request_id` creates one accepted order in the journal. Restart the host on the same data directory and rejoin the recovered campaign. Cover a stale token after a handover.
- **AC-32 · Turn authority and persistence.** Verify waiting, paused, passed and timed-out UI states against the host. A resumed human session uses host state, including a pending decision or battle if present. Hosted activity creates no browser save slots. Local save and restore still pass the original checks.
- **AC-33 · Layout and credentials.** Exercise the lobby, feed and battle at the approved desktop and tablet widths with keyboard and touch, visible focus, and no horizontal page scroll. Run the axe check and verify that tokens appear in neither URLs, browser storage, fixtures nor captured artifacts. Retain the existing public publish scan.

Review the join flow, the shared map and board, and the end-of-turn handoff before accepting the feature. Retain the hosted browser test results with the existing local proof.
