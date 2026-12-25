"""Audit paired human-seat campaigns, verify wins, and report strategy and calibration."""
import argparse
import json
import re
import subprocess
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from statistics import mean

import numpy as np
from model import fit, predict, targets

HERE = Path(__file__).resolve().parents[1]
SEATS = 'ptolemaic seleucid carthage rome greece macedonia gaul celtiberia media bithynia thracia armenia galatia illyria dacia numidia'.split()
EXTRA = 'rome greece macedonia armenia gaul illyria dacia numidia'.split()


def read(path):
    with path.open() as stream:
        return list(map(json.loads, stream))


def check(ok, where):
    if not ok:
        raise ValueError(f'Bad campaign evidence at {where}')


def battles(folder):
    with Path(str(folder) + '.log').open() as stream:
        traces = [json.loads(line[6:]) for line in stream if line.startswith('field ')]
    fights = []
    with (folder / 'journal.jsonl').open() as stream:
        for line in stream:
            if '"battleReport":[' not in line:
                continue
            entry = json.loads(line)
            report = entry['battleReport']
            f = traces[len(fights)]
            check(entry['seq'] == f['seq'], folder)
            for side, key in [('own', 'lost'), ('enemy', 'enemyLost')]:
                winner = f['won'] == (side == 'own')
                start, end = map(int, re.findall(r'\d+', report[2 if winner else 3]))
                check(start == sum(u['troops'] for u in f[side]['units']) and (winner or not end), folder)
                f[key] = start - end
            fights.append(f)
    check(len(traces) == len(fights), folder)
    return fights


def campaign(root, version, seat, seed, signature):
    folder = root / version / f'{seat}-{seed}'
    m = json.loads((folder / 'manifest.json').read_text())
    r = m['result']
    check(m['status'] == 'finished' and r['outcome'] in ('expired', 'won', 'seat-lost', 'other-won')
          and m['player']['version'] == version[1:] + '-focus-v2'
          and m['setup'] == dict(seat=seat, seed=seed, scenarioId='classical-mediterranean',
                                 roundCap=480, battles='focus-v2', controller='external')
          and (m['engine']['sourceHash'], m['inputs'], m['player']['settings']) == signature, folder)
    rounds = read(folder / 'rounds.jsonl')
    # A seat can fall partway through a lap, repeating the last calendar round.
    check(rounds[-1]['round'] == r['rounds'] and rounds[-1]['stateHash'] == r['finalStateHash']
          and rounds[-1]['cities'] == r['citiesAtEnd'], folder)
    fields = battles(folder)
    # A zero-power army can fall without ever opening a tactical board.
    # Retain those ledger entries separately from Focus decisions.
    other_wins = r['battles']['fieldWon'] - sum(f['won'] for f in fields)
    other_losses = r['battles']['fieldLost'] - sum(not f['won'] for f in fields)
    check(other_wins >= 0 and other_losses >= 0, folder)
    won = r['outcome'] == 'won'
    boardings = None
    if won:
        check(r['citiesAtEnd'] == 334, folder)
        verified = subprocess.check_output(['dotnet', HERE / 'bin/Release/net10.0/IC2.Experiments.dll',
                                           'verify', folder], text=True)
        print(verified.strip())
        boardings = next((json.loads(line.split(': ', 1)[1]) for line in verified.splitlines()
                          if line.startswith('Zero-move embarkation sequences: ')), [])
    stats = dict(outcome=r['outcome'], rounds=r['rounds'], peak=r['peak']['cities'], end=r['citiesAtEnd'],
                 hash=r['finalStateHash'], verified=True if won else None, zeroMoveSeq=boardings,
                 lost=sum(f['lost'] for f in fields), enemyLost=sum(f['enemyLost'] for f in fields))
    for role, flag in [('attack', True), ('defence', False)]:
        group = [f for f in fields if f['attack'] == flag]
        stats[role] = [sum(f['won'] for f in group), len(group)]
    stats['nonBoard'] = [other_wins, other_losses]
    stats['destroyed'] = sum(not f['won'] for f in fields)
    stats['retained'] = round(mean(targets(f)[1] for f in fields), 5) if fields else None
    return stats, rounds[0], fields


def calibration(model, fields, copied):
    # Campaign trace armies already include opponent copy-in. No double bonus.
    actual = np.array([targets(r) for r in fields])
    predicted = predict(model, fields, copied)
    for label, mask in [('all', np.ones(len(fields), dtype=bool)),
                        ('attack', np.array([r['attack'] for r in fields])),
                        ('defence', np.array([not r['attack'] for r in fields]))]:
        y, p = actual[mask], predicted[mask]
        print(label, len(y), 'observed / predicted', round(y[:, 0].mean(), 4), round(p[:, 0].mean(), 4),
              'Brier', round(((p[:, 0]-y[:, 0])**2).mean(), 4),
              'loss MAE', np.abs(p[:, 1:]-y[:, 1:]).mean(axis=0).round(4),
              'mean retained', round(y[:, 1].mean(), 4))
    for lo in range(5):
        mask = np.minimum(4, (5 * predicted[:, 0]).astype(int)) == lo
        if mask.any():
            print(f'{lo * 20}–{lo * 20 + 20}%', mask.sum(),
                  round(predicted[mask, 0].mean(), 4), round(actual[mask, 0].mean(), 4))


def summary(rows, versions=("v2", "v3"), seats=SEATS):
    old, new = versions
    print(f'| Seat | Pairs | Both | {old.upper()} only | {new.upper()} only | Neither | Wins | Seats lost | Final cities | Peak cities | Rounds to win |')
    print('|---|' + '---:|' * 10)
    for seat in [*seats, 'All']:
        group = [r for r in rows if seat == 'All' or r['seat'] == seat]
        pairs = Counter((r[old]['outcome'] == 'won', r[new]['outcome'] == 'won') for r in group)
        cells = [seat, len(group), pairs[1, 1], pairs[1, 0], pairs[0, 1], pairs[0, 0]]
        for k in ['won', 'seat-lost', 'end', 'peak', 'rounds']:
            values = []
            for v in versions:
                sample = [r[v] for r in group if k != 'rounds' or r[v]['outcome'] == 'won']
                if k in ('won', 'seat-lost'):
                    values.append(str(sum(r['outcome'] == k for r in sample)))
                else:
                    values.append(f'{mean(r[k] for r in sample):.1f}' if sample else '–')
            cells.append(' / '.join(values))
        print('| ' + ' | '.join(map(str, cells)) + ' |')
    for v in versions:
        print(v, Counter(r[v]['outcome'] for r in rows))
        for k in ('attack', 'defence'):
            print(k, np.sum([r[v][k] for r in rows], axis=0))
        for k in ('destroyed', 'lost', 'enemyLost'):
            print(k, sum(r[v][k] for r in rows))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('root', type=Path)
    parser.add_argument('training', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('--development', action='store_true')
    parser.add_argument('--field-test', type=Path)
    args = parser.parse_args()
    training = read(args.training)
    check(len(training) == 6000 and all(r['seed'] // 10000 == 5712001 for r in training), args.training)
    model = list(fit(training))
    if args.field_test:
        evaluation = read(args.field_test)
        check(len(evaluation) == 1200 and all(r['seed'] // 10000 == 5713001 for r in evaluation), args.field_test)
        print('Independent field test')
        calibration(model, evaluation, False)
    games = ([(s, 291) for s in SEATS] + [(s, 292) for s in EXTRA] if args.development else
             [(s, n) for s in SEATS for n in range(57101, 57111)])
    sample = json.loads((args.root / 'v2' / f'{games[0][0]}-{games[0][1]}/manifest.json').read_text())
    signature = sample['engine']['sourceHash'], sample['inputs'], sample['player']['settings']

    def pair(game):
        seat, seed = game
        a, start, old = campaign(args.root, 'v2', seat, seed, signature)
        b, opening, new = campaign(args.root, 'v3', seat, seed, signature)
        check(start == opening, game)
        return dict(seat=seat, seed=seed, opening=start['stateHash'], v2=a, v3=b), old, new

    with ThreadPoolExecutor(4) as pool:
        results = list(pool.map(pair, games))
    rows = [r[0] for r in results]
    args.output.write_text(''.join(json.dumps(r, separators=(',', ':')) + '\n' for r in rows))
    summary(rows)
    for i in [1, 2]:
        print('V' + str(i+1))
        calibration(model, [f for r in results for f in r[i]], True)


if __name__ == '__main__':
    main()
