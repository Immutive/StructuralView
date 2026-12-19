using System.Diagnostics;
using System.Text.RegularExpressions;
using EditingDomain;
using Immutive.StructuralView.Blazor;
using Immutive.StructuralView.Editing;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Editor = Immutive.StructuralView.Blazor.StructureEditor<EditingDomain.Shipment, EditingDomain.ShipmentStructureEditing.Fields0>;

using var services = new ServiceCollection().AddLogging().AddSingleton<IJSRuntime>(new NoJs()).BuildServiceProvider();
foreach (int count in args.Contains("--measure") ? new[] { 50, 10000 } : new[] { 50 })
{
    var original = new Shipment(new(1, 2), [.. Enumerable.Range(1, count).Select(i => new Parcel(i, 5, 1))], 0m, "Box");
    var optimized = await Render(original, false);
    var baseline = await Render(original, true);
    var page = await Render(original, false, count == 50 ? 5 : 50);
    var reference = await Render(original, true, count == 50 ? 5 : 50);
    if (!page.SequenceEqual(reference)) throw new Exception("Visible table differs from full evaluation.");
    if (!optimized.SequenceEqual(baseline)) throw new Exception("Hidden table changed the rendered form.");
}

async Task<List<string>> Render(Shipment original, bool full, int size = 0)
{
    var session = Shipment.StructureSchema.BeginEdit(original);
    if (args.Contains("--validation")) session.EnableValidation();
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

sealed class NoJs : IJSRuntime
{
    public ValueTask<T> InvokeAsync<T>(string id, object?[]? args) => throw new NotSupportedException();
    public ValueTask<T> InvokeAsync<T>(string id, CancellationToken token, object?[]? args) => throw new NotSupportedException();
}
