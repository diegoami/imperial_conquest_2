"""Generate or check the public handbook examples against live order replays."""
import argparse
import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
CATALOG = ROOT / 'web/IC2.Web/wwwroot/data/strategist-demos.json'
REPORT = ROOT / 'artifacts/experiments/strategy-atlas/victories.json'


def read(path):
    with path.open() as stream:
        return list(map(json.loads, stream))


def check(ok, where):
    if not ok:
        raise ValueError(f'Unexpected campaign evidence in {where}')


def verify(entry, folder, dll):
    seat = entry['nation']
    result = folder / f'{seat}.jsonl'
    orders = folder / f'{seat}-orders.jsonl'
    if dll:
        subprocess.run(['dotnet', dll, 'observe-strategist', '--seat', seat, '--seed', str(entry['seed']),
                        '--battles', 'focus-v3', '--player', 'strategist-v3', '--out', result,
                        '--verify-orders', orders], cwd=ROOT, check=True)
    header, *rounds, end = read(result)
    metadata, *steps, verdict = read(orders)
    check(metadata == header and verdict == end, orders)
    check((header['nation'], header['seed'], header['scenario'], header['strategist'], header['battles']) ==
          (seat, entry['seed'], 'classical-mediterranean', '3', 'focus-v3'), result)
    check(end['winner'] == seat and end['victoryStatus'] == 'Won' and end['cities'] == end['totalCities'] == 334
          and end['round'] == entry['round'] and [r['round'] for r in rounds] == list(range(end['round'] + 1)), result)
    check(steps[-1]['hash'] == end['finalStateHash'] == entry['finalStateHash'], orders)
    check(all(not s['commands'] or s['seat'] == seat for s in steps), orders)
    return dict(**entry, startCities=rounds[0]['cities'], fieldBattles=end['fieldBattles'],
                verifiedSeatSteps=len(steps), engineSource=header['engine']['sourceHash'],
                milestones={str(k): next(r['round'] for r in rounds + [end] if r['cities'] >= k)
                            for k in (50, 100, 200, 300, 334)},
                firstOrders=next(s['commands'] for s in steps if s['seat'] == seat))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder', type=Path)
    parser.add_argument('--dll', type=Path, help='Run all sessions into a fresh folder before checking')
    parser.add_argument('--write', action='store_true', help='Refresh the report after checking every hash')
    args = parser.parse_args()
    args.folder.mkdir(parents=True, exist_ok=True)
    entries = json.loads(CATALOG.read_text())
    check(len({d['nation'] for d in entries}) == len(entries) and entries, CATALOG)
    runs = [verify(d, args.folder.resolve(), args.dll.resolve() if args.dll else None) for d in entries]
    check(len({d['engineSource'] for d in runs}) == 1, args.folder)
    if args.write:
        REPORT.write_text(json.dumps(runs, indent=2) + '\n')
    else:
        check(runs == json.loads(REPORT.read_text()), REPORT)
    print(len(runs), 'victories,', sum(r['verifiedSeatSteps'] for r in runs), 'verified seat steps')


if __name__ == '__main__':
    main()
