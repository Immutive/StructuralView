from distribute import budgets,queries
from extract import HERE,Index
import statistics,time,sys,subprocess,json

def measure(action,n=7):
    action()
    times=[]
    for _ in range(n):
        start=time.perf_counter()
        action()
        times.append(round((time.perf_counter()-start)*1000,2))
    return statistics.median(times)

if __name__=='__main__':
    idx=Index()
    print(json.dumps(dict(parts=len(idx.parts),index_ms=measure(Index),
        warm_ms_per_request={b:round(measure(lambda:[idx.extract(q,b) for q in queries])/len(queries),2) for b in [b for b in budgets if b]},
        cli_ms={b:measure(lambda:subprocess.run([sys.executable,'eng/dev.py','context','--change',queries[2],'--budget',str(b)],
                            cwd=HERE.parents[2],stdout=subprocess.DEVNULL,check=True),5) for b in [b for b in budgets if b]}),indent=2))
