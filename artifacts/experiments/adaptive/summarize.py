"""Reproduce the two paired tables from the published campaign rows (Python 3.10+)."""
import csv
import json
from pathlib import Path
from statistics import mean, stdev

root = Path(__file__).resolve().parent
plan = json.loads((root / 'plan.json').read_text())
arms = plan['arms'] + ['specialists', 'combined']


def summary(rows):
    return '/'.join(str(sum(int(r[k]) for r in rows)) for k in ('won', 'near', 'lost')) + f"/{mean(int(r['cities']) for r in rows):.1f}"


for phase in ('development', 'confirmation'):
    if phase == 'confirmation' and not (root / 'confirmation.csv').exists():
        print("\nConfirmation pending.")
        break
    rows = list(csv.DictReader((root / f'{phase}.csv').open()))
    games = {(r['arm'], r['nation'], int(r['seed'])): r for r in rows}
    assert len(rows) == len(games) == len(arms) * len(plan['nations']) * len(plan[phase])
    assert all(int(r['won']) == (int(r['verifiedSteps']) > 0) for r in rows)
    print(f"\n## {phase.title()}\n")
    print('| Nation | ' + ' | '.join(arms) + ' |')
    print('| --- |' + ' ---: |' * len(arms))
    for nation in plan['nations'] + ['Total']:
        nations = plan['nations'] if nation == 'Total' else [nation]
        cells = [summary([games[a, n, s] for n in nations for s in plan[phase]]) for a in arms]
        print('| ' + nation.title() + ' | ' + ' | '.join(cells) + ' |')
    print(f"\n{sum(int(r['won']) for r in rows)} wins verified over {sum(int(r['verifiedSteps']) for r in rows):,} seat steps.")
    if phase == 'development':
        continue
    print('\n| Change | Both won | Baseline only | Candidate only | City difference | SE | Interval | Qualifies |')
    print('| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |')
    for arm in arms[1:]:
        differences = []
        both = old = new = losses = 0
        for seed in plan[phase]:
            delta = []
            for n in plan['nations']:
                x, y = games['baseline', n, seed], games[arm, n, seed]
                delta.append(int(y['cities']) - int(x['cities']))
                both += x['won'] == y['won'] == '1'
                old += x['won'] > y['won']
                new += x['won'] < y['won']
                losses += int(y['lost']) - int(x['lost'])
            differences.append(mean(delta))
        d = mean(differences)
        se = stdev(differences) / len(differences)**0.5
        width = se * (2.601349952556038 if arm in plan['arms'] else 2.83135955802305)
        accepted = d > width and new >= old and losses <= 0
        print(f'| {arm} | {both} | {old} | {new} | {d:+.2f} | {se:.2f} | [{d-width:+.2f}, {d+width:+.2f}] | {accepted} |')
