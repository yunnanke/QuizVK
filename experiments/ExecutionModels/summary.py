import json,statistics
from pathlib import Path
e=json.loads(Path(__file__).with_name('results.json').read_text())
base=statistics.median(e['Series']['cpu-sequential'])
for name,values in e['Series'].items():
 a=sorted(values);m=statistics.median(a); extra=''
 if name.startswith('cpu-p'):
  p=int(name[5:]);s=base/m;extra=f' S={s:.3f} E={s/p:.3f} f={(1/s-1/p)/(1-1/p) if p>1 else 0:.3f}'
 if name.startswith('io-'):extra=f' throughput={32/(m/1000):.2f} operations/s'
 print(f'{name}: min={a[0]:.3f} median={m:.3f} max={a[-1]:.3f} ms range={(a[-1]-a[0])/m*100:.1f}%'+extra)
 print('raw:', ', '.join(f'{x:.3f}' for x in values))
print('Race violations:',sum(x!=60000 for x in e['Race']),'/20; fixed:',sum(x!=60000 for x in e['Fixed']),'/20')
