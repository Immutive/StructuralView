"""Summarize archived observations. Pass a new make.py directory to replay patches."""
from pathlib import Path
import json,sys,subprocess
here=Path(__file__).resolve().parent
# Responses in blinded order. Failure type manually reviewed against local command transcripts.
full='1111111111'
gap='1111111110'
marks=[('DEBAC',[gap,gap,full,gap,full]),('CBAED',[full,full,gap,gap,gap]),
       ('XY',[gap,gap]),('YX',[gap,gap])]
for k,name in zip('ABCDEXY','lime iris snow fern opal plum mint'.split()):
    r=json.loads((here/(k+'.json')).read_text())
    grades=[m[order.index(k)] for order,m in marks if k in order]
    assert len(grades)==2
    assert r['total']==sum(row[0]+row[1] for row in r['rows'])
    assert r['failed']==sum(row[4] and row[5] for row in r['rows'])
    assert r['validation']['SelectionContracts'] and r['validation']['DisplayContracts']
    assert len(r['validation']['checks'])==11
    missed=sum(not s.endswith(' PASS') for s in r['validation']['checks'])
    failures={'reproduce':int(k!='C'),'probe':2*int(k=='C'),'revision':int(k in 'DX')}
    assert sum(failures.values())==r['failed']
    print(k,grades,missed,len(r['rows']),r['total'],r['docs'],r['yaml'],r['repair_lines'],failures)
    if len(sys.argv)>1:
        d=Path(sys.argv[1]).resolve()/name
        subprocess.run(['git','apply','--check','-'],input=r['patch'].encode(),cwd=d,check=True)
        if '--apply' in sys.argv:
            subprocess.run(['git','apply','-'],input=r['patch'].encode(),cwd=d,check=True)
