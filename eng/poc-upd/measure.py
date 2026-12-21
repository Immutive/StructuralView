"""Compare three consumer builds with identical framework and models."""
import subprocess as sp
from pathlib import Path
from tempfile import TemporaryDirectory
from time import perf_counter
from statistics import median
import shutil

root = Path.cwd()
def run(*args):
    sp.run(args, check=True)

with TemporaryDirectory() as tmp:
    base = Path(tmp)
    shutil.copy("global.json", base)
    gen = "src/Immutive.Invariants.Generator"
    old = base / "old"
    shutil.copytree("src", old / "src", ignore=shutil.ignore_patterns("bin","obj"))
    shutil.copy("Directory.Build.props", old)
    (old/gen/"FactorySource.cs").write_bytes(sp.check_output(["git","show","bf89a9f09520af33e7195405a4e720c777b4f86299f49f0d10dd06182d5f0b72:"+gen+"/FactorySource.cs"]))
    run("dotnet","build",old/gen,"-c","Release")
    inspector=base/"inspect"
    inspector.mkdir()
    (inspector/"i.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup></Project>')
    (inspector/"Program.cs").write_text("""using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using var pe=new PEReader(System.IO.File.OpenRead(args[0]));
var md=pe.GetMetadataReader();
int total=0;
foreach(var h in md.MethodDefinitions){
    var m=md.GetMethodDefinition(h);
    if(m.RelativeVirtualAddress!=0) total+=pe.GetMethodBody(m.RelativeVirtualAddress).GetILBytes().Length;
}
System.Console.WriteLine(total);""")
    run("dotnet","build",inspector,"-c","Release")
    source=Path("eng/poc-upd/Program.cs").read_text()
    helper=source[source.index("public readonly struct"):source.index("[GenerateInvariantFactory,")]
    times={}
    for variant in ("off","old","new"):
        d=base/variant if variant!="old" else base/"before"
        d.mkdir()
        analyzer=(old if variant=="old" else root)/gen/"bin/Release/netstandard2.0/Immutive.Invariants.Generator.dll"
        runtime=root/"src/Immutive.Invariants/bin/Release/net10.0/Immutive.Invariants.dll"
        (d/"Models.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
<TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>
<EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles></PropertyGroup>
<ItemGroup><Analyzer Include="{analyzer}"/><Reference Include="Immutive.Invariants"><HintPath>{runtime}</HintPath></Reference></ItemGroup></Project>""")
        body="using Immutive.Invariants;\n"+helper+"internal sealed class GenerateUpdatesAttribute : Attribute {}\n"
        for n in (3,10,50,100):
            for i in range(10):
                body+="[GenerateInvariantFactory"+("" if variant=="off" else ", GenerateUpdates")+"] public sealed partial class M"+str(n)+"_"+str(i)+" {"
                body+="".join("public int P"+str(j)+" {get;}" for j in range(n))
                body+="[Invariant(nameof(P0))] private static bool Valid(int x)=>x>=0;}\n"
        (d/"Models.cs").write_text(body)
        run("dotnet","build",d,"-c","Release")
        dll=d/"bin/Release/net10.0/Models.dll"
        il=int(sp.check_output(["dotnet",inspector/"bin/Release/net10.0/i.dll",dll]))
        files=list(d.rglob("*.Factory.g.cs"))
        assert len(files)==40
        print("METRIC",variant,sum(x.stat().st_size for x in files),dll.stat().st_size,il,flush=True)
        times[d]=[]
    for i in range(6):
        for d in list(times)[::1 if i%2==0 else -1]:
            start=perf_counter()
            run("dotnet","build",d,"--no-restore","--no-incremental","-c","Release","-v:q")
            times[d].append(round((perf_counter()-start)*1000))
    for d,v in times.items():
        print("TIMING",d.name,median(v),v)
