using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class InventoryChecks
{
    public static void Run()
    {
        const string api = """
            public readonly record struct Coordinate(int Row, int Column)
            {
                public override string ToString() => "Custom";
            }
            public enum Mode { Take, Skip }
            public interface IReader { bool Read(); }
            public sealed class MarkerAttribute : System.Attribute { public string Key { get; set; } }
            public sealed class Cart<T>
            {
                public int Count { get; set; }
                public int Units { get; init; }
                public void Add(T value) { }
                public void Add(string text) { }
                public void Later() { }
            }
            internal class Hidden { public void Ignore() { } }
            """;
        const string example = """
            [Marker(Key = "quantity")]
            class Reader : IReader
            {
                public bool Read()
                {
                    // cart.Add("not an example");
                    var cart = new Cart<int> { Units = 3 };
                    cart.Add(1);
                    _ = nameof(cart.Later);
                    System.Action unused = cart.Later;
                    _ = nameof(Mode.Skip);
                    _ = Mode.Take;
                    return cart.Count > 0;
                }
            }
            """;

        var core = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
        var libraryOptions = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        using var stream = new MemoryStream();
        var emit = CSharpCompilation.Create("Library", [CSharpSyntaxTree.ParseText(api)], [core], libraryOptions)
            .Emit(stream);
        if (!emit.Success) throw new InvalidDataException(string.Join("\n", emit.Diagnostics));
        var metadata = MetadataReference.CreateFromImage(stream.ToArray());
        var source = CSharpSyntaxTree.ParseText(example, path: "Example.cs");
        var client = CSharpCompilation.Create("Example", [source], [core, metadata], libraryOptions);
        var errors = client.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
        var library = (IAssemblySymbol)client.GetAssemblyOrModuleSymbol(metadata)!;
        var inventory = new Inventory();
        inventory.Declare(library.GlobalNamespace);
        inventory.Collect(client.GetSemanticModel(source), library);

        // A same-name overload, a getter, a comment and nameof cannot cover a different API.
        // 別のオーバーロード、読み取り専用の利用、コメント、nameof を対応例として数えない。
        foreach (string key in new[] { "M:Cart`1.Add(`0)", "P:Cart`1.Count", "M:Cart`1.set_Units(System.Int32)",
                                     "M:IReader.Read", "M:MarkerAttribute.set_Key(System.String)", "F:Mode.Take" })
            Expect(key, true);
        foreach (string key in new[] { "M:Cart`1.Add(System.String)", "M:Cart`1.Later",
                                     "M:Cart`1.set_Count(System.Int32)", "P:Cart`1.Units", "F:Mode.Skip" })
            Expect(key, false);
        Expect("M:Hidden.Ignore", null);
        Expect("M:Coordinate.Equals(Coordinate)", null);
        Expect("M:Coordinate.GetHashCode", null);
        Expect("M:Coordinate.op_Equality(Coordinate,Coordinate)", null);
        Expect("M:Coordinate.ToString", false);
        Expect("P:Coordinate.Row", false);

        void Expect(string key, bool? expected)
        {
            if (inventory.HasExample(key) != expected) throw new InvalidDataException($"Check API matching for {key}.");
        }
    }
}
