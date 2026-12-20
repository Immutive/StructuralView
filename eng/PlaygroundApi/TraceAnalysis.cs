using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Only the optional trace command supplies isolated MSBuild outputs, including generated sources.
internal static class TraceAnalysis
{
    private const string Library = "Immutive.StructuralView";
    private sealed record Location(string File, int Line);
    private sealed record Member(string Signature, Location Declaration);

    private static CSharpCompilation Load(string path)
    {
        using var input = JsonDocument.Parse(File.ReadAllBytes(path));
        var props = input.RootElement.GetProperty("Properties");
        string Get(string name) => props.GetProperty(name).GetString()!;
        IEnumerable<string> Files(string name) => input.RootElement.GetProperty("Items")
            .GetProperty(name).EnumerateArray().Select(i => i.GetProperty("FullPath").GetString()!);
        if (!LanguageVersionFacts.TryParse(Get("LangVersion"), out var version))
            throw new InvalidDataException("Unknown language version.");
        var parse = new CSharpParseOptions(version, preprocessorSymbols: Get("DefineConstants").Split(';'));
        var generated = Get("CompilerGeneratedFilesOutputPath").Replace('\\', '/');
        var files = Files("Compile").Concat(Directory.Exists(generated)
            ? Directory.EnumerateFiles(generated, "*.cs", SearchOption.AllDirectories) : []);
        var trees = files.Distinct().Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), parse,
            Path.GetRelativePath(Environment.CurrentDirectory, f).Replace('\\', '/')));
        var output = Get("OutputType") == "Library" ? OutputKind.DynamicallyLinkedLibrary : OutputKind.ConsoleApplication;
        var compilation = CSharpCompilation.Create(Get("AssemblyName"), trees,
            Files("ReferencePath").Select(f => MetadataReference.CreateFromFile(f)),
            new CSharpCompilationOptions(output, nullableContextOptions: NullableContextOptions.Enable));
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length != 0) throw new InvalidDataException(string.Join("\n", errors.Select(d => d.ToString())));
        return compilation;
    }

    private static Location At(SyntaxNode node) =>
        new(node.SyntaxTree.FilePath, node.GetLocation().GetLineSpan().StartLinePosition.Line + 1);

    public static void Run(string folder)
    {
        var inventory = new Inventory();
        var models = new List<object>();
        var features = new List<object>();
        var declarations = new SortedDictionary<string, Location>(StringComparer.Ordinal);
        var candidates = new SortedDictionary<string, Member>(StringComparer.Ordinal);
        var used = new HashSet<string>();
        var tested = new Dictionary<string, HashSet<Location>>();
        var friends = new HashSet<string>();
        var checkedFriends = new HashSet<string>();
        foreach (var path in Directory.GetFiles(folder, "*.inputs.json").Order(StringComparer.Ordinal))
        {
            var compilation = Load(path);
            var core = compilation.AssemblyName == Library;
            var consumer = compilation.AssemblyName is "Scenarios" or "Workflows";
            var contracts = compilation.AssemblyName is "EditingDomain" or "ValidationContracts" or "EditingContracts";
            if (!core && !consumer && !contracts) checkedFriends.Add(compilation.Assembly.Name);
            if (core)
            {
                foreach (var a in compilation.Assembly.GetAttributes())
                    if (a.AttributeClass?.ToDisplayString() == "System.Runtime.CompilerServices.InternalsVisibleToAttribute")
                        friends.Add(((string)a.ConstructorArguments[0].Value!).Split(',')[0]);
            }
            var assembly = consumer ? compilation.SourceModule.ReferencedAssemblySymbols.Single(a => a.Name == Library) : null;
            if (assembly != null) inventory.Declare(assembly.GlobalNamespace);
            foreach (var tree in compilation.SyntaxTrees)
            {
                var model = compilation.GetSemanticModel(tree);
                // Test and editor call sites help navigation but never count as published Playground coverage.
                // 契約テストと編集モデルの利用は、掲載例の網羅性には含めない。
                if (contracts)
                {
                    if (tree.FilePath.StartsWith("examples/", StringComparison.Ordinal) ||
                        tree.FilePath.StartsWith("tests/", StringComparison.Ordinal))
                    {
                        foreach (var node in tree.GetRoot().DescendantNodes())
                        {
                            if (node is not (InvocationExpressionSyntax or SimpleNameSyntax)) continue;
                            var symbol = model.GetSymbolInfo(node).Symbol;
                            if (symbol is IMethodSymbol method && node is InvocationExpressionSyntax)
                                symbol = method.ReducedFrom ?? method;
                            else if (symbol is not IPropertySymbol) continue;
                            var target = symbol.OriginalDefinition;
                            var owner = target.ContainingAssembly?.Name;
                            if ((owner is "Immutive.StructuralView.Validation" or "Immutive.StructuralView.Editing") &&
                                target.GetDocumentationCommentId() is string id)
                                features.Add(new { Id = owner + ":" + id, Signature = target.ToDisplayString(),
                                    Site = At(node), Kind = node is InvocationExpressionSyntax ? "call" : "property" });
                        }
                    }
                    continue;
                }
                if (assembly != null)
                {
                    if (tree.FilePath.StartsWith("site/Scenarios/Case", StringComparison.Ordinal) ||
                        tree.FilePath.StartsWith("examples/Workflows/", StringComparison.Ordinal) &&
                        !tree.FilePath.EndsWith("/Program.cs", StringComparison.Ordinal))
                    {
                        inventory.Collect(model, assembly);
                        // Consumer-side model helpers are separate from the shipped library API.
                        foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
                        {
                            if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol method) continue;
                            var target = (method.ReducedFrom ?? method).OriginalDefinition;
                            var owner = target.ContainingAssembly.Name;
                            if ((owner is "Immutive.StructuralView.Validation" or "Immutive.StructuralView.Editing") &&
                                target.GetDocumentationCommentId() is string featureId)
                                features.Add(new { Id = owner + ":" + featureId,
                                    Signature = target.ToDisplayString(), Site = At(call) });
                            if (owner == "Playground.Core" || owner == compilation.AssemblyName &&
                                target.Locations.Any(l => l.SourceTree?.FilePath.EndsWith(".g.cs", StringComparison.Ordinal) == true))
                                models.Add(new { Id = owner + ":" + target.GetDocumentationCommentId(),
                                    Signature = target.ToDisplayString(), Site = At(call) });
                        }
                    }
                    continue;
                }
                foreach (var node in tree.GetRoot().DescendantNodes())
                {
                    if (core && tree.FilePath.StartsWith("src/StructuralView/", StringComparison.Ordinal)
                        && node is MemberDeclarationSyntax or VariableDeclaratorSyntax
                        && model.GetDeclaredSymbol(node) is ISymbol symbol && symbol.GetDocumentationCommentId() is string id)
                    {
                        if (symbol is INamedTypeSymbol type && type.DeclaredAccessibility == Accessibility.Public)
                        {
                            declarations.TryAdd(id, new(tree.FilePath, type.Locations.First(l => l.SourceTree == tree).GetLineSpan().StartLinePosition.Line + 1));
                            foreach (var member in type.GetMembers())
                            {
                                var location = member.Locations.FirstOrDefault(l => l.IsInSource);
                                if (member.DeclaredAccessibility == Accessibility.Public && location?.SourceTree is { } source
                                    && member.GetDocumentationCommentId() is string memberId)
                                    declarations.TryAdd(memberId, new(source.FilePath, location.GetLineSpan().StartLinePosition.Line + 1));
                            }
                        }
                        // Limit findings to ordinary methods and properties. Debugger strings aren't bound.
                        if (symbol.DeclaredAccessibility is Accessibility.Internal or Accessibility.Private
                            && !symbol.IsOverride && !symbol.IsAbstract && !symbol.IsVirtual
                            && symbol is IMethodSymbol { MethodKind: MethodKind.Ordinary } or IPropertySymbol
                            && !symbol.ContainingType.GetAttributes().Any(a => a.AttributeClass?.Name == "DebuggerDisplayAttribute"
                                && a.ConstructorArguments.Any(x => x.Value is string s && s.Contains(symbol.Name, StringComparison.Ordinal))))
                            candidates[id] = new(symbol.ToDisplayString(), At(node));
                    }
                    if (node is not (SimpleNameSyntax or InvocationExpressionSyntax or MemberBindingExpressionSyntax
                        or ElementAccessExpressionSyntax or ElementBindingExpressionSyntax)) continue;
                    var info = model.GetSymbolInfo(node);
                    foreach (var hit in info.CandidateSymbols.Append(info.Symbol))
                    {
                        var target = ((hit as IMethodSymbol)?.ReducedFrom ?? hit)?.OriginalDefinition;
                        if (target?.ContainingAssembly?.Name != Library || target.GetDocumentationCommentId() is not string key) continue;
                        if (core || compilation.Assembly.Name is "Immutive.StructuralView.Editing" or "Immutive.StructuralView.Validation")
                            used.Add(key);
                        else
                        {
                            if (!tested.TryGetValue(key, out var sites)) tested[key] = sites = [];
                            sites.Add(At(node));
                        }
                    }
                }
            }
        }
        if (!friends.SetEquals(checkedFriends))
            throw new InvalidDataException("Update trace projects to cover all InternalsVisibleTo assemblies.");
        inventory.Save(Path.Combine(folder, "members.json"));
        var review = candidates.Where(p => !used.Contains(p.Key)).ToDictionary(p => p.Key,
            p => new { p.Value.Signature, p.Value.Declaration, Tests = tested.GetValueOrDefault(p.Key, [])
                .OrderBy(x => x.File, StringComparer.Ordinal).ThenBy(x => x.Line) });
        File.WriteAllText(Path.Combine(folder, "source.json"), JsonSerializer.Serialize(new { declarations, review, models, features }));
    }
}
