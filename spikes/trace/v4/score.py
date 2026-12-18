"""Score frozen blind reviews. Python 3.12, PyYAML 6.0.3, tiktoken 0.14.0."""
from packets import here,root,materials,parts,intro
import random,json,statistics,time,difflib,yaml,tiktoken,copy
from graphlib import TopologicalSorter
answers=json.loads((here/'answers.json').read_text())
cards=yaml.safe_load((here/'cards.yaml').read_text())
encoding=tiktoken.get_encoding('o200k_base')
def size(s):
    return len(encoding.encode(s))
def validate(s):
    rows=yaml.safe_load(s)
    ids={r['id'] for r in rows}
    if len(ids)!=len(rows): raise ValueError('duplicate')
    for r in rows:
        if not r['text'] or r.get('from',rows[0]['id']) not in ids: raise ValueError(r)
        if 'file' in r and not (root/r['file']).is_file(): raise ValueError(r)
    TopologicalSorter({r['id']:[r['from']] if 'from' in r else [] for r in rows}).prepare()
def edits(a,b):
    return sum(x.startswith(('+ ','- ')) for x in difflib.ndiff(a.splitlines(),b.splitlines()))
def run():
    scores={g:[] for g in answers}
    for seed in (257,613):
        rng=random.Random(seed)
        byid={}
        for line in (here/f'marks{seed}.txt').read_text().splitlines():
            q,b,*_=line.split()
            assert len(b)==4 and set(b)<={'0','1'} and q not in byid
            byid[q]=[int(x) for x in b]
        assert len(byid)==24
        for g in scores:scores[g].append([])
        for i in range(6):
            for j,g in enumerate(rng.sample(list('ABCD'),4)):
                scores[g][-1].append(byid[f'Q{i+1}-{j+1}'])
    result={}
    sources=parts()
    moves=copy.deepcopy(cards)
    moves[-2]['file']='site/Scenarios/Moved47.cs'
    policy=copy.deepcopy(cards)
    policy[2]['text']+=' 外部向けの出力は許可項目のみで構成する。'
    new=copy.deepcopy(cards)
    new.append(dict(id='R3',text='後から参照する入力は非循環かつ不変とする。',detail='更新は新しい入力を作る。',file='docs/design.ja.md',**{'from':'G1'}))
    agreement=0
    for idx,(g,doc) in enumerate(zip('ABCD',materials(cards))):
        a,b=scores[g]
        agreement+=sum(x==y for i,j in zip(a,b) for x,y in zip(i,j))
        points=[sum(map(sum,r)) for r in (a,b)]
        entry=answers[g]
        read=sum(size(sources[s]) for s in entry['reads'])
        costs=[]
        if idx>=2:
            for _ in range(51):
                start=time.perf_counter()
                validate(doc)
                costs.append((time.perf_counter()-start)*1000)
        result[g]=dict(scores=points,mean=statistics.mean(points),
            question_mean=[(sum(i)+sum(j))/2 for i,j in zip(a,b)],
            misses_first_three=[18-sum(sum(x[:3]) for x in r) for r in (a,b)],
            reads=len(entry['reads']),unique=len(set(entry['reads'])),source_tokens=read,
            initial_tokens=size(intro(doc)),input_tokens=size(intro(doc))+read,
            answer_tokens=size('\n'.join(entry['answers'])),document_tokens=size(doc),
            lines=len(doc.splitlines()),validation_ms=round(statistics.median(costs),3) if costs else None,
            edits=[edits(doc,materials(x)[idx]) for x in [moves,policy,new]])
    return dict(groups=result,agreement=agreement,pairs=96)
if __name__=='__main__': print(json.dumps(run(),indent=2))
