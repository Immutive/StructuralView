"""Read-only local evidence retrieval for StructuralView. No persistent index."""
import argparse
from collections import Counter
from dataclasses import dataclass
from math import log
from pathlib import Path
import re
import unicodedata
import tiktoken
import yaml

HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[2]
ENC=tiktoken.get_encoding("o200k_base")
def count(s):
    return len(ENC.encode(s,disallowed_special=()))

def terms(s):
    s=unicodedata.normalize("NFKC",s)
    plain=set()
    for w in re.findall(r"[A-Za-z][A-Za-z0-9_]+|[一-龯々ぁ-んァ-ヺー]+|[0-9]+",s):
        if w.isascii():
            plain.add(w.lower())
            plain.update(z.lower() for z in re.findall(r"[A-Z][a-z]{2,}",w))
        else:
            plain.update(w[i:i+2] for i in range(len(w)-1))
    return plain

@dataclass
class Part:
    path:str
    line:int
    title:str
    body:str
    weight:float
    def __post_init__(self):
        self.words=terms(self.body)
        self.heading=terms(self.title)
    def render(self):
        return f"[{self.path}#L{self.line}] {self.title}\n{self.body}"

def clean(s):
    return re.sub(r'\[([^\]]+)\]\([^)]+\)',r'\1',s.strip())

def corpus(root):
    for path in sorted((root/'docs').glob('*.ja.md')):
        title=section=""
        fence=False
        for i,line in enumerate(path.read_text(encoding='utf-8-sig').splitlines(),1):
            if line.startswith('```'):
                fence=not fence
            if fence or line.startswith(('```','<','[English]')):continue
            if line.startswith('#'):
                if line.startswith('# '): title=clean(line[2:])
                section=clean(line.lstrip('# '))
                continue
            body=clean(line)
            if len(body)<9 or not re.search(r'[一-龯ぁ-んァ-ヺa-zA-Z]',body): continue
            yield Part(path.relative_to(root).as_posix(),i,section or title,body,1)
    path=root/'spikes/trace/v2/knowledge.yaml'
    if path.exists():
        raw=path.read_text(encoding='utf8')
        data=yaml.safe_load(raw)['nodes']
        for key,row in data.items():
            line=next(i for i,s in enumerate(raw.splitlines(),1) if s.strip()==key+':')
            links=[v for values in row.values() if isinstance(values,list) for v in values if isinstance(v,str) and v in data]
            body=row['text']+' '+', '.join(row.get('api',[]))
            if links: body+='　関連 '+ ' / '.join(data[k]['text'] for k in links)
            yield Part(path.relative_to(root).as_posix(),line,key,body,1.25)
    for path in sorted((root/'src/StructuralView').glob('*.cs')):
        lines=path.read_text(encoding='utf-8-sig').splitlines()
        for i,s in enumerate(lines):
            if not s.strip().startswith('public '):continue
            a=i
            while a>0 and lines[a-1].strip().startswith('///'):a-=1
            doc=' '.join(re.sub('<[^>]+>','',s.strip()[3:]).strip() for s in lines[a:i])
            yield Part(path.relative_to(root).as_posix(),a+1,'API',s.strip()+' '+doc,0.83)
    for path in sorted((root/'site/Scenarios').glob('Case*.cs')):
        lines=path.read_text(encoding='utf-8-sig').splitlines()
        if not lines:continue
        sample=' '.join(s.split('|')[-1].strip() for s in lines[:2] if s.startswith('//'))
        calls=sorted(set(re.findall(r'\.([A-Z]\w+)\(', '\n'.join(lines))))
        yield Part(path.relative_to(root).as_posix(),1,'Playground',sample+' '+', '.join(calls),0.78)

class Index:
    def __init__(self,root=ROOT):
        self.parts=list(corpus(root))
        self.df=Counter(t for p in self.parts for t in p.words|p.heading)
    def extract(self,query,budget):
        if budget<=0:return ''
        q=terms(query)
        weights={t:log(1+len(self.parts)/(1+self.df[t]))*(1.6 if t.isascii() else 1) for t in q}
        def relevance(p):
            match=q&p.words
            if not match:return 0
            score=sum(weights[t] for t in sorted(match))+0.32*sum(weights[t] for t in sorted(q&p.heading))
            return p.weight*score/(1+len(p.words)/180)
        ranked=sorted(((relevance(p),i) for i,p in enumerate(self.parts)),reverse=True)
        if not ranked or ranked[0][0]==0:return ''
        threshold=ranked[0][0]*0.16
        scores={i:v for v,i in ranked[:70] if v>=threshold}
        # Include nearby paragraphs so constraints and exception rules can travel together.
        for v,i in ranked[:6]:
            for j in [i-1,i+1]:
                if 0<=j<len(self.parts) and self.parts[j].path==self.parts[i].path and self.parts[j].title==self.parts[i].title:
                    scores[j]=max(scores.get(j,0),0.62*v+0.32*scores.get(j,0))
        text=''
        seen=set()
        for j in sorted(scores,key=lambda i:(-scores[i],i)):
            if scores[j]<threshold:continue
            part=self.parts[j]
            if part.body in seen:continue
            candidate=text+part.render()+'\n'
            if count(candidate)<=budget:
                seen.add(part.body)
                text=candidate
                if budget-count(text)<24: break
        return text

if __name__=='__main__':
    cli=argparse.ArgumentParser(description=__doc__)
    cli.add_argument('--change',required=True)
    cli.add_argument('--budget',type=int,default=1024)
    args=cli.parse_args()
    if args.budget<0 or not args.change.strip():cli.error("Specify a change and nonnegative budget")
    print(Index().extract(args.change,args.budget),end='')
