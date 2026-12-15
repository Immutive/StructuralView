using System.Runtime.CompilerServices;
using Immutive.StructuralView;

namespace OrderFlow;

[GenerateStructureSchema("stock")]
internal sealed record Stock(Dictionary<string, decimal?> Prices, HashSet<string> Codes);

[GenerateStructureSchema("products")]
internal sealed record Products(Dictionary<string, Product> Items, IReadOnlyList<Product> Offers);

internal sealed class Product(int number, decimal price)
{
    [StructureSchemaKey] public int Number => number;
    internal int Reads;
    public decimal Price { get { Reads++; return price; } }
}

internal static class CollectionKeys
{
    internal static void Run()
    {
        var manual = StructureSchema.Define<Stock>("stock", b =>
        {
            b.DictionaryValues<Dictionary<string, decimal?>, string, decimal?>("Prices", s => s.Prices);
            b.SetValues<HashSet<string>, string>("Codes", s => s.Codes);
        });
        var fields = Stock.StructureFields;
        var saved = Stock.StructureSchema.Select(fields.Prices.ByKey("C"), fields.Codes.ByKey("C"),
            fields.Prices.ByKey("A"), fields.Codes.ByKey("A")).SaveSelection();
        foreach (var schema in new[] { Stock.StructureSchema, manual, StructureSchema.From<Stock>("stock") })
            CheckStock(schema, saved);

        var product = StructureSchema.Define<Product>("product", b =>
        {
            b.Scalar("Number", p => p.Number);
            b.Scalar("Price", p => p.Price);
        });
        var products = StructureSchema.Define<Products>("products", b =>
        {
            b.Dictionary<Dictionary<string, Product>, string, Product>("Items", p => p.Items, product);
            b.Repeat("Offers", p => p.Offers, p => p.Number, product);
        });
        var items = Products.StructureFields.Items;
        var price = Products.StructureSchema.Select(items.ByKey("A").Get(items.Price)).SaveSelection();
        Check(Products.StructureSchema.Select(items.ByKey("A").Price).SaveSelection() == price);
        foreach (var schema in new[] { Products.StructureSchema, products, StructureSchema.From<Products>("products") })
            CheckSelectedPrice(schema, price);
    }

    private static void CheckStock(StructureSchema<Stock> schema, string saved)
    {
        var map = schema.GetFields().Single(f => f.MemberId == "Prices");
        var set = schema.GetFields().Single(f => f.MemberId == "Codes");
        Check(map.Repetition == StructureRepeatKind.Map && map.KeyType == typeof(string) && map.ElementType == typeof(decimal?));
        Check(set.Repetition == StructureRepeatKind.Set && set.KeyType == typeof(string) && set.ElementType == typeof(string));
        var before = new Stock(new() { ["A"] = 10m, ["B"] = 20m }, ["A", "B"]);
        var reversed = new Stock(new() { ["B"] = 20m, ["A"] = 10m }, ["B", "A"]);
        Check(!schema.Compare(before, reversed).Changes.Any());

        var after = new Stock(new() { ["C"] = null, ["B"] = 25m }, ["C", "B", "B"]);
        var changes = schema.Compare(before, after).Changes.ToArray();
        Check(changes.Length == 5);
        // 同じ入力に対する差分の順序も三つの定義で一致する。
        var generated = Stock.StructureSchema.Compare(before, after).Changes;
        Check(changes.Select(c => (c.Kind, c.Path)).SequenceEqual(generated.Select(c => (c.Kind, c.Path))));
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
        Reject(() => prices.ByIndex(0));
        Reject(() => codes.ByKey(1));
        StructureSelection<Stock> Price(string code) => prices.ByKey(code).Get(prices.Element.GetField<decimal?>());
        StructureSelection<Stock> Code(string code) => codes.ByKey(code).Get(codes.Element.GetField<string>());
        var selected = schema.Select(Price("C"), Code("C"), Price("A"), Code("A"));
        Check(selected.SaveSelection() == saved);
        var restored = schema.RestoreSelection(saved);
        var comparison = restored.Compare(before, after);
        Check(comparison.Changes.Count() == 4);
        Check(comparison.After.Values.ToArray() is
            [{ Status: StructureValueStatus.Present, Value: null }, { Value: "C" },
             { Status: StructureValueStatus.Missing }, { Status: StructureValueStatus.Missing }]);
        var amount = prices.Element.GetField<decimal?>();
        var code = codes.Element.GetField<string>();
        var filtered = schema.Select(prices.Where(amount, value => value >= 25m).Get(amount),
            codes.WhereDisplayValue(code, new(), value => value == "C").Get(code));
        Check(filtered.Read(after).Values.ToArray() is [{ Value: 25m }, { Value: "C" }]);

        // 照合には各コレクションの比較器を使い、実際のキーは左右の経路に残す。
        var ignoreCase = StringComparer.OrdinalIgnoreCase;
        var upper = new Stock(new(ignoreCase) { ["A"] = 10m }, new(ignoreCase) { "A", "a" });
        var lower = new Stock(new(ignoreCase) { ["a"] = 10m }, new(ignoreCase) { "A" });
        Check(!schema.Compare(upper, lower).Changes.Any());
        // 集合ではキー自身も値。対応する要素の表記差を変更 1 件として残す。
        var renamedCode = lower with { Codes = new(ignoreCase) { "a" } };
        var spelling = schema.Compare(upper, renamedCode).Changes.Single();
        Check(spelling.Kind == StructureChangeKind.Modified);
        Check(spelling.Before is { Path: [{ MemberId: "Codes" }, { Key: "A" }], Value: "A" });
        Check(spelling.After is { Path: [{ MemberId: "Codes" }, { Key: "a" }], Value: "a" });
        var changed = new Stock(new(ignoreCase) { ["a"] = 11m }, new(ignoreCase) { "A" });
        var change = schema.Select(Price("A")).Compare(upper, changed).Changes.Single();
        Check(change.Kind == StructureChangeKind.Modified);
        Check(change.Before is { Path: [_, { Key: "A" }], Value: 10m });
        Check(change.After is { Path: [_, { Key: "a" }], Value: 11m });

        var trim = new TrimComparer();
        var padded = new Stock(new(trim) { [" A "] = 10m }, new(trim) { " A " });
        var lookup = schema.Select(Price("A"), Code("A"));
        Check(lookup.Read(padded).Values.ToArray() is [{ Value: 10m }, { Value: " A " }]);
        var derived = new Stock(new Prices { ["A"] = 10m }, new Codes { "A" });
        Check(lookup.Read(derived).Values.ToArray() is [{ Value: 10m }, { Value: "A" }]);
        Check(lookup.Compare(upper, renamedCode).Changes.Single().After!.Value is "a");
        Stock Copy(IEqualityComparer<string> comparer) => new(new(comparer) { [" A "] = 10m }, new(comparer) { " A " });
        Check(!lookup.Compare(padded, Copy(trim)).Changes.Any());

        // 大文字と小文字を区別する場合、コードの変更は削除と追加になる。
        var exact = new Stock(new(StringComparer.Ordinal) { ["A"] = 10m }, new(StringComparer.Ordinal) { "A" });
        var other = new Stock(new(StringComparer.Ordinal) { ["a"] = 10m }, new(StringComparer.Ordinal) { "a" });
        var renamed = schema.Compare(exact, other).Changes.ToArray();
        Check(renamed.Length == 4 && renamed.Count(c => c.Kind == StructureChangeKind.Removed) == 2);
        Check(renamed.Count(c => c.Kind == StructureChangeKind.Added) == 2);

        // 同じ内容でも照合規則が変われば、コレクション自体に変更がある。
        foreach (var comparisonWithNewPolicy in new[] { lookup.Compare(exact, upper), lookup.Compare(padded, Copy(new TrimComparer())) })
        {
            var policies = comparisonWithNewPolicy.Changes.ToArray();
            Check(policies.Select(c => c.Path.Single().MemberId).Order().SequenceEqual(["Codes", "Prices"]));
            Check(policies.All(c => c is { Kind: StructureChangeKind.Modified,
                Before.Kind: StructureNodeKind.Group, After.Kind: StructureNodeKind.Group }));
        }
    }

    private static void CheckSelectedPrice(StructureSchema<Products> schema, string saved)
    {
        var rows = schema.GetRepeat<Product>("Items");
        var price = rows.Element.GetField<decimal>("Price");
        Check(schema.Select(rows.ByKey("A").Get(price)).SaveSelection() == saved);
        Reject(() => rows.ByKey(1));
        Reject(() => schema.WithKey(rows, p => p.Number));
        // 同じ商品型を両方に置く。辞書のキーは文字列で、一覧にだけ商品番号のキーを使う。
        var before = new Products(new(StringComparer.OrdinalIgnoreCase)
            { ["A"] = new(1, 10m), ["B"] = new(1, 20m) }, [new(7, 30m)]);
        var after = new Products(new(StringComparer.OrdinalIgnoreCase)
            { ["B"] = new(1, 30m), ["a"] = new(1, 15m) }, [new(7, 40m)]);
        var result = schema.RestoreSelection(saved).Compare(before, after);
        var change = result.Changes.Single();
        Check(change.Kind == StructureChangeKind.Modified);
        Check(change.Before is { Path: [{ MemberId: "Items" }, { Key: "A" }, { MemberId: "Price" }], Value: 10m });
        Check(change.After is { Path: [{ MemberId: "Items" }, { Key: "a" }, { MemberId: "Price" }], Value: 15m });
        _ = result.RenderMarkdown();
        _ = result.RenderHtml();
        foreach (var stock in new[] { before, after })
            Check(stock.Items["A"].Reads == 1 && stock.Items["B"].Reads == 0 && stock.Offers[0].Reads == 0);

        var filtered = schema.Select(rows.Where(price, amount => amount < 12m).Get(price));
        Check(filtered.Compare(before, after).Changes.Single().After!.Value is 15m);
        Check(schema.Select(rows.All().Get(price)).Read(after).Values.Count() == 2);
        var extended = schema.Extend(rows, "tax", b => b.Scalar("Tax", p => p.Price / 10m));
        var updated = extended.GetRepeat(rows);
        var tax = updated.Element.GetField<decimal>("Tax");
        var savedTax = extended.Select(updated.ByKey("A").Get(tax)).SaveSelection();
        Check(extended.RestoreSelection(savedTax).Read(after).Values.Single().Value is 1.5m);

        // 辞書側の単価だけを外しても、同じ型の一覧と元定義には単価が残る。
        var revised = schema.Transform(rows, item => item.Without(price));
        Reject(() => revised.RestoreSelection(saved));
        var offers = Products.StructureFields.Offers;
        var offer = Products.StructureSchema.Select(offers.ByKey(7).Price).SaveSelection();
        Check(revised.RestoreSelection(offer).Read(after).Values.Single().Value is 40m);
        Check(schema.RestoreSelection(saved).Read(after).Values.Single().Value is 15m);
        var number = rows.Element.GetField<int>("Number");
        Check(revised.Select(rows.ByKey("A").Get(number)).Read(after).Values.Single().Value is 1);
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Expected ArgumentException.");
    }

    // バッファの事前確保のために派生型の Count を実行しない。
    private sealed class Prices : Dictionary<string, decimal?>, ICollection<KeyValuePair<string, decimal?>>
    {
        int ICollection<KeyValuePair<string, decimal?>>.Count => throw new InvalidOperationException("Prices.Count");
    }

    private sealed class Codes : HashSet<string>, ICollection<string>
    {
        int ICollection<string>.Count => throw new InvalidOperationException("Codes.Count");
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
