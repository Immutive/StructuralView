using System.Reflection;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

if (args is ["--trace", var folder])
{
    TraceAnalysis.Run(folder);
    return;
}

if (args.Length != 0 || !File.Exists("StructuralView.slnx"))
    throw new ArgumentException("Run dotnet run --project eng/PlaygroundApi -c Release from the repository root.");

InventoryChecks.Run();
const string home = "artifacts/playground-api";
const string dll = "Immutive.StructuralView";
var generator = Assembly.LoadFrom($"src/StructuralView.Generator/bin/Release/netstandard2.0/{dll}.Generator.dll")
    .GetType($"{dll}.Generator.StructureSchemaGenerator", throwOnError: true)!;
var api = new Inventory();
foreach (var project in new[] { "Scenarios", "Workflows" })
{
    // Use the actual source list, reference assemblies, defines and language version from MSBuild.
    // MSBuild が解決したソース、参照、条件付きコンパイルの定数、言語バージョンを使う。
    using var inputs = JsonDocument.Parse(File.ReadAllBytes($"{home}/{project}.json"));
    var props = inputs.RootElement.GetProperty("Properties");
    if (!LanguageVersionFacts.TryParse(props.GetProperty("LangVersion").GetString(), out var language))
        throw new InvalidDataException("Unknown language version.");
    var parse = new CSharpParseOptions(language, preprocessorSymbols:
        props.GetProperty("DefineConstants").GetString()!.Split(';', StringSplitOptions.RemoveEmptyEntries));
    IEnumerable<string> Files(string name) => inputs.RootElement.GetProperty("Items")
        .GetProperty(name).EnumerateArray().Select(i => i.GetProperty("FullPath").GetString()!);
    var trees = Files("Compile").Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file), parse,
        Path.GetRelativePath(Environment.CurrentDirectory, file).Replace('\\', '/'))).ToArray();
    var references = Files("ReferencePath").Select(file => MetadataReference.CreateFromFile(file)).ToArray();
    var source = CSharpCompilation.Create(project, trees, references,
        new CSharpCompilationOptions(project == "Scenarios" ? OutputKind.DynamicallyLinkedLibrary : OutputKind.ConsoleApplication,
            nullableContextOptions: NullableContextOptions.Enable));
    var driver = CSharpGeneratorDriver.Create(
        [((IIncrementalGenerator)Activator.CreateInstance(generator)!).AsSourceGenerator()], parseOptions: parse);
    driver.RunGeneratorsAndUpdateCompilation(source, out var compiled, out var diagnostics);
    var errors = diagnostics.Concat(compiled.GetDiagnostics()).Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
    if (errors.Count != 0) throw new InvalidDataException(string.Join("\n", errors));
    var library = (IAssemblySymbol)compiled.GetAssemblyOrModuleSymbol(
        references.Single(r => Path.GetFileName(r.FilePath) == dll + ".dll"))!;
    api.Declare(library.GlobalNamespace);
    foreach (var tree in trees.Where(t => t.FilePath.StartsWith("site/Scenarios/Case", StringComparison.Ordinal)
            || t.FilePath.StartsWith("examples/Workflows/", StringComparison.Ordinal)
                && !t.FilePath.Contains("/obj/", StringComparison.Ordinal) && !t.FilePath.EndsWith("/Program.cs", StringComparison.Ordinal)))
        api.Collect(compiled.GetSemanticModel(tree), library);
}
api.Save($"{home}/members.json");
