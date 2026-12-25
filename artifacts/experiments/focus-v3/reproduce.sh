#!/usr/bin/env bash
# Run from the repository root. Supply a new directory for the raw benchmark.
set -euo pipefail
out=${1:?Supply a new output directory}
mkdir "$out"
mkdir "$out/campaigns"
dotnet build tools/Experiments -c Release
exe=tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll
for policy in computer focus-v2 focus-v3; do
    dotnet "$exe" field-study --split evaluation-v3 --general "$policy" --out "$out/eval-$policy.jsonl"
done
for nation in rome carthage seleucid ptolemaic macedonia numidia gaul greece celtiberia illyria dacia bithynia galatia armenia media thracia; do
    for policy in computer-generals focus-v2 focus-v3; do
        dotnet "$exe" observe-strategist --seat "$nation" --seed 3101 --battles "$policy" \
            --out "$out/campaigns/$nation-$policy.jsonl"
    done
done
python3 artifacts/experiments/focus-v3/summarize.py "$out"
