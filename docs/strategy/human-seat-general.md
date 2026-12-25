# Strategist v2 with a delegated human seat

The Strategist conquered all 334 cities in **8 of 160 campaigns (5%)**. The [earlier comparison](tactical-campaign-comparison.md) recorded 30 wins with tactical battles across the map and 24 with quick battles. On the six seats in the reported OpenIC2 comparison (Ptolemaic, Seleucid, Carthage, Rome, Greece and Macedonia), the respective counts are **8, 25 and 22 out of 60**.

The gap to the reported OpenIC2 result of 0/60 narrowed but persists. We ran only this engine. Matching the seat and seed helps compare campaigns within this project. The tactical fixes #2229–#2232, which battles open a board, and peace timing all changed relative to the historical run. Random draws diverge as play changes, and the original campaign policy and random sequence may differ. These results cannot isolate the effect of one change or establish parity.

## What ran

At [10914fda](https://github.com/diegoami/imperial_conquest_2/commit/10914fda2e74188eac40a8fd15c35e0f53780433), Strategist v2 used its default campaign settings and the normal human tactical rules. Every time a board opened, the runner turned on the Computer general through the host. Computer opponents fighting one another used the campaign formula. The Strategist refused immediate battle peace with its primary target when unity was at least 740 and accepted otherwise. The answer took effect before play resumed.

All 160 journals replayed to their recorded final hashes. They contain 4,494 attacking and 2,765 defending delegations, with 279 peace offers accepted and 296 declined. In eight games the verifier counted a partial final round twice in its printed total ([#2247](https://github.com/diegoami/imperial_conquest_2/issues/2247)). The [paired records](../../artifacts/experiments/strategist-human-seat-v2/classical-paired-results.jsonl) use the manifest round, checked against the final round entry.

## Ten seeds per nation

The last three columns refer to the human seat. Peak is the most cities held in any of the ten games.

| Nation | Quick wins | All-map tactical wins | Human-seat wins | Deadlines | Seats lost | Best peak |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Armenia | 0 | 3 | 0 | 4 | 6 | 189 |
| Bithynia | 0 | 0 | 0 | 4 | 6 | 158 |
| Carthage | 3 | 8 | 0 | 8 | 2 | 306 |
| Celtiberia | 0 | 0 | 0 | 1 | 9 | 171 |
| Dacia | 0 | 0 | 0 | 0 | 10 | 10 |
| Galatia | 0 | 0 | 0 | 0 | 10 | 10 |
| Gaul | 0 | 0 | 0 | 0 | 10 | 30 |
| Greece | 0 | 1 | 0 | 8 | 2 | 323 |
| Illyria | 0 | 0 | 0 | 0 | 10 | 12 |
| Macedonia | 3 | 0 | 0 | 4 | 6 | 277 |
| Media | 2 | 2 | 0 | 8 | 2 | 216 |
| Numidia | 0 | 0 | 0 | 1 | 9 | 34 |
| Ptolemaic | 9 | 8 | 2 | 7 | 1 | 334 |
| Rome | 2 | 1 | 0 | 8 | 2 | 323 |
| Seleucid | 5 | 7 | 6 | 4 | 0 | 334 |
| Thracia | 0 | 0 | 0 | 0 | 10 | 80 |
| **Total** | **24** | **30** | **8** | **57** | **95** | **334** |

Seven pairs won in both tactical runs, 23 only in the all-map run, one only with the human seat and 129 in neither. Against quick battles, five won in both, 19 only with quick battles, three only with the human seat and 133 in neither. Carthage had the largest drop, from eight tactical wins to zero. Eight of its human-seat games reached the deadline.

| Winning seat | Seed (round of conquest) |
| --- | --- |
| Ptolemaic | 2004 (434), 2006 (477) |
| Seleucid | 2001 (476), 2002 (430), 2005 (404), 2006 (469), 2008 (441), 2010 (413) |

## Reproduce

Use the clean revision above with .NET 10 from the repository root. Later changes on main affect campaign play. Use a fresh output directory and batch name so the runner copies the intended binary.

```bash
set -e
dotnet build tools/Experiments -c Release
out=$(mktemp -d)
seats=armenia,bithynia,carthage,celtiberia,dacia,galatia,gaul,greece,illyria,macedonia,media,numidia,ptolemaic,rome,seleucid,thracia
python3 tools/Experiments/batch.py "$out" --seats "$seats" --seeds 2001-2010 \
  --rounds 480 --battles human-seat-general --jobs 4
mkdir "$out/receipts"
for manifest in "$out"/*/manifest.json
do
  run=$(dirname "$manifest")
  dotnet tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll verify "$run" \
    > "$out/receipts/$(basename "$run").ok"
done
```

With the [comparison script](../../tools/Experiments/human-seat-comparison.py) from the results revision, join those records to the historical rows. The same command works with `out` set to the extracted records archive directory.

```bash
python3 tools/Experiments/human-seat-comparison.py "$out" "$out/receipts" "$out/paired.jsonl"
cmp "$out/paired.jsonl" artifacts/experiments/strategist-human-seat-v2/classical-paired-results.jsonl
```
