"""Attribute/link experiment; symbolic examples, not production tests."""
from pathlib import Path
import json, sys, statistics, time, subprocess, shutil

here=Path(__file__).resolve().parent
sys.path.insert(0,str(here.parent/'v2'))
import trace_v2 as t

source=t.MODEL.read_text(encoding='utf8')
data=t.graph(source)
ids=[k for k in data if k.startswith('R-')]
folder=here/'obj'/'links'
folder.mkdir(parents=True,exist_ok=True)
file=folder/'trial.cs'
shutil.copyfile(here/'trial.cs.txt',file)

def invoke(args,ids=ids,expect=0):
    result=subprocess.run(['dotnet',*args],input=json.dumps(ids),capture_output=True,text=True,cwd=folder)
    if result.returncode!=expect:
        raise RuntimeError(result.stdout+result.stderr)
    return json.loads(result.stdout.strip().splitlines()[-1])

def measure(fn,n):
    values=[]
    for i in range(n):
        start=time.perf_counter()
        fn()
        values.append(round((time.perf_counter()-start)*1000,3))
    return statistics.median(values)

run=['run','--file','trial.cs','-p:NuGetAudit=false']
start=time.perf_counter()
rows=invoke(run)
first=round((time.perf_counter()-start)*1000,1)
assert len(rows)==3
invoke(run,[k for k in ids if k!='R-HIDE'],2)
ms=measure(lambda:invoke(run),5)
file.write_text(file.read_text().replace('CheckHiddenCount','Renamed').replace('R-HIDE','R-KEY'))
swapped=invoke(run)
assert any(r['test']=='Renamed' and r['id']=='R-KEY' for r in swapped)
print(json.dumps(dict(first_ms=first,warm_ms=ms,links=len(rows),
    unknown_rejected=True,wrong_existing_accepted=True,
    graph_only_ms=measure(lambda:t.graph(source),51),
    yaml_bytes=len(source.encode()),yaml_lines=len(source.splitlines())),indent=2))
