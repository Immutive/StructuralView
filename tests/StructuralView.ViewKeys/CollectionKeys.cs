using System.Runtime.CompilerServices;
using Immutive.StructuralView;

namespace OrderFlow;

internal sealed record Stock(Dictionary<string, decimal?> Prices, HashSet<string> Codes);

internal static class CollectionKeys
{
    internal static void Run(StructureSchema<Stock> schema)
    {
        var before = new Stock(new() { ["A"] = 10m, ["B"] = 20m }, ["A", "B"]);
        var reversed = new Stock(new() { ["B"] = 20m, ["A"] = 10m }, ["B", "A"]);
        Check(!schema.Compare(before, reversed).Changes.Any());

        var after = new Stock(new() { ["C"] = null, ["B"] = 25m }, ["C", "B", "B"]);
        var changes = schema.Compare(before, after).Changes.ToArray();
        Check(changes.Length == 5);
        var price = changes.Single(c => c.Kind == StructureChangeKind.Modified);
        Check(price.Path is [{ MemberId: "Prices" }, { Key: "B" }]);
        Check(price.Before!.Value is 20m && price.After!.Value is 25m);
        foreach (string member in new[] { "Prices", "Codes" })
        {
            var removed = changes.Single(c => c.Path[0].MemberId == member && c.Kind == StructureChangeKind.Removed);
            var added = changes.Single(c => c.Path[0].MemberId == member && c.Kind == StructureChangeKind.Added);
            Check(removed.Path[^1].Key is "A" && added.Path[^1].Key is "C");
        }

        var prices = schema.GetRepeat<decimal?>("Prices");
        var codes = schema.GetRepeat<string>("Codes");
        StructureSelection<Stock> Price(string code) => prices.ByKey(code).Get(prices.Element.GetField<decimal?>());
        StructureSelection<Stock> Code(string code) => codes.ByKey(code).Get(codes.Element.GetField<string>());
        var selected = schema.Select(Price("C"), Code("C"), Price("A"), Code("A"));
        var restored = schema.RestoreSelection(selected.SaveSelection());
        var comparison = restored.Compare(before, after);
        Check(comparison.Changes.Count() == 4);
        Check(comparison.After.Values.ToArray() is
            [{ Status: StructureValueStatus.Present, Value: null }, { Value: "C" },
             { Status: StructureValueStatus.Missing }, { Status: StructureValueStatus.Missing }]);

        // 照合には各コレクションの比較器を使い、実際のキーは左右の経路に残す。
        var ignoreCase = StringComparer.OrdinalIgnoreCase;
        var upper = new Stock(new(ignoreCase) { ["A"] = 10m }, new(ignoreCase) { "A", "a" });
        var lower = new Stock(new(ignoreCase) { ["a"] = 10m }, new(ignoreCase) { "A" });
        Check(!schema.Compare(upper, lower).Changes.Any());
        var changed = new Stock(new(ignoreCase) { ["a"] = 11m }, new(ignoreCase) { "A" });
        var change = schema.Select(Price("A")).Compare(upper, changed).Changes.Single();
        Check(change.Kind == StructureChangeKind.Modified);
        Check(change.Before is { Path: [_, { Key: "A" }], Value: 10m });
        Check(change.After is { Path: [_, { Key: "a" }], Value: 11m });

        var trim = new TrimComparer();
        var padded = new Stock(new(trim) { [" A "] = 10m }, new(trim) { " A " });
        var lookup = schema.Select(Price("A"), Code("A"));
        Check(lookup.Read(padded).Values.ToArray() is [{ Value: 10m }, { Value: " A " }]);

        // 大文字と小文字を区別する場合、コードの変更は削除と追加になる。
        var exact = new Stock(new(StringComparer.Ordinal) { ["A"] = 10m }, new(StringComparer.Ordinal) { "A" });
        var other = new Stock(new(StringComparer.Ordinal) { ["a"] = 10m }, new(StringComparer.Ordinal) { "a" });
        var renamed = schema.Compare(exact, other).Changes.ToArray();
        Check(renamed.Length == 4 && renamed.Count(c => c.Kind == StructureChangeKind.Removed) == 2);
        Check(renamed.Count(c => c.Kind == StructureChangeKind.Added) == 2);

        // 同じ内容でも照合規則が変われば、コレクション自体に変更がある。
        var policies = lookup.Compare(exact, upper).Changes.ToArray();
        Check(policies.Select(c => c.Path.Single().MemberId).Order().SequenceEqual(["Codes", "Prices"]));
        Check(policies.All(c => c is { Kind: StructureChangeKind.Modified,
            Before.Kind: StructureNodeKind.Group, After.Kind: StructureNodeKind.Group }));
    }

    internal static void CheckSelectedPrice()
    {
        var schema = StructureSchema.From<Products>("products");
        var rows = schema.GetRepeat<Product>("Items");
        var price = rows.Element.GetField<decimal>("Price");
        var selected = schema.Select(rows.ByKey("A").Get(price));
        var before = new Products(new() { ["A"] = new(10m), ["B"] = new(20m) });
        var after = new Products(new() { ["B"] = new(30m), ["A"] = new(15m) });
        var result = schema.RestoreSelection(selected.SaveSelection()).Compare(before, after);
        Check(result.Changes.Single().After!.Value is 15m);
        _ = result.RenderMarkdown();
        _ = result.RenderHtml();
        foreach (var stock in new[] { before, after })
            Check(stock.Items["A"].Reads == 1 && stock.Items["B"].Reads == 0);
    }

    private sealed record Products(Dictionary<string, Product> Items);
    private sealed class Product(decimal price)
    {
        internal int Reads;
        public decimal Price { get { Reads++; return price; } }
    }

    private sealed class TrimComparer : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y) => x?.Trim() == y?.Trim();
        public int GetHashCode(string value) => StringComparer.Ordinal.GetHashCode(value.Trim());
    }

    private static void Check(bool condition, [CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        if (!condition) throw new InvalidOperationException(expression);
    }
}
