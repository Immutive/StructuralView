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
var analyzer = new SnapshotAnalyzer();
var cases = new Dictionary<string,int>{
    ["Good"]=0,["Nested"]=0,["ArrayCase"]=2,["ListCase"]=2,["View"]=1,
    ["Safe"]=0,["Unsafe"]=2,["Setter"]=2,["Cache"]=2,["Unknown"]=1,
    ["External"]=1,["Link"]=0,["Open"]=1,["Child"]=1,["Transit"]=2};
await Verify(compilation,cases);
foreach(var file in new[]{"Legacy","Orders"})
{
    var text=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,file+".txt"));
    var real=compilation.RemoveAllSyntaxTrees().AddSyntaxTrees(CSharpSyntaxTree.ParseText(
        "global using System; global using System.Collections.Generic;\n"+text));
    foreach(var d in real.GetDiagnostics().Where(x=>x.Severity==DiagnosticSeverity.Error)) throw new Exception(d.ToString());
    await Verify(real,file=="Legacy"?new(){["Order"]=0,["Line"]=0}:new(){["Order"]=1,["Line"]=0,["ShippingOptions"]=0});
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
    var names=c.SyntaxTrees.Single().GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax>()
        .Select(t=>t.Identifier.ValueText).ToHashSet();
    foreach(var (name,state) in expected)
    {
        if(!names.Contains(name)) throw new Exception(name);
        var actual=diagnostics.SingleOrDefault(d=>d.GetMessage()==name);
        if((actual==null?0:actual.Id=="IMM001"?2:1)!=state) throw new Exception(name);
    }
    if(diagnostics.Length!=expected.Values.Count(x=>x!=0)) throw new Exception();
    Console.WriteLine($"PASS {Environment.Version} types={expected.Count} diagnostics={diagnostics.Length} elapsed={Stopwatch.GetElapsedTime(start)}");
}

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SnapshotAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Mutable=new("IMM001","Mutable state","{0}","Immutability",DiagnosticSeverity.Warning,true);
    private static readonly DiagnosticDescriptor Unknown=new("IMM002","Unverified state","{0}","Immutability",DiagnosticSeverity.Warning,true);
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics=>[Mutable,Unknown];
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start=>{
            var compilation=start.Compilation;
            var marker=compilation.GetTypeByMetadataName("ImmutableAttribute");
            var list=compilation.GetTypeByMetadataName("System.Collections.Generic.List`1");
            var array=compilation.GetTypeByMetadataName("System.Collections.Immutable.ImmutableArray`1");
            bool Marked(INamedTypeSymbol t)=> t.GetAttributes().Any(a=>marker!=null && SymbolEqualityComparer.Default.Equals(a.AttributeClass,marker)) ||
                (t.ContainingNamespace.ToDisplayString() is "LegacyOrders" or "OrderExample" && !t.IsStatic);
            start.RegisterSymbolAction(ctx=>{
                var t=(INamedTypeSymbol)ctx.Symbol;
                if(!Marked(t)) return;
                var state=Inspect(t,new(SymbolEqualityComparer.Default));
                if(state!=0) ctx.ReportDiagnostic(Diagnostic.Create(state==2?Mutable:Unknown,t.Locations[0],t.Name));
            },SymbolKind.NamedType);
            // 0 verified within this field model, 1 unknown, 2 mutable
            int Inspect(ITypeSymbol symbol,HashSet<ITypeSymbol> path)
            {
                if(symbol.SpecialType is SpecialType.System_Decimal or SpecialType.System_Int32 or SpecialType.System_String) return 0;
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
        });
    }
}
