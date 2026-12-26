"""Reproduce the two historical showcase arms or the paired campaign holdout.

Run from a clean checkout after a Release build. One separate output directory per study.
"""
import argparse
import csv
import json
import subprocess
from concurrent.futures import ThreadPoolExecutor
from itertools import product
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
DATA = ROOT / 'artifacts/experiments/computer-battles'
ATLAS = DATA.parent / 'strategy-atlas'
DLL = ROOT / 'tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll'


def lines(path):
    with path.open() as stream:
        return [json.loads(line) for line in stream]


def require(condition, path):
    if not condition:
        raise ValueError(f'Incomplete or mismatched evidence in {path}')


def campaign(args, job):
    nation, seed, arm, repeat, info = job
    folder = args.folder / f'{arm}-{repeat}-{info}'
    folder.mkdir(exist_ok=True, parents=True)
    name = f'{nation}-{seed}'
    mode = 'formula' if arm == 'formula' else 'map'
    peace = 'legacy' if arm == 'legacy-map' else 'auto'
    orders = folder / f'{name}-orders.jsonl'

    def read(suffix, verify):
        out = folder / f'{name}{suffix}.jsonl'
        if not args.check:
            cmd = ['dotnet', str(DLL), 'observe-strategist', '--seat', nation, '--seed', str(seed),
                   '--information', 'campaign' if args.reference and info == 'player' else info, '--computer-battles', mode, '--repeat-turn', repeat,
                   '--map-peace', peace, '--out', str(out)]
            if verify:
                cmd.extend(['--verify-orders', str(orders)])
            subprocess.run(cmd, check=True, cwd=ROOT, stdout=subprocess.DEVNULL)
        header, *rounds, result = lines(out)
        require((header['nation'], header['seed'], header['scenario'], header['battles'], header['strategist'],
                 header['computerBattles'], header['mapPeace'], header['repeatTurn'], header['information']) ==
                (nation, seed, 'classical-mediterranean', 'focus-v3', '3', mode, peace, repeat == 'on', info), out)
        require(header.get('battleInformation', 'full') == ('full' if args.reference else 'player'), out)
        require(result['totalCities'] == 334 and [r['round'] for r in rounds] == list(range(result['round'] + 1)), out)
        steps = 0
        if verify:
            start, *journal, end = lines(orders)
            require(start == header and end == result and journal[-1]['hash'] == result['finalStateHash'], orders)
            require(all(not j['commands'] or j['seat'] == nation for j in journal), orders)
            steps = len(journal)
        return header, result, steps

    header, result, steps = read('', args.reference)
    won = result['winner'] == nation and result['victoryStatus'] == 'Won'
    if won and not args.reference:
        replay, end, steps = read('-replay', True)
        require(end == result and replay['engine']['fingerprint'] == header['engine']['fingerprint'], orders)
    return dict(nation=nation, seed=seed, computerBattles=mode, mapPeace=peace, repeatTurn=repeat, information=info,
                round=result['round'], cities=result['cities'], ending=result['ending'], won=int(won),
                battleInformation=header.get('battleInformation', 'full'),
                seatLost=int(result['ending'].startswith('The Strategist lost control')),
                near=int(result['round'] == 480 and 'time limit' in result['ending'] and 300 <= result['cities'] <= 333),
                verifiedSeatSteps=steps, finalStateHash=result['finalStateHash'])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder', type=Path)
    parser.add_argument('--jobs', type=int, default=1)
    parser.add_argument('--check', action='store_true', help='Read existing evidence instead of launching games')
    parser.add_argument('--reference', action='store_true', help='Compare historical opening hashes with and without automatic peace')
    args = parser.parse_args()
    args.folder = args.folder.resolve()
    if args.reference:
        old = {(d['nation'], info): d for info, report in [('full', 'victories'), ('player', 'player-reports')]
               for d in json.loads((ATLAS / (report + '.json')).read_text())}
        jobs = [(n, d['seed'], arm, 'off', info) for (n, info), d in old.items() for arm in ['legacy-map', 'map']]
    else:
        plan = json.loads((DATA / 'holdout.json').read_text())
        jobs = list(product(plan['nations'], plan['seeds'], plan['arms'], ['on', 'off'], ['player']))
    with ThreadPoolExecutor(args.jobs) as pool:
        results = list(pool.map(lambda job: campaign(args, job), jobs))
    if args.reference:
        for row in results:
            record = old[row['nation'], row['information']]
            row['oldHash'] = record['finalStateHash']
            row['changed'] = int(row['oldHash'] != row['finalStateHash'])
            require(row['mapPeace'] != 'legacy' or not row['changed'], row['nation'])
    with (args.folder / 'results.csv').open('x', newline='') as stream:
        writer = csv.DictWriter(stream, fieldnames=results[0].keys(), lineterminator='\n')
        writer.writeheader()
        writer.writerows(results)
    print(len(results), 'games,', sum(r['won'] for r in results), 'wins,',
          sum(r['verifiedSeatSteps'] for r in results), 'verified seat steps')


if __name__ == '__main__':
    main()
