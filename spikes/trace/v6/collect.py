from pathlib import Path
import sys,json,subprocess,hashlib
from concurrent.futures import ThreadPoolExecutor
from verify import base,check,here
import tiktoken
enc=tiktoken.get_encoding('o200k_base')
def count(s):return len(enc.encode(s,disallowed_special=()))
ids=dict(zip('ABCDEXY','lime iris snow fern opal plum mint'.split()))
def git(d,*args):
    return subprocess.check_output(['git','diff','--no-color',*args],cwd=d).decode()
def collect(k):
    d=base/ids[k]
    logs=[json.loads(s) for s in (d/'.meter').read_text().splitlines()]
    def churn(name):
        return sum(sum(map(int,row.split()[:2])) for row in git(d,'--numstat','--',name).splitlines())
    rows=[]
    for cmd,out,rc,seconds in logs:
        rows.append([count(cmd),count(out),rc,seconds,'./check' in cmd,'Unhandled exception.' in out or 'error CS' in out])
    assert (d/'decision.txt').exists()
    text=git(d,'--','docs','site','tests','knowledge.yaml')
    (here/(k+'.patch.txt')).write_text(text)
    return dict(decision=(d/'decision.txt').read_text(),rows=rows,context=count((d/'context.txt').read_text()),
        sent=sum(x[0] for x in rows),received=sum(x[1] for x in rows),
        total=sum(x[0]+x[1] for x in rows),docs=churn('docs'),yaml=churn('knowledge.yaml'),
        tests=churn('tests'),source=churn('site'),checks=sum(x[4] for x in rows),
        failed=sum(x[4] and x[5] for x in rows))
def blind(k):
    d=base/ids[k]
    return (d/'decision.txt').read_text()+'\n'+git(d,'--unified=1','--','docs','site','tests')
if __name__=='__main__':
    keys=sys.argv[2]
    for k in keys:
        info=collect(k)
        (base/(k+'.json')).write_text(json.dumps(info,ensure_ascii=False))
        print(k,{x:v for x,v in info.items() if x not in ['decision','rows']})
    if 'run' in sys.argv:
        def run(k):
            result=check(base/ids[k])
            (base/(k+'.run')).write_text(json.dumps(result))
            print(k,result,flush=True)
        with ThreadPoolExecutor(3) as pool:list(pool.map(run,keys))
