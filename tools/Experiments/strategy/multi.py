"""Audit the fixed five-civilization v3/v4 comparison, including every winning replay."""
import argparse
import json
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from compare import campaign, check, summary

SEATS = ['ptolemaic', 'seleucid', 'carthage', 'rome', 'greece']


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('root', type=Path, help='parent directory of the v3 and v4 batches')
    parser.add_argument('output', type=Path)
    parser.add_argument('--development', action='store_true')
    args = parser.parse_args()
    seeds = [58101] if args.development else [58151, 58152]
    sample = json.loads((args.root / 'v3' / f'{SEATS[0]}-{seeds[0]}/manifest.json').read_text())
    signature = sample['engine']['sourceHash'], sample['inputs'], sample['player']['settings']

    def pair(game):
        seat, seed = game
        old, opening, _ = campaign(args.root, 'v3', seat, seed, signature)
        new, start, _ = campaign(args.root, 'v4', seat, seed, signature)
        check(start == opening and not old['zeroMoveSeq'] and not new['zeroMoveSeq'], game)
        return dict(seat=seat, seed=seed, opening=start['stateHash'], v3=old, v4=new)

    with ThreadPoolExecutor(4) as pool:
        rows = list(pool.map(pair, [(s, n) for s in SEATS for n in seeds]))
    args.output.write_text(''.join(json.dumps(row, separators=(',', ':')) + '\n' for row in rows))
    summary(rows, ('v3', 'v4'), SEATS)


if __name__ == '__main__':
    main()
