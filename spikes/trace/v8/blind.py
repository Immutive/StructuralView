from setup import *
import json
base=Path(sys.argv[1]).resolve()
for num,order in enumerate([[1,0,3,2],[2,3,0,1]],1):
 dest=base/('judge'+str(num))
 dest.mkdir(exist_ok=True)
 shutil.copy(here/'judge.txt',dest)
 for i,j in enumerate(order,1):
  f=json.loads((base/(names[j]+'.json')).read_text())[-1]['files']
  (dest/str(i)).write_text('\n'.join(f[p] for p in ['Recovery.cs','Check.cs','Guide.md']))
