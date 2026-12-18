from distribute import HERE,seeds,allocation
from pathlib import Path
import json,random,sys
def order(seed):
    rng=random.Random(seed)
    return [rng.sample(range(4),4) for _ in range(8)]
if __name__=='__main__':
    base=Path(sys.argv[1])
    records=[(base/str(i)/'out').read_text().strip().splitlines() for i in range(4)]
    if any(len(r)!=8 for r in records):raise ValueError('8 answers per reviewer')
    (HERE/'answers.json').write_text(json.dumps(records,ensure_ascii=False,indent=2)+'\n')
    for seed in seeds:
        for j,group in enumerate(order(seed)):
            text=(Path(__file__).parent/'tasks.txt').read_text().splitlines()[j]+'\n'+(Path(__file__).parent/'rubric.txt').read_text().splitlines()[j+1]+'\n'
            for k,i in enumerate(group):
                text+=f'Q{j+1}-{k+1} '+records[i][j]+'\n'
            (base/f'judge{seed}-{j+1}').write_text(text)
