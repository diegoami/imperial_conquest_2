# Open Imperial Conquest in the browser

The Blazor WebAssembly app calls the production `GameSession` in the browser. It opens with a live Strategist demo. Select **Play a campaign** to choose a campaign and nation, then select **Begin** or **Continue**. The campaign picker defaults to Rome. The Realm dock shows idle forces and the capital. Open **Towns without orders** to browse the other towns with empty production. Select an entry to inspect it, or choose **Show** to centre the map. Use the wheel to zoom under the pointer, drag to pan, or click the minimap to centre on a location. **F** fits the map, **C** centres the selection, **Home** centres the capital, and **Backspace** returns to the previous view. Click a destination once to preview it, then click it again or press **Enter** to move. **Ctrl+Z** undoes the last action in the current turn. Select one of your cities and open **Town orders** to recruit troops, fortify, or build a fleet in port.

The browser autosaves at each turn start. **Save** writes the first named slot. **Menu** shows the autosave, all three slots, and file import and export. Continue restores the saved camera and selection. Export downloads the native engine save text. Slot names, camera and selection are stored separately in the browser.

During play, **Settings → Human field battles** switches between **Tactical** for the battle board and **Instant** for quick results. The campaign bar keeps **GitHub Pages** and **Download** visible and opens both in separate tabs.

Below 1100 px, use **Dock** to open the panel over the map. Below 800 px, it opens as a bottom sheet. On a touch screen, tap to select or preview, tap the destination again to issue the order, and use two fingers to pinch or drag. With keyboard focus on the map, use the arrow keys to place the cursor and **Enter** to select or order at that tile.

The command strip below the map has buttons for zoom, fit, centring, capital, previous view, the next idle army, Undo and report navigation. The top bar and selection dock use labelled icons for campaign and unit orders.

## Run locally

From the repository root. If a package version has changed since the last publish on this machine, delete `web/IC2.Web/bin` and `web/IC2.Web/obj` first: an incremental publish keeps shipping the older assemblies, and the [publish scan](../docs/web-release-checklist.md#published-files) refuses them.

```text
dotnet publish web/IC2.Web/IC2.Web.csproj -c Release -o rendered/web-proof
python -m http.server 8765 --bind 127.0.0.1 --directory rendered/web-proof
```

Open `http://127.0.0.1:8765/wwwroot/` for the live demo, or add `?play=1` to open the campaign picker directly. The demo starts Carthage on seed 58172. Choose another nation on the map or add `?demo=greece` to watch a different [verified opening](../docs/strategy/README.md). Strategist v3 uses Focus v3 under human rules against the original Computer general. The campaign map shows the results of tactical battles. The publish output is a static site. Keep the trailing slash when testing under a hosting subpath. [Live observer guide](../docs/strategy/live-observer.md)

The **Browser proof** workflow publishes the static files and checks map zoom, pan, minimap, camera history and label layout in Chromium. It runs the native CLI with the same scenario, seed and orders, then compares the full canonical save text before and after reload. It uses an authored campaign and requires no private fixtures.

### Campaign catalog

The public browser chooser offers 20 openings across Italy, the Mediterranean, the Near East, Persia, the Diadochi, India and China. **Classical Faithful, 270 BC** and **Classical Improved, 270 BC** use the authored Mediterranean terrain and fifteen regular powers with the corresponding desktop preset rules and victory conditions. The separate historical 270 BC opening retains its barbarian arrivals. **Desktop Classical Faithful** and **Desktop Classical Improved** are the desktop game's own Classical world, with 334 cities and sixteen nations, so desktop saves of those two campaigns open here. By the owner's decision of 2026-12-20 ([#2163](https://github.com/diegoami/imperial_conquest_2/issues/2163)) that world's data, parsed from the original game's data file, is part of the public package; every other opening is authored data. Each opening uses its own rules, nation roster and save slots. The chooser draws previews from each world's terrain and loads full campaign inputs when you start or restore an opening. By the owner's decision of 2026-12-22 ([#2174](https://github.com/diegoami/imperial_conquest_2/issues/2174)) the list opens on **Desktop Classical Faithful** and shows both Italy campaigns last; the desktop's New Game cards follow the same rule.

The [catalog generator](../scripts/generate-web-campaign-catalog.mjs) holds the public allowlist and uses the scenario records, terrain and [campaign guides](../docs/campaign-guides.md) to generate the catalog and package input list. Run `node scripts/generate-web-campaign-catalog.mjs` after changing those inputs. Browser proof checks the catalog and opens every public campaign.

## Map data and art

The browser's chrome uses the desktop game's colour schemes — Parchment (the desktop default), Dark "Bronze Night", High contrast and Slate blue, selectable under **Menu → Colour scheme**; a first-time visitor follows the system's light or dark preference, the choice persists, and the map terrain keeps its colours in every scheme. The lettering is the desktop's (Cinzel and Source Sans 3, shipped from `wwwroot/fonts` under their OFL licence) with its bevelled buttons. Pieces follow the desktop game's Unit map conventions: a house on a square plate marks a town, a temple marks a capital, a soldier with spear and shield on a round token marks an army — so an army never reads as a town — and a galley in a hull with a keel marks a fleet. Each field is filled with its nation's own colours from the world, as the desktop draws them (`colorHex` for the field, `glyphColorHex` for the figure, or the desktop's luminance fallback), shaded like the desktop markers — top lightened, bottom shaded, dark edge and drop shadow — with the nation's initials kept in a separate coloured badge at every zoom. The desktop's Classical world carries the original game's colours; the authored worlds carry the browser's v0.13.0 sixteen-swatch palette, checked so that any two nations of a campaign stay at least 8 apart under simulated protanopia and deuteranopia ([#2177](https://github.com/diegoami/imperial_conquest_2/issues/2177)). A marker is centred on its tile and drawn at the desktop's size tier (towns at 25/50/100 thousand, a larger capital, armies at 25,000/50,000 troops, fleets at 25/50 ships), and a force standing on a city sits on the city's lower right. These are the owner's decisions of 2026-12-22 ([#2167](https://github.com/diegoami/imperial_conquest_2/issues/2167), [#2168](https://github.com/diegoami/imperial_conquest_2/issues/2168), [#2170](https://github.com/diegoami/imperial_conquest_2/issues/2170)).

The game plays the desktop's ten authored sound cues ([`wwwroot/sfx`](IC2.Web/wwwroot/sfx), generated into the authored pack by `scripts/generate-authored-assets.py`) through the desktop's own cue lists: your own army and fleet steps, every nation's battles, captures, failed sieges, sunk fleets and conquests, and the exchanges of a displayed tactical battle. **Menu → Sound** turns them off, and the choice is remembered by the browser ([#2169](https://github.com/diegoami/imperial_conquest_2/issues/2169)).

Click a piece to inspect it. The dock uses the desktop information model for city, army and fleet details, including cargo and the visibility rules for foreign forces. Right-click your army for its unit list, or right-click a city for its available mercenaries. The **Units** and **Mercenaries** buttons open the same views on touch or keyboard.

Select **Supply army** or **Supply fleet** to choose a nearby provider and transfer supplies or purse funds. Paid supplies show a cost before you buy. **Repair fleet** shows the cost and resulting condition before confirmation and uses the fleet's remaining moves.

The terrain and rivers come from [the authored Italy world](../data/worlds/italy-500bc.json) and its companion terrain grid. [The browser renderer](IC2.Web/wwwroot/map.js) draws the map symbols and relief in Canvas with the desktop game's world-preview terrain colours. Territories are not coloured: land keeps its terrain colour at every zoom, with no nation wash and no border lines, on the map or the minimap. City influence still shows in the tile details, assigned to the nearest city by land distance. City and force markers display their actual nations, and the minimap shows one dot per city in its owner's colour. This world has no road layer.

### Battle art

The browser packages the ground and three unit sizes from the [authored asset pack](../assets/packs/authored/manifest.json). The source is each matching file under `assets/packs/authored/battle/`. The pack was produced by the [authored asset generator](../scripts/generate-authored-assets.py) from the project's art prompts and the asset specification. The browser decodes the BMPs and applies the desktop battle palette's three colour substitutions. Shape and screen-reader labels distinguish the player's forces and the enemy.

| Published file under `battle/` | Authored pack contents |
| --- | --- |
| `ground.bmp` | Battlefield grass tile |
| `unit_archers_small.bmp`, `unit_archers_medium.bmp`, `unit_archers_large.bmp` | Archers |
| `unit_heavy_cavalry_small.bmp`, `unit_heavy_cavalry_medium.bmp`, `unit_heavy_cavalry_large.bmp` | Heavy cavalry |
| `unit_heavy_chariot_small.bmp`, `unit_heavy_chariot_medium.bmp`, `unit_heavy_chariot_large.bmp` | Heavy chariots |
| `unit_heavy_infantry_small.bmp`, `unit_heavy_infantry_medium.bmp`, `unit_heavy_infantry_large.bmp` | Heavy infantry |
| `unit_light_cavalry_small.bmp`, `unit_light_cavalry_medium.bmp`, `unit_light_cavalry_large.bmp` | Light cavalry |
| `unit_light_chariot_small.bmp`, `unit_light_chariot_medium.bmp`, `unit_light_chariot_large.bmp` | Light chariots |
| `unit_light_infantry_small.bmp`, `unit_light_infantry_medium.bmp`, `unit_light_infantry_large.bmp` | Light infantry |

The [publish scan](../scripts/check-web-publish.mjs) compares the packaged images byte for byte with this authored pack, including any compressed copies.

## Publish the preview

The manual **Publish GitHub Pages** workflow redirects the site root to the [campaign chooser at `/play/?play=1`](https://diegoami.github.io/imperial_conquest_2/play/?play=1) and serves the [recorded campaigns at `/watch/`](https://diegoami.github.io/imperial_conquest_2/watch/). Supply the generation from the live recording manifest. Use `game_ref` to build a published tag or a specific commit.

The [browser design brief](../docs/design/web-brief.md) and [War Room mockups](../docs/design/web/08-annotated-screen-flow.svg) describe the playable release.

The [release checklist](../docs/web-release-checklist.md) covers published-file provenance, the performance receipt and the three first-time play sessions.

Movement reach and costs come from the engine on the current campaign snapshot. The **Browser proof** workflow compares the Rome opening's reachable tiles and costs with native CLI movement trials. End turn shows the nations in play order. **Esc** skips the display or closes the latest report. **N** and **P** step through report locations.

The browser uses sixteen map swatches and a unique initials mark for every nation in a campaign. The palette check simulates complete red- and green-cone absence with the Machado model, then measures the closest swatch pair in Oklab. The test requires a minimum ΔOK of 8 on a 0–100 scale. [Machado, Oliveira and Fernandes](https://pubmed.ncbi.nlm.nih.gov/19834201/) · [Oklab](https://bottosson.github.io/posts/oklab/)
