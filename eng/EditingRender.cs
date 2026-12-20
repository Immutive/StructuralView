using System.Diagnostics;
using System.Text.RegularExpressions;
using EditingDomain;
using Immutive.StructuralView;
using Immutive.StructuralView.Blazor;
using Immutive.StructuralView.Editing;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Editor = Immutive.StructuralView.Blazor.StructureEditor<EditingDomain.Shipment, EditingDomain.ShipmentStructureEditing.Fields0>;

using var services = new ServiceCollection().AddLogging().AddSingleton<IJSRuntime>(new NoJs()).BuildServiceProvider();
await CheckDiagnostics();
foreach (int count in args.Contains("--measure") ? new[] { 50, 10000 } : new[] { 50 })
{
    var original = new Shipment(new(1, 2), [.. Enumerable.Range(1, count).Select(i => new Parcel(i, 5, 1))], 0m, "Box");
    if (args.Contains("--views") || (count == 50 && !args.Contains("--measure"))) await CompareViews(original);
    if (args.Contains("--views")) continue;
    var optimized = await Render(original, false);
    var baseline = await Render(original, true);
    var page = await Render(original, false, count == 50 ? 5 : 50);
    var reference = await Render(original, true, count == 50 ? 5 : 50);
    if (!page.SequenceEqual(reference)) throw new Exception("Visible table differs from full evaluation.");
    if (!optimized.SequenceEqual(baseline)) throw new Exception("Hidden table changed the rendered form.");
}

async Task<List<string>> Render(Shipment original, bool full, int size = 0)
{
    var session = Shipment.StructureSchema.BeginEdit(original, validation: args.Contains("--validation"));
    await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
    // A custom policy must see every row. Use an unrestricted one as a reference implementation.
    // 常に許可する独自ポリシーで全行を評価し、非表示タブの省略時と表示を照合する。
    var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
    {
        ["Session"] = session, ["WarnOnLeave"] = false,
        ["Language"] = System.Globalization.CultureInfo.InvariantCulture,
        ["Layout"] = new EditorLayout<Shipment>
        {
            Tabs = size == 0, PageSize = size, Access = full ? _ => new(EditMode.Editable) : null
        }
    });
    var root = await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<Editor>(parameters));
    List<string> output = [];
    void Capture()
    {
        var html = Regex.Replace(root.ToHtmlString(), "sv-[0-9a-f]{32}-", "sv-id-");
        if ((size == 0 ? html.Contains("sv-table") :
            Regex.Matches(html, "scope=\"row\"").Count != size) || !html.Contains("Parcels")) throw new Exception("Wrong tab.");
        output.Add(html);
    }
    var price = session.Fields.Parcels.ByKey(size == 0 ? 7 : original.Parcels.Length).Price;
    var fields = new List<EditField<decimal>> { session.Fields.Fee };
    if (size > 0) fields.Add(session.Fields.Parcels.ByKey(1).Price);
    fields.Add(price);
    foreach (var field in fields)
    {
        var times = new List<double>();
        var bytes = new List<long>();
        for (int i = 0; i < 9; i++)
        {
            await renderer.Dispatcher.InvokeAsync(() =>
            {
                long start = Stopwatch.GetTimestamp(), before = GC.GetAllocatedBytesForCurrentThread();
                field.Set(i % 2 + 6m);
                bytes.Add(GC.GetAllocatedBytesForCurrentThread() - before);
                times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                Capture();
            });
        }
        Console.WriteLine($"rows={original.Parcels.Length} size={size} full={full} field={fields.IndexOf(field)} {field.Id} " +
            $"{times.Skip(2).Order().ElementAt(3):F3} ms {bytes.Skip(2).Order().ElementAt(3)} B");
    }
    await renderer.Dispatcher.InvokeAsync(() =>
    {
        price.SetInput("1e-", _ => (false, 0m));
        Capture();
        if (!output[^1].Contains("1 error")) throw new Exception("Missing off-screen input error.");
        session.Revert();
        Capture();
        if (output[^1].Contains("1 error")) throw new Exception("Stale error.");
    });
    return output;
}

async Task CompareViews(Shipment original)
{
    foreach (string mode in new[] { "table", "linked", "template", "query" })
    {
        var session = Shipment.StructureSchema.BeginEdit(original);
        var price = session.Fields.Parcels.ByKey(1).Price;
        var layout = new EditorLayout<Shipment>
        {
            Tabs = false, PageSize = 50,
            RowViews = mode == "query" ? [session.RowView(f => f.Parcels, r => r.Price.Value,
                descending: true, filter: r => r.Price.Value >= 5 && r.Quantity.Value > 0,
                group: r => r.Quantity.Value == 1 ? "Single" : "Multiple")] : []
        };
        // Render only. Input conversion and focus are checked in the browser.
        // 描画を測定し、入力変換とフォーカスはブラウザーで確認する。
        if (mode == "template")
            layout.Field(Shipment.StructureFields.Parcels.All().Price, new(Template: input => builder =>
            {
                builder.OpenElement(0, "input");
                builder.AddAttribute(1, "class", "unit-price");
                builder.AddAttribute(2, "value", input.Text);
                builder.AddAttribute(3, "onchange", (ChangeEventArgs e) => { input.Input(e.Value?.ToString() ?? ""); });
                builder.CloseElement();
            }));
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Session"] = session, ["WarnOnLeave"] = false, ["Layout"] = layout,
            ["Language"] = System.Globalization.CultureInfo.InvariantCulture
        });
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var roots = new List<Microsoft.AspNetCore.Components.Web.HtmlRendering.HtmlRootComponent>();
            for (int view = 0; view < (mode == "linked" ? 2 : 1); view++)
                roots.Add(await renderer.RenderComponentAsync<Editor>(parameters));
            long[] bytes = new long[7];
            double[] times = new double[7];
            for (int i = -2; i < times.Length; i++)
            {
                int value = 11001 + (i & 1);
                long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                price.Set(value);
                var elapsed = Stopwatch.GetElapsedTime(start);
                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (i >= 0) { times[i] = elapsed.TotalMilliseconds; bytes[i] = allocated; }
                foreach (var root in roots)
                {
                    var html = root.ToHtmlString();
                    if (Regex.Matches(html, "scope=\"row\"").Count != 50 ||
                        !html.Contains($"value=\"{value}\"") || !html.Contains("1 changed") ||
                        (mode == "template" && Regex.Matches(html, "unit-price").Count != 50) ||
                        (mode == "query" && !html.Contains("Single")))
                        throw new Exception($"Stale or incomplete {mode} view");
                }
            }
            Console.WriteLine($"rows={original.Parcels.Length} mode={mode} {times.Order().ElementAt(3):F3} ms {bytes.Order().ElementAt(3)} B");
        });
    }
}

async Task CheckDiagnostics()
{
    var edit = Bill.StructureSchema.BeginEdit(new Bill(1, 1));
    edit.Fields.Price.Set(11);
    if (await edit.CommitAsync((_, _) => throw new Exception("Invalid bill reached storage.")))
        throw new Exception("Accepted an invalid computed value.");
    var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
    async Task<string> RenderBill(EditMode mode = EditMode.Editable)
    {
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Session"] = edit, ["WarnOnLeave"] = false,
            ["ProblemText"] = (Func<EditProblem, string>)(p => mode == EditMode.Hidden
                ? throw new Exception("Resolved a hidden diagnostic.") : p.Message),
            ["Language"] = fr, ["Culture"] = System.Globalization.CultureInfo.InvariantCulture,
            ["Labels"] = new StructureLabels
            {
                ResourceResolver = (key, culture) => (key, culture.Name) switch
                {
                    ("EditorLabels.Save", "fr-FR") => "Enregistrer",
                    ("EditorLabels.CountOne", "fr-FR") => "{0} modification, {1} erreur",
                    ("EditorLabels.Restricted", "fr-FR") => "Non visible",
                    _ => null
                }
            },
            ["Layout"] = new EditorLayout<Bill>
            {
                Access = m => new(m.Id == Bill.StructureFields.Total.Id ? mode : EditMode.Editable)
            }
        });
        var root = await renderer.Dispatcher.InvokeAsync(() =>
            renderer.RenderComponentAsync<StructureEditor<Bill, BillStructureEditing.Fields0>>(parameters));
        return await renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());
    }
    var visible = await RenderBill();
    if (!visible.Contains("TotalExceedsLimit") || !visible.Contains("1 modification, 1 erreur") ||
        !visible.Contains("Enregistrer") || !visible.Contains("General") ||
        !visible.Contains("aria-invalid=\"true\" tabindex=\"-1\""))
        throw new Exception("Computed error, French labels or fallback missing.");
    var disabled = await RenderBill(EditMode.Disabled);
    if (!disabled.Contains("TotalExceedsLimit") || disabled.Contains("class=\"sv-error\""))
        throw new Exception("Disabled field should explain the problem without offering focus.");
    var hidden = await RenderBill(EditMode.Hidden);
    if (hidden.Contains("TotalExceedsLimit") || !hidden.Contains("Non visible"))
        throw new Exception("Restricted diagnostic not redacted.");
    edit.Fields.Price.Set(2);
    edit.ValidateWith(f => [f.Price.Problem("Review price", warning: true),
        f.Price.Problem("Price error one"), f.Price.Problem("Price error two")]);
    var multiple = await RenderBill();
    if (!multiple.Contains("Review price") || !multiple.Contains("Price error one") ||
        !multiple.Contains("Price error two") || multiple.Contains("TotalExceedsLimit"))
        throw new Exception("Lost or stale diagnostics.");
    Console.WriteLine("Computed, restricted and simultaneous diagnostics, custom UI language and fallback passed.");
}

[GenerateStructureSchema("bill"), GenerateStructureEdits]
public sealed record Bill(int Quantity, int Price)
{
    [System.ComponentModel.DataAnnotations.Range(1, 10, ErrorMessage = "TotalExceedsLimit")]
    public int Total => Quantity * Price;
}

sealed class NoJs : IJSRuntime
{
    public ValueTask<T> InvokeAsync<T>(string id, object?[]? args) => throw new NotSupportedException();
    public ValueTask<T> InvokeAsync<T>(string id, CancellationToken token, object?[]? args) => throw new NotSupportedException();
}
