"""Audit paired observe-strategist runs and their --staging-trace files."""
from pathlib import Path
import csv
import json
import sys
from itertools import product

base = Path(sys.argv[1])
plan = json.loads(Path('artifacts/experiments/staging/plan.json').read_text())
games, armies = [], []


def read(path):
    with path.open() as stream:
        return [json.loads(line) for line in stream]


def check(condition, path):
    if not condition:
        raise ValueError(f'Bad evidence at {path}')


def campaign(mode, info, nation, seed):
    stem = base / mode / info / f'{nation}-{seed}'

    def load(suffix):
        return read(Path(str(stem) + suffix + '.jsonl'))

    header, *rounds, end = load('')
    check((header['nation'], header['seed'], header['strategist'], header['battles'], header['information'],
           header['battleInformation'], header['computerBattles'], header['repeatTurn'], header['mapPeace']) ==
          (nation, seed, '3', 'focus-v3', info, info, 'formula', True, 'auto'), stem)
    check(end['totalCities'] == 334 and list(range(end['round'] + 1)) == [r['round'] for r in rounds], stem)
    trace = load('-trace')
    won = end['winner'] == nation and end['victoryStatus'] == 'Won'
    steps = 0
    if won:
        replay, *progress, verdict = load('-replay')
        start, *journal, last = load('-orders')
        check(start == replay and progress == rounds and last == verdict == end and
              journal[-1]['hash'] == end['finalStateHash'] and trace == load('-replay-trace'), stem)
        steps = len(journal)
    turns = []
    for row in trace:
        if 'decisions' in row:
            turns.append(dict(row, dead=set()))
        elif turns:
            turns[-1]['dead'].add(row['destroyed'])
    identity = dict(mode=mode, information=info, nation=nation, seed=seed)
    by_id, towns = {}, set()
    for i, t in enumerate(turns):
        for d in t['decisions']:
            army = d['army']
            check(not army.startswith('army-') and d['units'] < 16 and d['towns'], stem)
            a = by_id.setdefault(army, dict(**identity, army=army, stages=0, danger=0, retreats=0, deaths=0,
                                             dangerDeaths=0, retreatDeaths=0, firstRisk=None, receipts=0,
                                             firstRetreat=None, collectedAfterRetreat=0))
            danger = d['danger']
            moved = d['from'] != d['to']
            check(not moved or (danger and mode == 'retreat'), stem)
            dead = army in t['dead']
            a['stages'] += 1
            a['danger'] += int(danger)
            a['retreats'] += int(moved)
            a['deaths'] += int(dead)
            a['dangerDeaths'] += int(danger and dead)
            a['retreatDeaths'] += int(moved and dead)
            if danger:
                if a['firstRisk'] is None:
                    a['firstRisk'] = t['round']
                    a['receipts'] = sum(r['armyId'] == army and r['cityId'] in d['towns']
                                        for future in turns[i+1:] for r in future['collected'])
                if moved and a['firstRetreat'] is None:
                    a['firstRetreat'] = t['round']
                    a['collectedAfterRetreat'] = sum(r['armyId'] == army and r['cityId'] in d['towns']
                                                     for future in turns[i+1:] for r in future['collected'])
                towns.update((i+8, town) for town in d['towns'])
    observed = [(j, town) for j, town in towns if j < len(turns)]
    rows = list(by_id.values())
    armies.extend(rows)
    games.append(dict(**identity, won=int(won), lost=int(end['ending'].startswith('The Strategist lost control')),
                      near=int(end['victoryStatus'] == 'Expired' and 300 <= end['cities'] < 334), cities=end['cities'],
                      **{k: sum(a[k] for a in rows) for k in ('stages','danger','retreats','deaths','dangerDeaths','retreatDeaths')},
                      threatened=sum(a['danger'] > 0 for a in rows), fled=sum(a['retreats'] > 0 for a in rows),
                      repeated=sum(a['retreats'] > 1 for a in rows),
                      missed=sum(a['retreats'] > 1 and not a['collectedAfterRetreat'] for a in rows),
                      observations=len(observed), censored=len(towns)-len(observed),
                      ready=sum(turns[j]['ready'].get(town, 0) for j, town in observed),
                      finalReady=sum(turns[-1]['ready'].values()) if turns else 0,
                      verifiedSteps=steps, finalStateHash=end['finalStateHash']))


for job in product(sys.argv[2:] or plan['staging'], plan['information'], plan['nations'], plan['seeds']):
    campaign(*job)
for name, rows in [('games',games), ('armies',armies)]:
    with (base / (name + '.csv')).open('x', newline='') as f:
        writer = csv.DictWriter(f, fieldnames=rows[0].keys(), lineterminator='\n')
        writer.writeheader()
        writer.writerows(rows)
for mode in plan['staging']:
    for info in plan['information']:
        selected = [r for r in games if r['mode'] == mode and r['information'] == info]
        if selected:
            print(mode, info, {k:sum(r[k] for r in selected) for k in list(games[0])[4:-1]})
