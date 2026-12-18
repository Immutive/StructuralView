import sys,shutil,subprocess
from pathlib import Path
here=Path(__file__).resolve().parent
repo=here.parents[2]
names=['bay','elm','fir','ice']
def prepare(base,lib,gen):
 base.mkdir()
 shutil.copy(here.parent/'v3/global.json',base)
 shutil.copy(lib,base/'Immutive.StructuralView.dll')
 shutil.copy(gen,base/'Immutive.StructuralView.Generator.dll')
 for name,form in zip(names,['front','none','yaml','md']):
  d=base/name
  d.mkdir()
  shutil.copy(repo/'site/Scenarios/Case22.cs',d)
  shutil.copy(repo/'src/StructuralView/StructureReportValue.cs',d/'Report.txt')
  for sub in ['docs','src','tests']:shutil.copytree(repo/sub,d/sub,ignore=shutil.ignore_patterns('bin','obj'))
  shutil.copy(here.parent/'v6/meter.py',d)
  (d/'App.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings><EnableDefaultCompileItems>false</EnableDefaultCompileItems><NuGetAudit>false</NuGetAudit><DefineConstants>STRUCTURAL_VIEW</DefineConstants></PropertyGroup><ItemGroup><Compile Include="Case22.cs;Recovery.cs;Check.cs"/><Analyzer Include="../Immutive.StructuralView.Generator.dll"/><Reference Include="Immutive.StructuralView" HintPath="../Immutive.StructuralView.dll"/></ItemGroup></Project>''')
  (d/'check').write_text('#!/bin/bash\ndotnet build App.csproj -c Release -m:1 -v:q && dotnet bin/Release/net10.0/App.dll\n')
  (d/'check').chmod(0o755)
  (d/'Recovery.cs').write_text('using Price = Immutive.StructuralView.StructureReportValue<decimal>;\nnamespace Scenarios.Case22;\ninternal static class Recovery\n{\n}\n')
  (d/'Check.cs').write_text('using Scenarios.Case22;\nusing Price = Immutive.StructuralView.StructureReportValue<decimal>;\nif (!Example.Run(25).Contains("#7")) throw new Exception();\n')
  (d/'Guide.md').write_text('# 回復商品の確認 / Checking recovered products\n')
  goal="商品の取込状況を誤認しない"
  why="同じ表示でもエラーと通常の文字列は異なる。商品は表示位置でなくIDで識別する。"
  if form=='md':(d/'note.md').write_text('# '+goal+'\n'+why+'\n')
  if form=='front':(d/'note.md').write_text('---\nid: R1\nparent: G1\ngoal: '+goal+'\n---\n'+why+'\n')
  if form=='yaml':(d/'note.yaml').write_text('id: R1\nparent: G1\ngoal: '+goal+'\nwhy: '+why+'\n')
  (d/'rules').write_text("製品例を利用する隔離試作。変更はRecovery.cs、Check.cs（回帰検査を追加）、Guide.md（利用者向け日英を簡潔に現行化）"+("、note.*（設計意図・制約を既存形式で最小限保守。G1はgoalのID）" if form!='none' else 'のみ。開発文書は追加しない')+"。./check を実行。既存の有効なテストは維持。外部・他ディレクトリ・Git履歴参照禁止。現在のファイル内で自由調査可能。短時間で完結。")
  for cmd in [['git','init','-q'],['git','add','.']]:subprocess.run(cmd,cwd=d,check=True)
def stage(base,n):
 for name in names:
  d=base/name
  (d/'task').write_text((d/'rules').read_text()+'\n'+(here/'tasks.txt').read_text().splitlines()[n-1]+'\n')
  (d/'start').write_text('cat task Recovery.cs Check.cs Guide.md; if ls note.* >/dev/null 2>&1; then cat note.*; fi; head -12 Case22.cs\n')
if __name__=='__main__':
 base=Path(sys.argv[1]).resolve()
 if len(sys.argv)==4: prepare(base,*sys.argv[2:])
 stage(base,int(sys.argv[2]) if len(sys.argv)==3 else 1)
