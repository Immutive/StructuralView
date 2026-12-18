using System.Globalization;
using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using Immutive.StructuralView;
using Immutive.StructuralView.Blazor;
using Microsoft.AspNetCore.Components;

namespace OrderExample;

// Synthetic settings for UI verification. No instrument control or acquisition.
[GenerateStructureSchema("method"), GenerateStructureEdits(Form = true)]
internal sealed record Acquisition(Detector Detector, IReadOnlyList<Compound> Compounds);
internal sealed record Detector(Channel Signal, Channel Reference);
internal sealed record Channel(decimal Wavelength, TimeWindow Window);
internal sealed record Compound([property: StructureSchemaKey] int Id, string Name, decimal Retention,
    decimal Tolerance)
{
    public decimal Upper => Retention + Tolerance;
}

internal sealed class TimeWindow
{
    public decimal Start { get; }
    public decimal End { get; }

    public TimeWindow(decimal start, decimal end)
    {
        if (start >= end) throw new ArgumentOutOfRangeException(nameof(start));
        Start = start;
        End = end;
    }
}

internal static class MethodLab
{
    internal static EditorModel Open(int count)
    {
        // Start with the same immutable window in both channels to check logical path isolation.
        var shared = new TimeWindow(10, 20);
        var initial = new Acquisition(new(new(254, shared), new(360, shared)),
            Enumerable.Range(1, count).Select(i => new Compound(i, $"C-{i:00000}", 5m, 0.25m)).ToArray());
        var schema = Acquisition.StructureSchema;
        var session = schema.BeginEdit(initial);
        int next = count + 1;

        IReadOnlyDictionary<string, string> Validate(bool ja)
        {
            var result = new Dictionary<string, string>();
            var channels = session.Fields.Detector;
            Check("Detector/Signal/Window", channels.Signal.Window.Preview);
            Check("Detector/Reference/Window", channels.Reference.Window.Preview);
            return result;

            void Check(string path, Func<TimeWindow> build)
            {
                try { _ = build(); }
                catch (ArgumentOutOfRangeException ex) when (ex.ParamName == "start")
                {
                    result[path + "/Start"] = result[path + "/End"] =
                        ja ? "開始は終了より前にしてください" : "Start must precede end";
                }
            }
        }

        Acquisition Build() => session.TryBuild(out var value, out _) ? value : throw new InvalidOperationException();
        MarkupString Compare(bool ja)
        {
            var culture = CultureInfo.GetCultureInfo(ja ? "ja-JP" : "en-US");
            var style = new StructureStyle
            {
                UICulture = culture, Culture = culture, DifferencesOnly = true,
                Layout = new StructureLayout.Flat() { ChangedSubtreeDepth = null }
            }.WithMember<Acquisition>("Detector", new() { Label = _ => Label("Detector", ja) })
             .WithMember<Acquisition>("Compounds", new() { Label = _ => Label("Compounds", ja) })
             .WithMember<Detector>("Signal", new() { Label = _ => Label("Signal", ja) })
             .WithMember<Detector>("Reference", new() { Label = _ => Label("Reference", ja) })
             .WithMember<Channel>("Window", new() { Label = _ => Label("Window", ja) })
             .WithMember<Channel>("Wavelength", new() { Label = _ => Label("Wavelength", ja) })
             .WithMember<TimeWindow>("Start", new() { Label = _ => Label("Start", ja) })
             .WithMember<TimeWindow>("End", new() { Label = _ => Label("End", ja) })
             .WithMember<Compound>("Retention", new() { Label = _ => Label("Retention", ja) })
             .WithMember<Compound>("Tolerance", new() { Label = _ => Label("Tolerance", ja) })
             .WithMember<Compound>("Upper", new() { Label = _ => Label("Upper", ja) })
             .WithMember<Compound>("Name", new() { Label = _ => Label("Name", ja) });
            long start = Stopwatch.GetTimestamp();
            var snapshot = Build();
            long built = Stopwatch.GetTimestamp();
            var comparison = schema.Compare(session.Original, snapshot);
            long compared = Stopwatch.GetTimestamp();
            var html = Review(comparison.ForDisplay(style), ja);
            long rendered = Stopwatch.GetTimestamp();
            // Deferred comparison work may be charged to RenderHtml. Never log field values.
            Console.WriteLine(FormattableString.Invariant(
                $"METHOD_PHASE {Stopwatch.GetElapsedTime(start, built).TotalMilliseconds:F2} {Stopwatch.GetElapsedTime(built, compared).TotalMilliseconds:F2} {Stopwatch.GetElapsedTime(compared, rendered).TotalMilliseconds:F2} {html.Length}"));
            return (MarkupString)html;
        }
        Task<bool> Save()
        {
            session = schema.BeginEdit(Build());
            return Task.FromResult(true);
        }
        return new(() => session.Fields.Describe(session.Original).OrderBy(p => p.Id == "Detector" ? 0 : 1).ToArray(),
            () => session.HasChanges, () => session.Revert(), Label, Compare, Save,
            new Dictionary<string, Action> { ["Compounds"] = () =>
                session.Fields.Compounds.Add(new Compound(next++, "New", 5, 0.25m)) },
            (cell, text) => cell.Value is string ? !string.IsNullOrWhiteSpace(text) :
                decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n)
                    && n is >= 0 and <= 999999,
            Validate);
    }

    // In this keyed list, compare positions among surviving IDs. Insertions and removals
    // have their own scalar rows. A swap should not produce a 10,000-row review.
    private static string Review(StructureDisplayComparison display, bool ja)
    {
        var result = new StringBuilder("<table><thead><tr>");
        result.Append(ja ? "<th>項目</th><th>変更前</th><th>変更後</th>" :
            "<th>Field</th><th>Before</th><th>After</th>");
        result.Append("</tr></thead><tbody>");
        foreach (var (before, after) in display.EnumeratePairs())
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
            "Detector" => ("検出器", "Detector"),
            "Signal" => ("信号", "Signal"),
            "Reference" => ("参照", "Reference"),
            "Wavelength" => ("波長 (nm)", "Wavelength (nm)"),
            "Window" => ("測定区間", "Acquisition window"),
            "Start" => ("開始 (min)", "Start (min)"),
            "End" => ("終了 (min)", "End (min)"),
            "Compounds" => ("化合物", "Compounds"),
            "Name" => ("化合物名", "Name"),
            "Retention" => ("保持時間 (min)", "Retention (min)"),
            "Tolerance" => ("許容幅 (min)", "Tolerance (min)"),
            "Upper" => ("上限 (min)", "Upper (min)"),
            _ => (name, name)
        };
        return ja ? jp : en;
    }
}
