# Browser release checklist

## Published files

Build the Release browser artifact and scan its published directory.

```text
dotnet publish web/IC2.Web/IC2.Web.csproj -c Release -o rendered/web-proof
node scripts/check-web-publish.mjs rendered/web-proof/wwwroot
```

The browser package contains the authored Italy and Classical campaign inputs, the compiled engine and Blazor runtime, and the War Room HTML, CSS and JavaScript. Campaign card thumbnails, map terrain and marks are drawn in Canvas. The [map data and art notes](../web/README.md#map-data-and-art) identify their sources. The Pages job also verifies the observer shell. Its recording poster is served from the existing observer release and has the [observer recording provenance](observer-recordings.md).

## Load time and frame rate

Use a cold Chromium browser context and a Release build served under a subpath. Start the Classical campaign as Rome. Run the performance check on the release laptop, record the hardware, OS, browser, viewport and output, and run with `--gate` for acceptance.

```text
node scripts/check-web-performance.mjs http://127.0.0.1:8765/wwwroot/ rendered/web-proof-tests rendered/performance.json --gate
```

The receipt records cold navigation, time from Begin to the first interactive map, time from Begin to the visible preparation line, and frame timing while panning and zooming a 400 × 220 Classical map with 300 test forces. If startup takes more than one second, the check requires the preparation line to appear within that first second. The performance targets are at most 10 seconds from Begin and at least 30 frames per second. The CI artifact includes a browser receipt and screenshots at the three target layout sizes.

The local i9-14900HX workstation recorded 4.32 seconds from cold navigation, 2.52 seconds from Begin and 144 frames per second, with a 7.4 ms 95th-percentile frame time. Run the same check on the representative release laptop. [Local browser receipt](../artifacts/browser/v0.13.0/local-performance.json)

Linux Chromium in CI recorded 4.29 seconds from cold navigation, 2.35 seconds from Begin and 60 frames per second, with a 16.8 ms 95th-percentile frame time. [Linux browser run](https://github.com/diegoami/imperial_conquest_2/actions/runs/46222204172/job/141219221395)

## End turn progress

Browser proof checks the full AI seat order and the camera while the progress strip plays. It compares the canonical save after skipping the display with the save after letting it finish.

On the Windows development workstation, Edge showed the first progress frame in 9–11 ms after activating End turn in the Italy and Classical openings at 1440 × 900. The full strip matched all 11 Italy and 15 Classical AI seats in the engine's recorded order. With Escape, the display stopped after its first nation and each campaign wrote the same canonical save. The camera stayed still in all four runs. [Measured build](https://github.com/diegoami/imperial_conquest_2/commit/d60eea3e988a01d050de380d523dc4dbf0b24035)

## First-time play sessions

Run three independent ten-minute sessions on clean browser profiles. Give each participant only the instruction **Play Rome**. Keep the observer silent and record elapsed time from launch, the step reached, where the participant hesitated, and whether the step required help. Do not reuse a participant who has seen the build.

| Participant | Find Rome | Move an army | End turn | Name a report event | Save and return | Hesitations or help |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | | | | | | |
| 2 | | | | | | |
| 3 | | | | | | |

Two of the three must complete all steps unaided within ten minutes. A step that all three miss returns to design. Record the build commit and browser alongside the results.
