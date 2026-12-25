"""Join verified human-seat campaigns to the historical comparison by nation and seed."""
import argparse
from collections import Counter
import json
from pathlib import Path


def summarize(run, receipt, nation, seed):
    manifest = json.loads((run / 'manifest.json').read_text())
    setup = manifest['setup']
    result = manifest['result']
    if (manifest['status'] != 'finished' or manifest['engine']['modified']
            or (manifest['player']['name'], manifest['player']['version']) != ('strategist', '2')
            or setup != dict(scenarioId='classical-mediterranean', seat=nation, seed=seed,
                             battles='human-seat-general', controller='external', roundCap=480)):
        raise ValueError(f'Unexpected run configuration for {run.name}')
    with (run / 'rounds.jsonl').open() as rounds:
        last = rounds.readlines()[-1]
    if json.loads(last)['round'] != result['rounds']:
        raise ValueError(f'Round mismatch for {run.name}')
    verified = receipt.read_text()
    if (f"verified {run.name}:" not in verified
            or f"{result['nationTurns']} nation turns" not in verified
            or result['finalStateHash'] not in verified):
        raise ValueError(f'Missing replay evidence for {run.name}')
    counts = Counter()
    with (run / 'journal.jsonl').open() as journal:
        for line in journal:
            order = json.loads(line)
            if order['verb'] != 'battle':
                continue
            if order['line'] != 'battle general on' or not order['accepted']:
                raise ValueError(f"Unexpected board order in {run.name} at {order['seq']}")
            lines = order['lines']
            for side in ('attacker', 'defender'):
                if f'Computer general is on for the {side}.' in lines:
                    counts[side] += 1
            for message in lines:
                if message.startswith('Battle peace '):
                    counts[message.split()[-1]] += 1
    fights = result['battles']
    if counts['attacker'] + counts['defender'] != fights['fieldWon'] + fights['fieldLost']:
        raise ValueError(f'Board count mismatch in {run.name}')
    return manifest['engine']['commit'], dict(
        outcome=result['outcome'], round=result['rounds'], peak=result['peak']['cities'],
        end=result['citiesAtEnd'], fieldWon=fights['fieldWon'], fieldLost=fights['fieldLost'],
        attacks=counts['attacker'], defences=counts['defender'],
        peaceAccepted=counts['yes'], peaceDeclined=counts['no'],
        finalStateHash=result['finalStateHash'], verified=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('batch', 'receipts', 'output'):
        parser.add_argument(name, type=Path)
    args = parser.parse_args()
    base = Path('artifacts/experiments/strategist-tactical-v2/classical-paired-results.jsonl')
    rows = [json.loads(line) for line in base.read_text().splitlines()]
    pairs = {(r['nation'], r['seed']) for r in rows}
    if (len(rows) != 160 or len(pairs) != 160 or len({n for n, s in pairs}) != 16
            or {s for n, s in pairs} != set(range(2001, 2011))):
        raise ValueError('Expected 16 nations on ten distinct seeds each')
    commits = set()
    for row in rows:
        seat, seed = row['nation'], row['seed']
        name = f'{seat}-{seed}'
        commit, row['humanSeat'] = summarize(args.batch / name, args.receipts / (name + '.ok'), seat, seed)
        commits.add(commit)
    if len(commits) != 1:
        raise ValueError('Mixed build revisions')
    with args.output.open('x') as out:
        for row in rows:
            print(json.dumps(row, separators=(',', ':')), file=out)
    print(len(rows), 'verified campaigns at', commits.pop())


if __name__ == '__main__':
    main()
