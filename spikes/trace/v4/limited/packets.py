import json,sys,yaml
from pathlib import Path
here=Path(__file__).resolve().parent
root=here.parents[3]
def materials(rows):
    lean=[{k:v for k,v in r.items() if k not in ('file','detail')} for r in rows]
    return ['', '\n'.join(r['text'] for r in rows),*[yaml.safe_dump(x,allow_unicode=True,sort_keys=False,width=500) for x in (lean,rows)]]
def parts():
    return {k:'\n'.join((root/'docs'/p).read_text().splitlines()[a:b]) for k,p,a,b in [('restore','selection-parts.ja.md',104,116),('upgrade','compatibility.ja.md',32,40)]}
def intro(note):
    return (here/'tasks.txt').read_text()+'\n'+note+'\nrestore 保存設定の検査 / upgrade 互換性変更'
if __name__=='__main__':
    folder=Path(sys.argv[1])
    for i,code in enumerate(sys.argv[2:]):
        d=folder/code
        d.mkdir(parents=True,exist_ok=True)
        (d/'input').write_text(intro(materials(yaml.safe_load((here/'cards.yaml').read_text()))[i]))
        (d/'lookup').write_text('import sys,json,pathlib\nd=pathlib.Path(__file__).parent\ndata=json.loads((d/"data").read_text())\nfor k in sys.argv[1:]:\n print(data[k])\n with (d/"used").open("a") as f:print(k,file=f)\n')
        (d/'data').write_text(json.dumps(parts()))
