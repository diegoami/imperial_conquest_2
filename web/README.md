# Browser runtime proof

This is the first implementation for [v0.13.0](https://github.com/diegoami/imperial_conquest_2/issues/1905). The Blazor WebAssembly app calls the production `GameSession` in the browser. It loads the authored Italy, 500 BC campaign for Rome with seed 42. Use **Zoom in** to inspect tiles, drag or scroll to pan, and **Fit map** to see the whole campaign again. Use the map or coordinate fields to set a destination, submit the move, then end a turn. Save and Reload use one browser-local slot and the engine's native save format.

## Run locally

From the repository root:

```text
dotnet publish web/IC2.Web/IC2.Web.csproj -c Release -o rendered/web-proof
python -m http.server 8765 --bind 127.0.0.1 --directory rendered/web-proof
```

Open `http://127.0.0.1:8765/wwwroot/`. The publish output is a static site. Keep the trailing slash when testing under a hosting subpath.

The **Browser proof** workflow publishes the static files, runs the native CLI with the same scenario, seed and orders, then compares the full canonical save text before and after reload in Chromium. It uses an authored campaign and requires no private fixtures.

## Publish the preview

The manual **Publish GitHub Pages** workflow packages the spectator page at the site root and the browser prototype at [`/play/`](https://diegoami.github.io/imperial_conquest_2/play/) in one Pages artifact. Supply the generation from the live spectator manifest to retain the same recording. Pages deploys those files to the repository's existing site. No recording step is part of this workflow.

The interface for the playable release is designed in [`docs/design/web-brief.md`](../docs/design/web-brief.md) with mockups in [`docs/design/web/`](../docs/design/web/08-annotated-screen-flow.svg); this proof's screen layout is disposable.

This proof covers one strategic turn flow. Scenario selection, tactical battle controls and save import/export are decisions for the first playable web release.
