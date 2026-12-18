"""Use a new empty path. Build unchanged sources, replay all submitted stages."""
from setup import *
import tempfile,json
base=Path(sys.argv[1]).resolve()
with tempfile.TemporaryDirectory() as tmp:
  models=Path(tmp)/'models'
  subprocess.run([sys.executable,here.parent/'v7/prepare.py',models],check=True)
  p=models/'oak'
  subprocess.run(['bash','check'],cwd=p,check=True)
  prepare(base,p/'src/StructuralView/bin/Release/net10.0/Immutive.StructuralView.dll',
          p/'src/StructuralView.Generator/bin/Release/net10.0/Immutive.StructuralView.Generator.dll')
for name in names:
 data=json.loads((here/(name+'.json')).read_text())
 (base/(name+'.json')).write_text(json.dumps(data['state']))
 if '--self' in sys.argv:
  for item in data['state']:
   for f in ['Check.cs','Recovery.cs']:(base/name/f).write_text(item['files'][f])
   subprocess.run(['bash','check'],cwd=base/name,check=True)
subprocess.run([sys.executable,here/'verify.py',base],check=True)
for name in names:
 assert json.loads((base/(name+'.tests')).read_text())==json.loads((here/(name+'.json')).read_text())['checks']
