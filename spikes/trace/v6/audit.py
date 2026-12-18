"""Post-submission check. Apply a common guide fix only in a disposable copy."""
from collect import *
import tempfile,shutil
sys.path.insert(0,str(here.parent/'v2'))
import trace_v2 as trace

def row(path):
    return next(line for line in path.read_text().splitlines() if line.startswith('| 49 |'))
def audit(d):
    root=here.parents[2]
    changes=0
    with tempfile.TemporaryDirectory() as temp:
        dest=Path(temp)
        for sub in ['docs','site','tests','src','examples']:
            shutil.copytree(d/sub,dest/sub,ignore=shutil.ignore_patterns('obj','bin'))
        shutil.copytree(root/'eng',dest/'eng')
        model=d/'knowledge.yaml'
        data=trace.graph((model if model.exists() else trace.MODEL).read_text())
        decl=trace.declarations(dest,{a for v in data.values() for a in v.get('api',[])})
        trace.bind(data,trace.evidence(dest),decl)
        for name in ['docs/use-cases.md','docs/use-cases.ja.md']:
            p=dest/name
            old=row(root/name)
            if row(p)==old:
                parts=old.split('|')
                desc=('単価が変われば単価だけの比較で変更は 1 件、据え置きなら 0 件。送料も比較して隠すと、非表示の変更が 1 件加わる' if '.ja.' in name else 'Selecting only the price gives one change if it changed and zero otherwise. Comparing shipping and then hiding it adds one hidden change.')
                parts[3]=' '+desc+' · '+parts[3].split(' · ')[1]
                p.write_text(p.read_text().replace(old,'|'.join(parts)))
                assert row(p)!=old
                changes+=2
        trace.bind(data,trace.evidence(dest),decl)
    return changes

if __name__=='__main__':
    for k in sys.argv[2]:
        d=base/ids[k]
        record=collect(k)
        record['repair_lines']=audit(d)
        record['validation']=json.loads((base/(k+'.run')).read_text())
        record['patch']=(here/(k+'.patch.txt')).read_text()
        (here/(k+'.json')).write_text(json.dumps(record,ensure_ascii=False,indent=2)+'\n')
        print(k,record['repair_lines'],record['total'],record['failed'])
