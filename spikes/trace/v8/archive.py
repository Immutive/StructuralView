from metrics import *
base=Path(sys.argv[1]).resolve()
for name in names:
 d=base/name
 state=json.loads((base/(name+'.json')).read_text())
 checks=json.loads((base/(name+'.tests')).read_text())
 initial={f:subprocess.check_output(['git','show',':'+f],cwd=d).decode() for f in state[0]['files']}
 record=dict(initial=initial,state=state,checks=checks)
 (here/(name+'.json')).write_text(json.dumps(record,ensure_ascii=False,indent=1)+'\n')
 print(name,summarize(name,**record))
