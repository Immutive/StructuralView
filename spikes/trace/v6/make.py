from pathlib import Path
import sys,shutil,subprocess
here=Path(__file__).resolve().parent
root=here.parents[2]
sys.path.insert(0,str(here.parent/'v5'))
import extract
base=Path(sys.argv[1]).resolve()
idx=extract.Index()
idx.parts=[p for p in idx.parts if not p.path.endswith('.yaml')]
from collections import Counter
idx.df=Counter(t for p in idx.parts for t in p.words|p.heading)
auto=''.join(idx.extract(q,1024) for q in (here/'task.txt').read_text().splitlines()[1:3])
ros='Roslyn API→Case番号（変更前、直接、次に深さ4までの候補）\n'+'\n'.join((base/t).read_text() for t in ('static','constructors'))
for n,(r,a,y) in enumerate([(0,0,0),(1,0,0),(0,1,0),(1,1,0),(1,1,1)]):
 d=base/['lime','iris','snow','fern','opal'][n]
 d.mkdir()
 for sub in ['docs','tests','src','site','examples']:
  shutil.copytree(root/sub,d/sub,ignore=shutil.ignore_patterns('obj','bin','node_modules'))
 for f in ['task.txt','meter.py']:shutil.copy(here/f,d)
 for f in ['AGENTS.md','README.md']:shutil.copy(root/f,d)
 (d/'context.txt').write_text((ros if r else '')+(auto if a else ''))
 if y:
  shutil.copy(here.parent/'v2/knowledge.yaml',d)
  with (d/'context.txt').open('a') as f:f.write((d/'knowledge.yaml').read_text())
 (d/'Check.cs').write_text('Console.WriteLine(Scenarios.Case17.Example.Run(50));\nConsole.WriteLine(Scenarios.Case49.Example.Run(50));\n')
 (d/'Check.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings><EnableDefaultCompileItems>false</EnableDefaultCompileItems><NuGetAudit>false</NuGetAudit><DefineConstants>STRUCTURAL_VIEW</DefineConstants></PropertyGroup><ItemGroup><Compile Include="Check.cs;site/Scenarios/Case17.cs;site/Scenarios/Case49.cs"/><Analyzer Include="../bin/Release/net10.0/Immutive.StructuralView.Generator.dll"/><Reference Include="Immutive.StructuralView" HintPath="../obj/fixture/Lib/bin/Release/net10.0/Immutive.StructuralView.dll"/></ItemGroup></Project>''')
 (d/'check').write_text('#!/bin/bash\ndotnet run --project Check.csproj -c Release\n')
 (d/'check').chmod(0o755)
 subprocess.run(['git','init','-q'],cwd=d,check=True)
 subprocess.run(['git','add','.'],cwd=d,check=True)
 print(d,extract.count((d/'context.txt').read_text()))
