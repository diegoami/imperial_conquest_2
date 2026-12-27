from pathlib import Path
import json,csv,statistics as st,collections
d=Path(__file__).parent
rows=list(csv.DictReader((d/'swaps.csv').open()))
pairs=list(map(json.loads,(d/'pairs.jsonl').open()))
assert len(rows)==len(pairs)*128
for kind in ['field','train','afterField','afterTrain']:
 a=[r for r in rows if r['formation']==kind]
 us=[u for p in pairs for u in p[kind]]
 print(kind,'wins',sum(int(r['won']) for r in a),len(a),'men',round(st.mean(int(r['start']) for r in a)),'survivors',round(st.mean(int(r['start'])-int(r['lost']) for r in a)))
 print('units',len(us),*[round(100*sum(1 for u in us if u['UnitTypeId']==k)/len(us),1) for k in ('heavy_infantry','archers','light_infantry','light_cavalry','heavy_cavalry')])
for kind in ['field','train']:
 a=[r for r in rows if r['formation']==kind]
 b=[r for r in rows if r['formation']=='after'+kind.capitalize()]
 group=collections.defaultdict(list)
 count=collections.Counter()
 for x,y in zip(a,b):
  assert all(x[k]==y[k] for k in ['seed','attacking','enemy','pair'])
  count[x['won']+y['won']]+=1
  group[pairs[int(x['pair'])-1]['source'].split('/')[1]].append(int(y['won'])-int(x['won']))
 vals=[st.mean(g) for g in group.values()]
 print(kind,count,len(vals),st.mean(vals),st.stdev(vals)/len(vals)**.5)
