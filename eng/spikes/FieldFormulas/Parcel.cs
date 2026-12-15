using Immutive.StructuralView;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Program;

[GenerateStructureSchema("parcels")]
public sealed class Parcel(double width, double height)
{
    internal int WidthReads, HeightReads;

    [StructureSchemaMemberId("width")]
    public double Width { get { Interlocked.Increment(ref WidthReads); return width; } }

    [StructureSchemaMemberId("height")]
    public double Height { get { Interlocked.Increment(ref HeightReads); return height; } }

    [StructureSchemaMemberId("cost")]
    public double Cost => throw new InvalidOperationException("This field may not be read.");
}

static class ParcelReport
{
    internal const string Diagonal = "round(sqrt(pow(width, 2) + height * height), 2)";
    internal static readonly Rule Distance = new("diagonal/v1", "diagonal", "cm");
    internal static StructureSchema<Parcel> Manual() => StructureSchema.Define<Parcel>("parcels", b =>
    {
        b.Scalar("width", p => p.Width);
        b.Scalar("height", p => p.Height);
        b.Scalar("cost", p => p.Cost);
    });

    internal static FormulaScope<Parcel, double> Scope(StructureSchema<Parcel> source, string unit = "cm",
        string? calculation = null)
    {
        var schema = source.WithContract(source.GetField<double>("width"), new(unit, calculation))
            .WithContract(source.GetField<double>("height"), new("cm"));
        return new(schema, new("width", ["width"]), new("height", ["height"]));
    }

    internal static void Verify()
    {
        var scopes = new[] { Scope(Parcel.StructureSchema), Scope(StructureSchema.From<Parcel>("parcels")), Scope(Manual()) };
        foreach (var scope in scopes)
        foreach (var mode in new[] { Evaluation.SeparateRead, Evaluation.Shared })
        {
            var before = new Parcel(3, 4);
            var after = new Parcel(6, 8);
            var bound = scope.Bind(Diagonal, Distance, mode: mode);
            var saved = FormulaStore.Save(bound);
            foreach (var target in scopes)
            foreach (var restoreMode in new[] { Evaluation.SeparateRead, Evaluation.Shared })
            {
                var result = FormulaStore.Restore(saved, target, Distance, restoreMode);
                var input = new Parcel(3, 4);
                var tree = result.Read(input);
                Check(input.WidthReads == 0 && input.HeightReads == 0);
                Parallel.For(0, 8, _ => Check(tree.Values.Single().Value is 5d));
                Check(input.WidthReads == 1 && input.HeightReads == 1);
            }
            Check(before.WidthReads + before.HeightReads + after.WidthReads + after.HeightReads == 0);
            var comparison = bound.Selected.Compare(before, after);
            var change = comparison.Changes.Single();
            Check(change.Before!.Value is 5d && change.After!.Value is 10d);
            Check(comparison.Before.Values.Single().Value is 5d && comparison.After.Values.Single().Value is 10d);
            _ = comparison.RenderHtml();
            _ = comparison.RenderMarkdown();
            Check(before.WidthReads == 1 && after.WidthReads == 1 && before.HeightReads == 1 && after.HeightReads == 1);
            Check(scope.Bind("5", Distance, mode: mode).Evaluate(before) == 5 && before.WidthReads == 1);

            var reuse = new Parcel(3, 4);
            var schema = bound.Schema;
            var width = schema.GetField<double>("width");
            var diagonal = schema.GetField<double>("diagonal");
            var onlyHeight = schema.Without(diagonal).Without(width);
            Invalid(() => onlyHeight.RestoreSelection(bound.Selected.SaveSelection()));
            var reduced = schema.Without(schema.GetField<double>("cost"));
            Check(reduced.RestoreSelection(bound.Selected.SaveSelection()).Read(new(3, 4)).Values.Single().Value is 5d);
            if (mode == Evaluation.Shared)
            {
                Invalid(() => schema.Without(width));
            }
            else
            {
                // 比較用の再取得方式は元の入力定義を保持する。暗黙にこの方式へ切り替えない。
                var detached = schema.Without(width);
                var input = new Parcel(3, 4);
                Check(detached.Select(diagonal).Read(input).Values.Single().Value is 5d);
                Check(input.WidthReads == 1);
            }
            var both = schema.Select(schema.GetField<double>("width"), schema.GetField<double>("diagonal"));
            Check(both.Read(reuse).Values.Select(x => (double)x.Value!).SequenceEqual([3d, 5d]));
            Check(reuse.WidthReads == (mode == Evaluation.Shared ? 1 : 2) && reuse.HeightReads == 1);
            Reject(Fault.UnknownField, () => scope.Bind("2 * [cost]", Distance));
            Reject(Fault.UnknownField, () => scope.Bind("2 * @[cost]", Distance, scope.Names(CultureInfo.InvariantCulture)));
        }
        Persistence(scopes[0]);
        Console.WriteLine("対角線 5 → 10。生成・Reflection・手書きの 3 × 3 通りで、再取得・共有の両方式の間でも設定を復元。");
    }

    private static void Persistence(FormulaScope<Parcel, double> scope)
    {
        const string formula = "[width] * 2";
        var bound = scope.Bind(formula, Distance);
        var same = scope.Bind("((width)) * 2.00", Distance);
        Check(bound.Contract == same.Contract);
        var other = scope.Bind("[width] * 3", Distance);
        Check(bound.Contract != other.Contract);
        Check(bound.Contract != scope.Bind("height * 2", Distance).Contract);
        Check(bound.Contract != scope.Bind(formula, Distance with { Id = "v2" }).Contract);
        Check(bound.Contract != scope.Bind(formula, Distance with { FunctionsVersion = 2 }).Contract);
        Check(bound.Contract != Scope(Manual(), "mm").Bind(formula, Distance).Contract);
        Check(bound.Contract != Scope(Manual(), calculation: "adjusted").Bind(formula, Distance).Contract);
        // 選択を復元するだけでは計算規則の違いを検出できない。
        var restored = other.Schema.RestoreSelection(bound.Selected.SaveSelection());
        Check(restored.Read(new(3, 4)).Values.Single().Value is 9d);
        var json = FormulaStore.Save(bound);
        string Change(string name, JsonNode? value)
        {
            var doc = JsonNode.Parse(json)!;
            doc[name] = value;
            return doc.ToJsonString();
        }
        var restoredSame = FormulaStore.Restore(Change("Formula", "  ([width])* 2.00"), scope, Distance);
        Check(restoredSame.Read(new(3, 4)).Values.Single().Value is 6d);
        var forbidden = bound.Schema.Select(bound.Schema.GetField<double>("cost"));
        foreach (var invalid in new[]
        {
            "null", "{}", "{", json.Insert(1, "\"Version\":1,"), Change("Unknown", 1),
            Change("Version", 2), Change("RuleId", "arbitrary-code"), Change("Formula", null),
            Change("Formula", "[cost]"), Change("Formula", "[height]*2"), Change("Formula", "[width]*3"),
            Change("Selection", JsonNode.Parse(forbidden.SaveSelection())),
            Change("Selection", new JsonObject()), Change("Definition", new JsonObject()),
            Change("Selection", null), Change("Definition", null),
            json.Replace("\"version\":2", "\"version\":2,\"version\":2")
        })
            Invalid(() => FormulaStore.Restore(invalid, scope, Distance));
        Invalid(() => FormulaStore.Restore(json, Scope(Manual(), "mm"), Distance));
        Invalid(() => FormulaStore.Restore(json, scope, Distance with { FunctionsVersion = 2 }));
        // 規則 ID を変えずにゲッターを変えた場合は、型と契約の検査だけでは検出できない。
        var changed = StructureSchema.Define<Parcel>("parcels", b =>
        {
            b.Scalar("width", p => p.Width * 10);
            b.Scalar("height", p => p.Height);
            b.Scalar("cost", p => p.Cost);
        });
        Check(FormulaStore.Restore(json, Scope(changed), Distance).Read(new(3, 4)).Values.Single().Value is 60d);
    }

    private static void Invalid(Action restore)
    {
        try { restore(); }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidDataException or FormulaException)
        {
            return;
        }
        throw new Exception("Unexpectedly accepted invalid settings.");
    }
}
