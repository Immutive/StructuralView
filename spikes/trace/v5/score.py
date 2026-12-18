from distribute import HERE,seeds,allocation,budgets,queries
from extract import Index,count
from mask import order
import json,statistics,hashlib

def score():
    answers=json.loads((HERE/'answers.json').read_text())
    groups=allocation()
    index=Index()
    marks=[]
    for seed in seeds:
        mapping={}
        for line in (HERE/f'marks{seed}.txt').read_text().splitlines():
            code,bits,*_=line.split()
            if len(bits)!=4 or set(bits)-set('01') or code in mapping: raise ValueError(line)
            mapping[code]=[int(c) for c in bits]
        assert len(mapping)==32
        marks.append({(j,groups[r][j]):mapping[f'Q{j+1}-{k+1}']
                     for j,ids in enumerate(order(seed)) for k,r in enumerate(ids)})
    agreement=sum(x==y for key in marks[0] for x,y in zip(marks[0][key],marks[1][key]))
    rows={}
    for b in budgets:
        body=[index.extract(q,b) for q in queries]
        sizes=list(map(count,body))
        assert max(sizes)<=b
        output=[count(answers[next(r for r in range(4) if groups[r][j]==b)][j]) for j in range(8)]
        values=[[judge[j,b] for j in range(8)] for judge in marks]
        points=[sum(sum(x) for x in v) for v in values]
        missed=[24-sum(sum(x[:3]) for x in v) for v in values]
        rows[b]=dict(points=points,mean=statistics.mean(points),missing=missed,
                     missed_pct=round(statistics.mean(missed)*100/24,2),
                     by_question=[sum(sum(v[i]) for v in values)/2 for i in range(8)],
                     tokens=sizes,mean_tokens=statistics.mean(sizes),mean_answer=statistics.mean(output),
                     sha256=hashlib.sha256(json.dumps(body,ensure_ascii=False).encode()).hexdigest())
    best=max(r['mean'] for r in rows.values())
    fewest=min(statistics.mean(r['missing']) for r in rows.values())
    eligible=[b for b,r in rows.items() if r['mean']>=best-1 and statistics.mean(r['missing'])<=fewest+1]
    return dict(agreement=agreement,items=128,groups=rows,candidate=min(eligible,default=None))
if __name__=='__main__':
    print(json.dumps(score(),indent=2))
