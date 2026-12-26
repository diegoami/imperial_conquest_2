"""Replay a country trial from the repository root with the patched experiment build."""
import argparse, json, os, subprocess
from pathlib import Path
settings=json.loads(Path(__file__).with_name('profiles.json').read_text())
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('seat')
parser.add_argument('seed', type=int)
parser.add_argument('--profile',choices=settings['profiles'])
parser.add_argument('--dll',default='tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll')
parser.add_argument('--out',type=Path,required=True)
args=parser.parse_args()
profile=args.profile or settings['countries'].get(args.seat,{}).get('trial',settings['default'])
player,saving,opening=settings['profiles'][profile]
orders=args.out.with_suffix('.orders.jsonl')
print(args.seat,profile,args.seed,flush=True)
subprocess.run(['dotnet',args.dll,'observe-strategist','--player',player,'--battles','focus-v3',
                '--seat',args.seat,'--seed',str(args.seed),'--out',args.out,'--verify-orders',orders],
               check=True,env=dict(os.environ,SAVING=saving,OPENING=opening))
h=json.loads(args.out.open().readline())
expected={'standard':'3','conservative':'3-conservative'}.get(profile,'3-'+profile)
if h['strategist']!=expected: raise ValueError('Wrong strategy. Check build and experiment.patch.')
