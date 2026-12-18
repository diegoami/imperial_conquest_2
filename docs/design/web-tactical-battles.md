# Web tactical battles

Owner request [#2055](https://github.com/diegoami/imperial_conquest_2/issues/2055) · [Track A #2056](https://github.com/diegoami/imperial_conquest_2/issues/2056). This brief extends the [War Room](web-brief.md) campaign flow. The owner assigns the release.

## Enter, fight, return

- A legal tactical field attack on the map or an AI attack on a human army opens a focused battle screen. Retain the campaign camera, keep the map static during the AI lap, and suspend campaign input while the board or result is active. The engine selects eligible field battles and retains instant resolution for sieges, naval battles, AI versus AI, and field battles ineligible for the board. The field-battle default and Settings option need an owner decision.
- Show a 14 × 12 board with a stable attacker-top, defender-bottom orientation. Show both forces, who's placing or moving, and the half-round. Project all 40 engine slots, including unplaced and unavailable units. Label the board, units and coordinates. Alongside the board, show selected unit details, Unit moves, Friendly units, Enemy units and a readable exchange log.
- Select an own unit and choose a cell to place it or move. Target an enemy for melee, resolved on End half-round, or choose Shoot for an immediate ranged order. Offer Clear selection, End half-round, Computer general, confirmed Surrender, and Undo where the engine permits it. Use the existing engine selection, cancellation and order paths. Give rejected orders a readable reason. Expose all actions through visible controls and keyboard entry. Right click can remain a shortcut where it matches desktop.
- Present movement, attacks, routs and losses from the engine timeline, with separate shot and attack pauses, Skip playback and reduced-motion support. Skipping and reduced motion render the same final state and retain the log. Use Parchment, Dark, High contrast and Slate blue. Distinguish allegiance and targeting with shapes or labels as well as color.
- The result shows both forces, outcome, start and finish troops, losses, and captured money or supplies when applicable. Continue acknowledges the result. Undo on the result is available only when allowed by the session. Acknowledge and tactical conclusion can return another board, resume the AI lap, or lead to the normal map report, peace offer and seat-fall flows. Do not issue a second campaign End turn to resume the lap. Turn-start treasury, idle forces and autosave update only when a new human turn is reached.

## Save and resume

The engine save command is authoritative. Faithful permits eligible saves at any point in a battle and reruns half-round setup on reopen. Improved permits save at half-round start and restores exactly. This is the approved preset split from [#496](https://github.com/diegoami/imperial_conquest_2/issues/496). Resume from the engine's live battle view and initial timeline, even when the current field-battle preference is Instant.

The engine refuses save during a suspended AI lap, at an unacknowledged undoable result, and while a blocking peace treaty offer remains unanswered. A refused save must leave existing slots and downloads intact. Recommend preserving turn-start autosave and supporting named slots and native file export/import at engine-permitted points in a human-initiated battle. Autosave frequency and file exchange scope need owner approval. Both public web campaigns use the Faithful save policy. Exercise Improved through a proof-only opening using production rules and exclude it from the public package.

## Reference and decisions

The private v1.01 manual, chapter 7, **The tactical battle screen** and **After the battle**, supplies the board orientation, placement workflow, three rosters, placement and combat screenshots, shot and attack pauses, and the acknowledged result. The browser adapts those workflows to the War Room with visible Shoot and Clear controls for touch and keyboard. Preserve the preset policy and [T267 tactical Undo](../tasks/T267.md) where allowed by the engine. See the [private reference entry point](../operating-guide.md#original-game-ui-reference-private) and the [manual audit](../investigations/manual-ui-reference-audit.md). All public visuals must be project-authored.

Owner decisions pending:

1. Tactical by default with Instant in Settings, or another default/option. The recommendation is Tactical with Instant available.
2. Ship the authored battle BMP subset with a publish allowlist and provenance, or draw battle pieces in Canvas. Both use the same accessible board and controls.
3. Choose mid-battle autosave and native Export/Import scope at engine-permitted points. Saving a suspended AI lap would require a separate engine contract.
4. Choose whether phones below the existing AC-22 widths need full battle play, including board pan and zoom, or the AC-24 load/save/export baseline. Desktop and tablet battle play includes mouse, keyboard and touch, no page overflow, and 44 px touch controls.

## Proof

Use [canonical browser and CLI proof](../../.github/workflows/web-proof.yml) from the same scenario, preset, seed and orders. Cover player and AI entry, placement, movement, melee, shooting, Computer general, Surrender, Undo, result acknowledgment, resumption, both save policies, and presentation skip. Preserve web AC-08 and AC-15–26 where affected. Run the full solution build and regression suite and retain automated receipts. Independent review and visual sign-off belong to the owner.

The [task catalogue](../task-catalogue.md) links the implementation contracts in dependency order.
