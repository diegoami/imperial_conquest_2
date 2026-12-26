"""Reproduce the reserved live Focus v3 army preservation comparison."""
import argparse
import json
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from focus_campaigns import campaign

CORE = ['rome', 'macedonia']
SCREEN = 'galatia armenia bithynia thracia celtiberia gaul illyria dacia numidia'.split()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('root', type=Path)
    parser.add_argument('split', choices=['development', 'holdout', 'screen', 'guarded'])
    parser.add_argument('--dll', type=Path)
    parser.add_argument('--workers', type=int, default=4)
    args = parser.parse_args()
    seats, seeds = {
        'development': (CORE, [60171, 60172]),
        'holdout': (CORE, range(60181, 60185)),
        'guarded': (CORE, range(60211, 60215)),
        'screen': (SCREEN, [60181, 60182]),
    }[args.split]
    policy = 'guarded' if args.split == 'guarded' else 'conservative'
    pairs = [(seat, seed) for seed in seeds for seat in seats]

    def run(job):
        seat, seed, candidate = job
        r = campaign(args.root, args.dll, 'v3', seat, seed, policy=policy if candidate else None)
        print(seat, seed, policy if candidate else 'standard', r['outcome'], r['cities'], flush=True)
        return r

    with ThreadPoolExecutor(args.workers) as pool:
        results = list(pool.map(run, [(s, n, c) for s, n in pairs for c in (False, True)]))
    if len({r['engine'] for r in results}) != 1:
        raise ValueError('Mixed engine sources')
    with (args.root / (args.split + '.jsonl')).open('w') as stream:
        for i, (seat, seed) in enumerate(pairs):
            a, b = results[2*i:2*i+2]
            if a['start'] != b['start']:
                raise ValueError(seat)
            print(json.dumps({'seat': seat, 'seed': seed, 'standard': a, policy: b}), file=stream)


if __name__ == '__main__':
    main()
