from pathlib import Path
import subprocess,sys,shutil,json,tempfile
here=Path(__file__).resolve().parent
def run(d):
    with tempfile.TemporaryDirectory(dir=d.parent) as tmp:
        work=Path(tmp)
        shutil.copytree(d/'src',work/'src',ignore=shutil.ignore_patterns('obj','bin'))
        for name in ['Trial.csproj','check']:shutil.copy(d/name,work)
        lib=work/'src/StructuralView'
        (lib/'Probe.cs').write_text('public static class Probe { public static int Calls; }')
        path=lib/'Engine/Runtime/Comparison.cs'
        s=path.read_text()
        key='public bool HasChanges\n    {\n        get\n        {'
        assert s.count(key)==1
        path.write_text(s.replace(key,key+'\n            Interlocked.Increment(ref global::Probe.Calls);'))
        result={}
        for unit in ['oracle','shadow']:
            shutil.copy(here/(unit+'.cs.txt'),work/'Check.cs')
            p=subprocess.run(['./check'],cwd=work,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
            if p.returncode:
                print(d.name,unit,p.stdout[-1600:],flush=True)
                result[unit]='build/run failure'
            else:
                result.update(line.split() for line in p.stdout.splitlines() if len(line.split())==2 and line.split()[0][0].islower())
        return result
if __name__=='__main__':
    from concurrent.futures import ThreadPoolExecutor
    def trial(item):
        d=Path(item).resolve()
        res=run(d)
        (d.parent/(d.name+'.run')).write_text(json.dumps(res))
        print(d.name,res,flush=True)
    with ThreadPoolExecutor(2) as pool:list(pool.map(trial,sys.argv[1:]))
