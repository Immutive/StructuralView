"""Fixed AI predictions + actual Roslyn and executable mutation labels."""
import json, subprocess, time, statistics, sys
from pathlib import Path

here=Path(__file__).resolve().parent
root=here.parents[2]
deep='--deep' in sys.argv
command='deep' if deep else 'static'
forecast=json.loads((here/('internal-forecast.json' if deep else 'forecast.json')).read_text())
targets=json.loads((here/'obj/fixture/targets.json').read_text())
assert set(targets)==set(forecast['code'])

def execute(*args):
    return json.loads(subprocess.check_output(['dotnet','bin/Release/net10.0/Impact.dll',*args],cwd=here))

def measure(func,n=5):
    func()
    samples=[]
    for _ in range(n):
        start=time.perf_counter()
        func()
        samples.append(round((time.perf_counter()-start)*1000,1))
    return {'ms':samples,'median':statistics.median(samples)}

def labels():
    baseline=execute('run','baseline')
    assert len(baseline)==49*len(forecast['inputs']) and all(x.startswith('ok:') for x in baseline.values())
    assert baseline==execute('run','baseline')
    result={}
    for mode in targets:
        run=execute('run',mode)
        assert set(run)==set(baseline)
        result[mode]={k:v.split(':')[0] for k,v in run.items() if v!=baseline[k]}
    return result

def score(predictions,truth):
    tp=fp=fn=0
    diff={}
    for k in targets:
        seen=set(predictions[k])
        correct={int(i.split('/')[0]) for i in truth[k]}
        tp+=len(seen&correct)
        fp+=len(seen-correct)
        fn+=len(correct-seen)
        if seen!=correct:
            diff[k]={'miss':sorted(correct-seen),'extra':sorted(seen-correct)}
    return dict(tp=tp,fp=fp,fn=fn,miss_rate=round(fn/(tp+fn),4),differences=diff)

if __name__=='__main__':
    a=forecast['code']
    b=a|forecast['guide_delta']
    c=a|forecast['yaml_delta']
    roslyn=execute(command)
    d={k:sorted(set(v)&set(c[k])) if k in forecast['filter_static'] else v for k,v in roslyn.items()}
    if deep: d={k:sorted(set(v)|set(c[k])) for k,v in roslyn.items()}
    truth=labels()
    scores={k:score(v,truth) for k,v in dict(A=a,B=b,C=c,D=d,static=roslyn).items()}
    print(json.dumps(scores),file=sys.stderr,flush=True)
    def trace():
        subprocess.run([sys.executable,'eng/dev.py','trace'],cwd=root,stdout=subprocess.DEVNULL,check=True)
    out=dict(scores=scores,static=roslyn,observations=truth,trace=measure(trace),
             roslyn=measure(lambda:execute(command)))
    print(json.dumps(out,indent=2))
