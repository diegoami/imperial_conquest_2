# Browser game design brief (v0.13.0)

Owner decisions of 2026-11-28 (round 1 of [web-interface.md](web-interface.md)): **Direction B "War Room"**; **no tactical board in v0.13.0** (battles are quick results shown as report cards); **AI turn shown as a static map, a short progress strip, then a report with pins**.

Later design work extends this brief for [web tactical battles](web-tactical-battles.md) and [hosted campaigns (T324 proposal)](web-remote-campaigns.md).
Owner decision of 2026-12-20 (v0.14.0, [#2159](https://github.com/diegoami/imperial_conquest_2/issues/2159)): the start screen has a **Load a saved game** button, so a save of any campaign, or a save file, opens without starting a new game first.
This brief is the input to the implementation tasks under [#1905](https://github.com/diegoami/imperial_conquest_2/issues/1905). It decides appearance and behaviour; it does not decide code structure. Test target campaigns: Italy 500 BC now, Classical Mediterranean 270 BC ([#1916](https://github.com/diegoami/imperial_conquest_2/issues/1916)) when authored. The 400 x 220 map is the readability reference.

![Annotated screen flow](web/08-annotated-screen-flow.svg)

## 1. Screens

| Id | Screen | Contents |
| --- | --- | --- |
| S1 | Campaign start | Campaign cards (map thumbnail, three-line brief, seat count), seat chooser (default Rome), **Begin**, **Continue** when a save exists, **Load a saved game** (the saves of every campaign in this browser, and import of a save file), and a prominent **Download desktop game** link to GitHub Releases |
| S2 | Map screen | Top bar, map, minimap, zoom cluster, right dock (modes below), status bar |
| S2a | Dock: Realm | What needs attention, taxation with a quarterly income preview, the balance sheet, nations and relations |
| S2b | Dock: Army / Fleet | Moves meter, map-selected destination preview, units, orders |
| S2c | Dock: City | City facts first, including owner, garrison, revenue and fortification. **Town orders** opens one editor at a time for fortification, eligible recruitment or an existing queue, and shipbuilding at ports. Active work is visible in the overview. |
| S2d | Dock: Nation / Diplomacy | Nation status, capital map links, relations, and typed offers to propose, accept or decline |
| S2e | Dock: Report | Ranked events, battle result cards, decisions |
| S3 | Menu overlay | Save (autosave + 3 slots), export/import file, settings, quit to start |
| S4 | Game end | Result, replay-from-start |

Reference mockups: [01](web/01-direction-a-cartographers-table-orders.svg) (rejected direction, for comparison), [02](web/02-direction-b-war-room-orders.svg), [03](web/03-direction-b-war-room-overview.svg), [04](web/04-direction-b-war-room-aftermath.svg), [05](web/05-map-layers-by-zoom.svg), [06](web/06-tile-interaction-states.svg), [07](web/07-narrow-and-touch.svg), [08](web/08-annotated-screen-flow.svg). They are illustrative; where a mockup and this text differ, the text wins. Regenerate with `python docs/design/web/make_mockups.py`.

## 2. Layout and visual system (Direction B)

Owner decision of 2026-12-03 ([#2040](https://github.com/diegoami/imperial_conquest_2/issues/2040)): the browser takes the desktop game's look — Bronze Night chrome, the desktop's terrain colours and lettering, bevelled desktop buttons — while territories are **not** coloured (no wash on the map or the minimap), there are **no border lines** between nations, and towns, capitals, armies and fleets plus the minimap's city dots carry their owner's colour. No layout or behaviour change. The mockups below predate this decision: images 02-06 still show the nation wash and borders and are **superseded** where they differ from this table.

| Item | Value |
| --- | --- |
| Frame at 1440 x 900 | Top bar 48 px; command strip 50 px; dock 340 px wide; map fills the rest |
| Minimap | 260 x 146 px, bottom left of the map, whole world, viewport rectangle, city dots in the owner's colour (capitals larger) |
| Command strip | Zoom, fit, centre selection, capital, previous view, next idle army, undo and report stepping. Two rows below 560 px, with 44 px targets on touch layouts. |
| Top bar contents | Title, campaign and seat, turn and year, treasury with change since the current turn began, cities, armies (with idle count), fleets, Report, Save, Menu, **End turn** (primary, shows idle count); the figures are small plaques |
| Chrome palette | Bronze Night, the desktop Dark scheme (`godot/UI/UserSettings.cs`) — the browser's default: background `#14110d`, panel `#1e1912`, panel raised `#2c251b`, line `#4a3f2e`, text `#ede3cc`, muted `#b8ab8e`, accent bronze `#d9a55b`, good `#7fd18a`, bad `#e5675a` |
| Colour schemes | The desktop's four schemes — Parchment (desktop default), Dark, High contrast, Slate blue — selectable in Menu settings; a first-time visitor follows `prefers-color-scheme` (Parchment for light, Dark for dark); an explicit choice persists; map terrain colours do not change with the scheme |
| Terrain palette | The desktop world-preview colours (`godot/UI/WorldPreview.cs`): sea `#1f3d6e`, shallows `#2b5390`, plain `#70995c`, forest `#386940`, mountains `#7d7882`, river `#5482b5` |
| Nations | Each nation's own colours from the world, exactly as the desktop draws them (`colorHex` for the field, `glyphColorHex` for the figure, or the desktop's luminance fallback) — the owner's decision of 2026-12-22 ([#2170](https://github.com/diegoami/imperial_conquest_2/issues/2170)), which replaced the designed browser palette on screen. The desktop's Classical world carries the original game's colours; the authored worlds carry the browser's v0.13.0 sixteen-swatch palette, gated for separation ([#2177](https://github.com/diegoami/imperial_conquest_2/issues/2177)). **And** a mark (initials) on pieces and chips that stays distinct when two nations share a field colour; the initials are text, so they take whichever of black or white reads better on the field (WCAG 4.5:1), which a world's own glyph colour need not; pieces are fields filled with the owner's colour (top lightened 30 %, bottom darkened 30 %, dark edge, drop shadow), shape-coded like the desktop markers — square plates for towns and capitals, round tokens for armies, hulls with a keel for fleets; territories are not coloured and have no border lines |
| Buttons | The desktop bevel: 1 px border, 3 px bottom edge, 3 px radius, inverted (thick top) when pressed; dock fold-outs are titled panels |
| Piece size and place | A marker's field is centred on its tile, with its name pill hanging below it; a force standing on a city sits on the city's lower right. The size follows the desktop's tiers (`docs/asset-specification.md` par. 3): four town tiers split at 25/50/100 thousand, a larger capital, armies at 25,000/50,000 troops, fleets at 25/50 ships — the owner's decision of 2026-12-22 ([#2167](https://github.com/diegoami/imperial_conquest_2/issues/2167), [#2168](https://github.com/diegoami/imperial_conquest_2/issues/2168)) |
| Sound | The desktop's ten authored cues (`assets/packs/authored/sfx`) through the desktop's own cue lists (`godot/Audio/SoundCues.cs`, `TacticalSoundCues.cs`): the human seat's army and fleet steps, every seat's battles, captures, failed sieges, sunk fleets and conquests, and the displayed exchanges of a tactical battle. A Sound setting (On/Off) in the menu, remembered per browser — the owner's decision of 2026-12-22 ([#2169](https://github.com/diegoami/imperial_conquest_2/issues/2169)) |
| Type | Cinzel (the desktop display face) for the brand, headings, top-bar and command-strip buttons and dock fold-out titles; Source Sans 3 for everything else; Georgia/system fallbacks; minimum 11 px; map labels 11-14 px, capitals bold |
| Spacing | 4 px base, dock padding 20 px, controls 36-38 px high (44 px on touch layouts) |
| Motion | Army glide at most 400 ms; camera ease at most 500 ms; both skippable and disabled under `prefers-reduced-motion` |

Authored art only: coastlines and terrain come from the project's own Mediterranean pipeline; icons, banners and marks are drawn for this project; no original-game assets, extracts or screenshots appear in any public artifact ([artifacts.md](../artifacts.md)).

## 3. Behaviour rules

1. **Camera never moves itself.** It moves only on `C` (centre selection), `Home` (capital), `F` (fit), `Space` (next idle army), `N`/`P` (events), a report or realm link, a minimap click, or when the report opens with a decision that blocks play. `Backspace` returns to the previous camera.
2. **Inspect, select, preview, issue** as table in [web-interface.md 3.3](web-interface.md#33-inspect-select-preview-issue). Only own forces change selection; only `Enter` or a second click on a previewed destination changes the game.
3. **Zoom stops** L1 (about 2.8 px per tile) to L4 (48+); layer table in [web-interface.md 3.2](web-interface.md#32-what-appears-at-each-zoom-level); zoom is anchored under the pointer.
4. **End turn** has no confirmation dialog. Undo covers the current turn only. After End turn, a progress strip names each nation as it plays; the map is static; `Esc` skips only the display.
5. **Report** ranks events by whether they involve you, happen near you, or happen elsewhere. Minor events fold with a count. AI command summaries, seat handoffs and fleet launch bookkeeping stay in that folded list without map pins. History shows the turn and action for the last ten reports. The selected report drives the list, map pins and stepping. Its pins remain when the report closes and clear when End turn begins.
6. **Battles** appear as report cards (forces, outcome, losses, place). A battle against the human that blocks play is a decision event.
7. **Declaring war** and any order that triggers it are explicit and confirmed with consequences listed. The warning names the nations that will enter the war and any trade or alliance agreements that will end. Alliance proposals and incoming offers warn about inherited wars before confirmation. The dock checks combat legality before offering a confirmation and shows the reason for a refused attack.
8. **Destinations are selected on the map.** With an army selected, click or tap a nearby empty fleet to offer **Embark army** or **Select fleet**. For a fleet with an army aboard, **Choose landing tile** highlights valid land tiles. Select one and choose it again or confirm **Land army** in the dock.

## 4. Acceptance criteria

Each criterion is observable in Chromium (manual check, or a browser test where noted). IDs are referenced from the flow image.

### Start and opening
- **AC-01** S1 lists every shipped campaign as a card with map thumbnail, brief of at most three lines and seat count; the seat chooser defaults to Rome; **Continue** appears if and only if an autosave or slot exists for some campaign and shows nation, turn and year. **Load a saved game** opens a load-only panel that lists the saves that exist, grouped by campaign, and **Import save file** there opens the campaign the file names; loading from the panel starts no new game. *(browser test)*
- **AC-02** After **Begin**, the map screen is interactive, from a cold load, within 10 seconds on a mid-range laptop (target; measure and record), with a progress line visible after 1 second.
- **AC-03** On the first interactive frame the camera is at Local zoom centred on the player's capital; the capital's name and the idle army are visible and no text is under 11 px, with no user input.
- **AC-04** The Realm dock shows the capital and idle armies and fleets with their location and remaining moves. Other towns with empty production are available in a collapsed list with a count. Selecting a list entry preserves the camera. **Show** or `C` centres it.

### Map
- **AC-05** Wheel zoom keeps the world point under the pointer within 2 px of its pre-zoom position; layer visibility at L1-L4 matches the table in [web-interface.md 3.2](web-interface.md#32-what-appears-at-each-zoom-level). *(browser test)*
- **AC-06** Drag pans; pan is clamped to the world frame; `F` shows the whole 400 x 220 map with only the deliberate frame margin around it; the minimap viewport rectangle matches the main view within one tile. *(browser test)*
- **AC-07** `C` centres the selection; `Backspace` restores the previous camera exactly (position and zoom), including after a report jump. *(browser test)*
- **AC-08** Camera position and zoom are identical before and after hover, select, issue, End turn and opening the report; the one exception is rule 1's blocking decision. *(browser test)*
- **AC-09** At L2 and L3 centred on Messana in the Classical campaign (Italy test case: Rhegium region in the 500 BC campaign), no two city labels overlap and no label overlaps a force icon of the selected object. *(browser test: bounding boxes)*
- **AC-10** Every playable nation has its own mark. Its colours are the world's own, as the desktop draws them (`colorHex` for the field, `glyphColorHex` for the figure; the owner's decision of 2026-12-22, [#2170](https://github.com/diegoami/imperial_conquest_2/issues/2170)). In the authored worlds those are the browser's v0.13.0 sixteen-swatch palette, and the script fails when any two nations of a world are closer than 8 under simulated protanopia or deuteranopia ([#2177](https://github.com/diegoami/imperial_conquest_2/issues/2177)). In the desktop's Classical world they are the original's own colours, which that threshold does not describe (two pairs share a field colour, as in the original); there the script reports the distances and the mark tells those nations apart.

### Orders
- **AC-11** For a selected army, the shaded reach set equals the set the engine considers reachable this turn, and the previewed cost equals the engine's path cost, over a sample of at least 20 tiles including forest, mountain and coast. *(browser test against the engine)*
- **AC-12** After issuing a previewed move, moves remaining in the dock equal moves before minus previewed cost, and the resulting canonical save text equals the one produced by the CLI from the same scenario, seed and commands (extends the existing browser proof). *(browser test)*
- **AC-13** Hovering a sea tile with an army selected shows a prohibited cursor, a red tile and a one-line cause with its remedy; clicking it issues no command, leaves the save text unchanged and keeps the selection. *(browser test)*
- **AC-14** A tile holding two or more forces shows a count badge; its picker lists every force; enemy entries have no order buttons.
- **AC-15** Undo (`Ctrl+Z`) after a move returns the save text to its value before the move; Undo is unavailable after End turn. *(browser test)*

### Turn and report
- **AC-16** **End turn** shows the number of idle armies; `E` and the button end the turn with no dialog; the progress strip appears within 300 ms and lists nations in play order; `Esc` skips the strip and the save text is identical to not skipping. *(browser test)*
- **AC-17** The report lists every event the engine produced for the turn: the count of listed plus folded events equals the engine's event count for that turn; pin numbers match list numbers. *(browser test)*
- **AC-18** `N` and `P` step events, and the camera eases in at most 500 ms. The open report reveals and highlights the selected event, including folded events. `Backspace` restores the previous camera. Pins remain after the report closes and clear on the next End turn. *(browser test)*
- **AC-19** Decision events open their own panel for diplomacy or city inspection. Each battle card shows the forces, outcome and losses and links to the location. **Inspect** on a siege card opens the city dock. Accepting or declining an offer issues the engine's typed command and shows its result.

### Save and return
- **AC-20** The game autosaves at each turn start; reloading the page and choosing **Continue** returns to the same turn with canonical save text identical to before reload. Browser slots also restore the camera, selection and idle forces from their saved UI preferences. *(browser test)*
- **AC-21** Three named slots per campaign; slots of different campaigns never collide; **Export** downloads a file in the engine's native save format; **Import** of that file restores identical state; a file from another campaign or version is refused with a plain-language reason.

### Layout, access, assets, performance
- **AC-22** At 1280 x 720, 1024 x 640 and 768 x 1024 the layouts follow [image 07](web/07-narrow-and-touch.svg): no horizontal page scroll; the dock is a slide-over below 1100 px and a bottom sheet below 800 px; `Esc` closes it. *(browser test: screenshots)*
- **AC-23** Campaign commands are reachable by mouse, touch and keyboard. Focus is always visible. The dock, menu and report expose roles and labels, and the report is also a plain text list. An automated accessibility scan (axe) finds no serious or critical violations.
- **AC-24** On a touch device: tap selects, tap the preview again commits, pinch zooms, two-finger drag pans, targets are at least 44 px; phone widths load, save and export without breakage.
- **AC-25** A CI scan of the published site finds none of the original game's files or derived data, and every shipped image has a provenance line in the repository.
- **AC-26** Pan and zoom stay at or above 30 frames per second on a mid-range laptop with the full 400 x 220 map and about 300 forces. *(measure and record)*

### Look and sound (v0.14.0)
- **AC-28** Every marker's field is centred on its tile and its size follows the desktop's tier: a capital is the largest city marker, a town of under 25,000 is smaller than one of 25,000 or more, and an army or fleet grows with its troops or ships at the desktop's boundaries. *(browser test: marker boxes against the saved state)*
- **AC-29** The ten authored sound cues are served as audio and played through the desktop's cue lists: a human-owned move sounds one step per tile and a computer-owned move is silent; battles, captures, failed sieges, sunk fleets and conquests sound for every seat; a displayed tactical battle sounds its exchanges; a cue for a key that is still playing is dropped rather than restarted; the Sound setting turns everything off and is remembered across a reload. *(browser test)*

### Whole-experience check
- **AC-27** Three first-time testers, given no instructions beyond "play Rome", each within 10 minutes: find Rome, move an army, end a turn, name one event from the report, save and return. Record time per step and where each hesitated; two of three must succeed unaided for the design to be accepted, and any step all three fumbled returns to design.

The owner moved AC-27 to post-release follow-up for v0.13.0 on 2026-12-14. See the [release plan](../release-plan.md#222-v0130-playable-web-application).

## 5. Out of scope for v0.13.0

Tactical battle board; replay of AI movement; custom rules and random maps in the browser; cloud saves; phone layout; statistics screens; parchment map skin (kept possible by separating the map layer from the dock).

## 6. Hand-off notes for implementers

- Build order that retires risk first: map renderer with the four zoom stops and label placement (AC-05 to AC-09), then selection, preview and issue (AC-11 to AC-15), then the turn loop and report (AC-16 to AC-19), then saves (AC-20, AC-21), then layout and access (AC-22 to AC-24).
- The engine command families (armies, battle, city orders, diplomacy, economy, naval, recruitment) already exist; confirm each against the browser session before surfacing it, and file bugs rather than patching engine files from UI tasks.
- Task issues under #1905: W1 shell [#1918](https://github.com/diegoami/imperial_conquest_2/issues/1918), W2 map [#1919](https://github.com/diegoami/imperial_conquest_2/issues/1919), W3 orders [#1920](https://github.com/diegoami/imperial_conquest_2/issues/1920), W4 turn and report [#1921](https://github.com/diegoami/imperial_conquest_2/issues/1921), W5 start and Realm [#1922](https://github.com/diegoami/imperial_conquest_2/issues/1922), W6 saves [#1923](https://github.com/diegoami/imperial_conquest_2/issues/1923), W7 nation marks [#1924](https://github.com/diegoami/imperial_conquest_2/issues/1924), W8 layout and access [#1925](https://github.com/diegoami/imperial_conquest_2/issues/1925), W9 release checks [#1926](https://github.com/diegoami/imperial_conquest_2/issues/1926).
- Quality measurement tasks (AC-02, AC-26, AC-27) belong to the release checklist, not to individual UI tasks.
- Recruitment, mobilization, fortification and shipbuilding are playable in v0.13.0.
- Decided 2026-11-29: heraldic marks are **initials in a shield or roundel** in the nation's hue, no emblems ([#1924](https://github.com/diegoami/imperial_conquest_2/issues/1924)). The owner notes the desktop game has the same distinguishability problem.
