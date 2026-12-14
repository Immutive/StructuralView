using Immutive.StructuralView;
using OrderExample;

// アプリが持つ型。画面用の文字列と計算用の金額を別々にする。
internal sealed record TreeItem(string Caption, string? Text, TreeItem[] Children);
internal sealed record PriceRow(string Label, string? Before, string? After, string Status);
internal sealed record Price(int LineId, decimal UnitPrice);

internal static class Screens
{
    internal static TreeItem ToItem(StructureDisplayNode node) => new(
        node.Name, node.Kind == StructureNodeKind.Scalar ? node.Text : null,
        node.Children.Select(ToItem).ToArray());

    // 変更後の順で表示し、削除された明細は最後に載せる。左右で同じ添字とは限らない。
    internal static IEnumerable<PriceRow> Rows(StructureDisplayComparison screen)
    {
        foreach (var line in Lines(screen.After))
        {
            var previous = screen.GetCounterpart(line);
            yield return new(line.Name, Amount(previous), Amount(line), Status(line));
        }
        foreach (var line in Lines(screen.Before))
            if (line.ChangeKind == StructureChangeKind.Removed)
                yield return new(line.Name, Amount(line), null, Status(line));

        static IEnumerable<StructureDisplayNode> Lines(StructureDisplayNode? root) =>
            root?.Children.Where(c => c.GetSourcePath() is [{ MemberId: nameof(Order.Lines) }])
                .SelectMany(c => c.Children) ?? [];
        static string? Amount(StructureDisplayNode? line) => line?.Children.SingleOrDefault()?.Text;
        static string Status(StructureDisplayNode line) => line.ChangeKind is StructureChangeKind.Added or StructureChangeKind.Removed
            ? line.Status : line.Children.SingleOrDefault()?.Status ?? line.Status;
    }

    // 表示前の値を取り出す。画面の翻訳・丸め・表示順に依存しない。
    internal static IEnumerable<Price> Prices(StructureTree tree)
    {
        foreach (var value in tree.Values)
            if (value.Path is [{ MemberId: nameof(Order.Lines) }, { Key: int id }, { MemberId: nameof(Line.UnitPrice) }]
                && value is { Status: StructureValueStatus.Present, Value: decimal amount })
                yield return new Price(id, amount);
    }
}
