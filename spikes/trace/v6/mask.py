from collect import blind,base,here
for judge,order in [('j1','DEBAC'),('j2','CBAED'),('j3','XY'),('j4','YX')]:
    folder=base/judge
    folder.mkdir(exist_ok=True)
    (folder/'prompt').write_text((here/'task.txt').read_text()+'\n'+(here/'rubric.txt').read_text())
    for i,k in enumerate(order):
        try: (folder/str(i+1)).write_text(blind(k))
        except FileNotFoundError: pass
