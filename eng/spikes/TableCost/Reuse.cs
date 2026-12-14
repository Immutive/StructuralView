using System.Globalization;
using System.Net;
using Immutive.StructuralView;

internal static class Reuse
{
    private sealed record Store(int Number, int?[] Amounts);

    internal static void Check()
    {
        var ja = CultureInfo.GetCultureInfo("ja-JP");
        int reads = 0, comparisons = 0;
        var schema = StructureSchema.Define<Store>("orders", b =>
        {
            b.Scalar("Number", x => { reads++; return x.Number; },
                comparer: EqualityComparer<int>.Create((x, y) => { comparisons++; return x == y; }));
            b.RepeatValues<int?[], int?>("Amounts", x => { reads++; return x.Amounts; });
        });
        var diff = schema.Compare(new(100, [55, null, 38]), new(101, [55, 66]));
        var changes = diff.Changes.ToArray();
        var counts = (reads, comparisons);
        if (changes.Length != 3 || counts != (4, 1))
            throw new InvalidOperationException("Unexpected changes or evaluation count.");
        var style = new StructureStyle
        {
            Culture = ja, UICulture = ja, DifferencesOnly = false,
            Labels = new StructureLabels { Null = "NULL", Missing = "MISSING" }
        };
        int writes = 0;
        foreach (var shape in Enum.GetValues<StructureTableShape>())
        {
            StructureLayout[] layouts = [
                new StructureLayout.Flat(shape),
                new StructureLayout.Grouped(shape),
                new StructureLayout.Grouped(shape) { Depth = 2 }
            ];
            foreach (var layout in layouts)
            {
                var selected = style with { Layout = layout };
                CheckOutput(diff.RenderMarkdown(selected));
                CheckOutput(WebUtility.HtmlDecode(diff.RenderHtml(selected)));
            }
        }

        if (!changes.SequenceEqual(diff.Changes) || counts != (reads, comparisons))
            throw new InvalidOperationException("Rendering changed the original events or re-evaluated the input.");
        Console.WriteLine($"outputs={writes} changes={changes.Length} reads={reads} comparisons={comparisons}");

        void CheckOutput(string text)
        {
            if (!text.Contains("NULL") || !text.Contains("MISSING") || !text.Contains("削除") ||
                !text.Contains("55") || !text.Contains("101"))
                throw new InvalidOperationException(text);
            writes++;
        }
    }
}
