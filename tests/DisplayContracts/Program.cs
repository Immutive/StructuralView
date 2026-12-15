using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Resources;
using OrderExample;
using Immutive.StructuralView;

// 注文例の定義と期待値を直接利用する。数値書式だけを切り替える場合も比較は一度でよい。
foreach (var schema in new[] { Order.StructureSchema, StructureSchema.From<Order>("orders") })
{
    var cost = schema.GetField<decimal>("Shipping", "Cost");
    var parent = schema.GetParent(cost.Info)!;
    var comparison = schema.Select(cost).Compare(OrderCase.Before(), OrderCase.After());
    foreach (var row in OrderCase.ShippingExamples)
    {
        var ui = CultureInfo.GetCultureInfo(row.Language);
        var style = new StructureStyle { UICulture = ui, Culture = CultureInfo.GetCultureInfo(row.Format), PathSeparator = row.Separator };
        var text = comparison.RenderMarkdown(style);
        Check(parent.GetDisplayName(ui) + row.Separator + cost.GetDisplayName(ui) == row.Path &&
            text.Contains(row.Path), "注文例の項目名");
        Check(text.Contains(row.Before) && text.Contains(row.After), "注文例の表示値");
        var screen = comparison.ForDisplay(style);
        var current = screen.After.Values.Single();
        var previous = screen.GetCounterpart(current);
        Check(current.DisplayPath == row.Path && current.Text == row.After &&
            previous == screen.Before.Values.Single() && previous?.Text == row.Before, "表示ツリーの経路と左右の対応");
        Check(comparison.After.ForDisplay(style).Values.Single().Text == current.Text, "単一入力と比較の表示値");
    }
}

Quote.Verify();

// 名前と順序は別々に上書きできる。表示順を変えても比較順は変わらない。
foreach (var notice in new[] { ShippingNotice.StructureSchema, StructureSchema.From<ShippingNotice>("shipping-notice") })
{
    var fee = notice.GetField<decimal>("Cost");
    var number = notice.GetField<string>("TrackingNumber");
    var ja = CultureInfo.GetCultureInfo("ja-JP");
    var en = CultureInfo.GetCultureInfo("en-US");
    Check(fee.GetDisplayName(ja) == "送料" && fee.GetDisplayName(en) == "Shipping fee" &&
        number.GetDisplayName(ja) == "No.", "表示名の個別指定");
    var change = notice.Compare(new ShippingNotice(1200m, "X7"), new ShippingNotice(1500m, "X8"));
    var style = new StructureStyle { UICulture = ja, Culture = en };
    var display = change.RenderMarkdown(style);
    Check(Precedes(display, "No.", "送料") && display.Contains("1,200.00"), "表示順と標準書式の併用");
    var numberLast = style.WithMember<ShippingNotice>(nameof(ShippingNotice.TrackingNumber), new() { Order = 3 });
    Check(Precedes(change.RenderMarkdown(numberLast), "送料", "No."), "表示名を変更しても Display.Order を使う");
    Check(change.Changes.Select(c => c.Path.ToString()).SequenceEqual(["$.Cost", "$.TrackingNumber"]), "元の比較順");
}

var resources = new ResourceManager(typeof(Labels));
var dynamicSchema = DynamicSchema();
var sources = new[] { Invoice.StructureSchema, StructureSchema.From<Invoice>("invoice"), dynamicSchema };
var before = new Invoice(new(OrderCase.Before().Shipping.Cost, null), new(2026, 4, 3), [new(7, "ready")]);
var after = new Invoice(new(OrderCase.After().Shipping.Cost, ""), new(2026, 5, 4), [new(7, null)]);
var ambient = CultureInfo.CurrentUICulture;
var expectedPaths = new[] { "$.Date", "$.Lines[7].Status", "$.delivery.Note", "$.delivery.fee" };
var output = new Dictionary<string, string>();
foreach (var source in sources)
{
    Invoice.Reads = InvoiceShipping.Reads = InvoiceLabels.Reads = 0;
    var fee = source.GetField<decimal?>("delivery", "fee");
    var info = fee.Info;
    var shipping = source.GetParent(info)!;
    var selected = source.Select(fee);
    var saved = selected.SaveSelection();
    Check(info.MemberId == "fee" && shipping.MemberId == "delivery" && info.Id == fee.Id, "項目 ID");
    Check(source.GetFields(shipping).Select(f => f.MemberId).SequenceEqual(["Note", "fee"]), "比較順の定義");
    Check(Invoice.Reads == 0 && InvoiceShipping.Reads == 0 && InvoiceLabels.Reads == 0, "定義時の遅延評価");

    var comparison = source.Compare(before, after);
    Check(comparison.Changes.Select(c => c.Path.ToString()).SequenceEqual(expectedPaths), "比較順とキー");
    Check(Invoice.Reads == 2 && InvoiceShipping.Reads == 2 && InvoiceLabels.Reads == 0, "比較時は翻訳しない");

    foreach (var row in OrderCase.ShippingExamples)
    {
        var ui = CultureInfo.GetCultureInfo(row.Language);
        var format = CultureInfo.GetCultureInfo(row.Format);
        var style = new StructureStyle { UICulture = ui, Culture = format, NumberFormat = "F0" };
        var name = shipping.GetDisplayName(ui) + row.Separator + info.GetDisplayName(ui);
        Check(name == row.Path && info.GetDisplayName(ui) == fee.GetDisplayName(ui), "親言語と既定リソース");
        Check(CultureInfo.CurrentUICulture == ambient, "リソース取得後の言語");
        var markdown = comparison.RenderMarkdown(style);
        var html = comparison.RenderHtml(style);
        var key = row.Language + "/" + row.Format;
        Compare(key + ".md", markdown);
        Compare(key + ".html", html);
        Check(markdown.Contains(row.Before) && markdown.Contains(row.After), "数値書式と項目の優先順位");
        Check(markdown.Contains(before.Date!.Value.ToString("yyyy MMMM dd", format)), "日付の書式");
        var screen = comparison.ForDisplay(style);
        var note = screen.Before.Values.Single(n => n.Name == "備考");
        Check(note is { IsNull: true, IsEmptyString: false } &&
            screen.GetCounterpart(note) is { IsNull: false, IsEmptyString: true }, "表示後の null と空文字");
        Check(screen.After.Values.Take(2).Select(n => n.Name).SequenceEqual([info.GetDisplayName(ui), "備考"]),
            "表示順に単一値を列挙");
        Check(markdown.Contains("未記入") && markdown.Contains("note()") && markdown.Contains("状態なし"), "null と空文字");
        Check(markdown.Contains("予定日") && !markdown.Contains("別の日付"), "表示名の優先順位");
        Check(Precedes(markdown, info.GetDisplayName(ui), "備考") && Precedes(markdown, "備考", "予定日"), "親と子の表示順");
        Check(comparison.Changes.Select(c => c.Path.ToString()).SequenceEqual(expectedPaths), "翻訳後の比較順");
        Check(selected.SaveSelection() == saved && source.RestoreSelection(saved).SaveSelection() == saved, "選択の同一性");
    }
    Check(Invoice.Reads == 2 && InvoiceShipping.Reads == 2, "再表示時の入力評価");
    if (source != dynamicSchema) Check(InvoiceLabels.Reads > 0, "リソースプロパティの呼び出し");
    var labelsBefore = InvoiceLabels.Reads;
    var raw = comparison.RenderMarkdown(new StructureStyle { UseDefaults = false, UICulture = CultureInfo.InvariantCulture });
    Check(raw.Contains("delivery") && raw.Contains("fee") && InvoiceLabels.Reads == labelsBefore, "既定の表示名を無効化");
    Compare("raw", raw);

    var present = selected.Read(new Invoice(new(null, ""), null, []));
    Check(present.Values.Single() is { Status: StructureValueStatus.Present, Value: null }
        && present.RenderMarkdown().Contains("送料未定"), "送料の null");
    var noParent = selected.Read(new Invoice(null, null, []));
    Check(noParent.Values.Single().Status == StructureValueStatus.NullAncestor &&
        !noParent.RenderMarkdown().Contains("送料未定"), "途中の null");
    var lines = source.GetRepeat<InvoiceLine>("Lines");
    var missing = source.Select(lines.ByKey(8).Get(lines.Element.GetField<string?>("Status"))).Read(before);
    Check(missing.Values.Single().Status == StructureValueStatus.Missing &&
        !missing.RenderMarkdown().Contains("状態なし"), "行なし");
    var date = source.Select(source.GetField<DateOnly?>("Date")).Read(new Invoice(null, null, []));
    Check(date.RenderMarkdown().Contains("日付未定"), "日付の null");
}

// 列挙値と、同じ取得関数を使うキーの翻訳には書式カルチャを使わない。
Func<Charge, ChargeKind> keyOf = x => x.Kind;
var charges = StructureSchema.Define<Charge>("charges", builder =>
{
    builder.Scalar("Kind", keyOf, valueLabel: (kind, ui) =>
        kind == ChargeKind.Shipping ? resources.GetString("Fee", ui) : "手数料");
    builder.Scalar("Other", x => x.Other, valueLabel: (kind, ui) =>
        kind == ChargeKind.Shipping ? resources.GetString("Fee", ui) : kind.HasValue ? "手数料" : null);
});
var defined = StructureSchema.Define<Bill>("bill", builder =>
{
    builder.Scalar("Amount", x => x.Amount, _ => "金額", format: (value, culture) => value?.ToString("N2", culture), order: 1);
    builder.Repeat("Charges", x => x.Charges, keyOf, charges);
});
foreach (var schema in new[] { Bill.StructureSchema, StructureSchema.From<Bill>("bill"), defined })
{
    var chargesField = schema.GetRepeat<Charge>("Charges");
    var other = chargesField.Element.GetField<ChargeKind?>("Other");
    var selected = schema.Select(chargesField.ByKey(ChargeKind.Shipping).Get(other));
    var bill = new Bill([new(ChargeKind.Shipping, ChargeKind.Service), new(ChargeKind.Service, ChargeKind.Shipping)]);
    var result = selected.Read(bill);
    Compare("null", schema.Read(new Bill([], null)).RenderMarkdown());
    Check(result.Values.Single() is { Value: ChargeKind.Service } entry && entry.Path[1].Key is ChargeKind.Shipping,
        "列挙値の照合とキー");
    foreach (var example in OrderCase.ShippingExamples)
    {
        var ui = CultureInfo.GetCultureInfo(example.Language);
        var style = new StructureStyle { UICulture = ui, Culture = CultureInfo.GetCultureInfo(example.Format), Layout = new StructureLayout.Flat() };
        var text = result.RenderMarkdown(style);
        var full = schema.Read(bill).RenderMarkdown(style);
        Check(text.Contains(resources.GetString("Fee", ui)!) && text.Contains("手数料"), "列挙値の翻訳 " + text);
        Check(full.Contains("金額") && full.Contains(example.Before), "基底プロパティの属性 " + full);
        Compare("enum." + example.Language + example.Format, full);

        // 翻訳済みの値で検索し、変更後に条件から外れても同じキーの変更を追う。
        var filter = chargesField.WhereDisplayValue(other, style, label => label == resources.GetString("Fee", ui));
        var matches = schema.Select(filter.Get(other));
        var updated = new Bill([new(ChargeKind.Service, ChargeKind.Service), new(ChargeKind.Shipping, ChargeKind.Service)]);
        Check(matches.Read(bill).Values.Single() is { Value: ChargeKind.Shipping, Path: [_, { Key: ChargeKind.Service }, _] }
            && !matches.Read(updated).Values.Any(), "翻訳済みの列挙値による絞り込み");
        Check(matches.Compare(bill, updated).Changes.Single() is
            { Before.Value: ChargeKind.Shipping, After.Value: ChargeKind.Service }, "翻訳済みの条件から外れた行の比較");
    }
}

// リソースが例外を送出しても呼び出し元の言語を維持する。
foreach (var schema in new[] { ErrorCase.StructureSchema, StructureSchema.From<ErrorCase>("error") })
{
    try
    {
        _ = schema.GetFields().Single().GetDisplayName(CultureInfo.GetCultureInfo("fr-FR"));
        throw new InvalidOperationException("リソース例外が必要です。");
    }
    catch (MissingManifestResourceException)
    {
        Check(CultureInfo.CurrentUICulture == ambient, "例外後の言語");
    }
}
DisplayTree.Verify();
Console.WriteLine("表示属性の照合に成功しました。生成・Reflection・実行時定義、3 通りの言語と書式");

static void Check(bool condition, string subject)
{
    if (!condition) throw new InvalidOperationException(subject);
}

static bool Precedes(string text, string first, string second)
{
    var index = text.IndexOf(first, StringComparison.Ordinal);
    return index >= 0 && index < text.IndexOf(second, StringComparison.Ordinal);
}

void Compare(string key, string value)
{
    if (!output.TryAdd(key, value)) Check(output[key] == value, $"表示結果が異なります。{key}\n{output[key]}\n{value}");
}

StructureSchema<Invoice> DynamicSchema()
{
    var shipping = StructureSchema.Define<InvoiceShipping>("shipping", builder =>
    {
        builder.Scalar("fee", x => x.Cost, ui => resources.GetString("Fee", ui),
            format: (value, culture) => value?.ToString("N2", culture) ?? "送料未定", order: -1);
        builder.Scalar("Note", x => x.Note, _ => "備考",
            format: (value, _) => value is null ? "未記入" : $"note({value})", order: 1);
    });
    var line = StructureSchema.Define<InvoiceLine>("line", builder =>
    {
        builder.Scalar("Id", x => x.Id);
        builder.Scalar("Status", x => x.Status, format: (value, _) => value is null ? "状態なし" : null);
    });
    return StructureSchema.Define<Invoice>("invoice", builder =>
    {
        builder.Group("delivery", x => x.Shipping!, shipping, ui => resources.GetString("Delivery", ui), order: -1);
        builder.Scalar("Date", x => x.Date, _ => "予定日",
            format: (value, culture) => value?.ToString("yyyy MMMM dd", culture) ?? "日付未定", order: 1);
        builder.Repeat("Lines", x => x.Lines, x => x.Id, line);
    });
}

[GenerateStructureSchema("invoice")]
internal sealed class Invoice(InvoiceShipping? shipping, DateOnly? date, InvoiceLine[] lines)
{
    internal static int Reads;
    [StructureSchemaMemberId("delivery"), Display(Name = nameof(InvoiceLabels.Shipping), ResourceType = typeof(InvoiceLabels), Order = -1)]
    public InvoiceShipping? Shipping { get { Reads++; return shipping; } }

    [StructureDisplayName("予定日"), StructureDisplayOrder(1), Display(Name = "別の日付", Order = -10)]
    [DisplayFormat(DataFormatString = "{0:yyyy MMMM dd}", NullDisplayText = "日付未定")]
    public DateOnly? Date => date;

    public InvoiceLine[] Lines => lines;
}

internal sealed class InvoiceShipping(decimal? cost, string? note)
{
    internal static int Reads;
    [StructureSchemaMemberId("fee"), Display(Name = nameof(Labels.Fee), ResourceType = typeof(Labels), Order = -1)]
    [DisplayFormat(DataFormatString = "{0:N2}", NullDisplayText = "送料未定")]
    public decimal? Cost { get { Reads++; return cost; } }

    [Display(Name = "備考", Order = 1), DisplayFormat(DataFormatString = "note({0})", NullDisplayText = "未記入")]
    public string? Note => note;
}

internal sealed record InvoiceLine([property: StructureSchemaKey] int Id,
    [property: DisplayFormat(NullDisplayText = "状態なし")] string? Status);

internal static class InvoiceLabels
{
    internal static int Reads;
    public static string Shipping { get { Reads++; return Labels.Delivery; } }
    public static string Missing => throw new MissingManifestResourceException();
}

[GenerateStructureSchema("error")]
internal sealed record ErrorCase(
    [property: Display(Name = nameof(InvoiceLabels.Missing), ResourceType = typeof(InvoiceLabels))] int Value);

internal enum ChargeKind
{
    [Display(Name = nameof(Labels.Fee), ResourceType = typeof(Labels))] Shipping,
    [Display(Name = "手数料")] Service,
    [Display(Name = "別名")] Fee = Service
}

internal sealed record Charge([property: StructureSchemaKey] ChargeKind Kind, ChargeKind? Other);

internal abstract class BillBase
{
    [Display(Name = "金額", Order = 1), DisplayFormat(DataFormatString = "{0:N2}")]
    public abstract decimal? Amount { get; }
}

[GenerateStructureSchema("bill")]
internal sealed class Bill(Charge[] charges, decimal? amount = 1200m) : BillBase
{
    public override decimal? Amount => amount;
    public Charge[] Charges => charges;
}
