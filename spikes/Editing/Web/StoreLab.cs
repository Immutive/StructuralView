using System.Globalization;
using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using Immutive.StructuralView;
using Immutive.StructuralView.Blazor;
using Microsoft.AspNetCore.Components;

namespace OrderExample;

// Synthetic settings for UI verification. Store delivery settings and product prices.
[GenerateStructureSchema("store"), GenerateStructureEdits(Form = true)]
internal sealed record StoreSettings(Delivery Delivery, IReadOnlyList<Product> Products);
internal sealed record Delivery(Service Standard, Service Express);
internal sealed record Service(decimal Fee, DeliveryWindow Window);
public sealed record Product([property: StructureSchemaKey] int Id, string Name, decimal Price,
    decimal Handling)
{
    public decimal Total => Price + Handling;
}

internal sealed class DeliveryWindow
{
    public decimal Start { get; }
    public decimal End { get; }

    public DeliveryWindow(decimal start, decimal end)
    {
        if (start >= end) throw new ArgumentOutOfRangeException(nameof(start));
        Start = start;
        End = end;
    }
}

internal static class StoreLab
{
    internal static EditorModel Open(int count, bool full, bool restricted)
    {
        // Start with the same immutable window in both services to check logical path isolation.
        var shared = new DeliveryWindow(10, 20);
        var initial = new StoreSettings(new(new(5, shared), new(12, shared)),
            Enumerable.Range(1, count).Select(i => new Product(i, restricted ? "" : $"SKU-{i:00000}", 5m, 0.25m)).ToArray());
        var schema = StoreSettings.StructureSchema;
        var session = schema.BeginEdit(initial);
        int next = count + 1;

        IReadOnlyDictionary<string, string> Validate(bool ja)
        {
            var result = new Dictionary<string, string>();
            var services = session.Fields.Delivery;
            Check("Delivery/Standard/Window", services.Standard.Window.Preview);
            Check("Delivery/Express/Window", services.Express.Window.Preview);
            return result;

            void Check(string path, Func<DeliveryWindow> build)
            {
                try { _ = build(); }
                catch (ArgumentOutOfRangeException ex) when (ex.ParamName == "start")
                {
                    result[path + "/Start"] = result[path + "/End"] =
                        ja ? "最短日数は最長日数より小さくしてください" : "Minimum must be below maximum";
                }
            }
        }

        StoreSettings Build() => session.TryBuild(out var value, out _) ? value : throw new InvalidOperationException();
        MarkupString Compare(bool ja)
        {
            var culture = CultureInfo.GetCultureInfo(ja ? "ja-JP" : "en-US");
            var style = new StructureStyle
            {
                UICulture = culture, Culture = culture, DifferencesOnly = true, UseDefaultPlacement = false,
                Layout = new StructureLayout.Flat() { ChangedSubtreeDepth = null }
            }.WithMember<StoreSettings>("Delivery", new() { Label = _ => Label("Delivery", ja) })
             .WithMember<StoreSettings>("Products", new() { Label = _ => Label("Products", ja) })
             .WithMember<Delivery>("Standard", new() { Label = _ => Label("Standard", ja) })
             .WithMember<Delivery>("Express", new() { Label = _ => Label("Express", ja) })
             .WithMember<Service>("Window", new() { Label = _ => Label("Window", ja) })
             .WithMember<Service>("Fee", new() { Label = _ => Label("Fee", ja) })
             .WithMember<DeliveryWindow>("Start", new() { Label = _ => Label("Start", ja) })
             .WithMember<DeliveryWindow>("End", new() { Label = _ => Label("End", ja) })
             .WithMember<Product>("Price", new() { Label = _ => Label("Price", ja) })
             .WithMember<Product>("Handling", new() { Label = _ => Label("Handling", ja) })
             .WithMember<Product>("Total", new() { Label = _ => Label("Total", ja) })
             .WithMember<Product>("Name", new() { Label = _ => Label("Name", ja) });
            long start = Stopwatch.GetTimestamp();
            var snapshot = Build();
            long built = Stopwatch.GetTimestamp();
            var comparison = schema.Compare(session.Original, snapshot);
            int changes = comparison.Changes.Count();
            long compared = Stopwatch.GetTimestamp();
            var display = full ? comparison.ForDisplay(style) : comparison.ForReview(style);
            long projected = Stopwatch.GetTimestamp();
            var html = Review(display, ja, out long paired, out int rows);
            long rendered = Stopwatch.GetTimestamp();
            // Force each lazy stage for the diagnostic run. Do not log user values.
            Console.WriteLine(FormattableString.Invariant(
                $"STORE_PHASE {Stopwatch.GetElapsedTime(start, built).TotalMilliseconds:F2} {Stopwatch.GetElapsedTime(built, compared).TotalMilliseconds:F2} {Stopwatch.GetElapsedTime(compared, projected).TotalMilliseconds:F2} {Stopwatch.GetElapsedTime(projected, paired).TotalMilliseconds:F2} {Stopwatch.GetElapsedTime(paired, rendered).TotalMilliseconds:F2} {changes} {rows} {html.Length}"));
            return (MarkupString)html;
        }
        Task<SaveResult> Save()
        {
            session = schema.BeginEdit(Build());
            return Task.FromResult(SaveResult.Saved);
        }
        return new(() => session.Fields.Describe(session.Original).OrderBy(p => p.Id == "Delivery" ? 0 : 1).ToArray(),
            () => session.HasChanges, () => session.Revert(), Label, Compare, Save,
            new Dictionary<string, Action> { ["Products"] = () =>
                session.Fields.Products.Add(new Product(next++, "New", 5, 0.25m)) },
            (cell, text) => cell.Value is string ? !string.IsNullOrWhiteSpace(text) :
                decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n)
                    && n is >= 0 and <= 999999,
            Validate);
    }

    // In this keyed list, compare positions among surviving IDs. Insertions and removals
    // have their own scalar rows. A swap should not produce a 10,000-row review.
    private static string Review(StructureDisplayComparison display, bool ja, out long paired, out int rows)
    {
        var pairs = display.EnumeratePairs().ToArray();
        paired = Stopwatch.GetTimestamp();
        rows = pairs.Length;
        var result = new StringBuilder("<table><thead><tr>");
        result.Append(ja ? "<th>項目</th><th>変更前</th><th>変更後</th>" :
            "<th>Field</th><th>Before</th><th>After</th>");
        result.Append("</tr></thead><tbody>");
        foreach (var (before, after) in pairs)
        {
            var node = (after ?? before)!;
            if (node.ChangeKind == StructureChangeKind.Reordered && node.DirectChange is { } direct)
            {
                var order = direct.Change;
                var positions = new Dictionary<int, int>(order.BeforeOrder.Count);
                for (int i = 0; i < order.BeforeOrder.Count; i++)
                    positions.Add((int)order.BeforeOrder[i]!, i);
                for (int i = 0; i < order.AfterOrder.Count; i++)
                {
                    int id = (int)order.AfterOrder[i]!;
                    int old = positions[id];
                    if (old == i) continue;
                    string relative = ja ? "共通行の順序" : "Relative position";
                    Write($"{node.DisplayPath} · ID {id} · {relative}",
                        (old + 1).ToString(CultureInfo.InvariantCulture),
                        (i + 1).ToString(CultureInfo.InvariantCulture));
                }
            }
            else if (node.Kind == StructureNodeKind.Scalar && node.RelatedChange is { } change &&
                change.Change.Kind != StructureChangeKind.Reordered)
            {
                Write(node.DisplayPath, before?.Text, after?.Text);
            }
        }
        return result.Append("</tbody></table>").ToString();

        void Write(string name, string? previous, string? current)
        {
            result.Append("<tr>");
            foreach (string? text in new[] { name, previous, current })
                result.Append("<td>").Append(HtmlEncoder.Default.Encode(text ?? "—")).Append("</td>");
            result.Append("</tr>");
        }
    }

    private static string Label(string path, bool ja)
    {
        var name = path.Split('/')[^1];
        var (jp, en) = name switch
        {
            "Delivery" => ("配送", "Delivery"),
            "Standard" => ("通常便", "Standard"),
            "Express" => ("速達便", "Express"),
            "Fee" => ("送料", "Fee"),
            "Window" => ("配送予定日数", "Delivery estimate"),
            "Start" => ("最短（日）", "Minimum (days)"),
            "End" => ("最長（日）", "Maximum (days)"),
            "Products" => ("商品", "Products"),
            "Name" => ("商品名", "Name"),
            "Price" => ("単価", "Price"),
            "Handling" => ("手数料", "Handling"),
            "Total" => ("合計", "Total"),
            _ => (name, name)
        };
        return ja ? jp : en;
    }
}
