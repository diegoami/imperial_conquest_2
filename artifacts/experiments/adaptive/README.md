# Strategist v5 study data

[Findings and porting notes](../../../docs/strategy/adaptive.md) · [Initial plan](plan.json) · [Additional comparisons](specialization.md)

Run `python3 summarize.py` for the campaign tables and `python3 swaps.py` for the tactical comparisons. Use Python 3.10 or later. Each campaign row is one nation, seed and policy. A positive verifiedSteps count records a winning campaign replayed from orders. A zero means no verification was requested. The prototype CSV is development only and excluded from both tables.

## Reproduce one run

Fetch the [frozen study source](https://github.com/diegoami/imperial_conquest_2/tree/e702d780/src/IC2.Strategist) in a separate worktree. Run from a clone of this repository with .NET 10. Use a fresh output directory for each run.

```sh
STUDY="$PWD/artifacts/experiments/adaptive"
git fetch origin task/2175-v5-reference
git worktree add --detach ../ic2-study e702d780b8cb6bd6ff69913dbf6d0fd7052b348f
cd ../ic2-study
dotnet build tools/Experiments -c Release
out=$(mktemp -d)
IC2_STUDY_ARM=combined IC2_STUDY_TRACE="$out/reasons.trace" \
dotnet tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll observe-strategist \
  --seat macedonia --seed 2007407728 --information player --computer-battles formula \
  --repeat-turn on --player strategist-v3 --battles focus-v3 \
  --out "$out/run.jsonl" --verify-orders "$out/orders.jsonl"
```

The research adapter alone reads the two environment variables. Use [b04cc061](https://github.com/diegoami/imperial_conquest_2/tree/b04cc061/src/IC2.Strategist) for caution, roles, both, zero or one. Use 0906afb5 for baseline and strategist-conservative. That is the staging fix before the squash into 603c0c4c. Use e702d780 for specialists and combined, and cc01707d only for the superseded prototype. Trace files can be large. To recreate the paired data repeat over the Cartesian product of nations and seeds in plan.json for each arm. For every victory rerun with order verification and compare every round, the verdict and the final hash. The endpoints file gives the nation, seed, fixed policy, matched step count and terminal hash of each endpoint comparison.

## Tactical experiments

Each of Arena.cs and Compare.cs is a separate console program. To run them from the repository root with outputs outside the source tree, use an empty folder in the checkout. The commands below use the same arena reference as the tests.

```sh
mkdir -p rendered
lab=$(mktemp -d rendered/arena.XXXXXX)
dotnet new console -o "$lab" --framework net10.0
dotnet add "$lab" reference tools/Experiments
cp "$STUDY/Arena.cs" "$lab/Program.cs"
dotnet run -c Release --project "$lab" -- "$lab/arena.csv"
cp "$STUDY/Compare.cs" "$lab/Program.cs"
dotnet run -c Release --project "$lab" -- "$STUDY/pairs.jsonl" "$lab/swaps.csv"
```

`arena.csv` records paired additions to two five-unit cores. In swaps.csv, field and train refer to the field and siege armies before a swap. The afterField and afterTrain rows use the same pooled soldiers. The input in pairs.jsonl is enough to rerun this test. To reselect pairs, copy formations.py to a new directory containing final-development/{specialists,combined}/nation-seed.trace and run it there. The roster sample in rosters.csv uses the first observation of each army with at least six units in separate development reruns of baseline and roles. It includes existing armies and hired units.
