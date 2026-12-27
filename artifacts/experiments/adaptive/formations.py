"""Select at most two nonoverlapping pairs from each specialist development run."""
from pathlib import Path
import json,csv,collections
d=Path(__file__).resolve().parent
def mix(u):
 return tuple(sorted((x['UnitTypeId'],x['Troops'],x['Quality'],x['Name'],x['Mercenary']) for x in u))
def breach(u):
 return sum(x['Troops']*(3 if x['UnitTypeId']=='archers' else 1) for x in u)
def getpairs():
 k=0
 for p in sorted((d/'final-development').glob('*/*.trace')):
  used=set()
  for line in p.open():
   if not line.startswith('EXCHANGE '): continue
   a=json.loads(line[9:])
   names={a['fieldId'],a['trainId']}
   if names&used or min(len(a['field']),len(a['train']))<6:continue
   assert mix(a['field']+a['train'])==mix(a['afterField']+a['afterTrain'])
   assert breach(a['afterTrain'])>breach(a['train'])
   assert all(len(a[t])<=20 and sum(x['Troops'] for x in a[t])<=100000 for t in ['afterField','afterTrain'])
   k+=1
   yield dict(pair=k,source=p.parent.name+'/'+p.stem,**a)
   used.update(names)
   if len(used)==4: break
pairs=list(getpairs())
with (d/'pairs.jsonl').open('x') as out:
 for a in pairs:out.write(json.dumps(a)+'\n')
print(len(pairs),'pairs from',len({a['source'] for a in pairs}),'runs')
for kind in ['field','train','afterField','afterTrain']:
 print(kind,collections.Counter(u['UnitTypeId'] for a in pairs for u in a[kind]),sum(breach(a[kind]) for a in pairs)/len(pairs))
