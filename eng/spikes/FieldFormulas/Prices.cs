using Immutive.StructuralView;
using System.Globalization;
using static Program;

sealed record Line(decimal UnitPrice, decimal Quantity);
sealed record Order(Line[] Lines);
sealed record Quote(Line Billing, Line Shipping);
sealed record Optional(decimal? Price);

static class Prices
{
    private static readonly Rule Total = new("gross/v1", "gross", "JPY");
    private static readonly CultureInfo Japanese = CultureInfo.GetCultureInfo("ja-JP");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    private static StructureSchema<Line> Define(string label = "単価") => StructureSchema.Define<Line>("lines", b =>
    {
        b.Scalar("unit-price", x => x.UnitPrice, culture => culture.Name == "ja-JP" ? label : "Unit Price");
        b.Scalar("quantity", x => x.Quantity, culture => culture.Name == "ja-JP" ? "数量" : "Quantity");
    });

    private static FormulaScope<Line, decimal> Scope(string label = "単価")
        => new(Define(label), new("unit-price", ["unit-price"]), new("quantity", ["quantity"]));

    internal static void Verify()
    {
        var scope = Scope();
        var ja = scope.Names(Japanese);
        const string input = "ROUND([単価] * [数量] * 1.1, 2)";
        var gross = scope.Bind(input, Total, ja, Evaluation.Shared);
        Check(gross.StableText == "ROUND([unit-price] * [quantity] * 1.1, 2)");
        Check(gross.Format(scope.Names(English)) == "ROUND([Unit Price] * [Quantity] * 1.1, 2)");
        Check(gross.Evaluate(new(123.45m, 2)) == 271.59m);
        Check(scope.Bind("@[unit-price]", Total, ja).Evaluate(new(12m, 2)) == 12m);
        Check(scope.Bind("ROUND([unit-price]*[quantity]*1.10, 2.00)", Total).Contract == gross.Contract);
        Check(ja.Complete("単").Single().Id == "unit-price");
        Check(!ja.Complete("備考").Any());
        var unknown = Reject(Fault.UnknownField, () => scope.Bind("ROUND([単] * 2, 0)", Total, ja));
        Check(unknown.Offset == 6);
        Reject(Fault.UnknownField, () => scope.Bind("[unit-price]", Total, ja));
        var renamed = Scope("価格");
        RejectInvalid(() => renamed.Bind(input, Total, ja));
        RejectInvalid(() => new FormulaScope<Line, double>(Define(), new Allowed("unit-price", ["unit-price"])));
        RejectInvalid(() => new FormulaScope<Line, decimal>(Define(), new("price", ["unit-price"]),
            new("also-price", ["unit-price"])));
        var saved = FormulaStore.Save(gross);
        Check(!saved.Contains("単価"));
        foreach (var mode in new[] { Evaluation.SeparateRead, Evaluation.Shared })
            Check(FormulaStore.Restore(saved, renamed, Total, mode).Read(new(123.45m, 2)).Values.Single().Value is 271.59m);
        Check(renamed.Bind(gross.StableText, Total).Format(renamed.Names(Japanese)) == "ROUND([価格] * [数量] * 1.1, 2)");

        var lines = StructureSchema.Define<Order>("orders", b => b.Repeat("lines", o => o.Lines, gross.Schema));
        var selected = lines.Select(lines.GetRepeat<Line>("lines").ByIndex(1).Get(gross.Schema.GetField<decimal>("gross")));
        Check(selected.Read(new([new(500, 1), new(10, 2)])).Values.Single().Value is 22m);
        Reject(Fault.UnknownField, () => scope.Bind("[lines/0/unit-price]", Total));
        var optional = StructureSchema.Define<Optional>("optional", b => b.Scalar("price", x => x.Price));
        var nullable = new FormulaScope<Optional, decimal>(optional, new Allowed("price", ["price"], true));
        var price = nullable.Bind("1+[price]", Total);
        Check(Reject(Fault.Missing, () => price.Evaluate(new(null))).Offset == 2);
        Check(price.Evaluate(new(0)) == 1);
        Ambiguity();
        Console.WriteLine($"{input} → {gross.StableText} → {gross.Format(scope.Names(English))}");
    }

    private static void RejectInvalid(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new Exception("Invalid binding accepted.");
    }

    private static void Ambiguity()
    {
        var schema = StructureSchema.Define<Quote>("quotes", b =>
        {
            b.Group("billing", q => q.Billing, Define(), _ => "請求");
            b.Group("shipping", q => q.Shipping, Define(), _ => "出荷");
        });
        var scope = new FormulaScope<Quote, decimal>(schema, new("bill", ["billing", "unit-price"]),
            new("ship", ["shipping", "unit-price"]));
        var names = scope.Names(Japanese);
        var error = Reject(Fault.Ambiguous, () => scope.Bind("2 * [単価]", Total, names));
        Check(error.Offset == 4 && error.Candidates.Order().SequenceEqual(new[] { "[出荷 / 単価]", "[請求 / 単価]" }.Order()));
        var input = new Quote(new(123, 3), new(456, 1));
        Check(scope.Bind("[請求 / 単価]", Total, names).Evaluate(input) == 123);
        Check(scope.Bind("[出荷 / 単価]", Total, names).Evaluate(input) == 456);
        var same = scope.Names(Japanese, field => field.Kind == StructureFieldKind.Group ? "同一" : "金額");
        var duplicate = Reject(Fault.Ambiguous, () => scope.Bind("[同一 / 金額]", Total, same));
        Check(duplicate.Candidates.Contains("@[bill]") && duplicate.Candidates.Contains("@[ship]"));

        const string special = " 単価] (円, [税 / 送料) ";
        var custom = Scope(special);
        var label = custom.Names(Japanese);
        var text = custom.Bind("[unit-price]", Total).Format(label);
        Check(text == "[ 単価]] (円, [税 / 送料) ]");
        Check(custom.Bind(text, Total, label).Evaluate(input.Billing) == 123m);
    }
}
