import subprocess,sys,shutil,re
from pathlib import Path
here=Path(__file__).resolve().parent
base=Path(sys.argv[1]).resolve()
def check(d,baseline=False):
    copy=base/('verify-'+d.name)
    if copy.exists():shutil.rmtree(copy)
    shutil.copytree(d,copy,ignore=shutil.ignore_patterns('.git','bin','obj','.meter'))
    shutil.copy(here.parents[2]/'Directory.Build.props',copy)
    shutil.copy(here/'oracle.cs.txt',copy/'Check.cs')
    def run(folder,project):
        p=subprocess.run(['dotnet','run','-c','Release','--project',project],cwd=folder,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        if p.returncode:print(p.stdout[:1200])
        return p.stdout.strip().splitlines() if not p.returncode else None
    result={} if baseline else {'checks':run(copy,'Check.csproj')}
    for name in ['SelectionContracts','DisplayContracts']:
        folder=copy/'tests'/name
        project=folder/(name+'.csproj')
        text=project.read_text().replace('net10.0;net11.0','net10.0').replace('</PropertyGroup>','<NuGetAudit>false</NuGetAudit></PropertyGroup>')
        text=re.sub('<ProjectReference [^>]+/>','',text)
        project.write_text(text.replace('</Project>','''<ItemGroup>
<Analyzer Include="../../../bin/Release/net10.0/Immutive.StructuralView.Generator.dll"/>
<Reference Include="Immutive.StructuralView" HintPath="../../../obj/fixture/Lib/bin/Release/net10.0/Immutive.StructuralView.dll"/>
</ItemGroup></Project>'''))
        result[name]=run(folder,project.name) is not None
    return result
if __name__=='__main__':
    for name in sys.argv[2:]: print(name,check(base/name,name=='original'))
