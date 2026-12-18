from setup import *
import json,tempfile
from concurrent.futures import ThreadPoolExecutor
base=Path(sys.argv[1]).resolve()
def validate(name):
 results=[]
 source=base/name
 with tempfile.TemporaryDirectory(dir=base) as path:
  d=Path(path)
  for f in ['App.csproj','check','Case22.cs']:shutil.copy(source/f,d)
  for i,item in enumerate(json.loads((base/(name+'.json')).read_text()),1):
   (d/'Recovery.cs').write_text(item['files']['Recovery.cs'])
   flags=''.join('#define '+key+'\n' for j,key in [(2,'SCREEN'),(3,'STREAM'),(5,'SUMMARY')] if j<=i)
   (d/'Check.cs').write_text(flags+(here/'oracle.cs.txt').read_text().replace('STEP',str(i)))
   p=subprocess.run(['./check'],cwd=d,capture_output=True,text=True)
   if p.returncode:raise RuntimeError(p.stdout+p.stderr)
   results.append(dict(x.split() for x in p.stdout.splitlines() if len(x.split())==2 and x[0].islower()))
   assert len(results[-1])==[4,6,8,8,10][i-1]
 print(name,[(i+1,k,v) for i,r in enumerate(results) for k,v in r.items() if v!='PASS'],flush=True)
 (base/(name+'.tests')).write_text(json.dumps(results))
with ThreadPoolExecutor(2) as pool:list(pool.map(validate,names))
