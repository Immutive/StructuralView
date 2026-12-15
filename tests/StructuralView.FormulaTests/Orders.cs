using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Immutive.StructuralView;
using Immutive.StructuralView.Formulas;
using static StructuralView.FormulaTests.Assertions;

namespace StructuralView.FormulaTests;

[GenerateStructureSchema("lines")]
internal sealed record Line(decimal UnitPrice, int Quantity);

internal static class Orders
{
    private static readonly Rule Gross = new("gross/v1", "Gross", "JPY");
    private const string Japanese = "ROUND([単価] * [数量] * 1.1, 2)";
    private const string Stable = "ROUND([unit-price] * [quantity] * 1.1, 2)";
    private static readonly CultureInfo Ja = CultureInfo.GetCultureInfo("ja-JP");

    private static StructureSchema<Line> Define(string label = "単価")
        => StructureSchema.Define<Line>("lines", b =>
        {
            b.Scalar("UnitPrice", x => x.UnitPrice, culture => culture.Name == "ja-JP" ? label : "Unit Price");
            b.Scalar("Quantity", x => x.Quantity, culture => culture.Name == "ja-JP" ? "数量" : "Quantity");
        });

    private static FormulaScope<Line, decimal> Prices(StructureSchema<Line> schema)
        => new(schema, inputs =>
        {
            inputs.Allow("unit-price", schema.GetField<decimal>("UnitPrice"));
            inputs.Allow("quantity", schema.GetField<int>("Quantity"));
        });

    internal static string Save()
    {
        var scope = Prices(Define());
        var gross = scope.Bind(Japanese, Gross, scope.Names(Ja));
        Check(gross.StableText == Stable);
        Check(gross.Format(scope.Names(CultureInfo.GetCultureInfo("en-US"))) ==
            "ROUND([Unit Price] * [Quantity] * 1.1, 2)");
        Check(gross.Evaluate(new(123.45m, 2)) == 271.59m);
        Check(gross.Evaluate(new(0.95m, 1)) == 1.05m);
        Check(gross.Evaluate(new(-0.95m, 1)) == -1.05m);
        Check(gross.Contract == scope.Bind("round((([unit-price]))*[quantity]*1.10,2.00)", Gross).Contract);
        Check(gross.Contract != scope.Bind("round([unit-price]*[quantity]*1.11,2)", Gross).Contract);
        Check(gross.Contract != scope.Bind(Stable, Gross with { Unit = "USD" }).Contract);
        var saved = FormulaStore.Save(gross);
        Check(!saved.Contains("単価") && saved.Contains("unit-price"));
        return saved;
    }

    internal static void Restore(string json)
    {
        var inputs = new[] { Prices(Define("価格")), Prices(Line.StructureSchema) };
        foreach (var scope in inputs)
        {
            var restored = FormulaStore.Restore(json, scope, Gross);
            var comparison = restored.Compare(new(-0.95m, 1), new(0.95m, 1));
            Check(comparison.Changes.Single() is { Before.Value: -1.05m, After.Value: 1.05m });
            var display = comparison.ForDisplay(new() { Culture = CultureInfo.InvariantCulture, NumberFormat = "F2" });
            Check(display.After.Values.Single().Text == "1.05");
            Check(display.GetCounterpart(display.After.Values.Single())?.Text == "-1.05");
        }
        Console.WriteLine("PASS 単価 decimal × 数量 int、保存と復元、表示。-1.045 → -1.05、1.045 → 1.05");
    }

    internal static void Verify()
    {
        var saved = Save();
        Restore(saved);
        var scope = Prices(Define("価格"));
        var renamed = scope.Bind(Stable, Gross);
        Reject(Fault.Missing, () => renamed.Evaluate(null!));
        Reject(Fault.Missing, () => scope.Bind("1", Gross).Evaluate(null!));
        Reject(Fault.PrecisionLoss, () => scope.Bind("round(0.49999999999999999999999999999,0)", Gross));
        var verbose = scope.Names(Ja, f => new string('長', 40) + f.MemberId);
        var repeated = scope.Bind(string.Join("+", Enumerable.Repeat("[unit-price]", 24)), Gross);
        var editable = repeated.Format(verbose);
        Check(editable.Contains("@[unit-price]") && scope.Bind(editable, Gross, verbose).Contract == repeated.Contract);
        var tooLong = scope.Bind(string.Join("+", Enumerable.Repeat("[unit-price]", 39)), Gross);
        Reject(Fault.Limit, () => tooLong.Format(verbose));
        Check(renamed.Format(scope.Names(Ja)) == "ROUND([価格] * [数量] * 1.1, 2)");
        Check(scope.Names(Ja).Complete("価").Single().Id == "unit-price");
        Throws<ArgumentException>(() => renamed.Format(Prices(Define()).Names(Ja)));
        Reject(Fault.UnknownField, () => scope.Bind("@[private]", Gross, scope.Names(Ja)));
        var ambiguous = scope.Names(Ja, _ => "同名");
        var error = Reject(Fault.Ambiguous, () => scope.Bind("2 * [同名]", Gross, ambiguous));
        Check(error.Offset == 4 && error.Candidates.Contains("@[unit-price]") && error.Candidates.Contains("@[quantity]"));
        Check(scope.Bind("@[quantity]", Gross, ambiguous).Evaluate(new(1, 4)) == 4m);
        var escaped = scope.Names(Ja, f => f.MemberId == "UnitPrice" ? "単価] (=円)" : "数量");
        Check(scope.Bind(renamed.Format(escaped), Gross, escaped).Contract == renamed.Contract);

        var sources = new List<FormulaScope<Line, decimal>> { scope, Prices(Line.StructureSchema) };
#if !FORMULA_AOT
        sources.Add(Prices(StructureSchema.From<Line>("lines")));
#endif
        foreach (var source in sources)
        foreach (var target in sources)
        {
            var json = FormulaStore.Save(source.Bind(Stable, Gross));
            var restored = FormulaStore.Restore(json, target, Gross);
            Check(restored.Read(new(123.45m, 2)).Values.Single().Value is 271.59m);
        }
        CheckSettings(scope, saved);
        CheckSharing();
    }

    private static void CheckSettings(FormulaScope<Line, decimal> scope, string json)
    {
        string Replace(string property, JsonNode? value)
        {
            var doc = JsonNode.Parse(json)!;
            doc[property] = value;
            return doc.ToJsonString();
        }
        foreach (var version in new[] { 1, 3 })
            Throws<InvalidDataException>(() => FormulaStore.Restore(Replace("Version", version), scope, Gross));
        Throws<InvalidDataException>(() => FormulaStore.Restore(Replace("Formula", "[quantity]"), scope, Gross));
        Throws<InvalidDataException>(() => FormulaStore.Restore(Replace("RuleId", "other"), scope, Gross));
        Throws<InvalidDataException>(() => FormulaStore.Restore(json, scope, Gross with { Unit = "USD" }));
        var changed = Define();
        changed = changed.WithContract(changed.GetField<int>("Quantity"), new(unitId: "boxes"));
        Throws<InvalidDataException>(() => FormulaStore.Restore(json, Prices(changed), Gross));
        Throws<JsonException>(() => FormulaStore.Restore(Replace("Unregistered", true), scope, Gross));
        Throws<JsonException>(() => FormulaStore.Restore(json.Insert(1, "\"Version\":2,"), scope, Gross));
        Throws<JsonException>(() => FormulaStore.Restore(Replace("Formula", null), scope, Gross));
        Reject(Fault.UnknownField, () => FormulaStore.Restore(Replace("Formula", "[private]"), scope, Gross));
        var schema = scope.Bind(Stable, Gross).Schema;
        var other = schema.Select(schema.GetField<int>("Quantity")).SaveSelection();
        Throws<InvalidDataException>(() => FormulaStore.Restore(Replace("Selection", JsonNode.Parse(other)), scope, Gross));
        Throws<ArgumentException>(() => schema.Without(schema.GetField<int>("Quantity")));
    }

    private static void CheckSharing()
    {
        int prices = 0, quantities = 0;
        var lines = StructureSchema.Define<Line>("lines", b =>
        {
            b.Scalar("UnitPrice", x => { Interlocked.Increment(ref prices); return x.UnitPrice; });
            b.Scalar("Quantity", x => { Interlocked.Increment(ref quantities); return x.Quantity; });
        });
        var gross = Prices(lines).Bind(Stable, Gross);
        var second = Prices(gross.Schema).Bind("[unit-price]*[quantity]", new("net/v1", "Net", "JPY"));
        var schema = second.Schema;
        var results = schema.Select(schema.GetField<decimal>("Gross"), schema.GetField<decimal>("Net"),
            schema.GetField<int>("Quantity"));
        var comparison = results.Compare(new(123.45m, 1), new(123.45m, 2));
        Check(prices == 0 && quantities == 0);
        Parallel.For(0, 8, _ => Check(comparison.Changes.Count() == 3));
        Check(comparison.After.Values.Select(v => v.Value).SequenceEqual([271.59m, 246.9m, 2]));
        Check(comparison.ForDisplay(new()).ChangeCount == 3);
        Check(prices == 2 && quantities == 2);
    }
}
