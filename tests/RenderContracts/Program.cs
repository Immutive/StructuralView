using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;
using OrderExample;
using Immutive.StructuralView;

var examples = OrderCase.ShippingExamples;
var styles = examples.Select(row => new StructureStyle
{
    UICulture = CultureInfo.GetCultureInfo(row.Language),
    Culture = CultureInfo.GetCultureInfo(row.Format),
    PathSeparator = row.Separator
}).ToArray();
var japanese = styles[0];
var english = styles[1];
var shippingFirstStyles = styles.Select(s => s.WithMember<Order>("Shipping", new() { Order = 1 })).ToArray();
var reference = new Dictionary<(string Path, string Format), string>();
var counters = new Counters();
foreach (var view in new[] { Order.StructureView, StructureView.From<Order>("orders"), DefineOrder() })
{
    CheckOrder(Select(view, shippingFirst: true));
    CheckOrder(Select(view, shippingFirst: false));
    CheckConcurrency(view);
    CheckDisplay(Select(view, shippingFirst: true));
}
CheckConcurrency(DefineOrder(counters), counters);
CheckSelectionAndVisibility();
CheckFormats();
CheckMemberIdentity();
CheckFlatten();
CheckStates();
CheckEscaping();
Console.WriteLine("注文の表示順、翻訳と書式の優先順位、並行出力、Markdown と HTML のエスケープを確認しました。");

static StructureView<Order> Select(StructureView<Order> view, bool shippingFirst)
{
    var cost = view.Field<decimal>("Shipping", "Cost");
    var lines = view.Repeat<Line>("Lines");
    var row = lines.ByKey(7);
    var price = row.Get(lines.Element.Field<decimal>("UnitPrice"));
    var subtotal = row.Get(lines.Element.Field<decimal>("Subtotal"));
    return shippingFirst ? view.Select(cost, price, subtotal) : view.Select(price, subtotal, cost);
}

void CheckOrder(StructureView<Order> selected)
{
    var comparison = selected.Compare(OrderCase.Before(), OrderCase.After());
    var changes = comparison.Changes.ToArray();
    var paths = changes.Select(change => change.Path).ToArray();
    // 変更は元のメンバー ID 順で、選択順や翻訳した文字列の順には依存しない。
    Check(paths.Select(p => p.ToString()).SequenceEqual(["$.Lines[7].UnitPrice", "$.Shipping.Cost"]));
    Check(changes.All(c => c.Kind == StructureChangeKind.Modified));
    Check(changes[0] is { Before.Value: 100m, After.Value: 50m });
    Check(changes[1] is { Before.Value: 1200m, After.Value: 1500.5m });
    for (int i = 0; i < styles.Length; i++)
    {
        var row = examples[i];
        var style = styles[i];
        string price = row.Language == "ja-JP" ? "明細・7・単価" : "Lines / 7 / Unit price";
        var costFirst = shippingFirstStyles[i];
        var linesFirst = style.WithMember<Order>("Lines", new() { Order = 1 });
        string first = comparison.RenderMarkdown(costFirst);
        string second = comparison.RenderMarkdown(linesFirst);
        Check(first.Contains($"| {row.Path} | {row.Before} | {row.After} |"));
        Check(Precedes(first, row.Path, price));
        Check(Precedes(second, price, row.Path));
        Check(!second.Contains("Subtotal") && !second.Contains("小計") && !second.Contains("40"));
        Check(comparison.RenderMarkdown(style) == second);
        Check(Precedes(comparison.RenderHtml(costFirst), row.Path, price));
        Check(Precedes(comparison.RenderHtml(linesFirst), price, row.Path));
        // 3 通りの定義と 2 通りの選択から同じ表が得られる。
        var key = (row.Path, row.Format);
        if (!reference.TryAdd(key, first)) Check(reference[key] == first);
    }
    var decorated = japanese with { SegmentPrefix = "【", SegmentSuffix = "】" };
    Check(comparison.RenderMarkdown(decorated).Contains("【配送】・【送料】"));
    var shortNames = comparison.RenderMarkdown(japanese with { UseFullPath = false });
    Check(shortNames.Contains("| 送料 |") && !shortNames.Contains("配送・送料"));
    Check(comparison.RenderMarkdown(english with { DifferencesOnly = false }).Contains("Lines / 7 / Subtotal | 100 | 100"));
    Check(comparison.RenderMarkdown(english with { Layout = StructureLayout.Tree }).Contains("&#160;&#160;Shipping fee"));
    Check(comparison.RenderHtml(japanese with { Layout = StructureLayout.Grouped }).Contains("<h3>配送</h3>"));
    Check(comparison.Before.RenderMarkdown(japanese).Contains("  - 送料 — 1,200.00"));
    Check(comparison.After.RenderMarkdown(japanese with { Layout = StructureLayout.Flat }).Contains("配送・送料"));
    var hidden = japanese.WithPath(paths[0], new() { Hidden = true });
    Check(!comparison.RenderHtml(hidden).Contains("単価"));
    Check(comparison.RenderMarkdown(hidden).Contains("非表示の差分は1件です。"));
    Check(comparison.Changes.Select(c => c.Path).SequenceEqual(paths));
    Check(comparison.After.Values.Single(v => v.Path.Equals(paths[0])).Value is 50m);
    Check(comparison.Before.Values.Single(v => v.Path.Equals(paths[1])).Value is 1200m);
}

void CheckConcurrency(StructureView<Order> view, Counters? counts = null)
{
    var comparison = Select(view, shippingFirst: true).Compare(OrderCase.Before(), OrderCase.After());
    Check(comparison.Changes.Count() == 2);
    if (counts is not null)
        Check(counts is { Before: 1, After: 1, Compared: 1, Translated: 0, Formatted: 0 });
    var ambient = CultureInfo.CurrentUICulture;
    Parallel.For(0, 60, i =>
    {
        int index = i % 3;
        var row = examples[index];
        var style = shippingFirstStyles[index];
        var markdown = comparison.RenderMarkdown(style);
        Check(markdown == reference[(row.Path, row.Format)]);
        string html = comparison.RenderHtml(style);
        Check(html.Contains($">{row.Path}</th><td>{row.Before}</td><td>{row.After}</td>"));
        Check(!html.Contains(index == 1 ? "送料" : "Shipping fee"));
        Check(CultureInfo.CurrentUICulture == ambient);
    });
    if (counts is not null)
        Check(counts is { Before: 1, After: 1, Compared: 1, Translated: > 0, Formatted: > 0 });
}

void CheckSelectionAndVisibility()
{
    var views = new[] { ObservedOrder.StructureView, StructureView.From<ObservedOrder>("order"), ObservedOrder.Define() };
    foreach (var view in views)
    {
        var before = new ObservedOrder(OrderCase.Before());
        var after = new ObservedOrder(OrderCase.After());
        var lines = view.Repeat<ObservedLine>("Lines");
        var price = lines.ByKey(7).Get(lines.Element.Field<decimal>("UnitPrice"));
        var selected = view.Select(price).Compare(before, after);
        Check(selected.Changes.Single() is
            { Path: [{ MemberId: "Lines" }, { Key: 7 }, { MemberId: "UnitPrice" }], Before.Value: 100m, After.Value: 50m });
        Check(!selected.RenderHtml(japanese with { DifferencesOnly = false }).Contains("Shipping"));
        Check(before.Shipping.CostReads == 0 && after.Shipping.CostReads == 0);

        var full = view.Compare(before, after);
        var changes = full.Changes.ToArray();
        var cost = changes.Single(c => c.Path is [{ MemberId: "Shipping" }, { MemberId: "Cost" }]).Path;
        Check(before.Shipping.CostReads == 1 && after.Shipping.CostReads == 1);
        var flat = japanese.WithMember<ObservedOrder>("Shipping", new() { Flatten = true, Order = 1 });
        var hidden = flat.WithPath(cost, new() { Hidden = true });
        var text = full.RenderMarkdown(hidden);
        Check(text.Contains("非表示の差分は1件です。") && !text.Contains("1200") && !text.Contains("1500.5"));

        // 同じ経路への後の設定が Hidden を置き換える。非表示を保つ二つの指定方法も確認する。
        var label = new StructureItemStyle { Label = ui => ui.TwoLetterISOLanguageName == "ja" ? "送料" : "Shipping fee" };
        var renamed = hidden.WithPath(cost, label);
        Check(Precedes(full.RenderMarkdown(renamed), "| 送料 | 1200 |", "| Lines |"));
        Check(Precedes(full.RenderHtml(renamed with { UICulture = english.UICulture }), ">Shipping fee<", ">Lines<"));
        Check(full.RenderMarkdown(flat.WithPath(cost, label with { Hidden = true })) == text);
        Check(full.RenderMarkdown(renamed with { HiddenPaths = [cost] }) == text);
        var rows = full.Project(renamed with { HiddenPaths = [cost] });
        Check(rows.Rows.All(r => !cost.Equals(r.Before.Path) && !cost.Equals(r.After.Path)));
        Check(full.Changes.SequenceEqual(changes));
        Check(full.After.Values.Single(v => v.Path.Equals(cost)).Value is 1500.5m);
        Check(before.Shipping.CostReads == 1 && after.Shipping.CostReads == 1);
    }
}

void CheckDisplay(StructureView<Order> view)
{
    var compared = view.Compare(OrderCase.Before(), OrderCase.After());
    var changes = compared.Changes.ToArray();
    var pricePath = changes.Single(c => c.Before!.Value is 100m).Path;
    var costPath = changes.Single(c => c.Before!.Value is 1200m).Path;
    var screen = compared.Project(japanese);
    var row = screen.Rows.Single(r => r.Name == "明細・7・単価");
    Check(row is { Status: "変更", Before: { Depth: 3, Text: "100" }, After: { Depth: 3, Text: "50" },
        ChangeKind: StructureChangeKind.Modified });
    Check(row.Before.Path!.Equals(pricePath) && row.After.Path!.Equals(pricePath));
    Check(screen.Rows.Count == 5 && screen.Notes.Count == 0 && changes.Length == 2);
    foreach (var style in styles)
    {
        var md = compared.RenderMarkdown(style);
        var html = compared.RenderHtml(style);
        foreach (var item in compared.Project(style).Rows.Where(x => x.ChangeKind.HasValue))
        {
            Check(md.Contains($"| {item.Name} | {item.Before.Text} | {item.After.Text} | {item.Status} |"));
            Check(html.Contains($">{item.Name}</th><td>{item.Before.Text}</td><td>{item.After.Text}</td><td>{item.Status}</td>"));
        }
    }
    var hidden = japanese with { HiddenPaths = [costPath] };
    var filtered = compared.Project(hidden);
    Check(filtered.Notes.Contains("非表示の差分は1件です。"));
    Check(!filtered.Rows.Any(r => costPath.Equals(r.After.Path)));
    var tree = compared.Project(japanese with { Layout = StructureLayout.Tree });
    Check(tree.Rows.Single(r => r.Name == "単価").After.Depth == 3);
    var grouped = compared.Project(japanese with { Layout = StructureLayout.Grouped });
    Check(grouped.Rows.Any(r => r.Group == "配送" && r.After.Text == "1,500.50"));
    var flat = japanese.WithMember<Order>("Shipping", new() { Flatten = true, Order = 1 });
    var first = compared.Project(flat).Rows[0];
    Check(first.Name == "送料" && first.After.Depth == 1 && first.After.Path!.Equals(costPath));
    Check(compared.After.Project(flat).Rows[0].Value.Text == "1,500.50");
    Check(compared.Changes.SequenceEqual(changes));
    var partial = compared.Project(japanese.WithPath(pricePath.Parent!, new StructureItemStyle()
        .WithKeyFormat<int>((k, _) => $"旧{k}", StructureSide.Before)
        .WithKeyFormat<int>((k, _) => $"新{k}", StructureSide.After)));
    Check(partial.Rows.Any(r => r.Name.Contains("旧7") && r.Name.Contains("新7") && r.After.Path!.Equals(pricePath)));
}

void CheckFormats()
{
    var view = DefineOrder();
    var cost = view.Field<decimal>("Shipping", "Cost");
    var configured = Select(view.WithFormat(cost, (v, culture) => "送料 " + v.ToString("N1", culture)), true);
    var comparison = configured.Compare(OrderCase.Before(), OrderCase.After());
    var path = comparison.Changes.Single(x => x.Before!.Value is 1200m).Path;
    var number = styles[2] with { NumberFormat = "F1" };
    Check(comparison.RenderMarkdown(number).Contains("送料 1.200,0 | 送料 1.500,5"));
    Check(comparison.RenderMarkdown(number with { UseDefaults = false }).Contains("Shipping・Cost | 1200,0 | 1500,5"));
    var typed = number.WithTypeFormat<decimal>((v, c) => "型" + v.ToString("F1", c));
    Check(comparison.RenderMarkdown(typed).Contains("型1200,0 | 型1500,5"));
    var beforeOnly = typed.WithTypeFormat<decimal>((v, c) => "旧型" + v.ToString("F2", c), StructureSide.Before);
    Check(comparison.RenderMarkdown(beforeOnly).Contains("旧型1200,00 | 型1500,5"));
    var member = typed.WithMember<ShippingOptions>("Cost", new StructureItemStyle { Label = _ => "手数料" }
        .WithFormat<decimal>((v, c) => "項目" + v.ToString("F2", c)));
    Check(comparison.RenderMarkdown(member).Contains("配送・手数料 | 項目1200,00 | 項目1500,50"));
    var local = member.WithPath(path, new StructureItemStyle()
        .WithFormat<decimal>((v, c) => "経路" + v.ToString("F0", c))
        .WithFormat<decimal>((v, c) => "旧" + v.ToString("F1", c), StructureSide.Before)
        .WithFormat<decimal>((v, c) => "新" + v.ToString("F2", c), StructureSide.After));
    Check(comparison.RenderMarkdown(local).Contains("配送・手数料 | 旧1200,0 | 新1500,50"));
    Check(comparison.Before.RenderMarkdown(local).Contains("経路1200"));
    Check(comparison.After.RenderMarkdown(member).Contains("項目1500,50"));

    var row = comparison.Changes.Single(x => x.Before!.Value is 100m).Path.Parent!;
    var keyed = english.WithTypeFormat<int>((v, _) => $"id{v}")
        .WithMember<Order>("Lines", new StructureItemStyle { Label = _ => "Line" }.WithKeyFormat<int>((v, _) => $"No.{v}"));
    Check(comparison.RenderMarkdown(keyed).Contains("Line / No.7 / Unit price"));
    var exact = keyed.WithPath(row, new StructureItemStyle().WithKeyFormat<int>((v, _) => $"#{v}"));
    Check(comparison.RenderMarkdown(exact).Contains("Line / #7 / Unit price"));
    var transition = keyed.WithPath(row, new StructureItemStyle()
        .WithKeyFormat<int>((v, _) => $"old{v}", StructureSide.Before)
        .WithKeyFormat<int>((v, _) => $"new{v}", StructureSide.After));
    var transitionText = comparison.RenderMarkdown(transition);
    Check(transitionText.Contains("Line / old7 / Unit price") && transitionText.Contains("Line / new7 / Unit price"));
    Check(row[^1].Key is 7);
    var wrong = keyed.WithPath(path, new StructureItemStyle().WithFormat<int>((_, _) => "整数"));
    Throws<InvalidOperationException>(() => comparison.RenderMarkdown(wrong));

    var amounts = StructureView.Define<decimal>("amount", b => b.Scalar("Amount", x => x));
    var rounded = amounts.Compare(1.01m, 1.02m);
    var collision = japanese with { NumberFormat = "F1", Labels = new() { Modified = "更新", DisplayCollision = "丸め後に一致" } };
    Check(rounded.RenderMarkdown(collision).Contains("1.0 | 1.0 | 更新 (丸め後に一致)"));
    Check(rounded.Project(collision).Rows.Single() is { Before.Text: "1.0", After.Text: "1.0",
        ChangeKind: StructureChangeKind.Modified, Status: "更新 (丸め後に一致)" });
    Check(rounded.Changes.Single() is { Before.Value: 1.01m, After.Value: 1.02m });
}

void CheckMemberIdentity()
{
    var input = new OrderSummary(12.34m);
    var dynamicView = StructureView.Define<OrderSummary>("summary", b =>
        b.Scalar("fee", x => x.ShippingFee, _ => "送料"));
    var culture = new CultureInfo("de-DE");
    var plain = english with { UseDefaults = false, Culture = culture, NumberFormat = "F1" };
    var customized = plain.WithMember<OrderSummary>("fee", new() { Label = _ => "Fee" });
    culture.NumberFormat.NumberDecimalSeparator = ".";
    foreach (var view in new[] { OrderSummary.StructureView, StructureView.From<OrderSummary>("summary"), dynamicView })
    {
        var result = view.Read(input);
        Check(result.RenderMarkdown(plain).Contains("- fee — 12,3"));
        Check(result.RenderMarkdown(customized).Contains("- Fee — 12,3"));
        var hidden = new List<StructurePath> { result.Values.Single().Path };
        var filtered = customized with { HiddenPaths = hidden };
        hidden.Clear();
        Check(!result.RenderHtml(filtered).Contains("12,3"));
        Check(result.RenderHtml(customized).Contains("12,3"));
    }
}

void CheckFlatten()
{
    var amount = StructureView.Define<decimal>("amount", b => b.Scalar("Amount", x => x, _ => "金額"));
    var fee = StructureView.Define<decimal>("fee", b => b.Group("Inner", x => x, amount, _ => "配送料"));
    var order = StructureView.Define<(decimal Fee, decimal Price)>("amounts", b =>
    {
        b.Group("Delivery", x => x.Fee, fee, _ => "配送");
        b.Scalar("Price", x => x.Price, _ => "金額");
    });
    var pair = order.Compare((10m, 30m), (20m, 40m));
    var original = pair.Changes.Select(c => c.Path).ToArray();
    var nested = original[0].Parent!;
    var flat = japanese.WithPath(nested.Parent!, new() { Flatten = true })
        .WithPath(nested, new() { Flatten = true });
    Check(pair.RenderMarkdown(flat).Contains("| 金額 | 10 | 20 | 変更 |\n| 金額 | 30 | 40 | 変更 |"));
    // 同名になった 2 件の片方だけに付けた表示規則は、平坦化しても混ざらない。
    var sameName = pair.Project(flat).Rows.Where(r => r.Name == "金額").ToList();
    Check(sameName.Count == 2 && !sameName[0].After.Path!.Equals(sameName[1].After.Path));
    var renamed = flat.WithPath(original[1], new() { Label = _ => "単価" });
    Check(pair.RenderMarkdown(renamed).Contains("| 金額 | 10 | 20 | 変更 |\n| 単価 | 30 | 40 | 変更 |"));
    var hidden = flat.WithPath(original[1], new() { Hidden = true });
    Check(!pair.RenderHtml(hidden).Contains("30"));
    Check(pair.RenderHtml(hidden).Contains("<td>10</td>"));
    var combined = flat.WithPath(nested.Parent!, new() { Flatten = true, FlattenSeparator = "・" })
        .WithPath(nested, new() { Flatten = true, FlattenSeparator = "の" });
    Check(pair.RenderMarkdown(combined).Contains("配送・配送料の金額"));
    var byMember = japanese.WithMember<decimal>("Inner", new() { Flatten = true, FlattenSeparator = "の" })
        .WithPath(nested, new() { Label = _ => "送料" });
    Check(pair.RenderMarkdown(byMember).Contains("配送・送料の金額"));
    Check(pair.Changes.Select(c => c.Path).SequenceEqual(original));
    Check(pair.After.Values.Single(v => v.Path.Equals(original[0])).Value is 20m);
}

void CheckStates()
{
    var states = StructureView.Define<State?>("state", b => b.Scalar("Status", x => x));
    var labels = new StructureLabels
    {
        Item = "内容", Before = "旧", After = "新", Change = "判定", Modified = "更新",
        Missing = "存在せず", Added = "新規", Removed = "取消", Null = "未定", EmptyString = "空欄"
    };
    var style = (styles[2] with { Labels = labels }).WithEnumLabels<State>((state, ui) =>
        ui.TwoLetterISOLanguageName == "ja" ? state == State.Open ? "注文済み" : "出荷済み" : null);
    var output = states.Compare(State.Open, State.Sent).RenderMarkdown(style);
    Check(output.Contains("| 内容 | 旧 | 新 | 判定 |"));
    Check(output.Contains("| 注文済み | 出荷済み | 更新 |"));
    Check(states.Read(null).RenderMarkdown(style).Contains("*未定*"));
    var orders = DefineOrder().Compare(OrderCase.Before(), new(new(1200m), [new(9, 11m, 1)]));
    var markdown = orders.RenderMarkdown(style);
    Check(markdown.Contains("*存在せず*") && markdown.Contains("新規") && markdown.Contains("取消"));
    Check(orders.RenderHtml(style).Contains("<em>存在せず</em>"));
    var rows = orders.Project(style).Rows;
    Check(rows.Any(r => r is { Before: { Kind: StructureCellKind.Missing, Text: "存在せず", Path: null },
        ChangeKind: StructureChangeKind.Added }));
    Check(rows.Any(r => r is { After: { Kind: StructureCellKind.Missing, Path: null },
        ChangeKind: StructureChangeKind.Removed }));
    Check(states.Read(null).Project(style).Rows.Single().Value is { Kind: StructureCellKind.Null, Text: "(null) (未定)" });
}

void CheckEscaping()
{
    var notes = StructureView.Define<string>("note", b => b.Scalar("Note", x => x, _ => "<注記>&"));
    var pair = notes.Compare("", "a|b\r\n<script>&\"'\\`*_[]~!");
    var style = english with { Layout = StructureLayout.Flat, Labels = new() { Item = "<項目>|", EmptyString = "空欄" } };
    var markdown = pair.RenderMarkdown(style);
    var html = pair.RenderHtml(style);
    Check(markdown.Contains("&#60;項目&#62;&#124;") && markdown.Contains("*空欄*"));
    Check(markdown.Contains("a&#124;b<br>&#60;script&#62;&#38;\"'&#92;&#96;&#42;&#95;&#91;&#93;&#126;&#33;"));
    Check(html.Contains("&lt;項目&gt;|") && html.Contains("&lt;注記&gt;&amp;"));
    Check(html.Contains("a|b<br />&lt;script&gt;&amp;&quot;&#39;") && !html.Contains("<script>"));
    var row = pair.Project(style).Rows.Single();
    Check(row is { Name: "<注記>&", Before.Kind: StructureCellKind.EmptyString, After.Kind: StructureCellKind.Value });
    Check(row.After.Text.Contains("<script>") && !row.After.Text.Contains("&lt;"));
    CheckWriter(pair.WriteHtml, html);
    CheckWriter(pair.WriteMarkdown, markdown);
    CheckWriter(pair.After.WriteHtml, pair.After.RenderHtml(style));
    CheckWriter(pair.After.WriteMarkdown, pair.After.RenderMarkdown(style));
    Throws<ArgumentNullException>(() => pair.WriteHtml(null!));
    Throws<ArgumentNullException>(() => pair.Before.WriteMarkdown(null!));

    void CheckWriter(Action<TextWriter, StructureStyle?> write, string expected)
    {
        using var writer = new StringWriter { NewLine = "\r\n" };
        write(writer, style);
        writer.Write("続き");
        Check(writer.ToString() == expected.Replace("\n", "\r\n") + "続き");
    }
}

static StructureView<Order> DefineOrder(Counters? counts = null)
{
    var resources = new ResourceManager(typeof(Labels));
    var shipping = StructureView.Define<ShippingOptions>("shipping", b =>
        b.Scalar("Cost", s =>
        {
            var cost = s.Cost;
            if (counts is not null)
            {
                if (cost == 1200m) Interlocked.Increment(ref counts.Before);
                else Interlocked.Increment(ref counts.After);
            }
            return cost;
        }, ui =>
        {
            if (counts != null) Interlocked.Increment(ref counts.Translated);
            return resources.GetString("Fee", ui);
        }, comparer: EqualityComparer<decimal>.Create((a, b) =>
        {
            if (counts != null) Interlocked.Increment(ref counts.Compared);
            return a == b;
        }), format: (v, culture) =>
        {
            if (counts != null) Interlocked.Increment(ref counts.Formatted);
            return v.ToString("N2", culture);
        }));
    var line = StructureView.Define<Line>("line", b =>
    {
        b.Scalar("UnitPrice", x => x.UnitPrice, ui => resources.GetString("UnitPrice", ui));
        b.Scalar("Subtotal", x => x.Subtotal, ui => resources.GetString("Subtotal", ui));
    });
    return StructureView.Define<Order>("orders", b =>
    {
        b.Group("Shipping", x => x.Shipping, shipping, ui => resources.GetString("Delivery", ui));
        b.Repeat("Lines", x => x.Lines, x => x.Id, line, label: ui => resources.GetString("Lines", ui));
    });
}

static bool Precedes(string output, string first, string second)
{
    int position = output.IndexOf(first, StringComparison.Ordinal);
    return position >= 0 && position < output.IndexOf(second, StringComparison.Ordinal);
}

static void Check(bool condition, [CallerArgumentExpression(nameof(condition))] string? expression = null)
{
    if (!condition) throw new InvalidOperationException($"表示が期待と異なります。{expression}");
}

static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"{typeof(T).Name} が発生しませんでした。");
}

internal class OrderAmounts(decimal shippingFee)
{
    [StructureId("fee"), StructureLabel("送料")]
    public decimal ShippingFee => shippingFee;
}

[GenerateStructureView("summary")]
internal sealed class OrderSummary(decimal shippingFee) : OrderAmounts(shippingFee);

enum State { Open, Sent }

sealed class Counters
{
    internal int Before, After, Compared, Translated, Formatted;
}
