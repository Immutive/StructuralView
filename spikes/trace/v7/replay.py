"""Apply only to fresh directories created with prepare.py."""
from pathlib import Path
import sys,subprocess,json
here=Path(__file__).resolve().parent
for k,name in zip('ABCDEF','oak gold birch sky jade rose'.split()):
    state=json.loads((here/(k+'.json')).read_text())
    if '--fixed' in sys.argv and k in 'AB':
        state=json.loads((here/(k+'-fixed.json')).read_text())
    d=Path(sys.argv[1]).resolve()/name
    subprocess.run(['git','apply','--check','-'],cwd=d,input=state['patch'].encode(),check=True)
    subprocess.run(['git','apply','-'],cwd=d,input=state['patch'].encode(),check=True)
    if '--check' in sys.argv:
        p=subprocess.run(['./check'],cwd=d,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        print(k,p.returncode,p.stdout[-300:],flush=True)
        p.check_returncode()
