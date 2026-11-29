# Browser runtime proof

The Blazor WebAssembly app calls the production `GameSession` in the browser. It loads the authored Italy, 500 BC campaign for Rome with seed 42. Use the wheel to zoom under the pointer, drag to pan, or click the minimap to centre on a location. **F** fits the map, **C** centres the selected army, **Home** centres the capital, and **Backspace** returns to the previous view. Use the map or coordinate fields to set a destination, submit the move, then end a turn. Save and Reload use one browser-local slot and the engine's native save format.

## Run locally

From the repository root:

```text
dotnet publish web/IC2.Web/IC2.Web.csproj -c Release -o rendered/web-proof
python -m http.server 8765 --bind 127.0.0.1 --directory rendered/web-proof
```

Open `http://127.0.0.1:8765/wwwroot/`. The publish output is a static site. Keep the trailing slash when testing under a hosting subpath.

The **Browser proof** workflow publishes the static files and checks map zoom, pan, minimap, camera history and label layout in Chromium. It runs the native CLI with the same scenario, seed and orders, then compares the full canonical save text before and after reload. It uses an authored campaign and requires no private fixtures.

## Map data and art

The terrain and rivers come from [the authored Italy world](../data/worlds/italy-500bc.json) and its companion terrain grid. [The browser renderer](IC2.Web/wwwroot/map.js) draws the map symbols and relief in Canvas from the War Room design. The political wash approximates influence by assigning connected land tiles to the nearest city by land distance and using that city's current owner. City and force markers display their actual nations. This world has no road layer.

## Publish the preview

The manual **Publish GitHub Pages** workflow packages the spectator page at the site root and the browser prototype at [`/play/`](https://diegoami.github.io/imperial_conquest_2/play/) in one Pages artifact. Supply the generation from the live spectator manifest to retain the same recording. Pages deploys those files to the repository's existing site. No recording step is part of this workflow.

The [browser design brief](../docs/design/web-brief.md) and [War Room mockups](../docs/design/web/08-annotated-screen-flow.svg) describe the playable release.

This proof covers one strategic turn flow. The order preview and report tasks supply paths, reach shading and event pins. W7 covers the final nation palette and colour-vision checks.
