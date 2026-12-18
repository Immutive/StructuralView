import sys,shutil,subprocess,json
from pathlib import Path
here=Path(__file__).resolve().parent
root=here.parents[2]
sys.path[:0]=[str(here.parent/'v3'),str(here.parent/'v5')]
import build,extract
base=Path(sys.argv[1]).resolve()
base.mkdir()
shutil.copytree(build.here/'bin/Release/net10.0',base/'bin/Release/net10.0')
shutil.copy(build.here/'global.json',base)
build.here=base
build.work=base/'obj/fixture'
targets={x[0]:x[2] for x in build.changes}
build.changes=[]
build.prepare()
(build.work/'targets.json').write_text(json.dumps(targets))
for name in ['static','constructors']:
 out=subprocess.check_output(['dotnet','bin/Release/net10.0/Impact.dll',name],cwd=base)
 (base/name).write_text(json.dumps({targets[k]:v for k,v in json.loads(out).items()},indent=1))
