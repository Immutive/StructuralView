using System.Runtime.CompilerServices;
using Immutive.StructuralView;
using OrderExample;

internal static class Quote
{
    internal static void Verify()
    {
        var before = new Order(new(100), [new(7, 100, 1), new(8, 200, 2)]);
        var after = new Order(new(100), [new(8, 250, 2), new(7, 100, 2)]);
        var lines = Order.StructureFields.Lines;
        var source = Order.StructureSchema;
        var price8 = source.Select(lines.ByKey(8).UnitPrice).SaveSelection();
        var subtotal8 = source.Select(lines.ByKey(8).Subtotal).SaveSelection();
        string? tax8 = null;

        foreach (var schema in new[] { source, StructureSchema.From<Order>("orders"), Define() })
        {
            var rows = schema.GetRepeat<Line>("Lines");
            var subtotal = rows.Element.GetField<decimal>("Subtotal");
            var calculated = new List<int>();
            var quote = schema.Transform(rows, line => line.Without(subtotal).Extend(b =>
                b.Scalar("Tax", item => { calculated.Add(item.Id); return item.UnitPrice / 10; })));
            Check(!quote.GetDescendants().Any(f => f.MemberId == "Subtotal"));
            Check(schema.GetDescendants().Any(f => f.MemberId == "Subtotal"));
            Check(!schema.GetDescendants().Any(f => f.MemberId == "Tax"));
            var updated = quote.GetRepeat(rows);
            var tax = updated.Element.GetField<decimal>("Tax");
            var saved = quote.Select(updated.ByKey(8).Get(tax)).SaveSelection();
            tax8 ??= saved;
            Check(saved == tax8);
            try
            {
                quote.RestoreSelection(subtotal8);
                throw new InvalidOperationException("除外した小計の選択が復元されました。");
            }
            catch (ArgumentException) { }
            Check(quote.RestoreSelection(price8).Read(after).Values.Single().Value is 250m);
            Check(calculated.Count == 0);
            var result = quote.RestoreSelection(tax8).Compare(before, after);
            Check(result.Changes.Single() is { Before.Value: 20m, After.Value: 25m });
            Check(result.After.Values.Single().Value is 25m && calculated.SequenceEqual([8, 8]));

            var comparison = quote.Compare(before, after);
            var changes = comparison.Changes.ToArray();
            Check(changes.Length == 4);
            Check(changes.Single(c => c.Path is [_, { Key: 8 }, { MemberId: "UnitPrice" }])
                is { Before.Value: 200m, After.Value: 250m });
            Check(changes.Single(c => c.Path is [_, { Key: 8 }, { MemberId: "Tax" }])
                is { Before.Value: 20m, After.Value: 25m });
            Check(changes.Single(c => c.Path is [_, { Key: 7 }, { MemberId: "Quantity" }])
                is { Before.Value: 1, After.Value: 2 });
            var order = changes.Single(c => c.Kind == StructureChangeKind.Reordered);
            Check(order.BeforeOrder is [7, 8] && order.AfterOrder is [8, 7]);
            var customer = new StructureStyle { UICulture = new("ja-JP") }
                .WithMember<Line>("Quantity", new() { Hidden = true });
            Check(comparison.RenderMarkdown(customer).Contains("非表示の差分は1件"));
            var screen = comparison.ForDisplay(customer);
            Check(screen is { ChangeCount: 4, HiddenChangeCount: 1 });
            Check(!screen.After.Values.Any(n => n.GetSourcePath() is [_, _, { MemberId: "Quantity" }]));
            var changedTax = screen.After.Values.Single(n => n.GetSourcePath() is [_, { Key: 8 }, { MemberId: "Tax" }]);
            Check(changedTax.ChangeKind == StructureChangeKind.Modified);
            Check(screen.GetCounterpart(changedTax)?.GetSourcePath().Equals(changedTax.GetSourcePath()) == true);
            Check(comparison.Changes.SequenceEqual(changes) && calculated.Count == 6);
        }
    }

    private static StructureSchema<Order> Define()
    {
        var line = StructureSchema.Define<Line>("line", b =>
        {
            b.Scalar("Id", x => x.Id);
            b.Scalar("UnitPrice", x => x.UnitPrice);
            b.Scalar("Quantity", x => x.Quantity);
            b.Scalar("Subtotal", x => x.Subtotal);
        });
        var shipping = StructureSchema.Define<ShippingOptions>("shipping", b => b.Scalar("Cost", x => x.Cost));
        return StructureSchema.Define<Order>("orders", b =>
        {
            b.Group("Shipping", x => x.Shipping, shipping);
            b.Repeat("Lines", x => x.Lines, x => x.Id, line);
        });
    }

    private static void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? expression = null)
    {
        if (!ok) throw new InvalidOperationException($"見積書の検証に失敗しました。{expression}");
    }
}
