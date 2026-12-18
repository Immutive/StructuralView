from setup import *
import json,tiktoken
enc=tiktoken.get_encoding('o200k_base')
def count(s):return len(enc.encode(s,disallowed_special=()))
base=Path(sys.argv[1]).resolve()
n=int(sys.argv[2])
for name in names:
 d=base/name
 files=['Recovery.cs','Guide.md','Check.cs']+[p.name for p in d.glob('note.*')]
 path=base/(name+'.json')
 state=json.loads(path.read_text()) if path.exists() else []
 assert len(state)==n-1
 logs=[json.loads(l) for l in (d/'.meter').read_text().splitlines()][sum(len(x['rows']) for x in state):]
 assert logs and any('./check' in x[0] for x in logs),name
 rows=[[count(a),count(b),r,t] for a,b,r,t in logs]
 state.append(dict(files={f:(d/f).read_text() for f in files},rows=rows))
 path.write_text(json.dumps(state,ensure_ascii=False))
 print(name,n,sum(a+b for a,b,*_ in rows),[x[2] for x in rows],logs[-1][1][-45:])
if n<5:stage(base,n+1)
