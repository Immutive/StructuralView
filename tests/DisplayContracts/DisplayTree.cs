using System.Globalization;
using System.Runtime.CompilerServices;
using Immutive.StructuralView;
using OrderExample;

internal static class DisplayTree
{
    private static readonly CultureInfo Japanese = CultureInfo.GetCultureInfo("ja-JP");
    private static readonly StructureStyle Style = new()
    {
        UICulture = Japanese, Culture = Japanese, NumberFormat = "N0", PathSeparator = "・"
    };

    internal static void Verify()
    {
        Check(default(StructureDisplayTree).Root is null && !default(StructureDisplayTree).Values.Any());
        foreach (var schema in new[] { Order.StructureSchema, StructureSchema.From<Order>("orders") })
        {
            CheckOrder(schema);
            CheckMatching(schema);
        }
        CheckReuse();
    }

    private static void CheckOrder(StructureSchema<Order> schema)
    {
        var before = new Order(new(1200m), [new(7, 100m, 1), new(8, 25.1m, 1)]);
        var after = new Order(new(1500.5m), [new(8, 25.4m, 1), new(7, 50m, 2)]);
        var order = schema.Read(after);
        var hidden = Style with { HiddenPaths = [StructurePath.Root] };
        var empty = order.ForDisplay(hidden);
        Check(empty.Root is null && !empty.Values.Any());
        var rootOnly = order.ForDisplay(Style with
        {
            HiddenPaths = order.Root.Children.Select(n => n.Path).ToArray(),
            Labels = new() { Root = "注文" }
        });
        Check(rootOnly.Root is { Name: "注文", Children.Count: 0 } && !rootOnly.Values.Any());

        var customer = Style.WithMember<Order>("Shipping", new() { Hidden = true })
            .WithMember<Order>("Lines", new StructureItemStyle().WithKeyFormat<int>((id, _) => $"明細 {id}"))
            .WithMember<Line>("Id", new() { Hidden = true })
            .WithMember<Line>("Quantity", new() { Hidden = true })
            .WithMember<Line>("Subtotal", new() { Hidden = true });
        var comparison = schema.Compare(before, after);
        var screen = comparison.ForDisplay(customer);
        var items = screen.After.Root!.Children.Select(ToItem).ToArray();
        Check(items is [{ Name: "明細", Children: [{ Name: "明細 8" }, { Name: "明細 7" }] }]);
        var prices = screen.After.Values.ToArray();
        Check(prices is [{ DisplayPath: "明細・明細 8・単価", Text: "25" }, { Text: "50" }]);
        Check(prices[0].Status.Contains("表示値一致") && prices[0].ChangeKind == StructureChangeKind.Modified);
        Check(screen.GetCounterpart(prices[0]) == screen.Before.Values.Last());
        Check(screen.After.Root!.Children.Single().ChangeKind == StructureChangeKind.Reordered);
        Check(screen.ChangeCount == comparison.Changes.Count() && screen.HiddenChangeCount == 3);
        Check(screen.GetCounterpart(order.ForDisplay(customer).Values.First()) is null);

        // 表示用の丸めや翻訳にかかわらず、別システムに渡す金額は元の decimal。
        var exported = comparison.After.Values
            .Where(v => v.Path is [{ MemberId: "Lines" }, { Key: int }, { MemberId: "UnitPrice" }])
            .Select(v => new Price((int)v.Path[1].Key!, (decimal)v.Value!)).ToArray();
        Check(exported is [{ Id: 8, Amount: 25.4m }, { Id: 7, Amount: 50m }]);

        var staff = Style.WithMember<Order>("Shipping", new() { Flatten = true, FlattenSeparator = " - " });
        var office = comparison.ForDisplay(staff);
        var fee = office.After.Root!.Children.Single(n => n.GetSourcePath() is
            [{ MemberId: "Shipping" }, { MemberId: "Cost" }]);
        Check(fee.Name == "配送 - 送料" && fee.Text == "1,500.50" && office.GetCounterpart(fee)?.Text == "1,200.00");
        Check(office.HiddenChangeCount == 0);
        var invisible = comparison.ForDisplay(hidden);
        Check(invisible is { Before.Root: null, After.Root: null } && invisible.HiddenChangeCount == screen.ChangeCount);

        // 明細 8 を隠すと、残る明細 7 だけからは並べ替えを確認できない。
        var reversed = before with { Lines = before.Lines.Reverse().ToArray() };
        var reordered = schema.Compare(before, reversed);
        var line8 = reordered.Before.Root.Children.Single(n => n.Path is [{ MemberId: "Lines" }])
            .Children.Single(n => n.Path is [_, { Key: 8 }]).Path;
        var oneLine = reordered.ForDisplay(Style with { HiddenPaths = [line8], DifferencesOnly = false });
        Check(oneLine is { ChangeCount: 1, HiddenChangeCount: 1, PartiallyVisibleChangeCount: 0 });
        var visibleLines = oneLine.After.Root!.Children.Single(n => n.GetSourcePath() is [{ MemberId: "Lines" }]);
        Check(visibleLines.ChangeKind == StructureChangeKind.Reordered);
        Check(visibleLines.Children.Single().GetSourcePath() is [_, { Key: 7 }]);

        // 変更を一部だけ表示しても追加と削除は元の明細単位で数える。
        var hidePrice = Style.WithMember<Line>("UnitPrice", new() { Hidden = true });
        var reduced = after with { Lines = [after.Lines[1]] };
        foreach (var result in new[] { schema.Compare(after, reduced), schema.Compare(reduced, after) })
        {
            var partial = result.ForDisplay(hidePrice);
            Check(partial is { ChangeCount: 1, PartiallyVisibleChangeCount: 1, HiddenChangeCount: 0 });
            Check(result.RenderMarkdown(hidePrice).Contains("一部表示の差分は1件"));
            Check(result.RenderHtml(hidePrice).Contains("一部表示の差分は1件"));
        }
    }

    // キー 1, 2, 3 の重複のない全ての部分順列を左右で組み合わせる。
    // 全行同じ表示名を付け、並びや表示名に依存する誤った照合を検出する。
    private static void CheckMatching(StructureSchema<Order> schema)
    {
        var style = (Style with { DifferencesOnly = false })
            .WithMember<Order>("Lines", new StructureItemStyle().WithKeyFormat<int>((_, _) => "商品"));
        var orders = Permute([1, 2, 3]).Select(ids =>
            new Order(new(0), ids.Select(i => new Line(i, 10 * i, 1)).ToArray())).ToArray();
        Check(orders.Length == 16);
        foreach (var before in orders)
        foreach (var after in orders)
        {
            var comparison = schema.Compare(before, after);
            var screen = comparison.ForDisplay(style);
            Check(screen.ChangeCount == comparison.Changes.Count());
            VerifySide(screen.Before, before, after, StructureChangeKind.Removed);
            VerifySide(screen.After, after, before, StructureChangeKind.Added);

            void VerifySide(StructureDisplayTree tree, Order order, Order other, StructureChangeKind unpaired)
            {
                var lines = tree.Root!.Children.Single(n => n.Name == "明細").Children;
                Check(lines.Count == order.Lines.Count);
                for (int i = 0; i < lines.Count; i++)
                {
                    var line = lines[i];
                    var expected = order.Lines[i];
                    Check(line.Name == "商品" && Equals(line.GetSourcePath()[1].Key, expected.Id));
                    var price = line.Children.Single(n => n.Name == "単価");
                    Check(price.Text == expected.UnitPrice.ToString("N0", Japanese));
                    var match = screen.GetCounterpart(line);
                    var opposite = screen.GetCounterpart(price);
                    if (other.Lines.Any(l => l.Id == expected.Id))
                    {
                        Check(match is not null && screen.GetCounterpart(match) == line);
                        Check(opposite is not null && opposite.GetSourcePath().Equals(price.GetSourcePath()));
                    }
                    else
                    {
                        Check(match is null && opposite is null && line.ChangeKind == unpaired);
                        Check(line.Status == (unpaired == StructureChangeKind.Added ? "追加" : "削除"));
                    }
                }
            }
        }

        static IEnumerable<int[]> Permute(int[] ids)
        {
            yield return [];
            foreach (var id in ids)
            foreach (var tail in Permute(ids.Where(i => i != id).ToArray()))
                yield return [id, .. tail];
        }
    }

    private static void CheckReuse()
    {
        int reads = 0, formats = 0;
        StructureField<Line, decimal> price = null!;
        var schema = StructureSchema.Define<Line>("line", b =>
        {
            price = b.Scalar("price", x => { reads++; return x.UnitPrice; });
            b.Scalar<int>("unused", _ => throw new InvalidOperationException("未選択の値を取得しました。"));
        });
        var comparison = schema.Select(price).Compare(new(1, 10, 1), new(1, 20, 1));
        var style = Style.WithTypeFormat<decimal>((_, _) => { formats++; return "旧"; }, StructureSide.Before)
            .WithTypeFormat<decimal>((_, _) => { formats++; return "新"; }, StructureSide.After);
        Check(reads == 0 && formats == 0);
        var screen = comparison.ForDisplay(style);
        Check(reads == 2 && formats == 2);
        Parallel.For(0, 64, _ =>
        {
            var next = screen.After.Values.Single();
            Check(next.Text == "新" && screen.GetCounterpart(next)?.Text == "旧");
            Check(next.GetSourcePath().Equals(screen.Before.Values.Single().GetSourcePath()));
        });
        Check(reads == 2 && formats == 2);
        Check(comparison.RenderMarkdown(style).Contains("旧") && comparison.RenderHtml(style).Length > 0);
        Check(reads == 2 && formats == 6 && comparison.Changes.Count() == 1);
    }

    private sealed record TreeItem(string Name, string? Text, TreeItem[] Children);
    private static TreeItem ToItem(StructureDisplayNode node) => new(
        node.Name, node.Kind == StructureNodeKind.Scalar ? node.Text : null,
        node.Children.Select(ToItem).ToArray());

    private sealed record Price(int Id, decimal Amount);

    private static void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? test = null)
    {
        if (!ok) throw new InvalidOperationException(test);
    }
}
