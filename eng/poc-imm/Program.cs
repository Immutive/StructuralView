using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Diagnostics;

// Standalone symbol analysis prototype. No analyzer is installed in consumer builds.
var source = """
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
sealed class ImmutableAttribute : Attribute {}
[Immutable] sealed record Good(int Id,string Name);
[Immutable] sealed record Nested(Good Item);
[Immutable] sealed record ArrayCase(int[] Data);
[Immutable] sealed record ListCase(List<int> Data);
[Immutable] sealed record View(IReadOnlyList<int> Data);
[Immutable] sealed record Safe(ImmutableArray<Good> Items);
[Immutable] sealed record Unsafe(ImmutableArray<List<int>> Items);
[Immutable] sealed class Setter { public int X {get;set;} }
[Immutable] sealed class Cache { private int cache; public int Get()=>++cache; }
[Immutable] sealed record Unknown<T>(T Data);
[Immutable] sealed record External(Uri Data);
[Immutable] sealed record Link(Link Next, int Value);
[Immutable] class Open {}
[Immutable] sealed class Child : Open {}
[Immutable] sealed record Transit(ListCase Data);
""";
var refs=((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
    .Select(path=>MetadataReference.CreateFromFile(path));
var compilation=CSharpCompilation.Create("Examples",[CSharpSyntaxTree.ParseText(source)],refs,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
foreach(var error in compilation.GetDiagnostics().Where(d=>d.Severity==DiagnosticSeverity.Error))
    throw new Exception(error.ToString());
var marker=compilation.GetTypeByMetadataName("ImmutableAttribute")!;
var list=compilation.GetTypeByMetadataName("System.Collections.Generic.List`1")!;
var array=compilation.GetTypeByMetadataName("System.Collections.Immutable.ImmutableArray`1")!;
var types=compilation.Assembly.GlobalNamespace.GetTypeMembers().Where(Marked).ToArray();
var expected=new Dictionary<string,int>{
    ["Good"]=0,["Nested"]=0,["ArrayCase"]=2,["ListCase"]=2,["View"]=1,
    ["Safe"]=0,["Unsafe"]=2,["Setter"]=2,["Cache"]=2,["Unknown"]=1,
    ["External"]=1,["Link"]=0,["Open"]=1,["Child"]=1,["Transit"]=2};
if(types.Length!=expected.Count) throw new Exception("coverage");
foreach(var t in types)
{
    var result=Inspect(t,new(SymbolEqualityComparer.Default));
    Console.WriteLine($"{t.Name} {result}");
    if(result!=expected[t.Name]) throw new Exception(t.Name);
}
for(int j=0;j<8;j++)
{
    var bytes=GC.GetAllocatedBytesForCurrentThread();
    var start=Stopwatch.GetTimestamp();
    int checksum=0;
    for(int i=0;i<1000;i++)
        foreach(var t in types) checksum+=Inspect(t,new(SymbolEqualityComparer.Default));
    var us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
    var allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
    if(checksum!=expected.Values.Sum()*1000) throw new Exception();
    if(j>0) Console.WriteLine($"PASS {Environment.Version} classifications=15000 us={us} bytes={allocated}");
}
bool Marked(INamedTypeSymbol t)=>t.GetAttributes().Any(a=>SymbolEqualityComparer.Default.Equals(a.AttributeClass,marker));
// 0 verified within this field model, 1 unknown, 2 mutable
int Inspect(ITypeSymbol symbol,HashSet<ITypeSymbol> path)
{
    if(symbol.SpecialType is SpecialType.System_Int32 or SpecialType.System_String) return 0;
    if(symbol is IArrayTypeSymbol) return 2;
    if(symbol is not INamedTypeSymbol t) return 1;
    if(SymbolEqualityComparer.Default.Equals(t.OriginalDefinition,list)) return 2;
    if(SymbolEqualityComparer.Default.Equals(t.OriginalDefinition,array)) return Inspect(t.TypeArguments[0],path);
    if(!Marked(t)||!t.IsSealed||t.BaseType?.SpecialType!=SpecialType.System_Object) return 1;
    if(path.Count>=64) return 1;
    if(!path.Add(t)) return 0;
    int state=0;
    foreach(var f in t.GetMembers().OfType<IFieldSymbol>().Where(f=>!f.IsStatic))
        state=Math.Max(state,f.IsReadOnly ? Inspect(f.Type,path) : 2);
    path.Remove(t);
    return state;
}
