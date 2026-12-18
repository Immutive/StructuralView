from collect import names,here,base,count,json,subprocess
for k in 'AB':
    d=base/names[k]
    rec=json.loads((here/(k+'.json')).read_text())
    rows=[]
    for line in (d/'.meter').read_text().splitlines()[len(rec['rows']):]:
        cmd,out,rc,t=json.loads(line)
        rows.append([count(cmd),count(out),rc,t])
    patch=subprocess.check_output(['git','diff','--','Check.cs','src','docs','intent.*'],cwd=d).decode()
    tests=json.loads((base/(names[k]+'.run')).read_text())
    assert len(tests)==18 and all(s=='PASS' for s in tests.values())
    (here/(k+'-fixed.json')).write_text(json.dumps(dict(rows=rows,tests=tests,patch=patch),ensure_ascii=False,indent=2)+'\n')
