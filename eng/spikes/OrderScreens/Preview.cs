using System.Net;
using System.Text.RegularExpressions;
using Immutive.StructuralView;

internal static class Preview
{
    private static string Text(string value) => WebUtility.HtmlEncode(value);

    private static string Tree(TreeItem item) => item.Text is { } text
        ? $"<div class='leaf'><span>{Text(item.Caption)}</span><b>{Text(text)}</b></div>"
        : $"<details open><summary>{Text(item.Caption)}</summary><div class='branch'>{string.Concat(item.Children.Select(Tree))}</div></details>";

    private static string Cell(string? value) => value is null ? "<td class='absent'>—</td>" : $"<td>{Text(value)}</td>";

    private static string Table(PriceRow[] rows) => string.Concat(rows.Select(row =>
        $"<tr><th scope='row'>{Text(row.Label)}</th>{Cell(row.Before)}{Cell(row.After)}<td><span>{Text(row.Status)}</span></td></tr>"));

    internal static string Render(TreeItem[] customer, TreeItem[] staff, PriceRow[] rounded, PriceRow[] precise,
        StructureDisplayComparison changes, StructureDisplayNode before, StructureDisplayNode after,
        string json, PriceRow[] replaced)
    {
        using var reader = new StreamReader(typeof(Preview).Assembly.GetManifestResourceStream("Screen.html")!);
        var fields = new Dictionary<string, string>
        {
            ["jaTree"] = string.Concat(customer.Select(Tree)),
            ["enTree"] = string.Concat(staff.Select(Tree)),
            ["jaGrid"] = Table(rounded),
            ["enGrid"] = Table(precise),
            ["swap"] = Table(replaced),
            ["summary"] = $"全 {changes.ChangeCount} 件の変更のうち、送料 {changes.HiddenChangeCount} 件を非表示",
            ["fee"] = Text(after.Name),
            ["previous"] = Text(before.Text),
            ["now"] = Text(after.Text),
            ["json"] = Text(json.Replace("},{", "},\n {", StringComparison.Ordinal))
        };
        return Regex.Replace(reader.ReadToEnd(), @"\{\{(\w+)\}\}", m => fields[m.Groups[1].Value]);
    }
}
