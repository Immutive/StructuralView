"""Recompute executable evidence and compare to the frozen predictions. No network after restore."""
import json
from pathlib import Path
import subprocess
import sys
import time
import statistics
here=Path(__file__).resolve().parent

def run(*args, capture=False):
    result=subprocess.run(args,cwd=here,check=True,text=True,stdout=subprocess.PIPE if capture else None)
    return result.stdout

def read(name):
    return json.loads((here/name).read_text(encoding='utf8'))

def main():
    run('dotnet','build','-m:1','--no-restore','-c','Release')
    assert read('forecast.json')['inputs']==read('internal-forecast.json')['inputs']
    timings={}
    for deep in [False,True]:
        run(sys.executable,'internal.py' if deep else 'build.py')
        args=['--deep'] if deep else []
        actual=json.loads(run(sys.executable,'evaluate.py',*args,capture=True))
        expected=read('internal-results.json' if deep else 'public-results.json')
        for key in ['scores','observations','static']:
            if actual[key]!=expected[key]:
                raise RuntimeError(f"review changed evidence: {deep=} {key}")
        timings['deep' if deep else 'public']=actual['roslyn']
    times=[]
    for i in range(6):
        start=time.perf_counter()
        reach=json.loads(run('dotnet','bin/Release/net10.0/Impact.dll','constructors',capture=True))
        times.append(round((time.perf_counter()-start)*1000,1))
        for key,items in reach.items():
            found={int(k.split('/')[0]) for k in actual['observations'][key]}
            if not found.issubset(items):
                raise RuntimeError(f"missing constructor reachability: {key} {found-set(items)}")
        extra=sum(len(set(items)-{int(k.split('/')[0]) for k in actual['observations'][key]})
                  for key,items in reach.items())
    timings['constructors']=dict(ms=times[1:],median=statistics.median(times[1:]),extra=extra)
    print(json.dumps(timings,indent=2))

if __name__=='__main__':
    main()
