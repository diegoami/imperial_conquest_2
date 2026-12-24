# Browser release checklist

## Published files

Build the Release browser artifact and scan its published directory. On a machine that published before, delete `web/IC2.Web/bin` and `web/IC2.Web/obj` first when a package version has changed since.

```text
dotnet publish web/IC2.Web/IC2.Web.csproj -c Release -o rendered/web-proof
node scripts/check-web-publish.mjs rendered/web-proof/wwwroot
```

The browser package contains the [public authored campaign catalog](../web/README.md#campaign-catalog), the compiled engine and Blazor runtime, the War Room HTML, CSS and JavaScript, and the authored tactical ground and unit BMPs. Campaign card thumbnails, map terrain and marks are drawn in Canvas. The [map data and art notes](../web/README.md#map-data-and-art) and [battle art inventory](../web/README.md#battle-art) identify their sources. The Pages job also verifies the observer shell. Its recording poster is served from the existing observer release and has the [observer recording provenance](observer-recordings.md).

The scan also reads the product version of every shipped framework assembly and compares it with what `web/IC2.Web/obj/project.assets.json` resolves. An incremental publish on a machine whose `obj` predates a package bump ships the older assemblies: on 2026-12-20 one such publish shipped all 198 framework assemblies at 10.0.15 for a project on 10.0.16, and the scan of the time passed ([#2054](https://github.com/diegoami/imperial_conquest_2/issues/2054), F8, fixed in [#2142](https://github.com/diegoami/imperial_conquest_2/issues/2142)). The two workflows publish from a clean checkout, so this guards local publishes and a reused workspace.

## Load time and frame rate

```text
dotnet publish web/IC2.Web/IC2.Web.csproj -c Release -o rendered/web-proof
python -m http.server 8765 --bind 127.0.0.1 --directory rendered/web-proof
node scripts/check-web-performance.mjs http://127.0.0.1:8765/wwwroot/ rendered/web-proof-tests rendered/performance.json --gate
```

Any free port works; 8765 is taken by other applications on some machines.

The receipt records cold navigation, time from Begin to the first interactive map, time from Begin to the visible preparation line, and frame timing while panning and zooming a 400 × 220 Classical map with 300 test forces. The tactical case measures selection response and three animated placements on a 14 × 12 board with 40 visible authored sprites. Its synthetic save keeps both armies in their placement rows and uses a 0.9-second attack pause to provide a repeatable motion sample. If startup takes more than one second, the check requires the preparation line to appear within that first second. The CI artifact includes the measured browser receipt and screenshots.

The script measures three times. At the top of the receipt each metric is the best of the three runs: the quickest startup, the smoothest map and the steadiest board. `attempts` holds every run, and `browserChannel` names the browser channel when `IC2_BROWSER_CHANNEL` is set. With `--gate` the best of three must stay within 10 seconds from Begin and at least 30 frames per second for both map interaction and tactical playback.

Run the gate on an idle machine. One low run is noise. Three low runs describe the machine at that hour, not the build: on one laptop the same publish measured 3.6 seconds and 57 frames per second in one hour, and 13 seconds and 20 frames per second in another, with nothing else running (#2137). Rerun it later and keep every receipt.

The release-candidate build of 2026-12-04 (main, with #2040-#2041) on the local i9-14900HX workstation (Chromium 141, Windows, 1440 x 900) recorded 6.8 seconds of cold navigation, 3.4 seconds from Begin to the first interactive map, the preparation line at 13 ms, and 59 frames per second (the display's vsync cap) with a 16.8 ms 95th-percentile frame time — passing both gates. [Local browser receipt](../artifacts/browser/v0.13.0/local-performance.json)

Linux Chromium in CI records the same measurements for browser changes. A v0.13.0 CI run measured 4.29 seconds of cold navigation, 2.35 seconds from Begin and 60 frames per second on the map, with a 16.8 ms 95th-percentile frame time. [Linux browser run](https://github.com/diegoami/imperial_conquest_2/actions/runs/46222204172/job/141219221395)

## End turn progress

Browser proof checks the full AI seat order and the camera while the progress strip plays. It compares the canonical save after skipping the display with the save after letting it finish.

On the Windows development workstation, Edge showed the first progress frame in 9–11 ms after activating End turn in the Italy and Classical openings at 1440 × 900. The full strip matched all 11 Italy and 15 Classical AI seats in the engine's recorded order. With Escape, the display stopped after its first nation and each campaign wrote the same canonical save. The camera stayed still in all four runs. [Measured build](https://github.com/diegoami/imperial_conquest_2/commit/d60eea3e988a01d050de380d523dc4dbf0b24035)

## First-time play sessions

The owner deferred these sessions until after the v0.13.0 release on 2026-12-14. Track the results in [#1926](https://github.com/diegoami/imperial_conquest_2/issues/1926).

Run three independent ten-minute sessions on clean browser profiles. Give each participant only the instruction **Play Rome**. Keep the observer silent and record elapsed time from launch, the step reached, where the participant hesitated, and whether the step required help. Do not reuse a participant who has seen the build.

| Participant | Find Rome | Move an army | End turn | Name a report event | Save and return | Hesitations or help |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | | | | | | |
| 2 | | | | | | |
| 3 | | | | | | |

Two of the three must complete all steps unaided within ten minutes. A step that all three miss returns to design. Record the build commit and browser alongside the results.
