using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var constructors=args is ["constructors"];
var deep=constructors || args is ["deep"];
var root = Path.GetFullPath("obj/fixture");
var targets = JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(root+"/targets.json"))!;
var json = new JsonSerializerOptions { WriteIndented=true };
var bin = root+"/Cases/bin/Release/net10.0/";
if (args is ["run",var mode])
{
    var load = AssemblyLoadContext.Default;
    var lib = load.LoadFromAssemblyPath(bin+"Immutive.StructuralView.dll");
    load.LoadFromAssemblyPath(bin+"Core.dll");
    var samples = load.LoadFromAssemblyPath(bin+"Cases.dll").GetType("Scenarios.Samples")!;
    if ((int)samples.GetProperty("Count")!.GetValue(null)! != 49) throw new Exception("case inventory changed");
    var run = samples.GetMethod("Run")!.CreateDelegate<Func<int,int,string>>();
    if (mode!="baseline" && !targets.ContainsKey(mode)) throw new ArgumentException(mode);
    lib.GetType("Probe")!.GetField("Mode")!.SetValue(null,mode);
    var inputs = JsonSerializer.Deserialize<int[]>(JsonDocument.Parse(File.ReadAllText("forecast.json")).RootElement.GetProperty("inputs"))!;
    var results = new Dictionary<string,string>();
    for (int n=1;n<=49;n++)
    foreach (int input in inputs)
    {
        string id = $"{n}/{input}";
        try { results[id]="ok:"+run(n,input); }
        catch (Exception e) when (mode!="baseline") { results[id]="error:"+e.GetType().Name; }
    }
    Console.WriteLine(JsonSerializer.Serialize(results));
    return;
}
if (!deep && args is not ["static"]) throw new ArgumentException("static | deep | constructors | run MODE");
var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
    .Where(f=>Path.GetDirectoryName(f)==Path.GetDirectoryName(typeof(object).Assembly.Location))
    .Select(f=>(MetadataReference)MetadataReference.CreateFromFile(f)).ToList();
var parse = new CSharpParseOptions(LanguageVersion.CSharp14,preprocessorSymbols:["STRUCTURAL_VIEW"]);
var models = new Dictionary<string,CSharpCompilation>();
foreach(var project in new[]{"Lib","Core","Cases"})
{
    var dir=root+"/"+project;
    var name=project=="Lib"?"Immutive.StructuralView":project;
    var trees=Directory.GetFiles(dir,"*.cs",SearchOption.AllDirectories)
        .Where(p=>!Path.GetRelativePath(dir,p).Replace('\\','/').StartsWith("obj/") ||
            Path.GetRelativePath(dir,p).Replace('\\','/').StartsWith("obj/Release/net10.0/") && p.EndsWith(".g.cs"))
        .Select(p=>CSharpSyntaxTree.ParseText(File.ReadAllText(p),parse,p)).ToArray();
    var model=CSharpCompilation.Create(name,trees,references,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,nullableContextOptions:NullableContextOptions.Enable));
    var errors=model.GetDiagnostics().Where(d=>d.Severity==DiagnosticSeverity.Error).Take(5).ToArray();
    if(errors.Length>0) throw new Exception(string.Join("\n",errors.AsEnumerable()));
    models[name]=model;
    references.Add(model.ToMetadataReference());
}
var sources=models["Cases"].SyntaxTrees;
var cached=new Dictionary<SyntaxTree,SemanticModel>();
var hits = targets.ToDictionary(p=>p.Key,_=>new SortedSet<int>());
for(int n=1;n<=49;n++)
{
    var tree=sources.Single(t=>Path.GetFileName(t.FilePath)==$"Case{n:00}.cs");
    var seen=new Dictionary<ISymbol,int>(SymbolEqualityComparer.Default);
    void Scan(SyntaxNode scope, string assembly, string? overload=null,int depth=0)
    {
        if (!cached.TryGetValue(scope.SyntaxTree,out var model))
            cached[scope.SyntaxTree]=model=models[assembly].GetSemanticModel(scope.SyntaxTree);
        foreach(var expr in scope.DescendantNodes())
        {
            if (expr is SimpleNameSyntax simple)
            {
                if (overload!=null && simple.Identifier.ValueText!=overload) continue;
            }
            else if (!constructors || expr is not BaseObjectCreationExpressionSyntax) continue;
            var s=model.GetSymbolInfo(expr).Symbol?.OriginalDefinition;
            if (s is not (IMethodSymbol or IPropertySymbol)) continue;
            if (seen.TryGetValue(s,out var previous) && previous<=depth) continue;
            seen[s]=depth;
            if(s.ContainingAssembly.Name=="Immutive.StructuralView")
            {
                var name=s.ContainingType.Name+"."+s.Name+(s is IMethodSymbol method ? "/"+method.Parameters.Length : "");
                foreach(var pair in targets)
                    if(pair.Value==name) hits[pair.Key].Add(n);
                if(deep && depth<4 || !deep && s is IMethodSymbol && targets.ContainsValue(name))
                    foreach(var syntax in s.DeclaringSyntaxReferences)
                        Scan(syntax.GetSyntax(),s.ContainingAssembly.Name,deep?null:s.Name,depth+1);
            }
            else if(s.ContainingAssembly.Name is "Cases" or "Core")
                foreach(var syntax in s.DeclaringSyntaxReferences) Scan(syntax.GetSyntax(),s.ContainingAssembly.Name);
        }
    }
    Scan(tree.GetRoot(),"Cases");
}
Console.WriteLine(JsonSerializer.Serialize(hits,json));
