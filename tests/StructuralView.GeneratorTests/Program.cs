using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Immutive.StructuralView;
using Immutive.StructuralView.Generator;

var failures = new List<string>();
var passed = 0;
var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
    .Select(path => MetadataReference.CreateFromFile(path)).Cast<MetadataReference>()
    .Append(MetadataReference.CreateFromFile(typeof(GenerateStructureEditsAttribute).Assembly.Location))
    .Append(MetadataReference.CreateFromFile(typeof(StructureRuleAttribute).Assembly.Location))
    .Append(MetadataReference.CreateFromFile(typeof(StructureSchema).Assembly.Location)).ToArray();
var options = new CSharpParseOptions(LanguageVersion.CSharp14);
var serial = 0;
Run("SVGEN005 rejects invalid rules at compile time", () =>
{
    var result = Generate("""
        using Immutive.StructuralView;
        [GenerateStructureValidation]
        public partial record Interval(int Start, string Name)
        {
            [StructureRule("Missing")] static bool Missing(int x) => true;
            [StructureRule(nameof(Name), nameof(Start))] static bool Order(int x, string y) => true;
            [StructureRule(nameof(Start))] bool Instance(int x) => true;
            [StructureRule(nameof(Start))] static int Result(int x) => x;
        }
        """).Result;
    Assert(result.Diagnostics.Count(d => d.Id == "SVGEN005") == 4, string.Join(";", result.Diagnostics));
});
Run("編集を明示したモデルだけで型付き更新を生成し、読み取りの出力を維持", () =>
{
    const string source = """
        using Immutive.StructuralView;
        using System.Collections.Generic;
        namespace GeneratedSample;
        public class EditField<T> {}
        public sealed record Line([property: StructureSchemaKey] int Id, int Quantity);
        public sealed record Address(string City);
        [GenerateStructureSchema("order"), GenerateStructureEdits]
        public sealed record Order(Address Ship, IReadOnlyList<Line> Lines);
        """;
    var plain = Generate(source.Replace(", GenerateStructureEdits", "")).Result;
    var edited = Generate(source).Result;
    Assert(plain.GeneratedTrees.Length > 0 && edited.GeneratedTrees.Length == plain.GeneratedTrees.Length + 1 &&
        plain.GeneratedTrees.All(t => edited.GeneratedTrees.Any(e => e.ToString() == t.ToString())), "read schema changed");
    const string probe = """
        public static class Probe
        {
            public static void Run()
            {
                var edit = Order.StructureSchema.BeginEdit(new Order(new("A"), new Line[] { new(1, 4) }));
                edit.Fields.Ship.City.Set("B");
                edit.Fields.Lines.ByKey(1).Quantity.Set(2);
                if (!edit.TryBuild(out var order, out _) || order.Lines[0].Quantity != 2 || order.Ship.City != "B")
                    throw new System.Exception();
            }
        }
        """;
    Execute(source + "\n" + probe);
    foreach (var invalid in new[] { "Quantity.Set(\"bad\")", "Id.Set(3)" })
        Assert(Generate(source + "\n" + probe.Replace("Quantity.Set(2)", invalid)).Compilation
            .GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), invalid);
});

Run("状態を失う可能性のあるモデルでは編集の生成を拒否", () =>
{
    foreach (var model in new[] {
        "sealed class A { public int X { get; } public int Y { get; } public A(int x) {} public A(int x,int y) {} }",
        "sealed class A { private int hidden; public int X {get;} public A(int x) {} }",
        "sealed record A(int Revert);",
        "sealed record A(int X); public class AStructureEditing {}",
        "sealed record A(int X) { [StructureFactory] public static A? Make(A old, int x) => null; }",
        "sealed record A(System.Collections.Generic.IReadOnlyList<B> Items); public sealed record B(int X);",
        "sealed record A(int[] Values);",
        "sealed record A(B? Child); public sealed record B(int X);",
        "sealed record A(int X) { [StructureFactory] public static A Make(int x) => new(x); }"
    })
    {
        var result = Generate("using Immutive.StructuralView; [GenerateStructureSchema(\"a\"),GenerateStructureEdits] public " + model).Result;
        Assert(result.Diagnostics.Any(d => d.Id == "SVGEN002") &&
            !result.GeneratedTrees.Any(t => t.FilePath.EndsWith(".Editing.g.cs")), model);
    }
});

Run("生成した矩形配列・Flags・相互再帰と明示した単一値を型付きで選択し、Reflection と照合", () =>
{
    using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("GeneratedShapes.cs")!);
    Execute(reader.ReadToEnd(), checkAllWarnings: true);
    UseCase.Verified(1);
    UseCase.Verified(6);
});

Run("座標・Flags のキー・入れ子の指定は宣言型に従う", () =>
{
    var (compilation, generated) = Generate("""
using Immutive.StructuralView;
[GenerateStructureSchema("stock")]
public sealed record Stock(int[,] GridOf, Options Flags, Options[] Routes);
[System.Flags] public enum Options { Tracked = 1 }
public static class Probe
{
    public static void Run()
    {
        var fields = Stock.StructureFields;
        _ = fields.GridOf.Cells.ByIndex(0);
        _ = fields.GridOf.Cells.ByCoordinate("0,1");
        _ = fields.Flags.ByIndex(0);
        _ = fields.Flags.ByKey("Tracked");
        _ = fields.Routes.ByIndex(0).ByKey("Tracked");
    }
}
""");
    Assert(!generated.Diagnostics.Any(), "有効なモデルを生成できる");
    var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    Assert(errors.Select(d => d.Id).SequenceEqual(["CS1061", "CS1503", "CS1061", "CS1503", "CS1503"]),
        string.Join("\n", errors.Select(d => d.ToString())));
});

Run("矩形配列の軸、座標の選択、保存と表示", ShapeContracts.CheckGrid);
Run("Flags の符号ビット、未定義値、表示名、選択と保存", ShapeContracts.CheckFlags);
Run("相互に参照する部品と組立の経路を有限に選ぶ", ShapeContracts.CheckParts);

Run("外部から配置を増やせず、ツリーや平たい表に無効な設定を指定できない", () =>
{
    var (compilation, _) = Generate("""
using Immutive.StructuralView;
public sealed record Other : StructureLayout
{
    public Other(StructureLayout original) : base(original) { }
}
public static class Example
{
    public static void Run()
    {
        _ = new StructureLayout.Tree { Shape = StructureTableShape.Wide };
        _ = new StructureLayout.Flat { Depth = 2 };
        _ = new StructureLayout.Grouped(StructureTableShape.Long) { Depth = 2 };
    }
}
""");
    var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    Assert(errors.Select(d => d.Id).Order().SequenceEqual(["CS0117", "CS0117", "CS0534"]),
        string.Join("\n", errors.Select(d => d.ToString())));
});

Run("型付きハンドル・キー・属性と Reflection の意味が一致", () => Execute("""
using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("report")]
public sealed record Report(string Name, IReadOnlyList<Item> Items)
{
    [StructureSchemaIgnore] public double Ignored => throw new Exception("must not evaluate");
}
public sealed record Item([property: StructureSchemaKey] int Id,
    [property: StructureSchemaMemberId("price"), StructureDisplayName(typeof(Labels), nameof(Labels.Price)), StructureDisplayOrder(-1)] double Price);
public static class Labels
{
    public static string Price(CultureInfo culture) => culture.TwoLetterISOLanguageName == "ja" ? "単価" : "Price";
}
public static class Probe
{
    public static void Run()
    {
        var generated = Report.StructureSchema;
        var item = Report.StructureFields.Items.ByKey(7);
        var selected = generated.Select(item.Price);
        var before = new Report("a", new Item[] { new(7, 10), new(8, 20) });
        var after = new Report("b", new Item[] { new(8, 20), new(7, 11) });
        var result = selected.Compare(before, after);
        if (result.Changes.Count() != 1 || !Equals(result.After.Values.Single().Value, 11d)) throw new Exception("generated selection");
        var reflected = StructureSchema.From<Report>("report");
        var items = reflected.GetRepeat<Item>("Items");
        var reflection = reflected.Select(items.ByKey(7).Get(items.Element.GetField<double>("price"))).Compare(before, after);
        if (reflection.Changes.Count() != 1) throw new Exception("reflection key/ID");
        var japanese = new StructureStyle { UICulture = CultureInfo.GetCultureInfo("ja-JP") };
        if (!result.RenderMarkdown(japanese).Contains("単価") || !reflection.RenderMarkdown(japanese).Contains("単価")) throw new Exception("label parity");
        if (generated.Read(before).Values.Count() != 5 || reflected.Read(before).Values.Count() != 5) throw new Exception("ignore parity");
    }
}
"""));

Run("レコードの field: は公開プロパティを除外せず、property: と公開フィールドへの直接指定は除外する", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("product")]
public sealed record Product(
    [field: StructureSchemaIgnore] decimal UnitPrice,
    [property: StructureSchemaIgnore] decimal InternalCost)
{
    public int Id = 7;
    [StructureSchemaIgnore] public decimal Margin = 30m;
}
public static class Probe
{
    public static void Run()
    {
        var input = new Product(100m, 70m);
        foreach (var schema in new[] { Product.StructureSchema, StructureSchema.From<Product>("product") })
        {
            var values = schema.Read(input).Values.ToDictionary(v => v.Path[0].MemberId!, v => v.Value);
            if (values.Count != 2 || values["Id"] is not 7 || values["UnitPrice"] is not 100m)
                throw new Exception("unexpected members: " + string.Join(", ", values.Keys));
            if (schema.Compare(input, input with { InternalCost = 75m, Margin = 25m }).Changes.Any())
                throw new Exception("ignored cost and margin");
        }
    }
}
""", checkAllWarnings: true));

Run("選択後の再選択と拡張を診断し、読み取りと比較は許可する", () =>
{
    var (compilation, _) = Generate("""
using Immutive.StructuralView;
[GenerateStructureSchema("part"), GenerateStructureEdits]
public sealed record Part(int Quantity);
public static class Report
{
    public static void Show(StructureSchema<Part> schema, StructureField<Part, int> field, Part a, Part b)
    {
        schema.Select(field).Select(field);
        schema.RestoreSelection("{}").Extend(x => x.Scalar("Amount", p => p.Quantity * 10));
        schema.Select(field).Without(field);
        schema.RestoreSelectionParts(schema.Select(field).ExportSelection()).Validate(a);
        schema.Select(field).BeginEdit(a);
        schema.Select(field).Read(a);
        schema.Select(field).Compare(a, b);
        schema.BeginEdit(a);
        schema.Validate(a);
        schema.Select(field).SaveSelection();
        new Other().Select().Select();
    }
}
public class Other { public Other Select() => this; }
""");
    Assert(!compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), "テストのコンパイル");
    var diagnostics = compilation.WithAnalyzers([new StructureSelectionAnalyzer()])
        .GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult().OrderBy(d => d.Location.SourceSpan.Start).ToArray();
    Assert(diagnostics.Length == 5 && diagnostics.All(d => d.Id == "SVGEN006" && d.Severity == DiagnosticSeverity.Warning)
        && diagnostics.Select(d => d.Location.SourceTree!.GetText().ToString(d.Location.SourceSpan))
            .SequenceEqual(["Select", "Extend", "Without", "Validate", "BeginEdit"]), string.Join("\n", diagnostics.Select(d => d.ToString())));
});

Run("公開プロパティの格納先に指定した属性だけを情報として通知", () =>
{
    var (compilation, _) = Generate("""
using System;
using Immutive.StructuralView;
using Key = Immutive.StructuralView.StructureSchemaKeyAttribute;
public record Item([field: Key] int Id, [property: StructureSchemaIgnore] int InternalCost)
{
    [field: NonSerialized, StructureSchemaMemberId("price")]
    public int Price { get; init; }
    [field: StructureSchemaIgnore] public int Margin { get; init; }
    [StructureSchemaIgnore] public int PublicField;
    [field: StructureDisplayOrder(1)] private int Cost { get; init; }
    [field: StructureDisplayName("種別")] public static int Kind { get; set; }
}
""");
    var diagnostics = compilation.WithAnalyzers([new StructureAttributeTargetAnalyzer()])
        .GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult().OrderBy(d => d.Location.SourceSpan.Start).ToArray();
    Assert(diagnostics.Length == 3 && diagnostics.All(d => d.Id == "SVGEN004" && d.Severity == DiagnosticSeverity.Info),
        string.Join("\n", diagnostics.Select(d => d.ToString())));
    Assert(diagnostics.Select(d => d.Location.SourceTree!.GetText().ToString(d.Location.SourceSpan))
        .SequenceEqual(["Key", "StructureSchemaMemberId(\"price\")", "StructureSchemaIgnore"]), "属性の位置");
});

Run("外側の型が異なる同名の入れ子を公開範囲に合わせて生成", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
public static class Sales
{
    [GenerateStructureSchema("sales")] public sealed record Order(int node0, int Amount);
}
internal class Purchase
{
    [GenerateStructureSchema("purchase")] public sealed record Order(int Id);
}
public static class Probe
{
    public static void Run()
    {
        var sales = Sales.Order.StructureSchema.Select(Sales.Order.StructureFields.node0);
        var purchase = Purchase.Order.StructureSchema.Select(Purchase.Order.StructureFields.Id);
        if (sales.Read(new(4, 5)).Values.Single().Value is not 4 ||
            purchase.Read(new(7)).Values.Single().Value is not 7 ||
            sales.Id != "sales" || purchase.Id != "purchase") throw new Exception("入れ子の定義が混在");
    }
}
""", checkAllWarnings: true));

Run("読み取り専用の一覧、辞書、集合に同じキーと位置を使って選択を復元", () => Execute("""
using System;
using System.Collections.Generic;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("prices")]
public sealed record Stock(IReadOnlyCollection<int> Costs, IReadOnlyCollection<Product> Products,
    IReadOnlyDictionary<string, Product> Catalog, IReadOnlyDictionary<string, decimal>? Prices,
    IReadOnlySet<string> Codes);
public sealed record Product([property: StructureSchemaKey] int Id, decimal Price);
public static class Probe
{
    public static void Run()
    {
        var fields = Stock.StructureFields;
        var selected = Stock.StructureSchema.Select(fields.Costs.ByIndex(1), fields.Products.ByKey(7).Price,
            fields.Catalog.ByKey("a").Price, fields.Prices.ByKey("a"), fields.Codes.ByKey("a"));
        var before = new Stock(new Queue<int>([2, 3]), new Queue<Product>([new(7, 20m), new(4, 13m)]),
            new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase) { ["A"] = new(9, 5m) },
            new SortedDictionary<string, decimal>(StringComparer.OrdinalIgnoreCase) { ["A"] = 10m },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "A" });
        var after = before with { Products = new Queue<Product>([new(4, 17m), new(7, 21m)]) };
        var restored = StructureSchema.From<Stock>("prices").RestoreSelection(selected.SaveSelection());
        foreach (var schema in new[] { selected, restored })
        {
            if (!schema.Read(before).Values.Select(v => v.Value).SequenceEqual(new object[] { 3, 20m, 5m, 10m, "A" }))
                throw new Exception("取得順と照合規則");
            if (schema.Compare(before, after).Changes.Single().Kind != StructureChangeKind.Modified)
                throw new Exception("差分");
        }
    }
}
""", checkAllWarnings: true));

Run("列挙順のコレクションのキーを後から指定し、位置で照合する自己一覧をたどる", () => Execute("""
using System;
using System.Collections.Generic;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("tree")]
public sealed record Part(int Id, IReadOnlyCollection<Part> Children);
[GenerateStructureSchema("batch")]
public sealed record Batch(IReadOnlyCollection<Part> Items);
public static class Probe
{
    public static void Run()
    {
        var part = new Part(7, new Queue<Part>([new Part(8, Array.Empty<Part>())]));
        var selected = Part.StructureSchema.Select(Part.StructureFields.Children.ByIndex(0).Id);
        if (selected.Read(part).Values.Single().Value is not 8) throw new Exception("子要素");
        var fields = Batch.StructureFields.Items;
        var schema = Batch.StructureSchema.WithKey(fields.Source, fields.Id);
        var input = new Batch(new Queue<Part>([part]));
        if (schema.Read(input).Root.Children.Single().ValueType != typeof(IReadOnlyCollection<Part>) ||
            !schema.Read(input).Values.Any(v => v.Value is 8)) throw new Exception("宣言型と定義");
    }
}
""", checkAllWarnings: true));

Run("キー付きの自己一覧と比較器を持つ具象型を宣言から判定", () => Execute("""
using System;
using System.Collections.Generic;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("parts")]
public sealed record Part([property: StructureSchemaKey] int Id, IReadOnlyCollection<Part> Children,
    SortedDictionary<string, decimal> Prices, SortedSet<string> Codes);
public static class Probe
{
    public static void Run()
    {
        var child = new Part(7, Array.Empty<Part>(),
            new(StringComparer.OrdinalIgnoreCase) { ["a"] = 30m }, new(StringComparer.OrdinalIgnoreCase) { "a" });
        var input = new Part(1, new Queue<Part>([child]), new(), new());
        var target = Part.StructureFields.Children.ByKey(7);
        var selected = Part.StructureSchema.Select(target.Prices.ByKey("A"), target.Codes.ByKey("A"));
        var json = selected.SaveSelection();
        foreach (var schema in new[] { Part.StructureSchema, StructureSchema.From<Part>("parts") })
        {
            var read = schema.RestoreSelection(json).Read(input);
            if (!read.Values.Select(v => v.Value).SequenceEqual(new object[] { 30m, "a" }))
                throw new Exception("親のキーと子のキー");
        }
    }
}
""", checkAllWarnings: true));

Run("一覧のインターフェースと列挙順のコレクションを区別し、生成結果を再現", () =>
{
    const string source = """
using System;
using System.Collections.Generic;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("orders📦")]
public sealed record Order(IReadOnlyCollection<Line> Lines, Line[] Array);
public sealed record Line(int Id, decimal Price);
public static class Probe
{
    public static void Run()
    {
        var schema = Order.StructureSchema;
        var lines = Order.StructureFields.Lines;
        var input = new Order(new Queue<Line>([new(7, 20m)]), [new(7, 20m)]);
        var changed = schema.Transform(lines, part => part.Without(lines.Price))
            .WithKey(lines.Source, lines.Id);
        var nodes = changed.Read(input).Root.Children;
        if (nodes[0].ValueType != typeof(IReadOnlyList<Line>) || nodes[1].ValueType != typeof(IReadOnlyCollection<Line>))
            throw new Exception("宣言型");
        if (changed.Read(input).Values.Count() != 3) throw new Exception("対象を限定した変換");
        try
        {
            _ = schema.Read(input with { Lines = new HashSet<Line>() }).Values.ToArray();
            throw new Exception("集合の位置照合は拒否する");
        }
        catch (NotSupportedException) { }
    }
}
""";
    Execute(source, checkAllWarnings: true);
    var first = Generate(source).Result.GeneratedTrees;
    var second = Generate(source).Result.GeneratedTrees;
    Assert(first.Select(t => t.ToString()).SequenceEqual(second.Select(t => t.ToString())), "同じ入力から同じソースを生成");
});

Run("リソース生成型の検索とキー名の異なるプロパティ", () => Execute("""
using System;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Resources;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("resource")]
public sealed record Model(
    [property: Display(ResourceType = typeof(Labels), Name = nameof(Labels.Cost))] decimal Fee,
    [property: Display(ResourceType = typeof(Labels), Name = nameof(Labels.Note))] string Text);
[System.CodeDom.Compiler.GeneratedCode("System.Resources.Tools.StronglyTypedResourceBuilder", "1.0")]
public static class Labels
{
    public static ResourceManager ResourceManager { get; } = new Manager();
    public static string Cost => throw new Exception("カルチャを指定したキー検索が必要です。");
    public static string Note => ResourceManager.GetString("note-value", CultureInfo.CurrentUICulture)!;
    private sealed class Manager : ResourceManager
    {
        public override string? GetString(string name, CultureInfo? culture)
            => name == nameof(Note) ? null : culture!.Name + "/" + name;
    }
}
public static class Probe
{
    public static void Run()
    {
        var original = CultureInfo.CurrentUICulture;
        foreach (var schema in new[] { Model.StructureSchema, StructureSchema.From<Model>("resource") })
        {
            var fee = schema.GetField<decimal>("Fee");
            var note = schema.GetField<string>("Text");
            foreach (var name in new[] { "ja-JP", "en-US", "ja-JP" })
            {
                var ui = CultureInfo.GetCultureInfo(name);
                if (fee.GetDisplayName(ui) != name + "/Cost" || note.GetDisplayName(ui) != name + "/note-value" ||
                    CultureInfo.CurrentUICulture != original) throw new Exception("表示言語が一致しません。");
            }
        }
    }
}
"""));

Run("グループと入れ子の一覧を型付きハンドルだけで指定", () => Execute("""
using System;
using System.Linq;
using System.Collections.Generic;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("nested")]
public sealed record Report(Metadata? Metadata, IReadOnlyList<Batch> Batches);
public sealed record Metadata(string? Text);
public sealed record Batch([property: StructureSchemaKey] string Id, IReadOnlyList<Reading> Readings);
public sealed record Reading([property: StructureSchemaKey] int Id, double Value);
public static class Probe
{
    public static void Run()
    {
        var batch = Report.StructureFields.Batches.ByKey("target");
        var reading = batch.Readings.ByKey(2);
        var selected = Report.StructureSchema.Select(reading.Value);
        var input = new Report(null, new Batch[] { new("target", new Reading[] { new(1, 10), new(2, 20) }) });
        if (!Equals(selected.Read(input).Values.Single().Value, 20d)) throw new Exception("nested");
        var text = Report.StructureSchema.Select(Report.StructureFields.Metadata.Text);
        if (text.Read(input).Values.Single().Status != StructureValueStatus.NullAncestor) throw new Exception("null ancestor");
    }
}
"""));

Run("生成したキーと単一値はGetterを共有し再利用とVisitorでも再評価しない", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("shared-key")]
public sealed record Report(Row[] Rows);
public sealed class Row(int id, double value)
{
    [StructureSchemaKey, StructureSchemaMemberId("identity")]
    public int Id { get { Counts.Keys++; return id; } }
    public double Value { get { Counts.Values++; return value; } }
}
public static class Counts
{
    public static int Keys, Values;
    public static void Reset() => Keys = Values = 0;
    public static void Require(int keys, int values)
    {
        if (Keys != keys || Values != values)
            throw new Exception($"Getter counts: {Keys}/{Values}, expected {keys}/{values}");
    }
}
public static class Probe
{
    public static void Run()
    {
        var schema = Report.StructureSchema;
        var before = new Report(new[] { new Row(7, 10), new Row(8, 20) });
        var after = new Report(new[] { new Row(7, 11), new Row(8, 20) });
        Counts.Reset();
        var read = schema.Read(before);
        if (read.Values.Count() != 4) throw new Exception("read values");
        Counts.Require(2, 2);
        _ = read.Values.ToArray();
        _ = read.RenderMarkdown();
        Counts.Require(2, 2);

        Counts.Reset();
        var comparison = schema.Compare(before, after);
        if (!comparison.HasChanges || comparison.Changes.Count() != 1) throw new Exception("changes");
        _ = comparison.Before.Values.ToArray();
        _ = comparison.After.Values.ToArray();
        _ = comparison.RenderMarkdown();
        Counts.Require(4, 4);

        Counts.Reset();
        var values = new ValueVisitor();
        if (!schema.VisitValues(before, ref values) || values.Count != 4) throw new Exception("visit values");
        Counts.Require(2, 2);
        Counts.Reset();
        var changes = new ChangeVisitor();
        if (!schema.VisitChanges(before, after, ref changes) || changes.Count != 1) throw new Exception("visit changes");
        Counts.Require(4, 4);

        Counts.Reset();
        var first = new ValueVisitor { StopAfterFirst = true };
        if (schema.VisitValues(before, ref first) || first.Count != 1) throw new Exception("visit stop");
        Counts.Require(2, 1);
    }
    private struct ValueVisitor : IStructureValueVisitor
    {
        public int Count;
        public bool StopAfterFirst;
        public bool Value<T>(in StructureVisitPath path, T value) { Count++; return !StopAfterFirst; }
    }
    private struct ChangeVisitor : IStructureChangeVisitor
    {
        public int Count;
        public bool Modified<T>(in StructureVisitPath path, T before, T after) { Count++; return true; }
        public bool Structural(StructureChange change) => throw new Exception("unexpected structural change");
    }
}
"""));

Run("キー付き自己一覧を生成し計算プロパティを維持", () => Execute("""
using System;
using System.Linq;
using System.Collections.Generic;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("parts")]
public sealed record Part([property: StructureSchemaKey] int Id, double Weight, IReadOnlyList<Part> Children)
{
    public double Squared => Weight * Weight;
}
public static class Probe
{
    public static void Run()
    {
        var selected = Part.StructureSchema.Select(Part.StructureFields.Children.ByKey(2).Squared);
        var input = new Part(1, 3, new Part[] { new(2, 4, Array.Empty<Part>()) });
        if (!Equals(selected.Read(input).Values.Single().Value, 16d)) throw new Exception("self repeat");
        if (!ReferenceEquals(Part.StructureSchema, Part.StructureFields.Children.Source.Element)) throw new Exception("self definition");
    }
}
"""));

Run("非公開 getter・static・indexer は生成対象外", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("members")]
public sealed class Model
{
    public int Value => 42;
    public int Hidden { private get; set; }
    public static int Static => throw new Exception();
    public int this[int index] => throw new Exception();
}
public static class Probe
{
    public static void Run()
    {
        if (!Equals(Model.StructureSchema.Read(new Model()).Values.Single().Value, 42)) throw new Exception("member discovery");
    }
}
"""));

Run("利用者のメンバー名と生成用型名の衝突を避ける", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("names")]
public sealed record Model(int Schema, int StructureFields, int Children, int FieldSet0, Child ChildSet0);
public sealed record Child(int Value);
public static class Probe
{
    public static void Run()
    {
        var selected = ModelStructure.Schema.Select(ModelStructure.StructureFields.FieldSet0,
            ModelStructure.StructureFields.ChildSet0.Value);
        var values = selected.Read(new Model(1, 2, 3, 4, new Child(5))).Values.Select(v => v.Value).ToArray();
        if (values.Length != 2 || !values.Contains(4) || !values.Contains(5)) throw new Exception("name collision");
    }
}
"""));

Run("Fields はモデルの項目として読み、StructureFields から選べる", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("order")]
public sealed record Order(int Fields);
public static class Probe
{
    public static void Run()
    {
        var input = new Order(7);
        var schema = Order.StructureSchema.Select(Order.StructureFields.Fields);
        var restored = Order.StructureSchema.RestoreSelection(schema.SaveSelection());
        var reflected = StructureSchema.From<Order>("order");
        if (restored.Read(input).Values.Single().Value is not 7 ||
            reflected.RestoreSelection(schema.SaveSelection()).Read(input).Values.Single().Value is not 7)
            throw new Exception("ordinary member named Fields");
    }
}
"""));

Run("生成した項目の入口は StructureFields だけにする", () =>
{
    var (compilation, generated) = Generate("""
using Immutive.StructuralView;
[GenerateStructureSchema("orders")]
public sealed record Order(int Amount);
public static class Probe
{
    public static void Run()
    {
        _ = Order.StructureSchema.Select(Order.StructureFields.Amount);
        _ = Order.Fields;
    }
}
""");
    Assert(!generated.Diagnostics.Any(), "生成器は正常に完了する");
    var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    Assert(errors is [{ Id: "CS0117" }] && errors[0].Location.SourceTree?.GetText().ToString(errors[0].Location.SourceSpan) == "Fields",
        string.Join("\n", errors.Select(d => d.ToString())));
});

Run("静的な入口から同じ定義を共有し、同じ型を使う二つの経路を区別", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("deliveries")]
public sealed record Order(Location Shipping, Location Billing, Location[] Stops, int Root0, int node0);
public sealed record Location(int Source, int All, int node1);
public static class Probe
{
    public static void Run()
    {
        var fields = Order.StructureFields;
        var schema = Order.StructureSchema;
        if (!ReferenceEquals(schema, Order.StructureSchema) || typeof(Order).GetProperty("StructureFields") is not null ||
            typeof(Order).GetProperty("StructureSchema") is not null) throw new Exception("extension scope");

        var selected = schema.Select(fields.Shipping.Source, fields.Billing.Source,
            fields.Stops.ByIndex(0).All, fields.Stops.All().node1, fields.Root0, fields.node0);
        var input = new Order(new(1, 0, 0), new(2, 0, 0), [new(0, 3, 4)], 5, 6);
        var restored = schema.RestoreSelection(selected.SaveSelection());
        if (!restored.Read(input).Values.Select(x => x.Value).SequenceEqual(new object[] { 1, 2, 3, 4, 5, 6 }))
            throw new Exception("reused group and list");
    }
}
"""));

Run("基底型のプロパティが静的な入口と衝突するときは生成クラスを使用", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
public abstract class Base { public static string StructureSchema => "model"; }
[GenerateStructureSchema("derived")]
public sealed class Order : Base { public int Count => 2; }
public static class Probe
{
    public static void Run()
    {
        var schema = OrderStructure.Schema.Select(OrderStructure.StructureFields.Count);
        if (Order.StructureSchema != "model" || !Equals(schema.Read(new Order()).Values.Single().Value, 2))
            throw new Exception("base type collision");
    }
}
"""));

Run("拡張プロパティと同じ型名や C# の field を使っても警告を出さない", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("fields")]
public sealed record StructureFields(Line Item, Line[] Lines);
[GenerateStructureSchema("structure")]
public sealed record StructureSchema(int Value);
[GenerateStructureSchema("keyword")]
public sealed record @class(int Value);
public sealed class Line
{
    public int field => 1;
    public int _source => 2;
    public int get_Source => 4;
    public readonly int Count = 5;
    public readonly int get_Count = 6;
    public new int ToString => 3;
}
public static class Probe
{
    public static void Run()
    {
        var selected = StructureFieldsStructure.Schema.Select(StructureFieldsStructure.StructureFields.Item.field,
            StructureFieldsStructure.StructureFields.Lines.All()._source, StructureFieldsStructure.StructureFields.Lines.ByIndex(0).ToString,
            StructureFieldsStructure.StructureFields.Item.get_Source, StructureFieldsStructure.StructureFields.Item.Count,
            StructureFieldsStructure.StructureFields.Item._get_Count);
        var result = selected.Read(new StructureFields(new Line(), [new Line()]));
        if (!result.Values.Select(x => x.Value).SequenceEqual(new object[] { 1, 2, 3, 4, 5, 6 }))
            throw new Exception("conflicting member");
        if (!Equals(@class.StructureSchema.Read(new @class(9)).Values.Single().Value, 9))
            throw new Exception("keyword");
        var scalar = StructureSchemaStructure.Schema.Select(StructureSchemaStructure.StructureFields.Value);
        if (!Equals(scalar.Read(new StructureSchema(42)).Values.Single().Value, 42))
            throw new Exception("conflicting type");
    }
}
"""));

Run("同じ型を複数箇所に配置したとき、生成したグループと一覧を別々に変換できる", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("orders")]
public sealed record Order(Line Sample, Line Backup, Line[] Lines, Line[] Others);
public sealed record Line(int Source, decimal Price);
public static class Probe
{
    public static void Run()
    {
        var fields = Order.StructureFields;
        var input = new Line(7, 100m);
        var order = new Order(input, input, [input], [input]);
        var quote = Order.StructureSchema
            .Transform(fields.Sample, item => item.Extend(b => b.Scalar("Tax", x => x.Price / 10)))
            .Transform(fields.Lines, line => line.Without(fields.Lines.Price));
        var values = quote.Read(order).Values.ToArray();
        if (values.Length != 8 || values.Count(x => x.Value is 100m) != 3 ||
            values.Single(x => x.Value is 10m).Path is not [{ MemberId: "Sample" }, { MemberId: "Tax" }])
            throw new Exception("同じ要素型の別の配置も変わっています。");
        if (Order.StructureSchema.Read(order).Values.Count(x => x.Value is 100m) != 4)
            throw new Exception("変換元の単価が失われました。");
    }
}
"""));

Run("計算の入力型はグループならルート、繰り返しなら要素", () => PricingContracts.Verify(Generate, Execute));
Run("別アセンブリで一覧と条件の対応、グループ、再帰、誤用を検査", () => ConditionContracts.Verify(references, options));

Run("キーの型違い、照合方法の取り違え、一覧の範囲指定漏れをコンパイル時に検出", () =>
{
    var (compilation, generated) = Generate("""
using Immutive.StructuralView;
[GenerateStructureSchema("keyed")]
public sealed record Order(Line[] Lines, Other[] Others);
public sealed record Line([property: StructureSchemaKey] int Id, decimal Price);
public sealed record Other(decimal Price);
public static class Probe
{
    public static void Run()
    {
        var lines = Order.StructureFields.Lines;
        _ = lines.ByKey("7");
        _ = lines.ByIndex(0);
        _ = Order.StructureFields.Others.ByKey(7);
        _ = Order.StructureSchema.Select(lines.Price);
    }
}
""");
    Assert(!generated.Diagnostics.Any(), "生成器のエラーではなく利用側で検出");
    var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    Assert(errors.Select(d => d.Id).SequenceEqual(["CS1503", "CS1061", "CS1061", "CS1503"]),
        string.Join("\n", errors.Select(d => d.ToString())));
});

Run("異なる名前空間の生成ファイル名が衝突しない", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
using GeneratedSample.A_B;
using GeneratedSample.A;
namespace GeneratedSample.A_B
{
    [GenerateStructureSchema("first")] public sealed record Model(int Value);
}
namespace GeneratedSample.A
{
    [GenerateStructureSchema("second")] public sealed record B_Model(int Value);
}
namespace GeneratedSample
{
    public static class Probe
    {
        public static void Run()
        {
            if (!Equals(A_B.Model.StructureSchema.Read(new A_B.Model(1)).Values.Single().Value, 1) ||
                !Equals(A.B_Model.StructureSchema.Read(new A.B_Model(2)).Values.Single().Value, 2)) throw new Exception("hint collision");
        }
    }
}
"""));

Run("帳票値の基底型と具象状態を単一の型付き項目として生成", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("report-states")]
public sealed record Model(StructureReportValue<double> Result, StructureReportValue<double>.Value Number);
public static class Probe
{
    public static void Run()
    {
        var selected = Model.StructureSchema.Select(Model.StructureFields.Result, Model.StructureFields.Number);
        var value = new Model(new StructureReportValue<double>.Error("E1"), new(12));
        var values = selected.Read(value).Values.ToArray();
        if (values.Length != 2 || !values.Any(v => v.Value is StructureReportValue<double>.Error) ||
            !values.Any(v => v.Value is StructureReportValue<double>.Value { Data: 12 })) throw new Exception("scalar states");
        if (!selected.Compare(value, value with { Result = new StructureReportValue<double>.Text("E1") }).HasChanges)
            throw new Exception("distinct report states");
    }
}
"""));

Run("単一値の列を位置で直接選び、3 通りの定義で経路・順序・差分・保存を共有", () => Execute("""
using System;
using System.Linq;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("orders")]
public sealed record Order([property: StructureSchemaMemberId("discount"), Display(Name = "割引額")] int[]? Discounts,
    IReadOnlyList<decimal?> Fees, string?[] Codes);
public static class Probe
{
    public static void Run()
    {
        var generated = Order.StructureSchema;
        var reflection = StructureSchema.From<Order>("orders");
        var defined = StructureSchema.Define<Order>("orders", b =>
        {
            b.RepeatValues<int[]?, int>("discount", o => o.Discounts, label: _ => "割引額");
            b.RepeatValues<IReadOnlyList<decimal?>, decimal?>("Fees", o => o.Fees);
            b.RepeatValues<string?[], string?>("Codes", o => o.Codes);
        });
        var before = new Order([10, 20], [null, 1], ["A", null]);
        var after = new Order([11, 15, 5], [1, null], ["A"]);
        var fields = Order.StructureFields;
        var selected = generated.Select(fields.Discounts.ByIndex(1), fields.Fees.All(), fields.Codes.ByIndex(1));
        var saved = selected.SaveSelection();
        var expected = reflection.Compare(before, after);
        var contract = reflection.ExportStructure(t => t.ToString());
        foreach (var schema in new[] { generated, reflection, defined })
        {
            if (contract.Compare(schema.ExportStructure(t => t.ToString())).Count != 0) throw new Exception("schema");
            var read = schema.Read(before);
            if (read.Root.Children.Single(c => c.Path[0].MemberId == "discount").ValueType != typeof(int[])) throw new Exception("collection type");
            var actual = schema.Compare(before, after);
            if (actual.Changes.Count() != 6 ||
                !actual.Changes.Select(c => (c.Kind,c.Path)).SequenceEqual(expected.Changes.Select(c => (c.Kind,c.Path))) ||
                actual.RenderMarkdown() != expected.RenderMarkdown() || !actual.RenderHtml().Contains("割引額"))
                throw new Exception("whole comparison");
            var list = schema.GetRepeat<int>("discount");
            var fromHandle = schema.Select(list.ByIndex(1).Get(list.Element.GetField<int>()));
            if (!Equals(fromHandle.Read(before).Values.Single().Value, 20)) throw new Exception("plain handle");
            var restored = schema.RestoreSelection(saved);
            var a = restored.Read(before).Values.ToArray();
            var b = restored.Read(after).Values.ToArray();
            if (a.Length != 4 || a[0].Path.ToString() != "$.discount[1]" || !Equals(a[0].Value, 20) ||
                a[1].Status != StructureValueStatus.Present || a[1].Value != null || a[1].ValueType != typeof(decimal?) ||
                a[3].Status != StructureValueStatus.Present || a[3].Value != null ||
                b[3].Status != StructureValueStatus.Missing || !Equals(b[0].Value, 15)) throw new Exception("saved values");
            if (restored.Read(before with { Discounts = null }).Values.First().Status != StructureValueStatus.NullAncestor ||
                restored.Read(before with { Discounts = [] }).Values.First().Status != StructureValueStatus.Missing)
                throw new Exception("null list / missing position");
            if (restored.Compare(before, after).Changes.Count() != 4) throw new Exception("selected changes");
        }
        var filtered = generated.Select(fields.Discounts.Where(d => d > 17)).Compare(before, after);
        if (!Equals(filtered.After.Values.Single().Value, 15) || filtered.Changes.Single().Path.ToString() != "$.discount[1]")
            throw new Exception("either side");
    }
}
"""));

Run("辞書と集合の単一値をキーや表示名で選び、null の要素と欠損を区別", () => Execute("""
using System;
using System.Linq;
using System.Collections.Generic;
using Immutive.StructuralView;
namespace GeneratedSample;
public enum Region { [StructureDisplayName("東部")] East, West }
[GenerateStructureSchema("stock")]
public sealed record Stock(Dictionary<Region, decimal?>? Prices, Dictionary<int, Region> Shipping,
    HashSet<Region?>? Regions, HashSet<string?> Codes);
public static class Probe
{
    public static void Run()
    {
        var fields = Stock.StructureFields;
        var schema = Stock.StructureSchema;
        var style = new StructureStyle();
        var input = new Stock(new() { [Region.East] = null }, new() { [7] = Region.East },
            [Region.East, Region.West], [null, "A"]);
        var selection = schema.Select(fields.Prices.ByKey(Region.East), fields.Prices.ByKey(Region.West),
            fields.Shipping.Where(r => r == Region.East), fields.Regions.WhereDisplayValue(style, t => t == "東部"),
            fields.Codes.ByKey(null));
        if (selection.Read(input).Values.ToArray() is not [
                { Status: StructureValueStatus.Present, Value: null }, { Status: StructureValueStatus.Missing },
                { Value: Region.East }, { Value: Region.East }, { Status: StructureValueStatus.Present, Value: null }])
            throw new Exception("key or label");
        if (schema.Select(fields.Prices.ByKey(Region.East)).Read(input with { Prices = null })
            .Values.Single().Status != StructureValueStatus.NullAncestor) throw new Exception("null dictionary");
        foreach (var key in new[] { fields.Regions.ByKey(null), fields.Codes.ByKey(null) })
        {
            try { schema.Select(key).SaveSelection(); throw new Exception("unsupported saved key"); }
            catch (NotSupportedException) { }
        }
        var reflected = StructureSchema.From<Stock>("stock");
        var saved = schema.Select(fields.Prices.ByKey(Region.East), fields.Prices.ByKey(Region.West),
            fields.Regions.ByKey(Region.East)).SaveSelection();
        if (reflected.RestoreSelection(saved).Read(input).Values.ToArray() is not [
                { Status: StructureValueStatus.Present, Value: null }, { Status: StructureValueStatus.Missing },
                { Value: Region.East }]) throw new Exception("saved enum keys");
        var markdown = schema.Read(input).RenderMarkdown(style);
        if (!markdown.Contains("東部") || markdown != reflected.Read(input).RenderMarkdown(style))
            throw new Exception("enum labels: " + markdown + " vs " + reflected.Read(input).RenderMarkdown(style));
    }
}
""", checkAllWarnings: true));

Run("同じ商品型を位置と二種類の辞書キーで選択し、入れ子の選択を保存して復元", () => Execute("""
using System;
using System.Linq;
using System.Collections.Generic;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("stock")]
public sealed record Stock(Dictionary<string, Product>? ByCode, Dictionary<int, Product> ByNumber, Product[] Browse);
public sealed record Product(decimal Price, Dictionary<int, decimal> Fees, HashSet<string> Codes, int TKey);
public static class Probe
{
    public static void Run()
    {
        var fields = Stock.StructureFields;
        var products = fields.ByCode;
        var schema = Stock.StructureSchema;
        var product = new Product(10m, new() { [2] = 3m }, ["X"], 0);
        var stock = new Stock(new() { ["A"] = product }, new() { [7] = product with { Price = 20m } },
            [product with { Price = 30m }]);
        var selected = schema.Select(products.ByKey("A").Get(products.Price), fields.ByNumber.ByKey(7).Price,
            fields.Browse.ByIndex(0).Price, products.ByKey("A").Fees.ByKey(2), fields.ByNumber.All().Codes.ByKey("X"));
        var restored = schema.RestoreSelection(selected.SaveSelection());
        if (restored.Read(stock).Values.Select(v => v.Value).ToArray() is not [10m, 20m, 30m, 3m, "X"])
            throw new Exception("key types or nested selection");
        var filtered = schema.Select(products.Where(products.Price, p => p > 5m).TKey);
        if (filtered.Read(stock).Values.Single().Value is not 0) throw new Exception("field or key conflict");
        var revised = schema.Transform(products, child => child.Without(products.Price));
        if (revised.Read(stock).Values.Any(v => v.Value is 10m) ||
            revised.Select(fields.ByNumber.ByKey(7).Price).Read(stock).Values.Single().Value is not 20m)
            throw new Exception("independent placements");
    }
}
""", checkAllWarnings: true));

Run("配列と辞書で要素の型を共有し、グループ内の繰り返しまでたどれる", () => Execute("""
using System;
using System.Linq;
using System.Collections.Generic;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("shipment")]
public sealed record Shipment(Parcel[] Parcels, Dictionary<string, Parcel> ByCode);
public sealed record Parcel(int Weight, Manifest Manifest);
public sealed record Manifest(Item[] Items);
public sealed record Item([property: StructureSchemaKey] int Id, int Count);
public static class Probe
{
    public static void Run()
    {
        var parcels = Shipment.StructureFields.Parcels;
        var byCode = Shipment.StructureFields.ByCode;
        var first = parcels.ByIndex(0);
        var named = byCode.ByKey("A");
        var input = new Shipment([new(1, new([new(7, 2)]))], new() { ["A"] = new(3, new([new(7, 4)])) });
        var schema = Shipment.StructureSchema.Transform(parcels, child => child.Without(parcels.Weight));
        var selected = schema.Select(first.Manifest.Items.ByKey(7).Count, named.Manifest.Items.All().Count,
            ShipmentStructure.Get(element: named, field: byCode.Weight));
        var restored = schema.RestoreSelection(selected.SaveSelection());
        if (restored.Read(input).Values.Select(v => v.Value).ToArray() is not [2, 4, 3])
            throw new Exception("nested element selection");
    }
}
""", checkAllWarnings: true));

Run("辞書の値に使うジェネリック型の型引数ごとに null 許容注釈を維持", () => Execute("""
using System;
using System.Linq;
using System.Collections.Generic;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("labels")]
public sealed record Labels(Dictionary<int, Label<string>> Names, Dictionary<int, Label<string?>> Notes);
public sealed record Label<T>(T Text);
public static class Probe
{
    public static void Run()
    {
        var fields = Labels.StructureFields;
        var selection = Labels.StructureSchema.Select(fields.Names.ByKey(7).Text, fields.Notes.ByKey(7).Text);
        var input = new Labels(new() { [7] = new("A") }, new() { [7] = new(null) });
        if (selection.Read(input).Values.ToArray() is not [{ Value: "A" }, { Status: StructureValueStatus.Present, Value: null }])
            throw new Exception("nullability");
    }
}
""", checkAllWarnings: true));

Run("生成パスは繰り返し・辞書・要素を区別し、同名のメンバーも選べる", () => Execute("""
using System;
using System.Linq;
using System.Collections.Generic;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("stock")]
public sealed record Stock(Dictionary<int, Product> Products, Product[] Featured);
public sealed record Product(int Get, int Source, int TKey, int TKey_, int MapRows1, int Element1, int Repeat1, int Map1, int Row);
public static class Probe
{
    public static void Run()
    {
        var products = Stock.StructureFields.Products;
        var product = products.ByKey(7);
        var featured = Stock.StructureFields.Featured.ByIndex(0);

        // 表示の行に依存しない。型引数の数、ノード番号、名前衝突時の末尾の _ は固定しない。
        static void CheckRole(object path, string role)
        {
            var name = path.GetType().Name.Split('`')[0].TrimEnd('_');
            if (!name.StartsWith(role, StringComparison.Ordinal) || !int.TryParse(name.AsSpan(role.Length), out _))
                throw new Exception($"Expected a {role} path, got {name}.");
        }
        CheckRole(products, "Map");
        CheckRole(Stock.StructureFields.Featured, "Repeat");
        CheckRole(product, "Element");
        CheckRole(featured, "Element");
        var selected = Stock.StructureSchema.Select(product.Get, product.Source, product.Get(products.TKey),
            product.TKey_, product.MapRows1, featured.Element1, featured.Repeat1, product.Map1, product.Row);
        var item = new Product(1, 2, 3, 4, 5, 6, 7, 8, 9);
        var stock = new Stock(new() { [7] = item }, [item]);
        if (selected.Read(stock).Values.Select(v => v.Value).ToArray() is not [1, 2, 3, 4, 5, 6, 7, 8, 9])
            throw new Exception("name collision");
    }
}
""", checkAllWarnings: true));

Run("辞書と集合でキー型の誤りや位置での指定をコンパイル時に検出", () =>
{
    var (compilation, generated) = Generate("""
using System.Collections.Generic;
using Immutive.StructuralView;
[GenerateStructureSchema("stock")]
public sealed record Stock(Dictionary<string, Product> Products, Dictionary<int, decimal> Prices, HashSet<int> Codes);
public sealed record Product([property: StructureSchemaKey] int Id, decimal Price);
public static class Probe
{
    public static void Run()
    {
        var fields = Stock.StructureFields;
        _ = fields.Products.ByKey(7);
        _ = fields.Products.ByIndex(0);
        _ = fields.Prices.ByKey("7");
        _ = fields.Prices.ByIndex(0);
        _ = fields.Codes.ByKey("7");
        _ = fields.Codes.ByIndex(0);
    }
}
""");
    Assert(!generated.Diagnostics.Any(), "モデル自体は生成可能");
    var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    Assert(errors.Select(d => d.Id).SequenceEqual(["CS1503", "CS1061", "CS1503", "CS1061", "CS1503", "CS1061"]),
        string.Join("\n", errors.Select(d => d.ToString())));
});

Run("繰り返す明細で手数料の定義を再利用し、生成と Reflection で同じ位置を復元", () => Execute("""
using System;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("cart")]
internal sealed record Cart(CartLine[] Lines);
internal sealed record CartLine([property: StructureSchemaKey] int Id, int[] Fees);
public static class Probe
{
    public static void Run()
    {
        var generated = Cart.StructureSchema;
        var reflected = StructureSchema.From<Cart>("cart");
        var lines = Cart.StructureFields.Lines;
        StructureRepeat<CartLine, int> fees = lines.Fees;
        var bound = lines.Source.ByKey(7).Repeat(fees);
        var typed = generated.Select(bound.ByIndex(1).Get(fees.Element.GetField<int>()));
        var direct = generated.Select(lines.ByKey(7).Fees.ByIndex(1));
        var saved = typed.SaveSelection();
        if (direct.SaveSelection() != saved) throw new Exception("different nested selection");
        var before = new Cart([new(7, [2, 3]), new(8, [5, 6])]);
        var after = new Cart([new(8, [9, 7]), new(7, [1, 4])]);
        foreach (var selected in new[] { typed, direct, reflected.RestoreSelection(saved) })
        {
            var change = selected.Compare(before, after).Changes.Single();
            if (change.Path is not [{ MemberId: "Lines" }, { Key: 7 }, { MemberId: "Fees" }, { Index: 1 }] ||
                !Equals(change.Before?.Value, 3) || !Equals(change.After?.Value, 4))
                throw new Exception("nested member or original position");
        }
    }
}
"""));

Run("単一値の配列で型・位置・範囲の誤りを利用側のコンパイル時に検出", () =>
{
    var (compilation, generated) = Generate("""
using Immutive.StructuralView;
[GenerateStructureSchema("cart")]
internal sealed record Cart(int[] Discounts, CartLine[] Lines);
internal sealed record CartLine(int[] Fees);
public static class Probe
{
    public static void Run()
    {
        var fields = Cart.StructureFields;
        _ = fields.Discounts.ByKey(1);
        _ = fields.Discounts.ByIndex("1");
        _ = Cart.StructureSchema.Select(fields.Discounts);
        StructureRepeat<CartLine, long> fees = fields.Lines.Fees;
        _ = StructureSchema.Define<Cart>("cart", b => b.RepeatValues<int[], long>("Discounts", c => c.Discounts));
    }
}
""");
    Assert(!generated.Diagnostics.Any(), "モデル自体は生成可能");
    var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    Assert(errors.Select(d => d.Id).SequenceEqual(["CS1061", "CS1503", "CS1503", "CS0029", "CS0311"]),
        string.Join("\n", errors.Select(d => d.ToString())));
});

Run("単一値の列で指定位置だけを読み、再利用と停止を保つ", () => Execute("""
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("orders")]
public sealed record Order(Discounts Values);
public sealed class Discounts(int expected) : IReadOnlyList<int>
{
    public int Reads;
    public int Count => 512;
    public int this[int i] => i == expected && ++Reads == 1 ? i : throw new Exception("unexpected index");
    public IEnumerator<int> GetEnumerator() => throw new Exception("enumeration");
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
public static class Probe
{
    public static void Run()
    {
        var generated = Order.StructureSchema;
        var input = new Order(new Discounts(511));
        var selected = generated.Select(Order.StructureFields.Values.ByIndex(511));
        var read = selected.Read(input);
        if (input.Values.Reads != 0 || !Equals(read.Values.Single().Value, 511) || read.Root.Children.Single().Children.Single().Path[1].Index != 511)
            throw new Exception("sparse index");
        _ = read.RenderMarkdown();
        if (input.Values.Reads != 1) throw new Exception("reread");
        var first = new Order(new Discounts(0));
        var stop = new Stop();
        if (generated.VisitValues(first, ref stop) || first.Values.Reads != 1) throw new Exception("early stop");
    }
    private struct Stop : IStructureValueVisitor
    {
        public bool Value<T>(in StructureVisitPath path, T value) => false;
    }
}
"""));

Run("明細・グループ内の単一値列で未選択の取得を避け、列挙値の翻訳を再利用", () => Execute("""
using System;
using System.Linq;
using System.Globalization;
using Immutive.StructuralView;
namespace GeneratedSample;
[GenerateStructureSchema("orders")]
public sealed record Order(Line[] Lines);
public sealed record Line([property: StructureSchemaKey] int Id, Delivery Shipping);
public sealed class Delivery(Status[] values)
{
    public static int Reads;
    public Status[] Statuses { get { Reads++; return values; } }
    public int[] Other => throw new Exception("unselected");
}
public enum Status { [StructureDisplayName("配達済み")] Delivered, Open }
public static class Probe
{
    public static void Run()
    {
        var style = new StructureStyle { UICulture = CultureInfo.GetCultureInfo("ja-JP") };
        var statuses = Order.StructureFields.Lines.ByKey(7).Shipping.Statuses;
        var selected = Order.StructureSchema.Select(statuses.WhereDisplayValue(style, text => text == "配達済み"));
        var input = new Order([new(8, new([Status.Delivered])), new(7, new([Status.Open, Status.Delivered]))]);
        if (Delivery.Reads != 0) throw new Exception("early evaluation");
        var read = selected.Read(input);
        if (!Equals(read.Values.Single().Value, Status.Delivered) || !read.RenderMarkdown(style).Contains("配達済み") ||
            Delivery.Reads != 1) throw new Exception("label, path or getter");
    }
}
"""));

Run("Reflection の enum・Flags・BCL 表示とコレクションを維持", () =>
{
    var schema = StructureSchema.From<ReflectionDisplay>("reflection-display");
    var input = new ReflectionDisplay(12.34m, DisplayChoice.First, DisplayBits.First | DisplayBits.Second,
        [2, 3], new() { [DisplayBits.First | DisplayBits.Second] = 7m },
        new() { DisplayBits.First }, new int[,] { { 4, 5 } });
    var style = new StructureStyle
    {
        Culture = System.Globalization.CultureInfo.GetCultureInfo("de-DE"),
        UICulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE")
    };
    var rendered = schema.Read(input).RenderMarkdown(style);
    Assert(rendered.Contains("BCL amount", StringComparison.Ordinal) && rendered.Contains("12,3", StringComparison.Ordinal),
        "Display/DisplayFormat と数値 Culture");
    Assert(rendered.Contains("erste", StringComparison.Ordinal), "通常 enum の Culture ラベル");
    Assert(rendered.Contains("flag-one; flag-two", StringComparison.Ordinal), "Flags キーのビットごとの表示と Culture 区切り");
    Assert(schema.Read(input with { Amount = null }).RenderMarkdown(style).Contains("empty", StringComparison.Ordinal),
        "nullable 値の DisplayFormat");
    var changes = schema.Compare(input with { Bits = DisplayBits.First }, input).Changes;
    Assert(changes.Any(c => c.Kind == StructureChangeKind.Added), "Flags の追加を構造で比較");
});

Run("通常の Visitor は型を保って集計", () =>
{
    var schema = StructureSchema.Define<Sample>("visitor", b =>
    {
        b.Scalar("A", x => x.A);
        b.Scalar("B", x => x.B);
    });
    var sink = new SumVisitor();
    Assert(schema.VisitValues(new(2, 3), ref sink), "全件完了");
    Assert(sink.Total == 5 && sink.Count == 2 && sink.EnterCount == 1 && sink.LeaveCount == 1, "値・階層通知");
    var classSink = new ClassVisitor();
    Assert(schema.VisitValues(new(4, 5), classSink) && classSink.Count == 2, "参照型の受け手");
});

Run("Visitor の早期停止後は getter を呼ばない", () =>
{
    var secondReads = 0;
    var schema = StructureSchema.Define<Sample>("early-stop", b =>
    {
        b.Scalar("A", x => x.A);
        b.Scalar("B", x => { secondReads++; return x.B; });
    });
    var sink = new StopVisitor();
    Assert(!schema.VisitValues(new(2, 3), ref sink), "停止結果");
    Assert(sink.Count == 1 && secondReads == 0, "停止後の評価禁止");
});

Run("Visitor の例外時にも構造体の状態を書き戻す", () =>
{
    var schema = StructureSchema.Define<Sample>("throw", b => b.Scalar("A", x => x.A));
    var sink = new ThrowVisitor();
    try { schema.VisitValues(new(2, 3), ref sink); throw new Exception("例外が必要"); }
    catch (ArithmeticException) { }
    Assert(sink.Count == 1, "例外時の ref 状態");
});

Run("差分 Visitor の宣言型・停止・例外時状態", () =>
{
    var schema = StructureSchema.Define<Sample>("changes", b =>
    {
        b.Scalar("A", x => x.A);
        b.Scalar("B", x => x.B);
    });
    var complete = new DifferenceVisitor();
    Assert(schema.VisitChanges(new(2, 3), new(5, 7), ref complete), "全件差分");
    Assert(complete.Count == 2 && complete.Delta == 7, "型付き変更");
    var stopped = new DifferenceVisitor { Stop = true };
    Assert(!schema.VisitChanges(new(2, 3), new(5, 7), ref stopped) && stopped.Count == 1, "差分停止");
    var failed = new DifferenceVisitor { Throw = true };
    try { schema.VisitChanges(new(2, 3), new(5, 7), ref failed); throw new Exception("例外が必要"); }
    catch (ArithmeticException) { }
    Assert(failed.Count == 1, "差分例外時状態");
});

Run("格納できない型は属性の有無を問わず元の宣言で診断し、正常な別モデルも生成する", () =>
{
    const string source = """
using System;
using Immutive.StructuralView;
[GenerateStructureSchema("valid")] public record Valid(Line[] Lines);
public record Line(int Id)
{
    [StructureSchemaIgnore] public Span<int> Unused => default;
}
[GenerateStructureSchema("plain")] public record Plain(int Id)
{
    public Span<int> PlainValue => default;
}
[GenerateStructureSchema("scalar")] public record Scalar(int Id)
{
    [StructureSchemaScalar] public Span<int> Forced => default;
}
[GenerateStructureSchema("key")] public record Order(Item[] Items);
public record Item(int Id)
{
    [StructureSchemaIgnore, StructureSchemaKey] public Span<int> Code => default;
}
[GenerateStructureSchema("rates")] public record Rates(Rate[] Items);
[StructureSchemaScalar] public record Rate(int Id)
{
    [StructureSchemaKey] public ReadOnlySpan<char> RateKey => default;
}
""";
    var (compilation, generated) = Generate(source);
    var diagnostics = generated.Diagnostics;
    Assert(diagnostics.All(d => d.Id == "SVGEN002" && d.Severity == DiagnosticSeverity.Error && d.Location.IsInSource)
        && diagnostics.Select(d => source.Substring(d.Location.SourceSpan.Start, d.Location.SourceSpan.Length))
            .Order(StringComparer.Ordinal).SequenceEqual(["Code", "Forced", "PlainValue", "RateKey"]),
        string.Join("\n", diagnostics.Select(d => d.ToString())));
    Assert(generated.GeneratedTrees.Single().FilePath.EndsWith("Valid.StructureSchema.g.cs", StringComparison.Ordinal),
        "正常なモデルだけを生成する");
    var errors = compilation.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning);
    Assert(!errors.Any(), string.Join("\n", errors));
});

Run("別アセンブリで継承したキーを選択し、型や範囲を誤ると指定行で拒否する", () =>
{
    var (models, result) = Generate("""
using Immutive.StructuralView;
namespace Orders;
[GenerateStructureSchema("order")] public record Order(Line[] Lines);
public class Entry(int id) { [StructureSchemaKey] public int Id => id; }
public sealed class Line(int id, decimal price) : Entry(id)
{
    internal new int Id => 99;
    public decimal Price => price;
}
""");
    Assert(!result.Diagnostics.Any(), string.Join("\n", result.Diagnostics));
    using var image = new MemoryStream();
    var emitted = models.Emit(image);
    Assert(emitted.Success && !emitted.Diagnostics.Any(d => d.Severity >= DiagnosticSeverity.Warning),
        string.Join("\n", emitted.Diagnostics));
    image.Position = 0;
    _ = AssemblyLoadContext.Default.LoadFromStream(image);
    var withModel = references.Append(MetadataReference.CreateFromImage(image.ToArray()));
    const string consumer = """
using System.Linq;
using Orders;
public static class Reader
{
    public static decimal Read()
    {
        var lines = Order.StructureFields.Lines;
        var selected = Order.StructureSchema.Select(lines.ByKey(7).Price);
#if WRONG
        _ = lines.ByKey("7");
        _ = lines.ByIndex(7);
        _ = Order.StructureSchema.Select(lines.Price);
#endif
        var input = new Order([new(7, 1.5m), new(9, 2m)]);
        return (decimal)selected.Read(input).Values.Single().Value!;
    }
}
""";
    CSharpCompilation Compile(CSharpParseOptions parse) => CSharpCompilation.Create("Client" + ++serial,
        [CSharpSyntaxTree.ParseText(consumer, parse)], withModel,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    var errors = Compile(options.WithPreprocessorSymbols("WRONG")).GetDiagnostics()
        .Where(d => d.Severity == DiagnosticSeverity.Error)
        .Select(d => (d.Id, d.Location.GetLineSpan().StartLinePosition.Line + 1)).ToArray();
    Assert(errors.SequenceEqual([("CS1503", 10), ("CS1061", 11), ("CS1503", 12)]), string.Join("\n", errors));
    using var stream = new MemoryStream();
    var client = Compile(options).Emit(stream);
    Assert(client.Success && !client.Diagnostics.Any(d => d.Severity >= DiagnosticSeverity.Warning),
        string.Join("\n", client.Diagnostics));
    stream.Position = 0;
    var assembly = AssemblyLoadContext.Default.LoadFromStream(stream);
    Assert(assembly.GetType("Reader", true)!.GetMethod("Read")!.Invoke(null, null) is 1.5m, "基底のキーで単価を特定");
});

DiagnosticCase("重複した ID", "SVGEN003", """
[GenerateStructureSchema("x")] public record Model([property: StructureSchemaMemberId("same")] int A, [property: StructureSchemaMemberId("same")] int B);
""");
DiagnosticCase("対にならないサロゲートを含む ID", "SVGEN003", """
[GenerateStructureSchema("x")] public record Model([property: StructureSchemaMemberId("\uD800")] int A);
""");
DiagnosticCase("重複した要素キー", "SVGEN003", """
[GenerateStructureSchema("x")] public record Model([property: StructureSchemaKey] int A, [property: StructureSchemaKey] int B);
""");
DiagnosticCase("nullable な要素キー", "SVGEN003", """
[GenerateStructureSchema("x")] public record Model([property: StructureSchemaKey] int? A);
""");
DiagnosticCase("不正なラベル提供先", "SVGEN003", """
[GenerateStructureSchema("x")] public record Model([property: StructureDisplayName(typeof(Labels), "Bad")] int A);
public static class Labels { public static int Bad(System.Globalization.CultureInfo c) => 1; }
""");
DiagnosticCase("リソースの公開文字列プロパティがない", "SVGEN003", """
using System.ComponentModel.DataAnnotations;
[GenerateStructureSchema("x")] public record Model([property: Display(ResourceType = typeof(Labels), Name = "Fee")] decimal Fee);
public static class Labels { public static int Fee => 0; }
""");
DiagnosticCase("生成コードから参照できないリソース型", "SVGEN003", """
using System.ComponentModel.DataAnnotations;
[GenerateStructureSchema("x")] public class Model
{
    private static class Labels { public static string Fee => "送料"; }
    [Display(ResourceType = typeof(Labels), Name = nameof(Labels.Fee))]
    public decimal Fee => 1;
}
""");
DiagnosticCase("リソース名が未指定", "SVGEN003", """
using System.ComponentModel.DataAnnotations;
[GenerateStructureSchema("x")] public record Model([property: Display(ResourceType = typeof(Labels))] string Text);
public static class Labels { }
""");
DiagnosticCase("単一値の複合書式が存在しない引数を参照", "SVGEN003", """
using System.ComponentModel.DataAnnotations;
[GenerateStructureSchema("x")] public record Model([property: DisplayFormat(DataFormatString = "{1:N2}")] decimal Fee);
""");
DiagnosticCase("グループへ単一値の書式を適用", "SVGEN003", """
using System.ComponentModel.DataAnnotations;
[GenerateStructureSchema("x")] public record Model([property: DisplayFormat(DataFormatString = "{0:N2}")] Delivery Shipping);
public record Delivery(decimal Fee);
""");
DiagnosticCase("同じ項目で単一値と構造を同時に指定できない", "SVGEN003", """
[GenerateStructureSchema("x")] public record Model([property: StructureSchemaScalar, StructureSchemaStructure] int Value);
""");
DiagnosticCase("既知の単一値に構造を要求しない", "SVGEN003", """
[GenerateStructureSchema("x")] public record Model([property: StructureSchemaStructure] int Value);
""");
DiagnosticCase("単一値の生成ルートで子メンバーを生成しない", "SVGEN002", """
[GenerateStructureSchema("x"), StructureSchemaScalar] public record Model(int Value);
""");
DiagnosticCase("項目が一つもない object を空のグループにしない", "SVGEN002", """
[GenerateStructureSchema("x")] public record Model(object Item);
""");
DiagnosticCase("一覧の要素が空のクラスなら診断する", "SVGEN002", """
[GenerateStructureSchema("x")] public record Model(Item[] Items);
public sealed class Item;
""");
DiagnosticCase("一覧を継承したルートで Count を項目にしない", "SVGEN002", """
[GenerateStructureSchema("x")] public sealed class Prices : System.Collections.Generic.List<int>;
""");
DiagnosticCase("一覧の中の辞書を位置照合にしない", "SVGEN002", """
[GenerateStructureSchema("x")] public record Model(System.Collections.Generic.Dictionary<string, int>[] Items);
""");
DiagnosticCase("二重の一覧そのものが再帰する定義は無限に生成しない", "SVGEN002", """
[GenerateStructureSchema("x")] public record Model(Model[][] Items);
""");
DiagnosticCase("八つ以上の値タプルを Rest と二重に展開しない", "SVGEN002", """
[GenerateStructureSchema("x")] public record Model((int, int, int, int, int, int, int, int Last) Values);
""");
DiagnosticCase("異なる要素型の列を暗黙に一方へ決めない", "SVGEN002", """
using System.Collections.Generic;
public interface Codes : IReadOnlyList<int>, IReadOnlyCollection<string> { }
[GenerateStructureSchema("x")] public record Model(Codes Codes);
""");
DiagnosticCase("集合を位置で照合する列に変換しない", "SVGEN002", """
using System.Collections.Generic;
public interface Codes : IReadOnlySet<int>, IReadOnlyList<int> { }
[GenerateStructureSchema("x")] public record Model(Codes Codes);
""");
DiagnosticCase("オブジェクトを集合の単一値にしない", "SVGEN002", """
using System.Collections.Generic;
public record Item(int Id);
[GenerateStructureSchema("x")] public record Model(HashSet<Item> Items);
""");
DiagnosticCase("オブジェクトを辞書の単一キーにしない", "SVGEN002", """
using System.Collections.Generic;
public record Item(int Id);
[GenerateStructureSchema("x")] public record Model(Dictionary<Item, int> Items);
""");
DiagnosticCase("辞書内の直接のコレクションをオブジェクトに展開しない", "SVGEN002", """
using System.Collections.Generic;
[GenerateStructureSchema("x")] public record Model(Dictionary<int, List<int>> Items);
""");
DiagnosticCase("辞書内の名前付きタプルを実フィールドと別名に二重展開しない", "SVGEN002", """
using System.Collections.Generic;
[GenerateStructureSchema("x")] public record Model(Dictionary<int, (string Name, decimal Price)> Products);
""");
DiagnosticCase("一覧に要素用の DisplayFormat を適用しない", "SVGEN003", """
using System.ComponentModel.DataAnnotations;
[GenerateStructureSchema("x")] public record Model([property: DisplayFormat(DataFormatString = "{0:N2}")] decimal[] Fees);
""");
DiagnosticCase("ジェネリックな生成ルート", "SVGEN001", """
[GenerateStructureSchema("x")] public record Model<T>(T Value);
""");
DiagnosticCase("外側がジェネリックな入れ子", "SVGEN001", """
public class Container<T> { [GenerateStructureSchema("x")] public record Model(int Value); }
""");
DiagnosticCase("private な入れ子", "SVGEN001", """
public class Container { [GenerateStructureSchema("x")] private record Model(int Value); }
""");
DiagnosticCase("ファイル内だけの型", "SVGEN001", """
[GenerateStructureSchema("x")] file record Model(int Value);
""");
DiagnosticCase("辞書と集合の二つの意味を持つ型", "SVGEN002", """
using System.Collections.Generic;
public interface Mixed : IReadOnlyDictionary<string, int>, IReadOnlySet<int> { }
[GenerateStructureSchema("x")] public record Model(Mixed Values);
""");
DiagnosticCase("生成する型名の衝突", "SVGEN001", """
[GenerateStructureSchema("x")] public record Model(int Value);
public static class ModelStructure { }
""");

Run("表示属性、リソースの競合、追加ファイルの検査", () => DisplayResourceContracts.Verify(references, options));

Console.WriteLine($"生成・Visitor検証: {passed} 件成功、{failures.Count} 件失敗");
foreach (var failure in failures) Console.Error.WriteLine(failure);
return failures.Count == 0 ? 0 : 1;

void Run(string name, Action test)
{
    try { test(); passed++; Console.WriteLine("PASS " + name); }
    catch (Exception error) { failures.Add(name + ": " + error); Console.WriteLine("FAIL " + name); }
}

void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

(Compilation Compilation, GeneratorDriverRunResult Result) Generate(string source)
{
    var compilation = CSharpCompilation.Create("GeneratedProbe" + ++serial,
        [CSharpSyntaxTree.ParseText(source, options)], references,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    GeneratorDriver driver = CSharpGeneratorDriver.Create([new StructureSchemaGenerator().AsSourceGenerator(), new StructureValidationGenerator().AsSourceGenerator()], parseOptions: options);
    driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updated, out _);
    return (updated, driver.GetRunResult());
}

void Execute(string source, bool checkAllWarnings = false)
{
    var (compilation, result) = Generate(source);
    var errors = result.Diagnostics.Concat(compilation.GetDiagnostics()).Where(d =>
        d.Severity == DiagnosticSeverity.Error || d.Severity == DiagnosticSeverity.Warning &&
        (checkAllWarnings || d.Location.SourceTree is { } tree && result.GeneratedTrees.Contains(tree))).ToArray();
    Assert(errors.Length == 0, string.Join("\n", errors.Select(d => d.ToString())));
    Assert(result.GeneratedTrees.Count() > 0, "生成されたコードが必要");
    Assert(result.GeneratedTrees.All(t => !t.ToString().Contains("Immutive.StructuralView.Engine", StringComparison.Ordinal)), "Engine 公開契約への依存禁止");
    Assert(result.GeneratedTrees.All(t => !t.ToString().Contains("System.Reflection", StringComparison.Ordinal) &&
        !t.ToString().Contains("StructureSchema.From<", StringComparison.Ordinal)), "生成コードの暗黙の Reflection 利用を禁止");
    using var stream = new MemoryStream();
    var emitted = compilation.Emit(stream);
    Assert(emitted.Success, string.Join("\n", emitted.Diagnostics));
    stream.Position = 0;
    var assembly = AssemblyLoadContext.Default.LoadFromStream(stream);
    assembly.GetType("GeneratedSample.Probe", true)!.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
}

void DiagnosticCase(string name, string id, string source) => Run(name, () =>
{
    var (_, result) = Generate("using Immutive.StructuralView;\n" + source);
    Assert(result.Diagnostics.Any(d => d.Id == id), "診断 " + id + " が必要: " + string.Join("; ", result.Diagnostics));
    Assert(!result.GeneratedTrees.Any(), "契約違反のある部分コードを出力しない");
});

internal sealed record Sample(double A, double B);
internal sealed record ReflectionDisplay(
    [property: System.ComponentModel.DataAnnotations.Display(Name = "BCL amount", Order = -1),
               System.ComponentModel.DataAnnotations.DisplayFormat(DataFormatString = "{0:F1}", NullDisplayText = "empty")] decimal? Amount,
    DisplayChoice Choice, DisplayBits Bits, int[] Counts,
    Dictionary<DisplayBits, decimal> Map, HashSet<DisplayBits> Set, int[,] Grid);
internal enum DisplayChoice
{
    [StructureDisplayName(typeof(DisplayLabels), nameof(DisplayLabels.First))] First
}
[Flags]
internal enum DisplayBits
{
    [StructureDisplayName("flag-one")] First = 1,
    [System.ComponentModel.DataAnnotations.Display(Name = "flag-two")] Second = 2
}
internal static class DisplayLabels
{
    public static string First(System.Globalization.CultureInfo culture)
        => culture.TwoLetterISOLanguageName == "de" ? "erste" : "first";
}
internal struct SumVisitor : IStructureValueVisitor
{
    internal double Total;
    internal int Count;
    internal int EnterCount;
    internal int LeaveCount;
    public bool Enter(in StructureVisitPath path, StructureGroupKind kind) { EnterCount++; return true; }
    public bool Leave(in StructureVisitPath path, StructureGroupKind kind) { LeaveCount++; return true; }
    public bool Value<T>(in StructureVisitPath path, T value)
    {
        if (typeof(T) != typeof(double)) throw new InvalidOperationException("declared type");
        Total += Unsafe.As<T, double>(ref value); Count++; return true;
    }
}
internal sealed class ClassVisitor : IStructureValueVisitor
{
    internal int Count;
    public bool Value<T>(in StructureVisitPath path, T value) { Count++; return true; }
}
internal struct StopVisitor : IStructureValueVisitor
{
    internal int Count;
    public bool Value<T>(in StructureVisitPath path, T value) { Count++; return false; }
}
internal struct ThrowVisitor : IStructureValueVisitor
{
    internal int Count;
    public bool Value<T>(in StructureVisitPath path, T value) { Count++; throw new ArithmeticException("expected"); }
}
internal struct DifferenceVisitor : IStructureChangeVisitor
{
    internal int Count;
    internal double Delta;
    internal bool Stop;
    internal bool Throw;
    public bool Modified<T>(in StructureVisitPath path, T before, T after)
    {
        if (typeof(T) != typeof(double)) throw new InvalidOperationException("declared type");
        Count++; Delta += Unsafe.As<T, double>(ref after) - Unsafe.As<T, double>(ref before);
        if (Throw) throw new ArithmeticException("expected");
        return !Stop;
    }
    public bool Structural(StructureChange change) => throw new InvalidOperationException("unexpected structural change");
}
