using Immutive.StructuralView;

namespace OrderExample;

// Prices holds list prices, Products holds sale prices and stock, and Codes determines eligibility for shipping.
// Prices は定価表、Products は販売価格と在庫数、Codes は出荷対象の商品コード。
[GenerateStructureSchema("stock")]
internal sealed record Stock(
    Dictionary<string, decimal> Prices,
    Dictionary<string, Product> Products,
    HashSet<string> Codes);

internal sealed record Product(decimal Price, int Quantity);

internal static class StockExample
{
    internal static void Check(StructureSchema<Stock> schema)
    {
        var fields = Stock.StructureFields;
        var selected = Stock.StructureSchema.Select(
            fields.Prices.ByKey("A"),
            fields.Products.ByKey("A").Price,
            fields.Codes.All());
        Compare(schema.RestoreSelection(selected.SaveSelection()));
    }

    internal static void CheckManual()
    {
        var product = StructureSchema.Define<Product>("product", b =>
        {
            b.Scalar("Price", x => x.Price);
            b.Scalar("Quantity", x => x.Quantity);
        });
        var manual = StructureSchema.Define("stock", (StructureBuilder<Stock> b) =>
        {
            var prices = b.DictionaryValues<Dictionary<string, decimal>, string, decimal>("Prices", x => x.Prices);
            var products = b.Dictionary<Dictionary<string, Product>, string, Product>("Products", x => x.Products, product);
            var codes = b.SetValues<HashSet<string>, string>("Codes", x => x.Codes);
            return (prices, products, codes);
        }, out var fields);
        var (prices, products, codes) = fields;

        // Matching IDs and key policies let either schema restore the other’s selection.
        // 生成した定義から手書きの定義へ、逆方向にも同じ選択を引き継げる。
        Check(manual);
        var selected = manual.Select(
            prices.ByKey("A").Get(prices.Element.GetField<decimal>()),
            products.ByKey("A").Get(product.GetField<decimal>("Price")),
            codes.All().Get(codes.Element.GetField<string>()));
        Compare(Stock.StructureSchema.RestoreSelection(selected.SaveSelection()));
    }

    private static void Compare(StructureSchema<Stock> selected)
    {
        var sameCode = StringComparer.OrdinalIgnoreCase;
        var before = new Stock(new(sameCode) { ["A"] = 100m },
            new(sameCode) { ["A"] = new(90m, 10) }, new(sameCode) { "A" });
        var after = new Stock(new(sameCode) { ["a"] = 100m },
            new(sameCode) { ["a"] = new(80m, 9) }, new(sameCode) { "a" });

        var result = selected.Compare(before, after);
        var changes = result.Changes.ToArray();
        if (!result.After.Values.Select(v => v.Value).SequenceEqual([100m, 80m, "a"]) ||
            changes.Length != 2 || !changes.All(c => c.Kind == StructureChangeKind.Modified) ||
            !changes.Any(c => c is { Before.Value: 90m, After.Value: 80m }) ||
            !changes.Any(c => c is { Before.Value: "A", After.Value: "a" }))
            throw new InvalidOperationException("販売価格と出荷コードの表記が変わる想定です。");

        var previous = selected.Read(before);
        var current = selected.Read(after);
        var compared = selected.CompareTrees(previous, current);
        if (!compared.Changes.Select(c => (c.Kind, c.Path)).SequenceEqual(changes.Select(c => (c.Kind, c.Path))))
            throw new InvalidOperationException("在庫を先に読み取っても同じ変更を検出する想定です。");
        foreach (var value in previous.Values)
        {
            if (!current.TryGetNode(value.Path, out var found) || found.Path[1].Key is not "a")
                throw new InvalidOperationException("辞書と集合のどちらも商品コードの大文字と小文字を同一視します。");
        }
    }
}
