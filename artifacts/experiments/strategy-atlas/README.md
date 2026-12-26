# Campaign data and trial profiles

[Strategy guide and results](../../../docs/strategy/README.md) · [OpenIC2 integration notes](../../../docs/strategy/openic2.md)

Historical catalogs use `68587947` for full visibility and `58cb4241` for the published campaign-only examples. See [current verified openings](../staging/victories.json) for live demos.

All simulations use the Classical Faithful remake. Files contain game data only. Entries from different experiments can overlap and should not be pooled as independent samples.

| File | Contents |
|---|---|
| [player-reports.json](player-reports.json) | Same seeds with campaign information restricted, including every outcome and verification hash |
| [victories.json](victories.json) | Nine full-information standard wins with first orders, first observed city milestones, final hashes and replay step counts |
| [forecast.json](forecast.json) | Feature order, logistic coefficients, attack thresholds and a portable test case |
| [western-campaigns.csv](western-campaigns.csv) | 136 campaigns from the Thracia, Celtiberia and Gaul search |
| [opening-budgets.csv](opening-budgets.csv) | 146 campaigns from the Illyria and Numidia trials |
| [profiles.json](profiles.json) | Optional experimental policy by country, with standard as fallback. Each profile lists the observer player, SAVING and OPENING switches. |
| [country.py](country.py) and [experimental-openings.patch](experimental-openings.patch) | Reproduce an experimental run on a separate checkout. The patch also logs treasury and loss causes. |

## Reproduce an experimental opening

Use a disposable checkout of base revision `68587947`, .NET 10 and Python 3. Point `atlas` to this folder in the **current** checkout before changing directories. The two checkouts must be separate. From the base revision's root run the following.

```sh
git apply "$atlas/experimental-openings.patch"
dotnet build tools/Experiments -c Release
python3 "$atlas/country.py" numidia 60604 --out numidia.jsonl
python3 "$atlas/country.py" gaul 60410 --out gaul.jsonl
```

The patch consolidates the separate builds used in the studies. In the Gaul build the budget policy replaced the guarded selector. The consolidated launcher selects guarded and enables savings. The code used for gameplay in the public demo is unchanged by these trials. The observer writes the trajectory and a second journal with replay hashes. Use a fresh output name each time. The policy column maps to `--profile`; in the opening study the archer-first savings variant is called `opening`.

The CSV columns `verifiedSteps` and `verified` count seat steps checked during replay, with zero for runs without a replay. Peaks are measured from recorded round snapshots and the final verdict. A seat loss can leave cities under AI control. A final tally at a loss is never a successful finish.
