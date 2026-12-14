using System.Globalization;
using Immutive.StructuralView;
using OrderExample;

internal static class TreeTables
{
    internal static void Check(string[] args)
    {
        var all = Order.StructureFields.Lines.All();
        var view = Order.StructureView.Select(all.UnitPrice, all.Quantity, all.Subtotal);
        var result = view.Compare(OrderCase.Before(), OrderCase.After());
        var changes = result.Changes.ToArray();
        var ja = CultureInfo.GetCultureInfo("ja-JP");
        var style = new StructureStyle { UICulture = ja, Culture = ja, PathSeparator = "・", DifferencesOnly = false }
            .WithMember<Line>("UnitPrice", new() { Order = 1 })
            .WithMember<Line>("Quantity", new() { Order = 2, Label = _ => "数量" })
            .WithMember<Line>("Subtotal", new() { Order = 3 });
        var tree = style with { Layout = StructureLayout.Tree };
        var grouped = style with { Layout = StructureLayout.Grouped };
        var flat = style with { Layout = StructureLayout.Flat };
        var vertical = flat with { TableShape = StructureTableShape.Long };
        var wide = flat with { TableShape = StructureTableShape.Wide };

        var parts = new (string title, string markdown, string html)[]
        {
            ("変更後の注文をツリーで見る", result.After.RenderMarkdown(tree), result.After.RenderHtml(tree)),
            ("全階層を一つの表で見る", result.After.RenderMarkdown(flat), result.After.RenderHtml(flat)),
            ("グループごとに見る", result.After.RenderMarkdown(grouped), result.After.RenderHtml(grouped)),
            ("明細ごとに項目を横に並べる", result.After.RenderMarkdown(wide), result.After.RenderHtml(wide)),
            ("変更前の値も並べる", result.RenderMarkdown(wide), result.RenderHtml(wide)),
            ("同じ明細を縦持ちで見る", result.After.RenderMarkdown(vertical), result.After.RenderHtml(vertical)),
            ("変更箇所を縦に並べる", result.RenderMarkdown(vertical with { DifferencesOnly = true }),
                result.RenderHtml(vertical with { DifferencesOnly = true }))
        };

        if (args is ["--write", var folder])
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "orders.md"), "# 同じ注文の見せ方を変える\n\n" +
                string.Join("\n", parts.Select(p => $"## {p.title}\n\n{p.markdown}")));
            File.WriteAllText(Path.Combine(folder, "orders.html"), """
                <!doctype html><html lang="ja"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
                <title>同じ注文の見せ方を変える</title>
                <style>
                body{font:16px/1.7 system-ui,sans-serif;margin:2rem auto;padding:0 1rem;max-width:64rem;color:#193044;background:#f7fafb}
                h1{font-size:1.65rem}h2{font-size:1.1rem;color:#00655b;margin:0 0 .75rem}
                section{padding:1.3rem;background:white;border:1px solid #d4e1e8;border-radius:12px;margin:1.2rem 0;overflow-x:auto}
                table{border-collapse:collapse;width:100%;white-space:nowrap}th,td{padding:.38rem .8rem;border-bottom:1px solid #dfe8ef;text-align:right}
                th:first-child{text-align:left}thead{background:#e4f4f1}em{font-style:normal;color:#606e79}
                </style><h1>同じ注文の見せ方を変える</h1>
                <p>明細 7 は単価が半分、数量が倍になりました。小計の 100 は同じです。明細 8 は単価と小計が変わっています。</p>
                """ + string.Concat(parts.Select(p => $"<section><h2>{p.title}</h2>{p.html}</section>")) + "</html>");
        }

        Require(changes.Length == 4 && result.Changes.SequenceEqual(changes));
        Require(result.After.RenderMarkdown(tree with { TableShape = StructureTableShape.Wide }) == parts[0].markdown);
        Require(parts[3].markdown.Contains("| 明細 | 単価 | 数量 | 小計 |") && parts[3].markdown.Contains("| 7 | 50 | 2 | 100 |"));
        Require(parts[3].html.Contains(">7</th><td>50</td><td>2</td><td>100</td>"));
        Require(parts[4].markdown.Contains("100 → 50 (変更)") && parts[4].html.Contains("100 → 50 (変更)"));
        Require(parts[5].markdown.Contains("| 明細 | 項目 | 値 |") && parts[5].markdown.Contains("| 7 | 単価 | 50 |"));
        Require(parts[6].markdown.Contains("| 7 | 単価 | 100 | 50 | 変更 |") && !parts[6].markdown.Contains("| 7 | 小計 |"));
        var hidden = wide with { HiddenPaths = [changes.Single(c => c.After?.Value is 50m).Path] };
        Require(!result.RenderMarkdown(hidden).Contains("100 → 50") && result.RenderMarkdown(hidden).Contains("非表示の差分は1件"));
        var repeated = wide.WithMember<Line>("Quantity", new() { Order = 2, Label = _ => "単価" });
        Require(result.After.RenderMarkdown(repeated).Contains("| 明細 | 単価 | 単価 | 小計 |"));
        var attack = wide.WithMember<Line>("UnitPrice", new StructureItemStyle { Order = 1, Label = _ => "<X>|" }
            .WithFormat<decimal>((v, _) => $"<b>{v}</b>"));
        Require(result.After.RenderHtml(attack).Contains("&lt;X&gt;|") && !result.After.RenderHtml(attack).Contains("<b>50"));
        Require(result.After.RenderMarkdown(attack).Contains("&#60;X&#62;&#124;"));
        Require(result.Changes.SequenceEqual(changes));
        var sparse = result.RenderMarkdown(wide with { DifferencesOnly = true });
        Require(sparse.Contains("*未投影*") && !sparse.Contains("100 → 100"));
        var removed = view.Compare(OrderCase.Before(), new(new(1200m), [new(9, 10, 1)]));
        var missing = removed.RenderMarkdown(wide);
        Require(missing.Contains("削除") && missing.Contains("追加") && removed.Changes.Count() == 3);
        var view2 = StructureView.From<Delivery>("delivery");
        var delivery = new Delivery([new([new(100), new(200)]), new([new(300)])], [new(500), new(600)]);
        var nested = view2.Read(delivery);
        var sections = nested.RenderMarkdown(wide);
        Require(sections.Contains("### Packs・0・Parts") && sections.Contains("### Packs・1・Parts")
            && sections.Contains("### Fees"));
        foreach (var amount in new[] { 100, 200, 300, 500, 600 })
            Require(sections.Split($"| {amount} |").Length == 2);
        var mixed = nested.RenderHtml(wide);
        Require(mixed.Split("<table>").Length == 4 && mixed.Split("</table>").Length == 4);
    }

    private sealed record Delivery(IReadOnlyList<Pack> Packs, IReadOnlyList<Fee> Fees);
    private sealed record Pack(IReadOnlyList<Fee> Parts);
    private sealed record Fee(int Amount);

    private static void Require(bool ok, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ok))] string? check = null)
    {
        if (!ok) throw new InvalidOperationException(check);
    }
}
