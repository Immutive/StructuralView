using Microsoft.CodeAnalysis.Diagnostics;
using System.Collections.Immutable;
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
var analyzer = new ImmutabilityAnalyzer();
var cases = new Dictionary<string,int>{
    ["Good"]=0,["Nested"]=0,["ArrayCase"]=2,["ListCase"]=2,["View"]=1,
    ["Safe"]=0,["Unsafe"]=2,["Setter"]=2,["Cache"]=2,["Unknown"]=1,
    ["External"]=1,["Link"]=0,["Open"]=1,["Child"]=1,["Transit"]=2};
await Verify(compilation,cases);
foreach(var file in new[]{"Legacy","Orders","Shipment","Stock","ShippingNotice"})
{
    var text=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,file+".txt"));
    if(file=="Stock") text=text.Split("internal static class StockExample")[0];
    if(file=="Shipment") text=text.Split("[GenerateStructureSchema(\"deliveries\")")[0];
    if(file is "Shipment" or "Stock" or "ShippingNotice")
    {
        text=text.Replace("using Immutive.StructuralView;","").Replace("internal sealed ","public sealed ");
        var tree=CSharpSyntaxTree.ParseText(text).GetRoot();
        text=tree.RemoveNodes(tree.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.AttributeListSyntax>(),
            SyntaxRemoveOptions.KeepExteriorTrivia)!.ToFullString();
    }
    var real=compilation.RemoveAllSyntaxTrees().AddSyntaxTrees(CSharpSyntaxTree.ParseText(
        "global using System; global using System.Collections.Generic;\n"+text.Replace("public sealed ", "[global::Immutable] public sealed ")),
        CSharpSyntaxTree.ParseText("sealed class ImmutableAttribute : System.Attribute {}"));
    foreach(var d in real.GetDiagnostics().Where(x=>x.Severity==DiagnosticSeverity.Error)) throw new Exception(d.ToString());
    await Verify(real,file switch {
        "Legacy"=>new(){["Order"]=0,["Line"]=0},
        "Shipment"=>new(){["Shipment"]=0,["Parcel"]=0,["DeliveryWindow"]=0,["Label"]=0,["Dispatch"]=0,["Depot"]=0,["Product"]=0,["DeliveryOptions"]=0},
        "Stock"=>new(){["Stock"]=2,["Product"]=0},
        "ShippingNotice"=>new(){["ShippingNotice"]=0},
        _=>new(){["Order"]=1,["Line"]=0,["ShippingOptions"]=0}
    });
}
async Task Verify(CSharpCompilation c, Dictionary<string,int> expected)
{
    var start=Stopwatch.GetTimestamp();
    var diagnostics=await c.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(analyzer)).GetAnalyzerDiagnosticsAsync();
    foreach(var d in diagnostics)
    {
        Console.WriteLine(d);
        if(d.Id is not ("IMM001" or "IMM002") || !d.Location.IsInSource) throw new Exception(d.ToString());
    }
    var names=c.SyntaxTrees.First().GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax>()
        .Select(t=>t.Identifier.ValueText).ToHashSet();
    foreach(var (name,state) in expected)
    {
        if(!names.Contains(name)) throw new Exception(name);
        var actual=diagnostics.SingleOrDefault(d=>d.GetMessage().StartsWith(name+" ", StringComparison.Ordinal));
        if((actual==null?0:actual.Id=="IMM001"?2:1)!=state) throw new Exception(name);
    }
    if(diagnostics.Length!=expected.Values.Count(x=>x!=0)) throw new Exception();
    Console.WriteLine($"PASS {Environment.Version} types={expected.Count} diagnostics={diagnostics.Length} elapsed={Stopwatch.GetElapsedTime(start)}");
}

