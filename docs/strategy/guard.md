# Guard with Focus v3

Guard runs in live Focus v3 observer campaigns. No player switch is needed. Quick battles, other generals and historical showcase rules (legacy map peace) keep their previous decisions. Stored order replay bypasses the planner. Starting the same seed under current rules can produce a different campaign. New observe-strategist headers identify Guard separately from the older experimental player named strategist-guarded.

## What changes

* A threatened recruiter or ferry party first tries to join the largest reachable safe partner with no moves left and room for both forces. Otherwise it seeks the cheapest safe step. If trapped it compares a retreat with a counterattack. An attack needs at least 35% estimated win probability and better expected troop retention than retreat.
* Before a siege the planner estimates 1–15% attrition from the two visible strengths. It rejects positions where the depleted army has under 55% estimated win probability or under 25% expected retention against a nearby opponent. The gathered assault target remains exempt.
* Direct treasury transfers require a neighbouring friendly or non-hostile town. Fleet transfers are unchanged. This is a planner constraint. Engine eligibility remains tracked in [#2280](https://github.com/diegoami/imperial_conquest_2/issues/2280).

## Reproduce the comparison

The [lab replication](https://github.com/diegoami/open_imperial_conquest_lab/tree/main/results/issue-6) compared Guard to the same local payment rule alone. Across 240 pairs field army losses per 100 rounds went from 2.966 to 2.401. Desertions rose, and Macedonia finished with fewer cities. The comparison does not isolate the effect of replacing unrestricted payments in earlier live games. Ordinary field army recovery and experimental recruitment schedules are excluded.

To reproduce the pre-preparation Guard reference, run at commit `ff613523` in the repository root with fresh output paths.

```sh
dotnet test tests/IC2.Host.Tests --filter FullyQualifiedName~Guard_reproduces
dotnet run -c Release --project tools/Experiments -- observe-strategist --seat ptolemaic --seed 31181970 --information player --battles focus-v3 --computer-battles formula --repeat-turn on --out guard.jsonl --verify-orders guard.orders
```

The Macedonia regression checks 298 orders and the final state hash. The Ptolemaic reference reaches 334 cities in round 348 with 7,052 orders and hash `56efd4a6b3e13f449da9d84e7fdc58e7d752a245afb4c6de7c52597f4089440a`. The second session checks each step independently using the recorded orders.

## Preparing a long crossing

Live Focus v3 on `classical-mediterranean` can prepare a ferry before the ordinary departure check. This uses the fleet decision from [lab #17](https://github.com/diegoami/open_imperial_conquest_lab/blob/main/results/issue-17/README.md). Historical showcases, other scenarios, other generals and quick battles keep their existing schedules.

At the start of the turn, the planner counts towns gained on each landmass over the last twelve rounds. It forecasts when at least two viable armies will finish their local work. For a useful overseas destination within 22 rounds, it values up to twelve saved construction rounds against the price and first quarter of upkeep. Same-turn straits and fleets available for reuse stay with the ordinary scheduler.

The planner needs at least eight cities, sufficient unity and 4,000 talents of headroom after the credit floor and projected deficits. It stops proposing new preparations after round 460. Recruitment and ordinary routes take priority. It checks budget, unity and demand again before assigning the fleet. A prepared route gets up to 24 extra rounds before normal pruning applies. Loss of demand or low unity can end the reservation sooner. Normal passenger safety checks still apply.

For decision logs add `--trace decisions.log` to the observer command above. Look for `forecast crossing` and `prepared`. A forecast alone is no guarantee of a ship order or a landing.

The lab compared early preparation against ordinary scheduling **with early mercenary funding in both arms**. First boardings increased and total passenger waiting also increased. The 440 confirmation pairs gave 69 versus 64 wins and 127 versus 129 lost seats. Live play keeps its existing payment rules. These results do not establish a win gain under quarterly funding.
