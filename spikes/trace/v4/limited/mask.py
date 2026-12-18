"""Make shuffled judging packets. Do not disclose the key to reviewers."""
from pathlib import Path
import json,random,sys
from packets import here
base=Path(sys.argv[1])
data={}
for group,code in zip("ABCD",sys.argv[2:],strict=True):
    d=base/code
    answers=(d/'out').read_text().strip().splitlines()
    assert len(answers)==4
    data[group]=dict(answers=answers,reads=(d/'used').read_text().splitlines() if (d/'used').exists() else [])
(here/'answers.json').write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n')
for seed in [357,713]:
    lines=[(here/'tasks.txt').read_text(),(here/'rubric.txt').read_text()]
    rng=random.Random(seed)
    for i in range(4):
        for j,g in enumerate(rng.sample(list('ABCD'),4)):
            lines.append(f'Q{i+1}-{j+1} '+data[g]['answers'][i])
    (base/f'judge{seed}').write_text('\n'.join(lines))
