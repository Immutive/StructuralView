from pathlib import Path
import json,statistics
here=Path(__file__).resolve().parent
grades=[
 ('CFBAED',['111111111111','111111111111','111111101111','111111101111','111111111111','111111111111']),
 ('DEACFB',['111111111111','111111111111','111111101111','111111111111','111111111111','111111101111'])]
for group in ['AB','CD','EF']:
    values=[]
    for k in group:
        record=json.loads((here/(k+'.json')).read_text())
        tests=record['tests']
        assert len(tests)==18
        assert record['tokens']==sum(r[0]+r[1] for r in record['rows'])
        marks=[bits[order.index(k)] for order,bits in grades]
        assert marks[0]==marks[1]
        fixed=here/(k+'-fixed.json')
        extra=0
        if fixed.exists():
            fix=json.loads(fixed.read_text())
            assert set(fix['tests'])==set(tests) and all(x=='PASS' for x in fix['tests'].values())
            extra=sum(a+b for a,b,*_ in fix['rows'])
        values.append((marks[0].count('1'),sum(x!='PASS' for x in tests.values()),record['tokens'],extra,record['tokens']+extra,record['sizes']['docs']))
        print(k,values[-1])
    print('mean',list(map(statistics.mean,zip(*values))))
