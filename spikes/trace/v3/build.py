"""Build disposable copies. Never edit product sources in the checkout."""
from pathlib import Path
import subprocess, shutil, sys, json
here=Path(__file__).resolve().parent
root=here.parents[2]
work=here/"obj"/"fixture"
changes=[
 ("key7","Definitions.Selection","StructureRepeat.ByKey/1","return Bind(E.ElementSelector.ByKey(Scope(), key));","if (key is int k && k == 7) throw new InvalidOperationException();"),
 ("index0","Definitions.Selection","StructureRepeat.ByIndex/1","return Bind(E.ElementSelector.ByIndex(Scope(), index));","if (index == 0) throw new InvalidOperationException();"),
 ("coordinate","Definitions.Selection","StructureRepeat.ByCoordinate/1","return Bind(E.ElementSelector.ByCoordinate(definition.Reference, indices));","throw new InvalidOperationException();"),
 ("selection","StructureTree","StructureValue.SelectionIndex","selectionIndex < 0 ? null : selectionIndex","null"),
 ("hidden","StructureDisplayComparison","StructureDisplayComparison.HiddenChangeCount","summary.Hidden;","0;"),
 ("count","StructureDisplayComparison","StructureDisplayComparison.ChangeCount","ChangeCount => Changes.Count;","ChangeCount => Changes.Count - HiddenChangeCount;"),
 ("one","StructureDisplayTree","StructureComparison.ForDisplay/1","return ForDisplay(style, style);","throw new InvalidOperationException();"),
 ("both","StructureDisplayTree","StructureComparison.ForDisplay/2","bool shared = ReferenceEquals(beforeStyle, afterStyle);","throw new InvalidOperationException();"),
 ("save","Definitions","StructureSchema.SaveSelection/0","var fields = RequireSelectionForExport().Export<SelectionOutput.Field, SelectionOutput.Element>(","throw new InvalidOperationException();"),
 ("trees","StructureTree","StructureSchema.CompareTrees/2","ArgumentNullException.ThrowIfNull(before);","throw new InvalidOperationException();"),
 ("markdown","StructureDisplayOutput","StructureDisplayComparison.RenderMarkdown/1","public string RenderMarkdown(StructureLayout? layout = null)","throw new InvalidOperationException();"),
 ("dynamic","Definitions.DynamicSelection","StructureElementSelector.ByKey/2","return new(repeat, E.ElementSelector.ByKey(scope, keyType, key));","throw new InvalidOperationException();")
]

def prepare():
    if work.exists():
        shutil.rmtree(work)
    for name,refs in [('Lib',[]),('Core',['Lib']),('Cases',['Core','Lib'])]:
        dest=work/name
        dest.mkdir(parents=True)
        project='''<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>net10.0</TargetFramework>
<EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
<DefineConstants>STRUCTURAL_VIEW</DefineConstants>
<ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>
<LangVersion>14.0</LangVersion><NuGetAudit>false</NuGetAudit></PropertyGroup>
<ItemGroup><Analyzer Include="../../../bin/Release/net10.0/Immutive.StructuralView.Generator.dll"/>
'''
        if name=="Lib": project=project.replace("<PropertyGroup>", "<PropertyGroup><AssemblyName>Immutive.StructuralView</AssemblyName>")
        for ref in refs:
            project+=f'<ProjectReference Include="../{ref}/{ref}.csproj"/>\n'
        (dest/(name+'.csproj')).write_text(project+'</ItemGroup></Project>')
    for source,name in [('src/StructuralView','Lib'),('site/Scenarios','Cases')]:
        for path in (root/source).rglob("*.cs"):
            rel=path.relative_to(root/source)
            if set(rel.parts)&{"obj","bin"}: continue
            out=work/name/rel
            out.parent.mkdir(exist_ok=True,parents=True)
            shutil.copyfile(path,out)
    for f in ['tests/OrderExample/Order.cs','examples/ViewComposition/PricedLine.cs']:
        shutil.copyfile(root/f,work/'Core'/Path(f).name)
    (work/'Lib/Probe.cs').write_text('public static class Probe { public static string? Mode; }')
    for key,file,member,needle,edit in changes:
        path=work/'Lib'/(file+'.cs')
        text=path.read_text(encoding='utf-8-sig')
        cond=f'global::Probe.Mode == "{key}"'
        if key in ('selection','hidden','count'):
            new={'selection':f'{cond} ? null : ({needle})','hidden':f'{cond} ? 0 : summary.Hidden;',
                 'count':f'ChangeCount => {cond} ? Changes.Count - HiddenChangeCount : Changes.Count;'}[key]
        elif key=='markdown':
            needle+='\n    {'
            new=needle+f' if ({cond}) {edit}'
        else:
            new=f'if ({cond}) {{ {edit} }} '+needle
        if key=='markdown':
            assert text.count(needle)==2
            a,b=text.rsplit(needle,1)
            text=a+new+b
        else:
            assert text.count(needle)==1,(key,text.count(needle))
            text=text.replace(needle,new)
        path.write_text(text,encoding='utf8')
    (work/'targets.json').write_text(json.dumps({x[0]:x[2] for x in changes}))
    subprocess.run(['dotnet','build','-m:1','-c','Release','obj/fixture/Cases/Cases.csproj'],cwd=here,check=True)

if __name__=='__main__':
    prepare()
