from extract import HERE,Index,count
from pathlib import Path
import json,random,sys
import os
followup=os.getenv('SV_TRIAL')=='followup'
if followup: HERE=HERE/'followup'
seeds=(38,51) if followup else (23,78)
budgets=[512,1024,1536,2000] if followup else [0,256,768,2000]
queries=(Path(__file__).parent/'tasks.txt').read_text().splitlines()
def allocation():
    rng=random.Random(8824 if followup else 5238)
    shifts=[0,1,2,3]*2
    rng.shuffle(shifts)
    return [[budgets[(i+s)%4] for s in shifts] for i in range(4)]
if __name__=='__main__':
    base=Path(sys.argv[1])
    index=Index()
    for i,bs in enumerate(allocation()):
        folder=base/str(i)
        folder.mkdir(parents=True,exist_ok=True)
        for j,(q,b) in enumerate(zip(queries,bs)):
            body=index.extract(q,b)
            (folder/f'q{j+1}').write_text(f'問{j+1} {q}\n'+body)
