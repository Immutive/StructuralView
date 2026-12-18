import subprocess,sys,json,time
from pathlib import Path
dir=Path(__file__).resolve().parent
cmd=sys.stdin.read()
start=time.monotonic()
p=subprocess.run(['bash','-c',cmd],cwd=dir,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
out=p.stdout.decode(errors='replace')
with (dir/'.meter').open('a') as f:f.write(json.dumps([cmd,out,p.returncode,round(time.monotonic()-start,3)])+'\n')
print(out,end='')
sys.exit(p.returncode)
