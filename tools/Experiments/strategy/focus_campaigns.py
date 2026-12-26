"""Run or audit the reserved live Strategist v3 comparison, including order replays."""
import argparse
import json
import subprocess
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
from model import predict, targets

SEATS = 'rome macedonia media carthage greece ptolemaic seleucid'.split()
SEEDS = [58171, 58172, 59151, 59152]

def evaluate(path):
    rows = list(map(json.loads, path.read_text().splitlines()))
    if len(rows) != 1200 or {(r['seed'], r['attack']) for r in rows} != {
            (59130010000 + i, a) for i in range(600) for a in (True, False)}:
        raise ValueError('Expected Focus v3 evaluation stream')
    source = (Path(__file__).resolve().parents[3] / 'src/IC2.Strategist/FocusForecast.cs').read_text()
    actual = np.array([targets(r) for r in rows])
    print('Actual victory rate', actual[:, 0].mean())
    for suffix in ('', 'V3'):
        weights = [json.loads(source.split(f'[] {key}{suffix} = ')[1].split(';')[0])
                   for key in ('Victory', 'Own', 'Enemy')]
        estimates = predict(weights, rows)
        error = estimates - actual
        print(suffix or 'V2', 'mean forecast', estimates[:, 0].mean(),
              'Brier', np.square(error[:, 0]).mean(),
              'own/enemy loss MAE', np.abs(error[:, 1:]).mean(axis=0))


def campaign(root, dll, arm, seat, seed, *, conservative=False):
    version = '3-conservative' if conservative else '3'
    player = 'strategist-conservative' if conservative else 'strategist-v3'
    folder = root / ('conservative' if conservative else arm)
    folder.mkdir(parents=True, exist_ok=True)
    name = f'{seat}-{seed}'
    orders = folder / f'{name}-orders.jsonl'

    def read(path):
        with path.open() as stream:
            rows = list(map(json.loads, stream))
        header = rows[0]
        if (header['scenario'], header['strategist'], header['battles'], header['nation'], header['seed']) != (
                'classical-mediterranean', version, 'focus-' + arm, seat, seed):
            raise ValueError(f'Unexpected header in {path}')
        return header['engine']['sourceHash'], rows[1:]

    def run(repeat=False):
        path = folder / (name + ('-repeat' if repeat else '') + '.jsonl')
        if not path.exists() and dll:
            subprocess.run(['dotnet', dll, 'observe-strategist', '--player', player,
                            '--battles', 'focus-' + arm, '--seat', seat, '--seed', str(seed),
                            '--out', path, *(['--verify-orders', orders] if repeat else [])], check=True)
        return read(path)

    source, rows = run()
    end = rows[-1]
    if end['totalCities'] != 334 or [r['round'] for r in rows[:-1]] != list(range(end['round'] + 1)):
        raise ValueError(name)
    steps = 0
    if end['winner'] == seat and end['victoryStatus'] == 'Won' and end['cities'] == 334:
        outcome = 'win'
        if run(True) != (source, rows):
            raise ValueError(f'Campaign diverged at {name}')
        engine, journal = read(orders)
        if engine != source or journal[-1] != end or journal[-2]['hash'] != end['finalStateHash']:
            raise ValueError(orders)
        steps = len(journal) - 1
    elif 'lost control' in end['ending']:
        outcome = 'seat loss'
    elif 'time limit' in end['ending'] and end['round'] == 480:
        outcome = 'near' if end['cities'] >= 300 else 'deadline'
    else:
        raise ValueError(end)
    return dict(engine=source, start=rows[0]['cities'], outcome=outcome, cities=end['cities'],
                peak=max(r['cities'] for r in rows), round=end['round'], verifiedSteps=steps,
                finalStateHash=end['finalStateHash'])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('root', type=Path)
    parser.add_argument('--dll', type=Path, help='Run missing games. By default audit existing evidence only.')
    parser.add_argument('--workers', type=int, default=3)
    parser.add_argument('--evaluation', type=Path)
    args = parser.parse_args()
    if args.evaluation:
        evaluate(args.evaluation)

    def paired(pair):
        seat, seed = pair
        a, b = [campaign(args.root, args.dll, arm, seat, seed) for arm in ('v2', 'v3')]
        if a['engine'] != b['engine'] or a['start'] != b['start']:
            raise ValueError(pair)
        return dict(seat=seat, seed=seed, split='historical' if seed < 59000 else 'holdout', v2=a, v3=b)

    with ThreadPoolExecutor(args.workers) as pool:
        results = list(pool.map(paired, [(s, n) for s in SEATS for n in SEEDS]))
    if len({r['v3']['engine'] for r in results}) != 1:
        raise ValueError('Mixed engine sources')
    with (args.root / 'paired.jsonl').open('w') as stream:
        for row in results:
            print(json.dumps(row), file=stream)


if __name__ == '__main__':
    main()
