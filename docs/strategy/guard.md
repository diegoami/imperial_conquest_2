# Guard with Focus v3

Guard runs in live Focus v3 observer campaigns. No player switch is needed. Quick battles, other generals and historical showcase rules (legacy map peace) keep their previous decisions. Stored order replay bypasses the planner. Starting the same seed under current rules can produce a different campaign. New observe-strategist headers identify Guard separately from the older experimental player named strategist-guarded.

## What changes

* A threatened recruiter or ferry party first tries to join the largest reachable safe partner with no moves left and room for both forces. Otherwise it seeks the cheapest safe step. If trapped it compares a retreat with a counterattack. An attack needs at least 35% estimated win probability and better expected troop retention than retreat.
* Before a siege the planner estimates 1–15% attrition from the two visible strengths. It rejects positions where the depleted army has under 55% estimated win probability or under 25% expected retention against a nearby opponent. The gathered assault target remains exempt.
* Direct treasury transfers require a neighbouring friendly or non-hostile town. Fleet transfers are unchanged. This is a planner constraint. Engine eligibility remains tracked in [#2280](https://github.com/diegoami/imperial_conquest_2/issues/2280).

## Reproduce the comparison

The [lab replication](https://github.com/diegoami/open_imperial_conquest_lab/tree/main/results/issue-6) compared Guard to the same local payment rule alone. Across 240 pairs field army losses per 100 rounds went from 2.966 to 2.401. Desertions rose, and Macedonia finished with fewer cities. The comparison does not isolate the effect of replacing unrestricted payments in earlier live games. Ordinary field army recovery and experimental recruitment schedules are excluded.

Run in the repository root with fresh output paths.

```sh
dotnet test tests/IC2.Host.Tests --filter FullyQualifiedName~Guard_reproduces
dotnet run -c Release --project tools/Experiments -- observe-strategist --seat ptolemaic --seed 31181970 --information player --battles focus-v3 --computer-battles formula --repeat-turn on --out guard.jsonl --verify-orders guard.orders
```

The Macedonia regression checks 298 orders and the final state hash. The Ptolemaic reference reaches 334 cities in round 348 with 7,052 orders and hash `56efd4a6b3e13f449da9d84e7fdc58e7d752a245afb4c6de7c52597f4089440a`. The second session checks each step independently using the recorded orders.

## Advance fleet experiment

The separate [advance fleet trial](https://github.com/diegoami/open_imperial_conquest_lab/blob/main/results/issue-32/README.md) under quarterly pay found 9 wins against 11 and 31 lost seats against 30 in 110 development pairs. Only four of thirteen advance orders carried a passenger. The independent confirmation seeds were left unused. Live Guard keeps its ordinary ferry scheduling, including advance construction when a land campaign is nearly finished.

To inspect the decision log, add `--trace decisions.log` to the observer command above. The trace is separate from the order journal used for verification.
