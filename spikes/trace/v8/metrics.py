from setup import *
import json,difflib,tiktoken,yaml
enc=tiktoken.get_encoding('o200k_base')
def tokens(t):return len(enc.encode(t,disallowed_special=()))
def notes(files):
 return next((v for k,v in files.items() if k.startswith('note.')),'')
def validate(name,text):
 if name in ('bay','fir'):
  if name=='bay':
   assert text.startswith('---\n')
   text=text.split('---\n',2)[1]
  meta=yaml.safe_load(text)
  assert meta['id']=='R1' and meta['parent']=='G1' and meta['goal']
def churn(a,b):
 delta=list(difflib.ndiff(a.splitlines(keepends=True),b.splitlines(keepends=True)))
 return sum(x.startswith(('+ ','- ')) for x in delta),sum(tokens(x[2:]) for x in delta if x.startswith('+ '))
def summarize(name,initial,state,checks):
 total=reads=added=lines=guide=0
 stages=[]
 for step,check in zip(state,checks,strict=True):
  cur=step['files']
  n=notes(cur)
  validate(name,n)
  units=sum(r[0]+r[1] for r in step['rows'])
  total+=units
  reads+=tokens(notes(initial))
  l,w=churn(notes(initial),n)
  added+=w
  lines+=l
  guide+=churn(initial['Guide.md'],cur['Guide.md'])[0]
  stages.append(dict(tokens=units,calls=len(step['rows']),note_churn=l,failed=[k for k,v in check.items() if v!='PASS']))
  initial=cur
 return dict(tokens=total,note_input=reads,note_added=added,note_share_pct=round(100*(reads+added)/total,1),note_churn=lines,guide_churn=guide,steps=stages)
if __name__=='__main__':
 for name in names:
  data=json.loads((here/(name+'.json')).read_text())
  print(name,summarize(name,**data))
