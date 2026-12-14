using System.Globalization;
using System.Runtime.CompilerServices;
using Immutive.StructuralView;
using OrderExample;

var fields = Order.StructureFields;
var schema = Order.StructureSchema.Select(fields.Shipping.Cost, fields.Lines.ByKey(7).UnitPrice);
var comparison = schema.Compare(OrderCase.Before(), OrderCase.After());
var ja = CultureInfo.GetCultureInfo("ja-JP");
var style = new StructureStyle { UICulture = ja, Culture = ja, PathSeparator = "・", NumberFormat = "N2" }
    .WithMember<Order>("Lines", new StructureItemStyle().WithKeyFormat<int>((id, _) => $"L{id}"))
    .WithMember<Order>("Shipping", new() { Hidden = true });

// 独自画面の例。変更前の値は同じ位置や同じ名前で検索せず、照合済みの相手から読む。
var screen = comparison.ForDisplay(style);
Draw(screen.After!, 0);
Console.WriteLine($"変更 {screen.ChangeCount} 件、うち非表示 {screen.HiddenChangeCount} 件");
void Draw(StructureDisplayNode node, int depth)
{
    var value = node.Kind == StructureNodeKind.Group ? ""
        : $"  {screen.GetCounterpart(node)?.Text} → {node.Text}  {node.Status}";
    Console.WriteLine(new string(' ', depth * 2) + node.Name + value);
    foreach (var child in node.Children) Draw(child, depth + 1);
}

var price = screen.After!.Children.Single().Children.Single().Children.Single();
Check(price is { Name: "単価", DisplayPath: "明細・L7・単価", Text: "50.00", Status: "変更",
    ChangeKind: StructureChangeKind.Modified });
Check(price.GetSourcePath() is [{ MemberId: "Lines" }, { Key: 7 }, { MemberId: "UnitPrice" }]);
Check(screen.GetCounterpart(price)?.Text == "100.00");
Check(screen is { ChangeCount: 2, HiddenChangeCount: 1 } && comparison.Changes.Count() == 2);
Check(comparison.After.Root.Children.Count == 2 && screen.After.Children.Count == 1);
Check(comparison.After.ForDisplay(style)!.Children.Single().Children.Single().Children.Single().Text == price.Text);
Check(comparison.After.Root.Children.Single(n => n.Path[0].MemberId == "Shipping").Children.Single().Value is 1500.5m);

foreach (var report in new[] { comparison.RenderMarkdown(style), comparison.RenderHtml(style) })
{
    Check(report.Contains(price.DisplayPath) && report.Contains(price.Text) && report.Contains("100.00"));
    Check(report.Contains("非表示の差分は1件です。") && !report.Contains("送料"));
}

var sameText = style.WithTypeFormat<decimal>((_, _) => "<同額>");
var formatted = comparison.ForDisplay(sameText).After!.Children.Single().Children.Single().Children.Single();
Check(formatted.Text == "<同額>" && formatted.ChangeKind == StructureChangeKind.Modified);
Check(formatted.Status.Contains("表示値一致") && comparison.RenderHtml(sameText).Contains("&lt;同額&gt;"));
var allHidden = comparison.ForDisplay(style.WithMember<Order>("Lines", new() { Hidden = true }));
Check(allHidden is { ChangeCount: 2, HiddenChangeCount: 2 });

// 同じ取得結果で、配送グループを省いた英語の管理画面と帳票を作る。
var en = CultureInfo.GetCultureInfo("en-US");
var office = new StructureStyle { UICulture = en, Culture = en, Layout = new StructureLayout.Flat() }
    .WithMember<Order>("Shipping", new() { Order = -1, Flatten = true, FlattenSeparator = " / " });
var tree = comparison.After;
var fee = tree.ForDisplay(office)!.Children.First();
Check(fee is { Name: "Delivery / Shipping fee", Text: "1,500.50" } && fee.GetSourcePath().Count == 2);
Check(tree.RenderMarkdown(office).Contains(fee.Name) && tree.RenderHtml(office).Contains(fee.Text));
Check(screen.GetCounterpart(fee) is null);
Console.WriteLine($"{fee.Name}  {fee.Text}  {fee.GetSourcePath()}");

// 同じ表示名の明細を並べ替える。左右の順序をそれぞれ保持し、追加・削除に相手を作らない。
var repeated = StructureSchema.From<Order>("orders");
var lines = repeated.Repeat<Line>("Lines");
var reordered = repeated.Select(lines.All().Get(lines.Element.Field<decimal>("UnitPrice")))
    .Compare(OrderCase.Before(), new(new(0), [new(8, 40, 1), new(7, 50, 1), new(9, 30, 1)]));
var duplicateNames = style.WithMember<Order>("Lines", new StructureItemStyle().WithKeyFormat<int>((_, _) => "商品"));
var changed = reordered.ForDisplay(duplicateNames with { DifferencesOnly = false });
var left = changed.Before!.Children.Single().Children;
var right = changed.After!.Children.Single().Children;
Check(left.Count == 2 && right.Count == 3 && left[0].Name == "商品" && right[0].Name == "商品");
Check(changed.GetCounterpart(left[0]) == right[1] && changed.GetCounterpart(right[0]) == left[1]);
Check(right[2] is { ChangeKind: StructureChangeKind.Added, Children.Count: 0 } && changed.GetCounterpart(right[2]) is null);
Check(changed.ChangeCount == reordered.Changes.Count());

// 他のシステムへ表示結果を渡すときに、表示設定で置き換えた元のキーを意図せず含めない。
Check(left[0].GetSourcePath()[1].Key is 7);
var data = System.Text.Json.JsonSerializer.Serialize(left[0]);
Check(!data.Contains("SourcePath") && !data.Contains("\"Key\""));

// 表示文字列を解析せずに null と空文字を区別する。
var notes = StructureSchema.Define<Note>("notes", b =>
    b.Scalar<string?>("Note", note => note.Text, format: (_, _) => "—"));
var empty = notes.Compare(new(null), new("")).ForDisplay(style);
Check(empty.Before!.Children.Single() is { IsNull: true, IsEmptyString: false });
Check(empty.After!.Children.Single() is { IsNull: false, IsEmptyString: true });

int visibleReads = 0, hiddenReads = 0, comparisons = 0, formats = 0;
var tracked = StructureSchema.Define<Order>("totals", b =>
{
    b.Scalar("Price", o => { visibleReads++; return o.Lines[0].UnitPrice; },
        comparer: EqualityComparer<decimal>.Create((a, b) => { comparisons++; return a == b; }),
        format: (value, culture) => { formats++; return value.ToString("N2", culture); });
    b.Scalar("Fee", o => { hiddenReads++; return o.Shipping.Cost; },
        _ => throw new InvalidOperationException("非表示の翻訳"),
        format: (_, _) => throw new InvalidOperationException("非表示の書式"));
    b.Scalar<decimal>("Other", _ => throw new InvalidOperationException("選択外の取得"));
});
var observed = tracked.Select(tracked.Field<decimal>("Price"), tracked.Field<decimal>("Fee"))
    .Compare(OrderCase.Before(), OrderCase.After());
var customer = new StructureStyle { Culture = ja, UICulture = ja }.WithMember<Order>("Fee", new() { Hidden = true });
var display = observed.ForDisplay(customer);
Check(display is { ChangeCount: 2, HiddenChangeCount: 1 });
Check(display.After!.Children.Single().Text == "50.00" && display.Before!.Children.Single().Text == "100.00");
Check(formats == 2 && visibleReads == 2 && hiddenReads == 2 && comparisons == 1);
_ = observed.RenderMarkdown(customer);
_ = observed.RenderHtml(customer);
Check(formats == 6 && visibleReads == 2 && hiddenReads == 2 && comparisons == 1);
Console.WriteLine($"取得回数は単価 {visibleReads}、非表示の送料 {hiddenReads}、選択外 0。単価の比較 {comparisons}、書式 {formats}");

if (args.Contains("--measure"))
{
    const int size = 512;
    var before = new Order(new(0), Enumerable.Range(0, size).Select(id => new Line(id, id, 1)).ToArray());
    foreach (var count in new[] { 8, size })
    {
        var after = new Order(new(0), before.Lines.Select(line => line.Id < count
            ? line with { UnitPrice = line.UnitPrice + 1 } : line).ToArray());
        var pair = Order.StructureSchema.Select(fields.Lines.All().UnitPrice).Compare(before, after);
        Check(pair.Changes.Count() == count);
        var cached = pair.ForDisplay(style);
        Check(cached.After!.Children.Single().Children.Count == count);
        Console.WriteLine($"{count}/{size} 件変更。Markdown {Bytes(() => pair.RenderMarkdown(style).Length)} B、" +
            $"ForDisplay {Bytes(() => pair.ForDisplay(style).ChangeCount)} B、表示済みの再走査 {Bytes(Reuse)} B");
        int Reuse()
        {
            var entries = cached.After!.Children[0].Children;
            int length = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i].Children[0];
                length += entry.Text.Length + cached.GetCounterpart(entry)!.Text.Length;
            }
            return length;
        }
    }
}

static long Bytes(Func<int> work)
{
    for (int i = 0; i < 10; i++) Check(work() > 0);
    var start = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < 20; i++) Check(work() > 0);
    return (GC.GetAllocatedBytesForCurrentThread() - start) / 20;
}

static void Check(bool passed, [CallerArgumentExpression(nameof(passed))] string? expression = null)
{
    if (!passed) throw new InvalidOperationException(expression);
}

sealed record Note(string? Text);
