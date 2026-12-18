"""Run only after submit. Persist patches, not raw tool transcripts."""
import json,sys,subprocess,hashlib
from pathlib import Path
import tiktoken
here=Path(__file__).resolve().parent
base=Path(sys.argv[1]).resolve()
names=dict(zip('ABCDEF','oak gold birch sky jade rose'.split()))
enc=tiktoken.get_encoding('o200k_base')
def count(s):return len(enc.encode(s,disallowed_special=()))
def collect(k):
    d=base/names[k]
    def git(*args):return subprocess.check_output(['git',*args],cwd=d).decode()
    for name in git('ls-files','--others','--exclude-standard','--','src','docs').splitlines():
        if not {'obj','bin'}.intersection(Path(name).parts) and name.endswith(('.cs','.md')):
            git('add','-N',name)
    decision=(d/'decision.txt').read_text()
    patch=git('diff','--','Check.cs','src','docs','intent.*')
    blind=git('diff','-U1','--','Check.cs','src','docs')
    raw=[json.loads(line) for line in (d/'.meter').read_text().splitlines()]
    rows=[[count(cmd),count(out),rc,t,cmd.count('./check'),'error CS' in out or 'Unhandled exception.' in out] for cmd,out,rc,t in raw]
    sizes={p:sum(int(a)+int(b) for a,b,n in (r.split('\t') for r in git('diff','--numstat','--',p).splitlines())) for p in ['src','docs','Check.cs','intent.*']}
    rec=dict(decision=decision,rows=rows,tokens=sum(a+b for a,b,*_ in rows),sizes=sizes,
             tests=json.loads((base/(names[k]+'.run')).read_text()),patch=patch)
    (here/(k+'.json')).write_text(json.dumps(rec,ensure_ascii=False,indent=2)+'\n')
    for j,order in [('one','CFBAED'),('two','DEACFB')]:
        dest=base/j
        dest.mkdir(exist_ok=True)
        (dest/'prompt').write_text((here/'task.txt').read_text()+'\n'+(here/'rubric.txt').read_text())
        (dest/str(order.index(k)+1)).write_text(decision+'\n'+blind)
    print(k,rec['tokens'],sizes,len(rec['tests']),[n for n,s in rec['tests'].items() if s!='PASS'],count(blind))
if __name__=='__main__':
    for k in sys.argv[2]:collect(k)
