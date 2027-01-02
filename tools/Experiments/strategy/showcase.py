"""Generate or check the public handbook examples against live order replays."""
import argparse
import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
CATALOG = ROOT / 'web/IC2.Web/wwwroot/data/strategist-demos.json'
REPORT = ROOT / 'artifacts/experiments/staging/victories.json'


def read(path):
    with path.open() as stream:
        return list(map(json.loads, stream))


def check(ok, where):
    if not ok:
        raise ValueError(f'Unexpected campaign evidence in {where}')


def verify(entry, folder, dll, information):
    seat = entry['nation']
    result = folder / f'{seat}.jsonl'
    orders = folder / f'{seat}-orders.jsonl'
    if dll:
        subprocess.run(['dotnet', dll, 'observe-strategist', '--seat', seat, '--seed', str(entry['seed']),
                        '--computer-battles', 'map', '--repeat-turn', 'off', '--map-peace', 'legacy',
                        '--information', information, '--battles', 'focus-v3', '--player', 'strategist-v3', '--out', result,
                        '--verify-orders', orders], cwd=ROOT, check=True)
    header, *rounds, end = read(result)
    metadata, *steps, verdict = read(orders)
    check(metadata == header and verdict == end, orders)
    check((header['nation'], header['seed'], header['scenario'], header['strategist'], header['battles']) ==
          (seat, entry['seed'], 'classical-mediterranean', '3', 'focus-v3'), result)
    check(header.get('computerBattles', 'map') == 'map' and header.get('mapPeace', 'legacy') == 'legacy'
          and not header.get('repeatTurn', False), result)
    campaign = 'full' if information == 'full' else 'player'
    focus = 'player' if information == 'player' else 'full'
    check(header.get('information', 'full') == campaign and header.get('battleInformation', 'full') == focus, result)
    check(steps[-1]['hash'] == end['finalStateHash'], orders)
    check(all(not s['commands'] or s['seat'] == seat for s in steps), orders)
    if information == 'campaign':
        return dict(nation=seat, seed=entry['seed'], information=campaign, fullRound=entry['round'],
                    round=end['round'], cities=end['cities'], peak=max(r['cities'] for r in rounds + [end]),
                    ending=end['ending'], won=end['winner'] == seat and end['victoryStatus'] == 'Won' and end['cities'] == 334,
                    fieldBattles=end['fieldBattles'], verifiedSeatSteps=len(steps), finalStateHash=end['finalStateHash'],
                    engineSource=header['engine']['sourceHash'])
    check(end['winner'] == seat and end['victoryStatus'] == 'Won' and end['cities'] == end['totalCities'] == 334
          and end['round'] == entry['round'] and [r['round'] for r in rounds] == list(range(end['round'] + 1)), result)
    check(end['finalStateHash'] == entry['finalStateHash'], orders)
    visibility = dict(information=campaign, battleInformation=focus) if information == 'player' else {}
    return dict(**entry, **visibility, startCities=rounds[0]['cities'], fieldBattles=end['fieldBattles'],
                verifiedSeatSteps=len(steps), engineSource=header['engine']['sourceHash'],
                milestones={str(k): next(r['round'] for r in rounds + [end] if r['cities'] >= k)
                            for k in (50, 100, 200, 300, 334)},
                firstOrders=next(s['commands'] for s in steps if s['seat'] == seat))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder', type=Path)
    parser.add_argument('--dll', type=Path, help='Run all sessions into a fresh folder before checking')
    parser.add_argument('--write', action='store_true', help='Create the report after checking every hash')
    parser.add_argument('--information', choices=['full', 'campaign', 'player'], default='player')
    args = parser.parse_args()
    report = REPORT if args.information == 'full' else REPORT.with_name('player-reports.json')
    if args.information == 'player':
        report = REPORT.with_name('player-victories.json')
    args.folder.mkdir(parents=True, exist_ok=True)
    catalog = CATALOG if args.information == 'player' else CATALOG.with_name('strategist-historical.json')
    keys = ('nation', 'seed', 'round', 'finalStateHash')
    entries = [{key: entry[key] for key in keys} for entry in json.loads(catalog.read_text())]
    check(len({d['nation'] for d in entries}) == len(entries) and entries, CATALOG)
    runs = [verify(d, args.folder.resolve(), args.dll.resolve() if args.dll else None, args.information) for d in entries]
    check(len({d['engineSource'] for d in runs}) == 1, args.folder)
    if args.write:
        with report.open('x') as out:
            out.write(json.dumps(runs, indent=2) + '\n')
    else:
        # Different builds can reproduce a historical journal. Still require every terminal
        # hash and all other independently measured fields to agree.
        def evidence(rows):
            return [{k: v for k, v in row.items() if k != 'engineSource'} for row in rows]
        check(evidence(runs) == evidence(json.loads(report.read_text())), report)
    print(sum(r.get('won', True) for r in runs), 'victories,', sum(r['verifiedSeatSteps'] for r in runs), 'verified seat steps')


if __name__ == '__main__':
    main()
