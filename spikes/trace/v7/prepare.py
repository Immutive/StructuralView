from pathlib import Path
import sys,shutil,subprocess,yaml
here=Path(__file__).resolve().parent
repo=here.parents[2]
base=Path(sys.argv[1]).resolve()
base.mkdir()
shutil.copy(here.parent/'v3/global.json',base)
for name,kind in zip('jade birch oak rose gold sky'.split(),'ypnynp'):
 d=base/name
 d.mkdir()
 for sub in ['src','docs','tests','site','examples']:
  shutil.copytree(repo/sub,d/sub,ignore=shutil.ignore_patterns('bin','obj'))
 shutil.copy(repo/'AGENTS.md',d)
 shutil.copy(here/'task.txt',d)
 shutil.copy(here.parent/'v6/meter.py',d)
 if kind=='y':shutil.copy(here/'intent.yaml',d)
 if kind=='p':
  lines=['。'.join(row.values())+'。' for row in yaml.safe_load((here/'intent.yaml').read_text())]
  (d/'intent.txt').write_text('\n'.join(lines))
 for folder,label,extra in [
 ('src/StructuralView.Generator','Immutive.StructuralView.Generator','''<Compile Include="../StructuralView/Engine/KnownScalarTypes.cs;../StructuralView/Engine/DisplayResourcePattern.cs"/>
 <Reference Include="Microsoft.CodeAnalysis" HintPath="$(MSBuildToolsPath)/Roslyn/bincore/Microsoft.CodeAnalysis.dll"/>
 <Reference Include="Microsoft.CodeAnalysis.CSharp" HintPath="$(MSBuildToolsPath)/Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll"/>'''),
 ('src/StructuralView','Immutive.StructuralView',''),
 ('.','Trial','''<Compile Include="Check.cs"/><ProjectReference Include="src/StructuralView/Lib7.csproj"/>
 <ProjectReference Include="src/StructuralView.Generator/Gen7.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false"/>''')]:
  flags='<OutputType>Exe</OutputType><EnableDefaultCompileItems>false</EnableDefaultCompileItems>' if folder=='.' else ''
  (d/folder/('Trial.csproj' if folder=='.' else 'Gen7.csproj' if folder.endswith('Generator') else 'Lib7.csproj')).write_text(f'''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><AssemblyName>{label}</AssemblyName>{flags}
<TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><DefineConstants>STRUCTURAL_VIEW</DefineConstants><NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup>{extra}</ItemGroup></Project>''')
 (d/'Check.cs').write_text('using Immutive.StructuralView;\nConsole.WriteLine(Sample.StructureSchema.Read(new Sample(1)).Values.Single().Value);\n[GenerateStructureSchema("test")] internal sealed record Sample(int X);\n')
 (d/'check').write_text('#!/bin/bash\ndotnet build Trial.csproj -m:1 -c Release -v:q && dotnet bin/Release/net10.0/Trial.dll\n')
 (d/'check').chmod(0o755)
 for cmd in [['git','init','-q'],['git','add','.']]:subprocess.run(cmd,cwd=d,check=True)
